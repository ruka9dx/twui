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
    'z-index:2147483647;' +
    'background:rgba(0,0,0,.93);' +
    'overflow:hidden;cursor:zoom-in;' +
    'user-select:none;-webkit-user-select:none;}' +
    '.twui-viewer img{position:absolute;' +
    'left:0;top:0;transform-origin:0 0;' +
    'pointer-events:none;' +
    'will-change:transform;}' +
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
      var dup = -1;
      for (var j = 0; j < items.length; j++) {
        if (items[j].url === url) dup = j;
      }
      if (dup < 0) {
        items.push({ url: url,
          preview: img.src });
        dup = items.length - 1;
      }
      // A duplicate anchor for the clicked
      // photo points at the existing entry;
      // recording items.length here (before
      // the dup check) indexed past the end.
      if (anchors[i] === clickedAnchor) {
        index = dup;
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
  var slideRafId = 0;
  // Generation tokens: every async callback
  // (image onload, slide frame, retry timer)
  // captures the session/show it belongs to
  // and must no-op if the viewer has since
  // closed, reopened, or moved to another
  // photo. Without this a slow preview load
  // overwrote the photo the user had already
  // navigated to (or threw on a null imgEl
  // after close).
  var session = 0;
  var showSeq = 0;
  var ignorePop = 0;
  var interacted = false;
  var sliding = false;
  var popped = false;
  // Closing on pointerup lets the click
  // that follows fall through to whatever
  // is under the cursor — the original
  // photo (reopening the viewer) or a
  // notification (navigating away). Only
  // that one fall-through click is
  // swallowed, so rapid open/close is
  // unaffected.
  var suppressNextClick = false;
  // The open animation is time-based, not
  // frame-based: the open scale eases from
  // 0.94 to 1 over 280ms with an ease-out
  // cubic — the same feel as the settings
  // window's open animation. (The earlier
  // version folded the grow into the
  // per-frame lerp, which stuttered on
  // large images.)
  var openAnim = null;
  var openScale = 1;

  function applyTransform() {
    if (!overlay || !imgEl) return;
    if (openScale === 1) {
      imgEl.style.transform =
        'translate(' + x + 'px,' + y + 'px) ' +
        'scale(' + s + ')';
    } else {
      var cx = window.innerWidth / 2;
      var cy = window.innerHeight / 2;
      imgEl.style.transform =
        'translate(' +
        (cx + (x - cx) * openScale) + 'px,' +
        (cy + (y - cy) * openScale) + 'px) ' +
        'scale(' + (s * openScale) + ')';
    }
    overlay.classList.toggle('zoomed',
      s > fitScale * 1.02);
  }

  function animate() {
    rafId = 0;
    if (!overlay || !imgEl) return;
    if (openAnim) {
      var p = (performance.now() -
        openAnim.start) / openAnim.dur;
      if (p >= 1) {
        openScale = 1;
        openAnim = null;
      } else {
        var e = 1 - Math.pow(1 - p, 3);
        openScale = 0.94 + 0.06 * e;
      }
    }
    var dx = tx - x, dy = ty - y, ds = ts - s;
    var settled = Math.abs(dx) < 0.1 &&
      Math.abs(dy) < 0.1 &&
      Math.abs(ds) < 0.0005;
    if (settled && !openAnim) {
      x = tx; y = ty; s = ts;
      applyTransform();
      return;
    }
    if (!settled) {
      x += dx * 0.3;
      y += dy * 0.3;
      s += ds * 0.3;
    }
    applyTransform();
    rafId = requestAnimationFrame(animate);
  }

  function kick() {
    if (!overlay) return;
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
        // snap to the fit state, then let
        // the time-based open animation
        // scale it in from 94%.
        x = tx; y = ty; s = ts;
        openScale = 0.94;
        openAnim = {
          start: performance.now(), dur: 280
        };
        applyTransform();
      }
      kick();
    }
  }

  // Open at the size the original will
  // occupy — the viewport filled at the
  // photo's aspect ratio — rather than
  // the preview's own fit size. Fitting
  // to the preview first and refitting
  // when the original arrived changed
  // the shown size mid-open; with this,
  // the swap only sharpens the image.
  function openFit() {
    var vw = window.innerWidth;
    var vh = window.innerHeight;
    fitScale = Math.min(vw / iw, vh / ih);
    var a = iw / ih;
    var dw = Math.min(vw, vh * a);
    ts = dw / iw;
    tx = (vw - dw) / 2;
    ty = (vh - dw / a) / 2;
    x = tx; y = ty; s = ts;
    openScale = 0.94;
    openAnim = {
      start: performance.now(), dur: 280
    };
    applyTransform();
    kick();
  }

  function show(i) {
    closeMenu();
    if (slideRafId) {
      cancelAnimationFrame(slideRafId);
      slideRafId = 0;
    }
    sliding = false;
    var sess = session;
    var seq = ++showSeq;
    index = (i + items.length) % items.length;
    var item = items[index];
    interacted = false;
    iw = 0; ih = 0;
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
    function current() {
      return sess === session &&
        seq === showSeq && overlay && imgEl &&
        items[index] === item;
    }
    pre.onload = function () {
      if (!current()) return;
      iw = pre.naturalWidth;
      ih = pre.naturalHeight;
      imgEl.style.width = iw + 'px';
      imgEl.style.height = ih + 'px';
      imgEl.src = item.preview;
      openFit();
      loadOrig(item, sess, seq);
      prefetchNeighbors();
    };
    pre.onerror = function () {
      // Preview failed: go straight to the
      // original instead of hanging blank.
      if (!current()) return;
      loadOrig(item, sess, seq);
      prefetchNeighbors();
    };
    pre.src = item.preview;
  }

  // Swap the shown preview for the original
  // image. Ignored if the user has already
  // moved on to another photo. While the
  // open animation is still running, the
  // swap waits for it to finish: putting a
  // multi-megapixel image into the layer
  // mid-animation made the compositor
  // re-rasterize it at every step, which
  // read as stutter (and an earlier version
  // restarted the grow on the swap, which
  // stuttered too). The preview and the
  // original display at the same size, so
  // the swap itself is invisible.
  function loadOrig(item, sess, seq) {
    var full = new Image();
    function current() {
      return sess === session &&
        seq === showSeq && overlay && imgEl &&
        items[index] === item;
    }
    full.onload = function () {
      if (!current()) return;
      if (openAnim && !interacted) {
        var retry = setInterval(function () {
          if (!current()) {
            clearInterval(retry);
            return;
          }
          if (!openAnim || interacted) {
            clearInterval(retry);
            swapOrig(item, full, sess, seq);
          }
        }, 50);
        return;
      }
      swapOrig(item, full, sess, seq);
    };
    full.src = item.url;
  }

  function swapOrig(item, full, sess, seq) {
    if (sess !== session || seq !== showSeq) return;
    if (!overlay || !imgEl) return;
    if (items[index] !== item) return;
    var oldW = iw, oldH = ih;
    iw = full.naturalWidth;
    ih = full.naturalHeight;
    imgEl.style.width = iw + 'px';
    imgEl.style.height = ih + 'px';
    imgEl.src = item.url;
    if (oldW > 0) {
      // The original is bigger than the
      // preview: rescale so the shown
      // size does not jump, keeping the
      // displayed center where it was.
      // The swap only sharpens the image;
      // it never resizes it.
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
      fit(false, false);
    }
  }

  // The centered fit rect for an image of
  // the given natural size (same math as
  // fit(), without touching the state).
  function fitRect(w, h) {
    var vw = window.innerWidth;
    var vh = window.innerHeight;
    var fs = Math.min(vw / w, vh / h);
    var sc = Math.min(fs, 1);
    if (sc < fs * 0.2) sc = fs;
    return {
      fs: fs, s: sc,
      x: (vw - w * sc) / 2,
      y: (vh - h * sc) / 2
    };
  }

  function setRect(el, r) {
    el.style.transform =
      'translate(' + r.x + 'px,' + r.y +
      'px) scale(' + r.s + ')';
  }

  // Switching photos slides sideways like
  // a card: the current photo slides out
  // while the next one slides in.
  function slideTo(newIndex, dir) {
    if (sliding || items.length < 2) return;
    var target =
      (newIndex + items.length) % items.length;
    if (target === index) return;
    sliding = true;
    var sess = session;
    var seq = ++showSeq;
    closeMenu();
    openAnim = null;
    openScale = 1;
    if (rafId) {
      cancelAnimationFrame(rafId);
      rafId = 0;
    }
    index = target;
    var item = items[index];
    interacted = false;
    countEl.textContent =
      (index + 1) + ' / ' + items.length;
    var oldImg = imgEl;
    // The outgoing photo starts from the
    // rect it is actually shown at.
    x = tx; y = ty; s = ts;
    var rOld = { s: ts, x: tx, y: ty };
    setRect(oldImg, rOld);
    // Slide the ORIGINAL at its true fit
    // size — the same size show() would
    // end at — so nothing resizes when the
    // slide ends. Predicting the size from
    // the preview was wrong whenever the
    // preview's size class or crop differed
    // from the original's. Neighbouring
    // originals are prefetched (below), so
    // this load is usually a cache hit and
    // the slide starts at once.
    var full = new Image();
    function current() {
      return sess === session &&
        seq === showSeq && overlay &&
        imgEl === oldImg;
    }
    full.onload = function () {
      // Stale (closed / reopened / superseded):
      // touch nothing — `sliding` now belongs
      // to the newer session.
      if (!current()) return;
      var w = full.naturalWidth;
      var h = full.naturalHeight;
      var rNew = fitRect(w, h);
      var newImg =
        document.createElement('img');
      newImg.draggable = false;
      newImg.src = item.url;
      newImg.style.width = w + 'px';
      newImg.style.height = h + 'px';
      overlay.appendChild(newImg);
      var off = window.innerWidth + 80;
      var start = performance.now();
      var dur = 320;
      function frame(now) {
        slideRafId = 0;
        if (!current()) return;
        var p = (now - start) / dur;
        if (p > 1) p = 1;
        var e = 1 - Math.pow(1 - p, 3);
        setRect(oldImg, {
          s: rOld.s,
          x: rOld.x - dir * off * e,
          y: rOld.y
        });
        oldImg.style.opacity =
          String(1 - e * 0.6);
        setRect(newImg, {
          s: rNew.s,
          x: rNew.x + dir * off * (1 - e),
          y: rNew.y
        });
        if (p < 1) {
          slideRafId =
            requestAnimationFrame(frame);
          return;
        }
        oldImg.remove();
        imgEl = newImg;
        iw = w; ih = h;
        fitScale = rNew.fs;
        x = tx = rNew.x;
        y = ty = rNew.y;
        s = ts = rNew.s;
        applyTransform();
        sliding = false;
        prefetchNeighbors();
      }
      slideRafId = requestAnimationFrame(frame);
    };
    full.onerror = function () {
      if (!current()) return;
      sliding = false;
      show(index);
    };
    full.src = item.url;
  }

  // Warm the cache with the neighbouring
  // photos' originals so sliding to them
  // starts without a network wait.
  function prefetchNeighbors() {
    if (items.length < 2) return;
    var n = items.length;
    var a = new Image();
    a.src = items[(index + 1) % n].url;
    if (n > 2) {
      var b = new Image();
      b.src = items[(index - 1 + n) % n].url;
    }
  }

  function open(list, startIndex) {
    if (overlay) return;
    items = list;
    if (!items.length) return;
    session++;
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
        slideTo(index - 1, -1);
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
        slideTo(index + 1, 1);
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
    // The mouse forward button closes too
    // (the back button arrives as a popstate
    // — see below).
    overlay.addEventListener('mousedown',
      function (e) {
        if (e.button === 1) { e.preventDefault(); fit(); }
        if (e.button === 4) {
          e.preventDefault();
          close();
        }
      }, true);
    document.body.appendChild(overlay);
    document.addEventListener('keydown',
      onKey, true);
    // Park a history entry so the mouse
    // back button (and browser back) closes
    // the viewer instead of navigating. The
    // entry keeps the same URL, so X's own
    // router treats the pop as a no-op.
    popped = false;
    try {
      if (!(history.state &&
          history.state.twuiViewer)) {
        history.pushState(
          { twuiViewer: 1 }, '');
      }
    } catch (err) {}
    window.addEventListener('popstate',
      onPopState);
    document.documentElement.style.overflow =
      'hidden';
    show(startIndex);
  }

  function onPopState() {
    // The pop from close()'s own history.back()
    // is delivered asynchronously; if the
    // viewer was reopened in between, it must
    // not close the new session.
    if (ignorePop > 0) {
      ignorePop--;
      return;
    }
    if (!overlay) return;
    popped = true;
    close();
  }

  function close() {
    if (!overlay) return;
    session++;
    showSeq++;
    if (rafId) cancelAnimationFrame(rafId);
    rafId = 0;
    if (slideRafId) {
      cancelAnimationFrame(slideRafId);
    }
    slideRafId = 0;
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = 0;
    drag = null;
    openAnim = null;
    openScale = 1;
    sliding = false;
    overlay.remove();
    overlay = null;
    imgEl = null;
    toastEl = null;
    menuEl = null;
    document.documentElement.style.overflow = '';
    document.removeEventListener('keydown',
      onKey, true);
    window.removeEventListener('popstate',
      onPopState);
    // Give back the parked history entry,
    // unless the close came from the pop
    // itself (back button).
    if (!popped) {
      try {
        if (history.state &&
            history.state.twuiViewer) {
          ignorePop++;
          history.back();
        }
      } catch (err) { ignorePop = 0; }
    }
    popped = false;
  }

  function onWheel(e) {
    if (sliding) return;
    // Wheel over the menu/buttons is not a zoom.
    if (e.target !== overlay) return;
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

  function pointInImage(cx, cy) {
    if (!iw || !ih) return false;
    return cx >= x && cx <= x + iw * s &&
      cy >= y && cy <= y + ih * s;
  }

  var drag = null;
  function onPointerDown(e) {
    if (sliding) return;
    if (e.target !== overlay &&
        e.target !== imgEl) {
      return;
    }
    if (e.button !== 0) return;
    drag = {
      startX: e.clientX, startY: e.clientY,
      baseX: tx, baseY: ty, moved: false,
      insideImage: pointInImage(
        e.clientX, e.clientY)
    };
    overlay.classList.add('dragging');
    try {
      overlay.setPointerCapture(e.pointerId);
    } catch (err) {}
    overlay.addEventListener('pointermove',
      onPointerMove);
    overlay.addEventListener('pointerup',
      onPointerUp, { once: true });
    overlay.addEventListener('pointercancel',
      onPointerCancel, { once: true });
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

  function onPointerCancel() {
    // Without this a cancelled pointer (touch
    // interrupted, capture lost) left `drag`
    // and the dragging class stuck on.
    if (overlay) {
      overlay.classList.remove('dragging');
      overlay.removeEventListener(
        'pointermove', onPointerMove);
      overlay.removeEventListener(
        'pointerup', onPointerUp);
    }
    drag = null;
  }

  function onPointerUp(e) {
    overlay.classList.remove('dragging');
    overlay.removeEventListener(
      'pointermove', onPointerMove);
    overlay.removeEventListener(
      'pointercancel', onPointerCancel);
    var wasDrag = drag && drag.moved;
    var startedOnImage = drag && drag.insideImage;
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
    // drag, not on the image) closes. The
    // image itself has pointer-events:none,
    // so e.target is the overlay even over
    // the photo — the geometric test is what
    // keeps a click (and the first half of a
    // double-click zoom) on the photo from
    // closing the viewer. The click event
    // trailing this pointerup would land on
    // whatever is underneath, so it is
    // swallowed exactly once.
    if (!wasDrag && !startedOnImage &&
        !pointInImage(e.clientX, e.clientY) &&
        e.target === overlay) {
      suppressNextClick = true;
      setTimeout(function () {
        suppressNextClick = false;
      }, 100);
      close();
    }
  }

  function onDblClick(e) {
    if (sliding || menuOpen()) return;
    if (e.target !== overlay ||
        !pointInImage(e.clientX, e.clientY)) {
      return;
    }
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
      slideTo(index - 1, -1);
    } else if (e.key === 'ArrowRight') {
      slideTo(index + 1, 1);
    }
  }

  document.addEventListener('click',
    function (e) {
      if (suppressNextClick) {
        suppressNextClick = false;
        if (overlay &&
            overlay.contains(e.target)) {
          // Reopened already: this click
          // belongs to the new viewer.
        } else {
          e.preventDefault();
          e.stopPropagation();
          e.stopImmediatePropagation();
          return;
        }
      }
      if (overlay) {
        // Nothing under the viewer may be
        // clicked through (notifications
        // and the like sit in high layers).
        if (!overlay.contains(e.target)) {
          e.preventDefault();
          e.stopPropagation();
          e.stopImmediatePropagation();
        }
        return;
      }
      if (!enabled) return;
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
      } catch (err) {}
    }, true);

  window.addEventListener('resize',
    function () {
      if (overlay && iw) {
        fit(interacted, !interacted);
      }
    });
})();
