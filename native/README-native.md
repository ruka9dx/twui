# twui（ネイティブ版）

x.com を専用ウィンドウで開く小さなネイティブアプリ。
中身は WebView2 ＋ Control Panel for Twitter の注入で、
Python は使わない。

## 起動

`twui.exe` をダブルクリックするだけ。
（.NET Framework 4.8 と WebView2 ランタイムは Windows 11
標準搭載なので、追加インストールは不要）

## フォルダ構成

```
twui.exe          本体（これを起動する）
twui.exe.config   本体の設定（exeと同じ場所に必要）
README.md         このファイル
system\           DLL群とソースコード。アプリの一部なので
                  消さないこと
config\           （任意・通常は同梱なし）
  cpt-settings.json   CPTの初期設定（シード）として使う
                  エクスポートJSON。無ければCPTの
                  デフォルト設定で始まる
```

## Python版からの移行

プロファイル・ログイン・CPT設定は Python版と共有
（`%LOCALAPPDATA%\twui`）なので、そのまま引き継がれる。
初期設定として使わせたい CPT のエクスポートJSONがあれば
`cpt-settings.json` という名前で `config` フォルダに
置く（無ければCPTのデフォルト設定で始まる）。

## CPTの設定変更

上部の「設定」メニュー、または Ctrl+, で
Control Panel for Twitter の設定ダイアログが開く。
本家のオプションページと同じグループ分け・日本語
ラベルで全項目が並ぶ。変更はその場でページに反映
され、保存もされる（本家と同じライブ適用）。
右上のボタンから、本家と同じ形式の JSON で
設定のインポート／エクスポートもできる。

## 仕様

- 起動直後、プロファイルにセッションが無くて
  `cookies.json`（旧TUIログイン）がある場合だけ、
  公式の CookieManager API でセッションを引き継ぐ
- CPT は公式リリース v4.99.7 の script.js を初回に
  取得して `%LOCALAPPDATA%\twui\cpt` にキャッシュし、
  document start で注入する。取得できない場合は簡易
  シンプル化にフォールバック
- CPTに無い「記事」ナビの非表示は追加JSで対応
- X以外のリンクは標準ブラウザで開く
- 困ったときは同じフォルダの `login-debug.log` を見る
