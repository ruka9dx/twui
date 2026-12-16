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
        private static readonly object _passLock =
            new object();

        public static void Start(Action<string> log)
        {
            _log = log;
            _exePath =
                Assembly.GetExecutingAssembly().Location;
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

        private static void RunPass()
        {
            // If a previous pass is stuck inside a Core
            // Audio call, skip this one instead of
            // piling up threads.
            if (!Monitor.TryEnter(_passLock)) return;
            try
            {
                int pass = Interlocked.Increment(
                    ref _passCount);
                bool verbose = pass <= 3;
                if (verbose)
                {
                    LogLine("mixer: pass " + pass +
                        " begin");
                }
                var map = BuildProcessMap();
                if (map == null)
                {
                    if (verbose)
                    {
                        LogLine("mixer: pass " + pass +
                            ": no process map");
                    }
                    return;
                }
                var seenDevices = new HashSet<string>();
                var enumerator =
                    (IMMDeviceEnumerator)
                        new MMDeviceEnumerator();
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
                    Marshal.ReleaseComObject(enumerator);
                }
                if (verbose)
                {
                    LogLine("mixer: pass " + pass +
                        " end");
                }
            }
            catch (Exception ex)
            {
                LogLine("mixer: pass failed: " +
                    ex.Message);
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
                if (enumerator.GetDefaultAudioEndpoint(
                        0, role, out device) != 0 ||
                    device == null)
                {
                    return;
                }
                string id;
                if (device.GetId(out id) == 0 &&
                    id != null)
                {
                    // The console and multimedia roles
                    // usually point at the same device;
                    // brand each device only once per
                    // pass.
                    if (!seenDevices.Add(id)) return;
                }
                Guid iid =
                    typeof(IAudioSessionManager2).GUID;
                object obj;
                if (device.Activate(ref iid, 23,
                        IntPtr.Zero, out obj) != 0 ||
                    obj == null)
                {
                    return;
                }
                manager = (IAudioSessionManager2)obj;
                int branded = BrandManagerSessions(
                    manager, map);
                if (verbose)
                {
                    LogLine("mixer: role " + role +
                        ": branded " + branded);
                }
            }
            catch (Exception ex)
            {
                if (verbose)
                {
                    LogLine("mixer: role " + role +
                        " failed: " + ex.Message);
                }
            }
            finally
            {
                if (manager != null)
                {
                    Marshal.ReleaseComObject(manager);
                }
                if (device != null)
                {
                    Marshal.ReleaseComObject(device);
                }
            }
        }

        private static int BrandManagerSessions(
            IAudioSessionManager2 manager,
            Dictionary<int, ProcInfo> map)
        {
            int branded = 0;
            IAudioSessionEnumerator sessions = null;
            try
            {
                if (manager.GetSessionEnumerator(
                        out sessions) != 0 ||
                    sessions == null)
                {
                    return 0;
                }
                int count;
                if (sessions.GetCount(out count) != 0)
                {
                    return 0;
                }
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl control = null;
                    try
                    {
                        if (sessions.GetSession(i,
                                out control) != 0 ||
                            control == null)
                        {
                            continue;
                        }
                        if (BrandSession(control, map))
                        {
                            branded++;
                        }
                    }
                    catch { /* one bad session is fine */ }
                    finally
                    {
                        if (control != null)
                        {
                            Marshal.ReleaseComObject(
                                control);
                        }
                    }
                }
            }
            catch { /* device went away, etc. */ }
            finally
            {
                if (sessions != null)
                {
                    Marshal.ReleaseComObject(sessions);
                }
            }
            return branded;
        }

        // Returns true when the session is one of ours
        // (whether or not anything had to change).
        private static bool BrandSession(
            IAudioSessionControl control,
            Dictionary<int, ProcInfo> map)
        {
            var control2 = control as IAudioSessionControl2;
            if (control2 == null) return false;
            uint pid;
            if (control2.GetProcessId(out pid) != 0 ||
                pid == 0)
            {
                return false;
            }
            if (!IsOurWebViewProcess(map, (int)pid))
            {
                return false;
            }
            string name;
            control.GetDisplayName(out name);
            if (name != "twui")
            {
                var ctx = Guid.Empty;
                control.SetDisplayName("twui", ref ctx);
                LogLine("mixer: named session of pid " +
                    pid + " as twui");
            }
            string icon;
            control.GetIconPath(out icon);
            if (icon != _exePath)
            {
                var ctx = Guid.Empty;
                control.SetIconPath(_exePath, ref ctx);
            }
            Guid group;
            control.GetGroupingParam(out group);
            if (group != GroupId)
            {
                var ctx = Guid.Empty;
                var groupCopy = GroupId;
                control.SetGroupingParam(
                    ref groupCopy, ref ctx);
            }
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
            BuildProcessMap()
        {
            IntPtr snap = CreateToolhelp32Snapshot(
                0x00000002, 0); // TH32CS_SNAPPROCESS
            if (snap == IntPtr.Zero ||
                snap == new IntPtr(-1))
            {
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
