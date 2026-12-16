// UI language for twui's own chrome (the main
// window's floating buttons, the preferences
// window, the about page, dialogs). The CPT
// settings items keep the labels from the CPT
// metadata — those are the extension's own
// strings, not twui's.
//
// Keys are the Japanese source strings; a
// missing translation falls back to Japanese.
// Controls read their text at construction
// time, so a language change rebuilds the
// windows (the preferences forms are recreated
// on the next open; see MainForm).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Twui
{
    // The app's accent color, shared by every
    // window (the loading bar, download
    // progress, the about page's version and
    // links). Set from the saved setting at
    // startup and whenever it changes.
    internal static class Theme
    {
        public static Color Accent =
            Color.FromArgb(29, 155, 240);

        [DllImport("uxtheme.dll",
            CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(
            IntPtr hWnd, string subAppName,
            string subIdList);

        // Dark scrollbars everywhere (standing
        // rule from the user): the default
        // light scrollbar glares against the
        // dark UI. Walk the whole control tree
        // and theme every scrollable control;
        // call at the end of each form's
        // constructor. Handles created later
        // are caught via HandleCreated.
        public static void DarkScrollbars(
            Control root)
        {
            if (root == null) return;
            ApplyDarkScrollbar(root);
            foreach (Control child in
                root.Controls)
            {
                DarkScrollbars(child);
            }
        }

        private static void ApplyDarkScrollbar(
            Control c)
        {
            bool scrollable =
                c is ScrollableControl ||
                c is ListBox ||
                c is TextBoxBase ||
                c is TreeView ||
                c is DataGridView;
            if (!scrollable) return;
            EventHandler apply = (s, e) =>
            {
                try
                {
                    SetWindowTheme(c.Handle,
                        "DarkMode_Explorer", null);
                }
                catch { /* cosmetic only */ }
            };
            if (c.IsHandleCreated)
            {
                apply(c, EventArgs.Empty);
            }
            c.HandleCreated += apply;
        }

        public static void Set(string hex)
        {
            if (IsValidHex(hex))
            {
                Accent = ColorTranslator
                    .FromHtml(hex);
            }
        }

        public static bool IsValidHex(string hex)
        {
            if (hex == null || hex.Length != 7 ||
                hex[0] != '#')
            {
                return false;
            }
            for (int i = 1; i < 7; i++)
            {
                char c = hex[i];
                bool ok = (c >= '0' && c <= '9') ||
                    (c >= 'a' && c <= 'f') ||
                    (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        public static string ToHex(Color c)
        {
            return string.Format(
                "#{0:X2}{1:X2}{2:X2}",
                c.R, c.G, c.B);
        }
    }

    internal static class Loc
    {
        // "ja", "en" or "ko".
        public static string Current = "ja";

        public static string T(string ja)
        {
            if (Current == "en")
            {
                string v;
                return En.TryGetValue(ja, out v)
                    ? v : ja;
            }
            if (Current == "ko")
            {
                string v;
                return Ko.TryGetValue(ja, out v)
                    ? v : ja;
            }
            return ja;
        }

        // Re-texts a whole control tree after
        // the language changed: each control's
        // current text is mapped back to its
        // Japanese key through the old
        // language's table, then re-translated
        // with the new Current. Strings that
        // are not known keys (paths, CPT item
        // labels, numbers) are left alone, so
        // windows never need to close or be
        // rebuilt for a language change.
        //
        // Two safeguards on top of the plain
        // reverse lookup:
        //  - Editable controls are skipped:
        //    their Text is user input (search
        //    text, preset names, CPT text
        //    settings, the font picker), and
        //    input that happens to equal a
        //    translated label ("Settings",
        //    "General", ...) must not be
        //    rewritten by a language change.
        //  - The reverse lookup is ambiguous
        //    for values several keys share
        //    ("Settings" = 設定 / 環境設定,
        //    "General" = 一般 / 全般, ...).
        //    Guessing the first key silently
        //    turned 環境設定 into 設定 on the
        //    way back to Japanese, so an
        //    ambiguous text with no remembered
        //    key is left unchanged instead.
        //    Whenever a key IS known for sure
        //    (the text came from Japanese, or
        //    the reverse lookup was unique) it
        //    is remembered per control, so
        //    later switches stay exact even
        //    for the ambiguous labels.
        private static readonly
            System.Runtime.CompilerServices
                .ConditionalWeakTable<Control, string>
            KnownKeys =
                new System.Runtime.CompilerServices
                    .ConditionalWeakTable<
                        Control, string>();

        public static void RelocalizeTree(
            Control root, string oldLang)
        {
            ApplyText(root, oldLang);
            foreach (Control child in root.Controls)
            {
                RelocalizeTree(child, oldLang);
            }
        }

        private static bool IsEditable(Control control)
        {
            return control is TextBoxBase ||
                control is ComboBox ||
                control is ListBox ||
                control is UpDownBase;
        }

        private static string Translate(
            string lang, string ja)
        {
            string v;
            if (lang == "en")
            {
                return En.TryGetValue(ja, out v)
                    ? v : ja;
            }
            if (lang == "ko")
            {
                return Ko.TryGetValue(ja, out v)
                    ? v : ja;
            }
            return ja;
        }

        private static void ApplyText(
            Control control, string oldLang)
        {
            if (IsEditable(control)) return;
            string text = control.Text;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            string key;
            if (KnownKeys.TryGetValue(
                    control, out key))
            {
                // Trust the remembered key only
                // while the text still is that
                // key's old-language rendering;
                // a control re-texted since
                // (dynamic labels) falls through
                // to the plain lookup.
                if (Translate(oldLang, key) != text)
                {
                    KnownKeys.Remove(control);
                    key = null;
                }
            }
            if (key == null)
            {
                if (oldLang == "en" ||
                    oldLang == "ko")
                {
                    var table = oldLang == "en"
                        ? En : Ko;
                    key = ReverseLookup(table, text);
                    if (key == null)
                    {
                        // Ambiguous (or unknown).
                        // Still convert when every
                        // candidate key translates
                        // to the same new text
                        // (en "Settings" -> ko
                        // 설정 either way); the
                        // key itself stays
                        // unremembered.
                        string common =
                            CommonTranslation(
                                table, text);
                        if (common != null)
                        {
                            control.Text = common;
                        }
                        return;
                    }
                }
                else
                {
                    // From Japanese the text IS
                    // the key; only re-text
                    // known keys.
                    if (!En.ContainsKey(text) &&
                        !Ko.ContainsKey(text))
                    {
                        return;
                    }
                    key = text;
                }
                KnownKeys.Remove(control);
                KnownKeys.Add(control, key);
            }
            control.Text = T(key);
        }

        // The Japanese key for a translated
        // value, or null when the value is
        // unknown OR shared by several keys
        // (ambiguous: see ApplyText).
        private static string ReverseLookup(
            Dictionary<string, string> table,
            string value)
        {
            string found = null;
            foreach (var pair in table)
            {
                if (pair.Value == value)
                {
                    if (found != null)
                    {
                        return null;
                    }
                    found = pair.Key;
                }
            }
            return found;
        }

        // The new-language text shared by
        // every key whose old-language value
        // is `value`, or null when there is
        // no such key or the candidates
        // disagree in the new language.
        private static string CommonTranslation(
            Dictionary<string, string> table,
            string value)
        {
            string common = null;
            foreach (var pair in table)
            {
                if (pair.Value != value) continue;
                string next = T(pair.Key);
                if (common == null)
                {
                    common = next;
                }
                else if (common != next)
                {
                    return null;
                }
            }
            return common;
        }

        private static readonly
            Dictionary<string, string> En =
            new Dictionary<string, string>
        {
            { "設定", "Settings" },
            { "環境設定", "Settings" },
            { "一般", "General" },
            { "画面", "Display" },
            { "ダウンロード", "Downloads" },
            { "バージョン情報", "About" },
            { "全般", "General" },
            { "起動時にアップデートを確認する",
                "Check for updates on startup" },
            { "言語", "Language" },
            { "フォルダー", "Folders" },
            { "アプリのフォルダー", "App folder" },
            { "データフォルダー", "Data folder" },
            { "データフォルダーにはプロファイル" +
                "（ログイン情報）と設定の保存先が" +
                "入っています。",
                "The data folder holds your " +
                "profile (sign-in info) and " +
                "settings." },
            { "開く", "Open" },
            { "設定ウィンドウ", "Settings window" },
            { "中央に固定" +
                "（外側をクリックすると閉じる）",
                "Fixed in the center (click " +
                "outside to close)" },
            { "ウィンドウ（移動できる）",
                "Window (movable)" },
            { "次に開いたときから" +
                "適用されます。",
                "Applies from the next time " +
                "you open it." },
            { "大きさ", "Size" },
            { "小", "Small" },
            { "中", "Medium" },
            { "大", "Large" },
            { "リセット", "Reset" },
            { "プロファイルと設定をすべて" +
                "削除して初期状態に戻します。\n" +
                "リセット前にエクスポートしておくと、" +
                "現在の設定（Control Panel for " +
                "Twitter の設定とログイン情報を" +
                "含む）を丸ごと復元できます。",
                "Deletes your profile and all " +
                "settings, back to a fresh " +
                "state.\nExport first and you " +
                "can restore everything as it " +
                "is now (including Control " +
                "Panel for Twitter settings " +
                "and sign-in info)." },
            { "設定をエクスポート",
                "Export settings" },
            { "設定をインポート",
                "Import settings" },
            { "プロファイルと設定をリセット",
                "Reset profile and settings" },
            { "プロファイルと設定をすべて削除して" +
                "初期状態に戻します。\n" +
                "ログインし直しになります。" +
                "twui は終了します。",
                "This deletes your profile and " +
                "all settings and returns to a " +
                "fresh state.\nYou will need " +
                "to sign in again. twui will " +
                "exit." },
            { "エクスポート", "Export" },
            { "エクスポート失敗", "Export failed" },
            { "インポート", "Import" },
            { "インポート失敗", "Import failed" },
            { "設定を書き出しました。",
                "Settings exported." },
            { "設定を読み込みました。\n" +
                "ズームなど一部の設定は再起動後に" +
                "反映されます。",
                "Settings imported.\nSome " +
                "settings, such as zoom, apply " +
                "after a restart." },
            { "設定とログイン情報を" +
                "読み込みました。\n" +
                "ズームなど一部の設定は再起動後に" +
                "反映されます。",
                "Settings and sign-in info " +
                "imported.\nSome settings, " +
                "such as zoom, apply after a " +
                "restart." },
            { "twui の設定バックアップでは" +
                "ないようです。",
                "This doesn't look like a twui " +
                "settings backup." },
            { "JSON ファイル (*.json)|*.json",
                "JSON file (*.json)|*.json" },
            { "表示", "Display" },
            { "ズーム倍率", "Zoom level" },
            { "ページ全体の表示倍率です。" +
                "その場で反映されます。",
                "Zoom for the whole page. " +
                "Applies immediately." },
            { "保存先", "Save location" },
            { "保存先フォルダーを指定する",
                "Use a fixed folder" },
            { "毎回保存先を決める",
                "Ask every time" },
            { "ダウンロードの保存先フォルダー",
                "Download folder" },
            { "変更...", "Change..." },
            { "（既定）", "(default)" },
            { "ファイル名", "File name" },
            { "IDの末尾6桁",
                "Last 6 digits of the ID" },
            { "ID全文", "Full ID" },
            { "IDなし", "No ID" },
            { "例: ", "Example: " },
            { "アップデートを確認",
                "Check for updates" },
            { "確認中…", "Checking…" },
            { "開発: ruka9dx",
                "Developed by ruka9dx" },
            { "{0}件の設定を読み込んで" +
                "反映しました。",
                "Imported and applied {0} " +
                "settings." },
            { "ダウンロード中…", "Downloading…" },
            { "メディアが見つかりませんでした",
                "No media found." },
            { "スキップ: ", "Skipped: " },
            { "✗ 失敗: ", "✗ Failed: " },
            { "ダウンロードしてインストール",
                "Download and install" },
            { "アップデート", "Update" },
            { "環境設定を開けませんでした。",
                "Couldn't open Settings." },
            { "保存先を選択",
                "Choose save location" },
            { "すべてのファイル|*.*",
                "All files|*.*" },
            { "最新版です (vbeta-{0})",
                "You're up to date (vbeta-{0})" },
            { "ツイートのダウンロードボタン" +
                "から保存されます。画像は原寸、" +
                "動画は取得できた中で最も" +
                "高画質のものです。",
                "Saved from the download " +
                "button on a tweet. Images are " +
                "original size; videos are the " +
                "highest quality available." },
            { "新しいバージョンがあります",
                "A new version is available" },
            { "確認できませんでした",
                "Couldn't check for updates." },
            { "アクセントカラー", "Accent color" },
            { "カスタム...", "Custom..." },
            { "Control Panel for Twitter 設定",
                "Control Panel for Twitter " +
                "Settings" },
            { "Control Panel for Twitter " +
                "を有効にする",
                "Enable Control Panel for " +
                "Twitter" },
            { "設定を検索", "Search settings" },
            { "最新のリリースが" +
                "見つかりませんでした",
                "No releases were found." },
            { "twui vbeta-{0} " +
                "が公開されています。\n" +
                "ダウンロードしてインストール" +
                "しますか？（twui は終了します）",
                "twui vbeta-{0} is out.\n" +
                "Download and install it? " +
                "(twui will exit)" },
            { "WebView2の初期化に失敗しました。\n" +
                "Python版など他のtwuiが" +
                "起動中の場合は、" +
                "全部閉じてから起動し直して" +
                "ください。\n\n",
                "WebView2 failed to start.\n" +
                "If another twui (such as the " +
                "Python version) is running, " +
                "close all of them and start " +
                "again.\n\n" },
            { "閉じる", "Close" },
            { "画像ビューア", "Image viewer" },
            { "画像ビューアを使う",
                "Use the image viewer" },
            { "画像をクリックしたときに" +
                "専用ビューアで開きます。",
                "Clicking an image opens it " +
                "in the built-in viewer." },
            { "ウィンドウ", "Window" },
            { "常に最前面に表示",
                "Always on top" },
            { "不透明度", "Opacity" },
            { "メモリ", "Memory" },
            { "最小化したときに" +
                "WebViewを休止する",
                "Suspend the WebView " +
                "when minimized" },
            { "メモリ使用量を抑えます。" +
                "再表示すると自動で" +
                "再開します。",
                "Reduces memory use. It " +
                "resumes automatically when " +
                "the window is shown again." },
            { "ブックマーク", "Bookmarks" },
            { "ローカルブックマークを使う",
                "Use local bookmarks" },
            { "メディアも一緒に保存する",
                "Also save media" },
            { "ツイートのフォルダボタンから" +
                "フォルダ分けして保存できます。" +
                "メディア保存を有効にすると、" +
                "元ツイートが消えても写真・動画を" +
                "見返せます。",
                "Save tweets into folders from " +
                "the folder button on each " +
                "tweet. With media saving on, " +
                "photos and videos stay " +
                "viewable after the original " +
                "tweet is deleted." },
            { "フォルダ", "Folders" },
            { "すべて", "All" },
            { "新規フォルダ", "New folder" },
            { "新しいフォルダ", "New folder" },
            { "名前変更", "Rename" },
            { "削除", "Delete" },
            { "プリセット", "Preset" },
            { "デフォルト", "Default" },
            { "適用", "Apply" },
            { "現在の設定を保存",
                "Save current settings" },
            { "そのプリセットはありません。",
                "That preset does not exist." },
            { "プリセット名を入力" +
                "してください（組み込みの" +
                "名前は使えません）。",
                "Enter a preset name (built-in " +
                "names cannot be used)." },
            { "プリセット「{0}」を" +
                "削除しますか？",
                "Delete the preset \"{0}\"?" },
            { "追加", "Add" },
            { "キャンセル", "Cancel" },
            { "フォルダ名", "Folder name" },
            { "ツイートを開く", "Open tweet" },
            { "メディアを見る", "View media" },
            { "更新", "Refresh" },
            { "フォルダを削除", "Delete folder" },
            { "ブックマークウィンドウ",
                "Bookmarks window" },
            { "サイズ", "Size" },
            { "次に開いたときから" +
                "適用されます。中央固定のときは" +
                "タイトルバーのボタンでも" +
                "大きさを変えられます。",
                "Applies from the next time it " +
                "opens. In the centred style " +
                "the title-bar button changes " +
                "the size too." },
            { "詳細", "Details" },
            { "ギャラリー", "Gallery" },
            { "新しい順", "Newest" },
            { "古い順", "Oldest" },
            { "フォルダ内", "in folder" },
            { "クリック時の動作",
                "When a tweet is clicked" },
            { "ビューアで開く",
                "Open in the viewer" },
            { "元ツイートを開く",
                "Open the original tweet" },
            { "ブックマーク一覧でツイートを" +
                "クリックしたときの動作です。" +
                "メディアが無いツイートは、" +
                "どちらでも元ツイートを開きます。",
                "What clicking a tweet in the " +
                "bookmarks list does. Tweets " +
                "without media open the " +
                "original either way." },
            { "戻る", "Back" },
            { "前へ", "Previous" },
            { "次へ", "Next" },
            { "保存したメディアを開く",
                "Open saved media" },
            { "メディアを保存", "Save media" },
            { "フォルダ分け",
                "Organize into folders" },
            { "メディアあり", "Media saved" },
            { "{0}件", "{0} items" },
            { "まだ何も保存されていません",
                "Nothing saved yet" },
            { "フォルダ「{0}」を削除しますか？" +
                "中のツイートが他のフォルダに" +
                "入っていない場合は、保存した" +
                "メディアごと削除されます。",
                "Delete the folder \"{0}\"? " +
                "Tweets that are in no other " +
                "folder are deleted along " +
                "with their saved media." },
        };

        private static readonly
            Dictionary<string, string> Ko =
            new Dictionary<string, string>
        {
            { "設定", "설정" },
            { "環境設定", "설정" },
            { "一般", "일반" },
            { "画面", "화면" },
            { "ダウンロード", "다운로드" },
            { "バージョン情報", "버전 정보" },
            { "全般", "일반" },
            { "起動時にアップデートを確認する",
                "시작 시 업데이트 확인" },
            { "言語", "언어" },
            { "フォルダー", "폴더" },
            { "アプリのフォルダー", "앱 폴더" },
            { "データフォルダー", "데이터 폴더" },
            { "データフォルダーにはプロファイル" +
                "（ログイン情報）と設定の保存先が" +
                "入っています。",
                "데이터 폴더에는 프로필(로그인 " +
                "정보)과 설정이 저장됩니다." },
            { "開く", "열기" },
            { "設定ウィンドウ", "설정 창" },
            { "中央に固定" +
                "（外側をクリックすると閉じる）",
                "중앙에 고정 (바깥쪽을 클릭하면 " +
                "닫힘)" },
            { "ウィンドウ（移動できる）",
                "창 (이동 가능)" },
            { "次に開いたときから" +
                "適用されます。",
                "다음에 열 때부터 적용됩니다." },
            { "大きさ", "크기" },
            { "小", "작게" },
            { "中", "보통" },
            { "大", "크게" },
            { "リセット", "초기화" },
            { "プロファイルと設定をすべて" +
                "削除して初期状態に戻します。\n" +
                "リセット前にエクスポートしておくと、" +
                "現在の設定（Control Panel for " +
                "Twitter の設定とログイン情報を" +
                "含む）を丸ごと復元できます。",
                "프로필과 설정을 모두 삭제하고 " +
                "초기 상태로 되돌립니다.\n" +
                "초기화 전에 내보내 두면 현재 " +
                "설정(Control Panel for Twitter " +
                "설정과 로그인 정보 포함)을 " +
                "그대로 복원할 수 있습니다." },
            { "設定をエクスポート",
                "설정 내보내기" },
            { "設定をインポート",
                "설정 가져오기" },
            { "プロファイルと設定をリセット",
                "프로필과 설정 초기화" },
            { "プロファイルと設定をすべて削除して" +
                "初期状態に戻します。\n" +
                "ログインし直しになります。" +
                "twui は終了します。",
                "프로필과 설정을 모두 삭제하고 " +
                "초기 상태로 되돌립니다.\n다시 " +
                "로그인해야 합니다. twui가 " +
                "종료됩니다." },
            { "エクスポート", "내보내기" },
            { "エクスポート失敗", "내보내기 실패" },
            { "インポート", "가져오기" },
            { "インポート失敗", "가져오기 실패" },
            { "設定を書き出しました。",
                "설정을 내보냈습니다." },
            { "設定を読み込みました。\n" +
                "ズームなど一部の設定は再起動後に" +
                "反映されます。",
                "설정을 가져왔습니다.\n확대/축소 " +
                "등 일부 설정은 다시 시작한 뒤에 " +
                "적용됩니다." },
            { "設定とログイン情報を" +
                "読み込みました。\n" +
                "ズームなど一部の設定は再起動後に" +
                "反映されます。",
                "설정과 로그인 정보를 " +
                "가져왔습니다.\n확대/축소 등 " +
                "일부 설정은 다시 시작한 뒤에 " +
                "적용됩니다." },
            { "twui の設定バックアップでは" +
                "ないようです。",
                "twui 설정 백업 파일이 아닌 것 " +
                "같습니다." },
            { "JSON ファイル (*.json)|*.json",
                "JSON 파일 (*.json)|*.json" },
            { "表示", "표시" },
            { "ズーム倍率", "확대/축소 비율" },
            { "ページ全体の表示倍率です。" +
                "その場で反映されます。",
                "페이지 전체의 표시 배율입니다. " +
                "바로 적용됩니다." },
            { "保存先", "저장 위치" },
            { "保存先フォルダーを指定する",
                "저장 폴더 지정" },
            { "毎回保存先を決める",
                "매번 저장 위치 묻기" },
            { "ダウンロードの保存先フォルダー",
                "다운로드 저장 폴더" },
            { "変更...", "변경..." },
            { "（既定）", "(기본값)" },
            { "ファイル名", "파일 이름" },
            { "IDの末尾6桁", "ID 끝 6자리" },
            { "ID全文", "ID 전체" },
            { "IDなし", "ID 없음" },
            { "例: ", "예: " },
            { "アップデートを確認",
                "업데이트 확인" },
            { "確認中…", "확인 중…" },
            { "開発: ruka9dx", "개발: ruka9dx" },
            { "{0}件の設定を読み込んで" +
                "反映しました。",
                "설정 {0}개를 가져와서 " +
                "적용했습니다." },
            { "ダウンロード中…", "다운로드 중…" },
            { "メディアが見つかりませんでした",
                "미디어를 찾을 수 없었습니다." },
            { "スキップ: ", "건너뜀: " },
            { "✗ 失敗: ", "✗ 실패: " },
            { "ダウンロードしてインストール",
                "다운로드하여 설치" },
            { "アップデート", "업데이트" },
            { "環境設定を開けませんでした。",
                "설정을 열 수 없었습니다." },
            { "保存先を選択", "저장 위치 선택" },
            { "すべてのファイル|*.*",
                "모든 파일|*.*" },
            { "最新版です (vbeta-{0})",
                "최신 버전입니다 (vbeta-{0})" },
            { "ツイートのダウンロードボタン" +
                "から保存されます。画像は原寸、" +
                "動画は取得できた中で最も" +
                "高画質のものです。",
                "트윗의 다운로드 버튼으로 " +
                "저장됩니다. 이미지는 원본 크기, " +
                "동영상은 가져올 수 있는 가장 " +
                "높은 화질입니다." },
            { "新しいバージョンがあります",
                "새 버전이 있습니다" },
            { "確認できませんでした",
                "업데이트를 확인할 수 없었습니다." },
            { "アクセントカラー", "강조 색상" },
            { "カスタム...", "사용자 지정..." },
            { "Control Panel for Twitter 設定",
                "Control Panel for Twitter 설정" },
            { "Control Panel for Twitter " +
                "を有効にする",
                "Control Panel for Twitter " +
                "활성화" },
            { "設定を検索", "설정 검색" },
            { "最新のリリースが" +
                "見つかりませんでした",
                "릴리스를 찾을 수 없었습니다." },
            { "twui vbeta-{0} " +
                "が公開されています。\n" +
                "ダウンロードしてインストール" +
                "しますか？（twui は終了します）",
                "twui vbeta-{0}가 공개되었습니다.\n" +
                "다운로드하여 설치할까요? " +
                "(twui가 종료됩니다)" },
            { "WebView2の初期化に失敗しました。\n" +
                "Python版など他のtwuiが" +
                "起動中の場合は、" +
                "全部閉じてから起動し直して" +
                "ください。\n\n",
                "WebView2 초기화에 실패했습니다.\n" +
                "Python 버전 등 다른 twui가 " +
                "실행 중이면 모두 닫고 다시 " +
                "시작하세요.\n\n" },
            { "閉じる", "닫기" },
            { "画像ビューア", "이미지 뷰어" },
            { "画像ビューアを使う",
                "이미지 뷰어 사용" },
            { "画像をクリックしたときに" +
                "専用ビューアで開きます。",
                "이미지를 클릭하면 전용 " +
                "뷰어로 엽니다." },
            { "ウィンドウ", "창" },
            { "常に最前面に表示",
                "항상 위에 표시" },
            { "不透明度", "불투명도" },
            { "メモリ", "메모리" },
            { "最小化したときに" +
                "WebViewを休止する",
                "최소화할 때 WebView " +
                "일시 중단" },
            { "メモリ使用量を抑えます。" +
                "再表示すると自動で" +
                "再開します。",
                "메모리 사용량을 줄입니다. " +
                "다시 표시하면 자동으로 " +
                "재개됩니다." },
            { "ブックマーク", "북마크" },
            { "ローカルブックマークを使う",
                "로컬 북마크 사용" },
            { "メディアも一緒に保存する",
                "미디어도 함께 저장" },
            { "ツイートのフォルダボタンから" +
                "フォルダ分けして保存できます。" +
                "メディア保存を有効にすると、" +
                "元ツイートが消えても写真・動画を" +
                "見返せます。",
                "트윗의 폴더 버튼으로 폴더를 " +
                "나눠 저장할 수 있습니다. " +
                "미디어 저장을 켜면 원본 " +
                "트윗이 삭제돼도 사진과 " +
                "동영상을 다시 볼 수 있습니다." },
            { "フォルダ", "폴더" },
            { "すべて", "모두" },
            { "新規フォルダ", "새 폴더" },
            { "新しいフォルダ", "새 폴더" },
            { "名前変更", "이름 변경" },
            { "削除", "삭제" },
            { "プリセット", "프리셋" },
            { "デフォルト", "기본값" },
            { "適用", "적용" },
            { "現在の設定を保存",
                "현재 설정 저장" },
            { "そのプリセットはありません。",
                "해당 프리셋이 없습니다." },
            { "プリセット名を入力" +
                "してください（組み込みの" +
                "名前は使えません）。",
                "프리셋 이름을 입력하세요" +
                "(기본 제공 이름은 사용할 수 " +
                "없습니다)." },
            { "プリセット「{0}」を" +
                "削除しますか？",
                "프리셋 「{0}」을(를) " +
                "삭제하시겠습니까?" },
            { "追加", "추가" },
            { "キャンセル", "취소" },
            { "フォルダ名", "폴더 이름" },
            { "ツイートを開く", "트윗 열기" },
            { "メディアを見る", "미디어 보기" },
            { "更新", "새로고침" },
            { "フォルダを削除", "폴더 삭제" },
            { "ブックマークウィンドウ",
                "북마크 창" },
            { "サイズ", "크기" },
            { "次に開いたときから" +
                "適用されます。中央固定のときは" +
                "タイトルバーのボタンでも" +
                "大きさを変えられます。",
                "다음에 열 때부터 적용됩니다. " +
                "중앙 고정일 때는 제목 표시줄 " +
                "버튼으로도 크기를 바꿀 수 " +
                "있습니다." },
            { "詳細", "자세히" },
            { "ギャラリー", "갤러리" },
            { "新しい順", "최신순" },
            { "古い順", "오래된순" },
            { "フォルダ内", "폴더 내" },
            { "クリック時の動作",
                "클릭했을 때의 동작" },
            { "ビューアで開く", "뷰어로 열기" },
            { "元ツイートを開く",
                "원본 트윗 열기" },
            { "ブックマーク一覧でツイートを" +
                "クリックしたときの動作です。" +
                "メディアが無いツイートは、" +
                "どちらでも元ツイートを開きます。",
                "북마크 목록에서 트윗을 " +
                "클릭했을 때의 동작입니다. " +
                "미디어가 없는 트윗은 어느 " +
                "쪽이든 원본 트윗을 엽니다." },
            { "戻る", "뒤로" },
            { "前へ", "이전" },
            { "次へ", "다음" },
            { "保存したメディアを開く",
                "저장한 미디어 열기" },
            { "メディアを保存", "미디어 저장" },
            { "フォルダ分け", "폴더 정리" },
            { "メディアあり", "미디어 저장됨" },
            { "{0}件", "{0}개" },
            { "まだ何も保存されていません",
                "아직 저장된 항목이 없습니다" },
            { "フォルダ「{0}」を削除しますか？" +
                "中のツイートが他のフォルダに" +
                "入っていない場合は、保存した" +
                "メディアごと削除されます。",
                "폴더 \"{0}\"을(를) " +
                "삭제할까요? 다른 폴더에 " +
                "없는 트윗은 저장한 미디어와 " +
                "함께 삭제됩니다." },
        };
    }
}
