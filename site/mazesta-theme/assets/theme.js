/* The one script of the site. Each part looks for its own element first, so it runs on every page. No jQuery. */
(function () {
  var html = document.documentElement;
  var all = function (s, el) { return Array.prototype.slice.call((el || document).querySelectorAll(s)); };
  var one = function (s, el) { return (el || document).querySelector(s); };
  var still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  /* a change on the page, morphing where the browser can. The box that changes is named only while it does, so it
     is never lifted over the header or the dock by some other transition. */
  function swap(change, box, name) {
    if (still || !document.startViewTransition) { change(); return; }
    if (box) box.style.viewTransitionName = name;
    var t = document.startViewTransition(change);
    if (box) t.finished.then(function () { box.style.viewTransitionName = ''; });
  }
  function cookie(name) {
    var m = document.cookie.match(new RegExp('(?:^|; )' + name + '=([^;]*)'));
    return m ? decodeURIComponent(m[1]) : '';
  }

  /* theme: set before the first paint by the line in the head; here it only changes */
  var model = null;
  all('.h-theme').forEach(function (b) {
    b.addEventListener('click', function () {
      var next = html.getAttribute('data-theme') === 'light' ? 'dark' : 'light';
      swap(function () { html.setAttribute('data-theme', next); if (model) model.redraw(); });
      try { localStorage.setItem('mz-theme', next); } catch (e) {}
    });
  });

  /* dialogs: prices, search, the whole menu */
  function shut(d) {
    d.addEventListener('click', function (e) { if (e.target === d) d.close(); });
    one('.close', d).addEventListener('click', function () { d.close(); });
  }
  all('[data-open]').forEach(function (b) {
    b.addEventListener('click', function () {
      var d = one('[data-dlg="' + b.getAttribute('data-open') + '"]');
      d.showModal();
      var field = one('input', d);
      if (field) field.focus();
    });
  });
  all('dialog.h-dlg').forEach(shut);

  /* the header's lists: open by pointer in CSS, by touch and keyboard here */
  var tops = all('.h-nav li.has > button');
  tops.forEach(function (b) {
    b.addEventListener('click', function () {
      var open = b.getAttribute('aria-expanded') === 'true';
      tops.forEach(function (o) { o.setAttribute('aria-expanded', 'false'); });
      b.setAttribute('aria-expanded', String(!open));
    });
  });
  /* a table wider than the text scrolls in its own box */
  all('.m-prose table').forEach(function (t) {
    if (t.closest('.table-scroll,.wp-block-table')) return;
    var box = document.createElement('div');
    box.className = 'table-scroll';
    box.tabIndex = 0;
    t.replaceWith(box);
    box.append(t);
  });
  /* items that did not fit leave the tab order; a list near the edge moves in */
  var nav = one('.h-nav ul');
  if (nav) {
    new ResizeObserver(function () {
      var items = [].slice.call(nav.children);
      items.forEach(function (li) { li.inert = li.offsetTop > items[0].offsetTop; });
      all('.h-drop', nav).forEach(function (d) {
        d.style.removeProperty('--shift');
        var over = 12 - d.getBoundingClientRect().left;
        if (over > 0) d.style.setProperty('--shift', -over + 'px');
      });
    }).observe(nav);
  }
  document.addEventListener('keydown', function (e) { if (e.key === 'Escape') tops.forEach(function (o) { o.setAttribute('aria-expanded', 'false'); }); });
  document.addEventListener('click', function (e) { if (!e.target.closest('.h-nav')) tops.forEach(function (o) { o.setAttribute('aria-expanded', 'false'); }); });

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

  /* shelves page by whole cards; in a right-to-left scroller "next" is towards the negative side */
  var pager = one('.h-pager');
  function shelf() { return one('.h-shelf[data-pane]:not([hidden])'); }
  function fitPager() { var r = pager ? shelf() : null; if (r) pager.hidden = r.scrollWidth <= r.clientWidth + 4; }
  if (pager) {
    all('button', pager).forEach(function (b) {
      b.addEventListener('click', function () {
        var r = shelf(), dir = b.classList.contains('next') ? 1 : -1;
        r.scrollBy({ left: -dir * (r.clientWidth + 12) });
      });
    });
    fitPager();
    window.addEventListener('resize', fitPager);
  }

  /* the cart: a mark on its key when something is in it. The page itself is the same for everyone, so it stays cached. */
  function cartMark() { all('.h-ico.cart').forEach(function (a) { a.classList.toggle('full', Number(cookie('woocommerce_items_in_cart')) > 0); }); }
  cartMark();
  window.addEventListener('pageshow', cartMark);
  all('a[data-add]').forEach(function (a) {
    a.addEventListener('click', function (e) {
      if (!MZ.cart || a.classList.contains('done')) { if (a.classList.contains('done')) { e.preventDefault(); location.href = one('.h-ico.cart').href; } return; }
      e.preventDefault();
      if (a.classList.contains('busy')) return;
      a.classList.add('busy');
      fetch(MZ.cart, { method: 'POST', credentials: 'same-origin', body: new URLSearchParams({ product_id: a.getAttribute('data-add'), quantity: 1 }) })
        .then(function (r) { return r.json(); })
        .then(function (r) {
          a.classList.remove('busy');
          if (r.error) { location.href = r.product_url || a.href; return; }
          a.classList.add('done');
          a.setAttribute('aria-label', 'به سبد اضافه شد؛ رفتن به سبد خرید');
          cartMark();
          say('به سبد خرید اضافه شد', one('.h-ico.cart').href, 'دیدن سبد');
        })
        .catch(function () { location.href = a.href; });
    });
  });
  function say(words, href, go) {
    var old = one('.m-toast');
    if (old) old.remove();
    var t = document.createElement('div');
    t.className = 'm-toast';
    t.setAttribute('role', 'status');
    t.textContent = words;
    var a = document.createElement('a');
    a.href = href;
    a.textContent = go;
    t.appendChild(a);
    document.body.appendChild(t);
    setTimeout(function () { t.remove(); }, 5000);
  }

  /* pictures at full size: the product's and the gallery's share one dialog */
  var viewer = null, set = [], at = 0;
  function view(items, n) {
    if (!viewer) {
      viewer = document.createElement('dialog');
      viewer.className = 'm-view';
      viewer.setAttribute('aria-label', 'نمایش تصویر');
      viewer.innerHTML = '<button type="button" class="h-ico close" aria-label="بستن"></button><button type="button" class="h-ico prev" aria-label="عکس قبلی">›</button><img alt=""><button type="button" class="h-ico next" aria-label="عکس بعدی">‹</button><p></p>';
      one('.close', viewer).textContent = '×';
      document.body.appendChild(viewer);
      shut(viewer);
      one('.next', viewer).addEventListener('click', function () { turn(1); });
      one('.prev', viewer).addEventListener('click', function () { turn(-1); });
      viewer.addEventListener('keydown', function (e) { if (e.key === 'ArrowLeft') turn(1); if (e.key === 'ArrowRight') turn(-1); });
      var x0 = null;
      viewer.addEventListener('touchstart', function (e) { x0 = e.touches[0].clientX; }, { passive: true });
      viewer.addEventListener('touchend', function (e) {
        var d = e.changedTouches[0].clientX - x0;
        if (Math.abs(d) > 50) turn(d > 0 ? 1 : -1);
      });
    }
    set = items;
    at = n;
    turn(0);
    if (!viewer.open) viewer.showModal();
  }
  function turn(by) {
    at = (at + by + set.length) % set.length;
    one('img', viewer).src = set[at].src;
    one('img', viewer).alt = set[at].name || '';
    one('p', viewer).textContent = (set[at].name || '') + (set.length > 1 ? '  ' + (at + 1) + ' / ' + set.length : '');
    all('.prev,.next', viewer).forEach(function (b) { b.hidden = set.length < 2; });
  }

  /* the product's pictures */
  var shots = one('.p-shots');
  if (shots) {
    var main = one('.p-big', shots), row = all('.p-row button', shots);
    row.forEach(function (b) {
      b.addEventListener('click', function () {
        row.forEach(function (o) { o.setAttribute('aria-pressed', String(o === b)); });
        var img = one('img', main);
        img.removeAttribute('srcset');
        img.src = b.getAttribute('data-src');
        main.href = b.getAttribute('data-full');
      });
    });
    if (main.hasAttribute('data-zoom')) main.addEventListener('click', function (e) {
      e.preventDefault();
      var alt = one('img', main).alt;
      var list = row.length ? row.map(function (b) { return { src: b.getAttribute('data-full'), name: alt }; }) : [{ src: main.href, name: alt }];
      var n = row.findIndex(function (b) { return b.getAttribute('aria-pressed') === 'true'; });
      view(list, Math.max(0, n));
    });
  }

  /* more of a list on the same page: the gallery */
  document.addEventListener('click', function (e) {
    var pic = e.target.closest('.g-pic');
    if (!pic) return;
    e.preventDefault();
    var pics = all('.g-pic');
    view(pics.map(function (p) { return { src: p.href, name: p.getAttribute('data-name') }; }), pics.indexOf(pic));
  });
  var more = one('.g-more');
  if (more) more.addEventListener('click', function (e) {
    e.preventDefault();
    if (more.classList.contains('busy')) return;
    more.classList.add('busy');
    fetch(more.href).then(function (r) { return r.text(); }).then(function (t) {
      var page = new DOMParser().parseFromString(t, 'text/html'), wall = one('.g-wall'), next = one('.g-more', page);
      all('.g-wall > *', page).forEach(function (n) { wall.appendChild(document.adoptNode(n)); });
      more.classList.remove('busy');
      if (next) more.href = next.getAttribute('href'); else more.remove();
    }).catch(function () { location.href = more.href; });
  });

  /* filters are open beside the list on a wide screen and behind their key on a small one */
  var side = one('.s-all');
  if (side) {
    var wide = window.matchMedia('(min-width:901px)');
    var fit = function () { side.open = wide.matches; };
    fit();
    wide.addEventListener('change', fit);
  }

  if (one('.h-finder')) finder();
  if (one('#h-big')) work();
  tilt();
  spy();

  function finder() {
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
    all('.h-apps button').forEach(function (b) { b.addEventListener('click', function () { swap(function () { pickApp(b); }, cfgbox, 'mz-cfgs'); }); });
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
        }, cfgbox, 'mz-cfgs');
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
    window.addEventListener('resize', function () { if (!model) placeStill(); });
    window.addEventListener('load', function () { if (!model) placeStill(); });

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
      s.src = MZ.model;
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
            a.href = MZ.shop.replace(/\/$/, '') + '/' + n[1] + '/';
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
  }

  function work() {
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
        }, one('.h-screen'), 'mz-screen');
      });
    });
  }

  function tilt() {
    /* a category's part leans towards the pointer */
    if (!still) all('.h-cat').forEach(function (c) {
      c.addEventListener('pointermove', function (e) {
        var r = c.getBoundingClientRect(), x = (e.clientX - r.left) / r.width - 0.5, y = (e.clientY - r.top) / r.height - 0.5;
        c.style.setProperty('--ry', (x * 24).toFixed(1) + 'deg');
        c.style.setProperty('--rx', (-y * 18).toFixed(1) + 'deg');
      });
      c.addEventListener('pointerleave', function () { c.style.removeProperty('--ry'); c.style.removeProperty('--rx'); });
    });
  }

  /* signing in, or proving a number, by a code sent to it: Mazesta Connect prints the form and answers it */
  all('[data-sms]').forEach(function (f) {
    var line = one('.say', f), again = one('[data-again]', f), sent = '', ch = '', timer = 0;
    function step(name) { all('[data-step]', f).forEach(function (s) { s.hidden = s.getAttribute('data-step') !== name; }); one('[name=' + name + ']', f).focus(); }
    function wait(s) { clearInterval(timer); again.disabled = true; timer = setInterval(function () { again.textContent = s > 0 ? 'فرستادن دوباره تا ' + s + ' ثانیه دیگر' : 'فرستادن دوبارهٔ کد'; if (s-- <= 0) { clearInterval(timer); again.disabled = false; } }, 1000); }
    function ask(path, body, done) {
      var keys = all('button', f), h = { 'Content-Type': 'application/json' }, n = f.getAttribute('data-nonce');
      if (n) h['X-WP-Nonce'] = n;
      line.textContent = '';
      keys.forEach(function (b) { b.disabled = true; });
      fetch(f.getAttribute('data-sms') + path, { method: 'POST', credentials: 'same-origin', headers: h, body: JSON.stringify(body) })
        .then(function (r) { return r.json().then(function (j) { if (!r.ok) throw new Error(j.error || j.message); return j; }); })
        .then(function (j) { keys.forEach(function (b) { b.disabled = false; }); done(j); })
        .catch(function (e) { keys.forEach(function (b) { b.disabled = false; }); line.textContent = e instanceof TypeError || e instanceof SyntaxError ? 'ارتباط با سایت برقرار نشد؛ دوباره امتحان کنید.' : e.message; });
    }
    function send() {
      ask('code', { mobile: sent }, function (j) {
        ch = j.challenge; one('[data-to]', f).textContent = sent; one('[name=code]', f).value = ''; step('code'); wait(60);
        /* the phone hands the code over by itself where the message names this site */
        if ('OTPCredential' in window) navigator.credentials.get({ otp: { transport: ['sms'] }, signal: AbortSignal.timeout(j.minutes * 60000) }).then(function (c) { one('[name=code]', f).value = c.code; enter(); }).catch(function () {});
      });
    }
    function enter() {
      var r = one('[name=remember]', f);
      ask('verify', { mobile: sent, challenge: ch, code: one('[name=code]', f).value, remember: !!(r && r.checked), go: f.getAttribute('data-go') }, function (j) { line.textContent = 'انجام شد…'; location.assign(j.go); if (location.hash || j.go === location.href) location.reload(); });
    }
    f.addEventListener('submit', function (e) { e.preventDefault(); if (one('[data-step=code]', f).hidden) { sent = one('[name=mobile]', f).value.trim(); send(); } else enter(); });
    again.addEventListener('click', send);
    one('[data-back]', f).addEventListener('click', function () { clearInterval(timer); step('mobile'); });
  });

  /* which part of a product's page is being read */
  function spy() {
    var links = all('.p-nav a, .h-dock a[href^="#"]');
    if (!links.length || !('IntersectionObserver' in window)) return;
    var seen = new IntersectionObserver(function (es) {
      es.forEach(function (e) {
        if (e.isIntersecting) links.forEach(function (a) { a.classList.toggle('here', a.getAttribute('href') === '#' + e.target.id); });
      });
    }, { rootMargin: '-35% 0px -60% 0px' });
    links.forEach(function (a) { var s = one(a.getAttribute('href')); if (s) seen.observe(s); });
  }
})();
