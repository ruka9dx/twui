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

  // Tray + arrow, mirroring X's share icon
  // (same tray, arrow pointing down into it).
  var ICON =
    '<svg viewBox="0 0 24 24" ' +
    'fill="currentColor" aria-hidden="true">' +
    '<path d="M11 2h2v8.59l3.3-3.3 1.41 1.41' +
    'L12 14.41 6.29 8.7 7.7 7.29 11 10.59V2z' +
    'M21 15l-.02 3.51c0 1.38-1.12 2.49-2.5' +
    ' 2.49h-13C4.12 21 3 19.88 3 18.5V15h2' +
    'v3.5c0 .28.22.5.5.5h13c.28 0 .5-.22' +
    '.5-.5V15h2z"/></svg>';

  // The bookmark/share pair lives in its
  // own cluster at the right end of the
  // action bar. Our buttons join that
  // cluster (cloned from the share
  // button's wrapper) so the pitch matches
  // X's own; appended to the bar itself
  // they were squeezed by its
  // space-between layout.
  function actionCluster(group) {
    var bm = group.querySelector(
      '[data-testid="bookmark"]');
    if (!bm) return null;
    var node = bm;
    while (node.parentElement &&
        node.parentElement !== group) {
      node = node.parentElement;
    }
    // node is the group child holding the
    // bookmark; the cluster is the element
    // whose children are the bookmark and
    // share wrappers.
    var wrap = bm;
    while (wrap.parentElement &&
        wrap.parentElement !== node) {
      wrap = wrap.parentElement;
    }
    if (wrap === node) return null;
    // The cluster must hold a second
    // action (share) beside the bookmark.
    if (node.children.length < 2) {
      return null;
    }
    return node;
  }


  // Nudge our button so its centre sits
  // one native pitch (bookmark -> share)
  // to the right of the previous button.
  function svgCenter(el) {
    var svg = el.querySelector('svg') || el;
    var r = svg.getBoundingClientRect();
    return r.left + r.width / 2;
  }

  function nativePair(group) {
    var cluster = actionCluster(group);
    var host = cluster || group;
    var native = [];
    for (var i = 0;
        i < host.children.length; i++) {
      var kid = host.children[i];
      if (kid.classList &&
          (kid.classList.contains(
              'twui-dl-btn') ||
           kid.classList.contains(
              'twui-bm-btn'))) {
        continue;
      }
      if (kid.querySelector('svg')) {
        native.push(kid);
      }
    }
    // Prefer the bookmark wrapper and the
    // native action right after it (share);
    // on the tweet detail page other
    // elements can trail the bar.
    for (var j = 0; j + 1 < native.length;
        j++) {
      if (native[j].querySelector(
          '[data-testid="bookmark"]')) {
        return [native[j], native[j + 1]];
      }
    }
    return native.length >= 2
      ? [native[native.length - 2],
         native[native.length - 1]]
      : null;
  }

  function alignPitch(group, btn, prev) {
    // A few attempts: on the tweet detail
    // page the bar is still settling when
    // the button lands, and a measurement
    // taken then is rejected by the sanity
    // bounds below.
    [0, 300, 1000].forEach(function (wait) {
      setTimeout(function () {
        alignPitchOnce(group, btn, prev);
      }, wait);
    });
  }

  function alignPitchOnce(group, btn, prev) {
    requestAnimationFrame(function () {
      try {
        if (!btn.isConnected ||
            !prev.isConnected ||
            !group.contains(btn)) {
          return;
        }
        var pair = nativePair(group);
        if (!pair || !prev) return;
        var pitch = svgCenter(pair[1]) -
          svgCenter(pair[0]);
        // Sanity bounds: measuring a tweet
        // mid-recycle or off-screen gives
        // nonsense rects, and an unbounded
        // margin wrecks the whole bar.
        if (pitch < 20 || pitch > 160) {
          return;
        }
        // On the tweet detail page the
        // bookmark carries a count, so the
        // bookmark -> share pitch is far
        // wider than the cluster pitch we
        // want to match.
        if (pitch > 56) pitch = 44;
        var desired = svgCenter(prev) + pitch;
        var delta = desired - svgCenter(btn);
        if (delta < -20 || delta > 40) return;
        var cur = parseFloat(
          getComputedStyle(btn).marginLeft) || 0;
        var next = cur + delta;
        if (next < 0) next = 0;
        if (next > 24) next = 24;
        btn.style.marginLeft = next + 'px';
      } catch (e) {}
    });
  }

  function makeButton(group, className,
      title, icon) {
    var cluster = actionCluster(group);
    var host = cluster || group;
    var kids = host.children;
    for (var i = kids.length - 1; i >= 0; i--) {
      var kid = kids[i];
      if (kid.classList &&
          (kid.classList.contains(
              'twui-dl-btn') ||
           kid.classList.contains(
              'twui-bm-btn'))) {
        continue;
      }
      var svg = kid.querySelector('svg');
      if (!svg) continue;
      var clone = kid.cloneNode(true);
      var tagged = clone.querySelectorAll(
        '[data-testid]');
      for (var j = 0; j < tagged.length; j++) {
        tagged[j].removeAttribute(
          'data-testid');
      }
      clone.removeAttribute('data-testid');
      var labelled = clone.querySelectorAll(
        '[aria-label]');
      for (var k = 0; k < labelled.length; k++) {
        labelled[k].removeAttribute(
          'aria-label');
      }
      clone.removeAttribute('aria-label');
      var cloneSvg = clone.querySelector('svg');
      var holder = document.createElement(
        'div');
      holder.innerHTML = icon;
      var newSvg = holder.firstChild;
      newSvg.setAttribute('class',
        svg.getAttribute('class') || '');
      cloneSvg.parentNode.replaceChild(
        newSvg, cloneSvg);
      clone.classList.add(className);
      clone.setAttribute('title', title);
      clone.__twuiHost = host;
      return clone;
    }
    var btn = document.createElement('div');
    btn.setAttribute('role', 'button');
    btn.setAttribute('title', title);
    btn.className = className;
    btn.innerHTML = icon;
    btn.style.cssText =
      'display:flex;align-items:center;' +
      'justify-content:center;min-width:34px;' +
      'height:20px;align-self:center;' +
      'border-radius:9999px;' +
      'cursor:pointer;flex-shrink:0;';
    btn.__twuiHost = host;
    return btn;
  }

  // The button is cloned from X's share
  // button, whose inner elements carry
  // their own colour classes.
  function paintBtn(btn, color) {
    btn.style.color = color;
    var inner = btn.querySelectorAll('*');
    for (var i = 0; i < inner.length; i++) {
      inner[i].style.color = color;
    }
  }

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
    var existing = article.querySelector(
      '.twui-dl-btn');
    // Articles are recycled by the virtualized
    // timeline: a node that carried media (and
    // our button) can become a text-only tweet,
    // and vice versa. Re-decide on every scan
    // instead of trusting data-twui-dl, or the
    // download button rides along onto tweets
    // with nothing to download.
    var hasMedia = article.querySelector(
      'img[src*="pbs.twimg.com/media"], video, ' +
      '[data-testid="tweetPhoto"]');
    if (!hasMedia) {
      if (existing && existing.parentNode) {
        existing.parentNode.removeChild(existing);
      }
      article.removeAttribute('data-twui-dl');
      return;
    }
    if (existing) {
      article.setAttribute('data-twui-dl', '1');
      return;
    }
    article.setAttribute('data-twui-dl', '1');
    var btn = makeButton(group, 'twui-dl-btn',
      'メディアをダウンロード', ICON);
    // Capture phase + stopPropagation: an article
    // click would otherwise navigate to the tweet.
    btn.addEventListener('click', function (ev) {
      ev.preventDefault();
      ev.stopPropagation();
      paintBtn(btn, 'rgb(29,155,240)');
      var token = (btn.__twuiPaintToken || 0) + 1;
      btn.__twuiPaintToken = token;
      setTimeout(function () {
        // Only the latest click's timer may
        // clear the highlight.
        if (btn.__twuiPaintToken === token) {
          paintBtn(btn, 'rgb(113,118,123)');
        }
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
    (btn.__twuiHost || group)
      .appendChild(btn);
    var pair = nativePair(group);
    if (pair) alignPitch(group, btn, pair[1]);
  }

  var SELECTOR = 'article[data-testid="tweet"]';
  function scan() {
    var arts = document.querySelectorAll(SELECTOR);
    for (var i = 0; i < arts.length; i++) {
      try { addButton(arts[i]); } catch (e) {}
    }
  }

  // Mutation cost: queue only the articles a
  // mutation touched (deduped), instead of
  // rescanning every article in the timeline
  // 250ms after any DOM change anywhere.
  var pending = new Set();
  var queued = false;
  function queueNode(node) {
    if (!node || node.nodeType !== 1) return;
    var article = node.matches &&
        node.matches(SELECTOR)
      ? node
      : node.closest
        ? node.closest(SELECTOR)
        : null;
    if (article) {
      pending.add(article);
      return;
    }
    if (!node.querySelectorAll) return;
    var nested = node.querySelectorAll(SELECTOR);
    for (var i = 0; i < nested.length; i++) {
      pending.add(nested[i]);
    }
  }
  function queueScan(records) {
    for (var i = 0; i < records.length; i++) {
      queueNode(records[i].target);
      var added = records[i].addedNodes;
      for (var j = 0; j < added.length; j++) {
        queueNode(added[j]);
      }
    }
    if (queued) return;
    queued = true;
    setTimeout(function () {
      queued = false;
      var list = Array.from(pending);
      pending.clear();
      for (var k = 0; k < list.length; k++) {
        if (list[k].isConnected) {
          try { addButton(list[k]); } catch (e) {}
        }
      }
    }, 250);
  }

  scan();
  new MutationObserver(queueScan).observe(
    document, { childList: true, subtree: true });
  // Fallback for nodes recycled without any
  // child mutation (same shape as bookmarks).
  setInterval(function () {
    if (!document.hidden) scan();
  }, 3000);
})();
