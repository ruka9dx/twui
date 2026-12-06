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
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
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
        private static readonly Color Accent =
            Color.FromArgb(29, 155, 240);
        private static readonly Color Muted =
            Color.FromArgb(165, 165, 175);

        [DllImport("dwmapi.dll")]
        private static extern int
            DwmSetWindowAttribute(IntPtr hwnd, int attr,
                ref int value, int size);

        private readonly SettingsForm _cpt;
        private readonly Panel _generalPage;
        private readonly Panel _displayPage;
        private readonly Panel _downloadsPage;
        private readonly Panel _navGeneral;
        private readonly Panel _navDisplay;
        private readonly Panel _navDownloads;
        private readonly Panel _navCpt;
        private readonly Label _navGeneralLabel;
        private readonly Label _navDisplayLabel;
        private readonly Label _navDownloadsLabel;
        private readonly Label _navCptLabel;

        public PreferencesForm(
            SettingsForm cpt, string appDir,
            string stateDir, AppSettings settings,
            Action saveSettings,
            Action<int> zoomChanged,
            Action resetRequested)
        {
            _cpt = cpt;
            Text = "環境設定";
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
                "一般", 12, out _navGeneralLabel);
            _navGeneral.Click +=
                (s, e) => ShowPage(0);
            _navGeneralLabel.Click +=
                (s, e) => ShowPage(0);
            side.Controls.Add(_navGeneral);
            _navDisplay = MakeNavItem(
                "画面", 52, out _navDisplayLabel);
            _navDisplay.Click +=
                (s, e) => ShowPage(1);
            _navDisplayLabel.Click +=
                (s, e) => ShowPage(1);
            side.Controls.Add(_navDisplay);
            _navDownloads = MakeNavItem(
                "ダウンロード", 92,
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

            ShowPage(0);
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

        private void ShowPage(int page)
        {
            _generalPage.Visible = page == 0;
            _displayPage.Visible = page == 1;
            _downloadsPage.Visible = page == 2;
            _cpt.Visible = page == 3;
            StyleNav(_navGeneral, _navGeneralLabel,
                page == 0);
            StyleNav(_navDisplay, _navDisplayLabel,
                page == 1);
            StyleNav(_navDownloads,
                _navDownloadsLabel, page == 2);
            StyleNav(_navCpt, _navCptLabel,
                page == 3);
            if (page == 3)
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

        private static void StyleNav(
            Panel panel, Label label, bool selected)
        {
            panel.BackColor = selected
                ? Field : Color.Transparent;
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
            var page = new Panel { BackColor = Bg };

            var generalHeading = new Label
            {
                Text = "全般",
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 18),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(generalHeading);
            var updateBox = new CheckBox
            {
                Text = "起動時にアップデートを確認する",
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

            var heading = new Label
            {
                Text = "フォルダー",
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 96),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(heading);
            AddFolderRow(page,
                "アプリのフォルダー", appDir, 132);
            AddFolderRow(page,
                "データフォルダー", stateDir, 204);
            var note = new Label
            {
                Text = "データフォルダーにはプロファイル" +
                    "（ログイン情報）と設定の保存先が" +
                    "入っています。",
                ForeColor = Muted,
                AutoSize = false,
                Location = new Point(20, 280),
                Size = new Size(560, 36),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(note);

            // Reset, at the very bottom in red: wipes
            // the profile and every setting. The host
            // writes a flag and exits; the wipe itself
            // happens on the next start, before the
            // profile is opened (its files are locked
            // while the app runs).
            var bottomBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                BackColor = Bg,
            };
            var resetBtn = new Button
            {
                Text = "プロファイルと設定をリセット",
                Width = 230,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Field,
                ForeColor =
                    Color.FromArgb(244, 33, 46),
                Location = new Point(20, 11),
            };
            resetBtn.FlatAppearance.BorderSize = 0;
            resetBtn.Click += (s, e) =>
            {
                var result = MessageBox.Show(
                    this,
                    "プロファイルと設定をすべて削除して" +
                    "初期状態に戻します。\n" +
                    "ログインし直しになります。" +
                    "twui は終了します。",
                    "リセット",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Warning);
                if (result == DialogResult.OK &&
                    resetRequested != null)
                {
                    resetRequested();
                }
            };
            bottomBar.Controls.Add(resetBtn);
            page.Controls.Add(bottomBar);
            return page;
        }

        private Panel BuildDisplayPage(
            AppSettings settings, Action saveSettings,
            Action<int> zoomChanged)
        {
            var page = new Panel { BackColor = Bg };
            var heading = new Label
            {
                Text = "表示",
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 18),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(heading);
            var cap = new Label
            {
                Text = "ズーム倍率",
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
                Text = "リセット",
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
                Text = "ページ全体の表示倍率です。" +
                    "その場で反映されます。",
                ForeColor = Muted,
                AutoSize = true,
                Location = new Point(20, 126),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(note);
            return page;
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
                Text = "保存先",
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 18),
                BackColor = Color.Transparent,
            };
            page.Controls.Add(heading);

            var fixedOpt = new RadioButton
            {
                Text = "保存先フォルダーを指定する",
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
            var pickBtn = new Button
            {
                Text = "変更...",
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
                        "ダウンロードの保存先フォルダー";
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

            var askOpt = new RadioButton
            {
                Text = "毎回保存先を決める",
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
                Text = "ファイル名",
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
                preview.Text = "例: " + example;
            };

            var shortOpt = new RadioButton
            {
                Text = "IDの末尾6桁",
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 240),
                Checked =
                    settings.FileNameId != "full" &&
                    settings.FileNameId != "none",
            };
            var fullOpt = new RadioButton
            {
                Text = "ID全文",
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(20, 268),
                Checked =
                    settings.FileNameId == "full",
            };
            var noneOpt = new RadioButton
            {
                Text = "IDなし",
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
            syncPreview();

            var note = new Label
            {
                Text = "ツイートのダウンロードボタン" +
                    "から保存されます。画像は原寸、" +
                    "動画は取得できた中で最も" +
                    "高画質のものです。",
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
                "（既定）";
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
                Text = "開く",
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

        protected override void OnHandleCreated(
            EventArgs e)
        {
            base.OnHandleCreated(e);
            // Dark title bar + rounded corners, the
            // same treatment as the other windows.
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
    }
}
