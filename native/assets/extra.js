
(function () {
  if (window.__twuiExtra) return;
  window.__twuiExtra = true;
  function hide() {
    document.querySelectorAll('header a').forEach(
      function (a) {
        var t = (a.textContent || '').trim();
        if (t.indexOf('記事') === 0) {
          a.style.setProperty('display', 'none',
                              'important');
        }
      });
  }
  hide();
  new MutationObserver(hide).observe(
    document,
    {childList: true, subtree: true});
})();
