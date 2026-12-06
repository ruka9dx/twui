// twui image viewer: clicking a tweet photo
// opens it in twui's own viewer instead of
// X's — smooth wheel zoom anchored at the
// cursor, drag to pan, double-click to
// toggle zoom, arrow keys / buttons for the
// tweet's other photos, Esc to close.
//
// The host bakes the saved on/off state into
// window.__twuiViewerEnabled before this
// script runs, and can flip it live through
// window.__twuiSetViewerEnabled.

(function () {
  if (window.__twuiViewer) return;
  window.__twuiViewer = true;

  var enabled = window.__twuiViewerEnabled !== false;
  window.__twuiSetViewerEnabled = function (v) {
    enabled = !!v;
    if (!enabled) close();
  };

  var style = document.createElement('style');
  style.textContent =
    '.twui-viewer{position:fixed;inset:0;' +
    'z-index:99999;background:rgba(0,0,0,.93);' +
    'overflow:hidden;cursor:zoom-in;' +
    'user-select:none;-webkit-user-select:none;}' +
    '.twui-viewer img{position:absolute;' +
    'left:0;top:0;transform-origin:0 0;' +
    'pointer-events:none;}' +
    '.twui-viewer.dragging{cursor:grabbing;}' +
    '.twui-viewer.zoomed{cursor:grab;}' +
    '.twui-viewer-btn{position:absolute;' +
    'display:flex;align-items:center;' +
    'justify-content:center;width:40px;' +
    'height:40px;border-radius:9999px;' +
    'background:rgba(30,30,30,.75);' +
    'color:#fff;font-size:20px;line-height:1;' +
    'cursor:pointer;z-index:2;}' +
    '.twui-viewer-btn:hover{' +
    'background:rgba(60,60,60,.9);}' +
    '.twui-viewer-count{position:absolute;' +
    'top:16px;left:16px;color:#fff;' +
    'font-size:14px;z-index:2;' +
    'text-shadow:0 1px 3px rgba(0,0,0,.8);' +
    'font-family:sans-serif;}' +
    '.twui-viewer-toast{position:absolute;' +
    'left:50%;bottom:28px;' +
    'transform:translateX(-50%);' +
    'background:rgba(30,30,30,.88);' +
    'color:#fff;font-size:13px;' +
    'font-family:sans-serif;' +
    'padding:8px 16px;border-radius:9999px;' +
    'z-index:3;opacity:0;pointer-events:none;' +
    'transition:opacity .25s;}' +
    '.twui-viewer-menu{position:absolute;' +
    'min-width:180px;background:#000;' +
    'border:1px solid rgba(255,255,255,.25);' +
    'border-radius:12px;' +
    'box-shadow:0 0 15px rgba(255,255,255,.2);' +
    'padding:6px 0;z-index:4;display:none;' +
    'font-family:sans-serif;}' +
    '.twui-viewer-menu.open{display:block;}' +
    '.twui-viewer-menu-item{' +
    'padding:10px 16px;color:#fff;' +
    'font-size:14px;cursor:pointer;' +
    'white-space:nowrap;}' +
    '.twui-viewer-menu-item:hover{' +
    'background:rgba(231,233,234,.1);}';
  (document.head || document.documentElement)
    .appendChild(style);

  function origUrl(src) {
    var base = (src || '').split('?')[0];
    var fm = /[?&]format=(\w+)/.exec(src || '');
    var ext = base.substring(
      base.lastIndexOf('.') + 1);
    return base + '?format=' +
      (fm ? fm[1] : ext) + '&name=orig';
  }

  // The photos of one tweet, in order, from
  // its photo anchors; the clicked one is
  // identified by the /photo/N index.
  function collect(article, clickedAnchor) {
    var anchors = article.querySelectorAll(
      'a[href*="/photo/"]');
    var items = [];
    var index = 0;
    for (var i = 0; i < anchors.length; i++) {
      var img = anchors[i].querySelector(
        'img[src*="pbs.twimg.com/media"]');
      if (!img) continue;
      var url = origUrl(img.src);
      if (anchors[i] === clickedAnchor) {
        index = items.length;
      }
      var dup = false;
      for (var j = 0; j < items.length; j++) {
        if (items[j].url === url) dup = true;
      }
      if (!dup) {
        items.push({ url: url,
          preview: img.src });
      }
    }
    return { items: items, index: index };
  }

  var overlay = null;
  var imgEl = null;
  var countEl = null;
  var toastEl = null;
  var toastTimer = 0;
  var menuEl = null;

  function menuOpen() {
    return menuEl &&
      menuEl.classList.contains('open');
  }

  function closeMenu() {
    if (menuEl) {
      menuEl.classList.remove('open');
    }
  }

  function toast(text) {
    if (!toastEl) return;
    toastEl.textContent = text;
    toastEl.style.opacity = '1';
    if (toastTimer) {
      clearTimeout(toastTimer);
    }
    toastTimer = setTimeout(function () {
      if (toastEl) {
        toastEl.style.opacity = '0';
      }
    }, 1600);
  }

  // The host answers a copy request with
  // this (see the contextmenu handler).
  window.__twuiViewerCopied = function (ok) {
    toast(ok ? 'コピーしました'
      : 'コピーできませんでした');
  };
  var items = [];
  var index = 0;
  // Transform state: the image is drawn at
  // its natural size and placed with
  // translate(x, y) scale(s). The targets
  // (tx, ty, ts) are what the animation
  // eases toward, which is what makes the
  // zoom smooth.
  var iw = 0, ih = 0;
  var x = 0, y = 0, s = 1;
  var tx = 0, ty = 0, ts = 1;
  var fitScale = 1;
  var rafId = 0;
  var interacted = false;

  function applyTransform() {
    imgEl.style.transform =
      'translate(' + x + 'px,' + y + 'px) ' +
      'scale(' + s + ')';
    overlay.classList.toggle('zoomed',
      s > fitScale * 1.02);
  }

  function animate() {
    rafId = 0;
    var dx = tx - x, dy = ty - y, ds = ts - s;
    if (Math.abs(dx) < 0.1 &&
        Math.abs(dy) < 0.1 &&
        Math.abs(ds) < 0.0005) {
      x = tx; y = ty; s = ts;
      applyTransform();
      return;
    }
    x += dx * 0.3;
    y += dy * 0.3;
    s += ds * 0.3;
    applyTransform();
    rafId = requestAnimationFrame(animate);
  }

  function kick() {
    if (!rafId) {
      rafId = requestAnimationFrame(animate);
    }
  }

  function clampPan() {
    var vw = window.innerWidth;
    var vh = window.innerHeight;
    var m = 80;
    var w = iw * ts, h = ih * ts;
    if (tx < m - w) tx = m - w;
    if (tx > vw - m) tx = vw - m;
    if (ty < m - h) ty = m - h;
    if (ty > vh - m) ty = vh - m;
  }

  function fit(keepScale, grow) {
    var vw = window.innerWidth;
    var vh = window.innerHeight;
    fitScale = Math.min(vw / iw, vh / ih);
    if (!keepScale) {
      ts = Math.min(fitScale, 1);
      if (ts < fitScale * 0.2) ts = fitScale;
      tx = (vw - iw * ts) / 2;
      ty = (vh - ih * ts) / 2;
      clampPan();
      if (grow) {
        // Open like the settings window:
        // start centered at 94% of the fit
        // size and ease up to full. (An
        // earlier version eased in from the
        // default state — top-left at scale
        // 1 — which read as a jolt before
        // the image settled.)
        if (rafId) {
          cancelAnimationFrame(rafId);
          rafId = 0;
        }
        s = ts * 0.94;
        x = (vw - iw * s) / 2;
        y = (vh - ih * s) / 2;
        applyTransform();
      }
      kick();
    }
  }

  function show(i) {
    closeMenu();
    index = (i + items.length) % items.length;
    var item = items[index];
    interacted = false;
    countEl.textContent = items.length > 1
      ? (index + 1) + ' / ' + items.length
      : '';
    overlay.querySelector('.twui-viewer-prev')
      .style.display =
        items.length > 1 ? 'flex' : 'none';
    overlay.querySelector('.twui-viewer-next')
      .style.display =
        items.length > 1 ? 'flex' : 'none';
    // Show the preview at once; swap in the
    // original when it arrives and refit
    // (unless the user already zoomed).
    var pre = new Image();
    pre.onload = function () {
      iw = pre.naturalWidth;
      ih = pre.naturalHeight;
      imgEl.style.width = iw + 'px';
      imgEl.style.height = ih + 'px';
      imgEl.src = item.preview;
      fit(false, true);
      var full = new Image();
      full.onload = function () {
        var oldW = iw, oldH = ih;
        iw = full.naturalWidth;
        ih = full.naturalHeight;
        imgEl.style.width = iw + 'px';
        imgEl.style.height = ih + 'px';
        imgEl.src = item.url;
        if (interacted && oldW > 0) {
          // The original is bigger than the
          // preview: rescale so the shown
          // size does not jump, keeping the
          // displayed center where it was.
          var cx = tx + oldW * ts / 2;
          var cy = ty + oldH * ts / 2;
          ts = ts * oldW / iw;
          s = s * oldW / iw;
          tx = cx - iw * ts / 2;
          ty = cy - ih * ts / 2;
          fitScale = Math.min(
            window.innerWidth / iw,
            window.innerHeight / ih);
          clampPan();
          kick();
        } else {
          fit(false, true);
        }
      };
      full.src = item.url;
    };
    pre.src = item.preview;
  }

  function open(list, startIndex) {
    items = list;
    if (!items.length) return;
    overlay = document.createElement('div');
    overlay.className = 'twui-viewer';
    imgEl = document.createElement('img');
    imgEl.draggable = false;
    overlay.appendChild(imgEl);
    countEl = document.createElement('div');
    countEl.className = 'twui-viewer-count';
    overlay.appendChild(countEl);
    var closeBtn = document.createElement('div');
    closeBtn.className = 'twui-viewer-btn';
    closeBtn.textContent = '✕';
    closeBtn.style.cssText =
      'top:12px;right:12px;';
    closeBtn.addEventListener('click',
      function (e) {
        e.stopPropagation();
        close();
      });
    overlay.appendChild(closeBtn);
    var prevBtn = document.createElement('div');
    prevBtn.className =
      'twui-viewer-btn twui-viewer-prev';
    prevBtn.textContent = '‹';
    prevBtn.style.cssText =
      'left:12px;top:50%;margin-top:-20px;';
    prevBtn.addEventListener('click',
      function (e) {
        e.stopPropagation();
        show(index - 1);
      });
    overlay.appendChild(prevBtn);
    var nextBtn = document.createElement('div');
    nextBtn.className =
      'twui-viewer-btn twui-viewer-next';
    nextBtn.textContent = '›';
    nextBtn.style.cssText =
      'right:12px;top:50%;margin-top:-20px;';
    nextBtn.addEventListener('click',
      function (e) {
        e.stopPropagation();
        show(index + 1);
      });
    overlay.appendChild(nextBtn);
    toastEl = document.createElement('div');
    toastEl.className = 'twui-viewer-toast';
    overlay.appendChild(toastEl);
    // The right-click menu. Copying goes
    // through the host, which fetches the
    // image and puts it on the Windows
    // clipboard (the page itself cannot do
    // this reliably), then answers through
    // __twuiViewerCopied.
    menuEl = document.createElement('div');
    menuEl.className = 'twui-viewer-menu';
    var copyItem = document.createElement('div');
    copyItem.className = 'twui-viewer-menu-item';
    copyItem.textContent = '画像をコピー';
    copyItem.addEventListener('click',
      function (e) {
        e.stopPropagation();
        closeMenu();
        toast('コピー中…');
        try {
          window.chrome.webview.postMessage(
            'twui:copy-image:' +
            JSON.stringify({
              url: items[index].url
            }));
        } catch (err) {
          toast('コピーできませんでした');
        }
      });
    menuEl.appendChild(copyItem);
    overlay.appendChild(menuEl);
    overlay.addEventListener('contextmenu',
      function (e) {
        e.preventDefault();
        e.stopPropagation();
        var mw = 200, mh = 60;
        var mx = e.clientX;
        var my = e.clientY;
        if (mx + mw > window.innerWidth) {
          mx = window.innerWidth - mw;
        }
        if (my + mh > window.innerHeight) {
          my = window.innerHeight - mh;
        }
        menuEl.style.left = mx + 'px';
        menuEl.style.top = my + 'px';
        menuEl.classList.add('open');
      });
    overlay.addEventListener('wheel',
      onWheel, { passive: false });
    overlay.addEventListener('pointerdown',
      onPointerDown);
    overlay.addEventListener('dblclick',
      onDblClick);
    document.body.appendChild(overlay);
    document.documentElement.style.overflow =
      'hidden';
    show(startIndex);
  }

  function close() {
    if (!overlay) return;
    if (rafId) cancelAnimationFrame(rafId);
    rafId = 0;
    overlay.remove();
    overlay = null;
    imgEl = null;
    toastEl = null;
    menuEl = null;
    document.documentElement.style.overflow = '';
    document.removeEventListener('keydown',
      onKey, true);
  }

  function onWheel(e) {
    e.preventDefault();
    closeMenu();
    interacted = true;
    var factor = Math.exp(-e.deltaY * 0.0016);
    var minS = fitScale * 0.4;
    var maxS = Math.max(8, fitScale * 6);
    var ns = ts * factor;
    if (ns < minS) ns = minS;
    if (ns > maxS) ns = maxS;
    // Keep the image point under the cursor
    // under the cursor.
    var px = (e.clientX - tx) / ts;
    var py = (e.clientY - ty) / ts;
    tx = e.clientX - px * ns;
    ty = e.clientY - py * ns;
    ts = ns;
    clampPan();
    kick();
  }

  var drag = null;
  function onPointerDown(e) {
    if (e.target !== overlay &&
        e.target !== imgEl) {
      return;
    }
    if (e.button !== 0) return;
    drag = {
      startX: e.clientX, startY: e.clientY,
      baseX: tx, baseY: ty, moved: false
    };
    overlay.classList.add('dragging');
    overlay.setPointerCapture(e.pointerId);
    overlay.addEventListener('pointermove',
      onPointerMove);
    overlay.addEventListener('pointerup',
      onPointerUp, { once: true });
  }

  function onPointerMove(e) {
    if (!drag) return;
    var dx = e.clientX - drag.startX;
    var dy = e.clientY - drag.startY;
    if (Math.abs(dx) + Math.abs(dy) > 3) {
      drag.moved = true;
      interacted = true;
    }
    tx = drag.baseX + dx;
    ty = drag.baseY + dy;
    clampPan();
    // While dragging, follow the hand with
    // no easing lag.
    x = tx; y = ty;
    applyTransform();
  }

  function onPointerUp(e) {
    overlay.classList.remove('dragging');
    overlay.removeEventListener(
      'pointermove', onPointerMove);
    var wasDrag = drag && drag.moved;
    drag = null;
    // With the menu open, a click anywhere
    // else just dismisses it.
    if (menuOpen()) {
      if (e.target !== menuEl &&
          !menuEl.contains(e.target)) {
        closeMenu();
      }
      return;
    }
    // A plain click on the backdrop (not a
    // drag, not on the image) closes.
    if (!wasDrag && e.target === overlay) {
      close();
    }
  }

  function onDblClick(e) {
    interacted = true;
    if (ts > fitScale * 1.02) {
      fit(false);
    } else {
      var ns = Math.min(fitScale * 3, 3);
      var px = (e.clientX - tx) / ts;
      var py = (e.clientY - ty) / ts;
      tx = e.clientX - px * ns;
      ty = e.clientY - py * ns;
      ts = ns;
      clampPan();
      kick();
    }
  }

  function onKey(e) {
    if (!overlay) return;
    if (e.key === 'Escape') {
      e.stopPropagation();
      if (menuOpen()) {
        closeMenu();
      } else {
        close();
      }
    } else if (e.key === 'ArrowLeft') {
      show(index - 1);
    } else if (e.key === 'ArrowRight') {
      show(index + 1);
    }
  }

  document.addEventListener('click',
    function (e) {
      if (!enabled || overlay) return;
      if (e.button !== 0 || e.ctrlKey ||
          e.metaKey || e.shiftKey ||
          e.altKey) {
        return;
      }
      // Inside X's own photo page the viewer
      // would stack on theirs; leave it.
      if (/\/photo\/\d+/.test(
          location.pathname)) {
        return;
      }
      var a = e.target;
      while (a && a !== document) {
        if (a.tagName === 'A' &&
            /\/photo\/\d+/.test(
              a.getAttribute('href') || '')) {
          break;
        }
        a = a.parentElement;
      }
      if (!a || a === document) return;
      var article = a;
      while (article && article !== document) {
        if (article.tagName === 'ARTICLE') {
          break;
        }
        article = article.parentElement;
      }
      if (!article || article === document) {
        return;
      }
      try {
        var got = collect(article, a);
        if (!got.items.length) return;
        e.preventDefault();
        e.stopPropagation();
        e.stopImmediatePropagation();
        open(got.items, got.index);
        document.addEventListener('keydown',
          onKey, true);
      } catch (err) {}
    }, true);

  window.addEventListener('resize',
    function () {
      if (overlay && iw) {
        fit(interacted, !interacted);
      }
    });
})();
