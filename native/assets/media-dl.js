// twui media download button: adds a download
// action to every tweet that carries media. The
// click posts the tweet id (plus the photo URLs
// visible in the DOM, as a fallback) to the host,
// which saves the originals — photos at original
// size, videos at the best variant the API
// offered (the host learns those from the page's
// own API responses; video file URLs never appear
// in the DOM).

(function () {
  if (window.__twuiMediaDl) return;
  window.__twuiMediaDl = true;

  var style = document.createElement('style');
  style.textContent =
    '.twui-dl-btn{color:rgb(113,118,123);' +
    'transition:color .2s,background-color .2s;}' +
    '.twui-dl-btn:hover{color:rgb(29,155,240);' +
    'background-color:rgba(29,155,240,.1);}';
  (document.head || document.documentElement)
    .appendChild(style);

  var ICON =
    '<svg viewBox="0 0 24 24" width="18" ' +
    'height="18" fill="currentColor" ' +
    'aria-hidden="true">' +
    '<path d="M19 9h-4V3H9v6H5l7 7 7-7z' +
    'M5 18v2h14v-2H5z"/></svg>';

  function tweetIdOf(article) {
    var links = article.querySelectorAll(
      'a[href*="/status/"]');
    for (var i = 0; i < links.length; i++) {
      var m = /\/status\/(\d+)/.exec(
        links[i].getAttribute('href') || '');
      if (m) return m[1];
    }
    return null;
  }

  // The tweet author's screen name, from the
  // author link in the tweet's header. Always
  // available in the DOM, unlike the API-derived
  // name — the host uses it for the file name.
  function authorOf(article) {
    var scope = article.querySelector(
      '[data-testid="User-Name"]') || article;
    var links = scope.querySelectorAll(
      'a[href^="/"]');
    for (var i = 0; i < links.length; i++) {
      var m = /^\/([A-Za-z0-9_]{1,15})$/.exec(
        links[i].getAttribute('href') || '');
      if (m) return m[1];
    }
    return null;
  }

  function collectImages(article) {
    var urls = [];
    var imgs = article.querySelectorAll(
      'img[src*="pbs.twimg.com/media"]');
    for (var i = 0; i < imgs.length; i++) {
      var src = imgs[i].src || '';
      var base = src.split('?')[0];
      var fm = /[?&]format=(\w+)/.exec(src);
      var ext = base.substring(
        base.lastIndexOf('.') + 1);
      var url = base + '?format=' +
        (fm ? fm[1] : ext) + '&name=orig';
      if (urls.indexOf(url) < 0) urls.push(url);
    }
    return urls;
  }

  // Same item shape the sniffer builds, from a
  // media object (tweet entities / syndication
  // mediaDetails share the field names).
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
        return {
          url: url + (url.indexOf('?') >= 0
            ? '&name=orig' : '?name=orig'),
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

  function addButton(article) {
    var group = article.querySelector(
      '[role="group"]');
    if (!group) return;
    if (article.getAttribute('data-twui-dl') &&
        group.querySelector('.twui-dl-btn')) {
      return;
    }
    var hasMedia = article.querySelector(
      'img[src*="pbs.twimg.com/media"], video, ' +
      '[data-testid="tweetPhoto"]');
    if (!hasMedia) return;
    article.setAttribute('data-twui-dl', '1');
    var btn = document.createElement('div');
    btn.setAttribute('role', 'button');
    btn.setAttribute('title',
      'メディアをダウンロード');
    btn.className = 'twui-dl-btn';
    btn.innerHTML = ICON;
    btn.style.cssText =
      'display:flex;align-items:center;' +
      'justify-content:center;min-width:34px;' +
      'height:20px;align-self:center;' +
      'border-radius:9999px;' +
      'cursor:pointer;flex-shrink:0;';
    // Capture phase + stopPropagation: an article
    // click would otherwise navigate to the tweet.
    btn.addEventListener('click', function (ev) {
      ev.preventDefault();
      ev.stopPropagation();
      btn.style.color = 'rgb(29,155,240)';
      setTimeout(function () {
        btn.style.color = '';
      }, 1200);
      // Post at once: the host resolves the media
      // (sniffer cache, then its own syndication
      // lookup — the page's fetch to that endpoint
      // is blocked by the page's CSP, the host's
      // is not).
      try {
        window.chrome.webview.postMessage(
          'twui:download:' + JSON.stringify({
            id: tweetIdOf(article),
            images: collectImages(article),
            items: [],
            authorName: authorOf(article),
            diag: {
              imgs: article.querySelectorAll('img')
                .length,
              videos: article
                .querySelectorAll('video').length,
              srcs: Array.prototype.slice.call(
                article.querySelectorAll('img'), 0, 4)
                .map(function (im) {
                  return (im.getAttribute('src') ||
                    '').substring(0, 70);
                })
            }
          }));
      } catch (e) {}
    }, true);
    group.appendChild(btn);
  }

  function scan() {
    var arts = document.querySelectorAll(
      'article[data-testid="tweet"]');
    for (var i = 0; i < arts.length; i++) {
      try { addButton(arts[i]); } catch (e) {}
    }
  }

  var queued = false;
  function queueScan() {
    if (queued) return;
    queued = true;
    setTimeout(function () {
      queued = false;
      scan();
    }, 250);
  }

  scan();
  new MutationObserver(queueScan).observe(
    document, { childList: true, subtree: true });
})();
