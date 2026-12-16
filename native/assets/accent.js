// twui accent recolor for the X page itself.
//
// twui's accent color lives in twui's own
// settings (never in Control Panel for
// Twitter's config, so CPT exports stay
// clean).
//
// How X paints its accent: a linked
// cross-origin stylesheet (its rules are
// not readable from the page) plus some
// inline styles. So this script works
// from the rendered result instead: it
// finds elements whose computed
// background / text / border / fill color
// is X's default blue, tags them with a
// data attribute, and one generated
// stylesheet recolors the tagged elements
// with !important rules. A mutation
// observer keeps up with the SPA as new
// content renders. The color persists in
// localStorage; the host updates it live
// through __twuiSetAccent. Progress is
// reported to the host as 'twui:accent:'
// messages for the debug log.
(function () {
  'use strict';

  var KEY = 'twui-accent';
  var FALLBACK = '__TWUI_ACCENT__';
  var BLUE = 'rgb(29, 155, 240)';

  function post(msg) {
    try {
      window.chrome.webview.postMessage(msg);
    } catch (e) { /* host not listening */ }
  }

  function fail(where, e) {
    post('twui:accent:error ' + where + ': ' +
      (e && e.message ? e.message : e));
  }

  post('twui:accent:boot');

  function parse(hex) {
    var m = /^#([0-9a-fA-F]{6})$/.exec(hex || '');
    if (!m) return null;
    var n = parseInt(m[1], 16);
    return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
  }

  function rgbStr(c) {
    return 'rgb(' + c[0] + ', ' + c[1] + ', ' +
      c[2] + ')';
  }

  var accent = parse(FALLBACK) || [29, 155, 240];

  var BLUE_DARK = 'rgb(26, 140, 216)';

  // A computed color from X's blue family
  // (the base blue, or its darker hover
  // shade).
  function isBlue(value) {
    return !!value &&
      (value.indexOf(BLUE) >= 0 ||
       value.indexOf(BLUE_DARK) >= 0);
  }

  // Rewrites an element's existing inline
  // override (the previous accent) to the
  // current accent, keeping any alpha.
  function recolorInline(el, prop) {
    var cur = el.style.getPropertyValue(prop);
    if (!cur) return;
    var desired = accentize(cur);
    if (cur !== desired) {
      el.style.setProperty(prop, desired,
        'important');
    }
  }

  // The accent in the same shape as a
  // computed color: rgba() with the
  // original alpha when the source color
  // is translucent (X's 10% selection
  // tints must stay tints), rgb() when
  // opaque.
  function accentize(value) {
    var m = /rgba\(\s*[\d.]+\s*,\s*[\d.]+\s*,\s*[\d.]+\s*,\s*([\d.]+)\s*\)/
      .exec(value || '');
    if (m && parseFloat(m[1]) < 1) {
      return 'rgba(' + accent[0] + ', ' +
        accent[1] + ', ' + accent[2] + ', ' +
        m[1] + ')';
    }
    return rgbStr(accent);
  }

  function isAccentColor(value) {
    return !!value &&
      value.indexOf(rgbStr(accent)) >= 0;
  }

  // True when the element sits on a solid
  // blue/accent background — a count badge
  // or a filled button. Text there is white
  // by design (it must contrast), so a blue
  // reading for its color is a transient
  // render state, never the design. Such
  // text must not be tagged fg: painting it
  // the background's own color makes it
  // invisible (this is what ate the count
  // numbers on the notification and
  // follow-request badges).
  function onColoredBg(el) {
    var n = el;
    var depth = 0;
    while (n && n.nodeType === 1 &&
        depth < 6) {
      var bg = null;
      try {
        bg = window.getComputedStyle(n)
          .backgroundColor;
      } catch (e) { /* ignore */ }
      if (bg && bg !== 'transparent' &&
          bg !== 'rgba(0, 0, 0, 0)' &&
          (isBlue(bg) || isAccentColor(bg))) {
        return true;
      }
      n = n.parentElement;
      depth++;
    }
    return false;
  }

  // True when the element wraps a solid
  // blue/accent background somewhere inside
  // it (a count badge, a filled button).
  // Such an element is a container: its
  // text color is the contrast color for
  // that fill and is inherited by the
  // fill's label. X's nav/menu links are
  // exactly this shape — the badge number
  // inherits the link's color — so if the
  // link is tagged fg during a transient
  // render (when its color still reads as
  // the default anchor blue), the badge
  // number inherits the accent and
  // vanishes into the badge background.
  function hasColoredBgDescendant(el) {
    if (!el.querySelectorAll) return false;
    var all = el.querySelectorAll('*');
    var limit = Math.min(all.length, 60);
    for (var i = 0; i < limit; i++) {
      var bg = null;
      try {
        bg = window.getComputedStyle(all[i])
          .backgroundColor;
      } catch (e) { /* ignore */ }
      if (bg && bg !== 'transparent' &&
          bg !== 'rgba(0, 0, 0, 0)' &&
          (isBlue(bg) || isAccentColor(bg))) {
        return true;
      }
    }
    return false;
  }

  // Role -> CSS property set inline.
  var ROLE_PROP = {
    bg: 'background-color',
    fg: 'color',
    bc: 'border-color',
    fl: 'fill',
    st: 'stroke'
  };

  // Replaces X's blue family (base + hover
  // shade) inside a CSS value string with
  // the current accent (used for
  // box-shadow, whose value differs per
  // element and so cannot live in the
  // shared stylesheet).
  function replaceColors(value) {
    var dark = [
      Math.round(accent[0] * 0.9),
      Math.round(accent[1] * 0.9),
      Math.round(accent[2] * 0.9)
    ];
    return value
      .replace(
        /(rgba?\(\s*)29\s*,\s*155\s*,\s*240/g,
        function (m, p1) {
          return p1 + accent[0] + ', ' +
            accent[1] + ', ' + accent[2];
        })
      .replace(
        /(rgba?\(\s*)26\s*,\s*140\s*,\s*216/g,
        function (m, p1) {
          return p1 + dark[0] + ', ' +
            dark[1] + ', ' + dark[2];
        });
  }

  // ---- tagging ----
  // A Set, pruned of disconnected nodes:
  // an ever-growing array pinned every
  // element ever tagged (the virtualized
  // timeline discards thousands of them)
  // for the page's lifetime — a slow leak —
  // and indexOf made each new tag O(n).
  var tagged = new Set();

  function pruneTagged() {
    tagged.forEach(function (el) {
      if (!el.isConnected) tagged.delete(el);
    });
  }

  function tagElement(el) {
    if (!el || el.nodeType !== 1) return;
    var cs;
    try {
      cs = window.getComputedStyle(el);
    } catch (e) { return; }
    if (!cs) return;
    // Box-shadow borders (X draws some
    // outlines as inset shadows): the value
    // is per-element, so it is rewritten as
    // an inline !important style. The
    // original inline value is remembered
    // for untagAll.
    if (cs.boxShadow &&
        (cs.boxShadow.indexOf(BLUE) >= 0 ||
         cs.boxShadow.indexOf(
           'rgb(26, 140, 216)') >= 0) &&
        !el.hasAttribute('data-twui-bs')) {
      el.setAttribute('data-twui-bs', '1');
      try {
        el.dataset.twuiBsOrig =
          el.style.getPropertyValue(
            'box-shadow') || '';
        el.dataset.twuiBsBlue = cs.boxShadow;
        var bsDesired = replaceColors(
          cs.boxShadow);
        if (el.style.getPropertyValue(
              'box-shadow') !== bsDesired ||
            el.style.getPropertyPriority(
              'box-shadow') !== 'important') {
          el.style.setProperty('box-shadow',
            bsDesired, 'important');
        }
      } catch (e) { /* ignore */ }
      tagged.add(el);
    }
    // Roles already tagged stay (the
    // computed colors now show the accent,
    // not the blue); only new roles merge
    // in, so re-checks on hover still pick
    // up states that appear later.
    var existing = el.hasAttribute('data-twui-a')
      ? el.getAttribute('data-twui-a').split(' ')
      : [];
    var roles = [];
    if (isBlue(cs.backgroundColor)) {
      roles.push('bg');
    }
    if (isBlue(cs.color)) {
      roles.push('fg');
    }
    if (isBlue(cs.borderColor)) {
      roles.push('bc');
    }
    if (isBlue(cs.fill)) {
      roles.push('fl');
    }
    if (isBlue(cs.stroke)) {
      roles.push('st');
    }
    var merged = existing.slice();
    for (var ri = 0; ri < roles.length; ri++) {
      if (merged.indexOf(roles[ri]) < 0) {
        merged.push(roles[ri]);
      }
    }
    // Contrast guard: never recolor the
    // text of an element that sits on (or
    // is itself) a solid accent background.
    // If an earlier pass already tagged it
    // fg, heal it by dropping the override.
    if (merged.indexOf('fg') >= 0 &&
        (merged.indexOf('bg') >= 0 ||
         onColoredBg(el) ||
         hasColoredBgDescendant(el))) {
      merged.splice(
        merged.indexOf('fg'), 1);
      if (existing.indexOf('fg') >= 0) {
        try {
          el.style.removeProperty('color');
        } catch (e) { /* ignore */ }
      }
    }
    if (!merged.length &&
        el.hasAttribute('data-twui-a')) {
      el.removeAttribute('data-twui-a');
    }
    if (merged.length) {
      // Inline !important beats every
      // author stylesheet rule, including
      // X's hover rules and anything
      // appended after our own sheet.
      for (var ai = 0; ai < merged.length;
        ai++) {
        var prop = ROLE_PROP[merged[ai]];
        if (!prop) continue;
        try {
          var current = window.getComputedStyle(el)
            .getPropertyValue(prop);
          var desired = accentize(current);
          // Write only on a real change:
          // the mutation observer re-runs
          // this synchronously, and a
          // redundant write would retrigger
          // it forever.
          if (el.style.getPropertyValue(prop) !==
                desired ||
              el.style.getPropertyPriority(
                prop) !== 'important') {
            el.style.setProperty(prop,
              desired, 'important');
          }
        } catch (e) { /* ignore */ }
      }
      if (el.getAttribute('data-twui-a') !==
          merged.join(' ')) {
        el.setAttribute('data-twui-a',
          merged.join(' '));
      }
      tagged.add(el);
    }
  }

  function scanSubtree(root) {
    if (!root || root.nodeType !== 1) return;
    if (document.head &&
        document.head.contains(root)) return;
    tagElement(root);
    var all = root.querySelectorAll
      ? root.querySelectorAll('*') : [];
    for (var i = 0; i < all.length; i++) {
      tagElement(all[i]);
    }
  }

  function fullScan() {
    if (document.body) {
      scanSubtree(document.body);
    }
    report();
  }

  function untagAll() {
    tagged.forEach(function (el) {
      if (el && el.removeAttribute) {
        var rolesAttr =
          el.getAttribute('data-twui-a');
        if (rolesAttr) {
          var rs = rolesAttr.split(' ');
          for (var rj = 0; rj < rs.length;
            rj++) {
            var rp = ROLE_PROP[rs[rj]];
            if (rp) {
              try {
                el.style.removeProperty(rp);
              } catch (e) { /* ignore */ }
            }
          }
        }
        el.removeAttribute('data-twui-a');
        if (el.hasAttribute('data-twui-bs')) {
          el.removeAttribute('data-twui-bs');
          try {
            var orig = el.dataset.twuiBsOrig;
            if (orig) {
              el.style.setProperty(
                'box-shadow', orig);
            } else {
              el.style.removeProperty(
                'box-shadow');
            }
            delete el.dataset.twuiBsOrig;
            delete el.dataset.twuiBsBlue;
          } catch (e) { /* ignore */ }
        }
      }
    });
    tagged.clear();
  }

  var lastReported = -1;

  function report() {
    pruneTagged();
    if (tagged.size === lastReported) return;
    lastReported = tagged.size;
    post('twui:accent:tagged ' + tagged.size +
      ' elements');
  }

  // One-shot diagnosis of the compose
  // button (the big blue "post" button in
  // the sidebar): reports each layer's
  // computed background and tag state.
  function probe() {
    try {
      var a = document.querySelector(
        'a[href="/compose/post"]');
      if (!a) {
        post('twui:accent:probe compose ' +
          'button not found');
        return;
      }
      var nodes = [a];
      var kids = a.querySelectorAll('*');
      for (var i = 0; i < kids.length && i < 5;
        i++) {
        nodes.push(kids[i]);
      }
      var parts = [];
      for (var j = 0; j < nodes.length; j++) {
        var n = nodes[j];
        var cs = window.getComputedStyle(n);
        parts.push(j + ':' + n.tagName +
          ' bg=' + cs.backgroundColor +
          ' a=' + (n.hasAttribute('data-twui-a')
            ? n.getAttribute('data-twui-a')
            : '-'));
      }
      post('twui:accent:probe ' +
        parts.join(' | '));
      var f = document.querySelector(
        '[data-testid$="-follow"]');
      if (f) {
        var fc = window.getComputedStyle(f);
        var kid = f.firstElementChild;
        var kc = kid
          ? window.getComputedStyle(kid) : null;
        post('twui:accent:probe follow bg=' +
          fc.backgroundColor +
          ' border=' + fc.borderColor +
          ' shadow=' + fc.boxShadow +
          ' a=' + (f.hasAttribute('data-twui-a')
            ? f.getAttribute('data-twui-a')
            : '-') +
          (kc
            ? ' | kid bg=' + kc.backgroundColor +
              ' border=' + kc.borderColor +
              ' shadow=' + kc.boxShadow +
              ' a=' + (kid.hasAttribute(
                  'data-twui-a')
                ? kid.getAttribute('data-twui-a')
                : '-')
            : ''));
      }
    } catch (e) {
      fail('probe', e);
    }
    probeBadges();
  }

  // Diagnosis for count badges (the small
  // pills with a number, e.g. on the
  // notifications and follow-request
  // items): reports digit-only leaves on a
  // colored background with their colors
  // and tag state, when that state changes.
  var lastBadgeProbe = '';

  function probeBadges() {
    try {
      var found = [];
      var all = document.body
        ? document.body.querySelectorAll('*')
        : [];
      for (var i = 0; i < all.length &&
          found.length < 4; i++) {
        var n = all[i];
        if (n.children.length) continue;
        var t = (n.textContent || '').trim();
        if (!/^\d+\+?$/.test(t)) continue;
        var cs = window.getComputedStyle(n);
        var p = n.parentElement;
        var pcs = p
          ? window.getComputedStyle(p) : null;
        var bg = cs.backgroundColor;
        if (pcs &&
            pcs.backgroundColor !==
              'rgba(0, 0, 0, 0)' &&
            pcs.backgroundColor !==
              'transparent') {
          bg = pcs.backgroundColor;
        }
        if (isBlue(bg) || isAccentColor(bg) ||
            isBlue(cs.color) ||
            isAccentColor(cs.color)) {
          // Walk up: the number's color is
          // inherited, so the chain shows
          // which ancestor's fg tag (if any)
          // is painting it.
          var chain = [];
          var anc = n;
          for (var d = 0; d < 5 && anc; d++) {
            var acs =
              window.getComputedStyle(anc);
            chain.push(anc.tagName + '[' +
              (anc.hasAttribute('data-twui-a')
                ? anc.getAttribute('data-twui-a')
                : '-') + ']c=' + acs.color);
            anc = anc.parentElement;
          }
          found.push('text=' + t +
            ' color=' + cs.color +
            ' bg=' + bg +
            ' chain=' + chain.join('>'));
        }
      }
      var line = found.length
        ? found.join(' | ') : 'badge none';
      if (line !== lastBadgeProbe) {
        lastBadgeProbe = line;
        post('twui:accent:probe ' + line);
      }
    } catch (e) {
      fail('probeBadges', e);
    }
  }

  // ---- generated stylesheet ----
  // Rules for elements X styles inline. The
  // attribute selectors must match a whole
  // declaration, anchored at the start of
  // the style attribute or right after a
  // ';': a bare substring match for
  // 'color: ...' also hits 'background-
  // color: ...' and 'border-color: ...',
  // which is how the badge pill (inline
  // background-color) got its text painted
  // the accent color — the count number
  // inherits the pill's color, so it
  // vanished into the badge.
  function attrRules(prop, needle, value) {
    return [
      '[style^="' + prop + ': ' + needle +
        '"]{' + prop + ':' + value +
        ' !important}',
      '[style*="; ' + prop + ': ' + needle +
        '"]{' + prop + ':' + value +
        ' !important}'
    ];
  }

  function cssText() {
    var base = rgbStr(accent);
    var dark = rgbStr([
      Math.round(accent[0] * 0.9),
      Math.round(accent[1] * 0.9),
      Math.round(accent[2] * 0.9)
    ]);
    var alpha = 'rgba(' + accent[0] + ', ' +
      accent[1] + ', ' + accent[2] + ', 0.1)';
    var rules = [
      '[data-twui-a~="bg"]' +
        '{background-color:' + base +
        ' !important}',
      '[data-twui-a~="fg"]' +
        '{color:' + base + ' !important}',
      '[data-twui-a~="bc"]' +
        '{border-color:' + base +
        ' !important}',
      '[data-twui-a~="fl"]' +
        '{fill:' + base + ' !important}',
      '[data-twui-a~="st"]' +
        '{stroke:' + base + ' !important}'
    ];
    rules = rules.concat(attrRules(
      'background-color', BLUE, base));
    rules = rules.concat(attrRules(
      'background-color',
      'rgb(26, 140, 216)', dark));
    rules = rules.concat(attrRules(
      'background-color',
      'rgba(29, 155, 240, 0.1)', alpha));
    rules = rules.concat(attrRules(
      'border-color', BLUE, base));
    rules = rules.concat(attrRules(
      'color', BLUE, base));
    return rules.join('\n');
  }

  function buildOverrides() {
    if (!document.head &&
        !document.documentElement) {
      // Too early in the document's life;
      // the DOMContentLoaded pass retries.
      return;
    }
    var el = document.getElementById(
      'twui-accent-style');
    if (!el) {
      el = document.createElement('style');
      el.id = 'twui-accent-style';
      (document.head || document.documentElement)
        .appendChild(el);
    }
    var css = cssText();
    if (el.textContent !== css) {
      el.textContent = css;
    }
    if (document.head &&
        el.parentNode === document.head &&
        document.head.lastChild !== el) {
      document.head.appendChild(el);
    }
  }

  function apply(hex) {
    var c = parse(hex);
    if (!c) return;
    accent = c;
    // Recolor everything already tagged,
    // in place: the overrides are rewritten
    // from the old accent to the new one
    // without ever being removed, so X's
    // blue never shows through during the
    // switch (untagging first flashed the
    // whole page blue for a frame).
    pruneTagged();
    tagged.forEach(function (el) {
      if (!el || !el.isConnected) return;
      var rolesAttr = el.getAttribute
        ? el.getAttribute('data-twui-a') : null;
      if (rolesAttr) {
        var rs = rolesAttr.split(' ');
        for (var j = 0; j < rs.length; j++) {
          var prop = ROLE_PROP[rs[j]];
          if (prop) {
            try {
              recolorInline(el, prop);
            } catch (e) { /* ignore */ }
          }
        }
      }
      if (el.hasAttribute &&
          el.hasAttribute('data-twui-bs') &&
          el.dataset.twuiBsBlue) {
        try {
          var d = replaceColors(
            el.dataset.twuiBsBlue);
          if (el.style.getPropertyValue(
                'box-shadow') !== d) {
            el.style.setProperty(
              'box-shadow', d, 'important');
          }
        } catch (e) { /* ignore */ }
      }
    });
    try { buildOverrides(); } catch (e) {
      fail('build', e);
    }
    try { fullScan(); } catch (e) {
      fail('scan', e);
    }
  }

  var saved = null;
  try {
    saved = localStorage.getItem(KEY);
  } catch (e) { /* ignore */ }
  if (saved && parse(saved)) {
    accent = parse(saved);
  }
  try { buildOverrides(); } catch (e) {
    fail('build', e);
  }
  post('twui:accent:ready');

  function kick() {
    try { buildOverrides(); } catch (e) {
      fail('build', e);
    }
    try { fullScan(); } catch (e) {
      fail('scan', e);
    }
    // The observer's first start can race
    // the document's first moments; make
    // sure it runs, and rescan a few times
    // while the first screens settle.
    try { startObserver(); } catch (e) { }
    setTimeout(function () {
      try { fullScan(); } catch (e) { }
    }, 1500);
    setTimeout(function () {
      try { fullScan(); } catch (e) { }
    }, 5000);
    setTimeout(probe, 3000);
  }

  if (document.readyState === 'loading') {
    document.addEventListener(
      'DOMContentLoaded', kick);
  } else {
    kick();
  }

  // Keep up with the SPA: rescan added or
  // restyled subtrees, debounced.
  var pending =
    typeof Set === 'function' ? new Set() : null;
  var pendingList = [];
  var pendingTimer = null;

  function queue(el) {
    if (!el || el.nodeType !== 1) return;
    if (pending) {
      if (pending.has(el)) return;
      pending.add(el);
    } else {
      if (pendingList.indexOf(el) >= 0) return;
      pendingList.push(el);
    }
    // Cap the backlog: past this, one full
    // scan is cheaper than pinning hundreds
    // of (possibly soon-detached) roots.
    var backlog = pending
      ? pending.size : pendingList.length;
    if (backlog > 400) {
      if (pending) pending.clear();
      pendingList = [];
      if (pendingTimer) {
        clearTimeout(pendingTimer);
        pendingTimer = null;
      }
      try { fullScan(); } catch (e) { }
      return;
    }
    if (!pendingTimer) {
      pendingTimer = setTimeout(flush, 250);
    }
  }

  function flush() {
    pendingTimer = null;
    var list = pending
      ? Array.from(pending) : pendingList;
    if (pending) pending.clear();
    pendingList = [];
    // Drop roots already covered by another
    // queued ancestor (its subtree scan
    // includes them) and disconnected roots,
    // so a burst of nested mutations is
    // scanned once, not once per level.
    list = list.filter(function (el) {
      if (!el.isConnected) return false;
      for (var i = 0; i < list.length; i++) {
        if (list[i] !== el &&
            list[i].contains &&
            list[i].contains(el)) {
          return false;
        }
      }
      return true;
    });
    for (var i = 0; i < list.length; i++) {
      try { scanSubtree(list[i]); } catch (e) { }
    }
    report();
  }

  if (typeof MutationObserver === 'function') {
    var mo = new MutationObserver(function (muts) {
      var repaired = new Set();
      for (var i = 0; i < muts.length; i++) {
        var m = muts[i];
        if (m.type === 'childList') {
          for (var j = 0; j < m.addedNodes.length;
            j++) {
            queue(m.addedNodes[j]);
          }
        } else if (m.type === 'attributes') {
          var t = m.target;
          if (t && t.hasAttribute &&
              (t.hasAttribute('data-twui-a') ||
               t.hasAttribute('data-twui-bs'))) {
            // Already tagged: X restyling
            // the element (e.g. a hover
            // re-render wiping its inline
            // style) is repaired right here
            // in the mutation microtask,
            // before the wiped state can
            // paint — no blue flash.
            if (!repaired.has(t)) {
              repaired.add(t);
              try { tagElement(t); } catch (e) { }
            }
          } else {
            queue(t);
          }
        }
      }
    });
    var observing = false;
    var startObserver = function () {
      if (observing) return;
      if (document.documentElement) {
        observing = true;
        mo.observe(document.documentElement, {
          childList: true,
          subtree: true,
          attributes: true,
          attributeFilter: ['class', 'style']
        });
        post('twui:accent:observer on');
      }
    };
    if (document.documentElement) {
      startObserver();
    } else {
      document.addEventListener(
        'DOMContentLoaded', startObserver);
    }
  }

  // Hover and focus change computed
  // colors without any DOM mutation (a
  // :hover overlay paints blue only while
  // hovered), so re-check the hovered
  // element and its ancestors at that
  // moment, throttled.
  var lastHoverScan = 0;

  function onHover(e) {
    var now = Date.now();
    if (now - lastHoverScan < 120) return;
    lastHoverScan = now;
    var el = e.target;
    var depth = 0;
    while (el && el.nodeType === 1 &&
        depth < 5) {
      try { tagElement(el); } catch (err) { }
      el = el.parentElement;
      depth++;
    }
    var t = e.target;
    if (t && t.nodeType === 1 &&
        t.getElementsByTagName &&
        t.getElementsByTagName('*').length <
          300) {
      try { scanSubtree(t); } catch (err) { }
    }
  }

  document.addEventListener(
    'mouseover', onHover, true);
  document.addEventListener(
    'focusin', onHover, true);

  // Safety net: a slow full rescan for the
  // first minutes catches anything the
  // observer missed.
  var ticks = 0;
  var timer = setInterval(function () {
    ticks++;
    try { fullScan(); } catch (e) {
      fail('scan', e);
      clearInterval(timer);
    }
    try { probeBadges(); } catch (e) { }
    if (ticks > 20) clearInterval(timer);
  }, 30000);

  window.__twuiSetAccent = function (hex) {
    try {
      localStorage.setItem(KEY, hex);
    } catch (e) { /* ignore */ }
    apply(hex);
  };
})();
