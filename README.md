# twui

X（旧Twitter）をブラウザなしで軽く見るための、Windows向けの小さなクライアント。

中身は C#（WinForms / .NET Framework 4.8）+ WebView2 で、x.com を表示しながら [Control Panel for Twitter](https://github.com/insin/control-panel-for-twitter) v4.99.7 を注入して、ブラウザで使っているのと同じ見た目と設定で使えるようにしている。

## 特徴

- 起動は単一の `twui.exe`。ログイン状態と設定は `%LOCALAPPDATA%\twui` のプロファイルに保持される
- CPTの設定を内蔵（公式オプションページ風、119項目・日本語ラベル）
  - 変更は即時反映（ライブ適用）。OKボタンなし
  - 公式形式JSONのインポート／エクスポート対応（変更した項目だけを書き出す公式準拠の形式）
  - グループの折りたたみ、検索、サブオプションの連動表示
- メディアダウンロード
  - ツイートのボタンから画像（原寸）と動画（取得できた中で最も高画質）を保存
  - 進捗は画面右上に表示
  - 保存先（固定フォルダー／毎回選ぶ）とファイル名の形式（ユーザー名＋ツイートID。IDは末尾6桁／全文／なしから選択）を変更できる
- 環境設定ウィンドウ（一般／画面／ダウンロード／Control Panel for Twitter／バージョン情報）
  - ズーム倍率（50〜200%）、アプリ／データフォルダーを開く、プロファイルと設定のリセット
- メニューバーはなくページが全画面に表示される。設定は左下のボタンから中央に開き、左上に再読み込みボタンがある
- ウィンドウのサイズと位置を記憶する
- 外部リンクは標準ブラウザで開く
- ウィンドウはCPT設定の読み込みと適用が終わってから表示される

## インストール

`twui-setup-vbeta-30.exe`（インストーラー）を実行するか、zip版を展開して `twui.exe` を起動する。環境設定の「バージョン情報」からアップデート確認もできる（GitHub Releases を参照）。

- 対応環境： Windows 11（.NET Framework 4.8 と WebView2 ランタイムが標準で入っている）
- インストーラーは管理者権限不要で、`%LOCALAPPDATA%\Programs\twui` に入る

## ビルド

```powershell
dotnet build native\twui.csproj -c Release
```

出力は `native\bin\Release\net48\win-x64\`。配布レイアウト（exe等を上位、DLLとソースを `system\` フォルダへ）は `native\README-native.md` を参照。

インストーラーは twui 本体と同じ見た目の専用アプリ（C#）で、単一ウィンドウで完結する。配布レイアウトを `dist\` にステージして zip に固め、`installer\app\payload.zip` として埋め込んでからビルドする：

```powershell
dotnet build installer\app\twui-setup.csproj -c Release
```

旧来の NSIS スクリプト（`installer\twui.nsi`）も残してあるが、現在はこちらが正。

## リポジトリ構成

- `native/` — 現在の実装（C#）。`assets/` のJS（bridge/clean/extra/media-dl/media-sniff）と `settings-meta.json` が実行時に埋め込まれる
- `installer/app/` — C#製インストーラー、`installer/twui.nsi` — 旧NSISスクリプト
- `archive/python/` — 引退したPython版（pywebview + TUI）。参考用に残してあるだけで、もう保守しない
- `cpt-settings.example.json` — 初期設定シードの形式サンプル。実ファイル `cpt-settings.json` は個人設定なのでリポジトリには含めない

## バージョン表記

ネイティブ版は当面 `vbeta-（更新した回数）` 形式。v1.0 はまだ付けない。

## ライセンス

個人用。Control Panel for Twitter は MIT ライセンスの別プロジェクトで、このリポジトリにはそのスクリプト自体は含めず、初回起動時に公式リリースから取得してキャッシュする方式にしている。
