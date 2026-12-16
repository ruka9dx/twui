// Makes WebView2's audio sessions appear as "twui"
// (with twui's own icon) in the Windows volume mixer,
// instead of "Microsoft Edge WebView2".
//
// The mixer names each entry after the process that
// owns the audio session, and WebView2 plays audio
// from its own utility process — so without this, the
// slider is labelled "Microsoft Edge WebView2". There
// is no WebView2 API for it; the fix is to find the
// sessions owned by this app's WebView2 processes via
// the Core Audio session APIs and set their display
// name, icon and grouping parameter directly. A shared
// grouping parameter also merges multiple WebView2
// sessions into a single "twui" slider.
//
// vbeta-29 ran this synchronously on the UI thread
// during startup and a Core Audio call blocked there,
// so the window never appeared. Everything below now
// runs on a background timer thread, each pass is
// stateless (devices and session managers are created
// and released per pass), and a pass that gets stuck
// simply makes later passes skip — startup and the UI
// can never be blocked by this feature.
//
// Still DISABLED at the call site (Program.cs): the
// process died shortly after the window appeared with
// this running and no managed exception was logged.
// The instrumentation below brackets every COM call
// (before/after, with HRESULTs) so the last log line
// before a death names the call that faulted; do not
// re-enable until that point is identified. COM
// objects are FinalReleaseComObject'd so no RCW (and
// no underlying session/device reference) outlives
// its pass.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace Twui
{
    internal static class MixerBranding
    {
        // Fixed grouping id for all of twui's WebView2
        // audio sessions, so they share one mixer entry.
        private static readonly Guid GroupId =
            new Guid("6d8a2f41-3c5e-4a7b-9e1d-2f4b6c8a0e53");

        private static Action<string> _log;
        private static string _exePath;
        private static Timer _timer;
        private static int _passCount;
        private static int _skipCount;
        private static readonly object _passLock =
            new object();

        public static void Start(Action<string> log)
        {
            _log = log;
            if (_timer != null)
            {
                LogLine("mixer: Start called again; " +
                    "timer already running, ignoring");
                return;
            }
            _exePath =
                Assembly.GetExecutingAssembly().Location;
            LogLine("mixer: Start: exe=" + _exePath +
                " pid=" +
                Process.GetCurrentProcess().Id);
            _timer = new Timer(
                state =>
                {
                    var t = new Thread(RunPass);
                    t.SetApartmentState(
                        ApartmentState.STA);
                    t.IsBackground = true;
                    t.Start();
                }, null,
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(4));
            LogLine("mixer: branding timer started");
        }

        // FinalReleaseComObject, never throwing:
        // a plain ReleaseComObject leaves the RCW
        // alive until GC finalization whenever a
        // reference count was taken elsewhere
        // (e.g. the IAudioSessionControl2 cast),
        // which keeps the native session/device
        // referenced between passes.
        private static void ReleaseCom(
            object com, string what)
        {
            if (com == null) return;
            try
            {
                int refs =
                    Marshal.FinalReleaseComObject(com);
                if (refs != 0)
                {
                    LogLine("mixer: released " +
                        what + " but refs left " +
                        refs);
                }
            }
            catch (Exception ex)
            {
                LogLine("mixer: releasing " + what +
                    " failed: " + ex.GetType().Name +
                    ": " + ex.Message);
            }
        }

        private static string Hr(int hr)
        {
            return "0x" + hr.ToString("X8");
        }

        private static void RunPass()
        {
            // If a previous pass is stuck inside a Core
            // Audio call, skip this one instead of
            // piling up threads.
            if (!Monitor.TryEnter(_passLock))
            {
                int skips = Interlocked.Increment(
                    ref _skipCount);
                // Throttled: a stuck pass would
                // otherwise log every 4 seconds.
                if (skips == 1 || skips % 25 == 0)
                {
                    LogLine("mixer: pass skipped " +
                        "(previous pass still " +
                        "running), skip #" + skips);
                }
                return;
            }
            var watch = Stopwatch.StartNew();
            int pass = 0;
            try
            {
                pass = Interlocked.Increment(
                    ref _passCount);
                bool verbose = pass <= 3;
                // Begin/end are logged on every
                // pass (one line each per 4s):
                // after a silent death they show
                // whether a pass was in flight.
                LogLine("mixer: pass " + pass +
                    " begin (thread " +
                    Thread.CurrentThread
                        .ManagedThreadId + ")");
                var map = BuildProcessMap(verbose);
                if (map == null)
                {
                    LogLine("mixer: pass " + pass +
                        ": no process map, aborting");
                    return;
                }
                if (verbose)
                {
                    LogLine("mixer: pass " + pass +
                        ": process map has " +
                        map.Count + " processes");
                }
                var seenDevices = new HashSet<string>();
                if (verbose)
                {
                    LogLine("mixer: creating " +
                        "MMDeviceEnumerator");
                }
                var enumerator =
                    (IMMDeviceEnumerator)
                        new MMDeviceEnumerator();
                if (verbose)
                {
                    LogLine("mixer: " +
                        "MMDeviceEnumerator created");
                }
                try
                {
                    foreach (int role in new[] { 0, 1 })
                    {
                        BrandRole(enumerator, role,
                            seenDevices, map, verbose);
                    }
                }
                finally
                {
                    ReleaseCom(enumerator,
                        "device enumerator");
                }
                LogLine("mixer: pass " + pass +
                    " end (" +
                    watch.ElapsedMilliseconds +
                    "ms)");
            }
            catch (Exception ex)
            {
                LogLine("mixer: pass " + pass +
                    " failed after " +
                    watch.ElapsedMilliseconds +
                    "ms: " + ex.GetType().Name +
                    " (hr " + Hr(ex.HResult) +
                    "): " + ex.Message);
            }
            finally
            {
                Monitor.Exit(_passLock);
            }
        }

        private static void BrandRole(
            IMMDeviceEnumerator enumerator, int role,
            HashSet<string> seenDevices,
            Dictionary<int, ProcInfo> map, bool verbose)
        {
            IMMDevice device = null;
            IAudioSessionManager2 manager = null;
            try
            {
                if (verbose)
                {
                    LogLine("mixer: role " + role +
                        ": GetDefaultAudioEndpoint" +
                        " ...");
                }
                int hr = enumerator
                    .GetDefaultAudioEndpoint(
                        0, role, out device);
                if (verbose || hr != 0)
                {
                    LogLine("mixer: role " + role +
                        ": GetDefaultAudioEndpoint" +
                        " hr=" + Hr(hr) +
                        " device=" +
                        (device == null
                            ? "null" : "ok"));
                }
                if (hr != 0 || device == null)
                {
                    return;
                }
                string id;
                hr = device.GetId(out id);
                if (verbose || hr != 0)
                {
                    LogLine("mixer: role " + role +
                        ": GetId hr=" + Hr(hr) +
                        " id=" + (id ?? "null"));
                }
                if (hr == 0 && id != null)
                {
                    // The console and multimedia roles
                    // usually point at the same device;
                    // brand each device only once per
                    // pass.
                    if (!seenDevices.Add(id))
                    {
                        if (verbose)
                        {
                            LogLine("mixer: role " +
                                role + ": device " +
                                "already branded " +
                                "this pass, skipping");
                        }
                        return;
                    }
                }
                Guid iid =
                    typeof(IAudioSessionManager2).GUID;
                object obj;
                if (verbose)
                {
                    LogLine("mixer: role " + role +
                        ": Activate" +
                        "(IAudioSessionManager2) ...");
                }
                hr = device.Activate(ref iid, 23,
                        IntPtr.Zero, out obj);
                if (verbose || hr != 0)
                {
                    LogLine("mixer: role " + role +
                        ": Activate hr=" + Hr(hr) +
                        " manager=" +
                        (obj == null
                            ? "null" : "ok"));
                }
                if (hr != 0 || obj == null)
                {
                    return;
                }
                manager = (IAudioSessionManager2)obj;
                int branded = BrandManagerSessions(
                    manager, map, verbose);
                LogLine("mixer: role " + role +
                    ": branded " + branded +
                    " session(s)");
            }
            catch (Exception ex)
            {
                LogLine("mixer: role " + role +
                    " failed: " + ex.GetType().Name +
                    " (hr " + Hr(ex.HResult) +
                    "): " + ex.Message);
            }
            finally
            {
                ReleaseCom(manager,
                    "session manager (role " +
                    role + ")");
                ReleaseCom(device,
                    "device (role " + role + ")");
            }
        }

        private static int BrandManagerSessions(
            IAudioSessionManager2 manager,
            Dictionary<int, ProcInfo> map,
            bool verbose)
        {
            int branded = 0;
            IAudioSessionEnumerator sessions = null;
            try
            {
                if (verbose)
                {
                    LogLine("mixer: " +
                        "GetSessionEnumerator ...");
                }
                int hr = manager.GetSessionEnumerator(
                        out sessions);
                if (verbose || hr != 0)
                {
                    LogLine("mixer: " +
                        "GetSessionEnumerator hr=" +
                        Hr(hr) + " sessions=" +
                        (sessions == null
                            ? "null" : "ok"));
                }
                if (hr != 0 || sessions == null)
                {
                    return 0;
                }
                int count;
                hr = sessions.GetCount(out count);
                if (verbose || hr != 0)
                {
                    LogLine("mixer: GetCount hr=" +
                        Hr(hr) + " count=" + count);
                }
                if (hr != 0)
                {
                    return 0;
                }
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl control = null;
                    try
                    {
                        if (verbose)
                        {
                            LogLine("mixer: " +
                                "GetSession(" + i +
                                ") ...");
                        }
                        hr = sessions.GetSession(i,
                                out control);
                        if (verbose || hr != 0)
                        {
                            LogLine("mixer: " +
                                "GetSession(" + i +
                                ") hr=" + Hr(hr) +
                                " control=" +
                                (control == null
                                    ? "null" : "ok"));
                        }
                        if (hr != 0 || control == null)
                        {
                            continue;
                        }
                        if (BrandSession(control, map,
                                verbose))
                        {
                            branded++;
                        }
                    }
                    catch (Exception ex)
                    {
                        // One bad session is fine,
                        // but say so: a fault here
                        // is exactly what the
                        // instrumentation is for.
                        LogLine("mixer: session " +
                            i + " failed: " +
                            ex.GetType().Name +
                            " (hr " + Hr(ex.HResult) +
                            "): " + ex.Message);
                    }
                    finally
                    {
                        ReleaseCom(control,
                            "session control " + i);
                    }
                }
            }
            catch (Exception ex)
            {
                LogLine("mixer: enumerating " +
                    "sessions failed: " +
                    ex.GetType().Name + " (hr " +
                    Hr(ex.HResult) + "): " +
                    ex.Message);
            }
            finally
            {
                ReleaseCom(sessions,
                    "session enumerator");
            }
            return branded;
        }

        // Returns true when the session is one of ours
        // (whether or not anything had to change).
        private static bool BrandSession(
            IAudioSessionControl control,
            Dictionary<int, ProcInfo> map,
            bool verbose)
        {
            var control2 = control as IAudioSessionControl2;
            if (control2 == null)
            {
                if (verbose)
                {
                    LogLine("mixer: session has no " +
                        "IAudioSessionControl2, " +
                        "skipping");
                }
                return false;
            }
            uint pid;
            int hr = control2.GetProcessId(out pid);
            if (verbose || hr != 0)
            {
                LogLine("mixer: GetProcessId hr=" +
                    Hr(hr) + " pid=" + pid);
            }
            if (hr != 0 || pid == 0)
            {
                return false;
            }
            if (!IsOurWebViewProcess(map, (int)pid))
            {
                if (verbose)
                {
                    ProcInfo info;
                    LogLine("mixer: pid " + pid +
                        " (" +
                        (map.TryGetValue((int)pid,
                                out info)
                            ? info.ExeName
                            : "not in process map") +
                        ") is not our WebView2, " +
                        "skipping");
                }
                return false;
            }
            // From here the session is ours: log
            // every call unconditionally, before
            // and after, so a fault inside one
            // of the setters is identifiable
            // from the last line in the log.
            LogLine("mixer: branding session of " +
                "pid " + pid);
            string name;
            hr = control.GetDisplayName(out name);
            LogLine("mixer: GetDisplayName hr=" +
                Hr(hr) + " name=" +
                (name ?? "null"));
            if (name != "twui")
            {
                var ctx = Guid.Empty;
                LogLine("mixer: SetDisplayName" +
                    "(twui) ...");
                hr = control.SetDisplayName(
                    "twui", ref ctx);
                LogLine("mixer: SetDisplayName hr=" +
                    Hr(hr) + "; named session " +
                    "of pid " + pid + " as twui");
            }
            string icon;
            hr = control.GetIconPath(out icon);
            LogLine("mixer: GetIconPath hr=" +
                Hr(hr) + " icon=" +
                (icon ?? "null"));
            if (icon != _exePath)
            {
                var ctx = Guid.Empty;
                LogLine("mixer: SetIconPath(" +
                    _exePath + ") ...");
                hr = control.SetIconPath(
                    _exePath, ref ctx);
                LogLine("mixer: SetIconPath hr=" +
                    Hr(hr));
            }
            Guid group;
            hr = control.GetGroupingParam(out group);
            LogLine("mixer: GetGroupingParam hr=" +
                Hr(hr) + " group=" + group);
            if (group != GroupId)
            {
                var ctx = Guid.Empty;
                var groupCopy = GroupId;
                LogLine("mixer: SetGroupingParam(" +
                    GroupId + ") ...");
                hr = control.SetGroupingParam(
                    ref groupCopy, ref ctx);
                LogLine("mixer: " +
                    "SetGroupingParam hr=" +
                    Hr(hr));
            }
            LogLine("mixer: session of pid " + pid +
                " branded");
            return true;
        }

        // A session belongs to twui when its process is
        // msedgewebview2.exe and twui.exe is one of its
        // ancestors (WebView2's audio utility process is
        // a grandchild of the host app).
        private static bool IsOurWebViewProcess(
            Dictionary<int, ProcInfo> map, int pid)
        {
            ProcInfo self;
            if (!map.TryGetValue(pid, out self))
            {
                return false;
            }
            if (!string.Equals(self.ExeName,
                    "msedgewebview2.exe",
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            int myPid = Process.GetCurrentProcess().Id;
            int cur = pid;
            for (int hops = 0; hops < 10; hops++)
            {
                ProcInfo info;
                if (!map.TryGetValue(cur, out info))
                {
                    return false;
                }
                if (info.ParentPid == myPid) return true;
                if (info.ParentPid <= 0 ||
                    info.ParentPid == cur)
                {
                    return false;
                }
                cur = info.ParentPid;
            }
            return false;
        }

        private sealed class ProcInfo
        {
            public int ParentPid;
            public string ExeName;
        }

        private static Dictionary<int, ProcInfo>
            BuildProcessMap(bool verbose)
        {
            if (verbose)
            {
                LogLine("mixer: " +
                    "CreateToolhelp32Snapshot ...");
            }
            IntPtr snap = CreateToolhelp32Snapshot(
                0x00000002, 0); // TH32CS_SNAPPROCESS
            if (snap == IntPtr.Zero ||
                snap == new IntPtr(-1))
            {
                LogLine("mixer: " +
                    "CreateToolhelp32Snapshot " +
                    "failed, win32 error " +
                    Marshal.GetLastWin32Error());
                return null;
            }
            try
            {
                var map = new Dictionary<int, ProcInfo>();
                var entry = new PROCESSENTRY32();
                entry.dwSize = (uint)Marshal.SizeOf(
                    typeof(PROCESSENTRY32));
                if (Process32First(snap, ref entry))
                {
                    do
                    {
                        map[(int)entry.th32ProcessID] =
                            new ProcInfo
                            {
                                ParentPid = (int)entry
                                    .th32ParentProcessID,
                                ExeName = entry.szExeFile
                            };
                    }
                    while (Process32Next(snap, ref entry));
                }
                return map;
            }
            finally
            {
                CloseHandle(snap);
            }
        }

        private static void LogLine(string msg)
        {
            try
            {
                if (_log != null) _log("native: " + msg);
            }
            catch { /* never crash on logging */ }
        }

        // ---- Core Audio COM interop ----

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(
            ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow,
                int stateMask, out IntPtr devices);
            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow,
                int role, out IMMDevice device);
            [PreserveSig]
            int GetDevice(
                [MarshalAs(UnmanagedType.LPWStr)]
                string id, out IMMDevice device);
            [PreserveSig]
            int RegisterEndpointNotificationCallback(
                IntPtr client);
            [PreserveSig]
            int UnregisterEndpointNotificationCallback(
                IntPtr client);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(
            ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int clsCtx,
                IntPtr activationParams,
                [MarshalAs(UnmanagedType.IUnknown)]
                out object obj);
            [PreserveSig]
            int OpenPropertyStore(int access,
                out IntPtr properties);
            [PreserveSig]
            int GetId(
                [MarshalAs(UnmanagedType.LPWStr)]
                out string id);
            [PreserveSig]
            int GetState(out int state);
        }

        [ComImport]
        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        [InterfaceType(
            ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            // IAudioSessionManager
            [PreserveSig]
            int GetAudioSessionControl(ref Guid sessionGuid,
                int streamFlags, out IntPtr control);
            [PreserveSig]
            int GetSimpleAudioVolume(ref Guid sessionGuid,
                int streamFlags, out IntPtr volume);
            // IAudioSessionManager2
            [PreserveSig]
            int GetSessionEnumerator(
                out IAudioSessionEnumerator enumerator);
            [PreserveSig]
            int RegisterSessionNotification(IntPtr
                notification);
            [PreserveSig]
            int UnregisterSessionNotification(IntPtr
                notification);
            [PreserveSig]
            int RegisterDuckNotification(
                [MarshalAs(UnmanagedType.LPWStr)]
                string sessionId, IntPtr notification);
            [PreserveSig]
            int UnregisterDuckNotification(
                IntPtr notification);
        }

        [ComImport]
        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        [InterfaceType(
            ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig]
            int GetCount(out int count);
            [PreserveSig]
            int GetSession(int index,
                out IAudioSessionControl control);
        }

        [ComImport]
        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        [InterfaceType(
            ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            [PreserveSig]
            int GetState(out int state);
            [PreserveSig]
            int GetDisplayName(
                [MarshalAs(UnmanagedType.LPWStr)]
                out string name);
            [PreserveSig]
            int SetDisplayName(
                [MarshalAs(UnmanagedType.LPWStr)]
                string name, ref Guid eventContext);
            [PreserveSig]
            int GetIconPath(
                [MarshalAs(UnmanagedType.LPWStr)]
                out string path);
            [PreserveSig]
            int SetIconPath(
                [MarshalAs(UnmanagedType.LPWStr)]
                string path, ref Guid eventContext);
            [PreserveSig]
            int GetGroupingParam(out Guid grouping);
            [PreserveSig]
            int SetGroupingParam(ref Guid grouping,
                ref Guid eventContext);
            [PreserveSig]
            int RegisterAudioSessionNotification(
                IntPtr notification);
            [PreserveSig]
            int UnregisterAudioSessionNotification(
                IntPtr notification);
        }

        [ComImport]
        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        [InterfaceType(
            ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
            : IAudioSessionControl
        {
            [PreserveSig]
            int GetSessionIdentifier(
                [MarshalAs(UnmanagedType.LPWStr)]
                out string id);
            [PreserveSig]
            int GetSessionInstanceIdentifier(
                [MarshalAs(UnmanagedType.LPWStr)]
                out string id);
            [PreserveSig]
            int GetProcessId(out uint pid);
            [PreserveSig]
            int IsSystemSoundsSession();
            [PreserveSig]
            int SetDuckingPreference(bool optOut);
        }

        // ---- Process snapshot (parent-chain lookup) ----

        [StructLayout(LayoutKind.Sequential,
            CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr,
                SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr
            CreateToolhelp32Snapshot(uint flags,
                uint processId);

        [DllImport("kernel32.dll",
            CharSet = CharSet.Unicode,
            SetLastError = true)]
        private static extern bool Process32First(
            IntPtr snapshot, ref PROCESSENTRY32 entry);

        [DllImport("kernel32.dll",
            CharSet = CharSet.Unicode,
            SetLastError = true)]
        private static extern bool Process32Next(
            IntPtr snapshot, ref PROCESSENTRY32 entry);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(
            IntPtr handle);
    }
}
