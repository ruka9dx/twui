// twui setup — a modern single-window installer for
// twui, drawn in the app's own dark style (replaces
// the classic NSIS wizard).
//
// - Per-user install (no admin rights); the install
//   folder defaults to %LOCALAPPDATA%\Programs\twui
//   and can be changed with the Browse button.
// - Options: desktop shortcut, startup registration,
//   launch after install. Start Menu shortcuts and
//   the Add/Remove Programs entry are always made.
// - After a successful install (and outside the
//   updater flow, where the installer sits in %TEMP%),
//   a popup offers to delete the installer file
//   itself; the default is to keep it.
// - The installer copies itself to uninstall.exe in
//   the install folder; run as uninstall.exe (or
//   with --uninstall) it acts as the uninstaller.
//   The app profile in %LOCALAPPDATA%\twui (login
//   session and CPT config) is kept on uninstall.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TwuiSetup
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool uninstall =
                Array.IndexOf(args, "--uninstall") >= 0 ||
                Path.GetFileName(
                    Application.ExecutablePath)
                    .Equals("uninstall.exe",
                        StringComparison
                            .OrdinalIgnoreCase);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(
                false);
            Application.Run(new SetupForm(uninstall));
        }
    }

    internal static class Ui
    {
        public static readonly Color Bg =
            Color.FromArgb(10, 10, 13);
        public static readonly Color Card =
            Color.FromArgb(20, 20, 25);
        public static readonly Color Field =
            Color.FromArgb(30, 30, 36);
        public static readonly Color FieldHover =
            Color.FromArgb(43, 43, 51);
        public static readonly Color Accent =
            Color.FromArgb(29, 155, 240);
        public static readonly Color AccentHover =
            Color.FromArgb(55, 170, 245);
        public static readonly Color Muted =
            Color.FromArgb(165, 165, 175);

        [DllImport("dwmapi.dll")]
        private static extern int
            DwmSetWindowAttribute(IntPtr hwnd, int attr,
                ref int value, int size);

        public static void DarkTitleBar(Form form)
        {
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(
                        form.Handle, 20, ref dark, 4) != 0)
                {
                    DwmSetWindowAttribute(
                        form.Handle, 19, ref dark, 4);
                }
                int round = 2;
                DwmSetWindowAttribute(
                    form.Handle, 33, ref round, 4);
            }
            catch { /* cosmetic only */ }
        }

        public static void ApplyRegion(
            Control c, int radius)
        {
            if (c.Width <= 0 || c.Height <= 0) return;
            var rect = new Rectangle(
                0, 0, c.Width, c.Height);
            using (var path = RoundedPath(rect, radius))
            {
                var old = c.Region;
                c.Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        public static GraphicsPath RoundedPath(
            Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d,
                270, 90);
            path.AddArc(r.Right - d, r.Bottom - d,
                d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d,
                90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // A button drawn as a panel (no native Button
    // chrome / OS focus frame), accent or field
    // colored, with a centered label.
    internal sealed class PanelButton : Panel
    {
        public event EventHandler Clicked;
        private readonly Label _label;
        private readonly bool _accent;
        private bool _enabled = true;

        public PanelButton(string text, bool accent)
        {
            _accent = accent;
            BackColor = accent ? Ui.Accent : Ui.Field;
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
                Font = new Font("Yu Gothic UI",
                    10.5f, FontStyle.Bold),
            };
            Controls.Add(_label);
            Ui.ApplyRegion(this, 8);
            SizeChanged += (s, e) =>
                Ui.ApplyRegion(this, 8);
            MouseEnter += (s, e) => Hover(true);
            MouseLeave += (s, e) => Hover(false);
            _label.MouseEnter += (s, e) => Hover(true);
            _label.MouseLeave += (s, e) => Hover(false);
            Click += (s, e) =>
            {
                if (_enabled) Clicked?.Invoke(this, e);
            };
            _label.Click += (s, e) =>
            {
                if (_enabled) Clicked?.Invoke(this, e);
            };
        }

        public new string Text
        {
            get { return _label.Text; }
            set { _label.Text = value; }
        }

        public new bool Enabled
        {
            get { return _enabled; }
            set
            {
                _enabled = value;
                BackColor = value
                    ? (_accent ? Ui.Accent : Ui.Field)
                    : Ui.Field;
                _label.ForeColor = value
                    ? Color.White
                    : Ui.Muted;
            }
        }

        private void Hover(bool on)
        {
            if (!_enabled) return;
            BackColor = _accent
                ? (on ? Ui.AccentHover : Ui.Accent)
                : (on ? Ui.FieldHover : Ui.Field);
        }
    }

    // Post-install popup: delete the installer file?
    // The safe choice (keep) is the default: it is
    // the accented button, and Enter/Escape also
    // resolve to keeping the file.
    internal sealed class DeleteInstallerForm : Form
    {
        public bool DeleteChosen;

        public DeleteInstallerForm(string fileName)
        {
            Text = "インストール完了";
            ClientSize = new Size(430, 196);
            StartPosition =
                FormStartPosition.CenterParent;
            BackColor = Ui.Bg;
            ForeColor = Color.White;
            Font = new Font("Yu Gothic UI", 9f);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            FormBorderStyle =
                FormBorderStyle.FixedDialog;
            KeyPreview = true;

            var msg = new Label
            {
                Text = "インストールが完了しました。\n" +
                    "インストーラーを削除しますか？",
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(20, 18),
                BackColor = Color.Transparent,
            };
            Controls.Add(msg);
            var name = new Label
            {
                Text = fileName,
                ForeColor = Ui.Muted,
                AutoSize = true,
                Location = new Point(20, 66),
                BackColor = Color.Transparent,
            };
            Controls.Add(name);

            var deleteBtn = new PanelButton(
                "削除する", false);
            deleteBtn.Location = new Point(20, 128);
            deleteBtn.Size = new Size(150, 40);
            deleteBtn.Clicked += (s, e) =>
            {
                DeleteChosen = true;
                Close();
            };
            Controls.Add(deleteBtn);
            var keepBtn = new PanelButton(
                "残す", true);
            keepBtn.Location = new Point(260, 128);
            keepBtn.Size = new Size(150, 40);
            keepBtn.Clicked += (s, e) => Close();
            Controls.Add(keepBtn);

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter ||
                    e.KeyCode == Keys.Escape)
                {
                    Close();
                }
            };
        }

        protected override void OnHandleCreated(
            EventArgs e)
        {
            base.OnHandleCreated(e);
            Ui.DarkTitleBar(this);
        }
    }

    public sealed class SetupForm : Form
    {
        private readonly bool _uninstall;
        private string _installDir;
        private readonly string _defaultDir;
        private CheckBox _desktopBox;
        private CheckBox _startupBox;
        private CheckBox _launchBox;
        private Panel _optionsCard;
        private Label _dirLabel;
        private Panel _pathWrap;
        private TextBox _pathBox;
        private PanelButton _browseButton;
        private Label _status;
        private Panel _progressFill;
        private PanelButton _mainButton;
        private bool _busy;
        private bool _done;
        private bool _deleteInstallerOnExit;

        public SetupForm(bool uninstall)
        {
            _uninstall = uninstall;
            _defaultDir = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder
                        .LocalApplicationData),
                "Programs", "twui");
            // The uninstaller lives in the install
            // folder, so that folder is its own
            // location; the installer uses the
            // default (changeable via Browse).
            _installDir = uninstall
                ? Path.GetDirectoryName(
                    Application.ExecutablePath)
                : _defaultDir;
            int version = typeof(SetupForm).Assembly
                .GetName().Version.Build;

            Text = uninstall
                ? "twui アンインストール"
                : "twui vbeta-" + version + " セットアップ";
            ClientSize = new Size(560, 436);
            StartPosition =
                FormStartPosition.CenterScreen;
            BackColor = Ui.Bg;
            ForeColor = Color.White;
            Font = new Font("Yu Gothic UI", 9f);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = true;
            FormBorderStyle =
                FormBorderStyle.FixedDialog;

            var icon = new PictureBox
            {
                Size = new Size(64, 64),
                Location = new Point(24, 22),
                SizeMode =
                    PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
            };
            try
            {
                using (var s = Assembly
                    .GetExecutingAssembly()
                    .GetManifestResourceStream(
                        "twui-icon.png"))
                {
                    if (s != null)
                    {
                        icon.Image = Image.FromStream(s);
                    }
                }
            }
            catch { /* icon is cosmetic */ }
            Controls.Add(icon);

            var title = new Label
            {
                Text = "twui",
                Font = new Font("Yu Gothic UI", 20f,
                    FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(102, 22),
                BackColor = Color.Transparent,
            };
            Controls.Add(title);
            var sub = new Label
            {
                Text = uninstall
                    ? "twui をこの PC から削除します"
                    : "vbeta-" + version +
                      " — ブラウザなしで X を見る、" +
                      "軽量クライアント",
                ForeColor = Ui.Muted,
                AutoSize = true,
                Location = new Point(104, 62),
                BackColor = Color.Transparent,
            };
            Controls.Add(sub);

            _optionsCard = new Panel
            {
                BackColor = Ui.Card,
                Location = new Point(24, 112),
                Size = new Size(512, 118),
            };
            Ui.ApplyRegion(_optionsCard, 10);
            _optionsCard.SizeChanged +=
                (s, e) => Ui.ApplyRegion(_optionsCard, 10);
            _desktopBox = MakeCheck(
                "デスクトップにショートカットを作成",
                16, true);
            _startupBox = MakeCheck(
                "スタートアップに登録" +
                "（Windows 起動時に自動起動）",
                50, false);
            _launchBox = MakeCheck(
                "インストール後に twui を起動する",
                84, true);
            _optionsCard.Controls.Add(_desktopBox);
            _optionsCard.Controls.Add(_startupBox);
            _optionsCard.Controls.Add(_launchBox);
            Controls.Add(_optionsCard);

            // --- install folder row (install mode) ---
            _dirLabel = new Label
            {
                Text = "インストール先",
                ForeColor = Ui.Muted,
                AutoSize = true,
                Location = new Point(24, 246),
                BackColor = Color.Transparent,
            };
            Controls.Add(_dirLabel);
            _pathBox = new TextBox
            {
                Text = _installDir,
                BackColor = Ui.Field,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.None,
            };
            _pathWrap = new Panel
            {
                BackColor = Ui.Field,
                Location = new Point(24, 266),
                Size = new Size(392, 28),
            };
            Ui.ApplyRegion(_pathWrap, 6);
            _pathWrap.SizeChanged +=
                (s, e) => Ui.ApplyRegion(_pathWrap, 6);
            _pathBox.Location = new Point(8, 7);
            _pathBox.Width = 376;
            _pathWrap.Controls.Add(_pathBox);
            Controls.Add(_pathWrap);
            _browseButton = new PanelButton(
                "参照...", false);
            _browseButton.Location =
                new Point(424, 264);
            _browseButton.Size = new Size(112, 32);
            _browseButton.Clicked += OnBrowse;
            Controls.Add(_browseButton);

            var note = new Label
            {
                Text = "アプリ本体とショートカットを" +
                    "削除します。設定とログイン情報" +
                    "（%LOCALAPPDATA%\\twui）は残ります。",
                ForeColor = Ui.Muted,
                AutoSize = true,
                Location = new Point(24, 130),
                BackColor = Color.Transparent,
                Visible = uninstall,
            };
            Controls.Add(note);

            _status = new Label
            {
                Text = "",
                ForeColor = Ui.Muted,
                AutoSize = true,
                Location = new Point(24,
                    uninstall ? 196 : 312),
                BackColor = Color.Transparent,
            };
            Controls.Add(_status);

            var track = new Panel
            {
                BackColor = Ui.Field,
                Location = new Point(24,
                    uninstall ? 222 : 336),
                Size = new Size(512, 6),
            };
            Ui.ApplyRegion(track, 3);
            track.SizeChanged +=
                (s, e) => Ui.ApplyRegion(track, 3);
            _progressFill = new Panel
            {
                BackColor = Ui.Accent,
                Location = new Point(0, 0),
                Size = new Size(0, 6),
            };
            track.Controls.Add(_progressFill);
            Controls.Add(track);

            _mainButton = new PanelButton(
                uninstall ? "アンインストール" : "インストール",
                true);
            _mainButton.Location = new Point(24,
                uninstall ? 256 : 360);
            _mainButton.Size = new Size(512, 44);
            _mainButton.Clicked += OnMainButton;
            Controls.Add(_mainButton);

            if (uninstall)
            {
                _optionsCard.Visible = false;
                _dirLabel.Visible = false;
                _pathWrap.Visible = false;
                _browseButton.Visible = false;
                ClientSize = new Size(560, 330);
            }
        }

        private CheckBox MakeCheck(
            string text, int y, bool checkd)
        {
            return new CheckBox
            {
                Text = text,
                Checked = checkd,
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(16, y),
            };
        }

        private void OnBrowse(object sender, EventArgs e)
        {
            var initial =
                Directory.Exists(_installDir)
                    ? _installDir
                    : _defaultDir;
            // Modern Explorer-style dialog
            // (IFileOpenDialog with FOS_PICKFOLDERS);
            // "" means the user cancelled, null means
            // the dialog was unavailable and the
            // classic tree dialog takes over.
            string picked = ModernFolderPicker.Pick(
                this,
                "twui のインストール先フォルダーを" +
                "選択してください",
                initial);
            if (picked == null)
            {
                using (var dlg =
                    new FolderBrowserDialog())
                {
                    dlg.Description =
                        "twui のインストール先" +
                        "フォルダーを選択してください";
                    dlg.SelectedPath = initial;
                    dlg.ShowNewFolderButton = true;
                    if (dlg.ShowDialog(this) ==
                        DialogResult.OK)
                    {
                        picked = dlg.SelectedPath;
                    }
                    else
                    {
                        picked = "";
                    }
                }
            }
            if (!string.IsNullOrEmpty(picked))
            {
                _installDir = picked;
                _pathBox.Text = picked;
            }
        }

        protected override void OnHandleCreated(
            EventArgs e)
        {
            base.OnHandleCreated(e);
            Ui.DarkTitleBar(this);
        }

        protected override void OnFormClosed(
            FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (_deleteInstallerOnExit)
            {
                // A running exe cannot delete itself;
                // a detached command retries the delete
                // once this process is gone.
                try
                {
                    var path =
                        Application.ExecutablePath;
                    var cmd = "/C ping -n 4 " +
                        "127.0.0.1 > nul & del /F /Q \"" +
                        path + "\"";
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = cmd,
                        CreateNoWindow = true,
                        WindowStyle =
                            ProcessWindowStyle.Hidden,
                    });
                }
                catch { /* best-effort */ }
            }
        }

        // --------------------------------------------------
        // install / uninstall
        // --------------------------------------------------
        private async void OnMainButton(
            object sender, EventArgs e)
        {
            if (_done)
            {
                Close();
                return;
            }
            if (_busy) return;
            _busy = true;
            _mainButton.Enabled = false;
            if (_optionsCard != null)
            {
                _optionsCard.Enabled = false;
            }
            if (_browseButton != null)
            {
                _browseButton.Enabled = false;
            }
            if (_pathBox != null)
            {
                _pathBox.Enabled = false;
            }
            try
            {
                if (!_uninstall)
                {
                    var typed = (_pathBox.Text ?? "")
                        .Trim();
                    _installDir = typed.Length > 0
                        ? typed
                        : _defaultDir;
                }
                if (_uninstall)
                {
                    await Task.Run(
                        () => DoUninstall());
                }
                else
                {
                    await Task.Run(() => DoInstall());
                }
                SetProgress(100);
                if (!_uninstall &&
                    ShouldOfferInstallerDelete())
                {
                    using (var prompt =
                        new DeleteInstallerForm(
                            Path.GetFileName(
                                Application
                                    .ExecutablePath)))
                    {
                        prompt.ShowDialog(this);
                        _deleteInstallerOnExit =
                            prompt.DeleteChosen;
                    }
                }
                if (!_uninstall &&
                    _launchBox.Checked)
                {
                    SetStatus("完了。twui を起動します…");
                    try
                    {
                        Process.Start(Path.Combine(
                            _installDir, "twui.exe"));
                    }
                    catch { /* best-effort */ }
                    await Task.Delay(600);
                    Close();
                    return;
                }
                SetStatus(_uninstall
                    ? "アンインストールが完了しました。"
                    : "インストールが完了しました。");
                _done = true;
                _mainButton.Text = "完了";
                _mainButton.Enabled = true;
            }
            catch (Exception ex)
            {
                SetStatus("エラー: " + ex.Message);
                _done = true;
                _mainButton.Text = "閉じる";
                _mainButton.Enabled = true;
            }
            finally
            {
                _busy = false;
            }
        }

        // The delete offer only makes sense for a
        // downloaded installer: in the updater flow
        // the file sits in %TEMP% and is cleaned up
        // by the OS anyway.
        private bool ShouldOfferInstallerDelete()
        {
            var path = Application.ExecutablePath;
            var temp = Path.GetTempPath();
            if (path.StartsWith(temp,
                    StringComparison
                        .OrdinalIgnoreCase))
            {
                return false;
            }
            return !Path.GetFileName(path).Equals(
                "uninstall.exe",
                StringComparison.OrdinalIgnoreCase);
        }

        private void DoInstall()
        {
            SetStatus("起動中の twui を終了しています…");
            CloseTwui();
            SetProgress(10);

            SetStatus("ファイルをコピーしています…");
            ExtractPayload(_installDir);
            SetProgress(70);

            // The uninstaller is this same program
            // under the name uninstall.exe.
            File.Copy(
                Application.ExecutablePath,
                Path.Combine(_installDir,
                    "uninstall.exe"),
                true);
            SetProgress(78);

            SetStatus("ショートカットを作成しています…");
            var exe = Path.Combine(
                _installDir, "twui.exe");
            var startMenu = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder
                        .StartMenu),
                "Programs", "twui");
            Directory.CreateDirectory(startMenu);
            MakeShortcut(
                Path.Combine(startMenu, "twui.lnk"),
                exe, _installDir);
            MakeShortcut(
                Path.Combine(startMenu,
                    "アンインストール.lnk"),
                Path.Combine(_installDir,
                    "uninstall.exe"),
                _installDir);
            var desktopLink = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.Desktop),
                "twui.lnk");
            if (_desktopBox.Checked)
            {
                MakeShortcut(desktopLink, exe,
                    _installDir);
            }
            else if (File.Exists(desktopLink))
            {
                File.Delete(desktopLink);
            }
            SetProgress(88);

            SetStatus("登録情報を書き込んでいます…");
            using (var key = Registry.CurrentUser
                .CreateSubKey(
                    "Software\\Microsoft\\Windows\\" +
                    "CurrentVersion\\Uninstall\\twui"))
            {
                int version = typeof(SetupForm)
                    .Assembly.GetName()
                    .Version.Build;
                key.SetValue("DisplayName", "twui");
                key.SetValue("DisplayVersion",
                    "vbeta-" + version);
                key.SetValue("Publisher", "ruka9dx");
                key.SetValue("InstallLocation",
                    _installDir);
                key.SetValue("DisplayIcon", exe);
                key.SetValue("UninstallString",
                    "\"" + Path.Combine(_installDir,
                        "uninstall.exe") + "\"");
                key.SetValue("NoModify", 1,
                    RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1,
                    RegistryValueKind.DWord);
            }
            using (var key = Registry.CurrentUser
                .CreateSubKey("Software\\twui"))
            {
                key.SetValue("InstallDir", _installDir);
            }
            using (var run = Registry.CurrentUser
                .OpenSubKey(
                    "Software\\Microsoft\\Windows\\" +
                    "CurrentVersion\\Run", true))
            {
                if (run != null)
                {
                    if (_startupBox.Checked)
                    {
                        run.SetValue("twui",
                            "\"" + exe + "\"");
                    }
                    else
                    {
                        run.DeleteValue("twui", false);
                    }
                }
            }
            SetProgress(96);
        }

        private void DoUninstall()
        {
            // Safety: only ever run against a folder
            // that actually holds an installed twui.
            if (!File.Exists(Path.Combine(
                    _installDir, "twui.exe")))
            {
                throw new InvalidOperationException(
                    "twui のインストールフォルダーが" +
                    "見つかりません");
            }
            SetStatus("起動中の twui を終了しています…");
            CloseTwui();
            SetProgress(20);

            SetStatus("ショートカットを削除しています…");
            var startMenu = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder
                        .StartMenu),
                "Programs", "twui");
            TryDeleteDir(startMenu);
            var desktopLink = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.Desktop),
                "twui.lnk");
            TryDeleteFile(desktopLink);
            SetProgress(45);

            SetStatus("登録情報を削除しています…");
            Registry.CurrentUser.DeleteSubKeyTree(
                "Software\\Microsoft\\Windows\\" +
                "CurrentVersion\\Uninstall\\twui",
                false);
            Registry.CurrentUser.DeleteSubKeyTree(
                "Software\\twui", false);
            using (var run = Registry.CurrentUser
                .OpenSubKey(
                    "Software\\Microsoft\\Windows\\" +
                    "CurrentVersion\\Run", true))
            {
                if (run != null)
                {
                    run.DeleteValue("twui", false);
                }
            }
            SetProgress(65);

            SetStatus("ファイルを削除しています…");
            // Everything except this running
            // uninstaller; the folder itself and
            // uninstall.exe are removed by a deferred
            // command after this process exits.
            foreach (var file in Directory.GetFiles(
                _installDir, "*",
                SearchOption.AllDirectories))
            {
                if (file.Equals(
                        Application.ExecutablePath,
                        StringComparison
                            .OrdinalIgnoreCase))
                {
                    continue;
                }
                TryDeleteFile(file);
            }
            SetProgress(85);
            ScheduleSelfDelete();
        }

        private void ScheduleSelfDelete()
        {
            try
            {
                var cmd = "/C ping -n 4 127.0.0.1 " +
                    "> nul & rmdir /S /Q \"" +
                    _installDir + "\"";
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmd,
                    CreateNoWindow = true,
                    WindowStyle =
                        ProcessWindowStyle.Hidden,
                });
            }
            catch { /* folder may remain; harmless */ }
        }

        private static void CloseTwui()
        {
            foreach (var p in
                Process.GetProcessesByName("twui"))
            {
                try
                {
                    p.CloseMainWindow();
                }
                catch { /* ignore */ }
            }
            System.Threading.Thread.Sleep(700);
            foreach (var p in
                Process.GetProcessesByName("twui"))
            {
                try
                {
                    p.Kill();
                }
                catch { /* ignore */ }
            }
            System.Threading.Thread.Sleep(300);
        }

        private void ExtractPayload(string dest)
        {
            Directory.CreateDirectory(dest);
            using (var s = Assembly
                .GetExecutingAssembly()
                .GetManifestResourceStream(
                    "payload.zip"))
            {
                if (s == null)
                {
                    throw new InvalidOperationException(
                        "payload が見つかりません");
                }
                using (var zip = new ZipArchive(
                    s, ZipArchiveMode.Read))
                {
                    foreach (var entry in zip.Entries)
                    {
                        var target = Path.GetFullPath(
                            Path.Combine(dest,
                                entry.FullName));
                        if (!target.StartsWith(
                                Path.GetFullPath(dest),
                                StringComparison
                                    .OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        if (entry.FullName.EndsWith(
                                "/"))
                        {
                            Directory.CreateDirectory(
                                target);
                            continue;
                        }
                        Directory.CreateDirectory(
                            Path.GetDirectoryName(
                                target));
                        entry.ExtractToFile(
                            target, true);
                    }
                }
            }
        }

        private static void MakeShortcut(
            string linkPath, string target,
            string workDir)
        {
            var shellType = Type.GetTypeFromProgID(
                "WScript.Shell");
            dynamic shell = Activator.CreateInstance(
                shellType);
            dynamic link = shell.CreateShortcut(
                linkPath);
            link.TargetPath = target;
            link.WorkingDirectory = workDir;
            link.Save();
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch { /* best-effort */ }
        }

        private static void TryDeleteDir(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch { /* best-effort */ }
        }

        // --------------------------------------------------
        // UI helpers (called from worker threads too)
        // --------------------------------------------------
        private void SetStatus(string text)
        {
            if (InvokeRequired)
            {
                BeginInvoke((Action)(() =>
                    SetStatus(text)));
                return;
            }
            _status.Text = text;
        }

        private void SetProgress(int pct)
        {
            if (InvokeRequired)
            {
                BeginInvoke((Action)(() =>
                    SetProgress(pct)));
                return;
            }
            _progressFill.Width =
                (int)(512.0 * pct / 100.0);
        }
    }

    // The modern Explorer-style folder picker: the
    // Common Item Dialog (IFileOpenDialog) with
    // FOS_PICKFOLDERS — navigation pane, address bar
    // and search, unlike the classic tree dialog.
    // Returns the chosen path, "" on cancel, or null
    // when the dialog could not be created at all.
    internal static class ModernFolderPicker
    {
        private const uint FOS_PICKFOLDERS = 0x20;
        private const uint FOS_FORCEFILESYSTEM = 0x40;
        private const uint FOS_NOCHANGEDIR = 0x8;
        private const uint SIGDN_FILESYSPATH =
            0x80058000;

        [ComImport]
        [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialog
        {
        }

        [ComImport]
        [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
        [InterfaceType(
            ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            // IModalWindow
            [PreserveSig]
            int Show(IntPtr parent);
            // IFileDialog (vtable order matters)
            [PreserveSig]
            int SetFileTypes(uint cFileTypes,
                IntPtr rgFilterSpec);
            [PreserveSig]
            int SetFileTypeIndex(uint iFileType);
            [PreserveSig]
            int GetFileTypeIndex(out uint piFileType);
            [PreserveSig]
            int Advise(IntPtr pfde, out uint pdwCookie);
            [PreserveSig]
            int Unadvise(uint dwCookie);
            [PreserveSig]
            int SetOptions(uint fos);
            [PreserveSig]
            int GetOptions(out uint pfos);
            [PreserveSig]
            int SetDefaultFolder(IShellItem psi);
            [PreserveSig]
            int SetFolder(IShellItem psi);
            [PreserveSig]
            int GetFolder(out IShellItem ppsi);
            [PreserveSig]
            int GetCurrentSelection(
                out IShellItem ppsi);
            [PreserveSig]
            int SetFileName(
                [MarshalAs(UnmanagedType.LPWStr)]
                string pszName);
            [PreserveSig]
            int GetFileName(
                [MarshalAs(UnmanagedType.LPWStr)]
                out string pszName);
            [PreserveSig]
            int SetTitle(
                [MarshalAs(UnmanagedType.LPWStr)]
                string pszTitle);
            [PreserveSig]
            int SetOkButtonLabel(
                [MarshalAs(UnmanagedType.LPWStr)]
                string pszText);
            [PreserveSig]
            int SetFileNameLabel(
                [MarshalAs(UnmanagedType.LPWStr)]
                string pszLabel);
            [PreserveSig]
            int GetResult(out IShellItem ppsi);
            [PreserveSig]
            int AddPlace(IShellItem psi, int fdap);
            [PreserveSig]
            int SetDefaultExtension(
                [MarshalAs(UnmanagedType.LPWStr)]
                string pszDefaultExtension);
            [PreserveSig]
            int Close(int hr);
            [PreserveSig]
            int SetClientGuid(ref Guid guid);
            [PreserveSig]
            int ClearClientData();
            [PreserveSig]
            int SetFilter(IntPtr pFilter);
            // IFileOpenDialog
            [PreserveSig]
            int GetResults(out IntPtr ppenum);
            [PreserveSig]
            int GetSelectedItems(out IntPtr ppsai);
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(
            ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig]
            int BindToHandler(IntPtr pbc, ref Guid bhid,
                ref Guid riid, out IntPtr ppv);
            [PreserveSig]
            int GetParent(out IShellItem ppsi);
            [PreserveSig]
            int GetDisplayName(uint sigdnName,
                out IntPtr ppszName);
            [PreserveSig]
            int GetAttributes(uint sfgaoMask,
                out uint psfgaoAttribs);
            [PreserveSig]
            int Compare(IShellItem psi, uint hint,
                out int piOrder);
        }

        [DllImport("shell32.dll",
            CharSet = CharSet.Unicode,
            PreserveSig = false)]
        private static extern void
            SHCreateItemFromParsingName(
                string pszPath, IntPtr pbc,
                ref Guid riid,
                [MarshalAs(UnmanagedType.Interface)]
                out IShellItem ppv);

        public static string Pick(
            IWin32Window owner, string title,
            string initialDir)
        {
            IFileOpenDialog dialog = null;
            try
            {
                dialog = (IFileOpenDialog)
                    new FileOpenDialog();
                uint options;
                dialog.GetOptions(out options);
                dialog.SetOptions(options |
                    FOS_PICKFOLDERS |
                    FOS_FORCEFILESYSTEM |
                    FOS_NOCHANGEDIR);
                if (!string.IsNullOrEmpty(title))
                {
                    dialog.SetTitle(title);
                }
                dialog.SetOkButtonLabel("選択");
                if (!string.IsNullOrEmpty(initialDir) &&
                    Directory.Exists(initialDir))
                {
                    try
                    {
                        var iid =
                            typeof(IShellItem).GUID;
                        IShellItem folder;
                        SHCreateItemFromParsingName(
                            initialDir, IntPtr.Zero,
                            ref iid, out folder);
                        dialog.SetFolder(folder);
                        Marshal.ReleaseComObject(folder);
                    }
                    catch { /* start at the default */ }
                }
                int hr = dialog.Show(
                    owner != null
                        ? owner.Handle
                        : IntPtr.Zero);
                if (hr != 0)
                {
                    // Includes ERROR_CANCELLED.
                    return "";
                }
                IShellItem result;
                dialog.GetResult(out result);
                IntPtr namePtr;
                result.GetDisplayName(
                    SIGDN_FILESYSPATH, out namePtr);
                var path =
                    Marshal.PtrToStringUni(namePtr);
                Marshal.FreeCoTaskMem(namePtr);
                Marshal.ReleaseComObject(result);
                return path;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (dialog != null)
                {
                    Marshal.ReleaseComObject(dialog);
                }
            }
        }
    }
}
