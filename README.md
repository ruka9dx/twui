<img src="logo-header.png" width="620" alt="twui">

**A dedicated X client for Windows**

Browse X (formerly Twitter) without a browser, in a small native app.

![.NET Framework](https://img.shields.io/badge/.NET_Framework-4.8-512BD4?style=flat-square&logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/C%23-239120?style=flat-square&logo=csharp&logoColor=white) ![Windows](https://img.shields.io/badge/Windows-0078D6?style=flat-square&logo=windows&logoColor=white) ![GitHub release](https://img.shields.io/github/v/release/ruka9dx/twui?style=flat-square) ![Downloads](https://img.shields.io/github/downloads/ruka9dx/twui/total?style=flat-square)

---

### 🛠 Features

- 🎛️ **Control Panel for Twitter built in** – CPT v4.99.7 with a native settings page (119 options, grouped and searchable). Changes apply live, and settings import/export in the official JSON format.
- ⬇️ **Media downloads** – Save images at full size and videos at the best available quality straight from a tweet, with progress shown on screen.
- 🖼️ **Built-in image viewer** – Smooth wheel zoom and drag panning, card-style sideways slides between the photos of a post, right-click to copy the original image, and the mouse side buttons close it. Can be turned off in settings.
- 🪟 **A window made just for X** – A custom title bar of its own, always-on-top and opacity (40–100%) for parking the timeline at the edge of your screen, window size and position restored on every launch, and the WebView sleeps while the window is minimized.
- 🎨 **Accent color** – Six presets or any custom color, applied across the app *and* X itself (buttons, links, underlines). Kept independent from CPT settings, so CPT exports stay clean.
- 🌐 **Three languages** – 日本語 / English / 한국어 for both the app and the installer, switching instantly without closing the settings window.
- 💾 **Settings backup** – Export and import everything (app settings + CPT settings) from the preferences window. Your profile and settings live in `%LOCALAPPDATA%\twui`.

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

- **vbeta-38** – Local bookmark folders, like X Premium's but stored only on this PC: a folder button on every tweet (right of the download button) opens a checkbox list of your folders, and the bookmarks button in the title bar opens the saved tweets. With media saving on (Settings → Bookmarks), a saved tweet's photos and videos are downloaded alongside it, so they stay viewable after the original is deleted. The whole feature can be turned off in the same place. Also fixed: always-on-top, opacity, the image viewer toggle and WebView suspend were not being saved across restarts.
- **vbeta-37** – Viewer polish: the mouse side buttons close the viewer, the open animation is slower and smoother (time-based, like the settings window), and switching photos slides sideways like a card. The original image now swaps in only after the open animation settles, so the grow no longer stutters on large photos, and photo switching slides the original itself so the size never changes when the slide ends. The viewer can be turned off under Settings → Display → Image viewer. Also fixed: with the window maximized, the page could stay clipped by the window's frame thickness, leaving the scrollbar half off the right edge of the screen. (A built-in video viewer was tried and removed again: it kept fighting X's own player.)
- **vbeta-36** – The built-in image viewer has a right-click menu now, with a copy action that puts the shown image on the clipboard. The WebView's own right-click menus are pruned too: no developer tools, print or save-page items.
- **vbeta-35** – Three additions: the WebView suspends while the window is minimized to save memory (and resumes on restore), always-on-top and opacity options for parking the timeline at the edge of the screen, and a built-in image viewer with smooth wheel zoom and drag panning.
- **vbeta-34** – Title bar polish: the reload and settings buttons blend into the bar and only show a subtle background on hover, and the reload arrow is now drawn (perfectly centered) and spins while the page reloads.
- **vbeta-33** – Custom title bar: the window is borderless now, with a slim black bar of its own (drag to move, double-click to maximize, window buttons on the right), Discord-style.
- **vbeta-32** – Fix for badge count numbers turning the same color as the badge itself under the accent recolor (a stylesheet selector bug).
- **vbeta-31** – UI languages (Japanese / English / Korean), accent color for the app and X itself, installer language selection.
- **vbeta-30** – Preferences as a modal overlay, all-settings backup and restore.
- **vbeta-29** – Media downloads from tweets.

---

<details>
<summary>🇯🇵 日本語版</summary>

### twui

**Windows向けのX専用クライアント**

ブラウザなしでX（旧Twitter）を見られる、小さなネイティブアプリ。

![.NET Framework](https://img.shields.io/badge/.NET_Framework-4.8-512BD4?style=flat-square&logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/C%23-239120?style=flat-square&logo=csharp&logoColor=white) ![Windows](https://img.shields.io/badge/Windows-0078D6?style=flat-square&logo=windows&logoColor=white) ![GitHub release](https://img.shields.io/github/v/release/ruka9dx/twui?style=flat-square) ![Downloads](https://img.shields.io/github/downloads/ruka9dx/twui/total?style=flat-square)

---

### 🛠 特徴

- 🎛️ **Control Panel for Twitter内蔵** – CPT v4.99.7をネイティブな設定ページ（119項目、グループ折りたたみ＋検索付き）で操作できる。変更は即時反映され、公式JSON形式のインポート／エクスポートにも対応。
- ⬇️ **メディアダウンロード** – ツイートから画像は原寸、動画は取得できる中で最も高画質で保存できる。進捗は画面上に表示される。
- 🖼️ **専用画像ビューア** – ホイールで滑らかに拡大、ドラッグで移動、投稿内の写真切り替えはカード式の横スライド。右クリックで原寸画像をコピーでき、マウスのサイドボタンで閉じられる。設定でオフにもできる。
- 🪟 **X専用のウィンドウ** – 自前のカスタムタイトルバー付き。常に最前面と不透明度（40〜100%）で画面の端に置けて、ウィンドウのサイズと位置は毎回復元される。最小化中はWebViewが休止する。
- 🎨 **アクセントカラー** – 6色のプリセット＋カスタムカラーを、アプリ全体に加えてX本体（ボタン・リンク・下線）にも適用。CPT設定とは独立した仕組みなので、CPTのエクスポートには含まれない。
- 🌐 **3言語対応** – アプリもインストーラーも日本語 / English / 한국어。設定ウィンドウを閉じずにその場で切り替わる。
- 💾 **設定のバックアップ** – 環境設定から全設定（アプリ設定＋CPT設定）をエクスポート／インポートできる。プロファイルと設定は `%LOCALAPPDATA%\twui` に保存される。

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

- **vbeta-38** – ローカルブックマークフォルダを追加。Xプレミアムのブックマークフォルダのように、ツイートのフォルダボタン（ダウンロードボタンの右）からチェックボックスでフォルダ分けして保存でき、タイトルバーのブックマークボタンから一覧を開ける。保存先はこのPCの中だけ。メディア保存（設定→ブックマーク）を有効にすると、保存したツイートの写真・動画も一緒にダウンロードされ、元ツイートが消えても見返せる。機能自体も同じ場所でオフにできる。また、常に最前面・不透明度・画像ビューア・WebView休止の設定が再起動で保存されていなかった問題も直した。
- **vbeta-37** – 画像ビューアの改善：マウスのサイドボタンで閉じられるようにし、開くアニメーションを設定画面と同じ時間ベースのイージングでゆっくり滑らかに、写真の切り替えはカードのように横へスライドするようにした。原寸画像への差し替えはアニメーションが終わってから行うようにし、大きい画像でも開く動きがかくつかないようにした。スライド切り替えは原寸画像そのものを滑らせるので、スライド終了後に大きさが変わらない。ビューアは設定→画面→画像ビューアでオフにできる。また、ウィンドウ最大化時にページが枠の分だけはみ出し、右端のスクロールバーが半分画面外に出る問題も直した。（動画ビューアは試作したが、X標準のプレイヤーと競合が多かったため削除した）
- **vbeta-36** – 専用画像ビューアに右クリックメニューを追加し、表示中の画像をクリップボードにコピーできるようにした。WebView標準の右クリックメニューも整理し、開発者ツールや印刷・ページ保存を除いた。
- **vbeta-35** – 3つの追加：最小化中はWebViewを休止してメモリを節約（復帰時に自動再開）、画面の端に置くための「常に最前面」と不透明度の調整、ホイールで滑らかに拡大・ドラッグ移動できる専用画像ビューア。
- **vbeta-34** – タイトルバーの仕上げ：再読み込み・設定ボタンはバーに同化し、ホバー時だけ薄く背景が出る。再読み込みの矢印は自前描画（中心がぴったり合う）になって、読み込み中は回転する。
- **vbeta-33** – カスタムタイトルバー：ウィンドウを枠なしにし、細い黒バー（ドラッグで移動、ダブルクリックで最大化、右端にウィンドウボタン）を付けた（Discord式）。
- **vbeta-32** – バッジの数字がバッジ自体と同色になって見えなくなる問題の修正（アクセントカラーのスタイルシートのセレクタが原因だった）。
- **vbeta-31** – UIの言語設定（日本語 / English / 한국어）、アプリとX本体へのアクセントカラー、インストーラーの言語選択。
- **vbeta-30** – 環境設定のモーダル表示、全設定のバックアップと復元。
- **vbeta-29** – ツイートからのメディアダウンロード。

</details>
