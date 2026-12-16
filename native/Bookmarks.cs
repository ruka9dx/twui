// Local bookmark folders: tweets saved into
// named folders, stored entirely on this PC
// (bookmarks.json in the state folder), the
// way X Premium's bookmark folders work but
// without the subscription. The page side is
// assets/bookmarks.js (a folder button on
// every tweet with a checkbox popup); this
// file is the store plus the native window
// that lists what was saved. When media
// saving is on, the host also downloads the
// tweet's photos/videos into
// bookmarks-media/<tweet id>/ so they stay
// viewable after the original is deleted.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Twui
{
    internal sealed class BookmarkItem
    {
        public string Id { get; set; }
        public string Author { get; set; }
        public string Text { get; set; }
        // Remote thumbnail URL captured at save
        // time (shown when no media was saved).
        public string Image { get; set; }
        // ISO timestamp of the first save.
        public string Added { get; set; }
        public List<string> Folders { get; set; }
        // Saved media files, relative to the
        // state folder ("bookmarks-media/<id>/1.jpg").
        public List<string> Media { get; set; }

        public BookmarkItem()
        {
            Folders = new List<string>();
            Media = new List<string>();
        }
    }

    internal sealed class BookmarkStore
    {
        public List<string> Folders { get; set; }
        public List<BookmarkItem> Items { get; set; }

        public BookmarkStore()
        {
            Folders = new List<string>();
            Items = new List<BookmarkItem>();
        }

        private const string FileName =
            "bookmarks.json";
        private const string BackupFileName =
            "bookmarks.json.bak";

        // One lock for every store instance:
        // saves arrive from the UI thread and
        // from the background media download,
        // and a save serializing while another
        // thread mutates the lists could write
        // a torn file. Monitor is reentrant, so
        // the locked wrappers below may call
        // each other. (Callers that read Folders
        // / Items directly still do so on the UI
        // thread, where mutations also happen.)
        private static readonly object Sync =
            new object();

        public static BookmarkStore Load(
            string stateDir)
        {
            lock (Sync)
            {
                var store = TryLoad(Path.Combine(
                    stateDir, FileName));
                if (store != null) return store;
                store = TryLoad(Path.Combine(
                    stateDir, BackupFileName));
                if (store == null)
                {
                    return new BookmarkStore();
                }
                // The primary file is missing or
                // corrupt but the backup read
                // fine: restore the primary now,
                // otherwise the next Save would
                // move the corrupt primary over
                // the good backup.
                try
                {
                    File.Copy(
                        Path.Combine(stateDir,
                            BackupFileName),
                        Path.Combine(stateDir,
                            FileName),
                        true);
                }
                catch { /* backup still there */ }
                return store;
            }
        }

        private static BookmarkStore TryLoad(
            string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var ser =
                    new JavaScriptSerializer
                    {
                        MaxJsonLength =
                            int.MaxValue,
                    };
                var store = ser
                    .Deserialize<BookmarkStore>(
                        File.ReadAllText(path));
                if (store == null) return null;
                if (store.Folders == null)
                {
                    store.Folders =
                        new List<string>();
                }
                if (store.Items == null)
                {
                    store.Items = new
                        List<BookmarkItem>();
                }
                // A stray null entry must not
                // make the whole file unreadable
                // (that used to mean "start
                // empty" and lose everything).
                store.Folders.RemoveAll(
                    f => f == null);
                store.Items.RemoveAll(
                    i => i == null);
                foreach (var item in store.Items)
                {
                    if (item.Folders == null)
                    {
                        item.Folders = new
                            List<string>();
                    }
                    if (item.Media == null)
                    {
                        item.Media = new
                            List<string>();
                    }
                    item.Folders.RemoveAll(
                        f => f == null);
                    item.Media.RemoveAll(
                        m => m == null);
                }
                return store;
            }
            catch { return null; }
        }

        // Atomic save: write a temp file in the
        // same folder, flush it to disk, then
        // swap it over bookmarks.json, keeping
        // the previous file as bookmarks.json.bak.
        // A crash or power loss mid-save can no
        // longer truncate the only copy; Load
        // falls back to the backup.
        public void Save(string stateDir)
        {
            lock (Sync)
            {
                string tmp = null;
                try
                {
                    Directory.CreateDirectory(
                        stateDir);
                    var ser =
                        new JavaScriptSerializer
                        {
                            MaxJsonLength =
                                int.MaxValue,
                        };
                    string json =
                        ser.Serialize(this);
                    if (string.IsNullOrEmpty(json))
                    {
                        return;
                    }
                    string path = Path.Combine(
                        stateDir, FileName);
                    string backup = Path.Combine(
                        stateDir, BackupFileName);
                    tmp = Path.Combine(stateDir,
                        FileName + "." +
                        Guid.NewGuid()
                            .ToString("N") +
                        ".tmp");
                    using (var fs = new FileStream(
                        tmp, FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None))
                    using (var writer =
                        new StreamWriter(fs))
                    {
                        writer.Write(json);
                        writer.Flush();
                        fs.Flush(true);
                    }
                    if (File.Exists(path))
                    {
                        try
                        {
                            File.Replace(
                                tmp, path, backup);
                        }
                        catch
                        {
                            // Replace can be
                            // refused while another
                            // program holds the
                            // file; keep the backup
                            // first so a crash
                            // mid-swap still leaves
                            // a recoverable copy.
                            File.Copy(path, backup,
                                true);
                            File.Delete(path);
                            File.Move(tmp, path);
                        }
                    }
                    else
                    {
                        File.Move(tmp, path);
                    }
                    tmp = null;
                }
                catch { /* previous file kept */ }
                finally
                {
                    if (tmp != null)
                    {
                        try { File.Delete(tmp); }
                        catch { /* inert leftover */ }
                    }
                }
            }
        }

        public BookmarkItem Find(string id)
        {
            lock (Sync)
            {
                return FindLocked(id);
            }
        }

        private BookmarkItem FindLocked(
            string id)
        {
            if (id == null) return null;
            foreach (var item in Items)
            {
                if (item.Id == id) return item;
            }
            return null;
        }

        // Add or remove one tweet's membership
        // in one folder, creating the item (from
        // the page payload) on first save and
        // dropping it when its last folder goes.
        // Returns the item when it still exists
        // afterwards, else null. The caller
        // deletes saved media for items that
        // vanish (see RemoveItem).
        public BookmarkItem SetMembership(
            string id, string author, string text,
            string image, string folder, bool on)
        {
            lock (Sync)
            {
                return SetMembershipLocked(
                    id, author, text, image,
                    folder, on);
            }
        }

        private BookmarkItem
            SetMembershipLocked(
            string id, string author, string text,
            string image, string folder, bool on)
        {
            if (string.IsNullOrEmpty(id) ||
                string.IsNullOrEmpty(folder))
            {
                return Find(id);
            }
            var item = Find(id);
            if (on)
            {
                if (!Folders.Contains(folder))
                {
                    Folders.Add(folder);
                }
                if (item == null)
                {
                    item = new BookmarkItem
                    {
                        Id = id,
                        Author = author ?? "",
                        Text = text ?? "",
                        Image = image ?? "",
                        Added = DateTime.Now
                            .ToString("o"),
                    };
                    Items.Add(item);
                }
                else
                {
                    // Refresh the snapshot with
                    // whatever the page shows now.
                    if (!string.IsNullOrEmpty(author))
                    {
                        item.Author = author;
                    }
                    if (!string.IsNullOrEmpty(text))
                    {
                        item.Text = text;
                    }
                    if (!string.IsNullOrEmpty(image))
                    {
                        item.Image = image;
                    }
                }
                if (!item.Folders.Contains(folder))
                {
                    item.Folders.Add(folder);
                }
                return item;
            }
            if (item != null)
            {
                item.Folders.Remove(folder);
                if (item.Folders.Count == 0)
                {
                    Items.Remove(item);
                    return null;
                }
            }
            return item;
        }

        public bool CreateFolder(string name)
        {
            lock (Sync)
            {
                return CreateFolderLocked(name);
            }
        }

        private bool CreateFolderLocked(
            string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 ||
                Folders.Contains(name))
            {
                return false;
            }
            Folders.Add(name);
            return true;
        }

        public bool RenameFolder(
            string oldName, string newName)
        {
            lock (Sync)
            {
                return RenameFolderLocked(
                    oldName, newName);
            }
        }

        private bool RenameFolderLocked(
            string oldName, string newName)
        {
            newName = (newName ?? "").Trim();
            if (newName.Length == 0 ||
                oldName == newName ||
                Folders.Contains(newName))
            {
                return false;
            }
            int i = Folders.IndexOf(oldName);
            if (i < 0) return false;
            Folders[i] = newName;
            foreach (var item in Items)
            {
                int j = item.Folders
                    .IndexOf(oldName);
                if (j >= 0)
                {
                    item.Folders[j] = newName;
                }
            }
            return true;
        }

        // Delete a folder; items that were only
        // in it vanish too. Returns the vanished
        // items so the caller can delete their
        // saved media.
        public List<BookmarkItem> DeleteFolder(
            string name)
        {
            lock (Sync)
            {
                return DeleteFolderLocked(name);
            }
        }

        private List<BookmarkItem>
            DeleteFolderLocked(
            string name)
        {
            var gone = new List<BookmarkItem>();
            Folders.Remove(name);
            for (int i = Items.Count - 1;
                i >= 0; i--)
            {
                Items[i].Folders.Remove(name);
                if (Items[i].Folders.Count == 0)
                {
                    gone.Add(Items[i]);
                    Items.RemoveAt(i);
                }
            }
            return gone;
        }

        public BookmarkItem RemoveItem(string id)
        {
            lock (Sync)
            {
                return RemoveItemLocked(id);
            }
        }

        private BookmarkItem RemoveItemLocked(
            string id)
        {
            var item = Find(id);
            if (item != null)
            {
                Items.Remove(item);
            }
            return item;
        }

        public int CountIn(string folder)
        {
            lock (Sync)
            {
                return CountInLocked(folder);
            }
        }

        private int CountInLocked(string folder)
        {
            if (folder == null) return Items.Count;
            int n = 0;
            foreach (var item in Items)
            {
                if (item.Folders.Contains(folder))
                {
                    n++;
                }
            }
            return n;
        }

        // The state pushed into the page: folder
        // names, membership by tweet id, the
        // accent and the popup's strings.
        public string StateJson(bool enabled)
        {
            lock (Sync)
            {
                return StateJsonLocked(enabled);
            }
        }

        private string StateJsonLocked(
            bool enabled)
        {
            var saved = new Dictionary<
                string, List<string>>();
            foreach (var item in Items)
            {
                saved[item.Id] =
                    new List<string>(item.Folders);
            }
            var root = new Dictionary<
                string, object>
            {
                { "enabled", enabled },
                { "folders",
                    new List<string>(Folders) },
                { "saved", saved },
                { "accent",
                    Theme.ToHex(Theme.Accent) },
                { "strings",
                    new Dictionary<string, string>
                    {
                        { "title",
                            Loc.T("ブックマーク") },
                        { "placeholder",
                            Loc.T("新しいフォルダ") },
                        { "add", Loc.T("追加") },
                    } },
            };
            var ser = new JavaScriptSerializer
            {
                MaxJsonLength = int.MaxValue,
            };
            return ser.Serialize(root);
        }

        // The folder glyph for the title bar
        // button, drawn like the settings gear.
        internal static Bitmap FolderBitmap(
            Color color)
        {
            // Lucide "bookmark" (ISC), stroke style.
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode =
                    SmoothingMode.AntiAlias;
                using (var pen = new Pen(color, 2.4f))
                using (var path = new GraphicsPath())
                {
                    pen.LineJoin = LineJoin.Round;
                    path.AddPolygon(new[]
                    {
                        new PointF(8, 4),
                        new PointF(24, 4),
                        new PointF(24, 28),
                        new PointF(16, 22),
                        new PointF(8, 28),
                    });
                    g.DrawPath(pen, path);
                }
            }
            return bmp;
        }
    }

    // The bookmarks window: folders on the
    // left, saved tweets on the right. Modeless
    // so it can stay open while browsing;
    // clicking a tweet opens it in the main
    // window. The host owns persistence and
    // media downloading; this form mutates the
    // store and reports through callbacks.
    internal sealed class BookmarksForm : Form
    {
        private static readonly Color Bg =
            Color.FromArgb(10, 10, 13);
        private static readonly Color Card =
            Color.FromArgb(20, 20, 25);
        private static readonly Color Field =
            Color.FromArgb(30, 30, 36);
        private static readonly Color Muted =
            Color.FromArgb(165, 165, 175);

        private readonly BookmarkStore _store;
        private readonly string _stateDir;
        private readonly Action<string> _openTweet;
        private readonly Action _changed;
        private readonly Action<BookmarkItem>
            _saveMedia;
        // True when clicking a saved tweet
        // opens the viewer, false for the
        // original tweet (a preference).
        private readonly Func<bool>
            _clickOpensViewer;
        // View style + sort order live in the
        // app settings so they survive
        // restarts.
        private readonly AppSettings _settings;
        private readonly Action _saveSettings;

        private readonly Panel _folderList;
        private readonly Label _header;
        private readonly Button _deleteFolderBtn;
        private readonly Button _detailBtn;
        private readonly Button _galleryBtn;
        private readonly Button _sortBtn;
        private readonly TextBox _search;
        private readonly BookmarkItemsView _items;
        private string _selected; // null = all
        private int _thumbGeneration;
        private CancellationTokenSource _thumbCancellation =
            new CancellationTokenSource();
        private readonly SemaphoreSlim _thumbDecodeSlots =
            new SemaphoreSlim(1);
        private static readonly HttpClient ThumbnailHttp =
            new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(15),
            };
        static BookmarksForm()
        {
            ThumbnailHttp.DefaultRequestHeaders.UserAgent
                .ParseAdd("Mozilla/5.0");
            ThumbnailHttp.DefaultRequestHeaders.Referrer =
                new Uri("https://x.com/");
        }
        private readonly System.Windows.Forms.Timer
            _thumbLoadTimer = new System.Windows.Forms.Timer();
        private bool _thumbLoadInProgress;
        private readonly System.Windows.Forms.Timer
            _searchTimer = new System.Windows.Forms.Timer();
        private readonly HashSet<BookmarkItem> _thumbStarted =
            new HashSet<BookmarkItem>();
        private readonly HashSet<BookmarkItem> _thumbFailed =
            new HashSet<BookmarkItem>();
        private readonly Dictionary<BookmarkItem, Image>
            _thumbImages =
                new Dictionary<BookmarkItem, Image>();
        private readonly Dictionary<BookmarkItem, string>
            _thumbImageSources =
                new Dictionary<BookmarkItem, string>();
        private readonly Queue<KeyValuePair<BookmarkItem, Image>>
            _thumbImageOrder =
                new Queue<KeyValuePair<BookmarkItem, Image>>();
        private const int MaxCachedThumbnails = 48;
        // Thumbnail input caps: the remote URL
        // comes from the page / bookmarks.json,
        // so neither its byte size nor the
        // decoded dimensions can be trusted
        // (a small file can still expand to a
        // huge bitmap).
        private const long MaxThumbnailBytes =
            16L * 1024 * 1024;
        private const long MaxLocalThumbnailBytes =
            32L * 1024 * 1024;
        private const int MaxThumbnailDimension =
            8192;
        private const long MaxThumbnailPixels =
            25L * 1000 * 1000;
        private BookmarkItem _activeThumbItem;
        private readonly ContextMenuStrip _itemMenu =
            new ContextMenuStrip();
        private BookmarkItem _contextItem;

        // Custom title bar, matching the
        // settings window (dark, rounded
        // corners, edge-resizable).
        private Panel _titleBar;
        private Button _titleClose;
        private Button _titleMax;
        private Button _sizeBtn;
        // Overlay style: centred on the main
        // window, click outside / Esc closes,
        // size from the title-bar button.
        private bool _overlay;
        private Rectangle _hostBounds;
        private bool _dialogOpen;
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(
            IntPtr handle);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(
            IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(
            IntPtr hwnd, int index, int value);

        // For the scale form (see
        // TryStartScaleAnimation): a layered
        // window whose content is presented
        // with UpdateLayeredWindow.
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(
            IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(
            IntPtr hwnd, IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr
            CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(
            IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(
            IntPtr dc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(
            IntPtr obj);

        [System.Runtime.InteropServices
            .StructLayout(System.Runtime
            .InteropServices.LayoutKind
            .Sequential)]
        private struct UPoint
        {
            public int x;
            public int y;
        }

        [System.Runtime.InteropServices
            .StructLayout(System.Runtime
            .InteropServices.LayoutKind
            .Sequential)]
        private struct USize
        {
            public int cx;
            public int cy;
        }

        [System.Runtime.InteropServices
            .StructLayout(System.Runtime
            .InteropServices.LayoutKind
            .Sequential, Pack = 1)]
        private struct BlendFunc
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll")]
        private static extern bool
            UpdateLayeredWindow(
                IntPtr hwnd, IntPtr dcDst,
                ref UPoint ptDst, ref USize size,
                IntPtr dcSrc, ref UPoint ptSrc,
                int crKey, ref BlendFunc blend,
                int flags);


        // Overlay open animation, same spec
        // as the preferences window: grows
        // from 94% to full size around its
        // centre as a bitmap picture.
        private System.Windows.Forms.Timer
            _animTimer;
        // Landing fallback for the scale
        // animation; tracked so closing the
        // window (or the first paint) can stop
        // and dispose it instead of leaving it
        // to fire into a closed form.
        private System.Windows.Forms.Timer
            _landFallback;
        // True from ShowOverlay until the
        // window has landed; a second
        // ShowOverlay in that window used to
        // overwrite (and leak) the scale form
        // and bitmap of the first.
        private bool _animating;
        // Set on closing/dispose: animation
        // ticks, landing handlers and pending
        // thumbnail/viewer work check it before
        // touching the form.
        private bool _closed;
        private bool _cleanedUp;
        private bool _thumbSemaphoreDisposed;
        // Loads actually running (a cancelled
        // load may still be unwinding after
        // _thumbLoadInProgress was reset);
        // cleanup defers disposing the CTS /
        // semaphore until this reaches zero.
        private int _thumbLoadsInFlight;
        // Fonts and the form icon created here
        // are not disposed by WinForms; they
        // are owned and disposed in
        // CleanupResources.
        private readonly List<Font> _ownedFonts =
            new List<Font>();
        private Icon _formIcon;

        private Font OwnFont(Font font)
        {
            _ownedFonts.Add(font);
            return font;
        }
        private Rectangle _animStart;
        private Rectangle _animFinal;
        private int _animT0;
        private Form _scaleForm;
        private System.Drawing.Bitmap _scaleBmp;


        private const int TitleBarHeight = 38;

        // In-window media viewer: an overlay
        // panel with its own WebView2 (images
        // and video play right here; saved
        // files are served through a virtual
        // host mapping).
        private Panel _viewer;
        private WebView2 _viewerWeb;
        private bool _viewerReady;
        private Label _viewerTitle;
        private Label _viewerCounter;
        private BookmarkItem _viewerItem;
        // The viewer's playlist: every media
        // file of every tweet currently shown
        // in the list, so 前へ/次へ walks the
        // whole folder, not just one tweet.
        private sealed class ViewerEntry
        {
            public BookmarkItem Item;
            public string Url;
            public int IndexInItem;
            public int CountInItem;
        }

        private List<ViewerEntry>
            _viewerEntries =
                new List<ViewerEntry>();
        private int _viewerPos;
        // Bumped when the viewer opens/closes
        // so a slow WebView2 init cannot show
        // media after the viewer (or window)
        // was already closed.
        private int _viewerGeneration;
        // Items currently shown (folder +
        // search applied), newest first.
        private List<BookmarkItem> _shownItems =
            new List<BookmarkItem>();

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr hwnd, int msg, IntPtr wParam,
            IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int
            DwmSetWindowAttribute(
                IntPtr hwnd, int attr,
                ref int value, int size);

        [DllImport("uxtheme.dll",
            CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(
            IntPtr hwnd, string subAppName,
            string subIdList);

        [DllImport("user32.dll")]
        private static extern IntPtr
            GetMessageExtraInfo();

        // Dark scrollbars for the lists.
        private static void DarkScrollBar(
            Control control)
        {
            EventHandler apply = (s, e) =>
            {
                try
                {
                    SetWindowTheme(control.Handle,
                        "DarkMode_Explorer", null);
                }
                catch { /* cosmetic */ }
            };
            if (control.IsHandleCreated)
            {
                apply(control, EventArgs.Empty);
            }
            control.HandleCreated += apply;
        }

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(
            IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int
            GetSystemMetrics(int index);

        public BookmarksForm(
            BookmarkStore store, string stateDir,
            Action<string> openTweet,
            Action changed,
            Action<BookmarkItem> saveMedia,
            Func<bool> clickOpensViewer,
            AppSettings settings,
            Action saveSettings)
        {
            _store = store;
            _stateDir = stateDir;
            _openTweet = openTweet;
            _changed = changed;
            _saveMedia = saveMedia;
            _clickOpensViewer = clickOpensViewer;
            _settings = settings;
            _saveSettings = saveSettings;
            Load += (s, e) =>
                Theme.DarkScrollbars(this);
            Shown += (s, e) =>
            {
                LoadVisibleThumbs();
            };
            FormClosed += (s, e) =>
                CleanupResources();
            _thumbLoadTimer.Interval = 500;
            _thumbLoadTimer.Tick += (s, e) =>
                Observe(
                    LoadNextVisibleThumbAsync());
            _itemMenu.BackColor = Card;
            _itemMenu.ForeColor = Color.White;
            _itemMenu.ShowImageMargin = false;
            _itemMenu.Opening += OnItemMenuOpening;

            Text = Loc.T("ブックマーク");
            // Looks borderless with a custom
            // title bar like the settings
            // window, but keeps the standard
            // caption styles underneath (see
            // CreateParams) so resizing and
            // snapping are the OS's own and the
            // content runs right to the window
            // edge — no visible frame rim.
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(880, 600);
            Resize += (s2, e2) => { using (var path = new System.Drawing.Drawing2D.GraphicsPath()) { int r = 16; path.AddArc(0, 0, r, r, 180, 90); path.AddArc(Width - r, 0, r, r, 270, 90); path.AddArc(Width - r, Height - r, r, r, 0, 90); path.AddArc(0, Height - r, r, r, 90, 90); path.CloseFigure(); Region = new Region(path); } };
            MinimumSize = new Size(640, 420);
            StartPosition =
                FormStartPosition.CenterParent;
            BackColor = Bg;
            ForeColor = Color.White;
            Font = OwnFont(
                new Font("Yu Gothic UI", 9f));
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            try
            {
                // FromHandle does not own the
                // HICON and the source bitmap was
                // never disposed: clone the icon,
                // then destroy the handle and the
                // bitmap. The clone is disposed
                // in CleanupResources.
                using (var bmp =
                    BookmarkStore.FolderBitmap(
                        Theme.Accent))
                {
                    IntPtr hicon = bmp.GetHicon();
                    try
                    {
                        using (var tmp =
                            Icon.FromHandle(hicon))
                        {
                            _formIcon =
                                (Icon)tmp.Clone();
                        }
                    }
                    finally
                    {
                        DestroyIcon(hicon);
                    }
                }
                Icon = _formIcon;
            }
            catch { /* icon is cosmetic */ }
            // Dark frame like the main window:
            // without the immersive dark mode
            // attribute DWM draws the window
            // border white, and the rounded
            // corners come from DWM too (a GDI
            // region fought the DWM shadow and
            // broke up when the window moved
            // between monitors).
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(
                        Handle, 20, ref dark,
                        sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(
                        Handle, 19, ref dark,
                        sizeof(int));
                }
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(
                    Handle, 33, ref round,
                    sizeof(int));
                int border = 0x0036332F;
                DwmSetWindowAttribute(
                    Handle, 34, ref border,
                    sizeof(int));
            }
            catch { /* frame colour is cosmetic */ }
            Resize += (s, e) =>
            {
                if (_titleMax != null)
                {
                    _titleMax.Text = WindowState ==
                        FormWindowState.Maximized
                        ? "❐" : "□";
                }
            };
            KeyDown += OnViewerKeyDown;
            Deactivate += (s, e) =>
            {
                if (_overlay && !_dialogOpen &&
                    Visible)
                {
                    Close();
                }
            };

            // Title bar: folder glyph + name on
            // the left (the drag area), close
            // glyph on the right.
            _titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = TitleBarHeight,
                BackColor = Card,
            };
            var titleIcon = new PictureBox
            {
                Location = new Point(12, 10),
                Size = new Size(18, 18),
                SizeMode =
                    PictureBoxSizeMode.Zoom,
                BackColor = Card,
            };
            try
            {
                using (var source =
                    BookmarkStore.FolderBitmap(
                        Theme.Accent))
                {
                    titleIcon.Image = new Bitmap(
                        source, new Size(18, 18));
                }
                // PictureBox does not dispose
                // its Image.
                titleIcon.Disposed += (s2, e2) =>
                {
                    if (titleIcon.Image != null)
                    {
                        titleIcon.Image.Dispose();
                    }
                };
            }
            catch { /* icon is cosmetic */ }
            _titleBar.Controls.Add(titleIcon);
            var titleLabel = new Label
            {
                Text = Loc.T("ブックマーク"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(38, 11),
                BackColor = Card,
            };
            _titleBar.Controls.Add(titleLabel);
            _titleClose = new Button
            {
                Text = "✕",
                Font = OwnFont(new Font("Yu Gothic UI", 10f)),
                Dock = DockStyle.Right,
                Width = 46,
                FlatStyle = FlatStyle.Flat,
                BackColor = Card,
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            _titleClose.FlatAppearance
                .BorderSize = 0;
            _titleClose.FlatAppearance
                .MouseOverBackColor =
                    Color.FromArgb(232, 17, 35);
            _titleClose.Click +=
                (s, e) => Close();
            _titleMax = new Button
            {
                Text = "□",
                Font = OwnFont(new Font("Yu Gothic UI", 10f)),
                Dock = DockStyle.Right,
                Width = 46,
                FlatStyle = FlatStyle.Flat,
                BackColor = Card,
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            _titleMax.FlatAppearance.BorderSize = 0;
            _titleMax.FlatAppearance
                .MouseOverBackColor =
                    Color.FromArgb(45, 45, 52);
            _titleMax.Click +=
                (s, e) => ToggleMaximize();
            // Docked right in reverse add
            // order: maximize first, then close
            // takes the far-right slot, as on
            // every Windows title bar.
            _sizeBtn = new Button
            {
                Text = Loc.T("中"),
                Font = OwnFont(new Font(
                    "Yu Gothic UI", 10f)),
                Dock = DockStyle.Right,
                Width = 46,
                FlatStyle = FlatStyle.Flat,
                BackColor = Card,
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
                Visible = false,
            };
            _sizeBtn.FlatAppearance.BorderSize = 0;
            _sizeBtn.FlatAppearance
                .MouseOverBackColor =
                    Color.FromArgb(45, 45, 52);
            _sizeBtn.Click +=
                (s, e) => CycleSize();
            _titleBar.Controls.Add(_sizeBtn);
            _titleBar.Controls.Add(_titleMax);
            _titleBar.Controls.Add(_titleClose);
            EventHandler titleDrag = (s, e) =>
            {
                if (_overlay) return;
                var me = e as MouseEventArgs;
                if (me == null ||
                    me.Button != MouseButtons.Left)
                {
                    return;
                }
                if (me.Clicks >= 2)
                {
                    ToggleMaximize();
                    return;
                }
                ReleaseCapture();
                SendMessage(Handle, 0xA1,
                    (IntPtr)2, IntPtr.Zero);
            };
            _titleBar.MouseDown +=
                (s, e) => titleDrag(s, e);
            titleLabel.MouseDown +=
                (s, e) => titleDrag(s, e);
            titleIcon.MouseDown +=
                (s, e) => titleDrag(s, e);

            // Left: folder list + actions.
            var left = new Panel
            {
                Dock = DockStyle.Left,
                Width = 208,
                BackColor = Card,
                Size = new Size(208, 562),
            };
            var folderHead = new Label
            {
                Text = Loc.T("フォルダ"),
                Font = OwnFont(new Font(Font,
                    FontStyle.Bold)),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(16, 14),
                BackColor = Card,
            };
            left.Controls.Add(folderHead);
            _folderList = new Panel
            {
                Location = new Point(8, 42),
                Size = new Size(192, 460),
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Bottom |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
                AutoScroll = true,
                BackColor = Card,
            };
            left.Controls.Add(_folderList);
            DarkScrollBar(_folderList);
            var actions = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                BackColor = Card,
            };
            var newBtn = MakeActionButton(
                Loc.T("新規フォルダ"), 8, 4, 92);
            newBtn.Click += (s, e) => NewFolder();
            var renameBtn = MakeActionButton(
                Loc.T("名前変更"), 108, 4, 92);
            renameBtn.Click +=
                (s, e) => RenameFolder();
            // Folder deletion lives up by the
            // refresh button, away from the
            // everyday folder actions — a
            // stray 削除 down here was scary.
            actions.Controls.Add(newBtn);
            actions.Controls.Add(renameBtn);
            left.Controls.Add(actions);
            Controls.Add(left);

            // Right: header, search, items.
            // The starting size matters: the
            // anchored children measure their
            // edge distances from it, and the
            // default 200x100 left the search
            // field hanging off the right edge.
            var right = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Bg,
                Size = new Size(672, 562),
            };
            _header = new Label
            {
                Font = OwnFont(new Font(Font,
                    FontStyle.Bold)),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(16, 14),
                BackColor = Bg,
            };
            right.Controls.Add(_header);
            var refreshBtn = new Button
            {
                Text = "⟳ " + Loc.T("更新"),
                Width = 84,
                Height = 26,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(572, 10),
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Right,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            refreshBtn.FlatAppearance
                .BorderSize = 0;
            refreshBtn.Click +=
                (s, e) => RefreshAll();
            right.Controls.Add(refreshBtn);
            _deleteFolderBtn = new Button
            {
                Text = Loc.T("フォルダを削除"),
                Width = 128,
                Height = 26,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor =
                    Color.FromArgb(244, 33, 46),
                Location = new Point(436, 10),
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Right,
                TabStop = false,
                Cursor = Cursors.Hand,
                Enabled = false,
            };
            _deleteFolderBtn.FlatAppearance
                .BorderSize = 0;
            _deleteFolderBtn.Click +=
                (s, e) => DeleteFolder();
            right.Controls.Add(_deleteFolderBtn);
            // View style (detailed rows vs
            // big-thumbnail gallery) and sort
            // direction, left of the delete
            // button.
            _sortBtn = MakeHeaderButton(
                "", 324, 104);
            _sortBtn.Click += (s, e) =>
            {
                _settings.BookmarkSortAsc =
                    !_settings.BookmarkSortAsc;
                SaveViewSettings();
                RefreshItems();
            };
            right.Controls.Add(_sortBtn);
            _galleryBtn = MakeHeaderButton(
                Loc.T("ギャラリー"), 232, 84);
            _galleryBtn.Click += (s, e) =>
                SetGallery(true);
            right.Controls.Add(_galleryBtn);
            _detailBtn = MakeHeaderButton(
                Loc.T("詳細"), 168, 56);
            _detailBtn.Click += (s, e) =>
                SetGallery(false);
            right.Controls.Add(_detailBtn);
            UpdateViewButtons();
            var searchField = new Panel
            {
                Location = new Point(16, 42),
                Size = new Size(640, 30),
                BackColor = Field,
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
            };
            _search = new TextBox
            {
                ForeColor = Color.White,
                BackColor = Field,
                BorderStyle = BorderStyle.None,
                Font = OwnFont(new Font("Yu Gothic UI", 10f)),
                Location = new Point(8, 6),
                Size = new Size(624, 20),
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
            };
            _searchTimer.Interval = 160;
            _searchTimer.Tick += (s, e) =>
            {
                _searchTimer.Stop();
                RefreshItems();
            };
            _search.TextChanged += (s, e) =>
            {
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            searchField.Controls.Add(_search);
            right.Controls.Add(searchField);
            _items = new BookmarkItemsView(
                GetThumbImage,
                OpenItem,
                DeleteItem,
                ShowItemMenu,
                Bg, Card, Field, Font)
            {
                Location = new Point(8, 82),
                Size = new Size(640, 500),
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Bottom |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
            };
            _items.ViewportChanged += (s, e) =>
                LoadVisibleThumbs();
            right.Controls.Add(_items);
            DarkScrollBar(_items);
            Controls.Add(right);
            Controls.SetChildIndex(right, 0);
            // Docked after the fill panel, so it
            // takes the top strip first.
            Controls.Add(_titleBar);

            BuildViewer();
            // The list paints only visible items;
            // touch drags scroll the same viewport.
            _touchScroll = new TouchScrollFilter(
                this, _items, _folderList);
            Application.AddMessageFilter(
                _touchScroll);
            FormClosed += (s, e) =>
                Application.RemoveMessageFilter(
                    _touchScroll);
        }

        private readonly TouchScrollFilter
            _touchScroll;

        // Touch drag scrolling for the lists:
        // WinForms panels do not pan on touch,
        // so touch-promoted mouse messages are
        // turned into scrolling here. Real
        // mouse drags are left alone (the
        // extra-info signature tells them
        // apart), and a drag that scrolled
        // does not also click the row under
        // the finger.
        private sealed class TouchScrollFilter
            : IMessageFilter
        {
            private readonly Form _form;
            private readonly Control[] _panels;
            private Control _panel;
            private int _startY;
            private int _startScroll;
            private bool _moved;

            public TouchScrollFilter(
                Form form, params Control[] panels)
            {
                _form = form;
                _panels = panels;
            }

            private static bool FromTouch()
            {
                long extra =
                    GetMessageExtraInfo()
                        .ToInt64();
                return (extra & 0xFFFFFF00) ==
                    0xFF515700;
            }

            private Control PanelOf(IntPtr hwnd)
            {
                var control =
                    Control.FromHandle(hwnd);
                while (control != null)
                {
                    foreach (var panel in _panels)
                    {
                        if (control == panel)
                        {
                            return panel;
                        }
                    }
                    control = control.Parent;
                }
                return null;
            }

            public bool PreFilterMessage(
                ref Message m)
            {
                const int WM_LBUTTONDOWN = 0x0201;
                const int WM_LBUTTONUP = 0x0202;
                const int WM_MOUSEMOVE = 0x0200;
                if (!_form.Visible ||
                    !FromTouch())
                {
                    return false;
                }
                int mx = (short)(
                    m.LParam.ToInt64() & 0xFFFF);
                int my = (short)(
                    (m.LParam.ToInt64() >> 16) &
                    0xFFFF);
                var target =
                    Control.FromHandle(m.HWnd);
                int screenY = target != null
                    ? target.PointToScreen(
                        new Point(mx, my)).Y
                    : my;
                if (m.Msg == WM_LBUTTONDOWN)
                {
                    _panel = PanelOf(m.HWnd);
                    if (_panel == null)
                    {
                        return false;
                    }
                    var scrollable =
                        _panel as ScrollableControl;
                    _startY = screenY;
                    _startScroll = scrollable !=
                        null
                        ? -scrollable
                            .AutoScrollPosition.Y
                        : 0;
                    _moved = false;
                    return false;
                }
                if (_panel == null) return false;
                if (m.Msg == WM_MOUSEMOVE)
                {
                    int dy = screenY -
                        _startY;
                    if (!_moved &&
                        Math.Abs(dy) <= 6)
                    {
                        return false;
                    }
                    _moved = true;
                    var scrollable =
                        _panel as ScrollableControl;
                    if (scrollable != null)
                    {
                        scrollable
                            .AutoScrollPosition =
                            new Point(
                                -scrollable
                                    .AutoScrollPosition
                                    .X,
                                _startScroll - dy);
                    }
                    return true;
                }
                if (m.Msg == WM_LBUTTONUP)
                {
                    bool moved = _moved;
                    _panel = null;
                    _moved = false;
                    // Swallow the up so the drag
                    // does not click the row.
                    return moved;
                }
                return false;
            }
        }

        protected override bool ShowFocusCues
        {
            get { return false; }
        }

        // The window looks borderless but
        // keeps the standard caption styles
        // (the main window's recipe): without
        // WS_CAPTION the system refuses Aero
        // Snap, and without WS_THICKFRAME the
        // native resize borders go away. The
        // visible frame is stripped in
        // WM_NCCALCSIZE below, so the content
        // runs to the window edge with no rim.
        protected override CreateParams
            CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (!_overlay)
                {
                    // Window style only: real
                    // caption styles underneath
                    // for snap/resize. In the
                    // overlay they made DWM flash
                    // the old default frame when
                    // the window first appeared,
                    // and the overlay is pinned
                    // anyway, so it needs none.
                    cp.Style |=
                        0x00C00000 |  // WS_CAPTION
                        0x00040000 |  // WS_THICKFRAME
                        0x00080000 |  // WS_SYSMENU
                        0x00020000 |  // WS_MINIMIZEBOX
                        0x00010000;   // WS_MAXIMIZEBOX
                }
                return cp;
            }
        }

        protected override void WndProc(
            ref Message m)
        {
            if (m.Msg == 0x83)
            {
                // WM_NCCALCSIZE: the whole
                // window rect is client area.
                // Maximized, the rect overhangs
                // the screen by the frame
                // thickness; inset by that much
                // (see MainForm).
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
                            rect, m.LParam, true);
                    }
                    m.Result = IntPtr.Zero;
                    return;
                }
                catch { /* fall through */ }
            }
            base.WndProc(ref m);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NcRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState ==
                FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
        }

        private Button MakeActionButton(
            string text, int x, int y, int width)
        {
            var btn = new Button
            {
                Text = text,
                Width = width,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(x, y),
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        // --------------------------------------------------
        // in-window media viewer
        // --------------------------------------------------
        private void BuildViewer()
        {
            _viewer = new Panel
            {
                BackColor = Bg,
                Visible = false,
                Bounds = new Rectangle(
                    0, TitleBarHeight,
                    ClientSize.Width,
                    ClientSize.Height -
                        TitleBarHeight),
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Bottom |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
            };
            var top = new Panel
            {
                Dock = DockStyle.Top,
                Height = TitleBarHeight,
                BackColor = Card,
                Size = new Size(880,
                    TitleBarHeight),
            };
            var back = MakeActionButton(
                "← " + Loc.T("戻る"), 8, 4, 84);
            back.Click += (s, e) => CloseViewer();
            top.Controls.Add(back);
            _viewerTitle = new Label
            {
                ForeColor = Color.White,
                Font = OwnFont(new Font(Font,
                    FontStyle.Bold)),
                AutoSize = true,
                Location = new Point(104, 11),
                BackColor = Card,
            };
            top.Controls.Add(_viewerTitle);
            var openTweet = MakeActionButton(
                Loc.T("ツイートを開く"), 0, 4, 128);
            openTweet.Dock = DockStyle.Right;
            openTweet.Click += (s, e) =>
            {
                if (_viewerItem != null)
                {
                    OpenTweetOf(_viewerItem);
                }
            };
            top.Controls.Add(openTweet);
            _viewer.Controls.Add(top);

            var bottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                BackColor = Card,
                // Starting width matters for the
                // counter label's anchors (see
                // the search field).
                Size = new Size(880, 44),
            };
            var prev = MakeActionButton(
                "← " + Loc.T("前へ"), 8, 7, 84);
            prev.Click += (s, e) =>
                StepViewer(-1);
            bottom.Controls.Add(prev);
            var next = MakeActionButton(
                Loc.T("次へ") + " →", 0, 7, 84);
            next.Dock = DockStyle.Right;
            next.Click += (s, e) =>
                StepViewer(1);
            bottom.Controls.Add(next);
            // Not docked Fill: a transparent
            // label stretched over the whole
            // bar paints the bar colour over
            // the 前へ button beneath it.
            _viewerCounter = new Label
            {
                ForeColor = Muted,
                Location = new Point(100, 13),
                Size = new Size(680, 18),
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
                TextAlign =
                    ContentAlignment.MiddleCenter,
                BackColor = Card,
            };
            bottom.Controls.Add(_viewerCounter);
            _viewer.Controls.Add(bottom);

            _viewerWeb = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Bg,
            };
            _viewer.Controls.Add(_viewerWeb);
            _viewer.Controls.SetChildIndex(
                _viewerWeb, 0);

            Controls.Add(_viewer);
        }

        private void OpenTweetOf(
            BookmarkItem item)
        {
            string url =
                string.IsNullOrEmpty(item.Author)
                ? "https://x.com/i/status/" +
                  item.Id
                : "https://x.com/" +
                  item.Author + "/status/" +
                  item.Id;
            if (_openTweet != null)
            {
                _openTweet(url);
            }
        }

        private bool HasViewableMedia(
            BookmarkItem item)
        {
            return item.Media.Count > 0 ||
                !string.IsNullOrEmpty(item.Image);
        }

        private async Task OpenViewerAsync(
            BookmarkItem item)
        {
            int generation = ++_viewerGeneration;
            // Build the playlist from every
            // tweet in the current list, so
            // 前へ/次へ crosses tweet
            // boundaries within the folder.
            _viewerEntries =
                new List<ViewerEntry>();
            var source = _shownItems.Contains(item)
                ? _shownItems
                : new List<BookmarkItem> { item };
            foreach (var entry in source)
            {
                var urls = MediaUrlsOf(entry);
                for (int i = 0;
                    i < urls.Count; i++)
                {
                    _viewerEntries.Add(
                        new ViewerEntry
                        {
                            Item = entry,
                            Url = urls[i],
                            IndexInItem = i,
                            CountInItem =
                                urls.Count,
                        });
                }
            }
            _viewerPos = _viewerEntries
                .FindIndex(e => e.Item == item);
            if (_viewerPos < 0)
            {
                OpenTweetOf(item);
                return;
            }
            _viewer.Visible = true;
            _viewer.BringToFront();
            await EnsureViewerWebViewAsync();
            // Closed (or reopened for another
            // item) while WebView2 was starting:
            // do not show media into a viewer
            // that is no longer wanted.
            if (_closed || IsDisposed ||
                generation != _viewerGeneration ||
                !_viewer.Visible)
            {
                return;
            }
            ShowViewerMedia();
        }

        private static List<string> MediaUrlsOf(
            BookmarkItem item)
        {
            var urls = new List<string>();
            foreach (var rel in item.Media)
            {
                // bookmarks-media/<id>/<file>
                // served via the virtual host.
                // A crafted entry must not walk
                // out of that folder ("../").
                string tail = (rel ?? "")
                    .Replace('\\', '/');
                const string prefix =
                    "bookmarks-media/";
                if (tail.StartsWith(prefix))
                {
                    tail = tail.Substring(
                        prefix.Length);
                }
                if (tail.Length == 0 ||
                    tail.StartsWith("/") ||
                    tail.Contains(".."))
                {
                    continue;
                }
                urls.Add(
                    "https://twui-media/" +
                    Uri.EscapeUriString(tail));
            }
            Uri imageUri;
            if (urls.Count == 0 &&
                TryGetAllowedRemoteImageUri(
                    item.Image, out imageUri))
            {
                urls.Add(imageUri.AbsoluteUri);
            }
            return urls;
        }

        private void CloseViewer()
        {
            _viewerGeneration++;
            _viewer.Visible = false;
            _viewerItem = null;
            try
            {
                if (_viewerReady &&
                    _viewerWeb.CoreWebView2 != null)
                {
                    // Stop any playing video.
                    _viewerWeb.CoreWebView2
                        .Navigate("about:blank");
                }
            }
            catch { /* already gone */ }
        }

        private void StepViewer(int delta)
        {
            int next = _viewerPos + delta;
            if (next < 0 ||
                next >= _viewerEntries.Count)
            {
                return;
            }
            _viewerPos = next;
            ShowViewerMedia();
        }

        private void OnViewerKeyDown(
            object sender, KeyEventArgs e)
        {
            if (!_viewer.Visible)
            {
                if (_overlay &&
                    e.KeyCode == Keys.Escape)
                {
                    Close();
                    e.Handled = true;
                }
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                CloseViewer();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Left)
            {
                StepViewer(-1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                StepViewer(1);
                e.Handled = true;
            }
        }

        private async Task
            EnsureViewerWebViewAsync()
        {
            if (_viewerReady) return;
            try
            {
                string mediaDir = Path.Combine(
                    _stateDir, "bookmarks-media");
                Directory.CreateDirectory(mediaDir);
                var env = await
                    CoreWebView2Environment
                        .CreateAsync(null,
                            Path.Combine(_stateDir,
                                "bookmarks-webview"));
                await _viewerWeb
                    .EnsureCoreWebView2Async(env);
                var core = _viewerWeb.CoreWebView2;
                core.Settings
                    .AreDefaultContextMenusEnabled =
                    false;
                core.Settings.IsStatusBarEnabled =
                    false;
                core.SetVirtualHostNameToFolderMapping(
                    "twui-media", mediaDir,
                    CoreWebView2HostResourceAccessKind
                        .Allow);
                _viewerReady = true;
            }
            catch { /* viewer stays blank */ }
        }

        private void ShowViewerMedia()
        {
            if (!_viewerReady ||
                _viewerEntries.Count == 0)
            {
                return;
            }
            var entry =
                _viewerEntries[_viewerPos];
            _viewerItem = entry.Item;
            _viewerTitle.Text = "@" +
                (entry.Item.Author ?? "");
            string url = entry.Url;
            // Which file within its tweet,
            // and where in the folder.
            _viewerCounter.Text =
                (entry.IndexInItem + 1) +
                " / " + entry.CountInItem +
                "  (" + Loc.T("フォルダ内") +
                " " + (_viewerPos + 1) +
                " / " + _viewerEntries.Count +
                ")";
            string path = url.Split('?')[0]
                .ToLowerInvariant();
            bool video = path.EndsWith(".mp4") ||
                path.EndsWith(".webm") ||
                path.EndsWith(".mov");
            string safeUrl =
                url.Replace("\"", "%22");
            string body = video
                ? "<video src=\"" + safeUrl +
                  "\" controls autoplay></video>"
                : "<img class=\"fit\" src=\"" +
                  safeUrl + "\">";
            string html =
                "<!doctype html><html><head>" +
                "<meta charset=\"utf-8\"><style>" +
                "html,body{margin:0;height:100%;" +
                "background:#0a0a0d}" +
                "body{display:flex;" +
                "align-items:center;" +
                "justify-content:center;" +
                "overflow:auto;scrollbar-width:none}" +
                "img.fit{max-width:100%;" +
                "max-height:100%;" +
                "cursor:zoom-in}" +
                "img.full{cursor:zoom-out}" +
                "video{max-width:100%;" +
                "max-height:100%;outline:none}" +
                "</style></head><body>" + body +
                "<script>var i=document.querySelector('img');if(i){var s=1,x=0,y=0,drag=null;function fit(){s=Math.min(innerWidth/i.naturalWidth,innerHeight/i.naturalHeight);x=(innerWidth-i.naturalWidth*s)/2;y=(innerHeight-i.naturalHeight*s)/2;draw();}function draw(){i.style.transform='translate('+x+'px,'+y+'px) scale('+s+')';}i.style.cssText='position:absolute;left:0;top:0;transform-origin:0 0;max-width:none;max-height:none;cursor:grab';document.body.style.overflow='hidden';i.onload=fit;if(i.complete)fit();addEventListener('wheel',function(e){e.preventDefault();var f=e.deltaY<0?1.1:0.9,ns=Math.min(8,Math.max(0.05,s*f));x=e.clientX-(e.clientX-x)*ns/s;y=e.clientY-(e.clientY-y)*ns/s;s=ns;draw();},{passive:false});i.draggable=false;addEventListener('dragstart',function(e){e.preventDefault();});addEventListener('pointerdown',function(e){if(e.button===1){e.preventDefault();fit();return;}e.preventDefault();drag={x:e.clientX-x,y:e.clientY-y};document.body.setPointerCapture&&document.body.setPointerCapture(e.pointerId);});addEventListener('pointermove',function(e){if(drag){x=e.clientX-drag.x;y=e.clientY-drag.y;draw();}});addEventListener('pointerup',function(){drag=null;});}</script>" +
                "</body></html>";
            try
            {
                _viewerWeb.CoreWebView2
                    .NavigateToString(html);
            }
            catch { /* not ready */ }
        }

        private void SetComposited(bool on)
        {
            if (!IsHandleCreated) return;
            const int GWL_EXSTYLE = -20;
            const int WS_EX_COMPOSITED =
                0x02000000;
            try
            {
                int ex = GetWindowLong(
                    Handle, GWL_EXSTYLE);
                int next = on
                    ? ex | WS_EX_COMPOSITED
                    : ex & ~WS_EX_COMPOSITED;
                if (next != ex)
                {
                    SetWindowLong(
                        Handle, GWL_EXSTYLE, next);
                }
            }
            catch { /* cosmetic only */ }
        }

        public void ShowOverlay(
            Form owner, Rectangle hostBounds)
        {
            // Already opening (or gone): a
            // second call would overwrite the
            // scale form/bitmap and leak them.
            if (_closed || IsDisposed ||
                _animating)
            {
                return;
            }
            _animating = true;
            _hostBounds = hostBounds;
            SetComposited(true);
            _animFinal = new Rectangle(
                hostBounds.Left + Math.Max(0,
                    (hostBounds.Width - Width) / 2),
                hostBounds.Top + Math.Max(0,
                    (hostBounds.Height - Height) / 2),
                Width, Height);
            double s = 0.95;
            _animStart = new Rectangle(
                _animFinal.Left + (int)(
                    _animFinal.Width *
                    (1 - s) / 2),
                _animFinal.Top + (int)(
                    _animFinal.Height *
                    (1 - s) / 2),
                (int)(_animFinal.Width * s),
                (int)(_animFinal.Height * s));
            if (!TryStartScaleAnimation(owner))
            {
                // Fallback: grow the real
                // window's bounds (the layout
                // reflows as it grows).
                try
                {
                    Bounds = _animStart;
                    Show(owner);
                    Activate();
                    StartAnimTimer();
                }
                catch
                {
                    _animating = false;
                    throw;
                }
            }
        }

        private void StartAnimTimer()
        {
            if (_closed || IsDisposed) return;
            if (_animTimer == null)
            {
                _animTimer =
                    new System.Windows.Forms.Timer
                    {
                        Interval = 15,
                    };
                _animTimer.Tick += AnimTick;
            }
            _animT0 = Environment.TickCount;
            _animTimer.Start();
        }

        private bool TryStartScaleAnimation(
            Form owner)
        {
            try
            {
                Bounds = _animFinal;
                CreateControl();
                PerformLayout();
                var raw = new System.Drawing
                    .Bitmap(Width, Height,
                        System.Drawing.Imaging
                        .PixelFormat
                        .Format32bppArgb);
                DrawToBitmap(raw,
                    new Rectangle(0, 0,
                        Width, Height));
                // Cut the corners to
                // transparency, matching the
                // real window's rounded region.
                var bmp = new System.Drawing
                    .Bitmap(Width, Height,
                        System.Drawing.Imaging
                        .PixelFormat
                        .Format32bppArgb);
                using (var g = Graphics
                    .FromImage(bmp))
                using (var path = RoundPath(
                    new Rectangle(0, 0,
                        Width, Height),
                    18))
                {
                    g.Clear(Color.Transparent);
                    g.SetClip(path);
                    g.DrawImage(raw, 0, 0);
                }
                raw.Dispose();
                _scaleBmp = bmp;
                var f = new Form
                {
                    FormBorderStyle =
                        FormBorderStyle.None,
                    ShowInTaskbar = false,
                    StartPosition =
                        FormStartPosition.Manual,
                    Bounds = _animStart,
                };
                f.CreateControl();
                const int GWL_EXSTYLE = -20;
                const int WS_EX_LAYERED =
                    0x00080000;
                int ex = GetWindowLong(
                    f.Handle, GWL_EXSTYLE);
                SetWindowLong(f.Handle,
                    GWL_EXSTYLE,
                    ex | WS_EX_LAYERED);
                _scaleForm = f;
                // Present the first frame before
                // showing, so the layered window
                // never appears empty.
                RenderScaleFrame(_animStart);
                f.Show(owner);
                StartAnimTimer();
                return true;
            }
            catch
            {
                CloseScaleForm();
                return false;
            }
        }

        private byte _scaleAlpha = 255;

        private void RenderScaleFrame(
            Rectangle r)
        {
            if (_scaleForm == null ||
                _scaleBmp == null ||
                r.Width <= 0 || r.Height <= 0)
            {
                return;
            }
            using (var frame = new System
                .Drawing.Bitmap(r.Width,
                    r.Height,
                    System.Drawing.Imaging
                    .PixelFormat
                    .Format32bppArgb))
            {
                using (var g = Graphics
                    .FromImage(frame))
                {
                    g.InterpolationMode =
                        System.Drawing.Drawing2D
                        .InterpolationMode
                        .HighQualityBicubic;
                    g.DrawImage(_scaleBmp,
                        0, 0, r.Width, r.Height);
                }
                IntPtr screenDc =
                    GetDC(IntPtr.Zero);
                IntPtr memDc = screenDc ==
                    IntPtr.Zero
                    ? IntPtr.Zero
                    : CreateCompatibleDC(screenDc);
                IntPtr hBmp = frame.GetHbitmap(
                    Color.FromArgb(0));
                IntPtr old = memDc == IntPtr.Zero
                    ? IntPtr.Zero
                    : SelectObject(memDc, hBmp);
                try
                {
                    var size = new USize
                    {
                        cx = r.Width,
                        cy = r.Height,
                    };
                    var pos = new UPoint
                    {
                        x = r.Left,
                        y = r.Top,
                    };
                    var src = new UPoint
                    {
                        x = 0,
                        y = 0,
                    };
                    var blend = new BlendFunc
                    {
                        BlendOp = 0,
                        BlendFlags = 0,
                        SourceConstantAlpha = _scaleAlpha,
                        AlphaFormat = 1,
                    };
                    UpdateLayeredWindow(
                        _scaleForm.Handle,
                        screenDc, ref pos,
                        ref size, memDc, ref src,
                        0, ref blend, 2);
                }
                finally
                {
                    if (memDc != IntPtr.Zero)
                    {
                        SelectObject(memDc, old);
                        DeleteDC(memDc);
                    }
                    if (hBmp != IntPtr.Zero)
                    {
                        DeleteObject(hBmp);
                    }
                    if (screenDc != IntPtr.Zero)
                    {
                        ReleaseDC(IntPtr.Zero,
                            screenDc);
                    }
                }
            }
        }

        private void CloseScaleForm()
        {
            if (_scaleForm != null)
            {
                try
                {
                    _scaleForm.Close();
                    // Close only disposes a form
                    // that was shown; dispose
                    // explicitly for the
                    // never-shown case.
                    _scaleForm.Dispose();
                }
                catch { /* already gone */ }
                _scaleForm = null;
            }
            if (_scaleBmp != null)
            {
                _scaleBmp.Dispose();
                _scaleBmp = null;
            }
        }

        private void AnimTick(object sender,
            EventArgs e)
        {
            if (_closed || IsDisposed)
            {
                StopAnimation();
                return;
            }
            double t = Math.Min(1.0,
                (Environment.TickCount - _animT0) /
                    Anim.EnterMs);
            double ease = Anim.EaseOut(t);
            var bounds = new Rectangle(
                Lerp(_animStart.Left,
                    _animFinal.Left, ease),
                Lerp(_animStart.Top,
                    _animFinal.Top, ease),
                Lerp(_animStart.Width,
                    _animFinal.Width, ease),
                Lerp(_animStart.Height,
                    _animFinal.Height, ease));
            if (_scaleForm != null)
            {
                _scaleAlpha = (byte)(255 * ease);
                RenderScaleFrame(bounds);
                if (t >= 1.0)
                {
                    _animTimer.Stop();
                    // Land: show the real window
                    // FIRST and only retire the
                    // picture once the real one
                    // has painted — closing the
                    // picture first left a beat
                    // where neither was on
                    // screen and the window
                    // flashed transparent.
                    var owner = _scaleForm.Owner;
                    Bounds = _animFinal;
                    System.Windows.Forms
                        .PaintEventHandler land =
                        null;
                    land = (s2, e2) =>
                    {
                        Paint -= land;
                        if (_landFallback != null)
                        {
                            _landFallback.Stop();
                            _landFallback.Dispose();
                            _landFallback = null;
                        }
                        _animating = false;
                        if (_closed || IsDisposed)
                        {
                            CloseScaleForm();
                            return;
                        }
                        Opacity = 1;
                        CloseScaleForm();
                    };
                    Paint += land;
                    // This window carries real
                    // caption styles underneath
                    // (for snap/resize), and DWM
                    // flashes the old default
                    // frame for a beat when it is
                    // first shown. Stay invisible
                    // until the first paint, when
                    // the custom title bar is
                    // already drawn.
                    Opacity = 0;
                    Show(owner);
                    Activate();
                    // Fallback in case a paint
                    // never arrives.
                    var fallback =
                        new System.Windows.Forms
                        .Timer { Interval = 250 };
                    _landFallback = fallback;
                    fallback.Tick += (s2, e2) =>
                    {
                        fallback.Stop();
                        fallback.Dispose();
                        if (_landFallback ==
                            fallback)
                        {
                            _landFallback = null;
                        }
                        Paint -= land;
                        _animating = false;
                        if (_closed || IsDisposed)
                        {
                            CloseScaleForm();
                            return;
                        }
                        Opacity = 1;
                        CloseScaleForm();
                    };
                    fallback.Start();
                }
                return;
            }
            Bounds = bounds;
            if (t >= 1.0)
            {
                _animTimer.Stop();
                _animating = false;
                Bounds = _animFinal;
            }
        }

        private static int Lerp(
            int a, int b, double t)
        {
            return a + (int)((b - a) * t);
        }

        private static GraphicsPath RoundPath(
            Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.Left, rect.Top,
                d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top,
                d, d, 270, 90);
            path.AddArc(rect.Right - d,
                rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left,
                rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Size PresetSize(
            string key)
        {
            switch (key)
            {
                case "small":
                    return new Size(760, 540);
                case "large":
                    return new Size(1080, 760);
                default:
                    return new Size(880, 600);
            }
        }

        private string SizeLabel(string key)
        {
            return Loc.T(key == "small" ? "小"
                : key == "large" ? "大" : "中");
        }

        // Called by the host before showing.
        public void SetOverlayStyle(
            bool overlay, Rectangle hostBounds)
        {
            bool changed = _overlay != overlay;
            _overlay = overlay;
            _hostBounds = hostBounds;
            if (changed && IsHandleCreated &&
                !Visible)
            {
                // Caption styles differ per
                // style (see CreateParams);
                // rebuild the handle so the
                // new set applies.
                RecreateHandle();
            }
            if (_titleMax != null)
            {
                _titleMax.Visible = !overlay;
            }
            if (_sizeBtn != null)
            {
                _sizeBtn.Visible = overlay;
                _sizeBtn.Text = SizeLabel(
                    _settings.BookmarkSize);
            }
            if (overlay)
            {
                WindowState =
                    FormWindowState.Normal;
                var preset = PresetSize(
                    _settings.BookmarkSize);
                MinimumSize = new Size(320, 240);
                Size = new Size(
                    Math.Min(preset.Width, Math.Max(320, hostBounds.Width - 80)),
                    Math.Min(preset.Height, Math.Max(240, hostBounds.Height - 80)));
                Location = new Point(
                    hostBounds.Left + Math.Max(0,
                        (hostBounds.Width -
                            Width) / 2),
                    hostBounds.Top + Math.Max(0,
                        (hostBounds.Height -
                            Height) / 2));
            }
        }

        private void CycleSize()
        {
            string next =
                _settings.BookmarkSize == "small"
                    ? "medium"
                    : _settings.BookmarkSize ==
                        "medium"
                        ? "large" : "small";
            _settings.BookmarkSize = next;
            if (_saveSettings != null)
            {
                _saveSettings();
            }
            _sizeBtn.Text = SizeLabel(next);
            var preset = PresetSize(next);
            MinimumSize = new Size(320, 240);
            Size = _hostBounds.Width > 0 ? new Size(Math.Min(preset.Width, Math.Max(320, _hostBounds.Width - 80)), Math.Min(preset.Height, Math.Max(240, _hostBounds.Height - 80))) : preset;
            if (_hostBounds.Width > 0)
            {
                Location = new Point(
                    _hostBounds.Left + Math.Max(0,
                        (_hostBounds.Width -
                            Width) / 2),
                    _hostBounds.Top + Math.Max(0,
                        (_hostBounds.Height -
                            Height) / 2));
            }
        }

        private Button MakeHeaderButton(
            string text, int x, int width)
        {
            var btn = new Button
            {
                Text = text,
                Width = width,
                Height = 26,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(x, 10),
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Right,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        private void SaveViewSettings()
        {
            if (_saveSettings != null)
            {
                _saveSettings();
            }
            UpdateViewButtons();
        }

        private void SetGallery(bool gallery)
        {
            if (_settings.BookmarkGallery ==
                gallery)
            {
                return;
            }
            _settings.BookmarkGallery = gallery;
            SaveViewSettings();
            RefreshItems();
        }

        private void UpdateViewButtons()
        {
            if (_detailBtn == null) return;
            _detailBtn.BackColor =
                _settings.BookmarkGallery
                    ? Field : Theme.Accent;
            _galleryBtn.BackColor =
                _settings.BookmarkGallery
                    ? Theme.Accent : Field;
            _sortBtn.Text =
                _settings.BookmarkSortAsc
                    ? Loc.T("古い順") + " ↑"
                    : Loc.T("新しい順") + " ↓";
        }

        public void RefreshAll()
        {
            RefreshFolders();
            RefreshItems();
            if (_deleteFolderBtn != null)
            {
                _deleteFolderBtn.Enabled =
                    _selected != null;
            }
        }

        // Cheap half of RefreshAll, done
        // before the window shows so the
        // folder list and headings are
        // already painted; the item rows
        // (and thumbnails) follow after.
        public void RefreshFoldersOnly()
        {
            RefreshFolders();
            if (_deleteFolderBtn != null)
            {
                _deleteFolderBtn.Enabled =
                    _selected != null;
            }
        }

        public void RefreshItemsOnly()
        {
            RefreshItems();
        }

        // Folder rows are kept and restyled
        // in place when only the selection or
        // the counts changed: clearing and
        // rebuilding the list on every click
        // made the folder names blink out for
        // a frame.
        private sealed class FolderRow
        {
            public string Folder;
            public Panel Row;
            public Label Name;
            public Label Count;
        }

        private readonly List<FolderRow>
            _folderRows = new List<FolderRow>();

        private void RefreshFolders()
        {
            var wanted = new List<string>();
            wanted.Add(null);
            wanted.AddRange(_store.Folders);
            bool same = wanted.Count ==
                _folderRows.Count;
            if (same)
            {
                for (int i = 0;
                    i < wanted.Count; i++)
                {
                    if (_folderRows[i].Folder !=
                        wanted[i])
                    {
                        same = false;
                        break;
                    }
                }
            }
            if (!same)
            {
                _folderList.SuspendLayout();
                // Controls.Clear does not
                // dispose; the old rows (and
                // their labels/handles) leaked
                // on every folder change.
                while (_folderList.Controls.Count > 0)
                {
                    var old =
                        _folderList.Controls[0];
                    _folderList.Controls.RemoveAt(0);
                    old.Dispose();
                }
                _folderRows.Clear();
                int y = 0;
                foreach (var folder in wanted)
                {
                    AddFolderRow(folder, ref y);
                }
                _folderList.ResumeLayout();
            }
            var counts = new Dictionary<string, int>(
                StringComparer.Ordinal);
            foreach (var folder in _store.Folders)
            {
                counts[folder] = 0;
            }
            var seenFolders = new HashSet<string>(
                StringComparer.Ordinal);
            foreach (var item in _store.Items)
            {
                seenFolders.Clear();
                foreach (var folder in item.Folders)
                {
                    int count;
                    if (folder != null &&
                        seenFolders.Add(folder) &&
                        counts.TryGetValue(folder, out count))
                    {
                        counts[folder] = count + 1;
                    }
                }
            }
            foreach (var entry in _folderRows)
            {
                bool selected =
                    _selected == entry.Folder;
                entry.Row.BackColor = selected
                    ? Field : Card;
                entry.Name.BackColor =
                    entry.Row.BackColor;
                entry.Count.BackColor =
                    entry.Row.BackColor;
                entry.Name.ForeColor = selected
                    ? Theme.Accent : Color.White;
                int count;
                entry.Count.Text = entry.Folder == null
                    ? _store.Items.Count.ToString()
                    : (counts.TryGetValue(
                        entry.Folder, out count)
                        ? count : 0).ToString();
            }
        }

        private void AddFolderRow(
            string folder, ref int y)
        {
            var row = new Panel
            {
                Location = new Point(0, y),
                Size = new Size(184, 34),
                BackColor = Card,
                Cursor = Cursors.Hand,
            };
            var name = new Label
            {
                Text = folder ?? Loc.T("すべて"),
                ForeColor = Color.White,
                AutoSize = false,
                Location = new Point(10, 8),
                Size = new Size(128, 18),
                BackColor = Card,
                Cursor = Cursors.Hand,
            };
            var count = new Label
            {
                ForeColor = Muted,
                AutoSize = false,
                TextAlign =
                    ContentAlignment.MiddleRight,
                Location = new Point(140, 8),
                Size = new Size(34, 18),
                BackColor = Card,
                Cursor = Cursors.Hand,
            };
            EventHandler pick = (s, e) =>
            {
                // Re-picking the open folder
                // used to reload the list; the
                // refresh button does that now.
                if (_selected == folder) return;
                _selected = folder;
                RefreshAll();
            };
            row.Click += pick;
            name.Click += pick;
            count.Click += pick;
            row.Controls.Add(name);
            row.Controls.Add(count);
            _folderList.Controls.Add(row);
            _folderRows.Add(new FolderRow
            {
                Folder = folder,
                Row = row,
                Name = name,
                Count = count,
            });
            y += 36;
        }

        private void RefreshItems()
        {
            _searchTimer.Stop();
            PruneThumbnailCache();

            string q = (_search.Text ?? "").Trim();
            var shown = new List<BookmarkItem>();
            foreach (var item in _store.Items)
            {
                if (_selected != null &&
                    !item.Folders.Contains(
                        _selected))
                {
                    continue;
                }
                if (q.Length > 0 &&
                    (item.Text ?? "")
                        .IndexOf(q,
                            StringComparison.OrdinalIgnoreCase) < 0 &&
                    (item.Author ?? "")
                        .IndexOf(q,
                            StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                // The gallery is for looking at
                // media; text-only tweets have
                // no tile to show.
                if (_settings.BookmarkGallery &&
                    !HasViewableMedia(item))
                {
                    continue;
                }
                shown.Add(item);
            }
            shown.Sort((a, b) => string.Compare(
                a.Added ?? "", b.Added ?? "",
                StringComparison.Ordinal));
            if (!_settings.BookmarkSortAsc)
            {
                shown.Reverse();
            }
            foreach (var item in shown)
            {
                if (_thumbFailed.Remove(item))
                {
                    _thumbStarted.Remove(item);
                }
            }
            if (_activeThumbItem != null &&
                !shown.Contains(_activeThumbItem))
            {
                CancelActiveThumbLoad();
            }
            _shownItems = shown;
            _header.Text =
                (_selected ?? Loc.T("すべて")) +
                "  " + string.Format(
                    Loc.T("{0}件"), shown.Count);
            _items.SetItems(
                shown, _settings.BookmarkGallery);
            LoadVisibleThumbs();
        }

// Clicking a saved tweet opens the
        // in-window viewer or the original
        // tweet, per the preference; the
        // viewer needs viewable media, so
        // without any it falls back to the
        // tweet. The context menu always
        // offers both.
        private void OpenItem(BookmarkItem item)
        {
            if (_clickOpensViewer != null &&
                _clickOpensViewer() &&
                HasViewableMedia(item))
            {
                Observe(OpenViewerAsync(item));
            }
            else
            {
                OpenTweetOf(item);
            }
        }

        private void OnItemMenuOpening(
            object sender,
            CancelEventArgs e)
        {
            if (_contextItem == null)
            {
                e.Cancel = true;
                return;
            }
            while (_itemMenu.Items.Count > 0)
            {
                var oldItem = _itemMenu.Items[0];
                _itemMenu.Items.RemoveAt(0);
                oldItem.Dispose();
            }
            PopulateItemMenu(_contextItem);
        }

        private void ShowItemMenu(
            BookmarkItem item, Point location)
        {
            _contextItem = item;
            _itemMenu.Show(_items, location);
        }

        private void DeleteItem(BookmarkItem item)
        {
            var gone = _store.RemoveItem(item.Id);
            DeleteMediaFiles(gone);
            NotifyChanged();
        }

        private Image GetThumbImage(BookmarkItem item)
        {
            Image image;
            return _thumbImages.TryGetValue(item, out image)
                ? image : null;
        }

        private void PopulateItemMenu(BookmarkItem item)
        {
            var open = new ToolStripMenuItem(
                Loc.T("ツイートを開く"));
            open.Click += (s, e) =>
                OpenTweetOf(item);
            _itemMenu.Items.Add(open);

            if (HasViewableMedia(item))
            {
                var view = new ToolStripMenuItem(
                    Loc.T("メディアを見る"));
                view.Click += (s, e) =>
                    Observe(OpenViewerAsync(item));
                _itemMenu.Items.Add(view);
            }

            if (item.Media.Count > 0)
            {
                var media = new ToolStripMenuItem(
                    Loc.T("保存したメディアを開く"));
                media.Click += (s, e) =>
                    OpenSavedMedia(item);
                _itemMenu.Items.Add(media);
            }
            else if (_saveMedia != null)
            {
                var save = new ToolStripMenuItem(
                    Loc.T("メディアを保存"));
                save.Click += (s, e) =>
                    _saveMedia(item);
                _itemMenu.Items.Add(save);
            }

            var organize = new ToolStripMenuItem(
                Loc.T("フォルダ分け"));
            foreach (var folder in
                _store.Folders)
            {
                string name = folder;
                var entry = new ToolStripMenuItem(
                    name)
                {
                    Checked = item.Folders
                        .Contains(name),
                    CheckOnClick = false,
                };
                entry.Click += (s, e) =>
                {
                    bool on = !item.Folders
                        .Contains(name);
                    var after =
                        _store.SetMembership(
                            item.Id, item.Author,
                            item.Text, item.Image,
                            name, on);
                    if (after == null)
                    {
                        DeleteMediaFiles(item);
                    }
                    NotifyChanged();
                };
                organize.DropDownItems.Add(entry);
            }
            if (_store.Folders.Count > 0)
            {
                _itemMenu.Items.Add(organize);
            }

            var delete = new ToolStripMenuItem(
                Loc.T("削除"));
            delete.Click += (s, e) =>
            {
                var gone = _store.RemoveItem(
                    item.Id);
                DeleteMediaFiles(gone);
                NotifyChanged();
            };
            _itemMenu.Items.Add(delete);
        }

        private void LoadVisibleThumbs()
        {
            if (!Visible || IsDisposed ||
                _closed)
            {
                return;
            }
            QueueThumbLoad(500);
        }

        private void QueueThumbLoad(int delay)
        {
            if (!Visible || IsDisposed ||
                _closed ||
                _thumbLoadInProgress || _thumbLoadTimer.Enabled)
            {
                return;
            }
            _thumbLoadTimer.Interval = delay;
            _thumbLoadTimer.Start();
        }

        private async Task
            LoadNextVisibleThumbAsync()
        {
            _thumbLoadTimer.Stop();
            if (!Visible || IsDisposed ||
                _closed ||
                _thumbLoadInProgress)
            {
                return;
            }
            var item = _items.FirstVisibleItem(candidate =>
                !_thumbStarted.Contains(candidate) &&
                !_thumbFailed.Contains(candidate) &&
                !_thumbImages.ContainsKey(candidate) &&
                (candidate.Media.Count > 0 ||
                 !string.IsNullOrEmpty(candidate.Image)));
            if (item == null)
            {
                return;
            }
            _thumbStarted.Add(item);
            _activeThumbItem = item;
            int generation = _thumbGeneration;
            string source = ThumbnailSourceKey(item);
            var cts = _thumbCancellation;
            CancellationToken token = cts.Token;
            _thumbLoadInProgress = true;
            _thumbLoadsInFlight++;
            Bitmap image = null;
            try
            {
                image = await LoadThumbnailAsync(
                    item, token);
                if (image != null &&
                    generation == _thumbGeneration &&
                    !IsDisposed &&
                    _store.Items.Contains(item) &&
                    source == ThumbnailSourceKey(item))
                {
                    _thumbFailed.Remove(item);
                    _thumbImages[item] = image;
                    _thumbImageSources[item] = source;
                    _thumbImageOrder.Enqueue(
                        new KeyValuePair<BookmarkItem, Image>(
                            item, image));
                    image = null;
                    TrimThumbnailCache();
                    _items.Invalidate();
                }
                else if (source != ThumbnailSourceKey(item))
                {
                    _thumbStarted.Remove(item);
                }
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                {
                    _thumbFailed.Add(item);
                    _thumbStarted.Remove(item);
                    Trace.TraceWarning(
                        "Bookmark thumbnail request timed out.");
                }
            }
            catch (Exception ex)
            {
                _thumbFailed.Add(item);
                _thumbStarted.Remove(item);
                Trace.TraceWarning(
                    "Bookmark thumbnail load failed: {0}", ex.Message);
            }
            finally
            {
                _thumbLoadsInFlight--;
                if (image != null)
                {
                    image.Dispose();
                }
                if (generation == _thumbGeneration &&
                    !IsDisposed &&
                    ReferenceEquals(_activeThumbItem, item))
                {
                    _activeThumbItem = null;
                    _thumbLoadInProgress = false;
                    QueueThumbLoad(80);
                }
                // The CTS that was cancelled and
                // replaced (or the one cleanup
                // left for us) is only safe to
                // dispose now that this load is
                // done with its token.
                if (_cleanedUp &&
                    _thumbLoadsInFlight == 0)
                {
                    try { cts.Dispose(); }
                    catch { /* already disposed */ }
                    if (!ReferenceEquals(
                            cts, _thumbCancellation))
                    {
                        try
                        {
                            _thumbCancellation
                                .Dispose();
                        }
                        catch { /* already gone */ }
                    }
                    DisposeThumbSemaphore();
                }
                else if (!ReferenceEquals(
                    cts, _thumbCancellation))
                {
                    try { cts.Dispose(); }
                    catch { /* already disposed */ }
                }
            }
        }

        private void TrimThumbnailCache()
        {
            while (_thumbImageOrder.Count >
                MaxCachedThumbnails)
            {
                var oldest = _thumbImageOrder.Dequeue();
                Image image;
                if (!_thumbImages.TryGetValue(
                    oldest.Key, out image) ||
                    !ReferenceEquals(image, oldest.Value))
                {
                    continue;
                }
                _thumbImages.Remove(oldest.Key);
                _thumbImageSources.Remove(oldest.Key);
                _thumbStarted.Remove(oldest.Key);
                image.Dispose();
            }
        }

        private void CancelActiveThumbLoad()
        {
            var item = _activeThumbItem;
            if (item == null) return;
            _thumbCancellation.Cancel();
            _thumbCancellation =
                new CancellationTokenSource();
            _thumbStarted.Remove(item);
            _activeThumbItem = null;
            _thumbLoadInProgress = false;
        }

        private void PruneThumbnailCache()
        {
            var storedItems = new HashSet<BookmarkItem>(
                _store.Items);
            var removed = new List<BookmarkItem>();
            foreach (var cached in _thumbImages)
            {
                string source;
                if (!storedItems.Contains(cached.Key) ||
                    !_thumbImageSources.TryGetValue(
                        cached.Key, out source) ||
                    source != ThumbnailSourceKey(cached.Key))
                {
                    removed.Add(cached.Key);
                }
            }
            foreach (var item in removed)
            {
                Image image;
                if (_thumbImages.TryGetValue(item, out image))
                {
                    image.Dispose();
                    _thumbImages.Remove(item);
                }
                _thumbImageSources.Remove(item);
                _thumbStarted.Remove(item);
            }
            _thumbStarted.RemoveWhere(
                item => !storedItems.Contains(item));
            _thumbFailed.RemoveWhere(
                item => !storedItems.Contains(item));
            if (_activeThumbItem != null &&
                !storedItems.Contains(_activeThumbItem))
            {
                CancelActiveThumbLoad();
            }
        }

        private static string ThumbnailSourceKey(
            BookmarkItem item)
        {
            return (item.Image ?? "") + "\n" +
                string.Join("\n", item.Media);
        }

        // Only X's image CDN over https: the
        // URL is captured from the page (and
        // persisted in bookmarks.json), so an
        // arbitrary URL here would let a crafted
        // entry make the app fetch local or
        // intranet addresses.
        private static bool
            TryGetAllowedRemoteImageUri(
                string url, out Uri uri)
        {
            uri = null;
            if (string.IsNullOrEmpty(url) ||
                !Uri.TryCreate(url,
                    UriKind.Absolute, out uri))
            {
                return false;
            }
            if (uri.Scheme != Uri.UriSchemeHttps)
            {
                uri = null;
                return false;
            }
            string host = uri.Host;
            if (host != "twimg.com" &&
                !host.EndsWith(".twimg.com",
                    StringComparison
                        .OrdinalIgnoreCase))
            {
                uri = null;
                return false;
            }
            return true;
        }

        private async Task<Bitmap> LoadThumbnailAsync(
            BookmarkItem item, CancellationToken token)
        {
            await _thumbDecodeSlots.WaitAsync(token)
                .ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                string mediaRoot = Path.GetFullPath(
                    Path.Combine(_stateDir,
                        "bookmarks-media"));
                foreach (string relativePath in item.Media)
                {
                    // Saved-media paths come from
                    // bookmarks.json; keep them
                    // inside bookmarks-media/.
                    string path;
                    try
                    {
                        path = Path.GetFullPath(
                            Path.Combine(_stateDir,
                                relativePath ?? ""));
                    }
                    catch
                    {
                        continue;
                    }
                    if (!path.StartsWith(
                            mediaRoot +
                            Path.DirectorySeparatorChar,
                            StringComparison
                                .OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    string extension = Path.GetExtension(path)
                        .ToLowerInvariant();
                    if ((extension == ".jpg" ||
                         extension == ".jpeg" ||
                         extension == ".png" ||
                         extension == ".gif" ||
                         extension == ".webp") &&
                        File.Exists(path) &&
                        new FileInfo(path).Length <=
                            MaxLocalThumbnailBytes)
                    {
                        try
                        {
                            return await Task.Run(
                                () => DecodeLocalThumbnail(
                                    path, token),
                                token).ConfigureAwait(false);
                        }
                        catch (Exception ex) when (
                            ex is IOException ||
                            ex is UnauthorizedAccessException ||
                            ex is ArgumentException ||
                            ex is ExternalException ||
                            ex is OutOfMemoryException ||
                            ex is InvalidOperationException ||
                            ex is NotSupportedException)
                        {
                            Trace.TraceWarning(
                                "Saved bookmark thumbnail failed; " +
                                "trying its remote preview: {0}",
                                ex.Message);
                        }
                    }
                }
                Uri uri;
                if (!TryGetAllowedRemoteImageUri(
                        item.Image, out uri))
                {
                    return null;
                }
                using (var response = await ThumbnailHttp.GetAsync(
                    uri,
                    HttpCompletionOption
                        .ResponseHeadersRead,
                    token).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    var contentType = response.Content
                        .Headers.ContentType;
                    if (contentType == null ||
                        contentType.MediaType == null ||
                        !contentType.MediaType.StartsWith(
                            "image/",
                            StringComparison
                                .OrdinalIgnoreCase))
                    {
                        return null;
                    }
                    long? length = response.Content
                        .Headers.ContentLength;
                    if (length.HasValue &&
                        length.Value >
                            MaxThumbnailBytes)
                    {
                        return null;
                    }
                    byte[] data =
                        await ReadCappedAsync(
                            response.Content,
                            MaxThumbnailBytes, token)
                            .ConfigureAwait(false);
                    if (data == null) return null;
                    token.ThrowIfCancellationRequested();
                    return await Task.Run(
                        () => DecodeRemoteThumbnail(data, token),
                        token).ConfigureAwait(false);
                }
            }
            finally
            {
                _thumbDecodeSlots.Release();
            }
        }

        // Read at most maxBytes; null when the
        // body is larger (Content-Length can
        // lie or be absent).
        private static async Task<byte[]>
            ReadCappedAsync(
                HttpContent content, long maxBytes,
                CancellationToken token)
        {
            using (var src = await content
                .ReadAsStreamAsync()
                .ConfigureAwait(false))
            using (var dst = new MemoryStream())
            {
                var buf = new byte[65536];
                int n;
                while ((n = await src.ReadAsync(
                    buf, 0, buf.Length, token)
                    .ConfigureAwait(false)) > 0)
                {
                    if (dst.Length + n > maxBytes)
                    {
                        return null;
                    }
                    dst.Write(buf, 0, n);
                }
                return dst.ToArray();
            }
        }

        private static Bitmap DecodeLocalThumbnail(
            string path, CancellationToken token)
        {
            return DecodeAtLowPriority(() =>
            {
                token.ThrowIfCancellationRequested();
                using (var stream = File.OpenRead(path))
                using (var image = Image.FromStream(stream))
                {
                    return ScaleThumbnail(image);
                }
            });
        }

        private static Bitmap DecodeRemoteThumbnail(
            byte[] data, CancellationToken token)
        {
            return DecodeAtLowPriority(() =>
            {
                token.ThrowIfCancellationRequested();
                using (var stream = new MemoryStream(data))
                using (var image = Image.FromStream(stream))
                {
                    return ScaleThumbnail(image);
                }
            });
        }

        private static Bitmap DecodeAtLowPriority(
            Func<Bitmap> decode)
        {
            var worker = Thread.CurrentThread;
            ThreadPriority previousPriority = worker.Priority;
            bool priorityChanged = false;
            try
            {
                worker.Priority = ThreadPriority.BelowNormal;
                priorityChanged = true;
                return decode();
            }
            finally
            {
                if (priorityChanged)
                {
                    worker.Priority = previousPriority;
                }
            }
        }

        private static Bitmap ScaleThumbnail(Image image)
        {
            if (image.Width <= 0 ||
                image.Height <= 0 ||
                image.Width >
                    MaxThumbnailDimension ||
                image.Height >
                    MaxThumbnailDimension ||
                (long)image.Width * image.Height >
                    MaxThumbnailPixels)
            {
                throw new InvalidOperationException(
                    "thumbnail image too large");
            }
            double scale = Math.Min(1.0,
                320.0 / Math.Max(image.Width, image.Height));
            return new Bitmap(
                image,
                Math.Max(1, (int)(image.Width * scale)),
                Math.Max(1, (int)(image.Height * scale)));
        }

        private void OpenSavedMedia(
            BookmarkItem item)
        {
            try
            {
                if (item.Media.Count == 0) return;
                string mediaRoot = Path.GetFullPath(
                    Path.Combine(_stateDir,
                        "bookmarks-media"));
                string path = Path.GetFullPath(
                    Path.Combine(_stateDir,
                        item.Media[0] ?? ""));
                if (!path.StartsWith(
                        mediaRoot +
                        Path.DirectorySeparatorChar,
                        StringComparison
                            .OrdinalIgnoreCase))
                {
                    return;
                }
                if (item.Media.Count == 1)
                {
                    Process.Start(path);
                }
                else
                {
                    Process.Start(
                        Path.GetDirectoryName(path));
                }
            }
            catch { /* no handler for the file */ }
        }

        internal void DeleteMediaFiles(
            BookmarkItem item)
        {
            if (item == null) return;
            try
            {
                // The id becomes a directory
                // name under bookmarks-media/;
                // a crafted id ("..\..") must
                // not turn this recursive delete
                // loose elsewhere.
                string mediaRoot = Path.GetFullPath(
                    Path.Combine(_stateDir,
                        "bookmarks-media"));
                string dir = Path.GetFullPath(
                    Path.Combine(mediaRoot,
                        item.Id ?? ""));
                if (!dir.StartsWith(
                        mediaRoot +
                        Path.DirectorySeparatorChar,
                        StringComparison
                            .OrdinalIgnoreCase))
                {
                    return;
                }
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
            catch { /* leftover files are inert */ }
        }

        private void NotifyChanged()
        {
            if (_changed != null) _changed();
            RefreshAll();
        }

        private void NewFolder()
        {
            string name = Prompt(
                Loc.T("新規フォルダ"),
                Loc.T("フォルダ名"), "");
            if (name == null) return;
            if (_store.CreateFolder(name))
            {
                _selected = name.Trim();
                NotifyChanged();
            }
        }

        private void RenameFolder()
        {
            if (_selected == null) return;
            string name = Prompt(
                Loc.T("名前変更"),
                Loc.T("フォルダ名"), _selected);
            if (name == null) return;
            if (_store.RenameFolder(
                _selected, name))
            {
                _selected = name.Trim();
                NotifyChanged();
            }
        }

        private void DeleteFolder()
        {
            if (_selected == null) return;
            if (!ConfirmDeleteFolder(_selected))
            {
                return;
            }
            var gone = _store.DeleteFolder(
                _selected);
            foreach (var item in gone)
            {
                DeleteMediaFiles(item);
            }
            _selected = null;
            NotifyChanged();
        }

        // A one-line text prompt in the app's
        // own dark style. Null when cancelled.
        // --------------------------------------------------
        // small dialogs, styled like the
        // bookmarks/settings windows: dark
        // custom title bar, rounded DWM frame
        // --------------------------------------------------
        private static void StyleDialogFrame(
            Form form)
        {
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(
                        form.Handle, 20, ref dark,
                        sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(
                        form.Handle, 19, ref dark,
                        sizeof(int));
                }
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(
                    form.Handle, 33, ref round,
                    sizeof(int));
                int border = 0x0036332F;
                DwmSetWindowAttribute(
                    form.Handle, 34, ref border,
                    sizeof(int));
            }
            catch { /* cosmetic */ }
        }

        private Panel MakeDialogTitleBar(
            Form form, string title, Bitmap icon)
        {
            var bar = new Panel
            {
                Dock = DockStyle.Top,
                Height = TitleBarHeight,
                BackColor = Card,
                Size = new Size(
                    form.ClientSize.Width,
                    TitleBarHeight),
            };
            if (icon != null)
            {
                var pic = new PictureBox
                {
                    Image = icon,
                    SizeMode =
                        PictureBoxSizeMode
                            .StretchImage,
                    Location = new Point(12, 9),
                    Size = new Size(20, 20),
                    BackColor =
                        Card,
                };
                // PictureBox does not dispose
                // its Image; take ownership.
                pic.Disposed += (s, e) =>
                    icon.Dispose();
                bar.Controls.Add(pic);
            }
            var label = new Label
            {
                Text = title,
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(
                    icon != null ? 40 : 14, 11),
                BackColor = Card,
            };
            bar.Controls.Add(label);
            var close = new Button
            {
                Text = "✕",
                Font = new Font(
                    "Yu Gothic UI", 10f),
                Dock = DockStyle.Right,
                Width = 46,
                FlatStyle = FlatStyle.Flat,
                BackColor = Card,
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
                DialogResult =
                    DialogResult.Cancel,
            };
            close.FlatAppearance.BorderSize = 0;
            close.FlatAppearance
                .MouseOverBackColor =
                    Color.FromArgb(232, 17, 35);
            bar.Controls.Add(close);
            MouseEventHandler drag = (s, e) =>
            {
                if (e.Button ==
                    MouseButtons.Left)
                {
                    ReleaseCapture();
                    SendMessage(form.Handle,
                        0xA1, (IntPtr)2,
                        IntPtr.Zero);
                }
            };
            bar.MouseDown += drag;
            label.MouseDown += drag;
            return bar;
        }

        // Amber warning triangle with a "!",
        // drawn like the folder glyph.
        private static Bitmap WarningBitmap(
            int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode =
                    SmoothingMode.AntiAlias;
                float w = size, h = size;
                var tri = new[]
                {
                    new PointF(w * 0.50f,
                        h * 0.08f),
                    new PointF(w * 0.95f,
                        h * 0.88f),
                    new PointF(w * 0.05f,
                        h * 0.88f),
                };
                using (var fill = new SolidBrush(
                    Color.FromArgb(255, 184, 0)))
                {
                    g.FillPolygon(fill, tri);
                }
                using (var bar = new SolidBrush(
                    Color.FromArgb(30, 30, 30)))
                {
                    g.FillRectangle(bar,
                        w * 0.455f, h * 0.38f,
                        w * 0.09f, h * 0.30f);
                    g.FillEllipse(bar,
                        w * 0.45f, h * 0.72f,
                        w * 0.10f, h * 0.10f);
                }
            }
            return bmp;
        }

        private bool ConfirmDeleteFolder(
            string folder)
        {
            using (var form = new Form())
            {
                form.Text =
                    Loc.T("フォルダを削除");
                form.ClientSize =
                    new Size(420, 200);
                form.FormBorderStyle =
                    FormBorderStyle.None;
                form.StartPosition =
                    FormStartPosition.CenterParent;
                form.BackColor = Bg;
                form.ForeColor = Color.White;
                form.Font = Font;
                form.ShowInTaskbar = false;
                StyleDialogFrame(form);
                form.Controls.Add(
                    MakeDialogTitleBar(form,
                        Loc.T("フォルダを削除"),
                        WarningBitmap(40)));
                var warning = new PictureBox
                {
                    Image = WarningBitmap(80),
                    SizeMode =
                        PictureBoxSizeMode
                            .StretchImage,
                    Location = new Point(20, 62),
                    Size = new Size(40, 40),
                    BackColor =
                        Bg,
                };
                warning.Disposed += (s, e) =>
                {
                    if (warning.Image != null)
                    {
                        warning.Image.Dispose();
                    }
                };
                form.Controls.Add(warning);
                form.Controls.Add(new Label
                {
                    Text = string.Format(Loc.T(
                        "フォルダ「{0}」を" +
                        "削除しますか？中のツイートが" +
                        "他のフォルダに入っていない" +
                        "場合は、保存したメディアごと" +
                        "削除されます。"), folder),
                    ForeColor = Color.White,
                    AutoSize = false,
                    Location = new Point(76, 56),
                    Size = new Size(324, 72),
                    BackColor =
                        Bg,
                });
                var cancel = MakeActionButton(
                    Loc.T("キャンセル"),
                    228, 150, 84);
                cancel.DialogResult =
                    DialogResult.Cancel;
                var delete = MakeActionButton(
                    Loc.T("削除"), 320, 150, 84);
                delete.BackColor =
                    Color.FromArgb(200, 30, 40);
                delete.DialogResult =
                    DialogResult.Yes;
                form.Controls.Add(cancel);
                form.Controls.Add(delete);
                // Enter/Esc both land on cancel:
                // deleting takes a deliberate
                // click.
                form.AcceptButton = cancel;
                form.CancelButton = cancel;
                _dialogOpen = true;
                try
                {
                    return form.ShowDialog(this) ==
                        DialogResult.Yes;
                }
                finally
                {
                    _dialogOpen = false;
                }
            }
        }

        private string Prompt(
            string title, string caption,
            string initial)
        {
            using (var form = new Form())
            {
                form.Text = title;
                form.ClientSize = new Size(340, 170);
                form.FormBorderStyle =
                    FormBorderStyle.None;
                form.StartPosition =
                    FormStartPosition.CenterParent;
                form.BackColor = Bg;
                form.ForeColor = Color.White;
                form.Font = Font;
                form.ShowInTaskbar = false;
                StyleDialogFrame(form);
                form.Controls.Add(
                    MakeDialogTitleBar(form, title,
                        BookmarkStore.FolderBitmap(
                            Theme.Accent)));
                var label = new Label
                {
                    Text = caption,
                    AutoSize = true,
                    Location = new Point(16, 52),
                    BackColor = Bg,
                };
                var field = new Panel
                {
                    Location = new Point(16, 78),
                    Size = new Size(308, 30),
                    BackColor = Field,
                };
                var box = new TextBox
                {
                    Text = initial,
                    ForeColor = Color.White,
                    BackColor = Field,
                    BorderStyle = BorderStyle.None,
                    Font = new Font(
                        "Yu Gothic UI", 10f),
                    Location = new Point(8, 6),
                    Size = new Size(292, 20),
                };
                box.Disposed += (s, e) =>
                    box.Font.Dispose();
                field.Controls.Add(box);
                var ok = MakeActionButton(
                    "OK", 148, 124, 84);
                ok.DialogResult = DialogResult.OK;
                var cancel = MakeActionButton(
                    Loc.T("キャンセル"),
                    240, 124, 84);
                cancel.DialogResult =
                    DialogResult.Cancel;
                form.Controls.Add(label);
                form.Controls.Add(field);
                form.Controls.Add(ok);
                form.Controls.Add(cancel);
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                box.SelectAll();
                _dialogOpen = true;
                try
                {
                    return form.ShowDialog(this) ==
                        DialogResult.OK
                        ? box.Text : null;
                }
                finally
                {
                    _dialogOpen = false;
                }
            }
        }

        // Closing mid-animation: stop the
        // timer and retire the scale picture
        // here, or the next tick would show /
        // resize a disposed form (the real
        // window is not even visible yet during
        // the scale animation, so a shade click
        // lands exactly here).
        protected override void OnFormClosing(
            FormClosingEventArgs e)
        {
            bool wasAnimating = _animating;
            _closed = true;
            StopAnimation();
            try { Opacity = 1; }
            catch { /* already gone */ }
            base.OnFormClosing(e);
            if (e.Cancel)
            {
                _closed = false;
                if (wasAnimating)
                {
                    // The animation is stopped
                    // and its picture retired;
                    // land the real window so a
                    // cancelled close does not
                    // leave it invisible or at
                    // an intermediate size.
                    Bounds = _animFinal;
                    if (!Visible)
                    {
                        Show(Owner);
                    }
                    Activate();
                }
            }
        }

        private void StopAnimation()
        {
            _animating = false;
            if (_animTimer != null)
            {
                _animTimer.Stop();
            }
            if (_landFallback != null)
            {
                _landFallback.Stop();
                _landFallback.Dispose();
                _landFallback = null;
            }
            CloseScaleForm();
        }

        // Idempotent: runs on FormClosed and
        // again from Dispose (a form closed
        // before it was ever shown may only
        // get the latter).
        private void CleanupResources()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;
            _closed = true;
            StopAnimation();
            if (_animTimer != null)
            {
                _animTimer.Dispose();
                _animTimer = null;
            }
            _searchTimer.Stop();
            _searchTimer.Dispose();
            _thumbLoadTimer.Stop();
            _thumbLoadTimer.Dispose();
            _itemMenu.Dispose();
            _thumbGeneration++;
            _viewerGeneration++;
            bool thumbInFlight =
                _thumbLoadsInFlight > 0;
            _thumbLoadInProgress = false;
            try { _thumbCancellation.Cancel(); }
            catch { /* already disposed */ }
            if (!thumbInFlight)
            {
                _thumbCancellation.Dispose();
                DisposeThumbSemaphore();
            }
            // Otherwise the in-flight thumbnail
            // load disposes the cancellation
            // source and the semaphore in its
            // finally, once nothing is using
            // them.
            foreach (var image in
                _thumbImages.Values)
            {
                image.Dispose();
            }
            _thumbImages.Clear();
            _thumbImageSources.Clear();
            _thumbImageOrder.Clear();
            _thumbStarted.Clear();
            _thumbFailed.Clear();
            if (_formIcon != null)
            {
                if (Icon == _formIcon)
                {
                    Icon = null;
                }
                _formIcon.Dispose();
                _formIcon = null;
            }
            foreach (var font in _ownedFonts)
            {
                font.Dispose();
            }
            _ownedFonts.Clear();
        }

        private void DisposeThumbSemaphore()
        {
            if (_thumbSemaphoreDisposed) return;
            _thumbSemaphoreDisposed = true;
            _thumbDecodeSlots.Dispose();
        }

        // Fire-and-forget without async void:
        // faults are observed and logged
        // instead of crashing the process.
        private static void Observe(Task task)
        {
            task.ContinueWith(
                t =>
                {
                    var ex = t.Exception;
                    if (ex != null)
                    {
                        Trace.TraceWarning(
                            "Bookmark task failed: {0}",
                            ex.GetBaseException()
                                .Message);
                    }
                },
                TaskContinuationOptions
                    .OnlyOnFaulted |
                TaskContinuationOptions
                    .ExecuteSynchronously);
        }

        protected override void Dispose(
            bool disposing)
        {
            if (disposing)
            {
                CleanupResources();
            }
            base.Dispose(disposing);
        }
    }
}
