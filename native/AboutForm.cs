// Version info (About) window for twui: app version,
// credits, and the update check. This is not a CPT
// setting, so it lives outside the settings dialog
// (opened from the menu's "バージョン情報").
//
// The update button is a custom-drawn panel, not a
// WinForms Button: a focused flat Button gets a light
// rectangular frame from the OS theme (the standard
// Button chrome), which looked wrong on the dark UI.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Twui
{
    public sealed class AboutForm : Form
    {
        private static readonly Color Bg =
            Color.FromArgb(10, 10, 13);
        private static readonly Color Field =
            Color.FromArgb(30, 30, 36);
        private static readonly Color FieldHover =
            Color.FromArgb(43, 43, 51);
        private static readonly Color Accent =
            Color.FromArgb(29, 155, 240);
        private static readonly Color Muted =
            Color.FromArgb(165, 165, 175);

        [DllImport("dwmapi.dll")]
        private static extern int
            DwmSetWindowAttribute(IntPtr hwnd, int attr,
                ref int value, int size);

        // Set by the host: run an update check. Results
        // come back through SetUpdateStatus and dialogs.
        public Action CheckUpdate;
        private Label _updateStatus;

        public AboutForm()
        {
            Text = "バージョン情報";
            ClientSize = new Size(440, 322);
            StartPosition =
                FormStartPosition.CenterParent;
            BackColor = Bg;
            ForeColor = Color.White;
            Font = new Font("Yu Gothic UI", 9f);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            FormBorderStyle =
                FormBorderStyle.FixedDialog;

            int version = typeof(AboutForm).Assembly
                .GetName().Version.Build;
            var title = new Label
            {
                Text = "twui",
                Font = new Font("Yu Gothic UI", 20f,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(18, 14),
                BackColor = Color.Transparent,
            };
            Controls.Add(title);
            var ver = new Label
            {
                Text = "vbeta-" + version,
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Accent,
                AutoSize = true,
                Location = new Point(20, 58),
                BackColor = Color.Transparent,
            };
            Controls.Add(ver);
            Controls.Add(MakeLine(
                "開発: ruka9dx", 92));
            Controls.Add(MakeLine(
                "Control Panel for Twitter v4.99.7 " +
                "© insin (MIT License)", 118));
            Controls.Add(MakeLink(
                "github.com/insin/" +
                "control-panel-for-twitter",
                "https://github.com/insin/" +
                "control-panel-for-twitter", 138));
            Controls.Add(MakeLine(
                "Powered by Microsoft Edge WebView2",
                168));
            Controls.Add(MakeLink(
                "github.com/ruka9dx/twui",
                "https://github.com/ruka9dx/twui",
                188));

            var updateBtn = new PanelButton(
                "アップデートを確認");
            updateBtn.Location = new Point(20, 226);
            updateBtn.Clicked += (s, e) =>
            {
                SetUpdateStatus("確認中…");
                if (CheckUpdate != null) CheckUpdate();
            };
            Controls.Add(updateBtn);
            _updateStatus = new Label
            {
                Text = "",
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(196, 234),
                BackColor = Color.Transparent,
            };
            Controls.Add(_updateStatus);

            var closeBtn = new Button
            {
                Text = "閉じる",
                Width = 110,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor = Color.White,
                Location = new Point(310, 276),
            };
            closeBtn.FlatAppearance.BorderSize = 0;
            closeBtn.Click += (s, e) => Close();
            Controls.Add(closeBtn);
        }

        public void SetUpdateStatus(string text)
        {
            if (_updateStatus != null)
            {
                _updateStatus.Text = text;
            }
        }

        private Label MakeLine(string text, int y)
        {
            return new Label
            {
                Text = text,
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(20, y),
                BackColor = Color.Transparent,
            };
        }

        private LinkLabel MakeLink(
            string text, string url, int y)
        {
            var link = new LinkLabel
            {
                Text = text,
                AutoSize = true,
                Location = new Point(20, y),
                BackColor = Color.Transparent,
                LinkColor = Accent,
                ActiveLinkColor = Accent,
                VisitedLinkColor = Accent,
            };
            link.LinkClicked += (s, e) =>
            {
                try
                {
                    System.Diagnostics.Process.Start(url);
                }
                catch { /* best-effort */ }
            };
            return link;
        }

        protected override void OnHandleCreated(
            EventArgs e)
        {
            base.OnHandleCreated(e);
            // Dark title bar + rounded corners, the
            // same treatment as the settings dialog.
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(
                        Handle, 20, ref dark, 4) != 0)
                {
                    DwmSetWindowAttribute(
                        Handle, 19, ref dark, 4);
                }
                int round = 2;
                DwmSetWindowAttribute(
                    Handle, 33, ref round, 4);
            }
            catch { /* cosmetic only */ }
        }

        // A button drawn as a panel: fill + centered
        // label + rounded region, hover brightening.
        // No native Button chrome, so no OS focus frame.
        private sealed class PanelButton : Panel
        {
            public event EventHandler Clicked;
            private readonly Label _label;

            public PanelButton(string text)
            {
                Width = 164;
                Height = 32;
                BackColor = Field;
                Cursor = Cursors.Hand;
                _label = new Label
                {
                    Text = text,
                    ForeColor = Color.White,
                    Dock = DockStyle.Fill,
                    TextAlign =
                        ContentAlignment.MiddleCenter,
                    BackColor = Color.Transparent,
                    Cursor = Cursors.Hand,
                };
                Controls.Add(_label);
                ApplyRegion();
                SizeChanged += (s, e) => ApplyRegion();
                MouseEnter += (s, e) =>
                    BackColor = FieldHover;
                MouseLeave += (s, e) =>
                    BackColor = Field;
                _label.MouseEnter += (s, e) =>
                    BackColor = FieldHover;
                _label.MouseLeave += (s, e) =>
                    BackColor = Field;
                Click += (s, e) =>
                    Clicked?.Invoke(this, e);
                _label.Click += (s, e) =>
                    Clicked?.Invoke(this, e);
            }

            private void ApplyRegion()
            {
                if (Width <= 0 || Height <= 0) return;
                var rect = new Rectangle(
                    0, 0, Width, Height);
                using (var path = RoundedPath(
                    rect, 8, 8, 8, 8))
                {
                    var old = Region;
                    Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }

            private static GraphicsPath RoundedPath(
                Rectangle r, int tl, int tr, int br,
                int bl)
            {
                var path = new GraphicsPath();
                path.AddArc(r.X, r.Y, tl * 2, tl * 2,
                    180, 90);
                path.AddArc(r.Right - tr * 2, r.Y,
                    tr * 2, tr * 2, 270, 90);
                path.AddArc(r.Right - br * 2,
                    r.Bottom - br * 2, br * 2, br * 2,
                    0, 90);
                path.AddArc(r.X, r.Bottom - bl * 2,
                    bl * 2, bl * 2, 90, 90);
                path.CloseFigure();
                return path;
            }
        }
    }
}
