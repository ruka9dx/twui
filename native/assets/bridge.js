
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
      /* CPT treats a change message's settings as a
         COMPLETE snapshot ("Storage events contain a
         complete snapshot"): it rebuilds its live
         settings as defaults + config.settings. So
         forward the full stored settings, never just
         the diff, or every other override falls back
         to defaults in the page until the next reload. */
      out.settings = cur.settings;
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
