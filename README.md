<img src="logo-header.png" width="620" alt="twui">

**A lightweight X client for Windows**

Browse X (formerly Twitter) without a browser, in a small native app.

Originally built because the browser was eating too much memory, now a full little client with Control Panel for Twitter built in!

![.NET Framework](https://img.shields.io/badge/.NET_Framework-4.8-512BD4?style=flat-square&logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/C%23-239120?style=flat-square&logo=csharp&logoColor=white) ![Windows](https://img.shields.io/badge/Windows-0078D6?style=flat-square&logo=windows&logoColor=white) ![GitHub release](https://img.shields.io/github/v/release/ruka9dx/twui?style=flat-square) ![Downloads](https://img.shields.io/github/downloads/ruka9dx/twui/total?style=flat-square)

---

### 🛠 Features

- 🎛️ **Control Panel for Twitter built in** – CPT v4.99.7 with a native settings page (119 options, grouped and searchable). Changes apply live, and settings import/export in the official JSON format.
- ⬇️ **Media downloads** – Save images at full size and videos at the best available quality straight from a tweet, with progress shown on screen.
- 🎨 **Accent color** – Six presets or any custom color, applied across the app *and* X itself (buttons, links, underlines). Kept independent from CPT settings, so CPT exports stay clean.
- 🌐 **Three languages** – 日本語 / English / 한국어 for both the app and the installer, switching instantly without closing the settings window.
- 🪶 **Lightweight** – A single small exe running on WebView2. No browser, no Electron. Your profile and settings live in `%LOCALAPPDATA%\twui`.
- 💾 **Settings backup** – Export and import everything (app settings + CPT settings) from the preferences window.

---

twui renders x.com in WebView2 and injects Control Panel for Twitter, so your timeline looks and behaves like your browser setup — just without the browser around it.

---

### 📥 Download

Grab `twui-setup-vbeta-XX.exe` (installer, no admin rights needed) or the zip from the [Releases](https://github.com/ruka9dx/twui/releases) page. Windows 11 (with .NET Framework 4.8 and the WebView2 runtime, both standard) is supported. Updates can be checked from the About page in the app.

---

### 📄 License

A personal project, shared as-is. [Control Panel for Twitter](https://github.com/insin/control-panel-for-twitter) is a separate project under the MIT License; twui does not bundle its script — it fetches the official release on first run and caches it.

---

### 📦 Versioning

This project uses a **custom versioning system**: versions are named `vbeta-N`, where N is simply the number of updates so far.

- **vbeta-36** – The built-in image viewer has a right-click menu now, with a copy action that puts the shown image on the clipboard. The WebView's own right-click menus are pruned too: no developer tools, print or save-page items.
- **vbeta-36** – 専用画像ビューアに右クリックメニューを追加し、表示中の画像をクリップボードにコピーできるようにした。WebView標準の右クリックメニューも整理し、開発者ツールや印刷・ページ保存を除いた。
- **vbeta-35** – Three additions: the WebView suspends while the window is minimized to save memory (and resumes on restore), always-on-top and opacity options for parking the timeline at the edge of the screen, and a built-in image viewer with smooth wheel zoom and drag panning.
- **vbeta-34** – Title bar polish: the reload and settings buttons blend into the bar and only show a subtle background on hover, and the reload arrow is now drawn (perfectly centered) and spins while the page reloads.
- **vbeta-33** – Custom title bar: the window is borderless now, with a slim black bar of its own (drag to move, double-click to maximize, window buttons on the right), Discord-style.
- **vbeta-32** – Fix for badge count numbers turning the same color as the badge itself under the accent recolor (a stylesheet selector bug).
- **vbeta-31** – UI languages (Japanese / English / Korean), accent color for the app and X itself, installer language selection.
- **vbeta-30** – Preferences as a modal overlay, all-settings backup and restore.
- **vbeta-29** – Media downloads from tweets.

Note: `v1.0` is intentionally not used yet — the beta counter keeps incrementing until the app feels finished.

---

<details>
<summary>🇯🇵 日本語版</summary>

### twui

**Windows向けの軽量Xクライアント**

ブラウザなしでX（旧Twitter）を見られる、小さなネイティブアプリ。

もともとはブラウザのメモリ食いが嫌で作り始めたけど、今はControl Panel for Twitter内蔵のちゃんとしたクライアントになった！

![.NET Framework](https://img.shields.io/badge/.NET_Framework-4.8-512BD4?style=flat-square&logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/C%23-239120?style=flat-square&logo=csharp&logoColor=white) ![Windows](https://img.shields.io/badge/Windows-0078D6?style=flat-square&logo=windows&logoColor=white) ![GitHub release](https://img.shields.io/github/v/release/ruka9dx/twui?style=flat-square) ![Downloads](https://img.shields.io/github/downloads/ruka9dx/twui/total?style=flat-square)

---

### 🛠 特徴

- 🎛️ **Control Panel for Twitter内蔵** – CPT v4.99.7をネイティブな設定ページ（119項目、グループ折りたたみ＋検索付き）で操作できる。変更は即時反映され、公式JSON形式のインポート／エクスポートにも対応。
- ⬇️ **メディアダウンロード** – ツイートから画像は原寸、動画は取得できる中で最も高画質で保存できる。進捗は画面上に表示される。
- 🎨 **アクセントカラー** – 6色のプリセット＋カスタムカラーを、アプリ全体に加えてX本体（ボタン・リンク・下線）にも適用。CPT設定とは独立した仕組みなので、CPTのエクスポートには含まれない。
- 🌐 **3言語対応** – アプリもインストーラーも日本語 / English / 한국어。設定ウィンドウを閉じずにその場で切り替わる。
- 🪶 **軽量** – WebView2で動く小さな単一exe。ブラウザもElectronも不要で、プロファイルと設定は `%LOCALAPPDATA%\twui` に保存される。
- 💾 **設定のバックアップ** – 環境設定から全設定（アプリ設定＋CPT設定）をエクスポート／インポートできる。

---

twuiはWebView2でx.comを表示し、Control Panel for Twitterを注入する。そのためタイムラインの見た目と挙動はブラウザで使っているときのまま——ブラウザ本体なしで使える。

---

### 📥 ダウンロード

[Releases](https://github.com/ruka9dx/twui/releases) ページから `twui-setup-vbeta-XX.exe`（インストーラー、管理者権限不要）かzip版をダウンロードする。対応環境はWindows 11（.NET Framework 4.8とWebView2ランタイムはいずれも標準搭載）。アップデートの確認はアプリ内の「バージョン情報」からできる。

---

### 📄 ライセンス

個人プロジェクトで、そのまま公開している。[Control Panel for Twitter](https://github.com/insin/control-panel-for-twitter) はMITライセンスの別プロジェクトであり、twuiはそのスクリプトを同梱せず、初回起動時に公式リリースから取得してキャッシュする方式にしている。

---

### 📦 バージョン表記

このプロジェクトは独自のバージョン表記を使っている： `vbeta-N` の N は更新した回数そのもの。

- **vbeta-35** – 3つの追加：最小化中はWebViewを休止してメモリを節約（復帰時に自動再開）、画面の端に置くための「常に最前面」と不透明度の調整、ホイールで滑らかに拡大・ドラッグ移動できる専用画像ビューア。
- **vbeta-34** – タイトルバーの仕上げ：再読み込み・設定ボタンはバーに同化し、ホバー時だけ薄く背景が出る。再読み込みの矢印は自前描画（中心がぴったり合う）になって、読み込み中は回転する。
- **vbeta-33** – カスタムタイトルバー：ウィンドウを枠なしにし、細い黒バー（ドラッグで移動、ダブルクリックで最大化、右端にウィンドウボタン）を付けた（Discord式）。
- **vbeta-32** – バッジの数字がバッジ自体と同色になって見えなくなる問題の修正（アクセントカラーのスタイルシートのセレクタが原因だった）。
- **vbeta-31** – UIの言語設定（日本語 / English / 한국어）、アプリとX本体へのアクセントカラー、インストーラーの言語選択。
- **vbeta-30** – 環境設定のモーダル表示、全設定のバックアップと復元。
- **vbeta-29** – ツイートからのメディアダウンロード。

注記： `v1.0` はまだ付けない方針で、アプリが完成形に近づくまでbetaのカウンタを回していく。

</details>
