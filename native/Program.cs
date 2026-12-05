// twui (native) — a small WebView2 host for x.com with
// Control Panel for Twitter injected at document start.
//
// - Reuses the same profile folder as the Python version
//   (%LOCALAPPDATA%\twui\webview-data), so the login and
//   the CPT config carry over.
// - If the profile has no session but cookies.json exists
//   (the old TUI login), the session cookies are planted
//   through the official CookieManager API.
// - CPT's script.js is fetched once from the official
//   GitHub release and cached in %LOCALAPPDATA%\twui\cpt;
//   the settings bridge is played by this host, persisting
//   CPT's config in the page's localStorage, seeded from
//   cpt-settings.json next to the exe.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Twui
{
    internal static class Program
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetDllDirectory(
            string lpPathName);

        [STAThread]
        private static void Main()
        {
            // GitHub's API requires TLS 1.2+; make it
            // explicit rather than relying on defaults.
            ServicePointManager.SecurityProtocol |=
                SecurityProtocolType.Tls12;
            // Package layout: only the exe, its config,
            // the README and the config folder sit at
            // the top level; the managed dependencies
            // live in the "system" subfolder. Resolve
            // them from there (the native WebView2
            // loader is found next to the Core assembly,
            // and SetDllDirectory covers the rest).
            string baseDir =
                AppDomain.CurrentDomain.BaseDirectory;
            string systemDir =
                Path.Combine(baseDir, "system");
            if (Directory.Exists(systemDir))
            {
                try { SetDllDirectory(systemDir); }
                catch { /* best effort */ }
                AppDomain.CurrentDomain.AssemblyResolve +=
                    (sender, args) =>
                    {
                        string name =
                            new AssemblyName(args.Name)
                                .Name;
                        string path = Path.Combine(
                            systemDir, name + ".dll");
                        return File.Exists(path)
                            ? Assembly.LoadFrom(path)
                            : null;
                    };
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    internal sealed class MainForm : Form
    {
        private const string CptVersion = "4.99.7";
        private const string CptUrl =
            "https://github.com/insin/control-panel-for-twitter" +
            "/releases/download/v" + CptVersion +
            "/control_panel_for_twitter-" + CptVersion +
            ".mv3.zip";

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd, int attr, ref int value, int size);

        private readonly WebView2 _web = new WebView2();
        private readonly MenuStrip _menu = new MenuStrip();
        private static string _appDir;
        private static string _stateDir;
        private bool _revealed;
        private string _injectScript;
        private bool _settingsOpen;
        private SettingsForm _settingsForm;
        private AboutForm _aboutForm;

        public MainForm()
        {
            _appDir = Path.GetDirectoryName(
                Assembly.GetExecutingAssembly().Location);
            _stateDir = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "twui");

            Text = "twui";
            BackColor = Color.Black;
            // Dark title bar to match the app (the white
            // strip Windows draws by default).
            try
            {
                int dark = 1;
                // DWMWA_USE_IMMERSIVE_DARK_MODE (20; 19 on
                // older Windows 10 builds)
                if (DwmSetWindowAttribute(
                        Handle, 20, ref dark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(
                        Handle, 19, ref dark, sizeof(int));
                }
                // Rounded window corners (Windows 11):
                // DWMWA_WINDOW_CORNER_PREFERENCE = 33,
                // DWMWCP_ROUND = 2.
                int round = 2;
                DwmSetWindowAttribute(
                    Handle, 33, ref round, sizeof(int));
            }
            catch { /* cosmetic only */ }
            ClientSize = new Size(1500, 900);
            StartPosition = FormStartPosition.CenterScreen;
            try
            {
                Icon = Icon.ExtractAssociatedIcon(
                    Application.ExecutablePath);
            }
            catch { /* icon is cosmetic */ }

            // Slim dark menu bar: settings + reload.
            _menu.BackColor = Color.Black;
            _menu.ForeColor = Color.White;
            _menu.Renderer =
                new ToolStripProfessionalRenderer(
                    new DarkMenuColors());
            var settingsItem = new ToolStripMenuItem("設定");
            settingsItem.ForeColor = Color.White;
            var cptItem = new ToolStripMenuItem(
                "Control Panel for Twitter 設定...");
            cptItem.ForeColor = Color.White;
            cptItem.ShortcutKeyDisplayString = "Ctrl+,";
            cptItem.Click += (s, e) => OpenSettings();
            var reloadItem = new ToolStripMenuItem(
                "ページを再読み込み");
            reloadItem.ForeColor = Color.White;
            reloadItem.Click += (s, e) =>
            {
                try { _web.CoreWebView2.Reload(); }
                catch { /* not ready yet */ }
            };
            settingsItem.DropDownItems.Add(cptItem);
            settingsItem.DropDownItems.Add(
                new ToolStripSeparator());
            settingsItem.DropDownItems.Add(reloadItem);
            settingsItem.DropDownItems.Add(
                new ToolStripSeparator());
            var aboutItem = new ToolStripMenuItem(
                "バージョン情報");
            aboutItem.ForeColor = Color.White;
            aboutItem.Click += (s, e) => OpenAbout();
            settingsItem.DropDownItems.Add(aboutItem);
            _menu.Items.Add(settingsItem);
            Controls.Add(_menu);
            MainMenuStrip = _menu;

            _web.DefaultBackgroundColor = Color.Black;
            // Stay hidden until the first page has loaded
            // with the injections applied (no flash of the
            // unmodified UI); a fallback timer in InitAsync
            // reveals the view anyway after a few seconds.
            _web.Visible = false;
            Controls.Add(_web);
            LayoutWeb();
            Resize += (s, e) => LayoutWeb();
            Load += OnLoad;
        }

        private void LayoutWeb()
        {
            int top = _menu.Height;
            _web.SetBounds(0, top, ClientSize.Width,
                Math.Max(0, ClientSize.Height - top));
        }

        private static void Log(string msg)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(_appDir, "login-debug.log"),
                    DateTime.Now.ToString("HH:mm:ss") + " " +
                    msg + "\r\n", Encoding.UTF8);
            }
            catch { /* logging must never crash the app */ }
        }

        private async void OnLoad(object sender, EventArgs e)
        {
            try
            {
                await InitAsync();
            }
            catch (Exception ex)
            {
                Log("native: init failed: " + ex);
                MessageBox.Show(
                    "WebView2の初期化に失敗しました。\n" +
                    "Python版など他のtwuiが起動中の場合は、" +
                    "全部閉じてから起動し直してください。\n\n" +
                    ex.Message,
                    "twui", MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task InitAsync()
        {
            Log("native: start (exe=" +
                Application.ExecutablePath + ")");
            Directory.CreateDirectory(_stateDir);
            string userData = Path.Combine(
                _stateDir, "webview-data");
            // The profile folder allows only one WebView2
            // process at a time; if a previous twui (e.g.
            // the Python version) still holds it, creation
            // fails with 0x8007139F. Retry for a few seconds
            // so a closing instance can release it.
            Exception last = null;
            for (int i = 0; i < 6; i++)
            {
                try
                {
                    var env = await CoreWebView2Environment
                        .CreateAsync(null, userData);
                    await _web.EnsureCoreWebView2Async(env);
                    last = null;
                    break;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Log("native: webview2 init attempt " +
                        (i + 1) + " failed: " + ex.Message);
                    await Task.Delay(1200);
                }
            }
            if (last != null) throw last;
            var core = _web.CoreWebView2;
            Log("native: webview2 ready");

            core.Settings.IsStatusBarEnabled = false;
            core.NewWindowRequested += OnNewWindow;
            core.NavigationStarting += OnNavStarting;
            core.WebMessageReceived += (s, a) =>
            {
                try
                {
                    string msg =
                        a.TryGetWebMessageAsString();
                    if (msg == "twui:open-settings")
                    {
                        OpenSettings();
                        return;
                    }
                    Log("native: page: " + msg);
                }
                catch { /* not a string message */ }
            };
            core.NavigationCompleted += OnNavCompleted;
            RevealFallback();

            await SeedCookiesAsync(core);
            // Inject after the page has loaded, not at
            // document creation: at document start the DOM
            // does not exist yet, which broke both the
            // extra script (no documentElement) and CPT's
            // frontend detection. The view stays hidden
            // until the injection has been applied.
            _injectScript = await BuildInjectScriptAsync();
            Log("native: inject prepared");
            core.Navigate("https://x.com/home");
        }

        private async void OnNavCompleted(object sender,
            CoreWebView2NavigationCompletedEventArgs a)
        {
            if (!a.IsSuccess)
            {
                Log("native: nav failed: " +
                    a.WebErrorStatus);
                RevealSoon();
                return;
            }
            try
            {
                Uri uri;
                if (Uri.TryCreate(_web.CoreWebView2.Source,
                                  UriKind.Absolute, out uri) &&
                    IsXHost(uri.Host) &&
                    _injectScript != null)
                {
                    await _web.ExecuteScriptAsync(_injectScript);
                    Log("native: injected (loaded)");
                }
            }
            catch (Exception ex)
            {
                Log("native: inject failed: " + ex.Message);
            }
            RevealSoon();
        }

        // --------------------------------------------------
        // settings dialog (menu / Ctrl+, — the shortcut is
        // captured by a page-side keydown listener in the
        // injected script, which posts 'twui:open-settings'
        // back to the host)
        // --------------------------------------------------
        // Forward one live settings change to the
        // page. Fire-and-forget from the settings
        // dialog while it is open modally.
        private async void PostConfigLive(string json)
        {
            try
            {
                if (_web.CoreWebView2 == null) return;
                await _web.ExecuteScriptAsync(
                    "window.postMessage(" +
                    "{type:'twui-set-config', config:" +
                    json + "}, location.origin)");
                Log("native: settings updated (live): " +
                    json);
            }
            catch (Exception ex)
            {
                Log("native: live apply failed: " +
                    ex.Message);
            }
        }

        // --------------------------------------------------
        // updates (GitHub Releases of ruka9dx/twui;
        // releases are tagged vbeta-N and carry the
        // twui-setup-vbeta-N.exe installer as an asset)
        // --------------------------------------------------
        private bool _updateChecking;

        internal static int CurrentBeta()
        {
            return typeof(Program).Assembly
                .GetName().Version.Build;
        }

        private static int ParseBeta(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return -1;
            int i = tag.Length;
            while (i > 0 && char.IsDigit(tag[i - 1])) i--;
            int n;
            return int.TryParse(
                tag.Substring(i), out n) ? n : -1;
        }

        private void ReportUpdateStatus(string text)
        {
            if (_aboutForm != null &&
                _aboutForm.Visible)
            {
                _aboutForm.SetUpdateStatus(text);
            }
        }

        private async Task CheckForUpdateAsync(bool manual)
        {
            if (_updateChecking) return;
            _updateChecking = true;
            try
            {
                string tag = null;
                string url = null;
                using (var http = new HttpClient())
                {
                    http.DefaultRequestHeaders.UserAgent
                        .ParseAdd("twui-update-check");
                    http.Timeout =
                        TimeSpan.FromSeconds(15);
                    var json = await http.GetStringAsync(
                        "https://api.github.com/repos/" +
                        "ruka9dx/twui/releases/latest");
                    var root = new JavaScriptSerializer()
                        .Deserialize<
                            Dictionary<string, object>>(
                            json);
                    tag = root["tag_name"] as string;
                    var assets = root.ContainsKey("assets")
                        ? root["assets"] as ArrayList
                        : null;
                    if (assets != null)
                    {
                        foreach (var a in assets)
                        {
                            var d = a as
                                Dictionary<string, object>;
                            if (d == null) continue;
                            var name =
                                d["name"] as string;
                            if (name != null &&
                                name.StartsWith(
                                    "twui-setup-") &&
                                name.EndsWith(".exe"))
                            {
                                url = d[
                                    "browser_download_url"]
                                    as string;
                                break;
                            }
                        }
                    }
                }
                int latest = ParseBeta(tag);
                if (latest < 0)
                {
                    if (manual)
                    {
                        ReportUpdateStatus(
                            "最新のリリースが" +
                            "見つかりませんでした");
                    }
                    return;
                }
                if (latest <= CurrentBeta())
                {
                    if (manual)
                    {
                        ReportUpdateStatus(
                            "最新版です (vbeta-" +
                            CurrentBeta() + ")");
                    }
                    return;
                }
                ReportUpdateStatus(
                    "新しいバージョンがあります: " +
                    "vbeta-" + latest);
                var owner = (Form)(
                    _aboutForm != null &&
                    _aboutForm.Visible
                        ? (object)_aboutForm
                        : this);
                var answer = MessageBox.Show(
                    owner,
                    "twui vbeta-" + latest +
                    " が公開されています。\n" +
                    "ダウンロードしてインストール" +
                    "しますか？（twui は終了します）",
                    "アップデート",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (answer != DialogResult.Yes ||
                    url == null)
                {
                    return;
                }
                ReportUpdateStatus("ダウンロード中…");
                var path = Path.Combine(
                    Path.GetTempPath(),
                    "twui-setup-vbeta-" + latest +
                    ".exe");
                using (var http = new HttpClient())
                {
                    http.DefaultRequestHeaders.UserAgent
                        .ParseAdd("twui-update-check");
                    http.Timeout =
                        TimeSpan.FromMinutes(5);
                    var bytes = await
                        http.GetByteArrayAsync(url);
                    File.WriteAllBytes(path, bytes);
                }
                Log("native: update downloaded: " + path);
                Process.Start(path);
                Application.Exit();
            }
            catch (Exception ex)
            {
                Log("native: update check failed: " +
                    ex.Message);
                if (manual)
                {
                    ReportUpdateStatus(
                        "確認できませんでした");
                }
            }
            finally
            {
                _updateChecking = false;
            }
        }

        private void OpenAbout()
        {
            if (_aboutForm == null)
            {
                _aboutForm = new AboutForm();
                _aboutForm.CheckUpdate =
                    () => { _ = CheckForUpdateAsync(true); };
            }
            if (_aboutForm.Visible) return;
            _aboutForm.ShowDialog(this);
        }

        private async void OpenSettings()
        {
            if (_settingsOpen || _web.CoreWebView2 == null)
            {
                return;
            }
            _settingsOpen = true;
            Log("native: settings opening");
            try
            {
                if (_settingsForm == null)
                {
                    _settingsForm =
                        new SettingsForm(LoadMetaRoot());
                }
                var cfg = await ReadConfigAsync();
                _settingsForm.SetConfig(cfg);
                // Changes are applied live while the
                // dialog is open (like the official
                // options page), so there is nothing to
                // collect when it closes.
                _settingsForm.ApplyConfig =
                    json => PostConfigLive(json);
                _settingsForm.ShowDialog(this);
            }
            catch (Exception ex)
            {
                Log("native: settings failed: " + ex);
                MessageBox.Show(
                    "設定を開けませんでした。\n" + ex.Message,
                    "twui", MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                _settingsOpen = false;
            }
        }

        private async Task<Dictionary<string, object>>
            ReadConfigAsync()
        {
            var empty = new Dictionary<string, object>();
            try
            {
                string raw = await _web.ExecuteScriptAsync(
                    "localStorage.getItem('twuiCptConfig')");
                if (string.IsNullOrEmpty(raw) ||
                    raw == "null")
                {
                    return empty;
                }
                var ser = new JavaScriptSerializer();
                string json = ser.Deserialize<string>(raw);
                if (string.IsNullOrEmpty(json))
                {
                    return empty;
                }
                return ser.Deserialize<
                           Dictionary<string, object>>(json)
                       ?? empty;
            }
            catch
            {
                return empty;
            }
        }

        private static Dictionary<string, object>
            LoadMetaRoot()
        {
            var asm = Assembly.GetExecutingAssembly();
            string name = "settings-meta.json";
            var stream = asm.GetManifestResourceStream(name);
            if (stream == null)
            {
                foreach (var n in asm.GetManifestResourceNames())
                {
                    if (n.EndsWith("settings-meta.json"))
                    {
                        name = n;
                        stream = asm.GetManifestResourceStream(n);
                        break;
                    }
                }
            }
            using (var s = stream)
            using (var r = new StreamReader(
                       s, Encoding.UTF8))
            {
                return new JavaScriptSerializer()
                    .Deserialize<Dictionary<string, object>>(
                        r.ReadToEnd());
            }
        }

        // --------------------------------------------------
        // reveal the view once the page is ready
        // --------------------------------------------------
        private async void RevealSoon()
        {
            if (_revealed) return;
            _revealed = true;
            // Give CPT a moment to apply itself before the
            // page becomes visible.
            await Task.Delay(900);
            _web.Visible = true;
            Log("native: revealed");
            // One silent update check per launch; it
            // only speaks up when a newer release
            // exists. (RevealSoon runs once.)
            _ = CheckForUpdateAsync(false);
            // Prebuild the settings dialog in the
            // background of the UI thread so opening it
            // later is instant (building 119 rows on
            // demand made the app briefly unresponsive).
            BeginInvoke((Action)(() =>
            {
                try
                {
                    if (_settingsForm == null)
                    {
                        _settingsForm =
                            new SettingsForm(LoadMetaRoot());
                        Log("native: settings prebuilt");
                    }
                }
                catch (Exception ex)
                {
                    Log("native: settings prebuild " +
                        "failed: " + ex.Message);
                }
            }));
        }

        private async void RevealFallback()
        {
            await Task.Delay(8000);
            if (!_revealed)
            {
                _revealed = true;
                _web.Visible = true;
                Log("native: revealed (fallback)");
            }
        }

        // --------------------------------------------------
        // session seeding from the old TUI login
        // --------------------------------------------------
        private async Task SeedCookiesAsync(CoreWebView2 core)
        {
            try
            {
                var mgr = core.CookieManager;
                var existing = await mgr.GetCookiesAsync(
                    "https://x.com");
                if (existing.Any(c => c.Name == "auth_token"))
                {
                    Log("native: profile session present");
                    return;
                }
                string path = FindCookiesJson();
                if (path == null) return;
                var json = new JavaScriptSerializer()
                    .Deserialize<Dictionary<string, object>>(
                        File.ReadAllText(path, Encoding.UTF8));
                string auth = Convert.ToString(json["auth_token"]);
                string ct0 = Convert.ToString(json["ct0"]);
                var c1 = mgr.CreateCookie(
                    "auth_token", auth, ".x.com", "/");
                c1.IsSecure = true;
                c1.IsHttpOnly = true;
                c1.SameSite =
                    CoreWebView2CookieSameSiteKind.Lax;
                mgr.AddOrUpdateCookie(c1);
                var c2 = mgr.CreateCookie(
                    "ct0", ct0, ".x.com", "/");
                c2.IsSecure = true;
                c2.SameSite =
                    CoreWebView2CookieSameSiteKind.Lax;
                // ct0 stays readable: X's JS needs it as the
                // CSRF token.
                mgr.AddOrUpdateCookie(c2);
                Log("native: session seeded from " + path);
            }
            catch (Exception ex)
            {
                Log("native: cookie seed failed: " +
                    ex.Message);
            }
        }

        private static string FindCookiesJson()
        {
            string a = Path.Combine(_appDir, "cookies.json");
            string b = Path.Combine(_stateDir, "cookies.json");
            bool ea = File.Exists(a), eb = File.Exists(b);
            if (ea && eb)
            {
                return File.GetLastWriteTimeUtc(a) >
                       File.GetLastWriteTimeUtc(b) ? a : b;
            }
            if (ea) return a;
            if (eb) return b;
            return null;
        }

        // --------------------------------------------------
        // injected script: bridge + CPT (or fallback) + extra
        // --------------------------------------------------
        private async Task<string> BuildInjectScriptAsync()
        {
            string bridge = ReadAsset("bridge.js");
            string seedJson, seedHash;
            BuildSeed(out seedJson, out seedHash);
            bridge = bridge.Replace("__SEED_JSON__", seedJson)
                           .Replace("__SEED_HASH__", seedHash);

            string body = await GetCptScriptAsync();
            string bodyName = "cpt";
            if (body == null)
            {
                body = ReadAsset("clean.js");
                bodyName = "clean (fallback)";
            }
            Log("native: inject body = " + bodyName);
            string extra = ReadAsset("extra.js");

            var sb = new StringBuilder();
            sb.Append("(function () {\n");
            sb.Append("  var host = location.hostname;\n");
            sb.Append("  if (host !== 'x.com' &&\n");
            sb.Append("      host !== 'twitter.com' &&\n");
            sb.Append("      !host.endsWith('.x.com') &&\n");
            sb.Append("      !host.endsWith('.twitter.com'))\n");
            sb.Append("    return;\n");
            sb.Append("  function rep(tag, err) {\n");
            sb.Append("    try { window.chrome.webview.postMessage(\n");
            sb.Append("      'twui:' + tag + ': ' +\n");
            sb.Append("      ((err && err.message) || err));\n");
            sb.Append("    } catch (e) {}\n");
            sb.Append("  }\n");
            sb.Append("  rep('inject-ran', location.href);\n");
            sb.Append("  try {\n");
            sb.Append(bridge);
            sb.Append("\n  } catch (e) { rep('bridge-error', e); }\n");
            sb.Append("  try {\n");
            sb.Append(body);
            sb.Append("\n  } catch (e) { rep('body-error', e); }\n");
            sb.Append("  try {\n");
            sb.Append(extra);
            sb.Append("\n  } catch (e) { rep('extra-error', e); }\n");
            // Ctrl+, opens the host's settings dialog.
            sb.Append("  window.addEventListener('keydown',\n");
            sb.Append("    function (e) {\n");
            sb.Append("      if ((e.ctrlKey || e.metaKey) &&\n");
            sb.Append("          e.key === ',') {\n");
            sb.Append("        e.preventDefault();\n");
            sb.Append("        try {\n");
            sb.Append("          window.chrome.webview.postMessage(\n");
            sb.Append("            'twui:open-settings');\n");
            sb.Append("        } catch (err) {}\n");
            sb.Append("      }\n");
            sb.Append("    }, true);\n");
            sb.Append("})();\n");
            return sb.ToString();
        }

        private static string ReadAsset(string name)
        {
            var asm = Assembly.GetExecutingAssembly();
            using (var s = asm.GetManifestResourceStream(name))
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                return r.ReadToEnd();
            }
        }

        // The user's exported CPT settings (cpt-settings.json
        // next to the exe, or in the state dir).
        private static void BuildSeed(out string seedJson,
                                      out string seedHash)
        {
            seedJson = "null";
            seedHash = "";
            foreach (string folder in new[]
            {
                Path.Combine(_appDir, "config"),
                _appDir, _stateDir,
            })
            {
                string path = Path.Combine(
                    folder, "cpt-settings.json");
                if (!File.Exists(path)) continue;
                try
                {
                    var ser = new JavaScriptSerializer();
                    var data = ser.Deserialize<
                        Dictionary<string, object>>(
                        File.ReadAllText(path, Encoding.UTF8));
                    object settingsObj;
                    if (!data.TryGetValue(
                            "settings", out settingsObj))
                    {
                        settingsObj = data;
                    }
                    string settingsJson =
                        SerializeSorted(settingsObj);
                    using (var sha1 = SHA1.Create())
                    {
                        byte[] h = sha1.ComputeHash(
                            Encoding.UTF8.GetBytes(settingsJson));
                        seedHash = BitConverter.ToString(h)
                            .Replace("-", "").ToLowerInvariant();
                    }
                    seedJson = "{\"enabled\":true,\"settings\":" +
                               settingsJson + "}";
                    Log("native: cpt seed from " + path);
                    return;
                }
                catch (Exception ex)
                {
                    Log("native: cpt seed failed: " +
                        ex.Message);
                }
            }
        }

        // Deterministic JSON (recursively sorted keys), used
        // both as the JS seed and as the hash input.
        private static string SerializeSorted(object value)
        {
            var ser = new JavaScriptSerializer();
            return ser.Serialize(SortValue(value));
        }

        private static object SortValue(object value)
        {
            var dict = value as Dictionary<string, object>;
            if (dict != null)
            {
                var sorted = new SortedDictionary<string, object>();
                foreach (var kv in dict)
                {
                    sorted[kv.Key] = SortValue(kv.Value);
                }
                return sorted;
            }
            var list = value as object[];
            if (list != null)
            {
                return list.Select(SortValue).ToArray();
            }
            var enumerable = value as System.Collections.ArrayList;
            if (enumerable != null)
            {
                return enumerable.Cast<object>()
                    .Select(SortValue).ToArray();
            }
            return value;
        }

        private async Task<string> GetCptScriptAsync()
        {
            string folder = Path.Combine(_stateDir, "cpt");
            string path = Path.Combine(
                folder, "script-" + CptVersion + ".js");
            if (File.Exists(path))
            {
                return File.ReadAllText(path, Encoding.UTF8);
            }
            try
            {
                ServicePointManager.SecurityProtocol |=
                    SecurityProtocolType.Tls12;
                using (var http = new HttpClient())
                {
                    http.DefaultRequestHeaders.UserAgent
                        .ParseAdd("twui");
                    byte[] zip = await http.GetByteArrayAsync(
                        CptUrl);
                    using (var ms = new MemoryStream(zip))
                    using (var archive = new ZipArchive(
                               ms, ZipArchiveMode.Read))
                    {
                        var entry = archive.GetEntry("script.js");
                        if (entry == null) return null;
                        using (var reader = new StreamReader(
                                   entry.Open(), Encoding.UTF8))
                        {
                            string js = reader.ReadToEnd();
                            Directory.CreateDirectory(folder);
                            File.WriteAllText(
                                path, js, Encoding.UTF8);
                            Log("native: cpt downloaded (" +
                                js.Length + " chars)");
                            return js;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log("native: cpt download failed: " +
                    ex.Message);
                return null;
            }
        }

        // --------------------------------------------------
        // navigation policy: the app stays on X; everything
        // else opens in the default browser
        // --------------------------------------------------
        private static bool IsXHost(string host)
        {
            return host == "x.com" || host == "twitter.com" ||
                   host.EndsWith(".x.com") ||
                   host.EndsWith(".twitter.com");
        }

        private void OnNewWindow(object sender,
            CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            OpenExternal(e.Uri);
        }

        private void OnNavStarting(object sender,
            CoreWebView2NavigationStartingEventArgs e)
        {
            Uri uri;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute,
                               out uri))
            {
                return;
            }
            if (uri.Scheme != "http" && uri.Scheme != "https")
            {
                return;
            }
            if (!IsXHost(uri.Host))
            {
                e.Cancel = true;
                OpenExternal(e.Uri);
            }
        }

        private static void OpenExternal(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(url)
                    {
                        UseShellExecute = true
                    });
            }
            catch { /* nowhere to report to */ }
        }
    }

    // Dark colors for the menu strip's dropdowns.
    internal sealed class DarkMenuColors
        : ProfessionalColorTable
    {
        private static readonly Color Bg =
            Color.FromArgb(28, 28, 28);
        private static readonly Color Sel =
            Color.FromArgb(55, 55, 55);

        public override Color ToolStripDropDownBackground
        {
            get { return Bg; }
        }
        public override Color MenuItemSelected
        {
            get { return Sel; }
        }
        public override Color MenuItemBorder
        {
            get { return Sel; }
        }
        public override Color MenuBorder
        {
            get { return Sel; }
        }
        public override Color MenuItemSelectedGradientBegin
        {
            get { return Sel; }
        }
        public override Color MenuItemSelectedGradientEnd
        {
            get { return Sel; }
        }
        public override Color MenuItemPressedGradientBegin
        {
            get { return Sel; }
        }
        public override Color MenuItemPressedGradientEnd
        {
            get { return Sel; }
        }
        public override Color ImageMarginGradientBegin
        {
            get { return Bg; }
        }
        public override Color ImageMarginGradientMiddle
        {
            get { return Bg; }
        }
        public override Color ImageMarginGradientEnd
        {
            get { return Bg; }
        }
        public override Color SeparatorDark
        {
            get { return Sel; }
        }
        public override Color SeparatorLight
        {
            get { return Sel; }
        }
    }
}
