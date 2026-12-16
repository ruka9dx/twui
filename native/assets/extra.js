
(function () {
  if (window.__twuiExtra) return;
  window.__twuiExtra = true;
  var BIRD = 'M459.37 151.716c.325 4.548.325 9.097.325 13.645 0 138.72-105.583 298.558-298.558 298.558-59.452 0-114.68-17.219-161.137-47.106 8.447.974 16.568 1.299 25.34 1.299 49.055 0 94.213-16.568 130.274-44.832-46.132-.975-84.792-31.188-98.112-72.772 6.498.974 12.995 1.624 19.818 1.624 9.421 0 18.843-1.3 27.614-3.573-48.076-9.747-84.143-51.98-84.143-102.985v-1.299c13.969 7.797 30.214 12.67 47.431 13.319-28.264-18.843-46.781-51.005-46.781-87.391 0-19.492 5.197-37.36 14.294-52.954 51.655 63.675 129.3 105.258 216.365 109.807-1.624-7.797-2.599-15.918-2.599-24.04 0-57.828 46.782-104.934 104.934-104.934 30.213 0 57.502 12.67 76.67 33.137 23.715-4.548 46.456-13.32 66.599-25.34-7.798 24.366-24.366 44.833-46.132 57.827 21.117-2.273 41.584-8.122 60.426-16.243-14.292 20.791-32.161 39.308-52.628 54.253z';
  function style() {
    if (document.getElementById('twui-nav-white')) return;
    var s = document.createElement('style');
    s.id = 'twui-nav-white';
    s.textContent = 'a[href="/home"],a[href="/home"] *{color:#fff !important;fill:#fff !important;}';
    (document.head || document.documentElement).appendChild(s);
  }
  function bird() {
    document.querySelectorAll('a').forEach(function (a) {
      var label = (a.getAttribute('aria-label') || '').trim();
      var href = a.getAttribute('href') || '';
      var isLogo = /^(X|Twitter)$/.test(label) || (href === '/home' && !a.textContent.trim());
      if (!isLogo || a.__twuiBird) return;
      var svg = a.querySelector('svg');
      if (!svg) return;
      a.__twuiBird = true;
      svg.setAttribute('viewBox', '0 0 512 512');
      svg.innerHTML = '<path d="' + BIRD + '" fill="#fff"/>';
    });
  }
  function hide() {
    document.querySelectorAll('a,button,[role="button"]').forEach(function (a) { if(a.closest('[role="menu"],[role="dialog"],[data-testid="Dropdown"]')) return; if(a.getBoundingClientRect().left>350) return;
      var t = (a.textContent || '').trim();
      if (t.indexOf('記事') === 0 || t.indexOf('Articles') === 0) a.style.setProperty('display', 'none', 'important');
      if (/^(ホーム|話題を検索|通知|チャット|履歴|プロフィール|フォローリクエスト|もっと見る|ブックマーク|リスト|コミュニティ|Home|Explore|Notifications|Chat|Messages|History|Profile|More|Bookmarks|Lists|Communities)/.test(t)) { a.style.setProperty('color','#fff','important'); [a,a.firstElementChild].forEach(function(el){if(el){el.style.setProperty('padding-top','6px','important');el.style.setProperty('padding-bottom','6px','important');el.style.setProperty('height',NAV+'px','important');el.style.setProperty('min-height',NAV+'px','important');el.style.setProperty('max-height',NAV+'px','important');}});a.querySelectorAll('*').forEach(function(e){e.style.setProperty('color','#fff','important');e.style.setProperty('fill','#fff','important');if(e.children.length===0&&e.textContent.trim())e.style.setProperty('font-size','20px','important');}); }
    });
  }
  var FONT = '__TWUI_FONT__'; var NAV = '__TWUI_NAV__'; window.__twuiSetNav=function(v){NAV=v;run();};
  function font() {
    if (!FONT) return;
    var el = document.getElementById('twui-font');
    if (!el) { el = document.createElement('style'); el.id = 'twui-font'; (document.head || document.documentElement).appendChild(el); }
    var css = '*{font-family:"' + FONT + '",sans-serif !important;-webkit-font-smoothing:antialiased !important;text-rendering:optimizeLegibility !important;}';
    if (el.textContent !== css) el.textContent = css;
  }
  window.__twuiSetFont = function (f) { FONT = f || ''; var el = document.getElementById('twui-font'); if (el) el.remove(); font(); };
  function run() { style(); bird(); hide(); font(); }
  run();
  new MutationObserver(run).observe(document, {childList: true, subtree: true});
})();
