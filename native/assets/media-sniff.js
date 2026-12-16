// twui media sniffer: registered by the host as
// a document-created script, so it wraps fetch /
// XMLHttpRequest before the page's own code runs
// and sees every API response — including the
// first timeline load. From each /i/api/ JSON it
// extracts tweet media (original photo URLs and
// the best-bitrate MP4 variant per video) and
// posts compact maps to the host, which is how
// the download button learns the file URLs (they
// never appear in the DOM). Touches no DOM.
// The first few events also post short 'twui:
// sniff:' diagnostics, which land in the host's
// log — they exist because the first version of
// this capture silently never fired.

(function () {
  if (window.__twuiSniff) return;
  window.__twuiSniff = true;

  function diag(msg) {
    try {
      window.chrome.webview.postMessage(
        'twui:sniff: ' + msg);
    } catch (e) {}
  }

  var apiSeen = 0;
  var extractSeen = 0;

  function noteApi(url) {
    apiSeen++;
    if (apiSeen <= 3) {
      var tail = url.substring(
        url.lastIndexOf('/') + 1);
      diag('api ' + apiSeen + ' ' + tail);
    }
  }

  function buildItem(m) {
    try {
      if (!m || typeof m !== 'object') return null;
      if (m.type === 'photo') {
        var url = m.media_url_https;
        if (!url) return null;
        var path = url.split('?')[0];
        var dot = path.lastIndexOf('.');
        var ext = dot >= 0
          ? path.substring(dot).toLowerCase()
          : '.jpg';
        // Replace an existing name= size
        // instead of appending a second one
        // (the first parameter would win and
        // the download would stay small).
        var orig = /[?&]name=/.test(url)
          ? url.replace(/([?&]name=)[^&]*/,
              '$1orig')
          : url + (url.indexOf('?') >= 0
              ? '&name=orig' : '?name=orig');
        return {
          url: orig,
          ext: ext,
          video: false
        };
      }
      if (m.type === 'video' ||
          m.type === 'animated_gif') {
        var variants =
          (m.video_info || {}).variants || [];
        var best = null;
        var bestBitrate = -1;
        for (var i = 0; i < variants.length; i++) {
          var v = variants[i];
          if (!v ||
              v.content_type !== 'video/mp4' ||
              !v.url) {
            continue;
          }
          var bitrate = v.bitrate || 0;
          if (bitrate > bestBitrate) {
            bestBitrate = bitrate;
            best = v.url;
          }
        }
        if (!best) return null;
        return { url: best, ext: '.mp4', video: true };
      }
    } catch (e) {}
    return null;
  }

  function extract(root) {
    var users = {};
    var tweets = {};
    var budget = 3000000;
    var visited = 0;
    // Key diagnostics are one-shot (first
    // large response / first few extracts);
    // collecting them on every response
    // taxed every API payload for nothing.
    var wantKeys = !window.__twuiKeyDump;
    var wantCounts = extractSeen < 5;
    var keySet = wantKeys ? {} : null;
    var keyCounts = {
      legacy: 0, media_url_https: 0, video_info: 0
    };
    (function walk(node) {
      if (!node || typeof node !== 'object' ||
          budget-- <= 0) {
        return;
      }
      visited++;
      var legacy = node.legacy;
      if (legacy && typeof legacy === 'object') {
        if (legacy.screen_name && legacy.id_str) {
          users[legacy.id_str] =
            legacy.screen_name;
        }
        var media = null;
        if (legacy.extended_entities &&
            legacy.extended_entities.media) {
          media = legacy.extended_entities.media;
        } else if (legacy.entities &&
                   legacy.entities.media) {
          media = legacy.entities.media;
        }
        if (legacy.id_str && media &&
            media.length) {
          var items = [];
          for (var i = 0; i < media.length; i++) {
            var item = buildItem(media[i]);
            if (item) items.push(item);
          }
          if (items.length) {
            // The same tweet can appear twice
            // in one payload (timeline entry +
            // quoted/retweet copy) with a
            // truncated media list; never let
            // the shorter copy overwrite the
            // fuller one.
            var prev = tweets[legacy.id_str];
            if (!prev ||
                items.length >= prev.items.length) {
              tweets[legacy.id_str] = {
                author: legacy.user_id_str ||
                  (prev && prev.author) || null,
                items: items
              };
            }
          }
        }
      }
      for (var key in node) {
        if (keySet) keySet[key] = 1;
        if (wantCounts) {
          if (key === 'legacy') {
            keyCounts.legacy++;
          } else if (key === 'media_url_https') {
            keyCounts.media_url_https++;
          } else if (key === 'video_info') {
            keyCounts.video_info++;
          }
        }
        if (Object.prototype.hasOwnProperty.call(
            node, key)) {
          walk(node[key]);
        }
      }
    })(root);
    // Once per page, dump the field names of a
    // large response: ground truth about the
    // current API schema, instead of guessing
    // whether 'legacy' and friends still exist.
    if (!window.__twuiKeyDump && visited > 3000) {
      window.__twuiKeyDump = true;
      diag('keys: ' + Object.keys(keySet).sort()
        .join(',').substring(0, 750));
    }
    var count = Object.keys(tweets).length;
    extractSeen++;
    if (extractSeen <= 5) {
      diag('extract ' + extractSeen +
        ' tweets=' + count +
        ' users=' + Object.keys(users).length +
        ' keys legacy=' + keyCounts.legacy +
        ' media=' + keyCounts.media_url_https +
        ' video=' + keyCounts.video_info);
    }
    if (count > 0) {
      try {
        window.chrome.webview.postMessage(
          'twui:media:' + JSON.stringify({
            users: users,
            tweets: tweets
          }));
      } catch (e) {}
    }
  }

  function isApi(url) {
    return typeof url === 'string' &&
      url.indexOf('/i/api/') >= 0;
  }

  try {
    var origFetch = window.fetch;
    if (origFetch) {
      window.fetch = function () {
        var args = arguments;
        return origFetch.apply(this, args)
          .then(function (resp) {
            try {
              var req = args[0];
              var url = (req && req.url) ||
                (req ? String(req) : '');
              if (isApi(url)) {
                noteApi(url);
                // Cloning + JSON-parsing every
                // API body (media, text, errors)
                // doubles its memory; only JSON
                // responses can carry media maps.
                var ct = '';
                try {
                  ct = resp.headers.get(
                    'content-type') || '';
                } catch (e2) {}
                if (!ct ||
                    ct.indexOf('json') >= 0) {
                  resp.clone().json()
                    .then(extract)
                    .catch(function () {});
                }
              }
            } catch (e) {}
            return resp;
          });
      };
    }

    var origOpen = XMLHttpRequest.prototype.open;
    var origSend = XMLHttpRequest.prototype.send;
    XMLHttpRequest.prototype.open =
      function (method, url) {
        this.__twuiUrl = url;
        return origOpen.apply(this, arguments);
      };
    XMLHttpRequest.prototype.send = function () {
      var xhr = this;
      // One listener per XHR object, installed
      // once: page code reuses XHR objects, and
      // a fresh 'load' listener per send()
      // accumulated forever, re-extracting the
      // same response once per past send.
      // __twuiPending marks whether the CURRENT
      // request is an API call worth sniffing;
      // it is reset by every send(), so a
      // reused object never sniffs a later
      // non-API response (or misses an API one
      // after a non-API one). Assigning
      // xhr.onload instead would overwrite the
      // page's own handler, so don't.
      xhr.__twuiPending = isApi(xhr.__twuiUrl);
      if (xhr.__twuiPending) {
        noteApi(xhr.__twuiUrl);
        if (!xhr.__twuiListening) {
          xhr.__twuiListening = true;
          xhr.addEventListener('load',
            function () {
              if (!xhr.__twuiPending) return;
              xhr.__twuiPending = false;
              try {
                if (xhr.responseType === '' ||
                    xhr.responseType === 'text') {
                  extract(JSON.parse(
                    xhr.responseText));
                } else if (
                    xhr.responseType === 'json' &&
                    xhr.response) {
                  extract(xhr.response);
                }
              } catch (e) {}
            });
        }
      }
      return origSend.apply(this, arguments);
    };

    diag('installed fetch=' + typeof origFetch);
  } catch (e) {
    diag('install error ' +
      ((e && e.message) || e));
  }
})();
