/* Home page behaviour. No ampersand anywhere: WordPress mangles it inside inline scripts. */
(function () {
  var root = document.getElementById('mzh');
  if (!root) return;
  var all = function (s, el) { return Array.prototype.slice.call((el || root).querySelectorAll(s)); };
  var one = function (s, el) { return (el || root).querySelector(s); };
  var still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  /* a change on the page, morphing where the browser can. The box that changes is named only while it does, so it
     is never lifted over the header or the dock by some other transition. */
  function swap(change, box, name) {
    if (still || !document.startViewTransition) { change(); return; }
    if (box) box.style.viewTransitionName = name;
    var t = document.startViewTransition(change);
    if (box) t.finished.then(function () { box.style.viewTransitionName = ''; });
  }

  /* theme: the system's until the visitor chooses */
  var saved = null;
  try { saved = localStorage.getItem('mzh-theme'); } catch (e) {}
  var system = window.matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
  var forced = new URLSearchParams(location.search).get('theme');
  var model = null;
  function theme(t) {
    root.setAttribute('data-theme', t);
    document.documentElement.setAttribute('data-theme', t);
    if (model) model.redraw();
  }
  theme(forced || saved || system);
  one('#h-theme').addEventListener('click', function () {
    var next = root.getAttribute('data-theme') === 'light' ? 'dark' : 'light';
    swap(function () { theme(next); });
    try { localStorage.setItem('mzh-theme', next); } catch (e) {}
  });

  /* dialogs: prices, search, the whole menu */
  all('[data-open]').forEach(function (b) {
    b.addEventListener('click', function () {
      var d = one('[data-dlg="' + b.getAttribute('data-open') + '"]');
      d.showModal();
      var field = one('input', d);
      if (field) field.focus();
    });
  });
  all('dialog').forEach(function (d) {
    d.addEventListener('click', function (e) { if (e.target === d) d.close(); });
    one('.close', d).addEventListener('click', function () { d.close(); });
  });

  /* tabs: each group swaps the panes that carry its own names */
  all('.h-seg:not(.fam)').forEach(function (group) {
    var tabs = all('button', group);
    tabs.forEach(function (t) {
      t.addEventListener('click', function () {
        var change = function () {
          tabs.forEach(function (o) {
            o.setAttribute('aria-selected', String(o === t));
            all('[data-pane="' + o.getAttribute('data-tab') + '"]').forEach(function (p) { p.hidden = o !== t; });
          });
          fitPager();
        };
        /* a transition would paint the page over an open dialog */
        if (group.closest('dialog')) change(); else swap(change);
      });
    });
  });

  /* the finder: kind of work, then software, then one of its systems */
  var stage = one('.stage'), host = one('.h-model'), quote = one('#h-quote'), line = one('.h-pickline');
  var tags = { cpu: one('.h-tag.cpu'), gpu: one('.h-tag.gpu'), ram: one('.h-tag.ram') };
  var app = 'revit', hot = 'cpu', cfgbox = one('.h-cfgbox');
  /* where those parts are in img3d/pc.webp (640x720), for the names to stand on the picture before the model does */
  var REST = { cpu: [0.308, 0.324], gpu: [0.353, 0.636], ram: [0.477, 0.321] };
  function placeStill() {
    var w = host.clientWidth, h = host.clientHeight, k = Math.min(w / 640, h / 720);
    place(function (part) { return [(w / 2 + (REST[part][0] - 0.5) * 640 * k) / w, (h / 2 + (REST[part][1] - 0.5) * 720 * k) / h]; });
  }
  function chosen() { return one('.h-cfgs[data-app="' + app + '"] .h-cfg.on'); }
  function show() {
    var c = chosen();
    quote.hidden = !c;
    if (c) quote.href = c.getAttribute('data-quote');
    Object.keys(tags).forEach(function (k) {
      var words = c ? c.getAttribute('data-' + k) : '';
      tags[k].textContent = words;
      tags[k].hidden = !words;
      tags[k].classList.toggle('on', k === hot);
    });
    if (model) { model.light(hot); model.redraw(); } else placeStill();
  }
  function panes() { all('.h-cfgs').forEach(function (p) { p.hidden = p.getAttribute('data-app') !== app; }); }
  function pickApp(button) {
    app = button.getAttribute('data-app');
    hot = button.getAttribute('data-part');
    all('.h-apps button').forEach(function (b) { b.setAttribute('aria-pressed', String(b === button)); });
    panes();
    show();
  }
  all('.h-apps button').forEach(function (b) { b.addEventListener('click', function () { swap(function () { pickApp(b); }, cfgbox, 'mzh-cfgs'); }); });
  all('.h-seg.fam button').forEach(function (t) {
    t.addEventListener('click', function () {
      var fam = t.getAttribute('data-fam');
      swap(function () {
        all('.h-seg.fam button').forEach(function (o) { o.setAttribute('aria-selected', String(o === t)); });
        all('.h-apps').forEach(function (g) { g.hidden = g.getAttribute('data-fam') !== fam; });
        var first = one('.h-apps[data-fam="' + fam + '"] button');
        if (first) { pickApp(first); return; }
        app = fam;
        hot = 'gpu';
        panes();
        show();
      }, cfgbox, 'mzh-cfgs');
    });
  });
  all('.h-cfg .pick').forEach(function (b) {
    b.addEventListener('click', function () {
      var row = b.parentNode;
      all('.h-cfg', row.parentNode).forEach(function (o) {
        o.classList.toggle('on', o === row);
        one('.pick', o).setAttribute('aria-pressed', String(o === row));
      });
      show();
    });
  });
  show();

  /* the live 3D tower takes the place of its picture once the page is quiet */
  var NAMES = { gpu: ['کارت گرافیک', 'graphic-card'], cpu: ['پردازنده', 'cpu'], ram: ['حافظه رم', 'ram-memory'], storage: ['حافظه SSD', 'ssd-drive'], board: ['مادربرد', 'motherboard'], fans: ['خنک‌کننده', 'cooling-systems'], radiator: ['خنک‌کننده', 'cooling-systems'], cable: ['لوازم جانبی', 'accessory'], exhaust: ['خنک‌کننده', 'cooling-systems'] };
  function place(project) {
    var w = stage.clientWidth, box = host.getBoundingClientRect(), from = stage.getBoundingClientRect();
    Object.keys(tags).forEach(function (k) {
      var at = project(k), t = tags[k];
      if (!at || t.hidden) return;
      var x = box.left - from.left + at[0] * box.width, y = box.top - from.top + at[1] * box.height;
      var dx = k === 'cpu' ? -t.offsetWidth - 10 : k === 'ram' ? 10 : -t.offsetWidth / 2;
      var dy = k === 'gpu' ? 24 : k === 'cpu' ? 8 : -46;
      var left = Math.max(8, Math.min(w - t.offsetWidth - 8, x + dx));
      t.style.transform = 'translate(' + Math.round(left) + 'px,' + Math.round(y + dy) + 'px)';
    });
    stage.classList.add('live');
  }
  function start() {
    var s = document.createElement('script');
    s.src = 'home3d.js';
    s.onload = function () {
      var img = one('img', host);
      var live = document.createElement('div');
      live.className = 'live';
      host.appendChild(live);
      window.mzModel3d(live, 'pc', {
        modules: 4,
        onFrame: function (project) { place(project); if (img.parentNode) img.remove(); },
        onHover: function (part) { if (!part) setTimeout(function () { live.light(hot); }, 0); },
        onPick: function (part) {
          var n = NAMES[part];
          if (!n) return;
          line.textContent = '';
          var a = document.createElement('a');
          a.href = 'https://www.dfmrendering.com/product-category/' + n[1] + '/';
          a.textContent = 'دیدن محصولات: ' + n[0];
          line.appendChild(a);
        }
      });
      live.firstChild.style.touchAction = 'pan-y'; /* a finger moving up or down scrolls the page; sideways turns the model */
      model = live;
      live.light(hot);
    };
    document.body.appendChild(s);
  }
  /* without a real graphics chip the picture stays: drawing it in software would stall the page */
  var able = document.createElement('canvas').getContext('webgl2', { failIfMajorPerformanceCaveat: true });
  var saving = navigator.connection ? navigator.connection.saveData : false;
  var hint = line.textContent;
  if (able ? saving : true) line.textContent = '';
  else if (window.matchMedia('(max-width:640px)').matches) {
    /* building the model holds a phone's page for about a second, so there it waits to be asked */
    var go = document.createElement('button');
    go.type = 'button';
    go.className = 'h-3d';
    go.textContent = 'چرخاندن مدل سه‌بعدی';
    line.textContent = '';
    line.appendChild(go);
    go.addEventListener('click', function () { line.textContent = hint; start(); });
  } else {
    var later = window.requestIdleCallback || function (f) { setTimeout(f, 600); };
    if (document.readyState === 'complete') later(start);
    else window.addEventListener('load', function () { later(start); });
  }

  /* shelves page by whole cards; in a right-to-left scroller "next" is towards the negative side */
  var pager = one('.h-pager');
  function shelf() { return one('.h-shelf[data-pane]:not([hidden])'); }
  function fitPager() { var r = shelf(); pager.hidden = r.scrollWidth <= r.clientWidth + 4; }
  all('button', pager).forEach(function (b) {
    b.addEventListener('click', function () {
      var r = shelf(), dir = b.classList.contains('next') ? 1 : -1;
      r.scrollBy({ left: -dir * (r.clientWidth + 12) });
    });
  });
  fitPager();
  window.addEventListener('resize', function () { fitPager(); if (!model) placeStill(); });
  window.addEventListener('load', function () { if (!model) placeStill(); });

  /* the work stage */
  var big = one('#h-big'), cap = one('.h-screen figcaption');
  big.addEventListener('error', function () { var t = big.getAttribute('data-thumb'); if (big.getAttribute('src') !== t) big.src = t; });
  all('.h-thumb').forEach(function (b) {
    b.addEventListener('click', function () {
      swap(function () {
        all('.h-thumb').forEach(function (o) { o.setAttribute('aria-pressed', String(o === b)); });
        big.setAttribute('data-thumb', one('img', b).src);
        big.src = b.getAttribute('data-big');
        big.alt = b.getAttribute('data-title');
        one('b', cap).textContent = b.getAttribute('data-title');
        one('span', cap).textContent = b.getAttribute('data-badge');
      }, one('.h-screen'), 'mzh-screen');
    });
  });

  /* a category's part leans towards the pointer */
  if (!still) all('.h-cat').forEach(function (c) {
    c.addEventListener('pointermove', function (e) {
      var r = c.getBoundingClientRect(), x = (e.clientX - r.left) / r.width - 0.5, y = (e.clientY - r.top) / r.height - 0.5;
      c.style.setProperty('--ry', (x * 24).toFixed(1) + 'deg');
      c.style.setProperty('--rx', (-y * 18).toFixed(1) + 'deg');
    });
    c.addEventListener('pointerleave', function () { c.style.removeProperty('--ry'); c.style.removeProperty('--rx'); });
  });

  if (!('IntersectionObserver' in window)) return;

  /* which part of the page is being read: the header's and the dock's mark follows it */
  var mark = one('.h-nav .mark'), links = all('.h-nav a, .h-dock a[href^="#"]');
  function at(id) {
    links.forEach(function (a) { a.classList.toggle('here', a.getAttribute('href') === '#' + id); });
    var a = one('.h-nav a.here');
    if (a) { mark.style.width = a.offsetWidth + 'px'; mark.style.transform = 'translateX(' + a.offsetLeft + 'px)'; }
  }
  var spy = new IntersectionObserver(function (es) {
    es.forEach(function (e) { if (e.isIntersecting) at(e.target.id); });
  }, { rootMargin: '-45% 0px -54% 0px' });
  all('main section[id]').forEach(function (s) { spy.observe(s); });
  at('finder');

  /* the two counters run up once */
  if (!still) {
    var counting = new IntersectionObserver(function (es) {
      es.forEach(function (e) {
        if (!e.isIntersecting) return;
        counting.unobserve(e.target);
        var el = e.target, end = +el.getAttribute('data-count'), t0 = null;
        requestAnimationFrame(function step(t) {
          if (t0 === null) t0 = t;
          var k = Math.min(1, (t - t0) / 1400);
          el.textContent = Math.round(end * (1 - Math.pow(1 - k, 3))).toLocaleString('en-US');
          if (k < 1) requestAnimationFrame(step);
        });
      });
    });
    all('[data-count]').forEach(function (el) { counting.observe(el); });
  }
})();
