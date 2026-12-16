// twui local bookmark folders: a folder
// button on every tweet (right of the media
// download button when there is one) opens a
// small popup with a checkbox per folder.
// Membership lives on the host (bookmarks.json
// in the state folder); the host pushes the
// whole state — folder names plus which tweet
// ids sit in which folders — as
// window.__twuiBookmarkState, baked into the
// inject script and re-pushed after every
// change, so the popup and the button
// highlights are always current without a
// round trip. Toggling a checkbox posts
// 'twui:bookmark:set:' + JSON to the host;
// creating a folder from the popup posts
// 'twui:bookmark:new:' + JSON (create + add
// in one step).

(function () {
  if (window.__twuiBookmarks) return;
  window.__twuiBookmarks = true;

  function state() {
    return window.__twuiBookmarkState ||
      { enabled: false, folders: [], saved: {} };
  }

  var style = document.createElement('style');
  style.textContent =
    '.twui-bm-btn{color:rgb(113,118,123);' +
    'transition:color .2s,background-color .2s;}' +
    '.twui-bm-btn:hover{' +
    'background-color:rgba(29,155,240,.1);}' +
    '.twui-bm-pop{position:fixed;z-index:9999;' +
    'box-sizing:border-box;' +
    'min-width:min(220px,calc(100vw - 16px));' +
    'max-width:min(280px,calc(100vw - 16px));' +
    // Many folders must scroll inside the
    // popup, not overflow the viewport.
    'max-height:calc(100vh - 16px);' +
    'overflow-y:auto;overscroll-behavior:contain;' +
    'outline:none;' +
    'background:rgb(20,20,25);' +
    'border:1px solid rgb(47,51,54);' +
    'border-radius:12px;padding:6px;' +
    'box-shadow:0 4px 24px rgba(0,0,0,.6);' +
    'font-family:"Segoe UI",Meiryo,' +
    'sans-serif;color:rgb(231,233,234);' +
    'font-size:14px;}' +
    '.twui-bm-head{padding:6px 10px 4px;' +
    'font-weight:700;font-size:13px;' +
    'color:rgb(165,165,175);}' +
    '.twui-bm-row{display:flex;' +
    'align-items:center;gap:10px;' +
    'padding:8px 10px;border-radius:8px;' +
    'cursor:pointer;}' +
    '.twui-bm-row:hover{' +
    'background:rgba(231,233,234,.06);}' +
    '.twui-bm-row:focus-visible{' +
    'background:rgba(231,233,234,.12);' +
    'outline:2px solid rgb(29,155,240);' +
    'outline-offset:-2px;}' +
    '.twui-bm-box{width:18px;height:18px;' +
    'flex-shrink:0;border-radius:4px;' +
    'border:2px solid rgb(113,118,123);' +
    'display:flex;align-items:center;' +
    'justify-content:center;color:#fff;' +
    'font-size:13px;line-height:1;' +
    'box-sizing:border-box;}' +
    '.twui-bm-name{overflow:hidden;' +
    'text-overflow:ellipsis;' +
    'white-space:nowrap;}' +
    '.twui-bm-new{display:flex;gap:6px;' +
    'padding:8px 10px 6px;' +
    'border-top:1px solid rgb(47,51,54);' +
    'margin-top:4px;}' +
    '.twui-bm-input{flex:1;min-width:0;' +
    'background:rgb(30,30,36);' +
    'border:1px solid rgb(47,51,54);' +
    'border-radius:8px;color:inherit;' +
    'padding:6px 8px;font-size:13px;' +
    'outline:none;font-family:inherit;}' +
    '.twui-bm-add{border:none;' +
    'border-radius:8px;padding:6px 12px;' +
    'color:#fff;font-size:13px;' +
    'cursor:pointer;font-family:inherit;}';
  (document.head || document.documentElement)
    .appendChild(style);

  var ICON =
    '<svg viewBox="0 0 24 24" ' +
    'fill="currentColor" ' +
    'aria-hidden="true">' +
    '<path d="M10 4H4c-1.1 0-1.99.9-1.99 2' +
    'L2 18c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2' +
    'V8c0-1.1-.9-2-2-2h-8l-2-2z"/></svg>';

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

  function textOf(article) {
    var el = article.querySelector(
      '[data-testid="tweetText"]');
    var t = el ? (el.innerText || '') : '';
    return t.length > 500
      ? t.substring(0, 500) : t;
  }

  function imageOf(article) {
    var img = article.querySelector(
      'img[src*="pbs.twimg.com/media"]');
    if (!img) return '';
    var src = img.src || '';
    // Thumbnail size is plenty for the list.
    if (/[?&]name=/.test(src)) {
      return src.replace(/([?&]name=)[^&]*/,
        '$1small');
    }
    return src + (src.indexOf('?') >= 0
      ? '&name=small' : '?name=small');
  }

  // Original-size photo URLs visible in the
  // DOM, as a fallback for the host's media
  // saving (same collection the download
  // button sends).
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

  function payload(article) {
    return {
      id: tweetIdOf(article),
      author: authorOf(article) || '',
      text: textOf(article),
      image: imageOf(article),
      images: collectImages(article)
    };
  }

  function post(tag, obj) {
    try {
      window.chrome.webview.postMessage(
        'twui:bookmark:' + tag + ':' +
        JSON.stringify(obj));
    } catch (e) {}
  }

  function savedFolders(id) {
    var s = state();
    return (id && s.saved && s.saved[id]) || [];
  }

  function paintButton(btn, article) {
    var id = tweetIdOf(article);
    var on = savedFolders(id).length > 0;
    var accent = state().accent || '#1D9BF0';
    // The button is cloned from X's share
    // button, whose inner elements carry
    // their own colour classes — painting
    // only the wrapper no longer reaches
    // the icon.
    var color = on ? accent
      : 'rgb(113,118,123)';
    var paintKey = (id || '') + '|' +
      (on ? '1' : '0') + '|' + accent;
    if (btn.__twuiPaintKey === paintKey) return;
    btn.__twuiPaintKey = paintKey;
    btn.style.color = color;
    btn.style.display = '';
    btn.style.opacity = '';
    btn.style.visibility = '';
    var inner = btn.querySelectorAll('*');
    for (var i = 0; i < inner.length; i++) {
      inner[i].style.color = color;
    }
  }

  // ---- popup ----

  var pop = null;
  var popArticle = null;
  var popBtn = null;
  var popTweetId = null;

  function closePopup() {
    if (!pop) return;
    // Return focus to the button that opened
    // the popup instead of dropping it on
    // <body> (Escape / toggle re-render).
    var hadFocus = pop.contains(
      document.activeElement);
    if (pop.parentNode) {
      pop.parentNode.removeChild(pop);
    }
    pop = null;
    popArticle = null;
    var btn = popBtn;
    popBtn = null;
    popTweetId = null;
    if (hadFocus && btn && btn.isConnected &&
        btn.focus) {
      try {
        btn.focus({ preventScroll: true });
      } catch (e) {}
    }
  }

  // Anchor under the button, clamped to the
  // viewport; flip above when below does not
  // fit, and when neither side fits use the
  // roomier side (the popup scrolls).
  function positionPopup() {
    if (!pop || !popBtn ||
        !popBtn.isConnected) {
      return;
    }
    var r = popBtn.getBoundingClientRect();
    var pw = pop.offsetWidth;
    var ph = pop.offsetHeight;
    var x = Math.min(r.left,
      window.innerWidth - pw - 8);
    if (x < 8) x = 8;
    var below = window.innerHeight - r.bottom - 14;
    var above = r.top - 14;
    var y;
    if (ph <= below || below >= above) {
      y = r.bottom + 6;
    } else {
      y = r.top - ph - 6;
    }
    if (y + ph > window.innerHeight - 8) {
      y = window.innerHeight - ph - 8;
    }
    if (y < 8) y = 8;
    pop.style.left = x + 'px';
    pop.style.top = y + 'px';
  }

  function renderPopup() {
    if (!pop || !popArticle) return;
    // The article node may have been recycled
    // for another tweet while the popup was
    // open; never act on the wrong tweet.
    if (popTweetId &&
        tweetIdOf(popArticle) !== popTweetId) {
      closePopup();
      return;
    }
    // The host re-pushes state after every
    // toggle/create, which re-renders this
    // popup: preserve the new-folder input's
    // text/caret and the focused row across
    // the rebuild instead of wiping them.
    var active = document.activeElement;
    var keepInput = null;
    var keepFolder = null;
    if (active && pop.contains(active)) {
      if (active.classList.contains(
            'twui-bm-input')) {
        keepInput = {
          value: active.value,
          start: active.selectionStart,
          end: active.selectionEnd
        };
      } else if (active.dataset &&
                 active.dataset.folder) {
        keepFolder = active.dataset.folder;
      }
    }
    var s = state();
    var strings = s.strings || {};
    var accent = s.accent || '#1D9BF0';
    var id = tweetIdOf(popArticle);
    var mine = savedFolders(id);
    pop.innerHTML = '';

    var head = document.createElement('div');
    head.className = 'twui-bm-head';
    head.textContent =
      strings.title || 'ブックマーク';
    pop.appendChild(head);

    (s.folders || []).forEach(function (name) {
      var checked = mine.indexOf(name) >= 0;
      var row = document.createElement('div');
      row.className = 'twui-bm-row';
      row.tabIndex = 0;
      row.setAttribute('role', 'checkbox');
      row.setAttribute('aria-checked',
        checked ? 'true' : 'false');
      row.dataset.folder = name;
      var box = document.createElement('div');
      box.className = 'twui-bm-box';
      if (checked) {
        box.style.background = accent;
        box.style.borderColor = accent;
        box.textContent = '✓';
      }
      var label = document.createElement('div');
      label.className = 'twui-bm-name';
      label.textContent = name;
      row.appendChild(box);
      row.appendChild(label);
      function toggle(ev) {
          ev.preventDefault();
          ev.stopPropagation();
          if (popTweetId &&
              tweetIdOf(popArticle) !==
                popTweetId) {
            closePopup();
            return;
          }
          var p = payload(popArticle);
          p.folder = name;
          p.on = !checked;
          post('set', p);
          // The host re-pushes state, which
          // re-renders this popup; paint the
          // toggle at once so it feels live
          // even before that lands.
          if (p.on) {
            box.style.background = accent;
            box.style.borderColor = accent;
            box.textContent = '✓';
          } else {
            box.style.background = '';
            box.style.borderColor = '';
            box.textContent = '';
          }
          checked = p.on;
          row.setAttribute('aria-checked',
            checked ? 'true' : 'false');
      }
      row.addEventListener('click', toggle, true);
      row.addEventListener('keydown',
        function (ev) {
          if (ev.key === 'Enter' ||
              ev.key === ' ') {
            toggle(ev);
          }
        }, true);
      pop.appendChild(row);
    });

    var newRow = document.createElement('div');
    newRow.className = 'twui-bm-new';
    var input = document.createElement('input');
    input.className = 'twui-bm-input';
    input.type = 'text';
    input.maxLength = 50;
    input.placeholder =
      strings.placeholder || '新しいフォルダ';
    input.setAttribute('aria-label',
      input.placeholder);
    var add = document.createElement('button');
    add.className = 'twui-bm-add';
    add.style.background = accent;
    add.textContent = strings.add || '追加';
    function create() {
      var name = input.value.trim();
      if (!name) return;
      var p = payload(popArticle);
      p.folder = name;
      post('new', p);
      input.value = '';
    }
    add.addEventListener('click',
      function (ev) {
        ev.preventDefault();
        ev.stopPropagation();
        create();
      }, true);
    input.addEventListener('keydown',
      function (ev) {
        ev.stopPropagation();
        if (ev.key === 'Enter') {
          ev.preventDefault();
          create();
        }
      }, true);
    input.addEventListener('click',
      function (ev) {
        ev.stopPropagation();
      }, true);
    newRow.appendChild(input);
    newRow.appendChild(add);
    pop.appendChild(newRow);

    if (keepInput) {
      input.value = keepInput.value;
      try {
        input.focus({ preventScroll: true });
        input.setSelectionRange(
          keepInput.start, keepInput.end);
      } catch (e) {}
    } else if (keepFolder) {
      var rows = pop.querySelectorAll(
        '.twui-bm-row');
      for (var i = 0; i < rows.length; i++) {
        if (rows[i].dataset.folder ===
            keepFolder) {
          try {
            rows[i].focus(
              { preventScroll: true });
          } catch (e) {}
          break;
        }
      }
    }
    // Height may have changed (folder added):
    // keep the popup inside the viewport.
    positionPopup();
  }

  function openPopup(btn, article) {
    closePopup();
    popArticle = article;
    popBtn = btn;
    popTweetId = tweetIdOf(article);
    pop = document.createElement('div');
    pop.className = 'twui-bm-pop';
    pop.tabIndex = -1;
    pop.setAttribute('role', 'dialog');
    document.body.appendChild(pop);
    renderPopup();
    positionPopup();
    // Take focus so Escape and row keyboard
    // navigation work from the popup; it is
    // returned to the button on close.
    try {
      pop.focus({ preventScroll: true });
    } catch (e) {}
  }

  document.addEventListener('click',
    function (ev) {
      if (pop && !pop.contains(ev.target)) {
        closePopup();
      }
    }, true);
  document.addEventListener('keydown',
    function (ev) {
      if (ev.key === 'Escape') closePopup();
    }, true);
  window.addEventListener('scroll',
    function (ev) {
      if (pop && ev.target !== pop &&
          !pop.contains(ev.target)) {
        closePopup();
      }
    }, true);
  window.addEventListener('resize',
    closePopup);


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

  // ---- buttons ----

  function addButton(article) {
    var group = article.querySelector(
      '[role="group"]');
    if (!group) return;
    var btn = group.querySelector('.twui-bm-btn');
    if (btn) {
      // Articles are recycled by the
      // virtualized timeline: the same node
      // can become another tweet, so the
      // highlight is recomputed every scan.
      paintButton(btn, article);
      return;
    }
    btn = makeButton(group, 'twui-bm-btn',
      (state().strings || {}).title ||
      'ブックマーク', ICON);
    btn.addEventListener('click',
      function (ev) {
        ev.preventDefault();
        ev.stopPropagation();
        if (pop && popArticle === article) {
          closePopup();
        } else {
          openPopup(btn, article);
        }
      }, true);
    // Right of the download button when the
    // tweet has one; last in the row
    // otherwise. The download script may
    // add its button after ours — scan()
    // re-seats ours next to it.
    var dl = group.querySelector('.twui-dl-btn');
    if (dl && dl.parentNode) {
      dl.parentNode.insertBefore(btn,
        dl.nextSibling);
      alignPitch(group, btn, dl);
    } else {
      (btn.__twuiHost || group)
        .appendChild(btn);
      var pair = nativePair(group);
      if (pair) {
        alignPitch(group, btn, pair[1]);
      }
    }
    paintButton(btn, article);
  }

  function scanArticle(article) {
    try {
      var group = article.querySelector(
        '[role="group"]');
      if (group) {
        // Keep the folder button next to the download
        // button when either one is added later.
        var dl = group.querySelector('.twui-dl-btn');
        var bm = group.querySelector('.twui-bm-btn');
        if (dl && bm &&
            dl.nextSibling !== bm &&
            dl.parentNode) {
          dl.parentNode.insertBefore(bm,
            dl.nextSibling);
          bm.style.marginLeft = '';
          alignPitch(group, bm, dl);
        }
      }
      addButton(article);
    } catch (e) {}
  }

  function scan() {
    if (!state().enabled) return;
    var arts = document.querySelectorAll(
      articleSelector);
    for (var i = 0; i < arts.length; i++) {
      scanArticle(arts[i]);
    }
  }

  var pendingArticles = new Set();
  var scanQueued = false;
  var articleSelector = 'article[data-testid="tweet"]';

  function queueNode(node) {
    if (!node ||
        (node.nodeType !== 1 && node.nodeType !== 11)) {
      return;
    }
    var article = node.nodeType === 1 &&
      node.matches &&
      node.matches(articleSelector)
      ? node
      : node.nodeType === 1 && node.closest
        ? node.closest(articleSelector)
        : null;
    if (article) {
      pendingArticles.add(article);
      return;
    }
    if (!node.querySelectorAll) return;
    var nested = node.querySelectorAll(articleSelector);
    for (var i = 0; i < nested.length; i++) {
      pendingArticles.add(nested[i]);
    }
  }

  function flushPending() {
    scanQueued = false;
    if (!state().enabled) {
      pendingArticles.clear();
      return;
    }
    pendingArticles.forEach(function (article) {
      if (!document.documentElement.contains(article)) {
        return;
      }
      scanArticle(article);
    });
    pendingArticles.clear();
  }

  function queueScan(records) {
    for (var i = 0; i < records.length; i++) {
      var record = records[i];
      // Our own popup's re-renders are not
      // tweet churn.
      if (pop && record.target.nodeType === 1 &&
          pop.contains(record.target)) {
        continue;
      }
      queueNode(record.target);
      for (var j = 0; j < record.addedNodes.length; j++) {
        queueNode(record.addedNodes[j]);
      }
    }
    if (scanQueued) return;
    scanQueued = true;
    setTimeout(flushPending, 100);
  }

  // The host calls this after pushing a new
  // state (membership change, folder created
  // or renamed, feature toggled).
  window.__twuiBookmarkStateChanged =
    function () {
      if (!state().enabled) {
        closePopup();
        var btns = document.querySelectorAll(
          '.twui-bm-btn');
        for (var i = 0; i < btns.length; i++) {
          btns[i].parentNode.removeChild(
            btns[i]);
        }
        return;
      }
      scan();
      if (pop) renderPopup();
    };

  scan();
  new MutationObserver(queueScan).observe(
    document, { childList: true, subtree: true });
  // A slower full scan is a fallback for
  // tweet nodes recycled without child changes.
  setInterval(function () {
    if (!document.hidden) scan();
  }, 3000);
})();
