
(function () {
  if (window.__twuiCptBridge) return;
  window.__twuiCptBridge = true;
  var KEY = 'twuiCptConfig';
  var SEED = __SEED_JSON__;
  var SEED_HASH = '__SEED_HASH__';
  function load() {
    try {
      var v = JSON.parse(localStorage.getItem(KEY));
      // A stored scalar/array would break the
      // settings merge below (and then every
      // listener registration after it).
      return (v && typeof v === 'object' &&
        !Array.isArray(v)) ? v : {};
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
  // Reading localStorage itself can throw
  // (blocked storage / opaque origin); that
  // must not kill the script before the
  // message listeners below are registered.
  var seedHash = null;
  try {
    seedHash = localStorage.getItem('twuiCptSeedHash');
  } catch (e) {}
  if (SEED && typeof SEED === 'object' &&
      !Array.isArray(SEED) &&
      seedHash !== SEED_HASH) {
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
    var ch;
    try {
      ch = new BroadcastChannel(d.channelName);
    } catch (e) { return; }
    window.__twuiCptChannel = d.channelName;
    window.__twuiCptCh = ch;
    ch.addEventListener('message', function (msg) {
      var changes = msg.data || {};
      var cur = load();
      if (changes.settings &&
          typeof changes.settings === 'object' &&
          Object.keys(changes.settings).length) {
        cur.settings = Object.assign(
          {}, (cur.settings &&
            typeof cur.settings === 'object'
            ? cur.settings : {}), changes.settings);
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
    if (d.config.settings &&
        typeof d.config.settings === 'object') {
      cur.settings = Object.assign(
        {}, (cur.settings &&
          typeof cur.settings === 'object'
          ? cur.settings : {}), d.config.settings);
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
