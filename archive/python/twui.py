"""twui — a tiny read-only X (Twitter) terminal client.

ytm-rs style: no browser, no Electron. Data comes straight from
X's internal API via twifork (twikit fork); the UI is drawn in
the terminal with Textual, styled after X's dark theme.

Login:
    On first run (or with --login) a small login window opens
    (pywebview / Edge WebView2 on Windows) showing X's real login
    page. Sign in normally; the app picks up the session cookies
    (auth_token / ct0) and saves them to cookies.json next to
    this script. No password ever touches this program.
    Fallback: create cookies.json by hand (see README).

Keys (when the tweet list is focused):
    1        Home timeline (For you)
    2        Latest timeline (Following, chronological)
    r        Refresh the current view
    Tab      Move focus (list / input / menu)
    Enter in the input box:
             "@name"  -> that user's posts
             other    -> keyword search (Latest)
    q        Quit (Ctrl+Q works anywhere)

Headless check (no TUI):
    python twui.py --dump home|latest|user <name>|search <words>
"""

import asyncio
import html
import json
import os
import re
import shutil
import sys
import time
from datetime import datetime, timezone

try:
    from zoneinfo import ZoneInfo
    JST = ZoneInfo("Asia/Tokyo")
except Exception:  # pragma: no cover
    JST = timezone.utc

COUNT = 30
ACCENT = "#1D9BF0"
BORDER = "#2F3336"


# ----------------------------------------------------------------
# cookies / login
# ----------------------------------------------------------------

def _state_dir():
    """Stable per-user state folder, shared by every version
    of the app so logins survive version upgrades:
    %LOCALAPPDATA%\\twui on Windows, ~/.config/twui elsewhere."""
    base = os.environ.get("LOCALAPPDATA") if os.name == "nt" \
        else None
    d = os.path.join(base, "twui") if base else \
        os.path.expanduser("~/.config/twui")
    try:
        os.makedirs(d, exist_ok=True)
    except Exception:
        pass
    return d


def _cookies_path():
    """cookies.json lives in the state dir. A cookies.json next
    to the script (older versions, manual setup) is still read:
    whichever file is newer wins, and a local-only file is
    migrated into the state dir on first sight."""
    env = os.environ.get("TWUI_COOKIES")
    if env:
        return env
    local = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                         "cookies.json")
    stable = os.path.join(_state_dir(), "cookies.json")
    have_local = os.path.exists(local)
    have_stable = os.path.exists(stable)
    if have_local and not have_stable:
        try:
            shutil.copyfile(local, stable)
        except Exception:
            return local
        return stable
    if have_local and have_stable:
        if os.path.getmtime(local) > os.path.getmtime(stable):
            return local
    return stable


def _cookies_ok():
    if os.environ.get("TWUI_COOKIES"):
        return True
    try:
        with open(_cookies_path(), encoding="utf-8") as f:
            c = json.load(f)
        return bool(c.get("auth_token") and c.get("ct0"))
    except Exception:
        return False


def _webview_storage():
    """The --web profile lives in the state dir so its login
    is shared across versions. A profile left next to an older
    version's script is migrated on first use."""
    stable = os.path.join(_state_dir(), "webview-data")
    local = os.path.join(
        os.path.dirname(os.path.abspath(__file__)), "webview-data")
    if not os.path.exists(stable) and os.path.exists(local):
        try:
            shutil.copytree(local, stable)
        except Exception:
            return local
    return stable


def _debug_log(msg):
    try:
        path = os.path.join(
            os.path.dirname(os.path.abspath(__file__)),
            "login-debug.log")
        with open(path, "a", encoding="utf-8") as f:
            f.write("%s %s\n" % (time.strftime("%H:%M:%S"), msg))
    except Exception:
        pass


def _get_cookies_timed(win, timeout=10):
    """get_cookies() with a timeout: the platform call can hang,
    and a hung poll thread must not stall the whole login."""
    import threading
    result = {}

    def _call():
        try:
            result["cookies"] = win.get_cookies()
        except Exception as e:
            result["error"] = str(e)

    th = threading.Thread(target=_call, daemon=True)
    th.start()
    th.join(timeout)
    if th.is_alive():
        _debug_log("get_cookies timed out")
        return None
    if "error" in result:
        _debug_log("get_cookies error: %s" % result["error"])
    return result.get("cookies")


def _extract_cookies(cookies):
    """Normalize get_cookies() output to (names, {name: value}).

    pywebview returns a list of http.cookies.SimpleCookie
    objects (a dict subclass keyed by cookie name, value in the
    Morsel's .value) — NOT plain {'name':..., 'value':...}
    dicts. Handle both, plus attribute-style objects."""
    names = []
    found = {}
    for c in cookies or []:
        if isinstance(c, dict) and isinstance(c.get("name"), str) \
                and "value" in c:
            names.append(c["name"])
            found[c["name"]] = c["value"]
            continue
        if hasattr(c, "keys"):
            for k in c.keys():
                morsel = c.get(k)
                names.append(k)
                found[k] = getattr(morsel, "value", morsel)
            continue
        name = getattr(c, "name", None)
        if name:
            names.append(name)
            found[name] = getattr(c, "value", None)
    return names, found


def login():
    """Open X's login page in a small webview window and save
    the session cookies once the user is signed in.

    Uses a throwaway per-process webview profile: a shared
    profile folder can be locked by leftover WebView2 processes
    from an earlier run, which kills the new window instantly.
    Persistence is not needed here — the cookies are extracted
    into cookies.json, which is what the TUI actually uses."""
    import webview

    target = _cookies_path()
    saved = {"ok": False}
    storage = os.path.join(
        os.path.dirname(os.path.abspath(__file__)),
        "webview-data-login-%d" % os.getpid())

    window = webview.create_window(
        "X にログイン", "https://x.com/i/flow/login",
        width=520, height=760)

    def poll(win):
        deadline = time.time() + 300
        while time.time() < deadline:
            if win.events.closed.is_set():
                _debug_log("poll stopped: window closed")
                return
            time.sleep(2)
            try:
                url = win.get_current_url()
            except Exception:
                url = None
            cookies = _get_cookies_timed(win)
            if cookies is None:
                _debug_log("poll: no cookies yet (url=%s)" % url)
                continue
            names, found = _extract_cookies(cookies)
            _debug_log("cookies seen: %s (url=%s)" % (
                ",".join(str(n) for n in names), url))
            if found.get("auth_token") and found.get("ct0"):
                os.makedirs(os.path.dirname(target) or ".",
                            exist_ok=True)
                keep = {"auth_token": found["auth_token"],
                        "ct0": found["ct0"]}
                with open(target, "w", encoding="utf-8") as f:
                    json.dump(keep, f)
                saved["ok"] = True
                _debug_log("login saved")
                win.destroy()
                return
        _debug_log("login poll ended without auth_token")

    try:
        webview.start(poll, window, private_mode=False,
                      storage_path=storage)
    finally:
        shutil.rmtree(storage, ignore_errors=True)
    return saved["ok"]


def ensure_login():
    if _cookies_ok():
        return True
    print("ログインが必要です。小さいウィンドウでXのログイン"
          "ページを開きます…")
    try:
        ok = login()
    except Exception as e:
        print("ログインウィンドウを開けませんでした: %s" % e)
        ok = False
    if not ok:
        print("手動セットアップ: cookies.json に auth_token と "
              "ct0 を書いてください（README参照）。")
        return False
    print("ログインを保存しました。")
    return True


# ----------------------------------------------------------------
# web mode: x.com in a webview, decluttered Control-Panel-style
# ----------------------------------------------------------------

CLEAN_JS = r"""
(function () {
  if (!window.__twuiClean) {
    window.__twuiClean = true;
    var css = document.createElement('style');
    css.textContent =
      '[data-testid="sidebarColumn"]{display:none!important}' +
      'a[href="/premium"],a[href*="/i/premium"],' +
      'a[href="/i/grok"],a[href*="grok"]{display:none!important}' +
      'a[href$="/analytics"]{display:none!important}' +
      /* classic twitter blue accents */
      '[data-testid="tweetButton"],' +
      '[data-testid="tweetButtonInline"]' +
      '{background-color:rgb(29,155,240)!important}' +
      '[data-testid="tweetButton"] *,' +
      '[data-testid="tweetButtonInline"] *' +
      '{color:#fff!important}' +
      '[data-testid="SideNav_NewTweet_Button"]' +
      '{background-color:rgb(29,155,240)!important}' +
      '[data-testid="SideNav_NewTweet_Button"] *' +
      '{color:#fff!important}' +
      '[data-testid="primaryColumn"]' +
      '{max-width:920px!important}';
    document.head.appendChild(css);
  }
  var BIRD = 'M21.543 7.104c.015.211.015.423.015.636 0 6.507-4.954 14.01-14.01 14.01v-.003A13.94 13.94 0 0 1 0 19.539a9.88 9.88 0 0 0 7.287-2.041 4.93 4.93 0 0 1-4.6-3.42 4.916 4.916 0 0 0 2.223-.084A4.926 4.926 0 0 1 .96 9.167v-.062a4.887 4.887 0 0 0 2.235.616A4.928 4.928 0 0 1 1.67 3.148 13.98 13.98 0 0 0 11.82 8.292a4.929 4.929 0 0 1 8.39-4.49 9.868 9.868 0 0 0 3.128-1.196 4.941 4.941 0 0 1-2.165 2.724A9.828 9.828 0 0 0 24 4.555a10.019 10.019 0 0 1-2.457 2.549z';
  function hidePromo(root) {
    root.querySelectorAll(
      '[data-testid="tweet"], [data-testid="cellInnerDiv"]'
    ).forEach(function (el) {
      if (el.dataset.twuiChecked) return;
      el.dataset.twuiChecked = '1';
      var t = el.textContent || '';
      if (t.indexOf('プロモーション') >= 0 ||
          t.indexOf('Promoted') >= 0) {
        el.style.display = 'none';
      }
    });
  }
  function restyle() {
    /* X logo -> blue bird */
    var logo = document.querySelector(
      'header a[href="/home"] svg');
    if (logo) {
      var p = logo.querySelector('path');
      if (p && p.getAttribute('d') !== BIRD) {
        p.setAttribute('d', BIRD);
        p.setAttribute('fill', 'rgb(29,155,240)');
      }
    }
    /* sidebar items his browser does not show */
    document.querySelectorAll('header a').forEach(
      function (a) {
        var t = (a.textContent || '').trim();
        if (/^(記事|クリエイター|履歴)/.test(t)) {
          a.style.setProperty('display', 'none',
                              'important');
        }
      });
    /* post button label -> classic wording */
    document.querySelectorAll(
      '[data-testid="tweetButton"] span,' +
      '[data-testid="tweetButtonInline"] span,' +
      '[data-testid="SideNav_NewTweet_Button"] span'
    ).forEach(function (s) {
      if (s.textContent.trim() === 'ポストする') {
        s.textContent = 'ツイートする';
      }
    });
    /* selected tab: paint only the thin underline bar blue
       (the previous CSS rule colored the whole tab) */
    document.querySelectorAll(
      '[role="tab"][aria-selected="true"]'
    ).forEach(function (tab) {
      tab.querySelectorAll('div').forEach(function (d) {
        var h = d.offsetHeight;
        if (h > 0 && h <= 5 && d.offsetWidth > 10) {
          d.style.setProperty('background-color',
            'rgb(29,155,240)', 'important');
        }
      });
    });
  }
  hidePromo(document);
  restyle();
  if (!window.__twuiObs) {
    window.__twuiObs = true;
    new MutationObserver(function () {
      hidePromo(document);
      restyle();
    }).observe(document.documentElement,
               {childList: true, subtree: true});
  }
})();
"""


# ------------------------------------------------------
# Control Panel for Twitter (optional, --web mode)
#
# CPT ships as a browser extension; its real logic is a
# single self-contained main-world script (script.js in the
# release zip) which talks to the extension's storage
# bridge over a BroadcastChannel. twui downloads the
# official release, extracts script.js, and plays the
# bridge itself, persisting CPT's config in the webview
# profile's localStorage.
# ------------------------------------------------------
CPT_VERSION = "4.99.7"
CPT_URL = (
    "https://github.com/insin/control-panel-for-twitter"
    "/releases/download/v{v}/control_panel_for_twitter-{v}"
    ".mv3.zip".format(v=CPT_VERSION))

CPT_BRIDGE_JS = r"""
(function () {
  if (window.__twuiCptBridge) return;
  window.__twuiCptBridge = true;
  var KEY = 'twuiCptConfig';
  var SEED = __SEED_JSON__;
  var SEED_HASH = '__SEED_HASH__';
  function load() {
    try {
      return JSON.parse(localStorage.getItem(KEY)) || {};
    } catch (e) { return {}; }
  }
  function save(cfg) {
    try {
      localStorage.setItem(KEY, JSON.stringify(cfg));
      localStorage.cpftEnabled = String(cfg.enabled !== false);
      localStorage.cpftRevertXBranding = String(
        !cfg.settings ||
        cfg.settings.revertXBranding !== false);
    } catch (e) {}
  }
  /* Import the user's exported CPT settings when the
     seed file is new (hash differs from the last import);
     in-app changes persist between imports. */
  var initial = load();
  if (SEED && localStorage.getItem('twuiCptSeedHash')
      !== SEED_HASH) {
    initial = SEED;
    try {
      localStorage.setItem('twuiCptSeedHash', SEED_HASH);
    } catch (e) {}
  }
  save(initial);
  window.addEventListener('message', function (ev) {
    if (ev.source !== window) return;
    var d = ev.data || {};
    if (d.type !== 'init' || !d.channelName) return;
    if (window.__twuiCptChannel === d.channelName) return;
    window.__twuiCptChannel = d.channelName;
    var ch = new BroadcastChannel(d.channelName);
    window.__twuiCptCh = ch;
    ch.addEventListener('message', function (msg) {
      var changes = msg.data || {};
      var cur = load();
      if (changes.settings &&
          Object.keys(changes.settings).length) {
        cur.settings = Object.assign(
          {}, cur.settings || {}, changes.settings);
      }
      ['enabled', 'debug'].forEach(function (k) {
        if (k in changes) cur[k] = changes[k];
      });
      save(cur);
    });
    var cfg = load();
    var out = {enabled: cfg.enabled !== false};
    if (cfg.settings) out.settings = cfg.settings;
    ch.postMessage({type: 'initial', config: out});
  });
  /* Config updates from the host's settings dialog:
     persist them and forward them to CPT as a 'change'
     message, the same way the extension's content script
     forwards storage changes. */
  window.addEventListener('message', function (ev) {
    if (ev.source !== window) return;
    var d = ev.data || {};
    if (d.type !== 'twui-set-config' || !d.config) return;
    var cur = load();
    var out = {};
    if (d.config.settings) {
      cur.settings = Object.assign(
        {}, cur.settings || {}, d.config.settings);
      out.settings = d.config.settings;
    }
    if ('enabled' in d.config) {
      cur.enabled = d.config.enabled;
      out.enabled = d.config.enabled;
    }
    save(cur);
    if (window.__twuiCptCh) {
      try {
        window.__twuiCptCh.postMessage(
          {type: 'change', config: out});
      } catch (e) {}
    }
  });
})();
"""


def _cpt_seed():
    """The user's exported CPT settings (cpt-settings.json
    next to twui.py, or in the state dir). Returns
    (config, sha1); (None, '') when there is no seed."""
    import hashlib
    folders = (os.path.dirname(os.path.abspath(__file__)),
               _state_dir())
    for folder in folders:
        path = os.path.join(folder, "cpt-settings.json")
        if not os.path.exists(path):
            continue
        try:
            with open(path, encoding="utf-8") as f:
                data = json.load(f)
            settings = data.get("settings", data)
            if not isinstance(settings, dict):
                continue
            digest = hashlib.sha1(
                json.dumps(settings, sort_keys=True)
                .encode("utf-8")).hexdigest()
            _debug_log("cpt: seed from %s (%d keys)"
                       % (path, len(settings)))
            return {"enabled": True,
                    "settings": settings}, digest
        except Exception as e:
            _debug_log("cpt: seed read failed: %r" % (e,))
    return None, ""


def _cpt_bridge_js():
    seed, digest = _cpt_seed()
    return (CPT_BRIDGE_JS
            .replace("__SEED_JSON__",
                     json.dumps(seed, ensure_ascii=True)
                     if seed else "null")
            .replace("__SEED_HASH__", digest))


def _cpt_script():
    """Path to CPT's script.js, downloading the official
    release zip on first use. None when unavailable."""
    folder = os.path.join(_state_dir(), "cpt")
    path = os.path.join(
        folder, "script-%s.js" % CPT_VERSION)
    if os.path.exists(path):
        return path
    try:
        import io
        import zipfile

        import httpx
        with httpx.Client(**_httpx_kwargs()) as client:
            r = client.get(CPT_URL)
            r.raise_for_status()
        zf = zipfile.ZipFile(io.BytesIO(r.content))
        data = zf.read("script.js")
        os.makedirs(folder, exist_ok=True)
        with open(path, "wb") as f:
            f.write(data)
        _debug_log("cpt: downloaded script.js (%d bytes)"
                   % len(data))
        return path
    except Exception as e:
        _debug_log("cpt: download failed: %r" % (e,))
        return None


TWUI_EXTRA_JS = r"""
(function () {
  if (window.__twuiExtra) return;
  window.__twuiExtra = true;
  function hide() {
    document.querySelectorAll('header a').forEach(
      function (a) {
        var t = (a.textContent || '').trim();
        if (t.indexOf('記事') === 0) {
          a.style.setProperty('display', 'none',
                              'important');
        }
      });
  }
  hide();
  new MutationObserver(hide).observe(
    document,
    {childList: true, subtree: true});
})();
"""


def _seed_js(auth_token, ct0):
    """JS that plants the TUI login's session cookies into the
    webview (document.cookie can create them; the HttpOnly flag
    is only a read restriction, the server accepts the values),
    then reloads into the logged-in home timeline."""
    def q(s):
        return str(s).replace("\\", "\\\\").replace("'", "\\'")
    attrs = "; domain=.x.com; path=/; secure; samesite=lax" \
            "; max-age=31536000"
    return (
        "document.cookie='auth_token=%s%s';"
        "document.cookie='ct0=%s%s';"
        "location.replace('https://x.com/home');"
        % (q(auth_token), attrs, q(ct0), attrs))


def web_mode():
    """x.com in its own window with the clutter hidden:
    right sidebar (search / trends / who-to-follow), Premium
    and Grok nav items, view counts, and promoted posts.

    The webview profile and the TUI login (cookies.json) are
    separate stores, so on each load: if the window is logged
    out but cookies.json exists, seed the session cookies
    from it and reload — the web window inherits the TUI
    login automatically."""
    import webview

    _debug_log("web: start (exe=%s prefix=%s)"
               % (sys.executable, sys.prefix))
    # route pywebview's own logger into the debug log so
    # WebView2 initialization errors become visible
    try:
        import logging
        _lg = logging.getLogger("pywebview")
        _lg.setLevel(logging.DEBUG)
        _lg.addHandler(logging.FileHandler(
            os.path.join(
                os.path.dirname(os.path.abspath(__file__)),
                "login-debug.log"),
            encoding="utf-8"))
    except Exception:
        pass

    window = webview.create_window(
        "twui web", "https://x.com/home",
        width=1500, height=900)
    _debug_log("web: window created")
    state = {"seeding": False}

    cpt_source = None
    cpt_path = None
    if os.path.exists(os.path.join(
            os.path.dirname(os.path.abspath(__file__)),
            "no-cpt.txt")):
        _debug_log("web: CPT disabled via no-cpt.txt")
    else:
        cpt_path = _cpt_script()
    if cpt_path:
        try:
            with open(cpt_path, encoding="utf-8") as f:
                cpt_source = f.read()
        except Exception:
            cpt_source = None
    bridge_js = _cpt_bridge_js() if cpt_source else None

    def apply_tweaks(window):
        """CPT when available (bridge first, then its
        script, once per document); CLEAN_JS otherwise.
        TWUI_EXTRA_JS (hides the Articles nav item, which
        CPT has no option for) runs in both cases."""
        if cpt_source:
            try:
                if not window.evaluate_js(
                        "!!window.__twuiCptLoaded"):
                    window.run_js(
                        "window.__twuiCptLoaded = true;")
                    window.run_js(bridge_js)
                    window.run_js(cpt_source)
                    _debug_log("web: CPT injected")
            except Exception as e:
                _debug_log("web: CPT inject failed: %r"
                           % (e,))
        else:
            try:
                window.run_js(CLEAN_JS)
            except Exception:
                pass
        try:
            window.run_js(TWUI_EXTRA_JS)
        except Exception:
            pass

    def apply_icon(window):
        # NOTE: the parameter must be named "window" for
        # pywebview to pass it (see on_loaded).
        ico = os.path.join(
            os.path.dirname(os.path.abspath(__file__)),
            "twui.ico")
        if not os.path.exists(ico):
            return
        try:
            from System.Drawing import Icon
            window.native.Icon = Icon(ico)
            _debug_log("web: window icon set (native)")
            return
        except Exception as e:
            _debug_log("web: icon native failed: %r" % (e,))
        try:
            import ctypes
            hwnd = int(window.native.Handle.ToInt64())
            user32 = ctypes.windll.user32
            for which, size in ((0, 16), (1, 32)):
                h = user32.LoadImageW(
                    None, ico, 1, size, size, 0x10)
                if h:
                    user32.SendMessageW(hwnd, 0x80, which, h)
            _debug_log("web: window icon set (ctypes)")
        except Exception as e:
            _debug_log("web: icon ctypes failed: %r" % (e,))

    window.events.shown += apply_icon

    def _on_loaded_bg(window):
        _debug_log("web: loaded (bg start)")
        apply_tweaks(window)
        if state["seeding"]:
            state["seeding"] = False
            return
        try:
            logged_in = window.evaluate_js(
                "!!document.querySelector("
                "'[data-testid=\"SideNav_AccountSwitcher_Button\"]'"
                ")")
        except Exception:
            logged_in = True  # can't tell; don't touch anything
        if logged_in:
            _debug_log("web: loaded (bg done, logged in)")
            return
        try:
            with open(_cookies_path(), encoding="utf-8") as f:
                c = json.load(f)
            js = _seed_js(c["auth_token"], c["ct0"])
        except Exception:
            return
        state["seeding"] = True
        _debug_log("web: seeding session from cookies.json")
        try:
            window.run_js(js)
        except Exception:
            state["seeding"] = False
        _debug_log("web: loaded (bg done)")

    def on_loaded(window):
        # NOTE: pywebview passes the window only when the
        # parameter is literally named "window".
        # The JS work runs on a worker thread: evaluate_js
        # called on the UI thread inside this event can
        # deadlock the window ("Not Responding").
        import threading
        threading.Thread(target=_on_loaded_bg,
                         args=(window,),
                         daemon=True).start()

    window.events.loaded += on_loaded
    _debug_log("web: starting webview")
    webview.start(private_mode=False,
                  storage_path=_webview_storage())
    _debug_log("web: webview exited")


# ----------------------------------------------------------------
# data layer
# ----------------------------------------------------------------

def make_client():
    from twikit import Client
    with open(_cookies_path(), encoding="utf-8") as f:
        cookies = json.load(f)
    kwargs = {"timeout": 60.0}
    proxy = (os.environ.get("https_proxy")
             or os.environ.get("HTTPS_PROXY"))
    if proxy:
        kwargs["proxy"] = proxy
        kwargs["trust_env"] = False
        ca = "/etc/ssl/certs/ca-certificates.crt"
        if os.path.exists(ca):
            kwargs["verify"] = ca
    client = Client("en-US", **kwargs)
    client.set_cookies({"auth_token": cookies["auth_token"],
                        "ct0": cookies["ct0"]})
    return client


async def fetch(client, mode, arg=None, count=COUNT):
    if mode == "home":
        return await client.get_timeline(count=count) or []
    if mode == "latest":
        return await client.get_latest_timeline(count=count) or []
    if mode == "user":
        user = await client.get_user_by_screen_name(arg)
        return await client.get_user_tweets(user.id, "Tweets",
                                            count=count) or []
    if mode == "search":
        return await client.search_tweet(arg, "Latest",
                                         count=count) or []
    raise ValueError(mode)


# ----------------------------------------------------------------
# formatting
# ----------------------------------------------------------------

def rel_time(tweet):
    dt = getattr(tweet, "created_at_datetime", None)
    if dt is None:
        return str(getattr(tweet, "created_at", ""))[:16]
    secs = (datetime.now(timezone.utc) - dt).total_seconds()
    if secs < 3600:
        return "%dm" % max(1, secs // 60)
    if secs < 86400:
        return "%dh" % (secs // 3600)
    if secs < 7 * 86400:
        return "%dd" % (secs // 86400)
    return dt.astimezone(JST).strftime("%m/%d")


def fmt_text(tweet):
    return html.unescape(tweet.full_text or tweet.text or "")


_LINK_RE = re.compile(r"(https?://\S+|@\w+|#\S+)")


def rich_body(text):
    """Rich Text with links/mentions/hashtags in X blue."""
    from rich.text import Text
    out = Text()
    for part in _LINK_RE.split(text):
        if not part:
            continue
        if _LINK_RE.fullmatch(part):
            out.append(part, style=ACCENT)
        else:
            out.append(part)
    return out


def card_text(tweet):
    from rich.text import Text
    u = tweet.user
    t = Text()
    initial = (u.name or "?").strip()[:1] or "?"
    t.append(" %s " % initial, style="bold white on #536471")
    t.append("  ")
    t.append(u.name, style="bold white")
    t.append(" @%s · %s\n" % (u.screen_name, rel_time(tweet)),
             style="dim")
    t.append_text(rich_body(fmt_text(tweet)))
    t.append("\n")
    t.append("Rep %d    RT %d    ♥ %d" % (tweet.reply_count,
                                          tweet.retweet_count,
                                          tweet.favorite_count),
             style="dim")
    return t


def dump_line(tweet):
    u = tweet.user
    return "%s @%s · %s\n%s\nRep %s  RT %s  ♥ %s" % (
        u.name, u.screen_name, rel_time(tweet), fmt_text(tweet),
        tweet.reply_count, tweet.retweet_count,
        tweet.favorite_count)


# ----------------------------------------------------------------
# images (avatars / media): download + disk cache in state dir
# ----------------------------------------------------------------

def _httpx_kwargs():
    kwargs = {"timeout": 30.0, "follow_redirects": True,
              "headers": {"User-Agent": "Mozilla/5.0"}}
    proxy = (os.environ.get("https_proxy")
             or os.environ.get("HTTPS_PROXY"))
    if proxy:
        kwargs["proxy"] = proxy
        kwargs["trust_env"] = False
        ca = "/etc/ssl/certs/ca-certificates.crt"
        if os.path.exists(ca):
            kwargs["verify"] = ca
    return kwargs


def _cache_file(kind, url):
    import hashlib
    key = hashlib.md5(url.encode()).hexdigest()[:20]
    return os.path.join(_state_dir(), "cache", kind, key + ".jpg")


async def _fetch_image(url, cache_file):
    if os.path.exists(cache_file):
        return cache_file
    import httpx
    async with httpx.AsyncClient(**_httpx_kwargs()) as cl:
        r = await cl.get(url)
        r.raise_for_status()
    os.makedirs(os.path.dirname(cache_file), exist_ok=True)
    tmp = cache_file + ".tmp"
    with open(tmp, "wb") as f:
        f.write(r.content)
    os.replace(tmp, cache_file)
    return cache_file


def _load_pil(path):
    from PIL import Image
    im = Image.open(path)
    im.load()
    return im.convert("RGB")


def _placeholder(name, seed):
    from PIL import Image, ImageDraw, ImageFont
    import hashlib
    palette = ["#1D9BF0", "#7856FF", "#F91880", "#00BA7C",
               "#FFAD1F", "#FF7A00", "#E0245E", "#536471"]
    n = int(hashlib.md5((seed or "?").encode()).hexdigest()[:8],
            16)
    img = Image.new("RGB", (96, 96), palette[n % len(palette)])
    d = ImageDraw.Draw(img)
    ch = (name or "?").strip()[:1] or "?"
    try:
        font = ImageFont.load_default(size=52)
    except Exception:
        font = ImageFont.load_default()
    d.text((48, 50), ch, fill="white", font=font, anchor="mm")
    return img


def avatar_url(user):
    u = getattr(user, "profile_image_url", "") or ""
    return u.replace("_normal.", "_bigger.")


def media_entries(tweet):
    out = []
    for m in (getattr(tweet, "media", None) or []):
        url = getattr(m, "media_url", None)
        if not url:
            continue
        kind = getattr(m, "type", "photo")
        full = url + "?name=medium" if kind == "photo" else url
        out.append({"kind": kind, "url": full,
                    "dur": getattr(m, "duration_millis", None)})
    return out


def header_text(tweet):
    from rich.text import Text
    u = tweet.user
    t = Text()
    t.append(u.name, style="bold white")
    if getattr(u, "verified", False) or \
            getattr(u, "is_blue_verified", False):
        t.append(" ✓", style=ACCENT)
    t.append(" @%s · %s" % (u.screen_name, rel_time(tweet)),
             style="dim")
    return t


def counts_text(tweet):
    from rich.text import Text
    t = Text()
    t.append("Rep %d    RT %d    ♥ %d" % (tweet.reply_count,
                                          tweet.retweet_count,
                                          tweet.favorite_count),
             style="dim")
    entries = media_entries(tweet)
    if entries:
        bits = []
        photos = sum(1 for e in entries if e["kind"] == "photo")
        if photos:
            bits.append("画像%d" % photos)
        for e in entries:
            if e["kind"] != "photo":
                if e["dur"]:
                    bits.append("動画 %d:%02d" % (
                        e["dur"] // 60000, (e["dur"] // 1000) % 60))
                else:
                    bits.append("動画")
        t.append("   · " + " ".join(bits), style=ACCENT)
    return t


# ----------------------------------------------------------------
# TUI
# ----------------------------------------------------------------

def run_tui():
    from textual.app import App, ComposeResult
    from textual.containers import Horizontal, Vertical
    from textual.widgets import Input, ListItem, ListView, Static

    try:
        from textual_image.widget import AutoImage
        HAS_IMG = True
    except Exception:
        AutoImage = None
        HAS_IMG = False

    class TweetItem(ListItem):
        def __init__(self, tweet):
            self.tweet = tweet
            self.avatar_widget = None
            kids = []
            if HAS_IMG:
                self.avatar_widget = AutoImage(
                    _placeholder(tweet.user.name,
                                 tweet.user.screen_name),
                    classes="avatar")
                kids.append(self.avatar_widget)
            else:
                kids.append(Static(
                    " %s " % (tweet.user.name or "?")[:1],
                    classes="avatar-fallback"))
            kids.append(Vertical(
                Static(header_text(tweet)),
                Static(rich_body(fmt_text(tweet))),
                Static(counts_text(tweet)),
                classes="card-body"))
            super().__init__(Horizontal(*kids, classes="card"))

    class MenuItem(ListItem):
        def __init__(self, label, action):
            self.act = action
            super().__init__(Static(label))

    class TwuiApp(App):
        CSS = """
        Screen { background: #000000; }
        #sidebar {
            width: 22; height: 100%;
            border-right: solid #2F3336; padding: 1 1;
        }
        #logo { color: #1D9BF0; text-style: bold; padding-bottom: 1; }
        #menu { height: auto; background: #000000; }
        #menu > ListItem { padding: 0 1; }
        #menu > ListItem.--highlight { background: #16181C; }
        #status { color: #71767B; padding-top: 1; }
        #main { width: 1fr; }
        #query { border: solid #2F3336; margin: 1 1 0 1; }
        #content { height: 1fr; }
        #tweets { background: #000000; width: 1fr; }
        #tweets > ListItem {
            padding: 1 1; border-bottom: solid #2F3336;
        }
        #tweets > ListItem.--highlight { background: #080808; }
        .card { height: auto; }
        .avatar { width: 5; height: 3; margin-right: 1; }
        .avatar-fallback {
            width: 3; height: 1; margin-right: 1;
            background: #536471; color: white; text-style: bold;
        }
        .card-body { width: 1fr; height: auto; }
        #preview {
            width: 46; border-left: solid #2F3336; padding: 1;
        }
        #pv-img { height: 22; width: 100%; }
        #pv-head { padding-bottom: 1; }
        #pv-note { color: #71767B; padding-top: 1; }
        """
        BINDINGS = [("1", "view('home')", "Home"),
                    ("2", "view('latest')", "Following"),
                    ("r", "refresh", "Refresh"),
                    ("[", "pv_step(-1)", "Prev media"),
                    ("]", "pv_step(1)", "Next media"),
                    ("q", "quit", "Quit"),
                    ("ctrl+q", "quit", "Quit")]

        def __init__(self):
            super().__init__()
            self.client = make_client()
            self.mode = "home"
            self.arg = None
            self._pv_tweet = None
            self._pv_media = []
            self._pv_idx = 0
            self._pv_gen = 0

        def compose(self) -> ComposeResult:
            with Horizontal():
                with Vertical(id="sidebar"):
                    yield Static("𝕏  twui", id="logo")
                    yield ListView(
                        MenuItem("ホーム", "home"),
                        MenuItem("フォロー中", "latest"),
                        MenuItem("終了", "quit"),
                        id="menu")
                    yield Static("", id="status")
                with Vertical(id="main"):
                    yield Input(
                        placeholder="@user でユーザーの投稿 / "
                                    "そのまま入力で検索 / Enterで実行",
                        id="query")
                    with Horizontal(id="content"):
                        yield ListView(id="tweets")
                        with Vertical(id="preview"):
                            yield Static("ツイートを選ぶと、ここに"
                                         "画像と全文が出ます",
                                         id="pv-head")
                            if HAS_IMG:
                                yield AutoImage(None, id="pv-img")
                            yield Static("", id="pv-note")

        async def on_mount(self):
            if os.environ.get("TWUI_DEBUG"):
                _debug_log("on_mount HAS_IMG=%s" % HAS_IMG)
            await self.load()
            self.query_one("#tweets").focus()

        async def load(self):
            status = self.query_one("#status", Static)
            status.update("loading…")
            try:
                tweets = await fetch(self.client, self.mode,
                                     self.arg)
            except Exception as e:
                status.update("error: %s" % e)
                return
            lv = self.query_one("#tweets", ListView)
            await lv.clear()
            scheduled = 0
            for t in tweets:
                item = TweetItem(t)
                await lv.append(item)
                if HAS_IMG and item.avatar_widget is not None:
                    self.run_worker(self._fill_avatar(item),
                                    group="img", exclusive=False)
                    scheduled += 1
            if os.environ.get("TWUI_DEBUG"):
                _debug_log("load: %d tweets, %d avatar workers"
                           % (len(tweets), scheduled))
            label = {"home": "ホーム", "latest": "フォロー中",
                     "user": "@" + str(self.arg),
                     "search": "検索: " + str(self.arg)}[self.mode]
            status.update("%s\n%d件" % (label, len(tweets)))
            if tweets:
                self._show_preview(tweets[0])

        async def _fill_avatar(self, item):
            url = avatar_url(item.tweet.user)
            if not url:
                return
            try:
                path = await _fetch_image(url,
                                          _cache_file("avatars",
                                                      url))
                item.avatar_widget.image = _load_pil(path)
                if os.environ.get("TWUI_DEBUG"):
                    _debug_log("avatar ok: %s" % url)
            except Exception as e:
                if os.environ.get("TWUI_DEBUG"):
                    _debug_log("avatar FAIL: %s (%s)" % (url, e))

        def _show_preview(self, tweet):
            self._pv_tweet = tweet
            self._pv_media = media_entries(tweet)
            self._pv_idx = 0
            self._pv_gen += 1
            head = self.query_one("#pv-head", Static)
            from rich.text import Text
            t = Text()
            t.append_text(header_text(tweet))
            t.append("\n\n")
            t.append_text(rich_body(fmt_text(tweet)))
            t.append("\n\n")
            t.append_text(counts_text(tweet))
            head.update(t)
            self._pv_apply()

        def _pv_apply(self):
            if not HAS_IMG:
                return
            img = self.query_one("#pv-img")
            note = self.query_one("#pv-note", Static)
            if self._pv_media:
                e = self._pv_media[self._pv_idx]
                label = "画像" if e["kind"] == "photo" else "動画"
                note.update("%s %d/%d  （ [ ] で切替 ）" % (
                    label, self._pv_idx + 1,
                    len(self._pv_media)))
                gen = self._pv_gen
                self.run_worker(self._fill_preview(e["url"], gen),
                                group="pv", exclusive=True)
            else:
                note.update("メディアなし")
                tweet = self._pv_tweet
                if tweet is not None:
                    url = avatar_url(tweet.user)
                    if url:
                        gen = self._pv_gen
                        self.run_worker(
                            self._fill_preview(url, gen),
                            group="pv", exclusive=True)

        async def _fill_preview(self, url, gen):
            try:
                path = await _fetch_image(
                    url, _cache_file("media", url))
                pil = _load_pil(path)
            except Exception:
                return
            if gen != self._pv_gen:
                return
            try:
                self.query_one("#pv-img").image = pil
            except Exception:
                pass

        def action_pv_step(self, delta):
            if not self._pv_media:
                return
            self._pv_idx = (self._pv_idx + delta) % \
                len(self._pv_media)
            self._pv_apply()

        def on_list_view_highlighted(self, event):
            if event.list_view.id == "tweets":
                item = event.item
                if isinstance(item, TweetItem):
                    self._show_preview(item.tweet)

        async def on_input_submitted(self, event):
            q = (event.value or "").strip()
            if not q:
                return
            if q.startswith("@"):
                self.mode, self.arg = "user", q[1:]
            else:
                self.mode, self.arg = "search", q
            await self.load()
            self.query_one("#tweets").focus()

        async def on_list_view_selected(self, event):
            if event.list_view.id != "menu":
                return
            item = event.item
            if not isinstance(item, MenuItem):
                return
            if item.act == "quit":
                self.exit()
            else:
                self.mode, self.arg = item.act, None
                await self.load()
                self.query_one("#tweets").focus()

        async def action_view(self, mode):
            self.mode, self.arg = mode, None
            await self.load()

        async def action_refresh(self):
            await self.load()

    TwuiApp().run()



def main():
    args = sys.argv[1:]
    if "--web" in args:
        web_mode()
        return
    if "--login" in args:
        try:
            ok = login()
        except Exception as e:
            print("ログインウィンドウを開けませんでした: %s" % e)
            ok = False
        print("ログインを保存しました。" if ok
              else "ログインが完了しませんでした。")
        if not ok:
            sys.exit(1)
        return
    if args and args[0] == "--dump":
        mode = args[1]
        arg = args[2] if len(args) > 2 else None

        async def go():
            client = make_client()
            tweets = await fetch(client, mode, arg, count=10)
            for t in tweets:
                print(dump_line(t))
                print("---")
        asyncio.run(go())
        return
    if not ensure_login():
        sys.exit(1)
    run_tui()


if __name__ == "__main__":
    main()
