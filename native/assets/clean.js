(function () {
  var BIRD = 'M21.543 7.104c.015.211.015.423.015.636 0 6.507-4.954 14.01-14.01 14.01v-.003A13.94 13.94 0 0 1 0 19.539a9.88 9.88 0 0 0 7.287-2.041 4.93 4.93 0 0 1-4.6-3.42 4.916 4.916 0 0 0 2.223-.084A4.926 4.926 0 0 1 .96 9.167v-.062a4.887 4.887 0 0 0 2.235.616A4.928 4.928 0 0 1 1.67 3.148 13.98 13.98 0 0 0 11.82 8.292a4.929 4.929 0 0 1 8.39-4.49 9.868 9.868 0 0 0 3.128-1.196 4.941 4.941 0 0 1-2.165 2.724A9.828 9.828 0 0 0 24 4.555a10.019 10.019 0 0 1-2.457 2.549z';
  function ensureStyle() {
    if (document.getElementById('twui-clean-style')) return;
    var css = document.createElement('style');
    css.id = 'twui-clean-style';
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
    (document.head || document.documentElement)
      .appendChild(css);
  }

  // X's virtualized timeline RECYCLES cell /
  // tweet / nav nodes for different content.
  // Anything decided from a node's old content
  // (a "checked" flag, display:none, a painted
  // underline) must be re-decided when the
  // content changes, and undone when it no
  // longer applies — otherwise a recycled node
  // keeps the previous tweet's verdict: a
  // promoted tweet shows, or a normal tweet
  // (or nav link) stays hidden.
  function isPromoted(el) {
    var spans = el.querySelectorAll('span');
    for (var i = 0; i < spans.length; i++) {
      if (spans[i].children.length) continue;
      var t = (spans[i].textContent || '').trim();
      // Exact label match only: a substring
      // search also hid ordinary tweets whose
      // text merely contains the word.
      if (/^(プロモーション|Promoted)( by .*)?$/.test(t)) {
        return true;
      }
    }
    return false;
  }
  function checkPromo(el) {
    // Fingerprint by tweet id so unchanged
    // cells are skipped cheaply, while a
    // recycled cell (new id) is re-decided.
    var link = el.querySelector('a[href*="/status/"]');
    var key = link ? link.getAttribute('href') : '';
    if (key && el.dataset.twuiPromoKey === key) return;
    el.dataset.twuiPromoKey = key;
    if (isPromoted(el)) {
      el.dataset.twuiHidden = '1';
      el.style.display = 'none';
    } else if (el.dataset.twuiHidden) {
      delete el.dataset.twuiHidden;
      el.style.display = '';
    }
  }
  var CELL = '[data-testid="tweet"],' +
    '[data-testid="cellInnerDiv"]';
  function hidePromo(root) {
    if (root.nodeType !== 1) return;
    if (root.matches && root.matches(CELL)) {
      checkPromo(root);
    }
    var cells = root.querySelectorAll
      ? root.querySelectorAll(CELL) : [];
    for (var i = 0; i < cells.length; i++) {
      checkPromo(cells[i]);
    }
    // A mutation inside a cell re-decides
    // that cell too (cache makes it cheap
    // unless the tweet id changed).
    var cell = root.closest ? root.closest(CELL) : null;
    if (cell && cell !== root) checkPromo(cell);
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
          a.dataset.twuiHidden = '1';
          a.style.setProperty('display', 'none',
                              'important');
        } else if (a.dataset.twuiHidden) {
          // Recycled into a link we keep.
          delete a.dataset.twuiHidden;
          a.style.removeProperty('display');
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
    /* selected tab: paint only the thin underline
       bar blue; unpaint bars of tabs that lost
       selection (or were recycled), instead of
       leaving blue behind. */
    document.querySelectorAll('[role="tab"]')
      .forEach(function (tab) {
        var selected =
          tab.getAttribute('aria-selected') === 'true';
        tab.querySelectorAll('div').forEach(
          function (d) {
            var h = d.offsetHeight;
            var bar = selected && h > 0 && h <= 5 &&
              d.offsetWidth > 10;
            if (bar) {
              d.dataset.twuiTabBar = '1';
              d.style.setProperty('background-color',
                'rgb(29,155,240)', 'important');
            } else if (d.dataset.twuiTabBar) {
              delete d.dataset.twuiTabBar;
              d.style.removeProperty('background-color');
            }
          });
      });
  }

  function run(root) {
    ensureStyle();
    hidePromo(root);
    restyle();
  }
  run(document.documentElement);

  if (window.__twuiObs) return;
  window.__twuiObs = true;
  // Coalesce mutation batches into one rAF
  // pass over just the changed subtrees.
  // The old observer rescanned the whole
  // document (every tweet's text, every tab
  // div's offsetHeight) on every batch, which
  // during timeline scroll is most frames.
  var pending = new Set();
  var forceCells = new Set();
  var queued = false;
  var full = false;
  function flush() {
    queued = false;
    var roots = full
      ? [document.documentElement]
      : Array.from(pending);
    pending.clear();
    full = false;
    // Cells whose promoted label was just
    // added/removed under the same tweet id:
    // bypass the fingerprint cache for them.
    forceCells.forEach(function (cell) {
      if (!cell.isConnected) return;
      delete cell.dataset.twuiPromoKey;
      try { checkPromo(cell); } catch (e) {}
    });
    forceCells.clear();
    var needRestyle = false;
    roots.forEach(function (root) {
      if (!root.isConnected) return;
      try { hidePromo(root); } catch (e) {}
      // Header/tab/compose churn is rare;
      // tweet churn must not pay for restyle.
      if (!needRestyle && root.nodeType === 1 &&
          !(root.matches && root.matches(CELL)) &&
          ((root.closest && root.closest('header')) ||
           (root.querySelector && root.querySelector(
             'header,[role="tab"],' +
             '[data-testid="tweetButton"],' +
             '[data-testid="tweetButtonInline"],' +
             '[data-testid="SideNav_NewTweet_Button"]')))) {
        needRestyle = true;
      }
    });
    if (needRestyle) {
      try { ensureStyle(); restyle(); } catch (e) {}
    }
  }
  function queue(root) {
    if (!root || root.nodeType !== 1) return;
    // Normalize to the enclosing cell/header
    // so a burst of mutations inside one
    // tweet dedupes to a single check.
    if (root.closest) {
      var cell = root.closest(CELL);
      if (cell) root = cell;
    }
    if (pending.size > 200) {
      // A flood of roots (route change):
      // one full pass is cheaper than
      // tracking hundreds of subtrees, and
      // the Set must not pin detached nodes.
      pending.clear();
      full = true;
    } else if (!full) {
      pending.add(root);
    }
    if (!queued) {
      queued = true;
      if (window.requestAnimationFrame) {
        requestAnimationFrame(flush);
      } else {
        setTimeout(flush, 50);
      }
    }
  }
  new MutationObserver(function (records) {
    for (var i = 0; i < records.length; i++) {
      var r = records[i];
      if (r.type === 'attributes') {
        queue(r.target); // tab selection flip
        continue;
      }
      // The mutation site itself: covers a
      // cell whose children were swapped in
      // place (recycle) with no added node
      // matching CELL.
      queue(r.target);
      var nodes = [];
      for (var j = 0; j < r.addedNodes.length; j++) {
        nodes.push(r.addedNodes[j]);
        queue(r.addedNodes[j]);
      }
      for (var k = 0; k < r.removedNodes.length; k++) {
        nodes.push(r.removedNodes[k]);
      }
      // Promoted label arriving/leaving under
      // an unchanged tweet id.
      for (var n = 0; n < nodes.length; n++) {
        var nd = nodes[n];
        if (nd.nodeType !== 1) continue;
        var txt = nd.textContent || '';
        if (txt.length < 2000 &&
            (txt.indexOf('プロモーション') >= 0 ||
             txt.indexOf('Promoted') >= 0)) {
          var host = nd.closest
            ? nd.closest(CELL) : null;
          if (!host && r.target.closest) {
            host = r.target.closest(CELL);
          }
          if (host) forceCells.add(host);
        }
      }
    }
  }).observe(document.documentElement, {
    childList: true, subtree: true,
    attributes: true,
    attributeFilter: ['aria-selected']
  });
})();
