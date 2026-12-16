// Preferences window for twui: a small sidebar
// switches between a General page and the Control
// Panel for Twitter settings, which are the existing
// SettingsForm hosted as an embedded child.
//
// The window is modeless and stays open until the
// user closes it (the X button, or the settings
// form's Close button via CloseRequested). It does
// NOT close on click-away — that behaviour was
// built first and then dropped at the user's
// request; what he actually wanted closed by a
// click on the page was the main window's Settings
// menu drop-down, which the host handles itself
// (see MainForm.CloseOpenMenuDropDowns).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Twui
{
    internal sealed class PreferencesForm : Form
    {
        private static readonly Color Bg =
            Color.FromArgb(10, 10, 13);
        private static readonly Color Card =
            Color.FromArgb(20, 20, 25);
        private static readonly Color Field =
            Color.FromArgb(30, 30, 36);
        private static Color Accent
        {
            get { return Theme.Accent; }
        }
        private static readonly Color Muted =
            Color.FromArgb(165, 165, 175);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(
            IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(
            IntPtr hwnd, int index, int value);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr hwnd, int msg, IntPtr wParam,
            IntPtr lParam);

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

        // Overlay presentation state (see
        // SetOverlayStyle): borderless, rounded,
        // with its own close glyph; Esc dismisses.
        private bool _overlay;
        private Button _closeGlyph;
        // Custom title bar for the window style
        // (the form is borderless in both styles
        // now; the OS caption came up in a pale
        // classic theme no matter what DWM
        // attributes were applied, so the caption
        // is drawn by the app like the rest of
        // the chrome).
        private Panel _titleBar;
        private Button _titleClose;
        private int _cornerRadius = 18;
        // Open animation for the overlay style:
        // the window grows from 94% to full size
        // around its center. The growth is a
        // bitmap of the finished window being
        // stretched by a throwaway form, so the
        // whole window scales as one picture —
        // animating the real window's Bounds
        // instead reflowed the layout every
        // frame, which read as the display area
        // expanding rather than the window
        // itself growing.
        private System.Windows.Forms.Timer
            _animTimer;
        private Rectangle _animStart;
        private Rectangle _animFinal;
        private int _animT0;
        private Form _scaleForm;
        private
            System.Drawing.Bitmap _scaleBmp;

        private readonly SettingsForm _cpt;
        private readonly AboutForm _about;
        // Cookie access for the all-settings
        // backup (the login session is part of
        // what a reset wipes, so it is part of
        // what the backup carries). Host-provided:
        // the WebView lives in the main window.
        private readonly Func<Task<
            List<Dictionary<string, object>>>>
            _exportCookies;
        private readonly Func<
            List<Dictionary<string, object>>, Task>
            _importCookies;
        // Told when the UI language changes, so
        // the host can re-text its own chrome and
        // this window in place (it stays open).
        private readonly Action _languageChanged;
        // Told when the accent color changes,
        // so the host can apply it to the live
        // chrome.
        private readonly Action _accentChanged;
        // Told when a window-behavior setting
        // changes (always-on-top, opacity, the
        // image viewer toggle), so the host
        // can apply it to the live window.
        private readonly Action _windowChanged;
        private System.Collections.Generic
            .List<System.Collections.Generic
            .KeyValuePair<string, Label>>
            _swatchChecks;
        private PictureBox _titleIcon;
        // The downloads page's dynamic labels,
        // refreshed on a language change (their
        // text is computed, not a plain key).
        private Label _dlPathLabel;
        private AppSettings _dlSettings;
        private Action _refreshDlPreview;
        private readonly Panel _generalPage;
        private readonly Panel _displayPage;
        private readonly Panel _downloadsPage;
        private readonly Panel _bookmarksPage;
        private readonly Panel _navGeneral;
        private readonly Panel _navDisplay;
        private readonly Panel _navDownloads;
        private readonly Panel _navBookmarks;
        private readonly Panel _navCpt;
        private readonly Panel _navAbout;
        private readonly Label _navGeneralLabel;
        private readonly Label _navDisplayLabel;
        private readonly Label _navDownloadsLabel;
        private readonly Label _navBookmarksLabel;
        private readonly Label _navCptLabel;
        private readonly Label _navAboutLabel;

        public PreferencesForm(
            SettingsForm cpt, AboutForm about,
            string appDir,
            string stateDir, AppSettings settings,
            Action saveSettings,
            Action<int> zoomChanged,
            Action resetRequested,
            Func<Task<
                List<Dictionary<string, object>>>>
                exportCookies,
            Func<List<Dictionary<string, object>>,
                Task> importCookies,
            Action languageChanged,
            Action accentChanged,
            Action windowChanged)
        {
            _cpt = cpt;
            _about = about;
            _exportCookies = exportCookies;
            _importCookies = importCookies;
            _languageChanged = languageChanged;
            _accentChanged = accentChanged;
            _windowChanged = windowChanged;
            Load += (s, e) =>
                Theme.DarkScrollbars(this);
            Text = Loc.T("環境設定");
            // The gear mark, same as the CPT settings
            // form uses for its own window icon.
            try { Icon = SettingsForm.GearIcon(); }
            catch { /* icon is cosmetic */ }
            // Sidebar (178) + the settings form's
            // native width (620) + a hair of slack.
            ClientSize = new Size(800, 700);
            MinimumSize = new Size(720, 480);
            StartPosition =
                FormStartPosition.CenterParent;
            BackColor = Bg;
            DoubleBuffered = true;
            ForeColor = Color.White;
            Font = new Font("Yu Gothic UI", 9f);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;

            var content = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Bg,
            };
            Controls.Add(content);

            var side = new Panel
            {
                Dock = DockStyle.Left,
                Width = 178,
                BackColor = Card,
            };
            _navGeneral = MakeNavItem(
                Loc.T("一般"), 12, out _navGeneralLabel);
            _navGeneral.Click +=
                (s, e) => ShowPage(0);
            _navGeneralLabel.Click +=
                (s, e) => ShowPage(0);
            side.Controls.Add(_navGeneral);
            _navDisplay = MakeNavItem(
                Loc.T("画面"), 52, out _navDisplayLabel);
            _navDisplay.Click +=
                (s, e) => ShowPage(1);
            _navDisplayLabel.Click +=
                (s, e) => ShowPage(1);
            side.Controls.Add(_navDisplay);
            _navDownloads = MakeNavItem(
                Loc.T("ダウンロード"), 92,
                out _navDownloadsLabel);
            _navDownloads.Click +=
                (s, e) => ShowPage(2);
            _navDownloadsLabel.Click +=
                (s, e) => ShowPage(2);
            side.Controls.Add(_navDownloads);
            _navBookmarks = MakeNavItem(
                Loc.T("ブックマーク"), 132,
                out _navBookmarksLabel);
            _navBookmarks.Click +=
                (s, e) => ShowPage(3);
            _navBookmarksLabel.Click +=
                (s, e) => ShowPage(3);
            side.Controls.Add(_navBookmarks);
            _navCpt = MakeNavItem(
                "Control Panel for Twitter", 172,
                out _navCptLabel);
            _navCpt.Click +=
                (s, e) => ShowPage(4);
            _navCptLabel.Click +=
                (s, e) => ShowPage(4);
            side.Controls.Add(_navCpt);
            _navAbout = MakeNavItem(
                Loc.T("バージョン情報"), 212,
                out _navAboutLabel);
            _navAbout.Click +=
                (s, e) => ShowPage(5);
            _navAboutLabel.Click +=
                (s, e) => ShowPage(5);
            side.Controls.Add(_navAbout);
            Controls.Add(side);
            // Same docking rule as the settings form:
            // the Fill panel must dock last.
            Controls.SetChildIndex(content, 0);

            _generalPage = BuildGeneralPage(
                appDir, stateDir, settings,
                saveSettings, resetRequested);
            _generalPage.Dock = DockStyle.Fill;
            content.Controls.Add(_generalPage);

            _displayPage = BuildDisplayPage(
                settings, saveSettings, zoomChanged);
            _displayPage.Dock = DockStyle.Fill;
            content.Controls.Add(_displayPage);

            _downloadsPage = BuildDownloadsPage(
                settings, saveSettings);
            _downloadsPage.Dock = DockStyle.Fill;
            content.Controls.Add(_downloadsPage);

            _bookmarksPage = BuildBookmarksPage(
                settings, saveSettings);
            _bookmarksPage.Dock = DockStyle.Fill;
            content.Controls.Add(_bookmarksPage);

            // The CPT settings, embedded.
            _cpt.TopLevel = false;
            _cpt.FormBorderStyle =
                FormBorderStyle.None;
            _cpt.Dock = DockStyle.Fill;
            content.Controls.Add(_cpt);
            _cpt.Show();
            _cpt.CloseRequested += () => Hide();

            // The version / about form, embedded
            // the same way (it used to be its own
            // dialog behind the menu bar).
            _about.TopLevel = false;
            _about.FormBorderStyle =
                FormBorderStyle.None;
            _about.Dock = DockStyle.Fill;
            content.Controls.Add(_about);
            _about.Show();

            // Custom title bar (window style only;
            // hidden in the overlay style). Dragging
            // it moves the window.
            _titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 40,
                BackColor = Card,
                Visible = false,
            };
            _titleIcon = new PictureBox
            {
                Location = new Point(12, 11),
                Size = new Size(16, 16),
                SizeMode =
                    PictureBoxSizeMode.StretchImage,
            };
            try
            {
                _titleIcon.Image = SettingsForm
                    .GearBitmap(Theme.Accent);
            }
            catch { /* icon is cosmetic */ }
            _titleBar.Controls.Add(_titleIcon);
            var titleLabel = new Label
            {
                Text = Loc.T("環境設定"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(36, 11),
                BackColor = Color.Transparent,
            };
            _titleBar.Controls.Add(titleLabel);
            _titleClose = new Button
            {
                Text = "✕",
                Font = new Font("Yu Gothic UI", 10f),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Width = 46,
                Height = 40,
                FlatStyle = FlatStyle.Flat,
                BackColor = Card,
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            _titleClose.FlatAppearance.BorderSize = 0;
            _titleClose.FlatAppearance
                .MouseOverBackColor =
                    Color.FromArgb(232, 17, 35);
            _titleClose.Click += (s, e) => Hide();
            Resize += (s, e) => _titleClose.Location = new Point(ClientSize.Width - 46, 0);
            Controls.Add(_titleClose);
            _titleClose.BringToFront();
            EventHandler titleDrag = (s, e) =>
            {
                // The overlay style is pinned to
                // the center: no dragging there.
                if (_overlay) return;
                var me = e as MouseEventArgs;
                if (me != null &&
                    me.Button == MouseButtons.Left)
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1,
                        (IntPtr)2, IntPtr.Zero);
                }
            };
            _titleBar.MouseDown +=
                (s, e) => titleDrag(s, e);
            titleLabel.MouseDown +=
                (s, e) => titleDrag(s, e);
            _titleIcon.MouseDown +=
                (s, e) => titleDrag(s, e);
            Controls.Add(_titleBar);

            FormClosing += (s, e) =>
            {
                // The X button just hides the window
                // (the host reuses this instance);
                // a real close (app exit, owner
                // closing) goes through.
                if (e.CloseReason ==
                    CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                }
            };

            // Close glyph for the overlay style
            // (which has no title bar): top-right,
            // above every page.
            _closeGlyph = new Button
            {
                Text = "✕",
                Font = new Font("Yu Gothic UI", 11f),
                Size = new Size(32, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Bg,
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Right,
                Visible = false,
            };
            _closeGlyph.FlatAppearance.BorderSize = 0;
            _closeGlyph.FlatAppearance
                .MouseOverBackColor =
                    Color.FromArgb(42, 46, 54);
            _closeGlyph.Location = new Point(
                ClientSize.Width - 40, 6);
            _closeGlyph.Click += (s, e) => Hide();
            Controls.Add(_closeGlyph);
            _closeGlyph.BringToFront();

            // Esc dismisses the overlay style.
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (_overlay &&
                    e.KeyCode == Keys.Escape)
                {
                    Hide();
                }
            };

            VisibleChanged += (s, e) =>
            {
                if (Visible)
                {
                    // Composited presentation in
                    // both styles: without it the
                    // window flashes transparent
                    // mid-resize, when a resized
                    // frame is presented before
                    // its repaint lands.
                    SetComposited(true);
                }
                else
                {
                    if (_animTimer != null)
                    {
                        _animTimer.Stop();
                    }
                    CloseScaleForm();
                    SetComposited(false);
                }
            };
            SetStyle(
                ControlStyles.ResizeRedraw, true);

            ShowPage(0);
        }

        // Switch between the two presentations.
        // Called by the host before every open:
        // overlay = borderless and rounded with a
        // close glyph (the host adds the dim shade
        // and the click-outside dismissal); window
        // = a normal titled, movable window.
        public void SetOverlayStyle(bool overlay)
        {
            _overlay = overlay;
            // Borderless in both styles: the OS
            // caption would not take the dark
            // theme on this window, so the window
            // style uses the custom title bar
            // instead of the system one.
            FormBorderStyle = FormBorderStyle.None;
            if (overlay)
            {
                // The host positions the form
                // itself (true centering).
                StartPosition =
                    FormStartPosition.Manual;
                _cornerRadius = 18;
                Padding = new Padding(0);
                // The header (gear + 環境設定 +
                // close) shows in both styles;
                // the title bar's own close button
                // is the overlay's close too, so
                // the old floating glyph is gone.
                _titleBar.Visible = true;
                ApplyRoundRegion();
                _closeGlyph.Visible = false;
            }
            else
            {
                StartPosition =
                    FormStartPosition.CenterParent;
                _cornerRadius = 10;
                // An 8px frame owned by the form
                // itself: the resize hit test only
                // reaches the form where no child
                // control covers it, so the grip
                // band has to be form-owned all
                // the way around, corners included
                // (a 1px frame left the right,
                // bottom and corners ungrabbable).
                Padding = new Padding(8);
                _titleBar.Visible = true;
                _closeGlyph.Visible = false;
                if (Width == 800 && Height == 700)
                {
                    // Keep the content area the
                    // size it has in the overlay
                    // style despite the frame.
                    Size = new Size(816, 716);
                }
                ApplyRoundRegion();
            }
            Invalidate();
        }

        private Size _regionSize;
        private int _regionRadius = -1;

        private void ApplyRoundRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            // OnResize fires constantly while
            // dragging; skip no-op reapplies and
            // dispose the replaced region below
            // (assigning a fresh Region each time
            // leaked the old GDI region).
            if (_regionSize == Size &&
                _regionRadius == _cornerRadius &&
                Region != null)
            {
                return;
            }
            _regionSize = Size;
            _regionRadius = _cornerRadius;
            // The region is built from the same
            // path the border is stroked from, so
            // the two agree at the corners too
            // (the GDI region's arcs drifted from
            // the GDI+ path and the outline went
            // missing at the four corners).
            // The path spans the full window
            // (0,0,Width,Height): stopping 1px
            // short left the right and bottom
            // edges outside the window, so those
            // sides (and their corners) never
            // received the resize hit test.
            Region region;
            using (var path = RoundPath(
                new Rectangle(0, 0,
                    Width, Height),
                _cornerRadius))
            {
                region = new Region(path);
            }
            var old = Region;
            Region = region;
            if (old != null) old.Dispose();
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

        // No focus rectangles (see MainForm):
        // opening this window focused the close
        // glyph and it showed a white emphasis
        // box the user never asked for.
        protected override bool ShowFocusCues
        {
            get { return false; }
        }

        protected override void OnPaint(
            PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_overlay) return;
            // The 8px resize frame is form-owned;
            // painting it in the colours of the
            // controls it surrounds (title bar and
            // sidebar are both Card, the pages sit
            // on the form's own Bg) makes the
            // frame read as part of those surfaces
            // instead of a stack of nested
            // outlines around them.
            using (var brush = new SolidBrush(Card))
            {
                // Top strip: continues the
                // title bar to the window edge.
                e.Graphics.FillRectangle(
                    brush, 0, 0, Width, 8);
                // Right strip within the title
                // bar's band: the close button's
                // row, also Card (it was left at
                // the page background colour and
                // the top-right corner looked
                // black against the title bar).
                e.Graphics.FillRectangle(
                    brush, Width - 8, 0, 8, 8 + 38);
                // Left strip and the bottom-left
                // corner: continue the sidebar.
                e.Graphics.FillRectangle(
                    brush, 0, 8, 8, Height - 8);
                e.Graphics.FillRectangle(
                    brush, 0, Height - 8,
                    8 + 178, 8);
            }
            // The right and bottom strips keep
            // the form's background, which is
            // what every page uses too.
        }

        // Edge resizing for the borderless window
        // style: the outer 8px report the resize
        // hit codes a framed window would get
        // from the OS. The overlay style stays
        // fixed-size.
        protected override void WndProc(
            ref Message m)
        {
            if (m.Msg == 0x84 && !_overlay)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1)
                {
                    int lp = m.LParam.ToInt32();
                    var pt = PointToClient(
                        new Point(
                            (short)(lp & 0xFFFF),
                            (short)(
                                (lp >> 16) &
                                0xFFFF)));
                    if (_titleClose == null ||
                        !_titleClose.Bounds
                            .Contains(pt))
                    {
                        const int G = 8;
                        bool l = pt.X < G;
                        bool r = pt.X >= Width - G;
                        bool t = pt.Y < G;
                        bool b = pt.Y >=
                            Height - G;
                        int code = 0;
                        if (l && t) code = 13;
                        else if (r && t) code = 14;
                        else if (l && b) code = 16;
                        else if (r && b) code = 17;
                        else if (l) code = 10;
                        else if (r) code = 11;
                        else if (t) code = 12;
                        else if (b) code = 15;
                        if (code != 0)
                        {
                            m.Result =
                                (IntPtr)code;
                        }
                    }
                }
                return;
            }
            base.WndProc(ref m);
        }

        // Show in the overlay style: centered on
        // the host's bounds, growing from 94% to
        // full size over ~160ms with an ease-out
        // curve. An instant appearance felt
        // abrupt (the user's word: 違和感).
        // WS_EX_COMPOSITED while the overlay is
        // up: the whole window (embedded child
        // forms included) is composed off-screen
        // and presented at once, which kills the
        // repaint flicker the resize animation
        // otherwise causes.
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

        // The main window's bounds from the last
        // ShowOverlay, so a size change made from
        // inside the overlay can re-center on it.
        private Rectangle _lastHostBounds;

        // Size presets for the preferences
        // window （小/中/大）. Widths stay at or
        // above what the CPT page needs (sidebar
        // 178 + its 620) so nothing clips.
        public static Size PresetSize(string key)
        {
            switch (key)
            {
                case "small":
                    return new Size(820, 620);
                case "large":
                    return new Size(1080, 880);
                default:
                    return new Size(900, 740);
            }
        }

        // Used by the host before showing: snap
        // to the saved preset.
        // Re-texts this window (and the
        // downloads page's computed labels) in
        // the new Loc.Current language, without
        // closing anything.
        public void Relocalize(string oldLang)
        {
            Loc.RelocalizeTree(this, oldLang);
            if (_dlPathLabel != null &&
                _dlSettings != null)
            {
                _dlPathLabel.Text =
                    ShownDownloadDir(_dlSettings);
            }
            if (_refreshDlPreview != null)
            {
                _refreshDlPreview();
            }
        }

        public void SetSizePreset(string key)
        {
            Size = PresetSize(key);
        }

        // Used from inside the window when the
        // user picks a size: resize right away,
        // keeping the window centered (on the
        // host for the overlay, on its own
        // center for the window style).
        public void ApplySizePresetNow(string key)
        {
            var size = PresetSize(key);
            if (_overlay &&
                _lastHostBounds.Width > 0)
            {
                size = new Size(Math.Min(size.Width, Math.Max(320, _lastHostBounds.Width - 80)), Math.Min(size.Height, Math.Max(240, _lastHostBounds.Height - 80)));
                Bounds = new Rectangle(
                    _lastHostBounds.Left +
                        Math.Max(0,
                            (_lastHostBounds.Width -
                                size.Width) / 2),
                    _lastHostBounds.Top +
                        Math.Max(0,
                            (_lastHostBounds.Height -
                                size.Height) / 2),
                    size.Width, size.Height);
                return;
            }
            var center = new Point(
                Left + Width / 2, Top + Height / 2);
            Size = size;
            Location = new Point(
                center.X - size.Width / 2,
                center.Y - size.Height / 2);
        }

        public void ShowOverlay(
            Form owner, Rectangle hostBounds)
        {
            _lastHostBounds = hostBounds;
            MinimumSize = new Size(320, 240);
            Size = new Size(Math.Min(Width, Math.Max(320, hostBounds.Width - 80)), Math.Min(Height, Math.Max(240, hostBounds.Height - 80)));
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
                Bounds = _animStart;
                Show(owner);
                Activate();
                StartAnimTimer();
            }
        }

        private void StartAnimTimer()
        {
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

        // Renders this window at its final size
        // into a bitmap and animates a layered
        // throwaway window presenting that
        // bitmap, scaled, from the start bounds
        // to the final ones; the real window is
        // only shown when the animation lands.
        // The layered presentation is the
        // point: resizing a normal window every
        // frame (with its region re-cut on each
        // resize) made the whole thing tremble,
        // while UpdateLayeredWindow moves and
        // scales the picture in one atomic
        // present per frame. False when the
        // capture fails, so the caller can fall
        // back.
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
                    _cornerRadius))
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

        // Presents the captured bitmap, scaled
        // to the given bounds, through the
        // scale form's layered window.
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
                IntPtr memDc =
                    CreateCompatibleDC(screenDc);
                IntPtr hBmp = frame.GetHbitmap(
                    Color.FromArgb(0));
                IntPtr old = SelectObject(
                    memDc, hBmp);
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
                        SourceConstantAlpha = 255,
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
                    SelectObject(memDc, old);
                    DeleteObject(hBmp);
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero,
                        screenDc);
                }
            }
        }

        private void CloseScaleForm()
        {
            if (_scaleForm != null)
            {
                try { _scaleForm.Close(); }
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
                        CloseScaleForm();
                    };
                    Paint += land;
                    Show(owner);
                    Activate();
                    // Fallback in case a paint
                    // never arrives.
                    var fallback =
                        new System.Windows.Forms
                        .Timer { Interval = 250 };
                    fallback.Tick += (s2, e2) =>
                    {
                        fallback.Stop();
                        fallback.Dispose();
                        Paint -= land;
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
                Bounds = _animFinal;
            }
        }

        private static int Lerp(
            int a, int b, double t)
        {
            return a + (int)((b - a) * t);
        }

        protected override void OnResize(
            EventArgs e)
        {
            base.OnResize(e);
            if (Width > 0 && Height > 0 &&
                _closeGlyph != null)
            {
                ApplyRoundRegion();
            }
        }

        private Panel MakeNavItem(
            string text, int y, out Label label)
        {
            var panel = new Panel
            {
                Location = new Point(8, y),
                Size = new Size(162, 34),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
            };
            label = new Label
            {
                Text = text,
                ForeColor = Muted,
                AutoSize = false,
                Location = new Point(10, 0),
                Size = new Size(146, 34),
                TextAlign =
                    ContentAlignment.MiddleLeft,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
            };
            panel.Controls.Add(label);
            // Long labels (Control Panel for
            // Twitter) clip at scaled DPI,
            // where the font grows faster than
            // the fixed sidebar: shrink the
            // font until the text fits.
            EventHandler fit = (s, e) =>
            {
                var lbl = (Label)s;
                if (lbl.Tag != null) return;
                float size = lbl.Font.Size;
                float floor = Math.Max(7.5f,
                    size * 0.7f);
                while (size > floor &&
                    TextRenderer.MeasureText(
                        lbl.Text, lbl.Font).Width >
                        lbl.Width - 2)
                {
                    size -= 0.5f;
                    lbl.Tag = "fitting";
                    // Keep the current style:
                    // dropping it here silently
                    // un-bolded the selected
                    // nav item whenever the
                    // fit handler ran.
                    lbl.Font = NavFont(
                        lbl.Font.FontFamily, size,
                        lbl.Font.Style);
                    lbl.Tag = null;
                }
            };
            label.HandleCreated += fit;
            label.FontChanged += fit;
            return panel;
        }

        // Shared nav fonts, keyed by
        // family/size/style. StyleNav and the
        // nav fit handler used to allocate a
        // new Font on every page switch /
        // accent change / shrink step and
        // drop the old one undisposed; the
        // old font also cannot simply be
        // disposed, since a label's first
        // font is the form's ambient font,
        // shared with every other control.
        // The set of combinations is tiny, so
        // cache and reuse them for the life
        // of the process.
        private static readonly
            Dictionary<string, Font> NavFonts =
                new Dictionary<string, Font>();

        private static Font NavFont(
            Font basis, FontStyle style)
        {
            return NavFont(basis.FontFamily,
                basis.Size, style);
        }

        private static Font NavFont(
            FontFamily family, float size,
            FontStyle style)
        {
            string key = family.Name + "|" +
                size.ToString("0.00") + "|" +
                (int)style;
            Font font;
            if (!NavFonts.TryGetValue(key, out font))
            {
                font = new Font(family, size, style);
                NavFonts[key] = font;
            }
            return font;
        }

        private int _currentPage;

        private void ShowPage(int page)
        {
            _currentPage = page;
            _generalPage.Visible = page == 0;
            _displayPage.Visible = page == 1;
            _downloadsPage.Visible = page == 2;
            _bookmarksPage.Visible = page == 3;
            _cpt.Visible = page == 4;
            _about.Visible = page == 5;
            StyleNav(_navGeneral, _navGeneralLabel,
                page == 0);
            StyleNav(_navDisplay, _navDisplayLabel,
                page == 1);
            StyleNav(_navDownloads,
                _navDownloadsLabel, page == 2);
            StyleNav(_navBookmarks,
                _navBookmarksLabel, page == 3);
            StyleNav(_navCpt, _navCptLabel,
                page == 4);
            StyleNav(_navAbout, _navAboutLabel,
                page == 5);
            if (page == 5)
            {
                _about.BringToFront();
            }
            else if (page == 4)
            {
                _cpt.BringToFront();
            }
            else if (page == 3)
            {
                _bookmarksPage.BringToFront();
            }
            else if (page == 2)
            {
                _downloadsPage.BringToFront();
            }
            else if (page == 1)
            {
                _displayPage.BringToFront();
            }
            else
            {
                _generalPage.BringToFront();
            }
        }

        private static Color Blend(
            Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        private static void StyleNav(
            Panel panel, Label label, bool selected)
        {
            panel.BackColor = selected
                ? Blend(Field, Accent, 0.38)
                : Color.Transparent;
            label.ForeColor = selected
                ? Color.White : Muted;
            label.Font = NavFont(
                label.Font, selected
                    ? FontStyle.Bold
                    : FontStyle.Regular);
        }

        private Panel BuildGeneralPage(
            string appDir, string stateDir,
            AppSettings settings, Action saveSettings,
            Action resetRequested)
        {
            var page = new Panel
            {
                BackColor = Bg,
                // The sections run down the page;
                // at the minimum window size the
                // last one scrolls into view.
                AutoScroll = true,
            };

            var generalHeading = new Label
            {
                Text = Loc.T("全般"),
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 18),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(generalHeading);
            var updateBox = new AccentCheckBox
            {
                Text = Loc.T("起動時にアップデートを確認する"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 48),
                Checked =
                    settings.CheckUpdatesOnStartup,
            };
            updateBox.CheckedChanged += (s, e) =>
            {
                settings.CheckUpdatesOnStartup =
                    updateBox.Checked;
                if (saveSettings != null)
                {
                    saveSettings();
                }
            };
            page.Controls.Add(updateBox);

            // UI language. The radios live in
            // their own panel (radio grouping
            // follows the container). Picking one
            // saves immediately; the host re-texts
            // the windows in place (nothing
            // closes) and reloads the page in
            // the new language.
            var langLabel = new Label
            {
                Text = Loc.T("言語"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 84),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(langLabel);
            var langPanel = new Panel
            {
                Location = new Point(100, 78),
                Size = new Size(340, 28),
                BackColor = Color.Transparent,
            };
            string[] langKeys = { "ja", "en", "ko" };
            string[] langNames =
                { "日本語", "English", "한국어" };
            for (int i = 0; i < langKeys.Length; i++)
            {
                string key = langKeys[i];
                var opt = new AccentRadioButton
                {
                    Text = langNames[i],
                    ForeColor = Color.White,
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(i * 96, 4),
                    Checked =
                        settings.Language == key,
                };
                opt.CheckedChanged += (s, e) =>
                {
                    if (!opt.Checked) return;
                    settings.Language = key;
                    if (saveSettings != null)
                    {
                        saveSettings();
                    }
                    if (_languageChanged != null)
                    {
                        _languageChanged();
                    }
                };
                langPanel.Controls.Add(opt);
            }
            page.Controls.Add(langPanel);


            var fontLabel = new Label
            {
                Text = Loc.T("フォント"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 118),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(fontLabel);
            var navLabel = new Label
            {
                Text = Loc.T("ナビ間隔(px)"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(380, 118),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(navLabel);
            var navBox = new NumericUpDown
            {
                Location = new Point(470, 114),
                Size = new Size(70, 28),
                Minimum = 32,
                Maximum = 80,
                Value = settings.NavSpacing,
                BackColor = Color.FromArgb(32, 35, 39),
                ForeColor = Color.White,
            };
            navBox.ValueChanged += (s, e) =>
            {
                settings.NavSpacing =
                    (int)navBox.Value;
                if (saveSettings != null)
                {
                    saveSettings();
                }
                if (_windowChanged != null)
                {
                    _windowChanged();
                }
            };
            page.Controls.Add(navBox);
            var fontBox = new ComboBox
            {
                Location = new Point(100, 114),
                Size = new Size(260, 28),
                DropDownStyle =
                    ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(32, 35, 39),
                FlatStyle = FlatStyle.Flat,
                DrawMode = DrawMode.OwnerDrawFixed,
                ForeColor = Color.White,
            };
            var allFonts =
                new System.Collections.Generic
                    .List<string>();
            try
            {
                using (var fc = new System.Drawing
                    .Text.InstalledFontCollection())
                {
                    foreach (var f in fc.Families)
                    {
                        allFonts.Add(f.Name);
                    }
                }
            }
            catch { }
            Action rebuildFonts = null;
            rebuildFonts = () =>
            {
                string cur = settings.FontFamily;
                fontBox.Items.Clear();
                fontBox.Items.Add(
                    Loc.T("デフォルト"));
                var favs = (settings
                    .FavoriteFonts ?? "")
                    .Split(new[] { '|' },
                        StringSplitOptions
                            .RemoveEmptyEntries);
                foreach (var fav in favs)
                {
                    fontBox.Items.Add(
                        "★ " + fav);
                }
                foreach (var name in allFonts)
                {
                    fontBox.Items.Add(name);
                }
                fontBox.SelectedIndex = 0;
                for (int i = 1;
                    i < fontBox.Items.Count; i++)
                {
                    string item = fontBox
                        .Items[i].ToString();
                    if (item == cur ||
                        item == "★ " + cur)
                    {
                        fontBox.SelectedIndex = i;
                        break;
                    }
                }
            };
            rebuildFonts();
            int rightClicks = 0;
            fontBox.MouseDown += (s, e) =>
            {
                if (e.Button !=
                    MouseButtons.Right) return;
                rightClicks++;
                if (rightClicks < 2) return;
                rightClicks = 0;
                string name = settings
                    .FontFamily;
                if (string.IsNullOrEmpty(name))
                {
                    return;
                }
                var favs = new System
                    .Collections.Generic
                    .List<string>((settings
                        .FavoriteFonts ?? "")
                        .Split(new[] { '|' },
                            StringSplitOptions
                                .RemoveEmptyEntries));
                if (favs.Contains(name))
                {
                    favs.Remove(name);
                }
                else
                {
                    favs.Insert(0, name);
                }
                settings.FavoriteFonts =
                    string.Join("|", favs);
                if (saveSettings != null)
                {
                    saveSettings();
                }
                rebuildFonts();
            };
            fontBox.SelectedIndexChanged +=
                (s, e) =>
            {
                if (fontBox.SelectedIndex <= 0)
                {
                    settings.FontFamily = "";
                }
                else
                {
                    string item = fontBox
                        .SelectedItem.ToString();
                    settings.FontFamily =
                        item.StartsWith("★ ")
                            ? item.Substring(2)
                            : item;
                }
                if (saveSettings != null)
                {
                    saveSettings();
                }
                if (_windowChanged != null)
                {
                    _windowChanged();
                }
            };
            fontBox.DrawItem += (s, e) =>
            {
                e.DrawBackground();
                if (e.Index >= 0)
                {
                    using (var br = new SolidBrush(
                        Color.White))
                    {
                        e.Graphics.DrawString(
                            fontBox.Items[e.Index]
                                .ToString(),
                            e.Font, br, e.Bounds);
                    }
                }
            };
            var fontWrap = new Panel
            {
                Location = new Point(100, 114),
                Size = new Size(260, 28),
                BackColor = Color.FromArgb(32, 35, 39),
            };
            fontBox.Location = new Point(-2, -2);
            fontBox.Size = new Size(264, 32);
            fontWrap.Controls.Add(fontBox);
            page.Controls.Add(fontWrap);

            var heading = new Label
            {
                Text = Loc.T("フォルダー"),
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 174),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(heading);
            AddFolderRow(page,
                Loc.T("アプリのフォルダー"), appDir, 210);
            AddFolderRow(page,
                Loc.T("データフォルダー"), stateDir, 282);
            var note = new Label
            {
                Text = Loc.T(
                    "データフォルダーにはプロファイル" +
                    "（ログイン情報）と設定の保存先が" +
                    "入っています。"),
                ForeColor = Muted,
                AutoSize = false,
                Location = new Point(20, 330),
                Size = new Size(560, 36),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(note);

            var styleHeading = new Label
            {
                Text = Loc.T("設定ウィンドウ"),
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 386),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(styleHeading);
            var overlayOpt = new AccentRadioButton
            {
                Text = Loc.T("中央に固定" +
                    "（外側をクリックすると閉じる）"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 422),
                Checked =
                    settings.PrefsStyle != "window",
            };
            var windowOpt = new AccentRadioButton
            {
                Text = Loc.T("ウィンドウ（移動できる）"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 450),
                Checked =
                    settings.PrefsStyle == "window",
            };
            page.Controls.Add(overlayOpt);
            page.Controls.Add(windowOpt);
            overlayOpt.CheckedChanged += (s, e) =>
            {
                if (!overlayOpt.Checked) return;
                settings.PrefsStyle = "overlay";
                if (saveSettings != null)
                {
                    saveSettings();
                }
            };
            windowOpt.CheckedChanged += (s, e) =>
            {
                if (!windowOpt.Checked) return;
                settings.PrefsStyle = "window";
                if (saveSettings != null)
                {
                    saveSettings();
                }
            };
            var styleNote = new Label
            {
                Text = Loc.T("次に開いたときから" +
                    "適用されます。"),
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(20, 470),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(styleNote);

            // Window size presets, applied the
            // moment one is picked. The radios
            // live in their own panel: radio
            // grouping follows the container, and
            // the style radios above are direct
            // children of the page.
            var sizeLabel = new Label
            {
                Text = Loc.T("大きさ"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 498),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(sizeLabel);
            var sizePanel = new Panel
            {
                Location = new Point(76, 492),
                Size = new Size(340, 28),
                BackColor = Color.Transparent,
            };
            string[] sizeKeys =
                { "small", "medium", "large" };
            string[] sizeNames =
                { Loc.T("小"), Loc.T("中"),
                    Loc.T("大") };
            for (int i = 0; i < sizeKeys.Length; i++)
            {
                string key = sizeKeys[i];
                var opt = new AccentRadioButton
                {
                    Text = sizeNames[i],
                    ForeColor = Color.White,
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(i * 96, 4),
                    Checked =
                        settings.PrefsSize == key,
                };
                opt.CheckedChanged += (s, e) =>
                {
                    if (!opt.Checked) return;
                    settings.PrefsSize = key;
                    if (saveSettings != null)
                    {
                        saveSettings();
                    }
                    ApplySizePresetNow(key);
                };
                sizePanel.Controls.Add(opt);
            }
            page.Controls.Add(sizePanel);

            // Reset, as an ordinary section in the
            // page flow (it used to be pinned to
            // the bottom of the window in its own
            // bar): wipes the profile and every
            // setting. The host writes a flag and
            // exits; the wipe itself happens on
            // the next start, before the profile
            // is opened (its files are locked
            // while the app runs).
            var resetHeading = new Label
            {
                Text = Loc.T("リセット"),
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 538),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(resetHeading);
            var resetNote = new Label
            {
                Text = Loc.T(
                    "プロファイルと設定をすべて" +
                    "削除して初期状態に戻します。\n" +
                    "リセット前にエクスポートしておくと、" +
                    "現在の設定（Control Panel for " +
                    "Twitter の設定とログイン情報を" +
                    "含む）を丸ごと復元できます。"),
                ForeColor = Muted,
                AutoSize = false,
                Location = new Point(20, 566),
                Size = new Size(560, 54),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(resetNote);
            var exportBtn = new Button
            {
                Text = Loc.T("設定をエクスポート"),
                Width = 190,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(20, 628),
            };
            exportBtn.FlatAppearance.BorderSize = 0;
            exportBtn.Click += async (s, e) =>
                await ExportAllSettingsAsync(settings);
            page.Controls.Add(exportBtn);
            var importBtn = new Button
            {
                Text = Loc.T("設定をインポート"),
                Width = 190,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(222, 628),
            };
            importBtn.FlatAppearance.BorderSize = 0;
            importBtn.Click += async (s, e) =>
            {
                if (await ImportAllSettingsAsync(
                        settings) &&
                    saveSettings != null)
                {
                    saveSettings();
                }
                // Reflect the imported values in
                // this page's own controls.
                updateBox.Checked =
                    settings.CheckUpdatesOnStartup;
                overlayOpt.Checked =
                    settings.PrefsStyle != "window";
                windowOpt.Checked =
                    settings.PrefsStyle == "window";
                if (settings.Language != Loc.Current &&
                    _languageChanged != null)
                {
                    _languageChanged();
                }
                if (_accentChanged != null)
                {
                    _accentChanged();
                }
            };
            page.Controls.Add(importBtn);
            var resetBtn = new Button
            {
                Text = Loc.T("プロファイルと設定をリセット"),
                Width = 230,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor =
                    Color.FromArgb(244, 33, 46),
                Location = new Point(20, 670),
            };
            resetBtn.FlatAppearance.BorderSize = 0;
            resetBtn.Click += (s, e) =>
            {
                var result = MessageBox.Show(
                    this,
                    Loc.T(
                    "プロファイルと設定をすべて削除して" +
                    "初期状態に戻します。\n" +
                    "ログインし直しになります。" +
                    "twui は終了します。"),
                    Loc.T("リセット"),
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Warning);
                if (result == DialogResult.OK &&
                    resetRequested != null)
                {
                    resetRequested();
                }
            };
            page.Controls.Add(resetBtn);
            return page;
        }

        // --------------------------------------------------
        // all-settings backup (app settings + CPT)
        // --------------------------------------------------
        private async Task ExportAllSettingsAsync(
            AppSettings settings)
        {
            using (var dialog = new SaveFileDialog
            {
                Filter = Loc.T("JSON ファイル (*.json)|*.json"),
                FileName = "twui-settings-" +
                    DateTime.Now.ToString("yyyyMMdd") +
                    ".json",
                Title = Loc.T("設定をエクスポート"),
            })
            {
                if (dialog.ShowDialog(this) !=
                    DialogResult.OK)
                {
                    return;
                }
                try
                {
                    var backup =
                        new Dictionary<string, object>
                        {
                            { "app", "twui" },
                            { "kind",
                                "settings-backup" },
                            { "version", 1 },
                            { "exportedAt",
                                DateTime.Now.ToString(
                                    "yyyy-MM-ddTHH:mm:ss") },
                            { "appSettings",
                                AppSettingsToDict(
                                    settings) },
                            { "cptConfig",
                                _cpt != null
                                    ? _cpt.GetConfig()
                                    : new Dictionary<
                                        string,
                                        object>() },
                            { "cookies",
                                _exportCookies != null
                                    ? await
                                        _exportCookies()
                                    : new List<Dictionary<
                                        string,
                                        object>>() },
                        };
                    File.WriteAllText(
                        dialog.FileName,
                        PrettyJson(
                            new JavaScriptSerializer()
                                .Serialize(backup)),
                        new UTF8Encoding(false));
                    MessageBox.Show(
                        this,
                        Loc.T("設定を書き出しました。"),
                        Loc.T("エクスポート"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        this, ex.Message,
                        Loc.T("エクスポート失敗"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
        }

        // Returns true when a backup was read and
        // applied (the caller then persists the app
        // settings and refreshes the page).
        private async Task<bool>
            ImportAllSettingsAsync(
                AppSettings settings)
        {
            string text;
            using (var dialog = new OpenFileDialog
            {
                Filter = Loc.T("JSON ファイル (*.json)|*.json"),
                Title = Loc.T("設定をインポート"),
            })
            {
                if (dialog.ShowDialog(this) !=
                    DialogResult.OK)
                {
                    return false;
                }
                try
                {
                    text = File.ReadAllText(
                        dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        this, ex.Message,
                        Loc.T("インポート失敗"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return false;
                }
            }
            try
            {
                var root = new JavaScriptSerializer()
                    .Deserialize<
                        Dictionary<string, object>>(
                            text);
                object appObj;
                if (!root.TryGetValue(
                        "appSettings", out appObj) ||
                    !(appObj is
                        Dictionary<string, object>))
                {
                    MessageBox.Show(
                        this,
                        Loc.T(
                        "twui の設定バックアップでは" +
                        "ないようです。"),
                        Loc.T("インポート失敗"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return false;
                }
                ApplyAppSettingsDict(
                    settings,
                    (Dictionary<string, object>)appObj);
                object cptObj;
                if (root.TryGetValue(
                        "cptConfig", out cptObj) &&
                    cptObj is
                        Dictionary<string, object> &&
                    _cpt != null)
                {
                    _cpt.ApplyImportedConfig(
                        (Dictionary<string, object>)
                            cptObj);
                }
                // The login session, when the
                // backup carries one: the host puts
                // the cookies back and reloads the
                // page, so no re-login is needed.
                bool sessionRestored = false;
                object cookieObj;
                if (root.TryGetValue(
                        "cookies", out cookieObj) &&
                    cookieObj is object[] &&
                    _importCookies != null)
                {
                    var cookies = ((object[])cookieObj)
                        .OfType<
                            Dictionary<string, object>>()
                        .ToList();
                    if (cookies.Count > 0)
                    {
                        await _importCookies(cookies);
                        sessionRestored = true;
                    }
                }
                MessageBox.Show(
                    this,
                    sessionRestored
                        ? Loc.T(
                            "設定とログイン情報を" +
                            "読み込みました。\n" +
                            "ズームなど一部の設定は" +
                            "再起動後に反映されます。")
                        : Loc.T(
                            "設定を読み込みました。\n" +
                            "ズームなど一部の設定は" +
                            "再起動後に反映されます。"),
                    Loc.T("インポート"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this, ex.Message, Loc.T("インポート失敗"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return false;
            }
        }

        private static Dictionary<string, object>
            AppSettingsToDict(AppSettings s)
        {
            return new Dictionary<string, object>
            {
                { "checkUpdatesOnStartup",
                    s.CheckUpdatesOnStartup },
                { "zoomPercent", s.ZoomPercent },
                { "downloadMode", s.DownloadMode },
                { "downloadDir", s.DownloadDir },
                { "fileNameId", s.FileNameId },
                { "prefsStyle", s.PrefsStyle },
                { "prefsSize", s.PrefsSize },
                { "language", s.Language },
                { "fontFamily", s.FontFamily },
                { "accentColor", s.AccentColor },
                { "windowBounds", s.WindowBounds },
            };
        }

        private static void ApplyAppSettingsDict(
            AppSettings s,
            Dictionary<string, object> d)
        {
            object v;
            if (d.TryGetValue(
                    "checkUpdatesOnStartup", out v) &&
                v is bool)
            {
                s.CheckUpdatesOnStartup = (bool)v;
            }
            if (d.TryGetValue("zoomPercent", out v) &&
                (v is int || v is long ||
                    v is double))
            {
                int zoom = Convert.ToInt32(v);
                s.ZoomPercent = Math.Max(50,
                    Math.Min(200, zoom));
            }
            if (d.TryGetValue("downloadMode", out v) &&
                ((v as string) == "fixed" ||
                    (v as string) == "ask"))
            {
                s.DownloadMode = (string)v;
            }
            if (d.TryGetValue("downloadDir", out v) &&
                v is string)
            {
                s.DownloadDir = (string)v;
            }
            if (d.TryGetValue("fileNameId", out v) &&
                ((v as string) == "short" ||
                    (v as string) == "full" ||
                    (v as string) == "none"))
            {
                s.FileNameId = (string)v;
            }
            if (d.TryGetValue("prefsStyle", out v) &&
                ((v as string) == "overlay" ||
                    (v as string) == "window"))
            {
                s.PrefsStyle = (string)v;
            }
            if (d.TryGetValue("prefsSize", out v) &&
                ((v as string) == "small" ||
                    (v as string) == "medium" ||
                    (v as string) == "large"))
            {
                s.PrefsSize = (string)v;
            }
            if (d.TryGetValue("language", out v) &&
                ((v as string) == "ja" ||
                    (v as string) == "en" ||
                    (v as string) == "ko"))
            {
                s.Language = (string)v;
            }
            if (d.TryGetValue("fontFamily",
                    out v) && v is string)
            {
                s.FontFamily = (string)v;
            }
            if (d.TryGetValue("accentColor",
                    out v) &&
                (v as string) != null &&
                Theme.IsValidHex((string)v))
            {
                s.AccentColor = (string)v;
            }
            if (d.TryGetValue("windowBounds", out v) &&
                v is string)
            {
                s.WindowBounds = (string)v;
            }
        }

        private static string PrettyJson(string json)
        {
            var sb = new StringBuilder();
            int indent = 0;
            bool inString = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < json.Length)
                    {
                        sb.Append(json[++i]);
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }
                    continue;
                }
                switch (c)
                {
                    case '"':
                        inString = true;
                        sb.Append(c);
                        break;
                    case '{':
                    case '[':
                        sb.Append(c);
                        indent++;
                        sb.Append('\n');
                        sb.Append(new string(' ', indent * 2));
                        break;
                    case '}':
                    case ']':
                        indent--;
                        sb.Append('\n');
                        sb.Append(new string(' ', indent * 2));
                        sb.Append(c);
                        break;
                    case ',':
                        sb.Append(c);
                        sb.Append('\n');
                        sb.Append(new string(' ', indent * 2));
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        // Local bookmark folders: the folder
        // button on every tweet and the
        // bookmarks window, all stored on this
        // PC. Media saving keeps the
        // photos/videos viewable after the
        // original tweet is deleted.
        private Panel BuildBookmarksPage(
            AppSettings settings,
            Action saveSettings)
        {
            var page = new Panel
            {
                BackColor = Bg,
                AutoScroll = true,
            };
            var heading = new Label
            {
                Text = Loc.T("ブックマーク"),
                Font = new Font(Font,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 18),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(heading);
            var bookmarksBox = new AccentCheckBox
            {
                Text = Loc.T(
                    "ローカルブックマークを使う"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 54),
                Checked = settings.LocalBookmarks,
            };
            var bookmarkMediaBox =
                new AccentCheckBox
                {
                    Text = Loc.T(
                        "メディアも一緒に保存する"),
                    ForeColor = Color.White,
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(44, 82),
                    Checked =
                        settings.BookmarkSaveMedia,
                    Enabled =
                        settings.LocalBookmarks,
                };
            bookmarksBox.CheckedChanged +=
                (s, e) =>
                {
                    settings.LocalBookmarks =
                        bookmarksBox.Checked;
                    bookmarkMediaBox.Enabled =
                        bookmarksBox.Checked;
                    if (saveSettings != null)
                    {
                        saveSettings();
                    }
                    if (_windowChanged != null)
                    {
                        _windowChanged();
                    }
                };
            bookmarkMediaBox.CheckedChanged +=
                (s, e) =>
                {
                    settings.BookmarkSaveMedia =
                        bookmarkMediaBox.Checked;
                    if (saveSettings != null)
                    {
                        saveSettings();
                    }
                };
            page.Controls.Add(bookmarksBox);
            page.Controls.Add(bookmarkMediaBox);
            var note = new Label
            {
                Text = Loc.T(
                    "ツイートのフォルダボタンから" +
                    "フォルダ分けして保存できます。" +
                    "メディア保存を有効にすると、" +
                    "元ツイートが消えても写真・動画を" +
                    "見返せます。"),
                ForeColor = Muted,
                AutoSize = false,
                Size = new Size(540, 36),
                Location = new Point(20, 112),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(note);

            var clickHeading = new Label
            {
                Text = Loc.T("クリック時の動作"),
                Font = new Font(Font,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 164),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(clickHeading);
            // Each radio group needs its own
            // container, or WinForms treats
            // every radio on the page as one
            // group and selections cancel out.
            var clickGroup = new Panel
            {
                Location = new Point(20, 192),
                Size = new Size(400, 52),
                BackColor = Bg,
            };
            page.Controls.Add(clickGroup);
            var viewerOpt = new AccentRadioButton
            {
                Text = Loc.T("ビューアで開く"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(0, 0),
                Checked =
                    settings.BookmarkClickViewer,
            };
            var tweetOpt = new AccentRadioButton
            {
                Text = Loc.T("元ツイートを開く"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(0, 28),
                Checked =
                    !settings.BookmarkClickViewer,
            };
            clickGroup.Controls.Add(viewerOpt);
            clickGroup.Controls.Add(tweetOpt);
            viewerOpt.CheckedChanged += (s, e) =>
            {
                if (!viewerOpt.Checked) return;
                settings.BookmarkClickViewer =
                    true;
                if (saveSettings != null)
                {
                    saveSettings();
                }
            };
            tweetOpt.CheckedChanged += (s, e) =>
            {
                if (!tweetOpt.Checked) return;
                settings.BookmarkClickViewer =
                    false;
                if (saveSettings != null)
                {
                    saveSettings();
                }
            };
            var clickNote = new Label
            {
                Text = Loc.T(
                    "ブックマーク一覧でツイートを" +
                    "クリックしたときの動作です。" +
                    "メディアが無いツイートは、" +
                    "どちらでも元ツイートを開きます。"),
                ForeColor = Muted,
                AutoSize = false,
                Size = new Size(540, 36),
                Location = new Point(20, 252),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(clickNote);

            var styleHeading = new Label
            {
                Text = Loc.T(
                    "ブックマークウィンドウ"),
                Font = new Font(Font,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 308),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(styleHeading);
            var styleGroup = new Panel
            {
                Location = new Point(20, 336),
                Size = new Size(460, 52),
                BackColor = Bg,
            };
            page.Controls.Add(styleGroup);
            var overlayOpt = new AccentRadioButton
            {
                Text = Loc.T("中央に固定" +
                    "（外側をクリックすると閉じる）"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(0, 0),
                Checked = settings.BookmarkStyle !=
                    "window",
            };
            var windowOpt = new AccentRadioButton
            {
                Text = Loc.T(
                    "ウィンドウ（移動できる）"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(0, 28),
                Checked = settings.BookmarkStyle ==
                    "window",
            };
            styleGroup.Controls.Add(overlayOpt);
            styleGroup.Controls.Add(windowOpt);
            overlayOpt.CheckedChanged += (s, e) =>
            {
                if (!overlayOpt.Checked) return;
                settings.BookmarkStyle =
                    "overlay";
                if (saveSettings != null)
                {
                    saveSettings();
                }
            };
            windowOpt.CheckedChanged += (s, e) =>
            {
                if (!windowOpt.Checked) return;
                settings.BookmarkStyle = "window";
                if (saveSettings != null)
                {
                    saveSettings();
                }
            };
            var sizeLabel = new Label
            {
                Text = Loc.T("サイズ"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 400),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(sizeLabel);
            var sizeGroup = new Panel
            {
                Location = new Point(90, 398),
                Size = new Size(320, 24),
                BackColor = Bg,
            };
            page.Controls.Add(sizeGroup);
            string[] sizeKeys =
                { "small", "medium", "large" };
            string[] sizeNames =
                { Loc.T("小"), Loc.T("中"),
                    Loc.T("大") };
            for (int i = 0; i < 3; i++)
            {
                string key = sizeKeys[i];
                var opt = new AccentRadioButton
                {
                    Text = sizeNames[i],
                    ForeColor = Color.White,
                    BackColor =
                        Color.Transparent,
                    AutoSize = true,
                    Location = new Point(
                        i * 80, 0),
                    Checked =
                        settings.BookmarkSize ==
                            key,
                };
                opt.CheckedChanged += (s, e) =>
                {
                    if (!opt.Checked) return;
                    settings.BookmarkSize = key;
                    if (saveSettings != null)
                    {
                        saveSettings();
                    }
                };
                sizeGroup.Controls.Add(opt);
            }
            var styleNote = new Label
            {
                Text = Loc.T("次に開いたときから" +
                    "適用されます。中央固定のときは" +
                    "タイトルバーのボタンでも" +
                    "大きさを変えられます。"),
                ForeColor = Muted,
                AutoSize = false,
                Size = new Size(540, 36),
                Location = new Point(20, 430),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(styleNote);
            return page;
        }

        private Panel BuildDisplayPage(
            AppSettings settings, Action saveSettings,
            Action<int> zoomChanged)
        {
            // Scrolls at the small size preset,
            // where the sections no longer fit.
            var page = new Panel
            {
                BackColor = Bg,
                AutoScroll = true,
            };
            var heading = new Label
            {
                Text = Loc.T("表示"),
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 18),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(heading);
            var cap = new Label
            {
                Text = Loc.T("ズーム倍率"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 54),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(cap);

            // Editable value: type an integer and
            // commit with Enter or by leaving the
            // field; the steppers move in 10% steps
            // and the reset button returns to 100%.
            var zoomField = new Panel
            {
                Location = new Point(66, 82),
                Size = new Size(56, 30),
                BackColor = Field,
            };
            var zoomBox = new TextBox
            {
                Text = settings.ZoomPercent
                    .ToString(),
                ForeColor = Color.White,
                BackColor = Field,
                BorderStyle = BorderStyle.None,
                TextAlign =
                    HorizontalAlignment.Center,
                Font = new Font("Yu Gothic UI", 10f),
                Location = new Point(2, 6),
                Size = new Size(52, 20),
            };
            zoomField.Controls.Add(zoomBox);
            var pctLabel = new Label
            {
                Text = "%",
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(128, 89),
                BackColor = Color.Transparent,
            };
            var minusBtn = MakeStepButton("－", 20);
            var plusBtn = MakeStepButton("＋", 152);
            var resetZoomBtn = new Button
            {
                Text = Loc.T("リセット"),
                Width = 84,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(204, 82),
            };
            resetZoomBtn.FlatAppearance.BorderSize = 0;
            Action<int> commit = v =>
            {
                if (v < 50) v = 50;
                if (v > 200) v = 200;
                settings.ZoomPercent = v;
                zoomBox.Text = v.ToString();
                if (saveSettings != null)
                {
                    saveSettings();
                }
                if (zoomChanged != null)
                {
                    zoomChanged(v);
                }
            };
            Action commitFromBox = () =>
            {
                int v;
                if (int.TryParse(
                    zoomBox.Text.Trim()
                        .TrimEnd('%'), out v))
                {
                    commit(v);
                }
                else
                {
                    zoomBox.Text =
                        settings.ZoomPercent
                            .ToString();
                }
            };
            zoomBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    commitFromBox();
                }
            };
            zoomBox.Leave +=
                (s, e) => commitFromBox();
            minusBtn.Click += (s, e) =>
                commit(settings.ZoomPercent - 10);
            plusBtn.Click += (s, e) =>
                commit(settings.ZoomPercent + 10);
            resetZoomBtn.Click +=
                (s, e) => commit(100);
            page.Controls.Add(minusBtn);
            page.Controls.Add(zoomField);
            page.Controls.Add(pctLabel);
            page.Controls.Add(plusBtn);
            page.Controls.Add(resetZoomBtn);
            var note = new Label
            {
                Text = Loc.T(
                    "ページ全体の表示倍率です。" +
                    "その場で反映されます。"),
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(20, 126),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(note);

            // Accent color: preset swatches
            // (the same choices X offers for
            // its own display) plus a custom
            // picker. Applies live everywhere
            // the accent is used.
            var accentHeading = new Label
            {
                Text = Loc.T("アクセントカラー"),
                Font = new Font(Font,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 172),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(accentHeading);
            string[] presets =
            {
                "#1D9BF0", "#FFD400", "#F91880",
                "#7856FF", "#FF7A00", "#00BA7C",
            };
            _swatchChecks =
                new System.Collections.Generic
                .List<System.Collections.Generic
                .KeyValuePair<string, Label>>();
            for (int i = 0; i < presets.Length;
                i++)
            {
                string hex = presets[i];
                Color col = ColorTranslator
                    .FromHtml(hex);
                var swatch = new Panel
                {
                    Location = new Point(
                        20 + i * 40, 204),
                    Size = new Size(30, 30),
                    BackColor = col,
                    Cursor = Cursors.Hand,
                };
                using (var circle =
                    new System.Drawing
                    .Drawing2D.GraphicsPath())
                {
                    circle.AddEllipse(0, 0, 30, 30);
                    swatch.Region =
                        new Region(circle);
                }
                var check = new Label
                {
                    Text = "✓",
                    Dock = DockStyle.Fill,
                    TextAlign =
                        ContentAlignment
                            .MiddleCenter,
                    ForeColor =
                        Luminance(col) > 0.65
                            ? Color.Black
                            : Color.White,
                    BackColor =
                        Color.Transparent,
                    Cursor = Cursors.Hand,
                };
                swatch.Controls.Add(check);
                EventHandler pick = (s, e) =>
                {
                    settings.AccentColor = hex;
                    if (saveSettings != null)
                    {
                        saveSettings();
                    }
                    if (_accentChanged != null)
                    {
                        _accentChanged();
                    }
                };
                swatch.Click += pick;
                check.Click += pick;
                _swatchChecks.Add(
                    new System.Collections.Generic
                    .KeyValuePair<string, Label>(
                        hex, check));
                page.Controls.Add(swatch);
            }
            var customBtn = new Button
            {
                Text = Loc.T("カスタム..."),
                Width = 110,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(268, 204),
            };
            customBtn.FlatAppearance
                .BorderSize = 0;
            customBtn.Click += (s, e) =>
            {
                using (var dlg =
                    new ColorDialog())
                {
                    dlg.Color = Theme.Accent;
                    dlg.FullOpen = true;
                    if (dlg.ShowDialog(this) ==
                        DialogResult.OK)
                    {
                        settings.AccentColor =
                            Theme.ToHex(
                                dlg.Color);
                        if (saveSettings != null)
                        {
                            saveSettings();
                        }
                        if (_accentChanged
                            != null)
                        {
                            _accentChanged();
                        }
                    }
                }
            };
            page.Controls.Add(customBtn);

            // Image viewer: intercept image
            // clicks in the page and open them
            // in twui's own viewer (smooth
            // wheel zoom, drag to pan).
            var viewerHeading = new Label
            {
                Text = Loc.T("画像ビューア"),
                Font = new Font(Font,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 262),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(viewerHeading);
            var viewerBox = new AccentCheckBox
            {
                Text = Loc.T("画像ビューアを使う"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 290),
                Checked = settings.ImageViewer,
            };
            viewerBox.CheckedChanged += (s, e) =>
            {
                settings.ImageViewer =
                    viewerBox.Checked;
                if (saveSettings != null)
                {
                    saveSettings();
                }
                if (_windowChanged != null)
                {
                    _windowChanged();
                }
            };
            page.Controls.Add(viewerBox);
            var viewerNote = new Label
            {
                Text = Loc.T(
                    "画像をクリックしたときに" +
                    "専用ビューアで開きます。"),
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(20, 330),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(viewerNote);
            // Window behavior: always-on-top
            // and opacity, for parking the
            // timeline at the edge of the
            // screen while doing other work.
            var windowHeading = new Label
            {
                Text = Loc.T("ウィンドウ"),
                Font = new Font(Font,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 352),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(windowHeading);
            var topBox = new AccentCheckBox
            {
                Text = Loc.T("常に最前面に表示"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 380),
                Checked = settings.AlwaysOnTop,
            };
            topBox.CheckedChanged += (s, e) =>
            {
                settings.AlwaysOnTop =
                    topBox.Checked;
                if (saveSettings != null)
                {
                    saveSettings();
                }
                if (_windowChanged != null)
                {
                    _windowChanged();
                }
            };
            page.Controls.Add(topBox);
            var opacityCap = new Label
            {
                Text = Loc.T("不透明度"),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 412),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(opacityCap);
            var opacityBar = new TrackBar
            {
                Minimum = 40,
                Maximum = 100,
                TickFrequency = 10,
                TickStyle = TickStyle.None,
                Value = Math.Max(40, Math.Min(100,
                    settings.OpacityPercent)),
                Location = new Point(16, 434),
                Size = new Size(240, 28),
                BackColor = Bg,
            };
            var opacityVal = new Label
            {
                Text = opacityBar.Value + "%",
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(264, 438),
                BackColor = Color.Transparent,
            };
            opacityBar.ValueChanged += (s, e) =>
            {
                settings.OpacityPercent =
                    opacityBar.Value;
                opacityVal.Text =
                    opacityBar.Value + "%";
                if (saveSettings != null)
                {
                    saveSettings();
                }
                if (_windowChanged != null)
                {
                    _windowChanged();
                }
            };
            page.Controls.Add(opacityBar);
            page.Controls.Add(opacityVal);

            // Memory: suspend the WebView
            // while minimized.
            var memoryHeading = new Label
            {
                Text = Loc.T("メモリ"),
                Font = new Font(Font,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 478),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(memoryHeading);
            var suspendBox = new AccentCheckBox
            {
                Text = Loc.T(
                    "最小化したときに" +
                    "WebViewを休止する"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 506),
                Checked =
                    settings.SuspendOnMinimize,
            };
            suspendBox.CheckedChanged += (s, e) =>
            {
                settings.SuspendOnMinimize =
                    suspendBox.Checked;
                if (saveSettings != null)
                {
                    saveSettings();
                }
            };
            page.Controls.Add(suspendBox);
            var suspendNote = new Label
            {
                Text = Loc.T(
                    "メモリ使用量を抑えます。" +
                    "再表示すると自動で" +
                    "再開します。"),
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(20, 534),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(suspendNote);


            ApplyAccent();
            return page;
        }

        private static double Luminance(Color c)
        {
            return (0.299 * c.R + 0.587 * c.G +
                0.114 * c.B) / 255.0;
        }

        // Applies the current accent in this
        // window: the swatch marks, the
        // selected nav item's tint and the
        // title bar's gear.
        public void ApplyAccent()
        {
            if (_swatchChecks != null)
            {
                string current =
                    Theme.ToHex(Theme.Accent);
                foreach (var pair in _swatchChecks)
                {
                    pair.Value.Visible =
                        string.Equals(pair.Key,
                            current,
                            StringComparison
                                .OrdinalIgnoreCase);
                }
            }
            StyleNav(_navGeneral,
                _navGeneralLabel,
                _currentPage == 0);
            StyleNav(_navDisplay,
                _navDisplayLabel,
                _currentPage == 1);
            StyleNav(_navDownloads,
                _navDownloadsLabel,
                _currentPage == 2);
            // Page indices must match ShowPage:
            // bookmarks 3, CPT 4, about 5 (this
            // list predated the bookmarks page
            // and styled the wrong nav item).
            StyleNav(_navBookmarks,
                _navBookmarksLabel,
                _currentPage == 3);
            StyleNav(_navCpt, _navCptLabel,
                _currentPage == 4);
            StyleNav(_navAbout, _navAboutLabel,
                _currentPage == 5);
            if (_titleIcon != null)
            {
                try
                {
                    var old = _titleIcon.Image;
                    _titleIcon.Image =
                        SettingsForm.GearBitmap(
                            Theme.Accent);
                    if (old != null)
                    {
                        old.Dispose();
                    }
                }
                catch { /* icon is cosmetic */ }
            }
        }

        private Button MakeStepButton(
            string text, int x)
        {
            var btn = new Button
            {
                Text = text,
                Width = 38,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(x, 82),
            };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        private Panel BuildDownloadsPage(
            AppSettings settings, Action saveSettings)
        {
            var page = new Panel { BackColor = Bg };
            var heading = new Label
            {
                Text = Loc.T("保存先"),
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 18),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(heading);

            var fixedOpt = new AccentRadioButton
            {
                Text = Loc.T("保存先フォルダーを指定する"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 54),
                Checked =
                    settings.DownloadMode != "ask",
            };
            page.Controls.Add(fixedOpt);

            var pathLabel = new Label
            {
                Text = ShownDownloadDir(settings),
                ForeColor = Muted,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(40, 84),
                Size = new Size(460, 18),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(pathLabel);
            _dlPathLabel = pathLabel;
            _dlSettings = settings;
            var pickBtn = new Button
            {
                Text = Loc.T("変更..."),
                Width = 90,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(40, 108),
            };
            pickBtn.FlatAppearance.BorderSize = 0;
            pickBtn.Click += (s, e) =>
            {
                using (var dlg =
                    new FolderBrowserDialog())
                {
                    dlg.Description =
                        Loc.T("ダウンロードの保存先フォルダー");
                    if (!string.IsNullOrEmpty(
                        settings.DownloadDir))
                    {
                        dlg.SelectedPath =
                            settings.DownloadDir;
                    }
                    if (dlg.ShowDialog(this) ==
                        DialogResult.OK)
                    {
                        settings.DownloadDir =
                            dlg.SelectedPath;
                        pathLabel.Text =
                            ShownDownloadDir(
                                settings);
                        if (saveSettings != null)
                        {
                            saveSettings();
                        }
                    }
                }
            };
            page.Controls.Add(pickBtn);

            var askOpt = new AccentRadioButton
            {
                Text = Loc.T("毎回保存先を決める"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 158),
                Checked =
                    settings.DownloadMode == "ask",
            };
            page.Controls.Add(askOpt);

            Action syncMode = () =>
            {
                pathLabel.Enabled =
                    fixedOpt.Checked;
                pickBtn.Enabled = fixedOpt.Checked;
            };
            fixedOpt.CheckedChanged += (s, e) =>
            {
                if (!fixedOpt.Checked) return;
                settings.DownloadMode = "fixed";
                if (saveSettings != null)
                {
                    saveSettings();
                }
                syncMode();
            };
            askOpt.CheckedChanged += (s, e) =>
            {
                if (!askOpt.Checked) return;
                settings.DownloadMode = "ask";
                if (saveSettings != null)
                {
                    saveSettings();
                }
                syncMode();
            };
            syncMode();

            var nameHeading = new Label
            {
                Text = Loc.T("ファイル名"),
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 204),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(nameHeading);

            var preview = new Label
            {
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(40, 326),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(preview);
            Action syncPreview = () =>
            {
                string example;
                if (settings.FileNameId == "full")
                {
                    example = "ruka9dx_" +
                        "2129097244083417503" +
                        "_1.mp4";
                }
                else if (
                    settings.FileNameId == "none")
                {
                    example = "ruka9dx_1.mp4";
                }
                else
                {
                    example =
                        "ruka9dx_417503_1.mp4";
                }
                preview.Text = Loc.T("例: ") + example;
            };

            var shortOpt = new AccentRadioButton
            {
                Text = Loc.T("IDの末尾6桁"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 240),
                Checked =
                    settings.FileNameId != "full" &&
                    settings.FileNameId != "none",
            };
            var fullOpt = new AccentRadioButton
            {
                Text = Loc.T("ID全文"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 268),
                Checked =
                    settings.FileNameId == "full",
            };
            var noneOpt = new AccentRadioButton
            {
                Text = Loc.T("IDなし"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 296),
                Checked =
                    settings.FileNameId == "none",
            };
            page.Controls.Add(shortOpt);
            page.Controls.Add(fullOpt);
            page.Controls.Add(noneOpt);
            shortOpt.CheckedChanged += (s, e) =>
            {
                if (!shortOpt.Checked) return;
                settings.FileNameId = "short";
                if (saveSettings != null)
                {
                    saveSettings();
                }
                syncPreview();
            };
            fullOpt.CheckedChanged += (s, e) =>
            {
                if (!fullOpt.Checked) return;
                settings.FileNameId = "full";
                if (saveSettings != null)
                {
                    saveSettings();
                }
                syncPreview();
            };
            noneOpt.CheckedChanged += (s, e) =>
            {
                if (!noneOpt.Checked) return;
                settings.FileNameId = "none";
                if (saveSettings != null)
                {
                    saveSettings();
                }
                syncPreview();
            };
            _refreshDlPreview = syncPreview;
            syncPreview();

            var note = new Label
            {
                Text = Loc.T(
                    "ツイートのダウンロードボタン" +
                    "から保存されます。画像は原寸、" +
                    "動画は取得できた中で最も" +
                    "高画質のものです。"),
                ForeColor = Muted,
                AutoSize = false,
                Location = new Point(20, 362),
                Size = new Size(520, 36),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(note);
            return page;
        }

        private static string ShownDownloadDir(
            AppSettings settings)
        {
            if (!string.IsNullOrEmpty(
                settings.DownloadDir))
            {
                return settings.DownloadDir;
            }
            return System.IO.Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder
                        .UserProfile),
                "Downloads") +
                Loc.T("（既定）");
        }

        // A caption + path + Open button row; the
        // button opens the folder in Explorer.
        private void AddFolderRow(
            Panel page, string caption, string path,
            int y)
        {
            var cap = new Label
            {
                Text = caption,
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, y),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(cap);
            var pathLabel = new Label
            {
                Text = path,
                ForeColor = Muted,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(20, y + 24),
                Size = new Size(462, 20),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(pathLabel);
            var openBtn = new Button
            {
                Text = Loc.T("開く"),
                Width = 90,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(498, y + 8),
            };
            openBtn.FlatAppearance.BorderSize = 0;
            openBtn.Click += (s, e) =>
            {
                try
                {
                    Process.Start(
                        "explorer.exe",
                        "\"" + path + "\"");
                }
                catch { /* best-effort */ }
            };
            page.Controls.Add(openBtn);
        }

    }
}
