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
        // around its center.
        private System.Windows.Forms.Timer
            _animTimer;
        private Rectangle _animStart;
        private Rectangle _animFinal;
        private int _animT0;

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
        private readonly Panel _navGeneral;
        private readonly Panel _navDisplay;
        private readonly Panel _navDownloads;
        private readonly Panel _navCpt;
        private readonly Panel _navAbout;
        private readonly Label _navGeneralLabel;
        private readonly Label _navDisplayLabel;
        private readonly Label _navDownloadsLabel;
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
            Action accentChanged)
        {
            _cpt = cpt;
            _about = about;
            _exportCookies = exportCookies;
            _importCookies = importCookies;
            _languageChanged = languageChanged;
            _accentChanged = accentChanged;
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
            _navCpt = MakeNavItem(
                "Control Panel for Twitter", 132,
                out _navCptLabel);
            _navCpt.Click +=
                (s, e) => ShowPage(3);
            _navCptLabel.Click +=
                (s, e) => ShowPage(3);
            side.Controls.Add(_navCpt);
            _navAbout = MakeNavItem(
                Loc.T("バージョン情報"), 172,
                out _navAboutLabel);
            _navAbout.Click +=
                (s, e) => ShowPage(4);
            _navAboutLabel.Click +=
                (s, e) => ShowPage(4);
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
                Height = 38,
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
                Dock = DockStyle.Right,
                Width = 46,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = Color.White,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            _titleClose.FlatAppearance.BorderSize = 0;
            _titleClose.FlatAppearance
                .MouseOverBackColor =
                    Color.FromArgb(232, 17, 35);
            _titleClose.Click += (s, e) => Hide();
            _titleBar.Controls.Add(_titleClose);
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

        private void ApplyRoundRegion()
        {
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
            using (var path = RoundPath(
                new Rectangle(0, 0,
                    Width, Height),
                _cornerRadius))
            {
                Region = new Region(path);
            }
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
            SetComposited(true);
            _animFinal = new Rectangle(
                hostBounds.Left + Math.Max(0,
                    (hostBounds.Width - Width) / 2),
                hostBounds.Top + Math.Max(0,
                    (hostBounds.Height - Height) / 2),
                Width, Height);
            double s = 0.94;
            _animStart = new Rectangle(
                _animFinal.Left + (int)(
                    _animFinal.Width *
                    (1 - s) / 2),
                _animFinal.Top + (int)(
                    _animFinal.Height *
                    (1 - s) / 2),
                (int)(_animFinal.Width * s),
                (int)(_animFinal.Height * s));
            Bounds = _animStart;
            Show(owner);
            Activate();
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

        private void AnimTick(object sender,
            EventArgs e)
        {
            double t = Math.Min(1.0,
                (Environment.TickCount - _animT0) /
                    160.0);
            double ease = 1 - Math.Pow(1 - t, 3);
            Bounds = new Rectangle(
                Lerp(_animStart.Left,
                    _animFinal.Left, ease),
                Lerp(_animStart.Top,
                    _animFinal.Top, ease),
                Lerp(_animStart.Width,
                    _animFinal.Width, ease),
                Lerp(_animStart.Height,
                    _animFinal.Height, ease));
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
            return panel;
        }

        private int _currentPage;

        private void ShowPage(int page)
        {
            _currentPage = page;
            _generalPage.Visible = page == 0;
            _displayPage.Visible = page == 1;
            _downloadsPage.Visible = page == 2;
            _cpt.Visible = page == 3;
            _about.Visible = page == 4;
            StyleNav(_navGeneral, _navGeneralLabel,
                page == 0);
            StyleNav(_navDisplay, _navDisplayLabel,
                page == 1);
            StyleNav(_navDownloads,
                _navDownloadsLabel, page == 2);
            StyleNav(_navCpt, _navCptLabel,
                page == 3);
            StyleNav(_navAbout, _navAboutLabel,
                page == 4);
            if (page == 4)
            {
                _about.BringToFront();
            }
            else if (page == 3)
            {
                _cpt.BringToFront();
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
            label.Font = new Font(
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

            var heading = new Label
            {
                Text = Loc.T("フォルダー"),
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 134),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(heading);
            AddFolderRow(page,
                Loc.T("アプリのフォルダー"), appDir, 170);
            AddFolderRow(page,
                Loc.T("データフォルダー"), stateDir, 242);
            var note = new Label
            {
                Text = Loc.T(
                    "データフォルダーにはプロファイル" +
                    "（ログイン情報）と設定の保存先が" +
                    "入っています。"),
                ForeColor = Muted,
                AutoSize = false,
                Location = new Point(20, 318),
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
                Location = new Point(20, 374),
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
                Location = new Point(20, 410),
                Checked =
                    settings.PrefsStyle != "window",
            };
            var windowOpt = new AccentRadioButton
            {
                Text = Loc.T("ウィンドウ（移動できる）"),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 438),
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

        private Panel BuildDisplayPage(
            AppSettings settings, Action saveSettings,
            Action<int> zoomChanged)
        {
            var page = new Panel { BackColor = Bg };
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
                var circle =
                    new System.Drawing
                    .Drawing2D.GraphicsPath();
                circle.AddEllipse(0, 0, 30, 30);
                swatch.Region =
                    new Region(circle);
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
            StyleNav(_navCpt, _navCptLabel,
                _currentPage == 3);
            StyleNav(_navAbout, _navAboutLabel,
                _currentPage == 4);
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
