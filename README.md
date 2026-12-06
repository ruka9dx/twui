<img src="twui-icon.png" width="120" alt="twui">

# 🐦 twui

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

- **vbeta-31** – UI languages (Japanese / English / Korean), accent color for the app and X itself, installer language selection.
- **vbeta-30** – Preferences as a modal overlay, all-settings backup and restore.
- **vbeta-29** – Media downloads from tweets.

Note: `v1.0` is intentionally not used yet — the beta counter keeps incrementing until the app feels finished.
