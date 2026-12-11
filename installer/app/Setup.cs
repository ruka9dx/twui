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
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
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
            string uiLang = CultureInfo
                .CurrentUICulture
                .TwoLetterISOLanguageName;
            SLoc.Current = uiLang == "ko"
                ? "ko"
                : uiLang == "ja" ? "ja" : "en";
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

    // Installer UI strings. The Japanese text
    // is the key; English / Korean come from
    // the tables. The language names themselves
    // are never translated.
    internal static class SLoc
    {
        public static string Current = "ja";

        public static string T(string ja)
        {
            if (Current == "ja") return ja;
            var table = Current == "ko" ? Ko : En;
            string value;
            return table.TryGetValue(ja, out value)
                ? value : ja;
        }

        private static readonly
            Dictionary<string, string> En =
            new Dictionary<string, string>
        {
            { "twui アンインストール",
                "twui Uninstall" },
            { "セットアップ", "Setup" },
            { "twui をこの PC から削除します",
                "Remove twui from this PC" },
            { "ブラウザなしで X を見る、軽量クライアント",
                "A lightweight client for X, " +
                "no browser needed" },
            { "デスクトップにショートカットを作成",
                "Create a desktop shortcut" },
            { "スタートアップに登録（Windows 起動時に自動起動）",
                "Start with Windows " +
                "(launch automatically at sign-in)" },
            { "インストール後に twui を起動する",
                "Launch twui after installation" },
            { "インストール先", "Install location" },
            { "参照...", "Browse..." },
            { "アンインストール", "Uninstall" },
            { "インストール", "Install" },
            { "完了", "Done" },
            { "閉じる", "Close" },
            { "twui のインストール先フォルダーを選択してください",
                "Choose the folder to install " +
                "twui into" },
            { "起動中の twui を終了しています…",
                "Closing the running twui…" },
            { "ファイルをコピーしています…",
                "Copying files…" },
            { "ショートカットを作成しています…",
                "Creating shortcuts…" },
            { "登録情報を書き込んでいます…",
                "Writing registration info…" },
            { "ショートカットを削除しています…",
                "Removing shortcuts…" },
            { "登録情報を削除しています…",
                "Removing registration info…" },
            { "ファイルを削除しています…",
                "Deleting files…" },
            { "完了。twui を起動します…",
                "Done. Launching twui…" },
            { "アンインストールが完了しました。",
                "Uninstall complete." },
            { "インストールが完了しました。",
                "Installation complete." },
            { "エラー: ", "Error: " },
            { "twui のインストールフォルダーが見つかりません",
                "The twui installation folder " +
                "was not found" },
            { "インストール完了",
                "Installation complete" },
            { "インストールが完了しました。\nインストーラーを削除しますか？",
                "Installation is complete.\n" +
                "Delete the installer file?" },
            { "削除する", "Delete" },
            { "残す", "Keep" },
            { "アンインストール.lnk",
                "Uninstall.lnk" },
            { "アプリ本体とショートカットを削除します。設定とログイン情報（%LOCALAPPDATA%\\twui）は残ります。",
                "This removes the app and its " +
                "shortcuts. Your settings and " +
                "sign-in data " +
                "(%LOCALAPPDATA%\\twui) are kept." },
        };

        private static readonly
            Dictionary<string, string> Ko =
            new Dictionary<string, string>
        {
            { "twui アンインストール",
                "twui 제거" },
            { "セットアップ", "설치" },
            { "twui をこの PC から削除します",
                "이 PC에서 twui를 제거합니다" },
            { "ブラウザなしで X を見る、軽量クライアント",
                "브라우저 없이 X를 보는 " +
                "가벼운 클라이언트" },
            { "デスクトップにショートカットを作成",
                "바탕 화면에 바로 가기 만들기" },
            { "スタートアップに登録（Windows 起動時に自動起動）",
                "Windows 시작 시 자동 실행" },
            { "インストール後に twui を起動する",
                "설치 후 twui 실행" },
            { "インストール先", "설치 위치" },
            { "参照...", "찾아보기..." },
            { "アンインストール", "제거" },
            { "インストール", "설치" },
            { "完了", "완료" },
            { "閉じる", "닫기" },
            { "twui のインストール先フォルダーを選択してください",
                "twui를 설치할 폴더를 선택하세요" },
            { "起動中の twui を終了しています…",
                "실행 중인 twui를 종료하는 중…" },
            { "ファイルをコピーしています…",
                "파일을 복사하는 중…" },
            { "ショートカットを作成しています…",
                "바로 가기를 만드는 중…" },
            { "登録情報を書き込んでいます…",
                "등록 정보를 쓰는 중…" },
            { "ショートカットを削除しています…",
                "바로 가기를 삭제하는 중…" },
            { "登録情報を削除しています…",
                "등록 정보를 삭제하는 중…" },
            { "ファイルを削除しています…",
                "파일을 삭제하는 중…" },
            { "完了。twui を起動します…",
                "완료. twui를 실행합니다…" },
            { "アンインストールが完了しました。",
                "제거가 완료되었습니다." },
            { "インストールが完了しました。",
                "설치가 완료되었습니다." },
            { "エラー: ", "오류: " },
            { "twui のインストールフォルダーが見つかりません",
                "twui 설치 폴더를 찾을 수 없습니다" },
            { "インストール完了", "설치 완료" },
            { "インストールが完了しました。\nインストーラーを削除しますか？",
                "설치가 완료되었습니다.\n" +
                "설치 파일을 삭제할까요?" },
            { "削除する", "삭제" },
            { "残す", "유지" },
            { "アンインストール.lnk", "제거.lnk" },
            { "アプリ本体とショートカットを削除します。設定とログイン情報（%LOCALAPPDATA%\\twui）は残ります。",
                "앱 본체와 바로 가기를 " +
                "삭제합니다. 설정과 로그인 정보" +
                "(%LOCALAPPDATA%\\twui)는 남습니다." },
        };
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
            Text = SLoc.T("インストール完了");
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
                Text = SLoc.T(
                    "インストールが完了しました。\n" +
                    "インストーラーを削除しますか？"),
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
                SLoc.T("削除する"), false);
            deleteBtn.Location = new Point(20, 128);
            deleteBtn.Size = new Size(150, 40);
            deleteBtn.Clicked += (s, e) =>
            {
                DeleteChosen = true;
                Close();
            };
            Controls.Add(deleteBtn);
            var keepBtn = new PanelButton(
                SLoc.T("残す"), true);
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
        [DllImport("uxtheme.dll",
            CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(
            IntPtr hWnd, string subAppName,
            string subIdList);

        private static void DarkScrollbars(
            Control root)
        {
            if (root == null) return;
            bool scrollable =
                root is ScrollableControl ||
                root is ListBox ||
                root is TextBoxBase ||
                root is TreeView ||
                root is DataGridView;
            if (scrollable)
            {
                EventHandler apply = (s, e) =>
                {
                    try
                    {
                        SetWindowTheme(root.Handle,
                            "DarkMode_Explorer",
                            null);
                    }
                    catch { /* cosmetic only */ }
                };
                if (root.IsHandleCreated)
                {
                    apply(root, EventArgs.Empty);
                }
                root.HandleCreated += apply;
            }
            foreach (Control child in
                root.Controls)
            {
                DarkScrollbars(child);
            }
        }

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
        private Label _subLabel;
        private Label _noteLabel;
        private int _version;
        // null while working, "done" / "error"
        // once the main button's job finished.
        private string _finished;
        private readonly List<KeyValuePair<
            string, Label>> _langLabels =
            new List<KeyValuePair<string, Label>>();

        public SetupForm(bool uninstall)
        {
            // Dark scrollbars everywhere, same
            // standing rule as the app.
            Load += (s, e) => DarkScrollbars(this);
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
            _version = version;

            Text = uninstall
                ? SLoc.T("twui アンインストール")
                : "twui vbeta-" + version + " " +
                  SLoc.T("セットアップ");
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

            // The wordmark logo (the same
            // pre-rendered image the app's title
            // bar uses), with the plain label as
            // a fallback.
            Control title = null;
            try
            {
                using (var s = Assembly
                    .GetExecutingAssembly()
                    .GetManifestResourceStream(
                        "wordmark.png"))
                {
                    if (s != null)
                    {
                        title = new PictureBox
                        {
                            Image =
                                Image.FromStream(s),
                            SizeMode =
                                PictureBoxSizeMode
                                    .Zoom,
                            Size =
                                new Size(92, 41),
                            Location =
                                new Point(100, 24),
                            BackColor =
                                Color.Transparent,
                        };
                    }
                }
            }
            catch { /* fall back to the label */ }
            if (title == null)
            {
                title = new Label
                {
                    Text = "twui",
                    Font = new Font(
                        "Yu Gothic UI", 20f,
                        FontStyle.Bold),
                    ForeColor = Color.White,
                    AutoSize = true,
                    Location = new Point(102, 22),
                    BackColor = Color.Transparent,
                };
            }
            Controls.Add(title);
            _subLabel = new Label
            {
                Text = uninstall
                    ? SLoc.T(
                        "twui をこの PC から削除します")
                    : "vbeta-" + version + " — " +
                      SLoc.T(
                        "ブラウザなしで X を見る、" +
                        "軽量クライアント"),
                ForeColor = Ui.Muted,
                AutoSize = true,
                Location = new Point(104, 62),
                BackColor = Color.Transparent,
            };
            Controls.Add(_subLabel);

            // Language switcher (top right):
            // every string in this window is
            // re-texted the moment one is
            // clicked, and the choice is
            // written into the app's settings
            // on install.
            string[] langKeys = { "ja", "en", "ko" };
            string[] langNames =
                { "日本語", "English", "한국어" };
            int langX = 352;
            for (int i = 0; i < langKeys.Length;
                i++)
            {
                string key = langKeys[i];
                var ll = new Label
                {
                    Text = langNames[i],
                    AutoSize = true,
                    Location = new Point(langX, 26),
                    BackColor = Color.Transparent,
                    Cursor = Cursors.Hand,
                };
                ll.Click += (s, e) =>
                {
                    if (SLoc.Current != key)
                    {
                        SLoc.Current = key;
                        Relocalize();
                    }
                };
                _langLabels.Add(
                    new KeyValuePair<string, Label>(
                        key, ll));
                Controls.Add(ll);
                langX += ll.PreferredWidth + 12;
            }
            StyleLangLabels();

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
                SLoc.T(
                    "デスクトップにショートカットを作成"),
                16, true);
            _startupBox = MakeCheck(
                SLoc.T(
                    "スタートアップに登録" +
                    "（Windows 起動時に自動起動）"),
                50, false);
            _launchBox = MakeCheck(
                SLoc.T(
                    "インストール後に twui を起動する"),
                84, true);
            _optionsCard.Controls.Add(_desktopBox);
            _optionsCard.Controls.Add(_startupBox);
            _optionsCard.Controls.Add(_launchBox);
            Controls.Add(_optionsCard);

            // --- install folder row (install mode) ---
            _dirLabel = new Label
            {
                Text = SLoc.T("インストール先"),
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
                SLoc.T("参照..."), false);
            _browseButton.Location =
                new Point(424, 264);
            _browseButton.Size = new Size(112, 32);
            _browseButton.Clicked += OnBrowse;
            Controls.Add(_browseButton);

            _noteLabel = new Label
            {
                Text = SLoc.T(
                    "アプリ本体とショートカットを" +
                    "削除します。設定とログイン情報" +
                    "（%LOCALAPPDATA%\\twui）は残ります。"),
                ForeColor = Ui.Muted,
                AutoSize = true,
                Location = new Point(24, 130),
                BackColor = Color.Transparent,
                Visible = uninstall,
            };
            Controls.Add(_noteLabel);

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
                uninstall
                    ? SLoc.T("アンインストール")
                    : SLoc.T("インストール"),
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

        private void StyleLangLabels()
        {
            foreach (var pair in _langLabels)
            {
                bool selected =
                    pair.Key == SLoc.Current;
                pair.Value.ForeColor = selected
                    ? Ui.Accent : Ui.Muted;
                pair.Value.Font = new Font(Font,
                    selected
                        ? FontStyle.Bold
                        : FontStyle.Regular);
            }
        }

        // Re-texts the whole window in the
        // newly chosen language, in place.
        private void Relocalize()
        {
            Text = _uninstall
                ? SLoc.T("twui アンインストール")
                : "twui vbeta-" + _version + " " +
                  SLoc.T("セットアップ");
            if (_subLabel != null)
            {
                _subLabel.Text = _uninstall
                    ? SLoc.T(
                        "twui をこの PC から削除します")
                    : "vbeta-" + _version + " — " +
                      SLoc.T(
                        "ブラウザなしで X を見る、" +
                        "軽量クライアント");
            }
            if (_desktopBox != null)
            {
                _desktopBox.Text = SLoc.T(
                    "デスクトップにショートカットを作成");
            }
            if (_startupBox != null)
            {
                _startupBox.Text = SLoc.T(
                    "スタートアップに登録" +
                    "（Windows 起動時に自動起動）");
            }
            if (_launchBox != null)
            {
                _launchBox.Text = SLoc.T(
                    "インストール後に twui を起動する");
            }
            if (_dirLabel != null)
            {
                _dirLabel.Text =
                    SLoc.T("インストール先");
            }
            if (_browseButton != null)
            {
                _browseButton.Text =
                    SLoc.T("参照...");
            }
            if (_noteLabel != null)
            {
                _noteLabel.Text = SLoc.T(
                    "アプリ本体とショートカットを" +
                    "削除します。設定とログイン情報" +
                    "（%LOCALAPPDATA%\\twui）は残ります。");
            }
            if (_mainButton != null)
            {
                _mainButton.Text =
                    _finished == "done"
                        ? SLoc.T("完了")
                        : _finished == "error"
                            ? SLoc.T("閉じる")
                            : _uninstall
                                ? SLoc.T(
                                    "アンインストール")
                                : SLoc.T(
                                    "インストール");
            }
            StyleLangLabels();
        }

        // Writes the installer's chosen
        // language into the app's settings
        // file, so twui starts in the same
        // language. Merges into an existing
        // settings file without touching the
        // other values.
        private void SaveAppLanguage()
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder
                            .LocalApplicationData),
                    "twui");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(
                    dir, "app-settings.json");
                string lang = SLoc.Current;
                string json = File.Exists(path)
                    ? File.ReadAllText(path)
                    : null;
                if (json != null &&
                    json.Contains("\"language\""))
                {
                    json = Regex.Replace(json,
                        "\"language\"\\s*:\\s*" +
                        "\"[^\"]*\"",
                        "\"language\": \"" +
                        lang + "\"");
                }
                else if (json != null)
                {
                    int brace = json.IndexOf('{');
                    if (brace >= 0)
                    {
                        json = json.Insert(
                            brace + 1,
                            "\n  \"language\": \"" +
                            lang + "\",");
                    }
                }
                else
                {
                    json = "{\n  \"language\": \"" +
                        lang + "\"\n}\n";
                }
                File.WriteAllText(path, json);
            }
            catch { /* best-effort */ }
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
                SLoc.T(
                    "twui のインストール先" +
                    "フォルダーを選択してください"),
                initial);
            if (picked == null)
            {
                using (var dlg =
                    new FolderBrowserDialog())
                {
                    dlg.Description = SLoc.T(
                        "twui のインストール先" +
                        "フォルダーを選択してください");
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
                    SetStatus(SLoc.T(
                        "完了。twui を起動します…"));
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
                    ? SLoc.T(
                        "アンインストールが完了しました。")
                    : SLoc.T(
                        "インストールが完了しました。"));
                _done = true;
                _finished = "done";
                _mainButton.Text = SLoc.T("完了");
                _mainButton.Enabled = true;
            }
            catch (Exception ex)
            {
                SetStatus(
                    SLoc.T("エラー: ") + ex.Message);
                _done = true;
                _finished = "error";
                _mainButton.Text = SLoc.T("閉じる");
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
            SetStatus(SLoc.T(
                "起動中の twui を終了しています…"));
            CloseTwui();
            SetProgress(10);

            SetStatus(SLoc.T(
                "ファイルをコピーしています…"));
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

            SetStatus(SLoc.T(
                "ショートカットを作成しています…"));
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
                    SLoc.T("アンインストール.lnk")),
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

            SetStatus(SLoc.T(
                "登録情報を書き込んでいます…"));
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
            SaveAppLanguage();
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
                    SLoc.T(
                        "twui のインストール" +
                        "フォルダーが見つかりません"));
            }
            SetStatus(SLoc.T(
                "起動中の twui を終了しています…"));
            CloseTwui();
            SetProgress(20);

            SetStatus(SLoc.T(
                "ショートカットを削除しています…"));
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

            SetStatus(SLoc.T(
                "登録情報を削除しています…"));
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

            SetStatus(SLoc.T(
                "ファイルを削除しています…"));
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
