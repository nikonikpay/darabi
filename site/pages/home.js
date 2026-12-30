/* Home page behaviour. No ampersand anywhere: WordPress mangles it inside inline scripts. */
(function () {
  var root = document.getElementById('mzh');
  if (!root) return;
  var all = function (s, el) { return Array.prototype.slice.call((el || root).querySelectorAll(s)); };
  var one = function (s, el) { return (el || root).querySelector(s); };
  var still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  /* theme: the system's until the visitor chooses */
  var saved = null;
  try { saved = localStorage.getItem('mzh-theme'); } catch (e) {}
  var system = window.matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
  var forced = new URLSearchParams(location.search).get('theme');
  root.setAttribute('data-theme', forced || saved || system);
  one('#h-theme').addEventListener('click', function () {
    var next = root.getAttribute('data-theme') === 'light' ? 'dark' : 'light';
    root.setAttribute('data-theme', next);
    try { localStorage.setItem('mzh-theme', next); } catch (e) {}
  });

  /* menu */
  var nav = one('.h-nav'), burger = one('.h-burger');
  burger.addEventListener('click', function () {
    burger.setAttribute('aria-expanded', String(nav.classList.toggle('open')));
  });
  all('.h-dd > button').forEach(function (b) {
    b.addEventListener('click', function () { b.setAttribute('aria-expanded', String(b.parentNode.classList.toggle('open'))); });
  });
  document.addEventListener('keydown', function (e) {
    if (e.key !== 'Escape') return;
    nav.classList.remove('open');
    all('.h-dd').forEach(function (d) { d.classList.remove('open'); });
    if (document.activeElement) document.activeElement.blur();
  });

  /* rails: in a right-to-left scroller "next" is towards the negative side */
  function move(track, dir, wrap) {
    var at = Math.abs(track.scrollLeft), max = track.scrollWidth - track.clientWidth;
    if (wrap) {
      if (dir > 0) { if (at >= max - 4) { track.scrollTo({ left: 0 }); return; } }
      if (dir < 0) { if (at <= 4) { track.scrollTo({ left: -max }); return; } }
    }
    track.scrollBy({ left: -dir * track.clientWidth * (wrap ? 1 : 0.8) });
  }
  all('.h-railwrap').forEach(function (w) {
    var rail = one('.h-rail', w), arrows = all('.h-arrow', w);
    arrows[0].addEventListener('click', function () { move(rail, -1, false); });
    arrows[1].addEventListener('click', function () { move(rail, 1, false); });
    function fit() { var short = rail.scrollWidth <= rail.clientWidth + 4; arrows.forEach(function (a) { a.hidden = short; }); }
    fit();
    window.addEventListener('resize', fit);
  });

  /* opening slider: moves by itself only while seen, untouched and not paused */
  var hero = one('.h-hero'), track = one('.h-slides'), dots = all('.h-dots button:not(.h-pause)'), pause = one('.h-pause');
  var paused = still, hover = false, seen = true;
  function at() { return Math.round(Math.abs(track.scrollLeft) / track.clientWidth); }
  function mark() { dots.forEach(function (d, i) { d.setAttribute('aria-current', String(i === at())); }); }
  track.addEventListener('scroll', mark, { passive: true });
  dots.forEach(function (d, i) { d.addEventListener('click', function () { track.scrollTo({ left: -i * track.clientWidth }); }); });
  one('.h-arrow.prev', hero).addEventListener('click', function () { move(track, -1, true); });
  one('.h-arrow.next', hero).addEventListener('click', function () { move(track, 1, true); });
  pause.setAttribute('aria-pressed', String(paused));
  pause.addEventListener('click', function () { paused = !paused; pause.setAttribute('aria-pressed', String(paused)); });
  ['pointerenter', 'focusin'].forEach(function (n) { hero.addEventListener(n, function () { hover = true; }); });
  ['pointerleave', 'focusout'].forEach(function (n) { hero.addEventListener(n, function () { hover = false; }); });
  mark();
  setInterval(function () { if (paused || hover || !seen || document.hidden) return; move(track, 1, true); }, 6000);

  /* price tabs */
  var tabs = all('.h-seg button');
  tabs.forEach(function (t) {
    t.addEventListener('click', function () {
      tabs.forEach(function (o) { o.setAttribute('aria-selected', String(o === t)); });
      all('[data-pane]').forEach(function (p) {
        p.hidden = p.getAttribute('data-pane') !== t.getAttribute('data-tab');
        all('[data-rv]', p).forEach(function (c) { c.classList.add('in'); });
      });
    });
  });

  /* stories open large */
  var view = one('.h-view'), big = one('img', view), cap = one('p', view);
  all('.h-story').forEach(function (s) {
    s.addEventListener('click', function () {
      var thumb = one('img', s).src;
      big.onerror = function () { big.onerror = null; big.src = thumb; };
      big.src = s.getAttribute('data-big');
      big.alt = cap.textContent = s.getAttribute('data-title');
      view.showModal();
    });
  });
  one('button', view).addEventListener('click', function () { view.close(); });
  view.addEventListener('click', function (e) { if (e.target === view) view.close(); });

  /* reveal once; counters run up as they appear */
  function count(el) {
    var end = +el.getAttribute('data-count'), t0 = null;
    function step(t) {
      if (t0 === null) t0 = t;
      var k = Math.min(1, (t - t0) / 1200);
      el.textContent = Math.round(end * (1 - Math.pow(1 - k, 3))).toLocaleString('en-US');
      if (k < 1) requestAnimationFrame(step);
    }
    requestAnimationFrame(step);
  }
  if ('IntersectionObserver' in window) {
    root.classList.add('js');
    var io = new IntersectionObserver(function (es) {
      es.forEach(function (e) {
        if (!e.isIntersecting) return;
        e.target.classList.add('in');
        io.unobserve(e.target);
        if (!still) all('[data-count]', e.target).forEach(count);
      });
    }, { rootMargin: '0px 0px -40px 0px' });
    all('[data-rv]').forEach(function (el) { io.observe(el); });
    new IntersectionObserver(function (es) { seen = es[0].isIntersecting; }).observe(hero);
    var live = all('[data-live]'), board = one('.h-tiles'), onScreen = false;
    new IntersectionObserver(function (es) { onScreen = es[0].isIntersecting; }).observe(board);
    /* sample readings drift a little, only while the plate is on screen */
    if (!still) setInterval(function () {
      if (!onScreen || document.hidden) return;
      live.forEach(function (v) {
        var base = v.getAttribute('data-live'), d = base.indexOf('.') < 0 ? 0 : 1;
        v.textContent = (+base * (1 + (Math.random() - 0.5) * 0.06)).toFixed(d);
      });
    }, 1500);
  }
})();
