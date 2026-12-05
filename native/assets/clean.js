
(function () {
  if (!window.__twuiClean) {
    window.__twuiClean = true;
    var css = document.createElement('style');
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
    document.head.appendChild(css);
  }
  var BIRD = 'M21.543 7.104c.015.211.015.423.015.636 0 6.507-4.954 14.01-14.01 14.01v-.003A13.94 13.94 0 0 1 0 19.539a9.88 9.88 0 0 0 7.287-2.041 4.93 4.93 0 0 1-4.6-3.42 4.916 4.916 0 0 0 2.223-.084A4.926 4.926 0 0 1 .96 9.167v-.062a4.887 4.887 0 0 0 2.235.616A4.928 4.928 0 0 1 1.67 3.148 13.98 13.98 0 0 0 11.82 8.292a4.929 4.929 0 0 1 8.39-4.49 9.868 9.868 0 0 0 3.128-1.196 4.941 4.941 0 0 1-2.165 2.724A9.828 9.828 0 0 0 24 4.555a10.019 10.019 0 0 1-2.457 2.549z';
  function hidePromo(root) {
    root.querySelectorAll(
      '[data-testid="tweet"], [data-testid="cellInnerDiv"]'
    ).forEach(function (el) {
      if (el.dataset.twuiChecked) return;
      el.dataset.twuiChecked = '1';
      var t = el.textContent || '';
      if (t.indexOf('プロモーション') >= 0 ||
          t.indexOf('Promoted') >= 0) {
        el.style.display = 'none';
      }
    });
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
          a.style.setProperty('display', 'none',
                              'important');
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
    /* selected tab: paint only the thin underline bar blue
       (the previous CSS rule colored the whole tab) */
    document.querySelectorAll(
      '[role="tab"][aria-selected="true"]'
    ).forEach(function (tab) {
      tab.querySelectorAll('div').forEach(function (d) {
        var h = d.offsetHeight;
        if (h > 0 && h <= 5 && d.offsetWidth > 10) {
          d.style.setProperty('background-color',
            'rgb(29,155,240)', 'important');
        }
      });
    });
  }
  hidePromo(document);
  restyle();
  if (!window.__twuiObs) {
    window.__twuiObs = true;
    new MutationObserver(function () {
      hidePromo(document);
      restyle();
    }).observe(document.documentElement,
               {childList: true, subtree: true});
  }
})();
