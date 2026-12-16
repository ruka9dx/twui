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
using System.Drawing.Drawing2D;
using System.Globalization;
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
                        // The assembly name must be
                        // a plain file name: never
                        // let it walk out of the
                        // system folder.
                        if (string.IsNullOrEmpty(
                                name) ||
                            name.IndexOfAny(
                                Path
                                .GetInvalidFileNameChars())
                                >= 0 ||
                            name != Path.GetFileName(
                                name))
                        {
                            return null;
                        }
                        string path = Path.Combine(
                            systemDir, name + ".dll");
                        string fullSystem =
                            Path.GetFullPath(
                                systemDir)
                            .TrimEnd(
                                Path
                                .DirectorySeparatorChar,
                                Path
                                .AltDirectorySeparatorChar)
                            + Path
                                .DirectorySeparatorChar;
                        if (!Path.GetFullPath(path)
                                .StartsWith(
                                    fullSystem,
                                    StringComparison
                                        .OrdinalIgnoreCase))
                        {
                            return null;
                        }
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

    // twui's own (non-CPT) preferences, edited on the
    // preferences window's General page and stored as
    // a tiny JSON file in the state folder. Few enough
    // values that load/save are deliberately simple:
    // the file is written by hand and read back by
    // looking for the values.
    internal sealed class AppSettings
    {
        public bool CheckUpdatesOnStartup = true;
        public int ZoomPercent = 100;
        // "fixed": always save into DownloadDir.
        // "ask": a save dialog for every file.
        public string DownloadMode = "fixed";
        // "" means the user's Downloads folder.
        public string DownloadDir = "";
        // How much of the tweet id goes into
        // download file names: "short" (last 6
        // digits), "full" or "none". Chosen by the
        // user in the download preferences.
        public string FileNameId = "short";
        // How the preferences window presents
        // itself: "overlay" (centered over a dim
        // shade, click outside or Esc to dismiss)
        // or "window" (a normal movable window).
        public string PrefsStyle = "overlay";
        // Preferences window size preset:
        // "small", "medium" or "large", chosen in
        // the general preferences and applied
        // immediately.
        public string PrefsSize = "medium";
        // UI language for twui's own chrome:
        // "ja", "en" or "ko".
        public string Language = "ja";
        // Accent color as "#RRGGBB".
        public string AccentColor = "#1D9BF0";
        public string FontFamily = "";
        public string FavoriteFonts = "";
        public int NavSpacing = 48;
        // "x,y,width,height,maximized" of the main
        // window, or "" when never captured. The
        // bounds memory itself is always on (no
        // setting; the user asked for it that way).
        public string WindowBounds = "";
        // Suspend the WebView (freeing most of
        // its memory) while the window is
        // minimized; it resumes on restore.
        public bool SuspendOnMinimize = true;
        // Keep the main window above other
        // windows (ながら見用).
        public bool AlwaysOnTop = false;
        // Main window opacity, 40–100.
        public int OpacityPercent = 100;
        // Open clicked images in twui's own
        // viewer instead of X's.
        public bool ImageViewer = true;
        // Local bookmark folders: a folder
        // button on every tweet, saved on this
        // PC only (see Bookmarks.cs).
        public bool LocalBookmarks = true;
        // Download a saved tweet's photos and
        // videos alongside it, so they stay
        // viewable after the original is gone.
        public bool BookmarkSaveMedia = true;
        // Clicking a saved tweet in the
        // bookmarks window opens the in-window
        // media viewer (true) or the original
        // tweet (false).
        public bool BookmarkClickViewer = true;
        // Bookmarks window list style: false
        // is the detailed rows, true the
        // big-thumbnail gallery. Sort is by
        // date added, descending unless
        // BookmarkSortAsc.
        public bool BookmarkGallery = false;
        public bool BookmarkSortAsc = false;
        // Bookmarks window presentation, like
        // the preferences: "overlay" is
        // centred on the main window (click
        // outside or Esc closes), "window" is
        // a normal movable window. Size
        // preset applies to the overlay.
        public string BookmarkStyle = "window";
        public string BookmarkSize = "medium";

        private const string FileName =
            "app-settings.json";

        // Settings are proper JSON: string values
        // may contain spaces (a download folder,
        // a font family), so the file is parsed,
        // never whitespace-stripped. Files written
        // by older builds were not escaped (a raw
        // "C:\Users\..." is not valid JSON), so a
        // parse failure falls back to a tolerant
        // scan that still preserves spaces inside
        // string values and keeps unknown
        // backslash sequences (path separators)
        // intact.
        private const int MaxSettingsBytes =
            1024 * 1024;

        public static AppSettings Load(string stateDir)
        {
            var settings = new AppSettings();
            try
            {
                string path = Path.Combine(
                    stateDir, FileName);
                if (!File.Exists(path) ||
                    new FileInfo(path).Length >
                        MaxSettingsBytes)
                {
                    return settings;
                }
                string text = File.ReadAllText(
                    path, Encoding.UTF8);
                Dictionary<string, object> dict =
                    null;
                try
                {
                    dict = new JavaScriptSerializer
                    {
                        MaxJsonLength =
                            MaxSettingsBytes,
                    }.Deserialize<
                        Dictionary<string, object>>(
                            text);
                }
                catch { dict = null; }
                settings.CheckUpdatesOnStartup =
                    GetBool(dict, text,
                        "checkUpdatesOnStartup",
                        true);
                settings.WindowBounds =
                    GetString(dict, text,
                        "windowBounds");
                int zoom = GetInt(dict, text,
                    "zoomPercent", -1);
                if (zoom >= 50 && zoom <= 200)
                {
                    settings.ZoomPercent = zoom;
                }
                string dlMode = GetString(
                    dict, text, "downloadMode");
                if (dlMode == "ask" ||
                    dlMode == "fixed")
                {
                    settings.DownloadMode = dlMode;
                }
                settings.DownloadDir =
                    GetString(dict, text,
                        "downloadDir");
                string fnId = GetString(
                    dict, text, "fileNameId");
                if (fnId == "full" ||
                    fnId == "none" ||
                    fnId == "short")
                {
                    settings.FileNameId = fnId;
                }
                string pStyle = GetString(
                    dict, text, "prefsStyle");
                if (pStyle == "window" ||
                    pStyle == "overlay")
                {
                    settings.PrefsStyle = pStyle;
                }
                string pSize = GetString(
                    dict, text, "prefsSize");
                if (pSize == "small" ||
                    pSize == "medium" ||
                    pSize == "large")
                {
                    settings.PrefsSize = pSize;
                }
                string bStyle = GetString(
                    dict, text, "bookmarkStyle");
                if (bStyle == "window" ||
                    bStyle == "overlay")
                {
                    settings.BookmarkStyle =
                        bStyle;
                }
                string bSize = GetString(
                    dict, text, "bookmarkSize");
                if (bSize == "small" ||
                    bSize == "medium" ||
                    bSize == "large")
                {
                    settings.BookmarkSize =
                        bSize;
                }
                string lang = GetString(
                    dict, text, "language");
                if (lang == "en" || lang == "ko" ||
                    lang == "ja")
                {
                    settings.Language = lang;
                }
                settings.FontFamily =
                    GetString(dict, text,
                        "fontFamily");
                settings.FavoriteFonts =
                    GetString(dict, text,
                        "favoriteFonts");
                int navSp = GetInt(dict, text,
                    "navSpacing", -1);
                if (navSp >= 32 && navSp <= 80)
                {
                    settings.NavSpacing = navSp;
                }
                string accent = GetString(
                    dict, text, "accentColor");
                if (Theme.IsValidHex(accent))
                {
                    settings.AccentColor = accent;
                }
                settings.SuspendOnMinimize =
                    GetBool(dict, text,
                        "suspendOnMinimize", true);
                settings.AlwaysOnTop =
                    GetBool(dict, text,
                        "alwaysOnTop", false);
                int opacity = GetInt(dict, text,
                    "opacityPercent", -1);
                if (opacity >= 40 &&
                    opacity <= 100)
                {
                    settings.OpacityPercent =
                        opacity;
                }
                settings.ImageViewer =
                    GetBool(dict, text,
                        "imageViewer", true);
                settings.LocalBookmarks =
                    GetBool(dict, text,
                        "localBookmarks", true);
                settings.BookmarkSaveMedia =
                    GetBool(dict, text,
                        "bookmarkSaveMedia", true);
                settings.BookmarkClickViewer =
                    GetBool(dict, text,
                        "bookmarkClickViewer",
                        true);
                settings.BookmarkGallery =
                    GetBool(dict, text,
                        "bookmarkGallery", false);
                settings.BookmarkSortAsc =
                    GetBool(dict, text,
                        "bookmarkSortAsc", false);
            }
            catch { /* defaults apply */ }
            return settings;
        }

        private static bool GetBool(
            Dictionary<string, object> dict,
            string text, string key, bool fallback)
        {
            if (dict != null)
            {
                object value;
                if (dict.TryGetValue(key, out value) &&
                    value is bool)
                {
                    return (bool)value;
                }
                return fallback;
            }
            return ExtractBool(text, key, fallback);
        }

        private static int GetInt(
            Dictionary<string, object> dict,
            string text, string key, int fallback)
        {
            if (dict != null)
            {
                object value;
                if (dict.TryGetValue(key, out value) &&
                    value != null)
                {
                    try
                    {
                        return Convert.ToInt32(value);
                    }
                    catch { return fallback; }
                }
                return fallback;
            }
            return ExtractInt(text, key, fallback);
        }

        private static string GetString(
            Dictionary<string, object> dict,
            string text, string key)
        {
            if (dict != null)
            {
                object value;
                if (dict.TryGetValue(key, out value))
                {
                    string result =
                        value as string ?? "";
                    // An old unescaped file can
                    // still parse as JSON when
                    // every backslash happens to
                    // form a valid escape
                    // ("C:\new\folder" -> newline
                    // + form feed). No settings
                    // string legitimately holds
                    // control characters, so fall
                    // back to the tolerant scan,
                    // which keeps the backslashes.
                    foreach (char c in result)
                    {
                        if (c < ' ')
                        {
                            string legacy =
                                ExtractString(
                                    text, key);
                            return legacy.Length > 0
                                ? legacy : result;
                        }
                    }
                    return result;
                }
                return "";
            }
            return ExtractString(text, key);
        }

        // Index of a legacy value: after
        // "key" and its colon, skipping any
        // whitespace around the colon. -1 when
        // absent. (Whitespace inside the value
        // itself is never touched.)
        private static int FindValueStart(
            string text, string key)
        {
            string marker = "\"" + key + "\"";
            int start = text.IndexOf(
                marker, StringComparison.Ordinal);
            if (start < 0) return -1;
            int colon = text.IndexOf(
                ':', start + marker.Length);
            if (colon < 0) return -1;
            int i = colon + 1;
            while (i < text.Length &&
                char.IsWhiteSpace(text[i]))
            {
                i++;
            }
            return i;
        }

        private static bool ExtractBool(
            string text, string key, bool fallback)
        {
            int start = FindValueStart(text, key);
            if (start < 0) return fallback;
            if (string.Compare(text, start,
                    "true", 0, 4,
                    StringComparison.Ordinal) == 0)
            {
                return true;
            }
            if (string.Compare(text, start,
                    "false", 0, 5,
                    StringComparison.Ordinal) == 0)
            {
                return false;
            }
            return fallback;
        }

        private static int ExtractInt(
            string text, string key, int fallback)
        {
            int start = FindValueStart(text, key);
            if (start < 0) return fallback;
            int end = start;
            if (end < text.Length &&
                text[end] == '-')
            {
                end++;
            }
            int digitsStart = end;
            while (end < text.Length &&
                char.IsDigit(text[end]))
            {
                end++;
            }
            if (end == digitsStart) return fallback;
            int value;
            if (!int.TryParse(
                text.Substring(start, end - start),
                out value))
            {
                return fallback;
            }
            return value;
        }

        private static string ExtractString(
            string text, string key)
        {
            int start = FindValueStart(text, key);
            if (start < 0 ||
                start >= text.Length ||
                text[start] != '"')
            {
                return "";
            }
            var sb = new StringBuilder();
            for (int i = start + 1;
                i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"')
                {
                    return sb.ToString();
                }
                if (c == '\\' &&
                    i + 1 < text.Length)
                {
                    char next = text[i + 1];
                    // Only the escapes an old
                    // unescaped file can be
                    // unambiguous about are
                    // decoded; anything else
                    // (e.g. the "\U" in
                    // "C:\Users" or the "\n" in
                    // "C:\new") is a path
                    // separator plus a letter
                    // and is kept as written.
                    if (next == '"' ||
                        next == '\\' ||
                        next == '/')
                    {
                        sb.Append(next);
                        i++;
                        continue;
                    }
                    sb.Append(c);
                    continue;
                }
                sb.Append(c);
            }
            return "";
        }

        // A JSON string literal for a settings
        // value, quotes included. Backslashes
        // (paths), quotes and control characters
        // are escaped so the value round-trips
        // exactly, spaces and all.
        private static string JsonEscape(
            string value)
        {
            if (value == null) value = "";
            var sb = new StringBuilder();
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < ' ')
                        {
                            sb.Append("\\u");
                            sb.Append(
                                ((int)c).ToString(
                                    "x4",
                                    CultureInfo
                                        .InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        // Parse WindowBounds into a rectangle plus a
        // maximized flag. False when absent/invalid.
        public bool TryGetBounds(
            out Rectangle bounds, out bool maximized)
        {
            bounds = Rectangle.Empty;
            maximized = false;
            if (string.IsNullOrEmpty(WindowBounds))
            {
                return false;
            }
            string[] parts = WindowBounds.Split(',');
            if (parts.Length != 5) return false;
            int x, y, w, h, m;
            if (!int.TryParse(parts[0], out x) ||
                !int.TryParse(parts[1], out y) ||
                !int.TryParse(parts[2], out w) ||
                !int.TryParse(parts[3], out h) ||
                !int.TryParse(parts[4], out m))
            {
                return false;
            }
            if (w < 400 || h < 300) return false;
            bounds = new Rectangle(x, y, w, h);
            maximized = m != 0;
            return true;
        }

        public void Save(string stateDir)
        {
            try
            {
                Directory.CreateDirectory(stateDir);
                File.WriteAllText(
                    Path.Combine(stateDir, FileName),
                    "{\n  \"checkUpdatesOnStartup\": " +
                    (CheckUpdatesOnStartup
                        ? "true" : "false") +
                    ",\n  \"zoomPercent\": " +
                    ZoomPercent +
                    ",\n  \"downloadMode\": " +
                    JsonEscape(DownloadMode) +
                    ",\n  \"downloadDir\": " +
                    JsonEscape(DownloadDir) +
                    ",\n  \"fileNameId\": " +
                    JsonEscape(FileNameId) +
                    ",\n  \"prefsStyle\": " +
                    JsonEscape(PrefsStyle) +
                    ",\n  \"prefsSize\": " +
                    JsonEscape(PrefsSize) +
                    ",\n  \"bookmarkStyle\": " +
                    JsonEscape(BookmarkStyle) +
                    ",\n  \"bookmarkSize\": " +
                    JsonEscape(BookmarkSize) +
                    ",\n  \"language\": " +
                    JsonEscape(Language) +
                    ",\n  \"fontFamily\": " +
                    JsonEscape(FontFamily) +
                    ",\n  \"favoriteFonts\": " +
                    JsonEscape(FavoriteFonts) +
                    ",\n  \"navSpacing\": " +
                    NavSpacing +
                    ",\n  \"accentColor\": " +
                    JsonEscape(AccentColor) +
                    ",\n  \"suspendOnMinimize\": " +
                    (SuspendOnMinimize
                        ? "true" : "false") +
                    ",\n  \"alwaysOnTop\": " +
                    (AlwaysOnTop
                        ? "true" : "false") +
                    ",\n  \"opacityPercent\": " +
                    OpacityPercent +
                    ",\n  \"imageViewer\": " +
                    (ImageViewer
                        ? "true" : "false") +
                    ",\n  \"localBookmarks\": " +
                    (LocalBookmarks
                        ? "true" : "false") +
                    ",\n  \"bookmarkSaveMedia\": " +
                    (BookmarkSaveMedia
                        ? "true" : "false") +
                    ",\n  \"bookmarkClickViewer\": " +
                    (BookmarkClickViewer
                        ? "true" : "false") +
                    ",\n  \"bookmarkGallery\": " +
                    (BookmarkGallery
                        ? "true" : "false") +
                    ",\n  \"bookmarkSortAsc\": " +
                    (BookmarkSortAsc
                        ? "true" : "false") +
                    ",\n  \"windowBounds\": " +
                    JsonEscape(WindowBounds) +
                    "\n}\n",
                    Encoding.UTF8);
            }
            catch { /* best-effort */ }
        }
    }

    internal sealed class MainForm : Form
    {
        private const string CptVersion = "4.99.8";
        private const string CptUrl =
            "https://github.com/insin/control-panel-for-twitter" +
            "/releases/download/v" + CptVersion +
            "/control_panel_for_twitter-" + CptVersion +
            ".mv3.zip";

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(
            IntPtr hwnd, int attr, ref int value, int size);

        [System.Runtime.InteropServices
            .DllImport("user32.dll")]
        private static extern int
            GetSystemMetrics(int index);

        [System.Runtime.InteropServices
            .DllImport("user32.dll")]
        private static extern bool
            IsZoomed(IntPtr hwnd);

        [System.Runtime.InteropServices
            .DllImport("user32.dll")]
        private static extern bool
            SetWindowPos(IntPtr hwnd,
                IntPtr insertAfter, int x, int y,
                int cx, int cy, uint flags);

        [System.Runtime.InteropServices
            .DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [System.Runtime.InteropServices
            .DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr hwnd, int msg, IntPtr wParam,
            IntPtr lParam);

        // The custom title bar's height. (The
        // form looks borderless but keeps its
        // caption styles — see CreateParams —
        // and strips the non-client area in
        // WM_NCCALCSIZE, so Aero Snap and the
        // native resize borders keep working.)
        private const int TitleBarHeight = 40;

        private Panel _titleBar;
        // Page-requested fullscreen (the
        // video viewer's fullscreen button,
        // X's own player): WebView2 only
        // reports it — the host window has
        // to do the actual fullscreening.
        private bool _pageFullscreen;
        private bool _maximizedFrameNudged;
        private bool _fsDlWasVisible;
        private Rectangle _fsPrevBounds;
        private FormWindowState _fsPrevState;
        private CaptionButton _captionMin;
        private CaptionButton _captionMax;
        private CaptionButton _captionClose;

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr
            CreateRoundRectRgn(int x1, int y1,
                int x2, int y2, int cx, int cy);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr
            CreateEllipticRgn(int x1, int y1,
                int x2, int y2);

        private readonly WebView2 _web = new WebView2();
        // Dim backdrop for the overlay-style
        // preferences; null while it is closed.
        private Form _shade;
        // Chrome buttons that live in the
        // custom title bar: reload, settings
        // and (right of settings) bookmarks.
        private ReloadButton _reloadBtn;
        private Button _settingsBtn;
        private Button _bookmarksBtn;
        // Local bookmark folders and their
        // window (see Bookmarks.cs).
        private BookmarkStore _bookmarkStore;
        private BookmarksForm _bookmarksForm;
        private static string _appDir;
        private static string _stateDir;
        private bool _revealed;
        private string _injectScript;
        private bool _restoreMaximized;
        private readonly AppSettings _appSettings;
        // Startup loading indicator: a small bar in
        // the centre of the window, shown until the
        // first page is revealed (the WebView stays
        // hidden until then, so without it the window
        // is just black for a second or two).
        private Panel _loading;
        private Panel _loadingSeg;
        // Set when initialization fails: the
        // reveal paths must not then show the
        // (blank) WebView, and the error label
        // replaces the loading bar.
        private bool _initFailed;
        private Label _initError;
        private Timer _loadingTimer;
        private int _loadingPos;
        // Media downloads: the tweet media the host
        // sniffed from the page's API responses, the
        // download queue, and the progress overlay in
        // the window's top-right corner.
        private readonly
            Dictionary<string, TweetMedia> _mediaCache =
                new Dictionary<string, TweetMedia>();
        private readonly
            Dictionary<string, string> _userNames =
                new Dictionary<string, string>();
        private DownloadManager _downloader;
        private Panel _dlPanel;
        private FlowLayoutPanel _dlRows;
        private Timer _dlHideTimer;
        private readonly
            Dictionary<DownloadJob, DlRow> _dlRowByJob =
                new Dictionary<DownloadJob, DlRow>();

        private sealed class DlRow
        {
            public Panel Row;
            public Label Label;
            public Panel Fill;
            public Panel Track;
        }
        private SettingsForm _settingsForm;
        private PreferencesForm _preferencesForm;
        private AboutForm _aboutForm;

        // No focus rectangles anywhere: buttons
        // here are app-drawn chrome, and the
        // dotted/solid focus frame read as random
        // emphasis on the close glyph and friends.
        protected override bool ShowFocusCues
        {
            get { return false; }
        }

        public MainForm()
        {
            _appDir = Path.GetDirectoryName(
                Assembly.GetExecutingAssembly().Location);
            _stateDir = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "twui");
            // A reset requested from the preferences
            // (General page) wipes the whole state
            // folder — profile, login, every setting —
            // before anything reads it. The flag was
            // written by the previous run just before
            // it exited, because the profile files
            // are locked while the app runs.
            try
            {
                if (Path.IsPathRooted(_stateDir) &&
                    File.Exists(Path.Combine(
                    _stateDir, "reset-pending.txt")))
                {
                    Directory.Delete(_stateDir, true);
                    Log("native: profile reset done");
                }
            }
            catch { /* best-effort */ }
            _appSettings = AppSettings.Load(_stateDir);
            _bookmarkStore =
                BookmarkStore.Load(_stateDir);
            Loc.Current = _appSettings.Language;
            Theme.Set(_appSettings.AccentColor);
            ApplyWindowSettings();

            Text = "twui";
            BackColor = Color.Black;
            // No system title bar: a slim custom
            // one is built below (Discord-style),
            // black like the page so it reads as
            // part of the app.
            FormBorderStyle = FormBorderStyle.None;
            MinimumSize = new Size(480, 360);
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
            // On a scaled laptop display the
            // working area can be smaller than
            // the default size; centring an
            // oversized window buries the title
            // bar above the screen. Clamp to
            // the working area.
            var workArea = Screen.PrimaryScreen
                .WorkingArea;
            ClientSize = new Size(
                Math.Min(ClientSize.Width,
                    workArea.Width - 40),
                Math.Min(ClientSize.Height,
                    workArea.Height - 40));
            StartPosition = FormStartPosition.CenterScreen;
            // Restore the last window size/position
            // (always remembered; there is no toggle).
            Rectangle savedBounds;
            bool savedMaximized;
            if (_appSettings.TryGetBounds(
                    out savedBounds,
                    out savedMaximized) &&
                IsOnScreen(savedBounds))
            {
                // A saved rect that covers a whole
                // screen is a maximized window's rect
                // (it extends past the edges), however
                // it got saved; treating it as normal
                // bounds would bury the title bar
                // above the screen. Restore it as
                // maximized instead, with a sane
                // normal rect underneath.
                if (CoversScreen(savedBounds))
                {
                    savedMaximized = true;
                    savedBounds = InsetBounds(
                        savedBounds);
                }
                // Keep the restored rect inside
                // its monitor's working area, so
                // bounds saved on a bigger or
                // differently scaled display
                // cannot bury the title bar.
                var wa = Screen
                    .FromRectangle(savedBounds)
                    .WorkingArea;
                savedBounds.Width = Math.Min(
                    savedBounds.Width, wa.Width);
                savedBounds.Height = Math.Min(
                    savedBounds.Height, wa.Height);
                savedBounds.X = Math.Max(wa.Left,
                    Math.Min(savedBounds.X,
                        wa.Right -
                            savedBounds.Width));
                savedBounds.Y = Math.Max(wa.Top,
                    Math.Min(savedBounds.Y,
                        wa.Bottom -
                            savedBounds.Height));
                StartPosition =
                    FormStartPosition.Manual;
                Bounds = savedBounds;
                // Maximizing in the constructor does
                // not stick reliably; OnLoad applies
                // it once the window exists.
                _restoreMaximized = savedMaximized;
                Log("native: bounds restored " +
                    savedBounds + " max=" +
                    savedMaximized);
            }
            // Keep the saved bounds current as the
            // window moves and when it closes.
            ResizeEnd += (s, e) => CaptureBounds();
            Resize += (s, e) => { if (WindowState == FormWindowState.Maximized) CaptureBounds(); };
            FormClosing += (s, e) => CaptureBounds();
            try
            {
                // Taskbar icon from the embedded
                // .ico (proper multi-size), not
                // the exe file: builds where the
                // exe icon was missing left the
                // taskbar button blank.
                var asm = typeof(MainForm)
                    .Assembly;
                using (var stream = asm
                    .GetManifestResourceStream(
                        "twui.ico"))
                {
                    if (stream != null)
                    {
                        Icon = new Icon(stream,
                            new Size(64, 64));
                    }
                }
            }
            catch { /* icon is cosmetic */ }

            _web.DefaultBackgroundColor = Color.Black;
            // Stay hidden until the first page has loaded
            // with the injections applied (no flash of the
            // unmodified UI); a fallback timer in InitAsync
            // reveals the view anyway after a few seconds.
            _web.Visible = false;
            Controls.Add(_web);

            // Startup loading bar (see the field
            // comment). A thin track with an accent
            // segment sliding across it; real progress
            // is not measurable here (WebView2 start +
            // first navigation + CPT applying), so it
            // is indeterminate.
            _loadingSeg = new Panel
            {
                Width = 54,
                Height = 4,
                BackColor = Theme.Accent,
                Location = new Point(0, 0),
            };
            _loading = new Panel
            {
                Width = 180,
                Height = 4,
                BackColor =
                    Color.FromArgb(47, 51, 54),
            };
            _loading.Controls.Add(_loadingSeg);
            Controls.Add(_loading);
            _loading.BringToFront();
            _loadingPos = -54;
            _loadingTimer = new Timer
            {
                Interval = 30,
            };
            _loadingTimer.Tick += (s, e) =>
            {
                _loadingPos += 6;
                if (_loadingPos > _loading.Width)
                {
                    _loadingPos = -_loadingSeg.Width;
                }
                _loadingSeg.Location =
                    new Point(_loadingPos, 0);
            };
            _loadingTimer.Start();
            _initError = new Label
            {
                Visible = false,
                ForeColor =
                    Color.FromArgb(231, 233, 234),
                Font = new Font(
                    "Yu Gothic UI", 11f),
                TextAlign =
                    ContentAlignment.MiddleCenter,
                AutoSize = false,
            };
            Controls.Add(_initError);

            // Download progress overlay (top-right).
            // Hidden until the first download starts;
            // rows are added per file and the panel
            // fades out a few seconds after the queue
            // drains.
            _dlRows = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection =
                    FlowDirection.TopDown,
                WrapContents = false,
                BackColor =
                    Color.FromArgb(20, 20, 25),
                Padding = new Padding(6),
                Margin = Padding.Empty,
            };
            _dlPanel = new Panel
            {
                Width = 324,
                Height = 60,
                BackColor =
                    Color.FromArgb(20, 20, 25),
                Visible = false,
            };
            _dlPanel.Controls.Add(_dlRows);
            Controls.Add(_dlPanel);
            _dlHideTimer = new Timer
            {
                Interval = 2600,
            };
            _dlHideTimer.Tick += (s, e) =>
            {
                _dlHideTimer.Stop();
                _dlRows.Controls.Clear();
                _dlRowByJob.Clear();
                _dlPanel.Visible = false;
            };
            _downloader = new DownloadManager(this);
            _downloader.JobStarted += OnDlStarted;
            _downloader.JobProgress += OnDlProgress;
            _downloader.JobFinished += OnDlFinished;
            _downloader.QueueDrained += () =>
            {
                _dlHideTimer.Stop();
                _dlHideTimer.Start();
            };

            // The reload and settings buttons;
            // both move into the custom title
            // bar when it is built below.
            _reloadBtn = new ReloadButton
            {
                Size = new Size(34, 34),
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            // A full circle.
            _reloadBtn.Region = Region.FromHrgn(
                CreateEllipticRgn(0, 0,
                    _reloadBtn.Width + 1,
                    _reloadBtn.Height + 1));
            _reloadBtn.Click += (s, e) =>
            {
                _reloadBtn.StartSpin();
                try
                {
                    _web.CoreWebView2.Reload();
                }
                catch
                {
                    // Not ready yet: no load is
                    // coming, so don't spin.
                    _reloadBtn.StopSpin();
                }
            };

            _settingsBtn = new RoundButton
            {
                Text = Loc.T("設定"),
                Font = new Font("Yu Gothic UI", 11f),
                Size = new Size(116, 36),
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            try
            {
                using (var gear = SettingsForm
                    .GearBitmap(Theme.Accent))
                {
                    ((RoundButton)_settingsBtn)
                        .GlyphImage = new Bitmap(
                            gear, new Size(18, 18));
                }
            }
            catch { /* text-only is fine */ }
            // A pill: corner radius = full height.
            _settingsBtn.Region = Region.FromHrgn(
                CreateRoundRectRgn(0, 0,
                    _settingsBtn.Width + 1,
                    _settingsBtn.Height + 1,
                    _settingsBtn.Height,
                    _settingsBtn.Height));
            _settingsBtn.Click +=
                (s, e) => OpenPreferences();

            // Local bookmarks, right of the
            // settings button; hidden entirely
            // when the feature is off.
            _bookmarksBtn = new RoundButton
            {
                Text = Loc.T("ブックマーク"),
                Font = new Font("Yu Gothic UI", 11f),
                Size = new Size(158, 36),
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
                Visible = _appSettings
                    .LocalBookmarks,
            };
            try
            {
                using (var folder = BookmarkStore
                    .FolderBitmap(Theme.Accent))
                {
                    ((RoundButton)_bookmarksBtn)
                        .GlyphImage = new Bitmap(
                            folder,
                            new Size(18, 18));
                }
            }
            catch { /* text-only is fine */ }
            _bookmarksBtn.Region = Region.FromHrgn(
                CreateRoundRectRgn(0, 0,
                    _bookmarksBtn.Width + 1,
                    _bookmarksBtn.Height + 1,
                    _bookmarksBtn.Height,
                    _bookmarksBtn.Height));
            _bookmarksBtn.Click +=
                (s, e) => OpenBookmarks();

            // The custom title bar: icon +
            // wordmark on the left (the drag
            // area), the three caption buttons
            // on the right. Black, like the
            // page, so it blends in.
            _titleBar = new Panel
            {
                BackColor = Color.Black,
                Height = TitleBarHeight,
            };
            var titleIcon = new PictureBox
            {
                Size = new Size(30, 30),
                Location = new Point(20, 5),
                SizeMode =
                    PictureBoxSizeMode.Zoom,
            };
            try
            {
                var asm = typeof(MainForm)
                    .Assembly;
                using (var s = asm
                    .GetManifestResourceStream(
                        "twui-icon.png"))
                {
                    if (s != null)
                    {
                        titleIcon.Image =
                            new Bitmap(
                                Image.FromStream(
                                    s));
                    }
                }
            }
            catch { /* icon is cosmetic */ }
            // The wordmark: a pre-rendered logo
            // image in the icon's own design —
            // rounded letterforms in its cyan,
            // with the same soft glow. (A plain
            // label next to the icon read as
            // system text, not as a logo.)
            Control titleText;
            PictureBox wordmark = null;
            try
            {
                var asm = typeof(MainForm)
                    .Assembly;
                using (var s = asm
                    .GetManifestResourceStream(
                        "wordmark.png"))
                {
                    if (s != null)
                    {
                        wordmark =
                            new PictureBox
                            {
                                Image =
                                    new Bitmap(
                                        Image
                                        .FromStream(
                                            s)),
                                SizeMode =
                                    PictureBoxSizeMode
                                        .Zoom,
                                Location =
                                    new Point(
                                        60, 11),
                                Size =
                                    new Size(
                                        60, 26),
                            };
                    }
                }
            }
            catch { /* fall back to the label */ }
            if (wordmark != null)
            {
                titleText = wordmark;
            }
            else
            {
                titleText = new Label
                {
                    Text = "twui",
                    ForeColor = Color.FromArgb(
                        231, 233, 234),
                    Font = new Font(
                        "Yu Gothic UI", 14f,
                        FontStyle.Bold),
                    Location = new Point(60, 0),
                    Size = new Size(
                        64, TitleBarHeight),
                    TextAlign =
                        ContentAlignment
                            .MiddleLeft,
                };
            }
            _captionMin = new CaptionButton(
                CaptionGlyph.Minimize);
            _captionMax = new CaptionButton(
                CaptionGlyph.Maximize);
            _captionClose = new CaptionButton(
                CaptionGlyph.Close);
            _captionMin.Click += (s, e) =>
                WindowState =
                    FormWindowState.Minimized;
            _captionMax.Click +=
                (s, e) => ToggleMaximize();
            _captionClose.Click +=
                (s, e) => Close();
            _titleBar.Controls.Add(titleIcon);
            _titleBar.Controls.Add(titleText);
            _titleBar.Controls.Add(_reloadBtn);
            _titleBar.Controls.Add(_settingsBtn);
            _titleBar.Controls.Add(_bookmarksBtn);
            Controls.Add(_captionMin);
            Controls.Add(_captionMax);
            Controls.Add(_captionClose);
            _titleBar.MouseDown +=
                OnTitleBarMouseDown;
            titleText.MouseDown +=
                OnTitleBarMouseDown;
            titleIcon.MouseDown +=
                OnTitleBarMouseDown;
            Controls.Add(_titleBar);
            _titleBar.BringToFront();
            _captionMin.BringToFront();
            _captionMax.BringToFront();
            _captionClose.BringToFront();

            LayoutTitleBar();
            LayoutWeb();
            CenterLoading();
            LayoutDlPanel();
            Resize += (s, e) =>
            {
                LayoutTitleBar();
                LayoutWeb();
                CenterLoading();
                LayoutDlPanel();
                EnsureMaximizedFrame();
                UpdateSuspendState();
            };
            Load += OnLoad;
        }

        private void LayoutTitleBar()
        {
            if (_titleBar == null) return;
            int edge = WindowState == FormWindowState.Normal ? 6 : 0;
            _titleBar.SetBounds(edge, edge,
                ClientSize.Width - edge * 2,
                TitleBarHeight);
            // Left cluster: reload and settings
            // sit right of the wordmark,
            // vertically centered in the bar.
            _reloadBtn.Location = new Point(
                134,
                (TitleBarHeight -
                    _reloadBtn.Height) / 2);
            _settingsBtn.Location = new Point(
                178,
                (TitleBarHeight -
                    _settingsBtn.Height) / 2);
            if (_bookmarksBtn != null)
            {
                _bookmarksBtn.Location =
                    new Point(288,
                        (TitleBarHeight -
                            _bookmarksBtn.Height)
                            / 2);
            }
            int w = ClientSize.Width;
            int top = 0;
            _captionClose.SetBounds(
                w - 46, top, 46, TitleBarHeight - top);
            _captionMax.SetBounds(
                w - 92, top, 46, TitleBarHeight - top);
            _captionMin.SetBounds(
                w - 138, top, 46, TitleBarHeight - top);
            _captionMax.Glyph =
                WindowState ==
                    FormWindowState.Maximized
                    ? CaptionGlyph.Restore
                    : CaptionGlyph.Maximize;
        }

        // Dragging the custom title bar moves
        // the window through the real caption
        // code path (so snap and the
        // drag-from-maximized restore come
        // free); a double-click toggles
        // maximize; the top few pixels resize
        // instead.
        private void OnTitleBarMouseDown(
            object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            if (e.Clicks >= 2)
            {
                ToggleMaximize();
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1,
                (IntPtr)2, IntPtr.Zero);
        }

        private void ToggleMaximize()
        {
            WindowState =
                WindowState ==
                    FormWindowState.Maximized
                    ? FormWindowState.Normal
                    : FormWindowState.Maximized;
        }

        // The window LOOKS borderless but
        // keeps the standard caption styles:
        // without WS_CAPTION the system refuses
        // Aero Snap (drag-to-top maximize,
        // Win+arrows), and without
        // WS_THICKFRAME the native resize
        // borders go away. The visible frame
        // is stripped in WM_NCCALCSIZE below,
        // so nothing of them is ever drawn.
        protected override void
            OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Push the icon to the window
            // explicitly, both sizes. The
            // Icon property alone left the
            // taskbar button blank on some
            // builds, so do not rely on it.
            try
            {
                if (Icon != null)
                {
                    SendMessage(Handle, 0x0080,
                        (IntPtr)1,
                        Icon.Handle);
                    SendMessage(Handle, 0x0080,
                        IntPtr.Zero,
                        Icon.Handle);
                    Log("native: icon set " +
                        Icon.Size);
                }
                else
                {
                    Log("native: icon missing");
                }
            }
            catch (Exception ex)
            {
                Log("native: icon failed " +
                    ex.Message);
            }
        }

        protected override CreateParams
            CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |=
                    0x00C00000 |  // WS_CAPTION
                    0x00040000 |  // WS_THICKFRAME
                    0x00080000 |  // WS_SYSMENU
                    0x00020000 |  // WS_MINIMIZEBOX
                    0x00010000;   // WS_MAXIMIZEBOX
                return cp;
            }
        }

        // Once the window has settled into
        // the maximized state, force one
        // non-client recalculation. The client
        // rect is decided during the maximize
        // transition, when the frame inset in
        // WM_NCCALCSIZE can still be missed;
        // SWP_FRAMECHANGED makes Windows ask
        // again now that IsZoomed is stable,
        // so the page ends up exactly on the
        // visible area. Guarded so the resize
        // caused by the recalculation itself
        // does not retrigger it.
        private void EnsureMaximizedFrame()
        {
            if (WindowState !=
                FormWindowState.Maximized)
            {
                _maximizedFrameNudged = false;
                return;
            }
            if (_maximizedFrameNudged) return;
            _maximizedFrameNudged = true;
            try
            {
                SetWindowPos(Handle, IntPtr.Zero,
                    0, 0, 0, 0,
                    0x0001 |  // SWP_NOSIZE
                    0x0002 |  // SWP_NOMOVE
                    0x0004 |  // SWP_NOZORDER
                    0x0020);  // SWP_FRAMECHANGED
            }
            catch { /* cosmetic */ }
        }

        protected override void WndProc(
            ref Message m)
        {
            if (m.Msg == 0x83)
            {
                // WM_NCCALCSIZE: declare the
                // whole window rect to be client
                // area, so the caption and frame
                // the styles above would draw
                // take no space. When maximized
                // the window rect overhangs the
                // screen by the frame thickness;
                // inset by that much so the page
                // lands exactly on the visible
                // area instead of being clipped.
                // The maximized test uses
                // IsZoomed, not the WindowState
                // property: during the maximize
                // transition itself the property
                // still reports the old state, so
                // the inset was skipped exactly
                // when the client rect was being
                // decided, and the page stayed
                // clipped by the frame thickness
                // (most visible as the page
                // scrollbar hanging half off the
                // right edge of the screen).
                try
                {
                    if (IsZoomed(Handle))
                    {
                        int frame =
                            GetSystemMetrics(32) +
                            GetSystemMetrics(92);
                        var rect =
                            (NcRect)Marshal
                            .PtrToStructure(
                                m.LParam,
                                typeof(NcRect));
                        rect.Left += frame;
                        rect.Top += frame;
                        rect.Right -= frame;
                        rect.Bottom -= frame;
                        Marshal.StructureToPtr(
                            rect, m.LParam,
                            true);
                    }
                    m.Result = IntPtr.Zero;
                    return;
                }
                catch { /* fall through */ }
            }
            if (m.Msg == 0x84 && WindowState == FormWindowState.Normal)
            {
                int x = (short)(m.LParam.ToInt64() & 0xffff);
                int y = (short)((m.LParam.ToInt64() >> 16) & 0xffff);
                var pt = PointToClient(new Point(x, y));
                int b = 8;
                bool l = pt.X < b, r = pt.X >= ClientSize.Width - b;
                bool t = pt.Y < b, bo = pt.Y >= ClientSize.Height - b;
                int hit = 0;
                if (t && l) hit = 13; else if (t && r) hit = 14;
                else if (bo && l) hit = 16; else if (bo && r) hit = 17;
                else if (l) hit = 10; else if (r) hit = 11;
                else if (t) hit = 12; else if (bo) hit = 15;
                if (hit != 0) { m.Result = (IntPtr)hit; return; }
            }
            base.WndProc(ref m);
        }

        [System.Runtime.InteropServices
            .StructLayout(System.Runtime
                .InteropServices.LayoutKind
                .Sequential)]
        private struct NcRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private void LayoutWeb()
        {
            // Below the custom title bar; the
            // corner buttons float over the
            // page. (Resizing is the system's:
            // the frame styles are intact, so
            // the page can run to the edges.)
            // In page fullscreen the WebView
            // takes the whole window.
            if (_pageFullscreen)
            {
                _web.SetBounds(
                    0, 0,
                    Math.Max(0, ClientSize.Width),
                    Math.Max(0,
                        ClientSize.Height));
                return;
            }
            int edge = WindowState == FormWindowState.Normal ? 6 : 0;
            _web.SetBounds(
                edge, TitleBarHeight,
                Math.Max(0, ClientSize.Width - edge * 2),
                Math.Max(0,
                    ClientSize.Height -
                        TitleBarHeight - edge));
        }

        // The page asked for (or left)
        // fullscreen. WebView2 does not size
        // the host window itself: without
        // this, the fullscreen element just
        // gets a black surround inside the
        // unchanged window. Enter: hide the
        // title bar (and the download panel),
        // stretch the window over the screen.
        // Exit: put everything back.
        private void OnFullScreenElementChanged(
            object sender, object e)
        {
            try
            {
                bool fs = _web.CoreWebView2 != null &&
                    _web.CoreWebView2
                        .ContainsFullScreenElement;
                if (fs == _pageFullscreen) return;
                _pageFullscreen = fs;
                if (fs)
                {
                    _fsPrevState = WindowState;
                    _fsPrevBounds =
                        WindowState ==
                            FormWindowState.Normal
                            ? Bounds
                            : RestoreBounds;
                    _fsDlWasVisible =
                        _dlPanel != null &&
                        _dlPanel.Visible;
                    if (_dlPanel != null)
                    {
                        _dlPanel.Visible = false;
                    }
                    _titleBar.Visible = false;
                    TopMost = true;
                    WindowState =
                        FormWindowState.Normal;
                    Bounds = Screen
                        .FromControl(this).Bounds;
                }
                else
                {
                    _titleBar.Visible = true;
                    TopMost =
                        _appSettings.AlwaysOnTop;
                    if (_fsDlWasVisible &&
                        _dlPanel != null)
                    {
                        _dlPanel.Visible = true;
                    }
                    if (_fsPrevState ==
                        FormWindowState.Maximized)
                    {
                        WindowState =
                            FormWindowState
                                .Maximized;
                    }
                    else
                    {
                        WindowState =
                            FormWindowState.Normal;
                        Bounds = _fsPrevBounds;
                    }
                }
                LayoutTitleBar();
                LayoutWeb();
            }
            catch (Exception ex)
            {
                Log("native: fullscreen " +
                    "change failed: " +
                    ex.Message);
            }
        }

        private void CenterLoading()
        {
            if (_loading != null)
            {
                _loading.Location = new Point(
                    Math.Max(0,
                        (ClientSize.Width -
                            _loading.Width) / 2),
                    Math.Max(0,
                        (ClientSize.Height -
                            _loading.Height) / 2));
            }
            if (_initError != null)
            {
                int w = Math.Max(200,
                    Math.Min(720,
                        ClientSize.Width - 40));
                _initError.Size =
                    new Size(w, 160);
                _initError.Location = new Point(
                    Math.Max(0,
                        (ClientSize.Width - w) / 2),
                    Math.Max(0,
                        (ClientSize.Height -
                            _initError.Height) / 2));
            }
        }

        private void HideLoading()
        {
            if (_loadingTimer != null)
            {
                _loadingTimer.Stop();
            }
            if (_loading != null)
            {
                _loading.Visible = false;
            }
        }

        // --------------------------------------------------
        // media downloads
        // --------------------------------------------------

        // JavaScriptSerializer's untyped array
        // representation is not relied on anywhere:
        // every JSON array goes through this, which
        // accepts ArrayList, object[] and any other
        // enumerable. (An earlier build cast arrays
        // to ArrayList directly and silently dropped
        // every payload when the cast missed.)
        private static List<object> AsObjectList(
            object value)
        {
            var list = new List<object>();
            var enumerable = value as
                System.Collections.IEnumerable;
            if (enumerable != null &&
                !(value is string))
            {
                foreach (var item in enumerable)
                {
                    list.Add(item);
                }
            }
            return list;
        }

        // --------------------------------------------------
        // validation of page-supplied values
        // --------------------------------------------------
        // Everything the page posts (tweet ids,
        // media urls, extensions) is untrusted:
        // a compromised or spoofed page must not
        // be able to turn it into a path outside
        // the download/bookmark folders, an
        // executable file, or a fetch of an
        // arbitrary URL. Ids are digits only,
        // extensions come from a media whitelist,
        // and media URLs must be https on a
        // twimg.com host.
        private const int MaxMediaPayloadChars =
            4 * 1024 * 1024;
        private const int MaxSmallPayloadChars =
            256 * 1024;
        private const int MaxMediaItemsPerTweet = 16;
        private const int MaxCachedTweets = 4000;
        private const long MaxBookmarkMediaBytes =
            512L * 1024 * 1024;
        private const long MaxCopyImageBytes =
            32L * 1024 * 1024;

        private static bool IsValidNumericId(
            string id)
        {
            if (string.IsNullOrEmpty(id) ||
                id.Length > 25)
            {
                return false;
            }
            foreach (char c in id)
            {
                if (c < '0' || c > '9')
                {
                    return false;
                }
            }
            return true;
        }

        private static bool TryParseMediaUrl(
            string url, out Uri uri)
        {
            uri = null;
            if (string.IsNullOrEmpty(url) ||
                url.Length > 4096 ||
                !Uri.TryCreate(url,
                    UriKind.Absolute, out uri))
            {
                return false;
            }
            if (uri.Scheme != Uri.UriSchemeHttps ||
                !uri.IsDefaultPort ||
                !string.IsNullOrEmpty(uri.UserInfo))
            {
                return false;
            }
            string host = uri.Host;
            return host == "twimg.com" ||
                host.EndsWith(".twimg.com",
                    StringComparison.Ordinal);
        }

        private static bool IsAllowedMediaUrl(
            string url)
        {
            Uri uri;
            return TryParseMediaUrl(url, out uri);
        }

        // A media extension from the whitelist,
        // or ".bin" for anything else (including
        // traversal attempts like "/../x.exe"
        // and executable extensions).
        private static string NormalizeExt(
            string ext)
        {
            if (string.IsNullOrEmpty(ext))
            {
                return ".bin";
            }
            ext = ext.Trim().ToLowerInvariant();
            if (!ext.StartsWith(".",
                    StringComparison.Ordinal))
            {
                ext = "." + ext;
            }
            switch (ext)
            {
                case ".jpg":
                case ".jpeg":
                case ".png":
                case ".gif":
                case ".webp":
                case ".bmp":
                case ".mp4":
                case ".mov":
                case ".m4v":
                    return ext;
                default:
                    return ".bin";
            }
        }

        // True when path resolves inside root
        // (defense in depth behind the id and
        // extension checks above).
        private static bool IsPathUnder(
            string path, string root)
        {
            try
            {
                string fullRoot =
                    Path.GetFullPath(root).TrimEnd(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                return Path.GetFullPath(path)
                    .StartsWith(fullRoot,
                        StringComparison
                            .OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        // The bookmarks-media folder for one
        // tweet, or null when the id is not a
        // plain numeric tweet id.
        private static string BookmarkMediaDir(
            string id)
        {
            if (!IsValidNumericId(id) ||
                string.IsNullOrEmpty(_stateDir))
            {
                return null;
            }
            string root = Path.Combine(
                _stateDir, "bookmarks-media");
            string dir = Path.Combine(root, id);
            return IsPathUnder(dir, root)
                ? dir : null;
        }

        // Read a response body with a hard size
        // cap, so a hostile or broken server
        // cannot exhaust memory/disk. Throws
        // InvalidDataException past the cap.
        private static async Task<byte[]>
            ReadBytesLimitedAsync(
                HttpContent content, long maxBytes)
        {
            if (content.Headers.ContentLength
                    .HasValue &&
                content.Headers.ContentLength.Value >
                    maxBytes)
            {
                throw new InvalidDataException(
                    "response too large");
            }
            using (var src = await content
                .ReadAsStreamAsync())
            using (var dst = new MemoryStream())
            {
                await CopyLimitedAsync(
                    src, dst, maxBytes);
                return dst.ToArray();
            }
        }

        private static async Task<string>
            ReadStringLimitedAsync(
                HttpContent content, long maxBytes)
        {
            byte[] bytes = await
                ReadBytesLimitedAsync(
                    content, maxBytes);
            return Encoding.UTF8.GetString(bytes);
        }

        private static async Task<long>
            CopyLimitedAsync(
                Stream src, Stream dst,
                long maxBytes)
        {
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await src.ReadAsync(
                        buffer, 0, buffer.Length))
                    > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw new InvalidDataException(
                        "response too large");
                }
                await dst.WriteAsync(
                    buffer, 0, read);
            }
            return total;
        }

        // Escape a value for embedding inside a
        // single-quoted JS string literal.
        private static string EscapeJsSingleQuoted(
            string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "";
            }
            if (value.Length > 200)
            {
                value = value.Substring(0, 200);
            }
            var sb = new StringBuilder();
            foreach (char c in value)
            {
                if (c == '\\' || c == '\'')
                {
                    sb.Append('\\');
                    sb.Append(c);
                }
                else if (c >= ' ')
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        // Media maps posted by the in-page sniffer
        // (media-sniff.js): {"users": {id: name},
        // "tweets": {id: {"author": id, "items":
        // [{"url", "ext", "video"}]}}}. Merged into
        // the cache the download button consults.
        private void HandleMediaMessage(string payload)
        {
            try
            {
                if (string.IsNullOrEmpty(payload) ||
                    payload.Length >
                        MaxMediaPayloadChars)
                {
                    return;
                }
                var ser = new JavaScriptSerializer
                {
                    MaxJsonLength =
                        MaxMediaPayloadChars,
                    RecursionLimit = 32,
                };
                var root = ser.DeserializeObject(
                    payload)
                    as Dictionary<string, object>;
                if (root == null) return;
                int added = 0;
                int total = 0;
                lock (_mediaCache)
                {
                    object usersObj;
                    if (root.TryGetValue(
                        "users", out usersObj))
                    {
                        var users = usersObj
                            as Dictionary<
                                string, object>;
                        if (users != null)
                        {
                            int seen = 0;
                            foreach (var kv in users)
                            {
                                if (++seen > 1000)
                                {
                                    break;
                                }
                                var name =
                                    kv.Value as string;
                                if (name != null &&
                                    IsValidNumericId(
                                        kv.Key))
                                {
                                    if (name.Length >
                                        100)
                                    {
                                        name = name
                                            .Substring(
                                                0, 100);
                                    }
                                    if (!_userNames
                                            .ContainsKey(
                                                kv.Key) &&
                                        _userNames.Count >=
                                            MaxCachedTweets)
                                    {
                                        _userNames
                                            .Clear();
                                    }
                                    _userNames[
                                        kv.Key] = name;
                                }
                            }
                        }
                    }
                    object tweetsObj;
                    if (root.TryGetValue(
                        "tweets", out tweetsObj))
                    {
                        var tweets = tweetsObj
                            as Dictionary<
                                string, object>;
                        if (tweets != null)
                        {
                            int seen = 0;
                            foreach (var kv in tweets)
                            {
                                if (++seen > 1000)
                                {
                                    break;
                                }
                                if (MergeTweetMedia(
                                    kv.Key, kv.Value))
                                {
                                    added++;
                                }
                            }
                        }
                    }
                    total = _mediaCache.Count;
                }
                if (added > 0)
                {
                    Log("native: media map: +" +
                        added + " (total " +
                        total + ")");
                }
            }
            catch { /* a bad map is ignored */ }
        }

        // Merge one tweet entry from a sniffer map
        // into the cache. True when the tweet is new.
        private bool MergeTweetMedia(
            string tweetId, object entryObj)
        {
            if (!IsValidNumericId(tweetId))
            {
                return false;
            }
            var entry = entryObj
                as Dictionary<string, object>;
            if (entry == null) return false;
            object itemsObj;
            if (!entry.TryGetValue(
                "items", out itemsObj))
            {
                return false;
            }
            var arr = AsObjectList(itemsObj);
            if (arr.Count == 0)
            {
                return false;
            }
            bool isNew = !_mediaCache.ContainsKey(
                tweetId);
            TweetMedia tm;
            if (isNew)
            {
                // Bound the cache: a long session
                // must not grow it without limit.
                // The sniffer re-reports what is
                // on screen, so clearing is safe.
                if (_mediaCache.Count >=
                    MaxCachedTweets)
                {
                    _mediaCache.Clear();
                }
                tm = new TweetMedia();
                _mediaCache[tweetId] = tm;
            }
            else
            {
                tm = _mediaCache[tweetId];
            }
            object authorObj;
            if (tm.AuthorId == null &&
                entry.TryGetValue(
                    "author", out authorObj))
            {
                string authorId =
                    authorObj as string;
                if (IsValidNumericId(authorId))
                {
                    tm.AuthorId = authorId;
                }
            }
            int seenItems = 0;
            foreach (var itemObj in arr)
            {
                if (++seenItems > 32 ||
                    tm.Items.Count >= 32)
                {
                    break;
                }
                var itemDict = itemObj
                    as Dictionary<string, object>;
                if (itemDict == null) continue;
                object urlObj;
                if (!itemDict.TryGetValue(
                    "url", out urlObj))
                {
                    continue;
                }
                var url = urlObj as string;
                if (!IsAllowedMediaUrl(url))
                {
                    continue;
                }
                bool known = false;
                foreach (var existing in tm.Items)
                {
                    if (existing.Url == url)
                    {
                        known = true;
                        break;
                    }
                }
                if (known) continue;
                object extObj;
                object videoObj;
                string ext = NormalizeExt(
                    itemDict.TryGetValue(
                            "ext", out extObj)
                        ? extObj as string
                        : null);
                if (ext == ".bin")
                {
                    ext = ExtOfUrl(url);
                }
                tm.Items.Add(new MediaItem
                {
                    Url = url,
                    Ext = ext,
                    IsVideo = itemDict.TryGetValue(
                            "video", out videoObj) &&
                        videoObj is bool &&
                        (bool)videoObj,
                });
            }
            return isNew;
        }

        // --------------------------------------------------
        // local bookmark folders (Bookmarks.cs +
        // assets/bookmarks.js)
        // --------------------------------------------------
        // The page-side folder popup was used.
        // Payload: "set:" or "new:" plus JSON
        // {"id", "author", "text", "image",
        // "images", "folder", "on"} — "new"
        // creates the folder and adds the tweet
        // in one step.
        private void HandleBookmarkMessage(
            string payload)
        {
            try
            {
                if (string.IsNullOrEmpty(payload) ||
                    payload.Length >
                        MaxSmallPayloadChars)
                {
                    return;
                }
                bool create = payload.StartsWith(
                    "new:", StringComparison.Ordinal);
                if (!create && !payload.StartsWith(
                        "set:",
                        StringComparison.Ordinal))
                {
                    return;
                }
                string json = payload.Substring(4);
                var ser = new JavaScriptSerializer
                {
                    MaxJsonLength =
                        MaxSmallPayloadChars,
                    RecursionLimit = 32,
                };
                var dict = ser.DeserializeObject(
                        json)
                    as Dictionary<string, object>;
                if (dict == null) return;
                Func<string, string> str = key =>
                {
                    object v;
                    return dict.TryGetValue(
                        key, out v)
                        ? v as string : null;
                };
                string id = str("id");
                string folder = (str("folder") ?? "")
                    .Trim();
                if (folder.Length > 100)
                {
                    folder = folder
                        .Substring(0, 100).Trim();
                }
                if (!IsValidNumericId(id) ||
                    folder.Length == 0)
                {
                    return;
                }
                bool on = create;
                object onObj;
                if (!create && dict.TryGetValue(
                        "on", out onObj) &&
                    onObj is bool)
                {
                    on = (bool)onObj;
                }
                string author = str("author");
                if (author != null &&
                    author.Length > 100)
                {
                    author =
                        author.Substring(0, 100);
                }
                string text = str("text");
                if (text != null &&
                    text.Length > 30000)
                {
                    text = text.Substring(0, 30000);
                }
                string image = str("image");
                if (!IsAllowedMediaUrl(image))
                {
                    image = null;
                }
                var before = _bookmarkStore.Find(id);
                var item = _bookmarkStore
                    .SetMembership(id, author,
                        text, image,
                        folder, on);
                if (item == null && before != null)
                {
                    // Last folder removed: the
                    // saved media goes with it.
                    DeleteBookmarkMedia(before);
                }
                OnBookmarksChanged();
                Log("native: bookmark " +
                    (on ? "add " : "remove ") +
                    id + " -> " + folder);
                if (on && item != null &&
                    _appSettings.BookmarkSaveMedia &&
                    item.Media.Count == 0)
                {
                    var domImages =
                        new List<string>();
                    object imgsObj;
                    if (dict.TryGetValue(
                            "images", out imgsObj))
                    {
                        foreach (var u in
                            AsObjectList(imgsObj))
                        {
                            var s = u as string;
                            if (IsAllowedMediaUrl(s) &&
                                domImages.Count <
                                    MaxMediaItemsPerTweet)
                            {
                                domImages.Add(s);
                            }
                        }
                    }
                    var target = item;
                    Task.Run(async () =>
                        await SaveBookmarkMediaAsync(
                            target, domImages));
                }
            }
            catch (Exception ex)
            {
                Log("native: bookmark failed: " +
                    ex.Message);
            }
        }

        // Persist the store, re-push the state
        // into the page (button highlights and
        // any open popup), and refresh the
        // bookmarks window if it is open.
        private void OnBookmarksChanged()
        {
            _bookmarkStore.Save(_stateDir);
            PushBookmarkState();
            if (_bookmarksForm != null &&
                !_bookmarksForm.IsDisposed &&
                _bookmarksForm.Visible)
            {
                _bookmarksForm.RefreshAll();
            }
        }

        private void PushBookmarkState()
        {
            try
            {
                if (_web == null ||
                    _web.CoreWebView2 == null)
                {
                    return;
                }
                string json = _bookmarkStore
                    .StateJson(_appSettings
                        .LocalBookmarks);
                _ = _web.ExecuteScriptAsync(
                    "window.__twuiBookmarkState = " +
                    json + ";" +
                    "window." +
                    "__twuiBookmarkStateChanged &&" +
                    "window." +
                    "__twuiBookmarkStateChanged()");
            }
            catch { /* page not ready */ }
        }

        private void OpenBookmarks()
        {
            if (_bookmarksForm == null ||
                _bookmarksForm.IsDisposed)
            {
                _bookmarksForm = new BookmarksForm(
                    _bookmarkStore, _stateDir,
                    url =>
                    {
                        try
                        {
                            Uri uri;
                            if (Uri.TryCreate(url,
                                    UriKind.Absolute,
                                    out uri) &&
                                uri.Scheme ==
                                    Uri.UriSchemeHttps &&
                                IsXHost(uri.Host))
                            {
                                _web.CoreWebView2
                                    .Navigate(
                                        uri.AbsoluteUri);
                            }
                        }
                        catch { /* not ready */ }
                        Activate();
                    },
                    () =>
                    {
                        _bookmarkStore.Save(
                            _stateDir);
                        PushBookmarkState();
                    },
                    item =>
                    {
                        Task.Run(async () =>
                            await
                            SaveBookmarkMediaAsync(
                                item,
                                new List<string>()));
                    },
                    () => _appSettings
                        .BookmarkClickViewer,
                    _appSettings,
                    () => _appSettings.Save(
                        _stateDir));
                _bookmarksForm.FormClosed +=
                    (s, e) =>
                    {
                        _bookmarksForm = null;
                        CloseShade();
                        // Clicking the shade used
                        // to sometimes leave the
                        // main window behind other
                        // apps: activation went to
                        // the shade, then nowhere.
                        // Take it back explicitly.
                        if (Visible &&
                            WindowState !=
                                FormWindowState
                                    .Minimized)
                        {
                            Activate();
                            BringToFront();
                        }
                    };
            }
            bool opening = !_bookmarksForm.Visible;
            if (opening)
            {
                // Build the list only when opening.
                // Bookmark changes refresh it while visible.
                _bookmarksForm.RefreshAll();
            }
            bool overlay = _appSettings
                .BookmarkStyle == "overlay";
            _bookmarksForm.SetOverlayStyle(
                overlay, Bounds);
            if (opening)
            {
                if (!overlay)
                {
                    // Open centred on this
                    // window, on whichever monitor
                    // it is on — the default
                    // placement put the bookmarks
                    // window on the main monitor
                    // even when twui sat on the
                    // sub one.
                    var area = Screen
                        .FromControl(this)
                        .WorkingArea;
                    int x = Left +
                        (Width -
                            _bookmarksForm.Width) /
                            2;
                    int y = Top +
                        (Height -
                            _bookmarksForm.Height) /
                            2;
                    x = Math.Max(area.Left,
                        Math.Min(x, area.Right -
                            _bookmarksForm.Width));
                    y = Math.Max(area.Top,
                        Math.Min(y, area.Bottom -
                            _bookmarksForm.Height));
                    _bookmarksForm.StartPosition =
                        FormStartPosition.Manual;
                    _bookmarksForm.Location =
                        new Point(x, y);
                }
                else
                {
                    _bookmarksForm.StartPosition =
                        FormStartPosition.Manual;
                    // Dim shade over the main
                    // window, like the settings
                    // overlay: page buttons
                    // behind must not react, and
                    // clicking the shade closes.
                    // Same presentation as the
                    // preferences overlay: shade
                    // fades in while the window
                    // grows from 94% to full size
                    // around its centre.
                    ShowShade(() =>
                    {
                        if (_bookmarksForm !=
                            null)
                        {
                            _bookmarksForm.Close();
                        }
                    });
                    _bookmarksForm.Opacity = 1;
                    _bookmarksForm.ShowOverlay(
                        this, Bounds);
                    return;
                }
                _bookmarksForm.Opacity = 1;
                _bookmarksForm.Show(this);
            }
            // Show(owner) on an already-visible
            // form throws; just bring it front.
            _bookmarksForm.Activate();
        }

        private static void DeleteBookmarkMedia(
            BookmarkItem item)
        {
            if (item == null) return;
            try
            {
                // The id becomes a directory name
                // that is deleted recursively, so
                // it must be a plain numeric tweet
                // id resolving inside
                // bookmarks-media.
                string dir =
                    BookmarkMediaDir(item.Id);
                if (dir != null &&
                    Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
            catch { /* leftover files are inert */ }
        }

        // Download a saved tweet's media into
        // bookmarks-media/<id>/ so it survives
        // the original being deleted. Silent:
        // no progress panel, just a log line.
        private async Task SaveBookmarkMediaAsync(
            BookmarkItem item,
            List<string> domImages)
        {
            try
            {
                if (item == null)
                {
                    return;
                }
                string dir =
                    BookmarkMediaDir(item.Id);
                if (dir == null)
                {
                    Log("native: bookmark media: " +
                        "rejected id " + item.Id);
                    return;
                }
                var items =
                    await ResolveTweetMediaAsync(
                        item.Id, domImages);
                if (items.Count == 0)
                {
                    Log("native: bookmark media: " +
                        "none found for " + item.Id);
                    return;
                }
                Directory.CreateDirectory(dir);
                var saved = new List<string>();
                int count = Math.Min(items.Count,
                    MaxMediaItemsPerTweet);
                for (int i = 0; i < count; i++)
                {
                    if (!IsAllowedMediaUrl(
                            items[i].Url))
                    {
                        continue;
                    }
                    string name = (i + 1) +
                        NormalizeExt(items[i].Ext);
                    string path = Path.Combine(
                        dir, name);
                    if (!IsPathUnder(path, dir))
                    {
                        continue;
                    }
                    try
                    {
                        using (var resp = await
                            _copyHttp.GetAsync(
                                items[i].Url,
                                HttpCompletionOption
                                    .ResponseHeadersRead))
                        {
                            resp
                                .EnsureSuccessStatusCode();
                            using (var src = await resp
                                .Content
                                .ReadAsStreamAsync())
                            using (var dst =
                                File.Create(path))
                            {
                                await CopyLimitedAsync(
                                    src, dst,
                                    MaxBookmarkMediaBytes);
                            }
                        }
                        saved.Add(Path.Combine(
                            "bookmarks-media",
                            item.Id, name));
                    }
                    catch (Exception ex)
                    {
                        // Drop the partial file and
                        // keep going with the rest.
                        try
                        {
                            if (File.Exists(path))
                            {
                                File.Delete(path);
                            }
                        }
                        catch { /* inert leftover */ }
                        Log("native: bookmark " +
                            "media item failed: " +
                            ex.Message);
                    }
                }
                // The item may have been removed
                // while downloading; only record
                // the files when it still exists.
                if (_bookmarkStore.Find(item.Id)
                    != null)
                {
                    item.Media = saved;
                    _bookmarkStore.Save(_stateDir);
                    Log("native: bookmark media: " +
                        saved.Count +
                        " file(s) for " + item.Id);
                    if (!IsDisposed &&
                        IsHandleCreated)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (_bookmarksForm != null &&
                                !_bookmarksForm
                                    .IsDisposed &&
                                _bookmarksForm.Visible)
                            {
                                _bookmarksForm
                                    .RefreshAll();
                            }
                        }));
                    }
                }
            }
            catch (Exception ex)
            {
                Log("native: bookmark media " +
                    "failed: " + ex.Message);
            }
        }

        // The same resolution chain the download
        // button uses: sniffed cache, then the
        // syndication endpoint, then the photo
        // URLs the page could see.
        private async Task<List<MediaItem>>
            ResolveTweetMediaAsync(
                string id, List<string> domImages)
        {
            var items = new List<MediaItem>();
            if (!IsValidNumericId(id))
            {
                return items;
            }
            lock (_mediaCache)
            {
                TweetMedia tm;
                if (_mediaCache.TryGetValue(
                        id, out tm))
                {
                    items.AddRange(tm.Items);
                }
            }
            if (items.Count == 0)
            {
                var fetched =
                    await FetchSyndicationAsync(id);
                if (fetched != null)
                {
                    lock (_mediaCache)
                    {
                        TweetMedia tm;
                        if (!_mediaCache
                            .TryGetValue(id, out tm))
                        {
                            if (_mediaCache.Count >=
                                MaxCachedTweets)
                            {
                                _mediaCache.Clear();
                            }
                            tm = new TweetMedia();
                            _mediaCache[id] = tm;
                        }
                        foreach (var fi in
                            fetched.Items)
                        {
                            bool known = false;
                            foreach (var existing
                                in tm.Items)
                            {
                                if (existing.Url ==
                                    fi.Url)
                                {
                                    known = true;
                                    break;
                                }
                            }
                            if (!known)
                            {
                                tm.Items.Add(fi);
                            }
                        }
                        items.AddRange(tm.Items);
                    }
                }
            }
            if (items.Count == 0 &&
                domImages != null)
            {
                foreach (var url in domImages)
                {
                    if (!IsAllowedMediaUrl(url) ||
                        items.Count >=
                            MaxMediaItemsPerTweet)
                    {
                        continue;
                    }
                    items.Add(new MediaItem
                    {
                        Url = url,
                        Ext = ExtOfUrl(url),
                        IsVideo = false,
                    });
                }
            }
            return items;
        }

        // The page-side download button was clicked.
        // Payload: {"id": "<tweet id>", "images":
        // ["<orig photo url>", ...]} — the images are
        // a fallback for when nothing else has this
        // tweet's media.
        private static readonly
            System.Net.Http.HttpClient _copyHttp =
            CreateCopyHttpClient();

        private static System.Net.Http
            .HttpClient CreateCopyHttpClient()
        {
            var http =
                new System.Net.Http.HttpClient();
            http.DefaultRequestHeaders.UserAgent
                .ParseAdd(
                    "Mozilla/5.0 (Windows NT " +
                    "10.0; Win64; x64) twui");
            http.DefaultRequestHeaders.Referrer =
                new Uri("https://x.com/");
            http.Timeout =
                TimeSpan.FromMinutes(5);
            return http;
        }

        // The image viewer's right-click copy:
        // fetch the shown original and put it
        // on the Windows clipboard (as a bitmap
        // plus a PNG stream, so pasting keeps
        // the quality), then tell the page how
        // it went so the viewer can toast it.
        private async void
            HandleCopyImageMessage(string payload)
        {
            bool ok = false;
            try
            {
                if (string.IsNullOrEmpty(payload) ||
                    payload.Length >
                        MaxSmallPayloadChars)
                {
                    throw new InvalidDataException(
                        "payload too large");
                }
                var ser = new JavaScriptSerializer
                {
                    MaxJsonLength =
                        MaxSmallPayloadChars,
                    RecursionLimit = 32,
                };
                var dict = ser.DeserializeObject(
                        payload)
                    as Dictionary<string, object>;
                string url = null;
                if (dict != null)
                {
                    object urlObj;
                    if (dict.TryGetValue(
                        "url", out urlObj))
                    {
                        url = urlObj as string;
                    }
                }
                Uri uri;
                if (TryParseMediaUrl(url, out uri) &&
                    uri.Host == "pbs.twimg.com")
                {
                    byte[] bytes;
                    using (var resp = await _copyHttp
                        .GetAsync(uri,
                            HttpCompletionOption
                                .ResponseHeadersRead))
                    {
                        resp
                            .EnsureSuccessStatusCode();
                        bytes = await
                            ReadBytesLimitedAsync(
                                resp.Content,
                                MaxCopyImageBytes);
                    }
                    using (var ms =
                        new MemoryStream(bytes))
                    using (var img =
                        Image.FromStream(ms))
                    {
                        var bmp =
                            new Bitmap(img);
                        var data =
                            new DataObject();
                        data.SetImage(bmp);
                        // A PNG copy as well:
                        // several apps prefer
                        // it over the bitmap.
                        var pngMs =
                            new MemoryStream();
                        bmp.Save(pngMs,
                            System.Drawing
                            .Imaging.ImageFormat
                            .Png);
                        data.SetData("PNG",
                            false, pngMs);
                        Clipboard.SetDataObject(
                            data, true);
                        bmp.Dispose();
                        ok = true;
                    }
                }
                Log("native: copy image " +
                    (ok ? "ok" : "rejected") +
                    " " + (url ?? "(none)"));
            }
            catch (Exception ex)
            {
                Log("native: copy image failed: " +
                    ex.Message);
            }
            try
            {
                if (_web.CoreWebView2 != null)
                {
                    await _web.ExecuteScriptAsync(
                        "window." +
                        "__twuiViewerCopied && " +
                        "window." +
                        "__twuiViewerCopied(" +
                        (ok ? "true" : "false") +
                        ")");
                }
            }
            catch { /* page went away */ }
        }

        private async void HandleDownloadMessage(
            string payload)
        {
          // async void: nothing may escape, or
          // the process dies on a bad payload.
          try
          {
            if (string.IsNullOrEmpty(payload) ||
                payload.Length >
                    MaxSmallPayloadChars)
            {
                Log("native: download payload " +
                    "rejected (size)");
                return;
            }
            Log("native: download payload len=" +
                payload.Length + " head=" +
                (payload.Length > 160
                    ? payload.Substring(0, 160)
                    : payload));
            string id = null;
            var images = new List<string>();
            List<object> payloadItems = null;
            string authorName = null;
            int diagImgs = -1;
            int diagVideos = -1;
            string diagSrcs = "";
            try
            {
                var ser = new JavaScriptSerializer
                {
                    MaxJsonLength =
                        MaxSmallPayloadChars,
                    RecursionLimit = 32,
                };
                var dict = ser.DeserializeObject(
                    payload)
                    as Dictionary<string, object>;
                if (dict != null)
                {
                    object idObj;
                    if (dict.TryGetValue(
                        "id", out idObj))
                    {
                        id = idObj as string;
                    }
                    object itemsObj;
                    if (dict.TryGetValue(
                        "items", out itemsObj))
                    {
                        payloadItems =
                            AsObjectList(itemsObj);
                    }
                    object authorObj;
                    if (dict.TryGetValue(
                        "authorName", out authorObj))
                    {
                        authorName =
                            authorObj as string;
                    }
                    object diagObj;
                    if (dict.TryGetValue(
                        "diag", out diagObj))
                    {
                        var diagDict = diagObj
                            as Dictionary<
                                string, object>;
                        if (diagDict != null)
                        {
                            object dv;
                            if (diagDict.TryGetValue(
                                "imgs", out dv) &&
                                dv != null)
                            {
                                diagImgs =
                                    Convert.ToInt32(
                                        dv);
                            }
                            if (diagDict.TryGetValue(
                                "videos", out dv) &&
                                dv != null)
                            {
                                diagVideos =
                                    Convert.ToInt32(
                                        dv);
                            }
                            object srcsObj;
                            if (diagDict.TryGetValue(
                                "srcs", out srcsObj))
                            {
                                var parts =
                                    new List<string>();
                                foreach (var s in
                                    AsObjectList(
                                        srcsObj))
                                {
                                    var str =
                                        s as string;
                                    if (str != null)
                                    {
                                        parts.Add(
                                            str);
                                    }
                                }
                                diagSrcs =
                                    string.Join(
                                        " | ", parts);
                            }
                        }
                    }
                    object imgsObj;
                    if (dict.TryGetValue(
                        "images", out imgsObj))
                    {
                        foreach (var u in
                            AsObjectList(imgsObj))
                        {
                            var s = u as string;
                            if (s != null &&
                                images.Count <
                                    MaxMediaItemsPerTweet)
                            {
                                images.Add(s);
                            }
                        }
                    }
                }
            }
            catch { /* fall through with what we have */ }
            if (!IsValidNumericId(id))
            {
                // A non-numeric id must never reach
                // a file name, the cache, or the
                // syndication URL. The DOM image
                // fallback below can still run.
                id = null;
            }
            if (authorName != null &&
                authorName.Length > 100)
            {
                authorName =
                    authorName.Substring(0, 100);
            }
            if (diagSrcs.Length > 500)
            {
                diagSrcs =
                    diagSrcs.Substring(0, 500);
            }

            // Media the page fetched directly for
            // this tweet (the syndication endpoint)
            // joins the cache like sniffed data.
            if (id != null && payloadItems != null &&
                payloadItems.Count > 0)
            {
                lock (_mediaCache)
                {
                    MergeTweetMedia(id,
                        new Dictionary<string, object>
                        {
                            { "items", payloadItems },
                        });
                }
            }
            var items = new List<MediaItem>();
            string author = null;
            if (id != null)
            {
                lock (_mediaCache)
                {
                    TweetMedia tm;
                    if (_mediaCache.TryGetValue(
                        id, out tm))
                    {
                        items.AddRange(tm.Items);
                        string name;
                        if (tm.AuthorId != null &&
                            _userNames.TryGetValue(
                                tm.AuthorId, out name))
                        {
                            author = name;
                        }
                        if (author == null)
                        {
                            author =
                                tm.AuthorScreenName;
                        }
                    }
                }
            }
            if (authorName != null)
            {
                author = authorName;
            }
            Log("native: download click: id=" +
                (id ?? "null") + " domImages=" +
                images.Count + " cached=" +
                items.Count + " imgs=" + diagImgs +
                " videos=" + diagVideos +
                " srcs=" + diagSrcs);
            if (items.Count == 0 && id != null)
            {
                // The reliable path: ask the
                // syndication endpoint from the host.
                // (The page's own fetch to it is
                // blocked by x.com's CSP; verified
                // from the logs — sniffed and
                // page-fetched media both came up
                // empty while the endpoint itself
                // answers fine.)
                var fetched =
                    await FetchSyndicationAsync(id);
                if (fetched != null)
                {
                    lock (_mediaCache)
                    {
                        TweetMedia tm;
                        if (!_mediaCache.TryGetValue(
                            id, out tm))
                        {
                            if (_mediaCache.Count >=
                                MaxCachedTweets)
                            {
                                _mediaCache.Clear();
                            }
                            tm = new TweetMedia();
                            _mediaCache[id] = tm;
                        }
                        if (tm.AuthorScreenName ==
                            null)
                        {
                            tm.AuthorScreenName =
                                fetched
                                    .AuthorScreenName;
                        }
                        foreach (var fi in
                            fetched.Items)
                        {
                            bool known = false;
                            foreach (var existing
                                in tm.Items)
                            {
                                if (existing.Url ==
                                    fi.Url)
                                {
                                    known = true;
                                    break;
                                }
                            }
                            if (!known)
                            {
                                tm.Items.Add(fi);
                            }
                        }
                        items.AddRange(tm.Items);
                    }
                    if (author == null)
                    {
                        author =
                            fetched.AuthorScreenName;
                    }
                    Log("native: syndication: " +
                        fetched.Items.Count +
                        " item(s) for " + id);
                }
            }
            if (items.Count == 0)
            {
                foreach (var url in images)
                {
                    items.Add(new MediaItem
                    {
                        Url = url,
                        Ext = ExtOfUrl(url),
                        IsVideo = false,
                    });
                }
            }
            // Final gate whatever the source was
            // (cache, syndication, DOM fallback):
            // https twimg URLs only, whitelisted
            // extensions, bounded count.
            var validItems = new List<MediaItem>();
            foreach (var item in items)
            {
                if (validItems.Count >=
                        MaxMediaItemsPerTweet ||
                    !IsAllowedMediaUrl(item.Url))
                {
                    continue;
                }
                string ext = NormalizeExt(item.Ext);
                if (ext == ".bin")
                {
                    ext = ExtOfUrl(item.Url);
                }
                validItems.Add(new MediaItem
                {
                    Url = item.Url,
                    Ext = ext,
                    IsVideo = item.IsVideo,
                });
            }
            items = validItems;
            if (items.Count == 0)
            {
                ShowDlNotice(
                    Loc.T("メディアが見つかりませんでした"));
                Log("native: download: no media " +
                    "for tweet " + (id ?? "?"));
                return;
            }

            bool ask =
                _appSettings.DownloadMode == "ask";
            string dir = DownloadFolder();
            // File names carry the tweet id as
            // chosen in the download preferences:
            // last 6 digits (default), the full
            // id, or none.
            string idPart;
            if (_appSettings.FileNameId == "none")
            {
                idPart = "";
            }
            else if (
                _appSettings.FileNameId == "full")
            {
                idPart = (id ?? "media") + "_";
            }
            else
            {
                string shortId = id ?? "media";
                if (shortId.Length > 6)
                {
                    shortId = shortId.Substring(
                        shortId.Length - 6);
                }
                idPart = shortId + "_";
            }
            string prefix =
                (author != null
                    ? SanitizeFileName(author) + "_"
                    : "") +
                idPart;
            for (int i = 0; i < items.Count; i++)
            {
                string fileName = prefix +
                    (i + 1) +
                    NormalizeExt(items[i].Ext);
                // Must stay a single file name
                // inside the download folder.
                fileName =
                    Path.GetFileName(fileName);
                if (string.IsNullOrEmpty(fileName))
                {
                    continue;
                }
                var job = new DownloadJob
                {
                    Url = items[i].Url,
                    SuggestedName = fileName,
                    AskPath = ask,
                    TargetPath = ask
                        ? null
                        : DownloadManager.UniquePath(
                            dir, fileName),
                };
                _downloader.Enqueue(job);
            }
            Log("native: download: queued " +
                items.Count + " file(s) for tweet " +
                (id ?? "?"));
          }
          catch (Exception ex)
          {
            Log("native: download failed: " +
                ex.Message);
            try
            {
                ShowDlNotice(Loc.T(
                    "メディアが見つかりませんでした"));
            }
            catch { /* notice is cosmetic */ }
          }
        }

        private static readonly HttpClient _syndHttp =
            CreateSyndHttp();

        private static HttpClient CreateSyndHttp()
        {
            var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent
                .ParseAdd(
                    "Mozilla/5.0 (Windows NT 10.0; " +
                    "Win64; x64) twui");
            http.Timeout =
                TimeSpan.FromSeconds(15);
            return http;
        }

        // The token the official embed widget
        // computes for the syndication endpoint:
        // ((id / 1e15) * PI) in base 36, with the
        // zeros and the dot stripped. (The endpoint
        // is lenient about it, but compute it
        // properly anyway.)
        private static string SyndicationToken(
            string id)
        {
            double d;
            if (!double.TryParse(id,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out d))
            {
                return "x";
            }
            double t = (d / 1e15) * Math.PI;
            const string digits =
                "0123456789abcdefghijklmnopqrstuvwxyz";
            long ip = (long)Math.Floor(t);
            double frac = t - ip;
            var sb = new StringBuilder();
            if (ip == 0)
            {
                sb.Append('0');
            }
            else
            {
                var rev = new StringBuilder();
                while (ip > 0)
                {
                    rev.Append(
                        digits[(int)(ip % 36)]);
                    ip /= 36;
                }
                for (int i = rev.Length - 1;
                    i >= 0; i--)
                {
                    sb.Append(rev[i]);
                }
            }
            sb.Append('.');
            int count = 0;
            while (frac > 0 && count < 30)
            {
                frac *= 36;
                int digit = (int)Math.Floor(frac);
                if (digit < 0) digit = 0;
                if (digit > 35) digit = 35;
                sb.Append(digits[digit]);
                frac -= digit;
                count++;
            }
            return sb.ToString()
                .Replace("0", "")
                .Replace(".", "");
        }

        private async Task<TweetMedia>
            FetchSyndicationAsync(string id)
        {
            try
            {
                if (!IsValidNumericId(id))
                {
                    return null;
                }
                string token = SyndicationToken(id);
                string url =
                    "https://cdn.syndication" +
                    ".twimg.com/tweet-result?id=" +
                    Uri.EscapeDataString(id) +
                    "&lang=en&token=" +
                    Uri.EscapeDataString(token);
                string json;
                using (var resp = await _syndHttp
                    .GetAsync(url,
                        HttpCompletionOption
                            .ResponseHeadersRead))
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        Log("native: syndication: " +
                            "HTTP " +
                            (int)resp.StatusCode);
                        return null;
                    }
                    json = await
                        ReadStringLimitedAsync(
                            resp.Content,
                            2 * 1024 * 1024);
                    Log("native: syndication: " +
                        "HTTP " +
                        (int)resp.StatusCode +
                        " len=" + json.Length +
                        " token=" + token);
                }
                var ser = new JavaScriptSerializer
                {
                    MaxJsonLength = 2 * 1024 * 1024,
                    RecursionLimit = 32,
                };
                var root = ser.DeserializeObject(
                    json)
                    as Dictionary<string, object>;
                if (root == null)
                {
                    Log("native: syndication: " +
                        "root not an object; head=" +
                        json.Substring(0, Math.Min(
                            160, json.Length)));
                    return null;
                }
                var tm = new TweetMedia();
                object userObj;
                if (root.TryGetValue(
                    "user", out userObj))
                {
                    var user = userObj
                        as Dictionary<string, object>;
                    if (user != null)
                    {
                        object sn;
                        if (user.TryGetValue(
                            "screen_name", out sn))
                        {
                            string screenName =
                                sn as string;
                            if (screenName != null &&
                                screenName.Length > 100)
                            {
                                screenName =
                                    screenName
                                        .Substring(0, 100);
                            }
                            tm.AuthorScreenName =
                                screenName;
                        }
                    }
                }
                object mdObj;
                if (root.TryGetValue(
                    "mediaDetails", out mdObj))
                {
                    var arr = AsObjectList(mdObj);
                    Log("native: syndication: " +
                        "mediaDetails=" + arr.Count);
                    foreach (var m in arr)
                    {
                        if (tm.Items.Count >=
                            MaxMediaItemsPerTweet)
                        {
                            break;
                        }
                        var item = BuildSyndItem(
                            m as Dictionary<
                                string, object>);
                        if (item != null)
                        {
                            tm.Items.Add(item);
                        }
                    }
                }
                else
                {
                    Log("native: syndication: " +
                        "no mediaDetails key; " +
                        "keys=" + root.Count +
                        " head=" + json.Substring(0,
                            Math.Min(160,
                                json.Length)));
                }
                return tm.Items.Count > 0
                    ? tm
                    : null;
            }
            catch (Exception ex)
            {
                Log("native: syndication failed " +
                    "for " + id + ": " + ex.Message);
                return null;
            }
        }

        // One mediaDetails entry -> MediaItem, the
        // same rules as the in-page scripts: photos
        // at original size, videos at the highest
        // bitrate MP4 variant.
        private static MediaItem BuildSyndItem(
            Dictionary<string, object> media)
        {
            if (media == null) return null;
            object typeObj;
            string type = media.TryGetValue(
                "type", out typeObj)
                ? typeObj as string
                : null;
            if (type == "photo")
            {
                object urlObj;
                var url = media.TryGetValue(
                    "media_url_https", out urlObj)
                    ? urlObj as string
                    : null;
                if (!IsAllowedMediaUrl(url))
                {
                    return null;
                }
                return new MediaItem
                {
                    Url = url +
                        (url.Contains("?")
                            ? "&name=orig"
                            : "?name=orig"),
                    Ext = ExtOfUrl(url),
                    IsVideo = false,
                };
            }
            if (type == "video" ||
                type == "animated_gif")
            {
                object infoObj;
                if (!media.TryGetValue(
                    "video_info", out infoObj))
                {
                    return null;
                }
                var info = infoObj
                    as Dictionary<string, object>;
                if (info == null) return null;
                object variantsObj;
                if (!info.TryGetValue(
                    "variants", out variantsObj))
                {
                    return null;
                }
                var variants =
                    AsObjectList(variantsObj);
                if (variants.Count == 0) return null;
                string bestUrl = null;
                long bestBitrate = -1;
                foreach (var v in variants)
                {
                    var variant = v
                        as Dictionary<string, object>;
                    if (variant == null) continue;
                    object ctObj;
                    if ((variant.TryGetValue(
                        "content_type", out ctObj)
                            ? ctObj as string
                            : null) != "video/mp4")
                    {
                        continue;
                    }
                    object vUrlObj;
                    var vUrl = variant.TryGetValue(
                        "url", out vUrlObj)
                        ? vUrlObj as string
                        : null;
                    if (!IsAllowedMediaUrl(vUrl))
                    {
                        continue;
                    }
                    long bitrate = 0;
                    object bObj;
                    if (variant.TryGetValue(
                        "bitrate", out bObj) &&
                        bObj != null)
                    {
                        try
                        {
                            bitrate =
                                Convert.ToInt64(
                                    bObj);
                        }
                        catch { bitrate = 0; }
                    }
                    if (bitrate > bestBitrate)
                    {
                        bestBitrate = bitrate;
                        bestUrl = vUrl;
                    }
                }
                if (bestUrl == null) return null;
                return new MediaItem
                {
                    Url = bestUrl,
                    Ext = ".mp4",
                    IsVideo = true,
                };
            }
            return null;
        }

        private string DownloadFolder()
        {
            if (!string.IsNullOrEmpty(
                _appSettings.DownloadDir))
            {
                return _appSettings.DownloadDir;
            }
            return Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder
                        .UserProfile),
                "Downloads");
        }

        private static string SanitizeFileName(
            string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "user";
            }
            var sb = new StringBuilder();
            foreach (char c in name)
            {
                if (c < ' ' ||
                    Array.IndexOf(
                        Path
                        .GetInvalidFileNameChars(),
                        c) >= 0)
                {
                    sb.Append('_');
                }
                else
                {
                    sb.Append(c);
                }
                if (sb.Length >= 64)
                {
                    break;
                }
            }
            // No leading/trailing dots or spaces
            // ("." / ".." / "name. " tricks), and
            // no Windows device names.
            string result = sb.ToString()
                .Trim(' ', '.');
            if (result.Length == 0)
            {
                return "user";
            }
            string upper =
                result.ToUpperInvariant();
            if (upper == "CON" || upper == "PRN" ||
                upper == "AUX" || upper == "NUL" ||
                (upper.Length == 4 &&
                    (upper.StartsWith("COM") ||
                        upper.StartsWith("LPT")) &&
                    upper[3] >= '1' &&
                    upper[3] <= '9'))
            {
                result = "_" + result;
            }
            return result;
        }

        private static string ExtOfUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return ".bin";
            }
            string path;
            Uri uri;
            if (Uri.TryCreate(url,
                    UriKind.Absolute, out uri))
            {
                path = uri.AbsolutePath;
            }
            else
            {
                path = url.Split('?', '#')[0];
            }
            int dot = path.LastIndexOf('.');
            int slash = path.LastIndexOf('/');
            if (dot > slash && dot >= 0 &&
                path.Length - dot <= 8)
            {
                return NormalizeExt(
                    path.Substring(dot));
            }
            return ".bin";
        }

        // --------------------------------------------------
        // download progress overlay (top-right)
        // --------------------------------------------------

        private void LayoutDlPanel()
        {
            if (_dlPanel == null) return;
            _dlPanel.Location = new Point(
                Math.Max(0,
                    ClientSize.Width -
                        _dlPanel.Width - 10),
                TitleBarHeight + 10);
        }

        private void ShowDlPanel()
        {
            _dlHideTimer.Stop();
            LayoutDlPanel();
            _dlPanel.Visible = true;
            _dlPanel.BringToFront();
        }

        private void FitDlPanel()
        {
            int rows = _dlRows.Controls.Count;
            _dlPanel.Height =
                Math.Min(12 + rows * 40, 252);
        }

        private DlRow AddDlRow(string text)
        {
            var row = new Panel
            {
                Width = 308,
                Height = 36,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, 4),
            };
            var label = new Label
            {
                Text = text,
                ForeColor = Color.White,
                Font = new Font("Yu Gothic UI", 8f),
                AutoSize = false,
                Location = new Point(2, 0),
                Size = new Size(304, 15),
                AutoEllipsis = true,
                BackColor = Color.Transparent,
            };
            var fill = new Panel
            {
                Width = 0,
                Height = 4,
                BackColor = Theme.Accent,
                Location = new Point(0, 0),
            };
            var track = new Panel
            {
                Location = new Point(2, 20),
                Size = new Size(304, 4),
                BackColor =
                    Color.FromArgb(47, 51, 54),
            };
            track.Controls.Add(fill);
            row.Controls.Add(label);
            row.Controls.Add(track);
            _dlRows.Controls.Add(row);
            FitDlPanel();
            return new DlRow
            {
                Row = row,
                Label = label,
                Fill = fill,
                Track = track,
            };
        }

        private void ShowDlNotice(string text)
        {
            ShowDlPanel();
            var row = AddDlRow(text);
            row.Track.Visible = false;
            _dlHideTimer.Stop();
            _dlHideTimer.Start();
        }

        private void OnDlStarted(DownloadJob job)
        {
            ShowDlPanel();
            _dlRowByJob[job] = AddDlRow(
                DisplayName(job) + " — 0%");
        }

        private void OnDlProgress(DownloadJob job)
        {
            DlRow row;
            if (!_dlRowByJob.TryGetValue(
                job, out row))
            {
                return;
            }
            UpdateDlRow(job, row);
        }

        private void OnDlFinished(DownloadJob job)
        {
            DlRow row;
            if (!_dlRowByJob.TryGetValue(
                job, out row))
            {
                return;
            }
            if (job.Done)
            {
                row.Fill.Width = row.Track.Width;
                row.Label.Text = "✓ " +
                    DisplayName(job);
            }
            else if (job.Skipped)
            {
                row.Label.Text = Loc.T("スキップ: ") +
                    DisplayName(job);
            }
            else
            {
                row.Label.Text = Loc.T("✗ 失敗: ") +
                    DisplayName(job);
            }
            Log("native: download " +
                (job.Done
                    ? "done: " + job.SavedPath
                    : job.Skipped
                        ? "skipped: " +
                            DisplayName(job)
                        : "FAILED: " + job.Url));
        }

        private void UpdateDlRow(
            DownloadJob job, DlRow row)
        {
            if (job.TotalBytes > 0)
            {
                int pct = (int)(job.DoneBytes * 100 /
                    job.TotalBytes);
                row.Fill.Width = (int)(
                    row.Track.Width *
                    job.DoneBytes /
                    job.TotalBytes);
                row.Label.Text = DisplayName(job) +
                    " — " + pct + "%";
            }
            else
            {
                row.Label.Text = DisplayName(job) +
                    " — " +
                    (job.DoneBytes / 1024) + " KB";
            }
        }

        private static string DisplayName(
            DownloadJob job)
        {
            if (job.SavedPath != null)
            {
                return Path.GetFileName(
                    job.SavedPath);
            }
            if (job.TargetPath != null)
            {
                return Path.GetFileName(
                    job.TargetPath);
            }
            return job.SuggestedName;
        }

        private static bool IsOnScreen(
            Rectangle rect)
        {
            foreach (var screen in Screen.AllScreens)
            {
                if (screen.WorkingArea.IntersectsWith(
                    rect))
                {
                    return true;
                }
            }
            return false;
        }

        // True when the rect covers (or extends past)
        // the working area of the screen it belongs
        // to — the signature of a maximized window's
        // rect, which is larger than the screen and
        // offset above/left of it.
        private static bool CoversScreen(
            Rectangle rect)
        {
            var wa = Screen.FromRectangle(rect)
                .WorkingArea;
            return rect.X <= wa.X &&
                rect.Y <= wa.Y &&
                rect.Width >= wa.Width &&
                rect.Height >= wa.Height;
        }

        // Shrink a screen-covering rect to a sane
        // normal window rect inside the working
        // area, to sit underneath a maximized state.
        private static Rectangle InsetBounds(
            Rectangle rect)
        {
            var wa = Screen.FromRectangle(rect)
                .WorkingArea;
            int w = Math.Min(
                Math.Max(400, wa.Width - 80),
                rect.Width);
            int h = Math.Min(
                Math.Max(300, wa.Height - 80),
                rect.Height);
            return new Rectangle(
                wa.X + (wa.Width - w) / 2,
                wa.Y + (wa.Height - h) / 2, w, h);
        }

        // Record the main window's current bounds
        // (the normal bounds when maximized or
        // minimized) into the app settings and save.
        // Runs on resize/move end and on close; the
        // values are applied on the next launch.
        private void CaptureBounds()
        {
            try
            {
                var b = WindowState ==
                        FormWindowState.Normal
                    ? Bounds
                    : RestoreBounds;
                if (b.Width < 100 || b.Height < 100)
                {
                    return;
                }
                bool maximized = WindowState ==
                    FormWindowState.Maximized;
                // Never record a screen-covering rect
                // as normal bounds (see the restore
                // side for what that does to the
                // title bar).
                if (!maximized && CoversScreen(b))
                {
                    return;
                }
                _appSettings.WindowBounds =
                    b.X + "," + b.Y + "," +
                    b.Width + "," + b.Height + "," +
                    (maximized ? "1" : "0");
                _appSettings.Save(_stateDir);
                Log("native: bounds captured " +
                    _appSettings.WindowBounds);
            }
            catch { /* best-effort */ }
        }

        // Log is called from the UI thread and
        // from background work (bookmark media,
        // downloads) alike; serialize the append
        // so lines cannot interleave or collide
        // on the file handle. The file is also
        // rotated past a size cap so it cannot
        // grow without bound, and embedded
        // newlines are flattened so page-supplied
        // text cannot forge log lines.
        private static readonly object LogLock =
            new object();
        private static int _logWrites;

        private static void Log(string msg)
        {
            try
            {
                if (string.IsNullOrEmpty(_appDir))
                {
                    return;
                }
                if (msg == null) msg = "";
                msg = msg.Replace('\r', ' ')
                    .Replace('\n', ' ');
                if (msg.Length > 4000)
                {
                    msg = msg.Substring(0, 4000);
                }
                string path = Path.Combine(
                    _appDir, "login-debug.log");
                lock (LogLock)
                {
                    if ((_logWrites++ % 50) == 0)
                    {
                        try
                        {
                            var info =
                                new FileInfo(path);
                            if (info.Exists &&
                                info.Length >
                                    5 * 1024 * 1024)
                            {
                                string old = Path
                                    .Combine(_appDir,
                                        "login-debug" +
                                        ".old.log");
                                if (File.Exists(old))
                                {
                                    File.Delete(old);
                                }
                                File.Move(path, old);
                            }
                        }
                        catch
                        {
                            // Rotation is
                            // best-effort; the
                            // append below still
                            // runs.
                        }
                    }
                    File.AppendAllText(path,
                        DateTime.Now.ToString(
                            "HH:mm:ss") + " " +
                        msg + "\r\n",
                        Encoding.UTF8);
                }
            }
            catch { /* logging must never crash the app */ }
        }

        private async void OnLoad(object sender, EventArgs e)
        {
            // async void: nothing may escape.
            try
            {
                // Apply a remembered maximized state now
                // that the window exists (setting it in
                // the constructor does not stick).
                if (_restoreMaximized)
                {
                    WindowState =
                        FormWindowState.Maximized;
                }
                // Make WebView2's audio sessions show up as
                // "twui" in the Windows volume mixer instead
                // of "Microsoft Edge WebView2". All of that
                // work runs on MixerBranding's own background
                // thread; Start only arms its timer.
                //
                // DISABLED for now: the first background
                // build started fine but the process died
                // shortly after the window appeared, and the
                // mixer passes are the prime suspect (an
                // uncatchable fault inside a Core Audio call
                // would kill the process without a managed
                // exception). Re-enable once the crash point
                // is identified from the log.
                // MixerBranding.Start(Log); // crashes, investigating
                await InitAsync();
            }
            catch (Exception ex)
            {
                // Initialization failure is a
                // terminal state, not a black
                // window with a spinning loading
                // bar: stop the indicator, keep
                // the (blank) WebView hidden so
                // the reveal timers cannot show
                // it, present the error in the
                // window and a dialog, then exit
                // so the user can relaunch once
                // the profile is free.
                _initFailed = true;
                Log("native: init failed: " + ex);
                string message = Loc.T(
                    "WebView2の初期化に失敗しました。\n" +
                    "Python版など他のtwuiが起動中の場合は、" +
                    "全部閉じてから起動し直してください。\n\n") +
                    ex.Message;
                try
                {
                    HideLoading();
                    _web.Visible = false;
                    if (_initError != null)
                    {
                        _initError.Text = message;
                        CenterLoading();
                        _initError.Visible = true;
                        _initError.BringToFront();
                    }
                }
                catch { /* dialog below still runs */ }
                try
                {
                    MessageBox.Show(
                        message,
                        "twui", MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                catch { /* exiting anyway */ }
                try
                {
                    if (!IsDisposed)
                    {
                        Close();
                    }
                }
                catch { /* already gone */ }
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
                    var envOptions =
                        new CoreWebView2EnvironmentOptions
                        {
                            Language = PageLocale(),
                        };
                    var env = await CoreWebView2Environment
                        .CreateAsync(
                            null, userData, envOptions);
                    await _web.EnsureCoreWebView2Async(env);
                    // Keep the page's Accept-Language
                    // pointed at the UI language: the
                    // environment language only takes
                    // effect at creation, while this
                    // makes later changes apply live
                    // (with the reload in
                    // ApplyPageLanguage).
                    try
                    {
                        _web.CoreWebView2
                            .AddWebResourceRequestedFilter(
                                "*",
                                CoreWebView2WebResourceContext
                                    .All);
                        _web.CoreWebView2
                            .WebResourceRequested +=
                            (s3, e3) =>
                            {
                                try
                                {
                                    e3.Request.Headers
                                        .SetHeader(
                                            "Accept-" +
                                            "Language",
                                            AcceptLanguageValue());
                                }
                                catch
                                {
                                    // Some requests
                                    // have read-only
                                    // headers.
                                }
                            };
                    }
                    catch (Exception ex3)
                    {
                        Log("native: accept-language " +
                            "hook failed: " +
                            ex3.Message);
                    }
                    // The saved zoom (Display page of
                    // the preferences).
                    try
                    {
                        _web.ZoomFactor =
                            _appSettings.ZoomPercent /
                            100.0;
                    }
                    catch { /* cosmetic */ }
                    // The page language follows
                    // the UI language setting (X
                    // and Control Panel for
                    // Twitter read theirs from
                    // the page).
                    ApplyPageLanguage(false);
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
            // The media sniffer runs as a
            // document-created script so it can wrap
            // fetch/XHR before the page's code and
            // catch even the first timeline load; it
            // reports tweet media back through
            // 'twui:media:' messages.
            try
            {
                await core
                    .AddScriptToExecuteOnDocumentCreatedAsync(
                        ReadAsset("media-sniff.js"));
                Log("native: media sniffer armed");
            }
            catch (Exception ex)
            {
                Log("native: media sniffer failed: " +
                    ex.Message);
            }
            // The accent recolor for the page
            // itself: overrides the inline
            // styles X paints in its default
            // blue with twui's accent color.
            // Driven by twui's own setting only
            // (never the CPT config), so CPT
            // exports stay untouched.
            try
            {
                string accentScript =
                    ReadAsset("accent.js").Replace(
                        "__TWUI_ACCENT__",
                        Theme.ToHex(Theme.Accent));
                await core
                    .AddScriptToExecuteOnDocumentCreatedAsync(
                        accentScript);
                Log("native: accent style armed");
            }
            catch (Exception ex)
            {
                Log("native: accent style failed: " +
                    ex.Message);
            }
            core.NewWindowRequested += OnNewWindow;
            core.ContextMenuRequested +=
                OnContextMenuRequested;
            core.ContainsFullScreenElementChanged +=
                OnFullScreenElementChanged;
            core.NavigationStarting += OnNavStarting;
            core.WebMessageReceived += (s, a) =>
            {
                try
                {
                    string msg =
                        a.TryGetWebMessageAsString();
                    if (string.IsNullOrEmpty(msg) ||
                        msg.Length >
                            MaxMediaPayloadChars + 64)
                    {
                        return;
                    }
                    if (msg == "twui:open-settings")
                    {
                        OpenPreferences();
                        return;
                    }
                    if (msg.StartsWith(
                        "twui:accent:",
                        StringComparison.Ordinal))
                    {
                        Log("native: page accent: " +
                            msg.Substring(12));
                        return;
                    }
                    if (msg.StartsWith(
                        "twui:copy-image:",
                        StringComparison.Ordinal))
                    {
                        HandleCopyImageMessage(
                            msg.Substring(
                                "twui:copy-image:"
                                    .Length));
                        return;
                    }
                    if (msg.StartsWith(
                        "twui:download:",
                        StringComparison.Ordinal))
                    {
                        HandleDownloadMessage(
                            msg.Substring(
                                "twui:download:"
                                    .Length));
                        return;
                    }
                    if (msg.StartsWith(
                        "twui:media:",
                        StringComparison.Ordinal))
                    {
                        HandleMediaMessage(
                            msg.Substring(
                                "twui:media:".Length));
                        return;
                    }
                    if (msg.StartsWith(
                        "twui:bookmark:",
                        StringComparison.Ordinal))
                    {
                        HandleBookmarkMessage(
                            msg.Substring(
                                "twui:bookmark:"
                                    .Length));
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

        // The right-click menu, pruned: the
        // WebView2 default carries developer
        // items (inspect, the "other tools"
        // submenu) and page actions a dedicated
        // X client has no use for (print, save
        // page, save link). What stays is what
        // the menu is for — navigation, and on
        // images: copy image, copy image link,
        // save image. The kept items are the
        // WebView's own, so their actions work
        // exactly as in a browser.
        private void OnContextMenuRequested(
            object sender,
            CoreWebView2ContextMenuRequestedEventArgs
                e)
        {
            try
            {
                var items = e.MenuItems;
                var drop = new[]
                {
                    "inspect", "other", "print",
                    "saveAs", "saveLinkAs",
                };
                for (int i = items.Count - 1;
                    i >= 0; i--)
                {
                    string name =
                        items[i].Name ?? "";
                    bool remove = false;
                    for (int j = 0;
                        j < drop.Length; j++)
                    {
                        if (name == drop[j])
                        {
                            remove = true;
                            break;
                        }
                    }
                    // The runtime's names for
                    // the developer items are
                    // not the documented ones on
                    // every version: the Inspect
                    // item is caught by name
                    // fragment, and the "other
                    // tools" entry is the default
                    // menu's only submenu, so it
                    // is caught by kind.
                    if (name.IndexOf("inspect",
                            StringComparison
                            .OrdinalIgnoreCase) >= 0)
                    {
                        remove = true;
                    }
                    if (items[i].Kind ==
                        CoreWebView2ContextMenuItemKind
                            .Submenu)
                    {
                        remove = true;
                    }
                    if (remove)
                    {
                        Log("native: context " +
                            "menu drop: " + name);
                        items.RemoveAt(i);
                    }
                }
                // Pruning can strand separators
                // (first, last, or doubled);
                // remove those too.
                for (int i = items.Count - 1;
                    i >= 0; i--)
                {
                    if (items[i].Kind !=
                        CoreWebView2ContextMenuItemKind
                            .Separator)
                    {
                        continue;
                    }
                    bool stranded =
                        i == 0 ||
                        i == items.Count - 1 ||
                        items[i - 1].Kind ==
                            CoreWebView2ContextMenuItemKind
                                .Separator;
                    if (stranded)
                    {
                        items.RemoveAt(i);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("native: context menu " +
                    "prune failed: " + ex.Message);
            }
        }

        private async void OnNavCompleted(object sender,
            CoreWebView2NavigationCompletedEventArgs a)
        {
          // async void: nothing may escape.
          try
          {
            // A finished load settles the reload
            // button's spin (success or not).
            if (_reloadBtn != null)
            {
                _reloadBtn.StopSpin();
            }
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
                    _injectScript =
                        await BuildInjectScriptAsync();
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
          catch (Exception ex)
          {
            Log("native: nav completed failed: " +
                ex.Message);
          }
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
        // window behavior (always-on-top, opacity,
        // the image viewer toggle) and the
        // minimize-to-suspend memory saver
        // --------------------------------------------------
        // Applies the saved window-behavior
        // settings to the live window. Called at
        // startup and whenever the preferences
        // change them.
        private void ApplyWindowSettings()
        {
            if (_appSettings == null) return;
            try
            {
                TopMost = _appSettings.AlwaysOnTop;
                int pct = _appSettings.OpacityPercent;
                if (pct < 40) pct = 40;
                if (pct > 100) pct = 100;
                Opacity = pct / 100.0;
            }
            catch { /* window not ready */ }
            try
            {
                if (_web != null &&
                    _web.CoreWebView2 != null)
                {
                    _ = _web.ExecuteScriptAsync(
                        "window.__twuiSetNav && window.__twuiSetNav(" + _appSettings.NavSpacing + ");" + "window.__twuiSetFont && " +
                        "window.__twuiSetFont('" +
                        EscapeJsSingleQuoted(
                            _appSettings.FontFamily) +
                        "')");
                    _ = _web.ExecuteScriptAsync(
                        "window.__twuiSetViewerEnabled " +
                        "&& window." +
                        "__twuiSetViewerEnabled(" +
                        (_appSettings.ImageViewer
                            ? "true" : "false") +
                        ")");
                }
            }
            catch { /* page not ready */ }
            // The bookmarks feature toggles live
            // too: title bar button plus the
            // page-side folder buttons.
            try
            {
                if (_bookmarksBtn != null)
                {
                    _bookmarksBtn.Visible =
                        _appSettings.LocalBookmarks;
                }
                PushBookmarkState();
            }
            catch { /* not ready yet */ }
        }

        // Suspend the WebView while the window
        // is minimized (when the setting allows)
        // and resume it when the window comes
        // back. Suspending stops the renderer
        // and frees most of the page's memory;
        // X reconnects on its own after a
        // resume, the same as after a hidden tab
        // becomes visible again.
        private async void UpdateSuspendState()
        {
            try
            {
                var core = _web != null
                    ? _web.CoreWebView2 : null;
                if (core == null) return;
                if (WindowState ==
                        FormWindowState.Minimized &&
                    _appSettings != null &&
                    _appSettings.SuspendOnMinimize &&
                    !core.IsSuspended)
                {
                    bool ok =
                        await core.TrySuspendAsync();
                    Log("native: suspend " +
                        (ok ? "ok" : "refused"));
                }
                else if (WindowState !=
                        FormWindowState.Minimized &&
                    core.IsSuspended)
                {
                    core.Resume();
                    Log("native: resumed");
                }
            }
            catch (Exception ex)
            {
                Log("native: suspend failed: " +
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

        // Releases are tagged exactly
        // "vbeta-N"; anything else is not a
        // twui update, whatever digits it ends
        // with.
        private static int ParseBeta(string tag)
        {
            if (string.IsNullOrEmpty(tag) ||
                !tag.StartsWith("vbeta-",
                    StringComparison.Ordinal))
            {
                return -1;
            }
            string rest = tag.Substring(6);
            if (rest.Length == 0 || rest.Length > 6)
            {
                return -1;
            }
            foreach (char c in rest)
            {
                if (c < '0' || c > '9')
                {
                    return -1;
                }
            }
            int n;
            return int.TryParse(rest, out n) && n > 0
                ? n : -1;
        }

        private void ReportUpdateStatus(string text)
        {
            try
            {
                if (_aboutForm != null &&
                    !_aboutForm.IsDisposed &&
                    _aboutForm.Visible)
                {
                    _aboutForm.SetUpdateStatus(text);
                }
            }
            catch { /* status is cosmetic */ }
        }

        // The installer URL must be exactly the
        // expected asset of the expected release
        // on github.com — the API response is
        // not trusted to point the installer
        // download (which is then executed)
        // anywhere else.
        private static bool IsValidUpdateUrl(
            string url, int latest, string assetName)
        {
            Uri uri;
            if (string.IsNullOrEmpty(url) ||
                !Uri.TryCreate(url,
                    UriKind.Absolute, out uri))
            {
                return false;
            }
            if (uri.Scheme != Uri.UriSchemeHttps ||
                uri.Host != "github.com" ||
                !uri.IsDefaultPort ||
                !string.IsNullOrEmpty(uri.UserInfo))
            {
                return false;
            }
            string expected =
                "/ruka9dx/twui/releases/download/" +
                "vbeta-" + latest + "/" + assetName;
            return string.Equals(uri.AbsolutePath,
                expected,
                StringComparison.Ordinal);
        }

        private const long MaxUpdateBytes =
            200L * 1024 * 1024;

        private async Task CheckForUpdateAsync(bool manual)
        {
            if (_updateChecking) return;
            _updateChecking = true;
            string installerPath = null;
            try
            {
                string tag = null;
                string url = null;
                string assetName = null;
                long assetSize = -1;
                string assetDigest = null;
                using (var http = new HttpClient())
                {
                    http.DefaultRequestHeaders.UserAgent
                        .ParseAdd("twui-update-check");
                    http.Timeout =
                        TimeSpan.FromSeconds(15);
                    string json;
                    using (var resp = await http
                        .GetAsync(
                            "https://api.github.com/" +
                            "repos/ruka9dx/twui/" +
                            "releases/latest",
                            HttpCompletionOption
                                .ResponseHeadersRead))
                    {
                        resp
                            .EnsureSuccessStatusCode();
                        json = await
                            ReadStringLimitedAsync(
                                resp.Content,
                                1024 * 1024);
                    }
                    var root = new JavaScriptSerializer
                    {
                        MaxJsonLength = 1024 * 1024,
                        RecursionLimit = 32,
                    }.Deserialize<
                        Dictionary<string, object>>(
                            json);
                    if (root == null)
                    {
                        throw new InvalidDataException(
                            "bad release data");
                    }
                    object tagObj;
                    if (root.TryGetValue(
                            "tag_name", out tagObj))
                    {
                        tag = tagObj as string;
                    }
                    int parsed = ParseBeta(tag);
                    string expectedName = parsed > 0
                        ? "twui-setup-vbeta-" +
                            parsed + ".exe"
                        : null;
                    object assetsObj;
                    var assets = root.TryGetValue(
                            "assets", out assetsObj)
                        ? AsObjectList(assetsObj)
                        : new List<object>();
                    foreach (var a in assets)
                    {
                        var d = a as
                            Dictionary<string, object>;
                        if (d == null) continue;
                        object nameObj;
                        var name = d.TryGetValue(
                                "name", out nameObj)
                            ? nameObj as string
                            : null;
                        // Exactly the installer for
                        // this tag, not merely
                        // something setup-like.
                        if (expectedName == null ||
                            name != expectedName)
                        {
                            continue;
                        }
                        object urlObj;
                        url = d.TryGetValue(
                                "browser_download_url",
                                out urlObj)
                            ? urlObj as string
                            : null;
                        assetName = name;
                        object sizeObj;
                        if (d.TryGetValue(
                                "size", out sizeObj) &&
                            sizeObj != null)
                        {
                            try
                            {
                                assetSize =
                                    Convert.ToInt64(
                                        sizeObj);
                            }
                            catch
                            {
                                assetSize = -1;
                            }
                        }
                        object digestObj;
                        if (d.TryGetValue(
                                "digest", out digestObj))
                        {
                            assetDigest =
                                digestObj as string;
                        }
                        break;
                    }
                }
                int latest = ParseBeta(tag);
                if (latest < 0)
                {
                    if (manual)
                    {
                        ReportUpdateStatus(
                            Loc.T("最新のリリースが" +
                            "見つかりませんでした"));
                    }
                    return;
                }
                if (latest <= CurrentBeta())
                {
                    if (manual)
                    {
                        ReportUpdateStatus(
                            string.Format(Loc.T(
                                "最新版です (vbeta-{0})"),
                                CurrentBeta()));
                    }
                    return;
                }
                if (!IsValidUpdateUrl(
                        url, latest, assetName) ||
                    assetSize == 0 ||
                    assetSize > MaxUpdateBytes)
                {
                    // A newer tag without the exact
                    // expected installer asset is
                    // not something to offer (let
                    // alone execute).
                    Log("native: update asset " +
                        "rejected for vbeta-" +
                        latest);
                    if (manual)
                    {
                        ReportUpdateStatus(Loc.T(
                            "確認できませんでした"));
                    }
                    return;
                }
                ReportUpdateStatus(
                    Loc.T("新しいバージョンがあります") +
                    ": vbeta-" + latest);
                var owner = (Form)(
                    _aboutForm != null &&
                    !_aboutForm.IsDisposed &&
                    _aboutForm.Visible
                        ? (object)_aboutForm
                        : this);
                var answer = MessageBox.Show(
                    owner,
                    string.Format(Loc.T(
                        "twui vbeta-{0} " +
                        "が公開されています。\n" +
                        "ダウンロードしてインストール" +
                        "しますか？（twui は終了します）"),
                        latest),
                    Loc.T("アップデート"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (answer != DialogResult.Yes)
                {
                    return;
                }
                ReportUpdateStatus(Loc.T("ダウンロード中…"));
                byte[] bytes;
                using (var http = new HttpClient())
                {
                    http.DefaultRequestHeaders.UserAgent
                        .ParseAdd("twui-update-check");
                    http.Timeout =
                        TimeSpan.FromMinutes(5);
                    using (var resp = await http
                        .GetAsync(url,
                            HttpCompletionOption
                                .ResponseHeadersRead))
                    {
                        resp
                            .EnsureSuccessStatusCode();
                        bytes = await
                            ReadBytesLimitedAsync(
                                resp.Content,
                                MaxUpdateBytes);
                    }
                }
                // Verify before anything is
                // executed: size matches the
                // release metadata when present,
                // the SHA-256 digest matches when
                // GitHub provides one, and the
                // payload at least looks like a
                // Windows executable.
                if (bytes.Length == 0 ||
                    (assetSize > 0 &&
                        bytes.Length != assetSize) ||
                    bytes.Length < 2 ||
                    bytes[0] != 0x4D ||
                    bytes[1] != 0x5A)
                {
                    throw new InvalidDataException(
                        "update size/format mismatch");
                }
                if (!string.IsNullOrEmpty(
                        assetDigest))
                {
                    string expectedHash = null;
                    if (assetDigest.StartsWith(
                            "sha256:",
                            StringComparison
                                .OrdinalIgnoreCase))
                    {
                        expectedHash =
                            assetDigest.Substring(7)
                                .Trim();
                    }
                    string actualHash;
                    using (var sha =
                        SHA256.Create())
                    {
                        actualHash = BitConverter
                            .ToString(
                                sha.ComputeHash(bytes))
                            .Replace("-", "");
                    }
                    if (expectedHash == null ||
                        expectedHash.Length != 64 ||
                        !string.Equals(actualHash,
                            expectedHash,
                            StringComparison
                                .OrdinalIgnoreCase))
                    {
                        throw new
                            InvalidDataException(
                                "update digest " +
                                "mismatch");
                    }
                    Log("native: update digest " +
                        "verified");
                }
                else
                {
                    Log("native: update has no " +
                        "digest; relying on https " +
                        "origin, exact asset name " +
                        "and size");
                }
                // Unpredictable name, created
                // exclusively, so a pre-planted
                // file in the temp folder cannot
                // be what gets executed.
                installerPath = Path.Combine(
                    Path.GetTempPath(),
                    "twui-setup-vbeta-" + latest +
                    "-" + Guid.NewGuid()
                        .ToString("N") + ".exe");
                using (var fs = new FileStream(
                    installerPath, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None))
                {
                    await fs.WriteAsync(
                        bytes, 0, bytes.Length);
                }
                Log("native: update downloaded: " +
                    installerPath);
                var started = Process.Start(
                    new ProcessStartInfo
                    {
                        FileName = installerPath,
                        UseShellExecute = true,
                    });
                if (started == null)
                {
                    throw new InvalidOperationException(
                        "installer did not start");
                }
                installerPath = null;
                Application.Exit();
            }
            catch (Exception ex)
            {
                Log("native: update check failed: " +
                    ex.Message);
                if (installerPath != null)
                {
                    try
                    {
                        if (File.Exists(
                                installerPath))
                        {
                            File.Delete(
                                installerPath);
                        }
                    }
                    catch { /* temp leftover */ }
                }
                if (manual)
                {
                    ReportUpdateStatus(
                        Loc.T("確認できませんでした"));
                }
            }
            finally
            {
                _updateChecking = false;
            }
        }

        // The x.com cookies, for the all-settings
        // backup in the preferences: the login
        // session lives in the profile's cookies,
        // not in any settings file, so a backup
        // that skipped them could never restore
        // the signed-in state after a reset.
        private async Task<
            List<Dictionary<string, object>>>
            ExportCookiesAsync()
        {
            var list =
                new List<Dictionary<string, object>>();
            try
            {
                var manager =
                    _web.CoreWebView2.CookieManager;
                var cookies = await manager
                    .GetCookiesAsync("https://x.com/");
                foreach (var cookie in cookies)
                {
                    list.Add(
                        new Dictionary<string, object>
                        {
                            { "name", cookie.Name },
                            { "value", cookie.Value },
                            { "domain",
                                cookie.Domain },
                            { "path", cookie.Path },
                            { "expires",
                                cookie.IsSession
                                    ? ""
                                    : cookie.Expires
                                        .ToUniversalTime()
                                        .ToString("o") },
                            { "secure",
                                cookie.IsSecure },
                            { "httpOnly",
                                cookie.IsHttpOnly },
                            { "sameSite",
                                cookie.SameSite
                                    .ToString() },
                        });
                }
            }
            catch { /* backup is best-effort */ }
            return list;
        }

        private async Task ImportCookiesAsync(
            List<Dictionary<string, object>> items)
        {
            try
            {
                if (items == null) return;
                var manager =
                    _web.CoreWebView2.CookieManager;
                int seenCookies = 0;
                foreach (var item in items)
                {
                    if (++seenCookies > 1000)
                    {
                        break;
                    }
                    try
                    {
                        var name = item.ContainsKey(
                            "name")
                            ? item["name"] as string
                            : null;
                        var value = item.ContainsKey(
                            "value")
                            ? item["value"] as string
                            : null;
                        var domain = item.ContainsKey(
                            "domain")
                            ? item["domain"] as string
                            : null;
                        if (name == null ||
                            value == null ||
                            domain == null)
                        {
                            continue;
                        }
                        // Backups hold x.com session
                        // cookies only; a crafted
                        // backup must not plant
                        // cookies for other sites.
                        string bareDomain = domain
                            .TrimStart('.')
                            .ToLowerInvariant();
                        if (bareDomain != "x.com" &&
                            !bareDomain.EndsWith(
                                ".x.com") &&
                            bareDomain !=
                                "twitter.com" &&
                            !bareDomain.EndsWith(
                                ".twitter.com"))
                        {
                            continue;
                        }
                        if (name.Length == 0 ||
                            name.Length > 256 ||
                            name.IndexOfAny(
                                new[] { '=', ';', ' ',
                                    '\r', '\n', '\t' })
                                >= 0 ||
                            !IsValidCookieValue(value))
                        {
                            continue;
                        }
                        var path = item.ContainsKey(
                            "path")
                            ? item["path"] as string
                            : null;
                        if (path != null &&
                            (!path.StartsWith("/") ||
                                path.Length > 1024 ||
                                path.IndexOfAny(
                                    new[] { ';', ' ',
                                        '\r', '\n' })
                                    >= 0))
                        {
                            path = "/";
                        }
                        var cookie = manager
                            .CreateCookie(name, value,
                                domain,
                                string.IsNullOrEmpty(path)
                                    ? "/"
                                    : path);
                        object v;
                        if (item.TryGetValue(
                                "expires", out v) &&
                            v is string &&
                            !string.IsNullOrEmpty(
                                (string)v))
                        {
                            DateTime expires;
                            if (DateTime.TryParse(
                                    (string)v, null,
                                    DateTimeStyles
                                        .RoundtripKind,
                                    out expires))
                            {
                                cookie.Expires = expires;
                            }
                        }
                        if (item.TryGetValue(
                                "secure", out v) &&
                            v is bool)
                        {
                            cookie.IsSecure = (bool)v;
                        }
                        if (item.TryGetValue(
                                "httpOnly", out v) &&
                            v is bool)
                        {
                            cookie.IsHttpOnly = (bool)v;
                        }
                        if (item.TryGetValue(
                                "sameSite", out v) &&
                            v is string)
                        {
                            Microsoft.Web.WebView2.Core
                                .CoreWebView2CookieSameSiteKind
                                kind;
                            if (Enum.TryParse(
                                    (string)v,
                                    out kind))
                            {
                                cookie.SameSite = kind;
                            }
                        }
                        manager.AddOrUpdateCookie(
                            cookie);
                    }
                    catch { /* skip a bad cookie */ }
                }
                // Reload so the page picks the
                // restored session up.
                _web.CoreWebView2.Reload();
            }
            catch { /* restore is best-effort */ }
            await Task.CompletedTask;
        }

        private async void OpenPreferences()
        {
          // async void: nothing may escape
          // (the inner catch shows the dialog).
          try
          {
            // The settings button toggles: with
            // the window-style preferences open, a
            // second press closes them (in the
            // overlay style the shade covers the
            // button, so this is the window style's
            // way out besides the close glyph).
            if (_preferencesForm != null &&
                _preferencesForm.Visible)
            {
                _preferencesForm.Hide();
                return;
            }
            if (_web.CoreWebView2 == null)
            {
                return;
            }
            Log("native: preferences opening");
            try
            {
                if (_settingsForm == null)
                {
                    _settingsForm =
                        new SettingsForm(LoadMetaRoot());
                }
                var cfg = await ReadConfigAsync();
                _settingsForm.PresetDir = _stateDir;
                _settingsForm.SetConfig(cfg);
                // Changes are applied live while the
                // window is open (like the official
                // options page), so there is nothing to
                // collect when it closes.
                _settingsForm.ApplyConfig =
                    json => PostConfigLive(json);
                if (_aboutForm == null)
                {
                    _aboutForm = new AboutForm();
                    _aboutForm.CheckUpdate =
                        () =>
                        {
                            _ = CheckForUpdateAsync(
                                true);
                        };
                }
                if (_preferencesForm == null)
                {
                    _preferencesForm =
                        new PreferencesForm(
                            _settingsForm, _aboutForm,
                            _appDir,
                            _stateDir, _appSettings,
                            () => _appSettings.Save(
                                _stateDir),
                            pct =>
                            {
                                try
                                {
                                    _web.ZoomFactor =
                                        pct / 100.0;
                                }
                                catch { /* not ready */ }
                            },
                            () =>
                            {
                                // Reset: flag it and
                                // exit; the next start
                                // wipes the state
                                // folder (see the
                                // constructor).
                                try
                                {
                                    Directory
                                        .CreateDirectory(
                                            _stateDir);
                                    File.WriteAllText(
                                        Path.Combine(
                                            _stateDir,
                                            "reset-pending" +
                                            ".txt"),
                                        "reset");
                                }
                                catch { /* best-effort */ }
                                Close();
                            },
                            () => ExportCookiesAsync(),
                            items =>
                                ImportCookiesAsync(
                                    items),
                            () =>
                            {
                                // Language changed:
                                // re-text everything
                                // in place — the
                                // preferences window
                                // stays open — and
                                // follow with the
                                // page language (X
                                // and Control Panel
                                // for Twitter read
                                // theirs from the
                                // page).
                                string oldLang =
                                    Loc.Current;
                                Loc.Current =
                                    _appSettings
                                        .Language;
                                if (_settingsBtn
                                    != null)
                                {
                                    _settingsBtn.Text =
                                        Loc.T("設定");
                                }
                                if (_bookmarksBtn
                                    != null)
                                {
                                    _bookmarksBtn.Text =
                                        Loc.T(
                                        "ブックマーク");
                                }
                                // The popup strings
                                // ride the state.
                                PushBookmarkState();
                                if (_preferencesForm
                                    != null)
                                {
                                    _preferencesForm
                                        .Relocalize(
                                            oldLang);
                                }
                                if (_settingsForm
                                    != null)
                                {
                                    _settingsForm
                                        .Relocalize(
                                            oldLang);
                                }
                                if (_aboutForm
                                    != null)
                                {
                                    _aboutForm
                                        .Relocalize(
                                            oldLang);
                                }
                                ApplyPageLanguage(
                                    true);
                            },
                            () =>
                            {
                                // Accent color
                                // changed: apply it
                                // to the live
                                // chrome that uses
                                // it.
                                Theme.Set(
                                    _appSettings
                                        .AccentColor);
                                if (_loadingSeg
                                    != null)
                                {
                                    _loadingSeg
                                        .BackColor =
                                        Theme.Accent;
                                }
                                if (_aboutForm
                                    != null)
                                {
                                    _aboutForm
                                        .ApplyAccent();
                                }
                                if (_settingsForm
                                    != null)
                                {
                                    _settingsForm
                                        .ApplyAccent();
                                }
                                PushAccentToPage();
                                if (_settingsBtn
                                    != null)
                                {
                                    try
                                    {
                                        using (var gearBmp =
                                            SettingsForm
                                            .GearBitmap(
                                                Theme
                                                .Accent))
                                        {
                                            ((RoundButton)
                                                _settingsBtn)
                                                .GlyphImage =
                                                new Bitmap(
                                                    gearBmp,
                                                    new Size(
                                                        18,
                                                        18));
                                        }
                                        _settingsBtn
                                            .Invalidate();
                                    }
                                    catch
                                    {
                                        // Glyph is
                                        // cosmetic.
                                    }
                                }
                                if (_bookmarksBtn
                                    != null)
                                {
                                    try
                                    {
                                        using (var folderBmp =
                                            BookmarkStore
                                            .FolderBitmap(
                                                Theme
                                                .Accent))
                                        {
                                            ((RoundButton)
                                                _bookmarksBtn)
                                                .GlyphImage =
                                                new Bitmap(
                                                    folderBmp,
                                                    new Size(
                                                        18,
                                                        18));
                                        }
                                        _bookmarksBtn
                                            .Invalidate();
                                    }
                                    catch
                                    {
                                        // Glyph is
                                        // cosmetic.
                                    }
                                }
                                // Button highlights
                                // and the popup use
                                // the accent too.
                                PushBookmarkState();
                                if (_preferencesForm
                                    != null)
                                {
                                    _preferencesForm
                                        .ApplyAccent();
                                }
                            },
                            () => ApplyWindowSettings());
                    // When the overlay style hides
                    // the window, its dim backdrop
                    // goes away with it.
                    _preferencesForm.VisibleChanged +=
                        (s2, e2) =>
                        {
                            bool visible = false;
                            try
                            {
                                visible =
                                    _preferencesForm
                                        .Visible;
                            }
                            catch
                            {
                                // Being disposed:
                                // treat as hidden.
                                visible = false;
                            }
                            if (!visible)
                            {
                                CloseShade();
                            }
                        };
                }
                // Two presentations, chosen in the
                // general preferences: a centered
                // overlay over a dim shade (click
                // outside or Esc dismisses it), or
                // a normal movable window.
                if (_appSettings.PrefsStyle ==
                    "overlay")
                {
                    _preferencesForm
                        .SetOverlayStyle(true);
                    _preferencesForm.SetSizePreset(
                        _appSettings.PrefsSize);
                    ShowShade(() =>
                    {
                        if (_preferencesForm !=
                            null)
                        {
                            _preferencesForm.Hide();
                        }
                    });
                    // Centered on this window,
                    // growing from 94% as it
                    // appears (an instant cut felt
                    // abrupt to the user).
                    _preferencesForm.ShowOverlay(
                        this, Bounds);
                    return;
                }
                else
                {
                    _preferencesForm
                        .SetOverlayStyle(false);
                    _preferencesForm.SetSizePreset(
                        _appSettings.PrefsSize);
                }
                _preferencesForm.Show(this);
                _preferencesForm.Activate();
            }
            catch (Exception ex)
            {
                Log("native: preferences failed: " + ex);
                MessageBox.Show(
                    Loc.T("環境設定を開けませんでした。") +
                    "\n" + ex.Message,
                    "twui", MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
          }
          catch (Exception ex)
          {
            Log("native: preferences failed: " +
                ex.Message);
          }
        }

        // The dim backdrop behind the overlay-style
        // preferences. It covers the whole main
        // window, so page clicks land on it instead
        // of the page; clicking it dismisses the
        // preferences. It fades in and out rather
        // than cutting: appearing at full strength
        // in one frame read as a flicker.
        private System.Windows.Forms.Timer
            _shadeTimer;
        private double _shadeFrom;
        private double _shadeTo;
        private int _shadeT0;
        private int _shadeDur;
        private Action _shadeDismiss;

        // The shade covers the main window
        // only: a maximized window's rect
        // overhangs the screen by the frame
        // thickness, and the shade used to
        // spill that much onto neighbouring
        // windows/monitors.
        private Rectangle ShadeBounds()
        {
            var screen = Screen
                .FromControl(this).Bounds;
            var rect = Rectangle.Intersect(
                Bounds, screen);
            return rect.Width > 0 &&
                rect.Height > 0
                ? rect : Bounds;
        }

        private void ShowShade(Action dismiss,
            int fadeMs = 450)
        {
            _shadeDismiss = dismiss;
            if (_shade != null)
            {
                // Reopening during the fade-out:
                // reuse the same shade and fade
                // back in.
                _shade.Bounds = ShadeBounds();
                FadeShade(0.6, fadeMs);
                return;
            }
            _shade = new Form
            {
                FormBorderStyle =
                    FormBorderStyle.None,
                StartPosition =
                    FormStartPosition.Manual,
                Bounds = ShadeBounds(),
                BackColor = Color.Black,
                Opacity = 0,
                ShowInTaskbar = false,
            };
            _shade.Click += (s, e) =>
            {
                if (_shadeDismiss != null)
                {
                    _shadeDismiss();
                }
                else
                {
                    // Nothing to dismiss: never
                    // leave an orphaned shade
                    // covering the window.
                    CloseShadeNow();
                }
            };
            _shade.Show(this);
            FadeShade(0.6, fadeMs);
        }

        private void FadeShade(
            double to, int durationMs)
        {
            if (_shade == null) return;
            _shadeFrom = _shade.Opacity;
            _shadeTo = to;
            _shadeDur = durationMs;
            _shadeT0 = Environment.TickCount;
            if (_shadeTimer == null)
            {
                _shadeTimer =
                    new System.Windows.Forms.Timer
                    {
                        Interval = 15,
                    };
                _shadeTimer.Tick += (s, e) =>
                {
                    if (_shade == null)
                    {
                        _shadeTimer.Stop();
                        return;
                    }
                    double t = Math.Min(1.0,
                        (Environment.TickCount -
                            _shadeT0) /
                            (double)_shadeDur);
                    double ease = t < 0.5
                        ? 2 * t * t
                        : 1 - Math.Pow(
                            -2 * t + 2, 2) / 2;
                    _shade.Opacity = _shadeFrom +
                        (_shadeTo - _shadeFrom) *
                            ease;
                    if (t >= 1.0)
                    {
                        _shadeTimer.Stop();
                        if (_shadeTo <= 0)
                        {
                            CloseShadeNow();
                        }
                    }
                };
            }
            _shadeTimer.Start();
        }

        // Fades the shade out; the timer disposes
        // it when it reaches zero.
        private void CloseShade()
        {
            FadeShade(0, 200);
        }

        private void CloseShadeNow()
        {
            if (_shade != null)
            {
                _shade.Close();
                _shade.Dispose();
                _shade = null;
            }
        }

        // The BCP 47 locale for the page,
        // from the UI language setting.
        private string PageLocale()
        {
            return _appSettings.Language == "en"
                ? "en-US"
                : _appSettings.Language == "ko"
                    ? "ko-KR" : "ja-JP";
        }

        private string AcceptLanguageValue()
        {
            string locale = PageLocale();
            string primary =
                locale.Split('-')[0];
            return locale + "," + primary + ";q=0.9";
        }

        // The page language follows the UI
        // language: the environment is created
        // with it (navigator language), and the
        // Accept-Language header is overridden
        // per request from the live setting,
        // which is what X negotiates its
        // interface language from — and Control
        // Panel for Twitter takes its language
        // from the page, so it follows too. A
        // change therefore only needs a reload.
        // (If the X account has its own display
        // language fixed on X's side, that
        // still wins for the timeline itself.)
        // Sends the current accent color to
        // the page's recolor script (it also
        // persists it page-side, so reloads
        // keep it).
        private async void PushAccentToPage()
        {
            try
            {
                if (_web != null &&
                    _web.CoreWebView2 != null)
                {
                    await _web.CoreWebView2
                        .ExecuteScriptAsync(
                            "window.__twuiSetAccent" +
                            " && window" +
                            ".__twuiSetAccent('" +
                            Theme.ToHex(
                                Theme.Accent) +
                            "')");
                }
            }
            catch { /* page may be navigating */ }
        }

        private void ApplyPageLanguage(bool reload)
        {
            if (!reload) return;
            try
            {
                if (_web != null)
                {
                    _web.Reload();
                }
            }
            catch (Exception ex)
            {
                Log("native: page language " +
                    "failed: " + ex.Message);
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
                    raw == "null" ||
                    raw.Length > 4 * 1024 * 1024)
                {
                    return empty;
                }
                var ser = new JavaScriptSerializer
                {
                    MaxJsonLength = 4 * 1024 * 1024,
                };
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
            if (stream == null)
            {
                return new Dictionary<string, object>();
            }
            using (var s = stream)
            using (var r = new StreamReader(
                       s, Encoding.UTF8))
            {
                string text = r.ReadToEnd();
                if (text.Length > 4 * 1024 * 1024)
                {
                    return new Dictionary<
                        string, object>();
                }
                return new JavaScriptSerializer
                {
                    MaxJsonLength = 4 * 1024 * 1024,
                }.Deserialize<Dictionary<string, object>>(
                        text);
            }
        }

        // --------------------------------------------------
        // reveal the view once the page is ready
        // --------------------------------------------------
        private async void RevealSoon()
        {
            // async void: nothing may escape,
            // and a disposed form or a failed
            // initialization must not be
            // "revealed".
            try
            {
                if (_revealed || _initFailed)
                {
                    return;
                }
                _revealed = true;
                // Give CPT a moment to apply itself before the
                // page becomes visible.
                await Task.Delay(900);
                if (IsDisposed || _initFailed)
                {
                    return;
                }
                _web.Visible = true;
                HideLoading();
                Log("native: revealed");
                // One silent update check per launch; it
                // only speaks up when a newer release
                // exists. (RevealSoon runs once.) Can be
                // turned off on the General page of the
                // preferences window.
                if (_appSettings.CheckUpdatesOnStartup)
                {
                    _ = CheckForUpdateAsync(false);
                }
                // Prebuild the settings dialog in the
                // background of the UI thread so opening it
                // later is instant (building 119 rows on
                // demand made the app briefly unresponsive).
                if (!IsDisposed && IsHandleCreated)
                {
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
            }
            catch (Exception ex)
            {
                Log("native: reveal failed: " +
                    ex.Message);
            }
        }

        private async void RevealFallback()
        {
            try
            {
                await Task.Delay(8000);
                if (!_revealed && !_initFailed &&
                    !IsDisposed)
                {
                    _revealed = true;
                    _web.Visible = true;
                    HideLoading();
                    Log("native: revealed (fallback)");
                }
            }
            catch (Exception ex)
            {
                Log("native: reveal fallback " +
                    "failed: " + ex.Message);
            }
        }

        // --------------------------------------------------
        // session seeding from the old TUI login
        // --------------------------------------------------
        private static bool IsValidCookieValue(
            string value)
        {
            if (string.IsNullOrEmpty(value) ||
                value.Length > 4096)
            {
                return false;
            }
            foreach (char c in value)
            {
                if (c <= ' ' || c == ';' ||
                    c == ',' || c == '"')
                {
                    return false;
                }
            }
            return true;
        }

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
                if (path == null ||
                    new FileInfo(path).Length >
                        1024 * 1024)
                {
                    return;
                }
                var json = new JavaScriptSerializer
                {
                    MaxJsonLength = 1024 * 1024,
                    RecursionLimit = 32,
                }.Deserialize<Dictionary<string, object>>(
                        File.ReadAllText(path, Encoding.UTF8));
                if (json == null) return;
                object authObj, ct0Obj;
                string auth = json.TryGetValue(
                        "auth_token", out authObj)
                    ? authObj as string : null;
                string ct0 = json.TryGetValue(
                        "ct0", out ct0Obj)
                    ? ct0Obj as string : null;
                if (!IsValidCookieValue(auth) ||
                    !IsValidCookieValue(ct0))
                {
                    Log("native: cookie seed " +
                        "rejected (bad values)");
                    return;
                }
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
            string extra = ReadAsset("extra.js").Replace("__TWUI_FONT__", EscapeJsSingleQuoted(_appSettings.FontFamily)).Replace("__TWUI_NAV__", _appSettings.NavSpacing.ToString());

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
            string mediaDl = ReadAsset("media-dl.js");
            sb.Append("  try {\n");
            sb.Append(mediaDl);
            sb.Append("\n  } catch (e) { rep('mediadl-error', e); }\n");
            // The image viewer, with its saved
            // on/off state baked in (the
            // preferences can flip it live via
            // __twuiSetViewerEnabled).
            string viewer = ReadAsset("viewer.js");
            sb.Append("  window.__twuiViewerEnabled = ");
            sb.Append(_appSettings != null &&
                    _appSettings.ImageViewer
                ? "true" : "false");
            sb.Append(";\n");
            sb.Append("  try {\n");
            sb.Append(viewer);
            sb.Append("\n  } catch (e) { rep('viewer-error', e); }\n");
            // Local bookmark folders, with the
            // current state baked in (the host
            // re-pushes it after every change).
            string bookmarks =
                ReadAsset("bookmarks.js");
            sb.Append(
                "  window.__twuiBookmarkState = ");
            sb.Append(_bookmarkStore.StateJson(
                _appSettings != null &&
                _appSettings.LocalBookmarks));
            sb.Append(";\n");
            sb.Append("  try {\n");
            sb.Append(bookmarks);
            sb.Append("\n  } catch (e) { rep('bookmarks-error', e); }\n");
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
            {
                if (s == null ||
                    s.Length > 16 * 1024 * 1024)
                {
                    throw new InvalidDataException(
                        "asset missing or too large: " +
                        name);
                }
                using (var r = new StreamReader(
                           s, Encoding.UTF8))
                {
                    return r.ReadToEnd();
                }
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
                if (!File.Exists(path) ||
                    new FileInfo(path).Length >
                        4 * 1024 * 1024)
                {
                    continue;
                }
                try
                {
                    var ser = new JavaScriptSerializer
                    {
                        MaxJsonLength =
                            4 * 1024 * 1024,
                    };
                    var data = ser.Deserialize<
                        Dictionary<string, object>>(
                        File.ReadAllText(path, Encoding.UTF8));
                    if (data == null) continue;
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
            const long maxScriptBytes =
                16L * 1024 * 1024;
            try
            {
                if (File.Exists(path))
                {
                    long len =
                        new FileInfo(path).Length;
                    if (len > 0 &&
                        len <= maxScriptBytes)
                    {
                        return File.ReadAllText(
                            path, Encoding.UTF8);
                    }
                    Log("native: cpt cache rejected " +
                        "(size " + len + ")");
                    return null;
                }
            }
            catch (Exception ex)
            {
                Log("native: cpt cache failed: " +
                    ex.Message);
                return null;
            }
            try
            {
                ServicePointManager.SecurityProtocol |=
                    SecurityProtocolType.Tls12;
                using (var http = new HttpClient())
                {
                    http.DefaultRequestHeaders.UserAgent
                        .ParseAdd("twui");
                    http.Timeout =
                        TimeSpan.FromSeconds(60);
                    byte[] zip;
                    using (var resp = await http
                        .GetAsync(CptUrl,
                            HttpCompletionOption
                                .ResponseHeadersRead))
                    {
                        resp
                            .EnsureSuccessStatusCode();
                        zip = await
                            ReadBytesLimitedAsync(
                                resp.Content,
                                32L * 1024 * 1024);
                    }
                    using (var ms = new MemoryStream(zip))
                    using (var archive = new ZipArchive(
                               ms, ZipArchiveMode.Read))
                    {
                        var entry = archive.GetEntry("script.js");
                        if (entry == null ||
                            entry.Length == 0 ||
                            entry.Length >
                                maxScriptBytes)
                        {
                            return null;
                        }
                        string js;
                        using (var entryStream =
                                   entry.Open())
                        using (var jsStream =
                                   new MemoryStream())
                        {
                            await CopyLimitedAsync(
                                entryStream, jsStream,
                                maxScriptBytes);
                            js = Encoding.UTF8
                                .GetString(
                                    jsStream.ToArray());
                        }
                        if (string.IsNullOrEmpty(js))
                        {
                            return null;
                        }
                        Directory.CreateDirectory(folder);
                        File.WriteAllText(
                            path, js, Encoding.UTF8);
                        Log("native: cpt downloaded (" +
                            js.Length + " chars)");
                        return js;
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
                e.Cancel = true;
                return;
            }
            if (uri.Scheme != "http" && uri.Scheme != "https")
            {
                // Only about:blank may navigate
                // in-app; file:, data:, custom
                // protocol handlers etc. are
                // refused outright.
                if (uri.AbsoluteUri != "about:blank")
                {
                    e.Cancel = true;
                }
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
                // Shell-executing an arbitrary URI
                // from the page would invoke
                // whatever protocol handler it
                // names (file:, ms-*:, ...). Only
                // plain web links go out.
                Uri uri;
                if (!Uri.TryCreate(url,
                        UriKind.Absolute, out uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp &&
                        uri.Scheme !=
                            Uri.UriSchemeHttps) ||
                    string.IsNullOrEmpty(uri.Host) ||
                    !string.IsNullOrEmpty(uri.UserInfo))
                {
                    Log("native: external open " +
                        "rejected: " + url);
                    return;
                }
                System.Diagnostics.Process.Start(
                    new System.Diagnostics
                        .ProcessStartInfo(
                            uri.AbsoluteUri)
                    {
                        UseShellExecute = true
                    });
            }
            catch { /* nowhere to report to */ }
        }
    }

    // A button that paints only its rounded
    // shape. The stock Button renderer drew
    // stray straight frame lines outside the
    // region-clipped pill (visible in the user's
    // screenshot), so the fill and the content
    // are drawn by hand here; the window Region
    // (set by the host) clips the corners, and
    // nothing else is painted at all.
    internal enum CaptionGlyph
    {
        Minimize,
        Maximize,
        Restore,
        Close,
    }

    // One of the custom title bar's caption
    // buttons (minimize / maximize / restore /
    // close). The glyph is drawn with plain
    // GDI lines so it stays crisp at any DPI
    // without depending on an icon font.
    internal sealed class CaptionButton : Control
    {
        private bool _hot;
        private bool _down;
        private CaptionGlyph _glyph;

        public CaptionButton(CaptionGlyph glyph)
        {
            _glyph = glyph;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
            TabStop = false;
            Cursor = Cursors.Default;
        }

        public CaptionGlyph Glyph
        {
            get { return _glyph; }
            set
            {
                if (_glyph != value)
                {
                    _glyph = value;
                    Invalidate();
                }
            }
        }

        protected override void OnMouseEnter(
            EventArgs e)
        {
            base.OnMouseEnter(e);
            _hot = true;
            Invalidate();
        }

        protected override void OnMouseLeave(
            EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = false;
            _down = false;
            Invalidate();
        }

        protected override void OnMouseDown(
            MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _down = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(
            MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _down = false;
            Invalidate();
        }

        protected override void OnPaint(
            PaintEventArgs e)
        {
            var g = e.Graphics;
            if (_hot || _down)
            {
                Color bg;
                if (_glyph == CaptionGlyph.Close)
                {
                    bg = _down
                        ? Color.FromArgb(
                            153, 22, 35)
                        : Color.FromArgb(
                            232, 17, 35);
                }
                else
                {
                    bg = _down
                        ? Color.FromArgb(
                            63, 68, 72)
                        : Color.FromArgb(
                            47, 51, 54);
                }
                using (var brush =
                    new SolidBrush(bg))
                {
                    g.FillRectangle(brush,
                        ClientRectangle);
                }
            }
            g.SmoothingMode =
                System.Drawing.Drawing2D
                .SmoothingMode.AntiAlias;
            int cx = Width / 2;
            int cy = Height / 2;
            using (var pen = new Pen(
                Color.FromArgb(231, 233, 234),
                1f))
            {
                switch (_glyph)
                {
                    case CaptionGlyph.Minimize:
                        g.DrawLine(pen,
                            cx - 5, cy,
                            cx + 5, cy);
                        break;
                    case CaptionGlyph.Maximize:
                        g.DrawRectangle(pen,
                            cx - 5, cy - 5,
                            10, 10);
                        break;
                    case CaptionGlyph.Restore:
                        // The rear square, then
                        // the front one filled
                        // with the bar's black so
                        // it reads as overlapping.
                        g.DrawRectangle(pen,
                            cx - 2, cy - 6,
                            8, 8);
                        using (var brush =
                            new SolidBrush(
                                Color.Black))
                        {
                            g.FillRectangle(
                                brush,
                                cx - 6, cy - 2,
                                9, 9);
                        }
                        g.DrawRectangle(pen,
                            cx - 6, cy - 2,
                            9, 9);
                        break;
                    case CaptionGlyph.Close:
                        g.DrawLine(pen,
                            cx - 5, cy - 5,
                            cx + 5, cy + 5);
                        g.DrawLine(pen,
                            cx + 5, cy - 5,
                            cx - 5, cy + 5);
                        break;
                }
            }
        }
    }

    internal class RoundButton : Button
    {
        private Image _glyphImage;

        // The button owns the glyph: replacing
        // it disposes the previous bitmap, and
        // disposing the button disposes the
        // current one. (Accent changes used to
        // leak a bitmap pair every time.)
        public Image GlyphImage
        {
            get { return _glyphImage; }
            set
            {
                if (object.ReferenceEquals(
                        _glyphImage, value))
                {
                    return;
                }
                var old = _glyphImage;
                _glyphImage = value;
                if (old != null)
                {
                    old.Dispose();
                }
                try { Invalidate(); }
                catch { /* not created yet */ }
            }
        }

        protected override void Dispose(
            bool disposing)
        {
            if (disposing)
            {
                if (_glyphImage != null)
                {
                    _glyphImage.Dispose();
                    _glyphImage = null;
                }
            }
            base.Dispose(disposing);
        }

        protected bool _hover;

        protected override void OnMouseEnter(
            EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(
            EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void
            OnPaintBackground(PaintEventArgs e)
        {
            // Nothing: the region clips the
            // window, and the shape itself is
            // filled in OnPaint.
        }

        protected override void OnPaint(
            PaintEventArgs pe)
        {
            var g = pe.Graphics;
            g.SmoothingMode =
                SmoothingMode.AntiAlias;
            var rect = new Rectangle(
                0, 0, Width - 1, Height - 1);
            // Fill slightly PAST the region's
            // shape: the painted pill used to end
            // a pixel short of the region on the
            // right and bottom, and that unpainted
            // crescent kept whatever pixels it
            // last picked up (it could show up
            // red). The region clips the excess.
            var fillRect = new Rectangle(
                -1, -1, Width + 2, Height + 2);
            using (var path = PillPath(fillRect))
            using (var brush = new SolidBrush(
                _hover
                    ? Color.FromArgb(24, 24, 24)
                    : Color.Black))
            {
                // Not hovered: the title bar's
                // own black, so the button
                // blends into the bar and only
                // the glyph shows. Hovered: X's
                // own nav-item hover gray, just
                // a step above the black.
                g.FillPath(brush, path);
            }
            var fg = ForeColor;
            if (GlyphImage != null)
            {
                int iy = (Height -
                    GlyphImage.Height) / 2;
                g.DrawImage(GlyphImage, 12, iy);
                var textRect = new Rectangle(
                    38, 0, Width - 42, Height);
                TextRenderer.DrawText(g, Text,
                    Font, textRect, fg,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, Text,
                    Font, rect, fg,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix);
            }
        }

        private static GraphicsPath PillPath(
            Rectangle rect)
        {
            var path = new GraphicsPath();
            int d = rect.Height;
            path.AddArc(rect.Left, rect.Top,
                d, d, 90, 180);
            path.AddArc(rect.Right - d, rect.Top,
                d, d, 270, 180);
            path.CloseFigure();
            return path;
        }
    }

    // The title bar's reload button. The
    // arrow is drawn (an arc plus an open
    // chevron head, in the symbol glyph's
    // style) rather than taken from a font:
    // a font glyph's ring center cannot be
    // recovered reliably — the head biases
    // every estimate (bounds center, circle
    // fits) — and spinning around anything
    // but the ring's true center wobbles.
    // Drawn around the button's own center,
    // the axis is exact by construction.
    // StartSpin rotates it until the host
    // reports the load finished (StopSpin),
    // with a timeout so it never spins
    // forever.
    internal sealed class ReloadButton
        : RoundButton
    {
        private readonly Timer _spinTimer;
        private float _angle;
        private int _spinStart;

        public ReloadButton()
        {
            _spinTimer = new Timer
            {
                Interval = 30,
            };
            _spinTimer.Tick += (s, e) =>
            {
                if (Environment.TickCount -
                        _spinStart > 20000)
                {
                    StopSpin();
                    return;
                }
                _angle = (_angle + 18f) % 360f;
                Invalidate();
            };
        }

        public void StartSpin()
        {
            if (_spinTimer.Enabled) return;
            _angle = 0;
            _spinStart = Environment.TickCount;
            _spinTimer.Start();
            Invalidate();
        }

        public void StopSpin()
        {
            if (_spinTimer.Enabled)
            {
                _spinTimer.Stop();
            }
            if (_angle != 0)
            {
                _angle = 0;
                Invalidate();
            }
        }

        protected override void Dispose(
            bool disposing)
        {
            if (disposing)
            {
                _spinTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(
            PaintEventArgs pe)
        {
            var g = pe.Graphics;
            g.SmoothingMode =
                SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(
                _hover
                    ? Color.FromArgb(24, 24, 24)
                    : Color.Black))
            {
                g.FillEllipse(brush, -1, -1,
                    Width + 2, Height + 2);
            }
            var fg = ForeColor;
            float unit = Math.Min(Width, Height);
            float r = unit * 0.30f;
            g.TranslateTransform(
                Width / 2f, Height / 2f);
            g.RotateTransform(_angle);
            using (var pen = new Pen(fg,
                unit * 0.07f))
            {
                pen.StartCap =
                    System.Drawing.Drawing2D
                        .LineCap.Round;
                pen.EndCap =
                    System.Drawing.Drawing2D
                        .LineCap.Round;
                pen.LineJoin =
                    System.Drawing.Drawing2D
                        .LineJoin.Round;
                // Refresh: two arcs.
                g.DrawArc(pen, -r, -r,
                    r * 2, r * 2, 195, 115);
                g.DrawArc(pen, -r, -r,
                    r * 2, r * 2, 15, 115);
                float ah = r * 0.5f;
                // Head at top-right, pointing down.
                float hx = (float)(r *
                    Math.Cos(-20 * Math.PI / 180));
                float hy = (float)(r *
                    Math.Sin(-20 * Math.PI / 180));
                g.DrawLines(pen, new[]
                {
                    new PointF(hx - ah, hy),
                    new PointF(hx, hy),
                    new PointF(hx, hy - ah),
                });
                // Head at bottom-left, pointing up.
                float lx = (float)(r *
                    Math.Cos(160 * Math.PI / 180));
                float ly = (float)(r *
                    Math.Sin(160 * Math.PI / 180));
                g.DrawLines(pen, new[]
                {
                    new PointF(lx + ah, ly),
                    new PointF(lx, ly),
                    new PointF(lx, ly + ah),
                });
            }
            g.ResetTransform();
        }
    }
}
