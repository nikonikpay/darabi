// The staff program's screens. The site decides what each person may do; the screens only hide what the site would refuse (S.me.perms comes from the site).
const S = { me: null, cfg: null, tops: {} };
class ApiError extends Error { constructor(msg, status, data) { super(msg); this.status = status; this.data = data; } }

async function api(method, path, body) {
  const bad = method !== 'GET' && path !== 'staff/lock' && [...document.querySelectorAll('input.date')].find(x => x.bad);   // the date before it must not be saved in its place
  if (bad) { bad.classList.add('bad'); bad.focus(); throw new ApiError(BAD_DATE, 0); }
  const r = await bridge.api(method, path, body);
  if (r.status === 202 && r.data && r.data.queued) toast('اتصال به سایت نیست؛ در صف ماند و با وصل شدن خودکار فرستاده می‌شود.');
  if (r.status >= 200 && r.status < 300 && r.data) return r.data;
  if (r.status === 401 && S.me) { S.me = null; showLogin('نشست شما تمام شد؛ دوباره وارد شوید.'); }
  throw new ApiError((r.data && r.data.error) || r.error || 'خطای ناشناخته', r.status, r.data);
}
const GET = p => api('GET', p), POST = async (p, b) => { const r = await api('POST', p, b || {}); if (p !== 'staff/lock') S.dirty = false; return r; };   // S.dirty: something typed is not saved yet (keys.js)
const qs = o => { const s = Object.entries(o).filter(([, v]) => v !== '' && v != null).map(([k, v]) => k + '=' + encodeURIComponent(v).replace(/[!'()*]/g, c => '%' + c.charCodeAt(0).toString(16).toUpperCase())).join('&'); return s ? '?' + s : ''; };
const can = (area, level) => !!S.me && (S.me.perms[area] || 0) >= (level || 1);
const fail = e => toast(e && e.message ? e.message : String(e), 'err');

/* ---------- local settings (this PC only) ---------- */
const prefs = {
  get() { let o = {}; try { o = JSON.parse(localStorage.getItem('mzd') || '{}'); } catch (e) { } return Object.assign({ labelW: 70, labelH: 50, shop: 'مازستا', phone: '', foot: 'لطفاً این رسید را هنگام تحویل همراه داشته باشید.', paper: 'A5', font: '' }, o); },
  set(o) { try { localStorage.setItem('mzd', JSON.stringify(Object.assign(prefs.get(), o))); } catch (e) { } },
};
// the face of the screens: '' is the program's own (Vazirmatn); a Windows font's name is quoted for CSS, letters it lacks come from the fonts after it
const cssFont = name => name ? '"' + String(name).replace(/["\\]/g, '') + '"' : '"Vazirmatn"';
const applyFont = name => document.documentElement.style.setProperty('--font', cssFont(name));
applyFont(prefs.get().font);

/* the menu's line drawings (24×24, drawn with the current colour) */
const ICONS = {
  home: 'M3 11l9-8 9 8M5 9.5V21h5v-6h4v6h5V9.5', tasks: 'M9 11l3 3 8-8M20 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h10', builds: 'M3 4h18v12H3zM8 20h8M12 16v4',
  jobs: 'M14.7 6.3a4 4 0 0 0-5.4 5.4L3 18v3h3l6.3-6.3a4 4 0 0 0 5.4-5.4l-2.5 2.5-2.8-.7-.7-2.8z', ships: 'M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6zM9 12l2 2 4-4',
  reports: 'M9 3h6v4H9zM9 5H6v16h12V5h-3M9 17v-3M12 17v-5M15 17v-2', customers: 'M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM2 21c0-4 3-6 7-6s7 2 7 6M16 3.5a4 4 0 0 1 0 7M18 15.5c2.5.8 4 2.7 4 5.5',
  invoices: 'M6 3h9l4 4v14H6zM15 3v4h4M9 12h7M9 16h7', payments: 'M4 8h15l-4-4M20 16H5l4 4', cheques: 'M3 6h18v12H3zM6 10h8M6 14h4M14 15l4-4',
  accounts: 'M4 7h16v13H5a1 1 0 0 1-1-1zM4 7l11-3v3M16 13.5h.01', acc: 'M11 4a8 8 0 1 0 9 9h-9zM15 3.5a7 7 0 0 1 5.5 5.5H15z', ledger: 'M5 4h14v16H7a2 2 0 0 1-2-2zM5 18a2 2 0 0 1 2-2h12M9 8h6',
  stock: 'M12 3l8 4.5v9L12 21l-8-4.5v-9zM4 7.5l8 4.5 8-4.5M12 12v9', purchases: 'M3 4h2l2.5 11h10L20 7H6M9 20h.01M17 20h.01', shortages: 'M12 4l9 16H3zM12 10v4M12 17h.01', outbox: 'M3 8l9-5 9 5v8l-9 5-9-5zM3 8l9 5 9-5M12 13v8',
  forms: 'M5 3h14v18H5zM5 8h14M9 12h6M9 16h3M12 8v0', stats: 'M4 3v18h17M8 17v-5M12 17V8M16 17v-9', flows: 'M4 4h6v5H4zM14 15h6v5h-6zM7 9v4a4 4 0 0 0 4 4h3', conflicts: 'M7 3v5a4 4 0 0 0 4 4h2a4 4 0 0 1 4 4v5M17 3v5a4 4 0 0 1-4 4h-2a4 4 0 0 0-4 4v5',
  backup: 'M12 3c4.4 0 8 1.1 8 2.5S16.4 8 12 8 4 6.9 4 5.5 7.6 3 12 3zM4 5.5v13c0 1.4 3.6 2.5 8 2.5s8-1.1 8-2.5v-13M4 12c0 1.4 3.6 2.5 8 2.5s8-1.1 8-2.5',
  'sec-day': 'M4 6h16v15H4zM4 10h16M8 3v5M16 3v5', 'sec-shop': 'M7 7h10v10H7zM10 3v4M14 3v4M10 17v4M14 17v4M3 10h4M3 14h4M17 10h4M17 14h4',
  'sec-sales': 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM15 9.5c-.5-1-1.6-1.5-3-1.5-1.7 0-3 .8-3 2s1.2 1.7 3 2 3 .8 3 2-1.3 2-3 2c-1.4 0-2.5-.5-3-1.5M12 6v2M12 16v2',
  'sec-stock': 'M3 21V9l9-5 9 5v12M7 21v-8h10v8M7 17h10', 'sec-manage': 'M4 7h10M18 7h2M14 5v4M4 17h3M11 17h9M7 15v4',
};
const icon = name => h('span', { class: 'ico', 'aria-hidden': 'true', html: '<svg viewBox="0 0 24 24"><path d="' + (ICONS[name] || 'M12 12h.01') + '"/></svg>' });

/* ---------- shell and routing ---------- */
const NAV = [['#/', 'خانه', () => true], ['#/customers', 'مشتری‌ها', () => can('customers')], ['#/builds', 'سیستم‌های نو', () => can('builds')], ['#/jobs', 'سرویس‌ها', () => can('jobs')], ['#/stock', 'انبار و کالاها', () => can('stock')], ['#/purchases', 'فاکتورهای خرید', () => can('stock')], ['#/stats', 'گزارش مالی و آمار', () => can('reports') && (can('jobs') || can('builds'))], ['#/reports', 'گزارش‌های تست', () => can('tests')]];

function showLogin(msg) {
  const app = clear($('#app')); document.body.classList.remove('in');
  const user = text('username', '', { autofocus: true, dir: 'ltr', autocapitalize: 'off' }), pass = h('input', { type: 'password', name: 'password', dir: 'ltr', autocomplete: 'current-password' });
  const err = h('div', { class: 'err', role: 'alert' }, msg || '');
  const go = async e => {
    e.preventDefault(); err.textContent = ''; btn.disabled = true;
    const r = await bridge.login(user.value.trim(), pass.value);
    btn.disabled = false;
    if (r.status === 200 && r.data) { S.me = r.data; if (r.data.offline) toast('بدون اتصال وارد شدید: نسخهٔ ذخیره‌شدهٔ این کامپیوتر را می‌بینید و ثبت‌ها در صف می‌مانند.'); await enter(); } else err.textContent = (r.data && r.data.error) || r.error || 'ورود ناموفق بود.';
  };
  const btn = h('button', { class: 'btn primary big', type: 'submit' }, 'ورود');
  app.append(h('form', { class: 'login', onsubmit: go }, h('div', { class: 'mark' }, 'M'), h('h1', {}, 'میز کار مازستا'), h('p', { class: 'muted' }, 'با نام کاربری و گذرواژهٔ خودتان وارد شوید.'),
    field('نام کاربری', user), field('گذرواژه', pass), err, btn, h('button', { class: 'link', type: 'button', onclick: () => settingsDialog() }, 'تنظیمات اتصال به سایت')));
}

async function enter() {
  if (!await syncGate()) return;
  try { S.cfg = await GET('staff/config'); } catch (e) { showLogin(e.message); return; }
  document.body.classList.add('in'); drawShell(); route(); onSynced(); refreshUpdate();
}

/* ---------- the program's own update: a dot by "settings" when a newer one is on offer, and the box in the settings window ---------- */
async function refreshUpdate() {
  const r = await bridge.update('');
  S.upd = r.status === 200 ? r.data : null;
  const dot = $('#updDot'); if (dot) dot.hidden = !(S.upd && (S.upd.state === 'available' || S.upd.state === 'ready'));
}
setInterval(refreshUpdate, 60000);   // a question to this program only (no network): the check itself runs on its own every few hours

function updateBox() {
  const line = h('div', { class: 'updline' }), fill = h('i'), bar = h('div', { class: 'updbar', hidden: true, role: 'progressbar' }, fill), btns = h('div', { class: 'row' }), box = h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'به‌روزرسانی برنامه'), line, bar, btns);
  const poll = async () => { const r = await bridge.update(''); draw(r.data); if (r.data && r.data.state === 'downloading' && box.isConnected) setTimeout(poll, 700); else refreshUpdate(); };
  const act = async (op, after) => { if (op === '-check') draw({ current: '', state: 'checking' }, true); if (op === '-download') draw({ current: '', state: 'downloading', progress: 0 }, true); const r = await bridge.update(op); if (r.status !== 200) toast(r.error || 'انجام نشد.', 'err'); draw(r.data); if (after) after(); };
  function draw(u, keep) {
    clear(btns);
    // moving while something runs: a bar that fills with the download, one that sweeps while the program checks or installs
    const run = u && ['checking', 'downloading', 'installing'].includes(u.state);
    bar.hidden = !run; bar.classList.toggle('sweep', !!run && u.state !== 'downloading');
    if (run && u.state === 'downloading') fill.style.width = Math.max(3, Math.round((u.progress || 0) * 100)) + '%';
    if (keep) { line.textContent = u.state === 'checking' ? 'در حال بررسی…' : 'در حال دریافت…'; return; }
    if (!u || u.supported === false) { line.textContent = 'به‌روزرسانی فقط در خود برنامه کار می‌کند.'; return; }
    const offer = u.version ? 'نسخهٔ ' + u.version + (u.size ? ' (' + (u.size / 1048576).toFixed(1) + ' مگابایت)' : '') : '';
    const says = { idle: 'هنوز بررسی نشده.', checking: 'در حال بررسی…', uptodate: 'برنامه به‌روز است.', available: offer + ' آمادهٔ دریافت است.', downloading: 'در حال دریافت… ' + Math.round((u.progress || 0) * 100) + '٪', ready: offer + ' دریافت شد و آمادهٔ نصب است.', installing: 'در حال نصب؛ برنامه خودش دوباره باز می‌شود…', failed: 'ناموفق: ' + (u.error || '') };
    line.textContent = 'نسخهٔ فعلی ' + u.current + ' — ' + (says[u.state] || '') + (u.notes && (u.state === 'available' || u.state === 'ready') ? '\n' + u.notes : '') + (u.checkedAt && u.state === 'uptodate' ? ' (آخرین بررسی ' + u.checkedAt + ')' : '');
    if (u.state === 'available') btns.append(h('button', { class: 'btn primary', type: 'button', onclick: () => act('-download', poll) }, 'دریافت'));
    else if (u.state === 'ready') btns.append(h('button', { class: 'btn primary', type: 'button', onclick: async () => { if (await ask('برنامه بسته می‌شود، نسخهٔ تازه جایش می‌نشیند و دوباره باز می‌شود. ادامه بدهم؟', 'نصب و اجرای دوباره')) act('-install'); } }, 'نصب و اجرای دوباره'));
    else if (!['checking', 'downloading', 'installing'].includes(u.state)) btns.append(h('button', { class: 'btn', type: 'button', onclick: () => act('-check', refreshUpdate) }, 'بررسی نسخهٔ تازه'));
  }
  bridge.update('').then(r => { draw(r.data); if (r.data && r.data.state === 'downloading') poll(); });
  return box;
}

// the menu in named groups, each with its own colour, which the pages under it carry too (a heading, a bar on their boxes): where one is can be seen at a glance
const NAV_GROUPS = [
  ['day', 'کار روزانه', ['#/', '#/tasks']],
  ['shop', 'کارگاه', ['#/builds', '#/jobs', '#/ships', '#/reports']],
  ['sales', 'فروش و حسابداری', ['#/customers', '#/invoices', '#/outbox', '#/payments', '#/cheques', '#/accounts', '#/acc', '#/ledger']],
  ['stock', 'انبار', ['#/stock', '#/purchases', '#/shortages']],
  ['manage', 'مدیریت', ['#/stats', '#/flows', '#/forms', '#/conflicts', '#/backup']],
];
/** The menu line a page belongs to ('#/task/5' is under '#/tasks'; '/accounts' is not under '#/acc'). */
function navOf(path) {
  const one = { '/customer': '#/customers', '/build': '#/builds', '/job': '#/jobs', '/product': '#/stock', '/purchase': '#/purchases', '/invoice': '#/invoices', '/task': '#/tasks', '/flow': '#/flows', '/form': '#/forms' };
  return one['/' + path.split('/')[1]] || '#' + path;
}
function drawNav() {
  const open = NAV.filter(n => n[2]()), used = new Set(NAV_GROUPS.flatMap(g => g[2]));
  const link = n => h('a', { href: n[0], 'data-r': n[0] }, icon(n[0].slice(2) || 'home'), h('span', {}, n[1]));
  return h('nav', {}, NAV_GROUPS.map(([key, label, refs]) => {
    const lines = refs.map(r => open.find(n => n[0] === r)).filter(Boolean).concat(key === 'manage' ? open.filter(n => !used.has(n[0])) : []);
    return lines.length ? h('div', { class: 'navsec', 'data-sec': key }, h('p', { class: 'navhead' }, icon('sec-' + key), label), lines.map(link)) : null;
  }));
}

function drawShell() {
  const app = clear($('#app'));
  const search = h('input', { type: 'search', id: 'gsearch', placeholder: 'جستجو یا اسکن (Ctrl+K): شمارهٔ سرویس، موبایل، نام، سریال…', autocomplete: 'off', onkeydown: e => { if (e.key === 'Enter') globalFind(e.target.value.trim()); } });
  const nav = drawNav();
  const quick = h('div', { class: 'quick' }, can('jobs', 2) ? h('a', { class: 'btn primary', href: '#/job/new' }, '+ پذیرش سرویس') : null, can('builds', 2) ? h('a', { class: 'btn primary', href: '#/build/new' }, '+ سیستم نو') : null, can('customers', 2) ? h('a', { class: 'btn', href: '#/customer/new' }, '+ مشتری') : null, hasTasks() ? h('a', { class: 'btn', href: '#/task/new' }, '+ کار') : null);
  const who = h('div', { class: 'who' }, h('strong', {}, S.me.name), h('small', {}, S.me.admin ? 'مدیر سایت' : S.me.roles.map(r => r.label).join(' + ')),
    h('div', { class: 'acts' }, h('button', { class: 'link', onclick: () => settingsDialog() }, 'تنظیمات', h('span', { id: 'updDot', class: 'upddot', hidden: true, title: 'نسخهٔ تازهٔ برنامه آماده است' })), h('button', { class: 'link', onclick: async () => { await bridge.logout(); S.me = null; showLogin(); } }, 'خروج')));
  app.append(h('aside', {}, h('div', { class: 'brand' }, h('span', { class: 'mark' }, 'M'), 'میز کار'), nav, who), h('div', { class: 'col' }, h('header', { class: 'top' }, liveFind(search), syncChip(), quick), h('main', { id: 'main' })));
  pluginBar();
}

/** The site plugin this program's pages are written for. An older one leaves figures out without a word (an account looks settled that is not), so every page says so until it is updated. */
const NEEDS_PLUGIN = '2.31.0';
function pluginBar() {
  const old = $('#pluginBar'); if (old) old.remove();
  const n = v => String(v || '0').split('.').reduce((s, x) => s * 1000 + (+x || 0), 0), has = S.cfg.plugin;   // told by the site from 2.31 on
  if (n(has) >= n(NEEDS_PLUGIN)) return;
  $('#main').before(h('div', { id: 'pluginBar', class: 'offbar bad', role: 'alert' }, 'افزونهٔ سایت (Mazesta Connect) قدیمی است' + (has ? ' (' + has + ')' : '') + ' و این برنامه نسخهٔ ' + NEEDS_PLUGIN + ' را لازم دارد. تا نصب آن، مبلغ‌ها و ماندهٔ حساب اشخاص ممکن است ناقص باشد؛ مثلاً پولی که به حساب کسی ریخته شده در حساب او دیده نمی‌شود.'));
}

// the top search: from 3 characters the nearest customers, systems and services show under it as one types; Enter still opens an exact number at once
function liveFind(input) {
  const res = h('div', { class: 'results', hidden: true }); let seq = 0, at = -1;
  const mark = i => { const o = [...res.querySelectorAll('button.opt')]; if (!o.length) return; at = Math.max(0, Math.min(o.length - 1, i)); o.forEach((x, k) => x.classList.toggle('on', k === at)); o[at].scrollIntoView({ block: 'nearest' }); };
  const go = href => { input.value = ''; res.hidden = true; location.hash = href; };
  input.addEventListener('input', soon(async () => {
    const qv = input.value.trim(), my = ++seq; at = -1; if (qv.length < minChars()) { res.hidden = true; return; }
    try {
      const r = await GET('staff/find' + qs({ q: qv })); if (my !== seq) return; clear(res);
      r.customers.forEach(c => res.append(h('button', { type: 'button', class: 'opt', onclick: () => go('#/customer/' + c.id) }, h('b', {}, c.name), ' ', h('span', { class: 'lat muted' }, c.mobile || ''))));
      r.jobs.forEach(j => res.append(h('button', { type: 'button', class: 'opt', onclick: () => go('#/job/' + j.id) }, 'سرویس ', h('b', { class: 'lat' }, numOf(j)), ' ', j.customer_name || '', ' ', h('span', { class: 'muted' }, j.device || ''))));
      r.builds.forEach(b => res.append(h('button', { type: 'button', class: 'opt', onclick: () => go('#/build/' + b.id) }, 'سیستم ', h('b', { class: 'lat' }, numOf(b)), ' ', b.customer_name || '', ' ', h('span', { class: 'muted' }, b.title || ''))));
      if (!res.children.length) res.append(h('div', { class: 'opt muted' }, 'چیزی پیدا نشد.'));
      res.hidden = false;
    } catch (e) { }
  }));
  input.addEventListener('blur', () => setTimeout(() => { res.hidden = true; }, 200));
  // the arrows pick from the list, Enter opens the picked one; with none picked Enter searches for exactly what is typed (globalFind)
  input.addEventListener('keydown', e => {
    if (e.key === 'Escape') { res.hidden = true; at = -1; }
    else if (!res.hidden && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) { e.preventDefault(); mark(at + (e.key === 'ArrowDown' ? 1 : -1)); }
    else if (e.key === 'Enter') { const o = !res.hidden && at >= 0 && res.querySelectorAll('button.opt')[at]; seq++; res.hidden = true; if (o) { e.stopImmediatePropagation(); o.click(); } }
  }, true);
  return h('div', { class: 'gfind' }, input, res);
}

async function globalFind(q) {
  if (q.length < 2) return;
  try {
    const r = await GET('staff/find' + qs({ q }));
    const exact = [...r.jobs.map(x => ['job', x]), ...r.builds.map(x => ['build', x])].filter(([, x]) => [x.service_no, x.number].some(n => n && n.toLowerCase() === q.toLowerCase()));
    if (exact.length === 1) { $('#gsearch').value = ''; location.hash = '#/' + exact[0][0] + '/' + exact[0][1].id; return; }
    if (!exact.length && r.customers.length === 1 && !r.jobs.length && !r.builds.length) { $('#gsearch').value = ''; location.hash = '#/customer/' + r.customers[0].id; return; }
    location.hash = '#/find' + qs({ q });
  } catch (e) { fail(e); }
}

function parseHash() { const raw = location.hash.replace(/^#/, '') || '/'; const i = raw.indexOf('?'); return { path: i < 0 ? raw : raw.slice(0, i), q: new URLSearchParams(i < 0 ? '' : raw.slice(i + 1)) }; }

const routes = [
  [/^\/$/, () => viewHome()], [/^\/find$/, (m, q) => viewFind(q)], [/^\/customers$/, (m, q) => viewCustomers(q)], [/^\/customer\/(new|\d+)$/, (m, q) => viewCustomer(m[1], q)],
  [/^\/stock$/, (m, q) => viewStock(q)], [/^\/product\/(new|\d+)$/, (m, q) => viewProduct(m[1], q)], [/^\/purchases$/, (m, q) => viewPurchases(q)], [/^\/purchase\/(new|\d+)$/, (m, q) => viewPurchase(m[1], q)],
  [/^\/builds$/, (m, q) => viewList('build', q)], [/^\/jobs$/, (m, q) => viewList('job', q)], [/^\/build\/(new|\d+)$/, (m, q) => viewBuild(m[1], q)], [/^\/job\/(new|\d+)$/, (m, q) => viewJob(m[1], q)], [/^\/reports$/, (m, q) => viewReports(q)], [/^\/stats$/, (m, q) => viewStats(q)],
];
// only the newest navigation draws: a hashchange already overtaken by another, or a page whose data came back after a later click, is dropped (else the page is drawn twice and loses the focus)
let routeSeq = 0;
async function route(ev) {
  if (!S.me) return;
  if (ev instanceof HashChangeEvent && ev.newURL !== location.href) return;
  const my = ++routeSeq, back = S.back, came = location.hash; S.back = false;
  const { path, q } = parseHash(); const main = $('#main'); if (!main) return;
  document.querySelectorAll('.backdrop, .cal').forEach(b => b.remove());   // a dialog of the page just left
  if (S.hash && main.firstChild) S.tops[S.hash] = main.scrollTop;   // where each page was left, for coming back to it
  const line = navOf(path);
  document.querySelectorAll('aside nav a').forEach(a => { a.classList.toggle('on', a.dataset.r === line); if (a.dataset.r === line) a.scrollIntoView({ block: 'nearest' }); });
  main.dataset.sec = (NAV_GROUPS.find(g => g[2].includes(line)) || ['day'])[0];
  const r = routes.find(x => x[0].test(path)), soft = S.soft && path === S.path; S.soft = false; S.path = path;
  if (S.lock && S.lock.path !== path) dropLock();
  // the page being left stays until the new one is ready: with the records on this PC that is a moment, and nothing blinks
  const slow = soft ? 0 : setTimeout(() => { if (my === routeSeq) clear(main).append(h('div', { class: 'loading', role: 'status' }, 'در حال بارگذاری…')); }, 150);
  try {
    const m = path.match(r ? r[0] : /^$/); const el = r ? await r[1](m, q) : h('p', {}, 'صفحه پیدا نشد.'), note = await waitingNote(path); clearTimeout(slow); if (my !== routeSeq) return; if (note) el.prepend(note);
    // a list's own search: only the rows change; the box being typed in stays (with what was typed meanwhile, the caret and the focus)
    const old = soft && $('.filters input[type=search]', main), nw = old && $('.filters input[type=search]', el);
    if (nw) { const f = document.activeElement === old, a = old.selectionStart, b = old.selectionEnd; nw.replaceWith(old); clear(main).append(el); if (f) { old.focus(); old.setSelectionRange(a, b); } }
    else {
      clear(main).append(el);
      // a page saved or opened again, or returned to with "back", stays where it was read; a new one opens at its top with the caret ready in its first box
      const again = came === S.hash; if (!soft) main.scrollTop = again || back ? S.tops[came] || 0 : 0;
      if (!soft && !again && !back && !main.contains(document.activeElement)) { const box = /\/new$/.test(path) ? $('form.panel input:not([type=hidden]):not([type=checkbox]):not([readonly]):not([disabled]), .cpick input', el) : $('.filters input[type=search]', el); if (box) box.focus({ preventScroll: true }); }
    }
    S.hash = came; S.dirty = false;
    if (S.after) { const f = S.after; S.after = null; f(); }
  }
  catch (e) { clearTimeout(slow); if (my !== routeSeq) return; S.hash = came; S.dirty = false; clear(main).append(h('div', { class: 'panel' }, h('p', { class: 'err' }, e.message), h('button', { class: 'btn', onclick: route }, 'دوباره'))); }
}
window.addEventListener('hashchange', route);
/** A part of a page only the site can answer: the page opens without it, and draw(answer) takes its place when it comes (an error is said there, not instead of the page). */
function later(answer, draw, quiet) {
  const box = h('div', { class: 'muted later', role: 'status' }, quiet ? '' : 'در حال گرفتن از سایت…');
  answer.then(draw).then(el => box.replaceWith(...[el].flat().filter(Boolean)), e => { box.className = 'err later'; box.textContent = e.message; });
  return box;
}

/* ---------- who has a record open, and its saved versions (the site's MZC_Rev) ---------- */
// The open record is held on the site while its page is shown (renewed every 45 s) and let go when another page opens; someone else's record is shown read-only.
function dropLock() { const l = S.lock; S.lock = null; if (!l) return; clearInterval(l.t); POST('staff/lock', { entity: l.entity, id: l.id, release: true }).catch(() => { }); }
function editLock(entity, id, el) {
  if (S.lock && (S.lock.entity !== entity || S.lock.id !== id)) dropLock();
  if (S.lock) clearInterval(S.lock.t);
  const note = h('p', { class: 'panel err', hidden: true }), l = S.lock = { entity, id, path: S.path };
  const take = async () => {
    try { const r = await POST('staff/lock', { entity, id }); if (r.stale && S.lock === l) { if (S.dirty) { if (!l.told) toast('این پرونده روی سایت تغییر کرده است؛ نوشته‌های شما دست نخورد و هنگام ذخیره بررسی می‌شود.', 'err'); l.told = true; return; } toast('این پرونده تازه روی سایت تغییر کرده بود؛ نسخهٔ تازه باز شد.'); route(); } }
    catch (e) {
      if (e.status !== 423) return;
      clearInterval(l.t); if (S.lock === l) S.lock = null;
      note.hidden = false; note.textContent = e.message + ' این صفحه فقط خواندنی است.';
      el.querySelectorAll('input, select, textarea, button.primary, form button').forEach(x => { if (!x.closest('.calls')) x.disabled = true; });   // what was said with the customer is written down whoever has the form open
    }
  };
  l.t = setInterval(take, 45000); take();
  return note;
}
window.addEventListener('beforeunload', dropLock);

const ACTS = { create: 'ثبت', update: 'ویرایش', status: 'وضعیت', restore: 'بازگشت', base: 'نسخهٔ اولیه', final: 'قطعی', void: 'ابطال', pick: 'انتخاب فیلد' };
function historyDialog(entity, id, area) {
  modal('تاریخچهٔ تغییرات', async (body, close) => {
    body.append(h('p', { class: 'muted' }, '…'));
    let r; try { r = await GET('staff/revisions' + qs({ entity, id })); } catch (e) { close(); return fail(e); }
    clear(body);
    if (!r.items.length) return body.append(h('p', { class: 'muted' }, 'هنوز نسخه‌ای ثبت نشده است.'));
    const names = [...new Set(r.items.flatMap(v => v.changes.map(c => c[0])))].sort((x, y) => x.localeCompare(y, 'fa')), only = select('only', Object.assign({ '': 'همهٔ فیلدها' }, Object.fromEntries(names.map(n => [n, n]))), ''); let tb;
    only.addEventListener('change', () => tb.querySelectorAll('tbody tr').forEach((tr, i) => { tr.hidden = !!only.value && !r.items[i].changes.some(c => c[0] === only.value); }));
    // newest by the time each was saved; a save made offline carries its own time. "current" is the version the record is in now; an older offline save that lost is kept here, never applied
    body.append(h('p', { class: 'muted' }, 'هر ثبت با زمان خودش اینجا می‌ماند، حتی اگر کس دیگری همزمان (یا آفلاین) همان پرونده را عوض کرده باشد. اگر دو نفر دو فیلد مختلف را عوض کنند هر دو می‌ماند. از «انتخاب فیلدها» می‌توانید متن کامل هر فیلد را در آن نسخه بخوانید و همان را برگردانید یا به متن فعلی اضافه کنید.'),
      names.length > 1 ? field('فقط تغییرات این فیلد', only) : null,
      tb = table(['زمان', 'کاربر', 'کار', 'تغییرات', ''], r.items.map(v => h('tr', { class: v.applied ? '' : 'muted' }, h('td', { class: 'lat' }, v.at), h('td', {}, v.who, ' ', v.offline ? pill('آفلاین') : null), h('td', {}, ACTS[v.action] || v.action, !v.applied ? [' ', pill('در فیلد مشترک، نوشتهٔ دیگری ماند', 'bad')] : null),
        h('td', {}, v.changes.length ? v.changes.map(c => h('div', {}, h('b', {}, c[0]), ': ', c[1], ' ← ', c[2])) : '—'),
        h('td', {}, v.current ? pill('نسخهٔ فعلی', 'ok') : can(area, 2) ? h('div', { class: 'row' }, h('button', { class: 'btn', onclick: () => { close(); pickDialog(v, entity, id, area); } }, 'انتخاب فیلدها'), h('button', { class: 'btn', onclick: async () => {
          if (!await ask('پرونده به این نسخه برگردد؟ حالت فعلی هم به‌عنوان یک نسخه می‌ماند.', 'برگردان')) return;
          try { await POST('staff/revisions/restore', { rev: v.id }); toast('به نسخهٔ انتخاب‌شده برگشت.'); close(); route(); } catch (e) { fail(e); }
        } }, 'کل این نسخه')) : null)))));
  }, true);
}

/** The table in which a person chooses, field by field, between what the record has and what another version has: leave it, take the other, or (free text) keep both, one after the other. */
function fieldChooser(fields, nowHead, otherHead) {
  const how = fields.map(f => select(f.key, Object.assign({ '': 'همان که الان هست', take: 'این جایگزین شود' }, f.text ? { after: 'هر دو: این بعد از متن فعلی', before: 'هر دو: این پیش از متن فعلی' } : {}), '', { 'aria-label': f.label }));
  return {
    el: table(['فیلد', nowHead, otherHead, 'کدام بماند'], fields.map((f, i) => h('tr', {}, h('td', {}, h('b', {}, f.label)), h('td', { class: 'long' }, f.now), h('td', { class: 'long other' }, f.theirs), h('td', {}, how[i])))),
    body() {   // null: nothing chosen
      const on = fields.map((f, i) => [f.key, how[i].value]).filter(x => x[1]); if (!on.length) { toast('دست‌کم برای یک فیلد انتخاب کنید.', 'err'); return null; }
      return { fields: on.map(x => x[0]), join: Object.fromEntries(on.filter(x => x[1] !== 'take')) };
    },
  };
}

async function pickDialog(v, entity, id, area) {
  let c; try { c = await GET('staff/revisions/compare' + qs({ rev: v.id })); } catch (e) { return fail(e); }
  modal('نسخهٔ ' + v.who + ' (' + v.at + ') در برابر حالت فعلی', (b, close) => {
    const back = h('button', { class: 'btn', onclick: () => { close(); historyDialog(entity, id, area); } }, 'بازگشت به تاریخچه');
    if (!c.fields.length) return b.append(h('p', { class: 'muted' }, 'تفاوتی بین این نسخه و حالت فعلی نیست.'), h('div', { class: 'row end' }, back));
    const ch = fieldChooser(c.fields, 'الان در پرونده', 'در آن نسخه');
    b.append(ch.el, h('div', { class: 'row end' }, back, h('button', { class: 'btn primary', onclick: async () => {
      const p = ch.body(); if (!p) return;
      try { await POST('staff/revisions/pick', { rev: v.id, ...p }); toast('فیلدهای انتخاب‌شده در پرونده نشست.'); close(); route(); } catch (e) { fail(e); }
    } }, 'ثبت انتخاب‌ها')));
  }, true);
}

/* ---------- small shared pieces ---------- */
// several customers or products entered in a row: saved, and an empty form is ready again with the caret in it
const nextBtn = () => h('button', { class: 'btn', name: 'again', value: '1' }, 'ذخیره و بعدی'), again = e => { const y = !!(e.submitter && e.submitter.name === 'again'); if (y) S.hash = ''; return y; };
// a record saved without the site: a number of this PC's until the site gives it one (OfflineQueue)
const isTemp = id => +id >= 8e15, WAITS = 'در صف ارسال', waits = x => x.refused ? h('span', { class: 'pill bad', title: 'سایت این مورد را نپذیرفت؛ دلیلش در نوار بالای برنامه است.' }, 'ثبت نشد') : x.pending ? h('span', { class: 'pill warn', title: 'هنوز به سایت نرسیده؛ با وصل شدن خودکار فرستاده می‌شود.' }, WAITS) : null;
const numOf = x => x.number || x.service_no || (x.pending ? WAITS : '');
async function waitingNote(path) {
  const m = /\/(\d{16})$/.exec(path); if (!m || !isTemp(m[1])) return null;
  const r = await bridge.waiting(m[1]); if (r.status !== 200 || !r.data || !r.data.id) return null;   // booked meanwhile: the page is the site's record
  return h('div', { class: 'panel row waitnote' + (r.data.error ? ' err' : ''), role: 'status' }, h('span', {}, r.data.error ? 'سایت این پرونده را نپذیرفت: ' + r.data.error + ' — اصلاح و دوباره ذخیره کنید.' : 'این پرونده هنوز به سایت نرسیده است؛ با وصل شدن خودکار فرستاده می‌شود و شماره می‌گیرد. می‌توانید ویرایشش کنید.'),
    h('button', { type: 'button', class: 'btn sm', onclick: async () => { if (!await ask('این پرونده فقط روی همین کامپیوتر است و هنوز به سایت نرسیده. از صف حذف شود؟', 'حذف')) return; await bridge.discard(r.data.id); S.dirty = false; history.back(); } }, 'حذف از صف'));
}
const pill = (t, kind) => h('span', { class: 'pill ' + (kind || '') }, t);
const statusKind = s => ({ delivered: 'ok', tested: 'ok', ready: 'ok', cancelled: 'bad' }[s] || '');
const title = (t, ...actions) => h('div', { class: 'title' }, h('h2', {}, t), h('div', { class: 'row' }, actions));
function pager(total, per, page, hrefOf) {
  const n = Math.ceil(total / per); if (n < 2) return null;
  return h('div', { class: 'pager' }, page > 1 ? h('a', { href: hrefOf(page - 1) }, '‹ قبلی') : null, h('span', {}, `صفحهٔ ${page} از ${n} (${total} مورد)`), page < n ? h('a', { href: hrefOf(page + 1) }, 'بعدی ›') : null);
}
const table = (heads, rows, empty) => h('div', { class: 'tablewrap' }, h('table', {}, h('thead', {}, h('tr', {}, heads.map(x => h('th', {}, x)))), h('tbody', {}, rows.length ? rows : h('tr', {}, h('td', { class: 'empty', colspan: heads.length }, empty || 'موردی نیست.')))));
const clickRow = (href, cells) => h('tr', { class: 'click', tabindex: 0, onclick: () => { location.hash = href; }, onkeydown: e => { if (e.key === 'Enter') location.hash = href; } }, cells.map(c => h('td', {}, c)));
const filterBar = (q, base, statuses, placeholder) => {
  const box = h('input', { type: 'search', value: q.get('q') || '', placeholder, onkeydown: e => { if (e.key === 'Enter') { S.soft = true; go({ q: e.target.value, page: 1 }); } },
    // a box already left (a row opened while the timer ran) must not pull the page back to the list
    oninput: soon(e => { const v = e.target.value.trim(); if (box.isConnected && (v.length >= minChars() || !v) && v !== (parseHash().q.get('q') || '')) { S.soft = true; go({ q: v, page: 1 }); } }) });
  const go = o => { const p = new URLSearchParams(q); for (const [k, v] of Object.entries(o)) { if (v === '' || v == null) p.delete(k); else p.set(k, v); } location.hash = base + (p.toString() ? '?' + p : ''); };
  return h('div', { class: 'filters' }, box, statuses ? h('div', { class: 'chips' }, h('button', { class: 'chip' + (q.get('status') ? '' : ' on'), onclick: () => go({ status: '', page: 1 }) }, 'همه'),
    Object.entries(statuses).map(([k, t]) => h('button', { class: 'chip' + (q.get('status') === k ? ' on' : ''), onclick: () => go({ status: k, page: 1 }) }, t))) : null);
};

/* ---------- home ---------- */
async function viewHome() {
  const out = h('div', {}, title('سلام ' + S.me.name));
  const counts = GET('staff/counts');   // every card's number in one request, not one per status
  const cards = (label, kind, statuses) => {
    const row = h('div', { class: 'cards' });
    Object.entries(statuses).forEach(([k, t]) => {
      const n = h('b', {}, '…'); row.append(h('a', { class: 'card', href: `#/${kind}s?status=${k}` }, n, h('span', {}, t)));
      counts.then(r => { const v = (r[kind + 's'] || {})[k]; n.textContent = v == null ? '—' : v; }, () => { n.textContent = '—'; });
    });
    return h('section', { class: 'panel' }, h('h3', {}, label), row);
  };
  out.append(myTasksPanel(), followupsPanel());   // tasks.js, followup.js
  if (can('builds')) out.append(cards('سیستم‌های نو در جریان', 'build', S.cfg.buildStatuses));
  if (can('jobs')) out.append(cards('سرویس‌ها', 'job', S.cfg.jobStatuses));
  if (can('accounting') || can('payments')) out.append(outboxPanel());   // acc.js: final invoices waiting to be sent
  if (can('accounting')) out.append(duePanel());   // acc.js: cheques near their due date
  out.append(shortPanel());   // extra.js: parts waiting for an answer (the buyers' note) and the menu badge
  if (!can('builds') && !can('jobs') && !can('accounting')) out.append(h('p', { class: 'muted' }, 'برای کار از منوی کنار استفاده کنید.'));
  return out;
}

/* ---------- find, lists ---------- */
async function viewFind(q) {
  const r = await GET('staff/find' + qs({ q: q.get('q') || '' })); const out = h('div', {}, title(`نتیجهٔ «${q.get('q')}»`));
  if (r.customers.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'مشتریان'), table(['نام', 'موبایل'], r.customers.map(c => clickRow('#/customer/' + c.id, [c.name, h('span', { class: 'lat' }, (c.mobiles || [c.mobile]).join(' · '))])))));
  if (r.builds.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'سیستم‌های نو'), buildsTable(r.builds)));
  if (r.jobs.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'سرویس‌ها'), jobsTable(r.jobs)));
  const sq = q.get('q') || '', none = () => h('p', { class: 'muted' }, 'چیزی پیدا نشد.'), found = r.customers.length || r.builds.length || r.jobs.length;
  const traced = tr => { const trace = [...tr.bought.map(x => clickRow('#/purchase/' + x.purchase_id, ['خرید', h('span', { class: 'lat' }, x.serial), x.product_name, (x.vendor_name || '') + ' — ' + (x.invoice_no || '')])),
    ...tr.builds.map(x => clickRow('#/build/' + x.id, ['سیستم نو', h('span', { class: 'lat' }, x.serial), x.model, x.customer_name + ' — ' + (x.invoice_no || x.service_no || '')])),
    ...tr.jobs.map(x => clickRow('#/job/' + x.id, [x.kind === 'in' ? 'قطعهٔ مشتری' : 'سرویس', h('span', { class: 'lat' }, x.serial), x.part, x.customer_name + ' — ' + x.service_no])),
    ...tr.ships.map(x => h('tr', {}, h('td', {}, 'گارانتی'), h('td', {}, h('span', { class: 'lat' }, x.serial)), h('td', {}, x.part_name), h('td', {}, x.vendor_name || '')))];
    return trace.length ? h('section', { class: 'panel' }, h('h3', {}, 'ردیابی سریال'), table(['کجا', 'سریال', 'قطعه', 'پرونده'], trace)) : found ? null : none(); };
  if (sq.length >= 3) out.append(later(GET('staff/serial' + qs({ q: sq })), traced)); else if (!found) out.append(none());
  return out;
}
const buildsTable = rows => table(['فاکتور', 'مشتری', 'سیستم', 'وضعیت', 'تاریخ'], rows.map(b => clickRow('#/build/' + b.id, [h('b', { class: 'lat' }, b.number || (b.pending ? '—' : '')), b.customer_name || '', b.title, [pill(b.statusText, statusKind(b.status)), waits(b)], h('span', { class: 'lat' }, b.sold_at_j)])));
const jobsTable = rows => table(['شماره', 'مشتری', 'دستگاه', 'وضعیت', 'پذیرش', 'مبلغ'], rows.map(j => clickRow('#/job/' + j.id, [h('b', { class: 'lat' }, j.service_no || (j.pending ? '—' : '')), j.customer_name || '', j.device, [pill(j.statusText, statusKind(j.status)), waits(j)], h('span', { class: 'lat' }, j.received_at_j), j.total != null ? money(j.total) : ''])));

async function viewList(kind, q) {
  const page = Math.max(1, +q.get('page') || 1), isJob = kind === 'job', base = isJob ? '#/jobs' : '#/builds';
  const r = await GET(`staff/${kind}s` + qs({ q: q.get('q'), status: q.get('status'), page }));
  const hrefOf = p => { const x = new URLSearchParams(q); x.set('page', p); return base + '?' + x; };
  return h('div', {}, title(isJob ? 'سرویس‌ها' : 'سیستم‌های نو', can(isJob ? 'jobs' : 'builds', 2) ? h('a', { class: 'btn primary', href: isJob ? '#/job/new' : '#/build/new' }, isJob ? '+ پذیرش سرویس' : '+ سیستم نو') : null),
    filterBar(q, base, isJob ? S.cfg.jobStatuses : S.cfg.buildStatuses, 'جستجو…'), isJob ? jobsTable(r.items) : buildsTable(r.items), pager(r.total, r.per, page, hrefOf));
}

async function viewCustomers(q) {
  const page = Math.max(1, +q.get('page') || 1), role = q.get('role') || '', r = await GET('staff/customers' + qs({ q: q.get('q'), role, page }));
  const roleChips = h('div', { class: 'chips' }, h('button', { class: 'chip' + (role ? '' : ' on'), onclick: () => { location.hash = '#/customers' + qs({ q: q.get('q') }); } }, 'همه'), Object.entries(PARTY_ROLES).map(([k, t]) => h('button', { class: 'chip' + (role === k ? ' on' : ''), onclick: () => { location.hash = '#/customers' + qs({ q: q.get('q'), role: k }); } }, t.split(' (')[0])));
  const hrefOf = p => { const x = new URLSearchParams(q); x.set('page', p); return '#/customers?' + x; };
  return h('div', {}, title('مشتری‌ها', can('customers', 2) ? h('a', { class: 'btn primary', href: '#/customer/new' }, '+ مشتری تازه') : null), h('div', { class: 'row' }, filterBar(q, '#/customers', null, 'نام، موبایل، کد ملی…'), roleChips),
    table(['نام', 'موبایل', 'گروه', 'فهرست‌ها', 'سیستم', 'سرویس'], r.items.map(c => clickRow('#/customer/' + c.id, [[c.name, ' ', waits(c)], h('span', { class: 'lat' }, c.mobile), c.groupText, (c.roles || []).filter(k => k !== 'customer').map(k => pill(PARTY_ROLES[k].split(' (')[0])), c.builds, c.jobs]))), pager(r.total, r.per, page, hrefOf));
}

/* ---------- customer ---------- */
/** The lists a customer may be in: one record serves as customer, seller, warranty company and a person the shop names as holder of an account money may be paid into. */
const PARTY_ROLES = { customer: 'مشتری', seller: 'فروشنده', warranty: 'گارانتی و تعمیرگاه', payee: 'دریافت پول به جای ما (صاحب حساب)' };
async function viewCustomer(id, q) {
  const isNew = id === 'new'; let c = { name: '', mobile: '', group: 'customer' }, builds = [], jobs = [];
  if (!isNew) { const r = await GET('staff/customers/' + id); c = r.customer; builds = r.builds; jobs = r.jobs; }
  const ro = !can('customers', 2), f = {};
  const mk = (k, label, o) => (f[k] = text(k, c[k], Object.assign({ readOnly: ro }, o)));
  const mobs = rowsEditor([{ k: 'number', label: 'شمارهٔ موبایل', ltr: true }], (c.mobiles && c.mobiles.length ? c.mobiles : [c.mobile || '']).map(number => ({ number })), { readOnly: ro });
  const roleBoxes = Object.entries(PARTY_ROLES).map(([k, t]) => check('role_' + k, (c.roles || ['customer']).includes(k), t)); roleBoxes.forEach(x => { $('input', x).disabled = ro; });
  const accs = rowsEditor([{ k: 'bank', label: 'بانک' }, { k: 'no', label: 'شمارهٔ حساب، کارت یا شبا', ltr: true }, { k: 'holder', label: 'به نام' }, { k: 'note', label: 'توضیح' }], c.accounts || [], { readOnly: ro });
  f.group = select('group', S.cfg.groups, c.group || 'customer', { disabled: ro }); f.address = area('address', c.address, { readOnly: ro }); f.notes = area('notes', c.notes, { readOnly: ro });
  const form = h('form', { class: 'panel grid', onsubmit: async e => {
    e.preventDefault();
    const body = { id: isNew ? 0 : c.id, updated: c.updated, mobiles: mobs.get().map(r => digits(r.number).trim()).filter(Boolean), roles: Object.keys(PARTY_ROLES).filter((k, i) => $('input', roleBoxes[i]).checked), accounts: accs.get().filter(r => r.no.trim()).map(r => Object.assign(r, { no: digits(r.no).trim() })) }; if (!body.roles.length) body.roles = ['customer']; for (const k of ['name', 'phone', 'national_id', 'email', 'address', 'notes', 'group']) body[k] = f[k].value;
    try { const s = await POST('staff/customers', body); if (!s.queued) toast('ذخیره شد.'); if (again(e)) return route(); location.hash = s.id ? '#/customer/' + s.id : '#/customers'; if (!isNew) route(); } catch (err) { fail(err); }
  } },
    field('نام', mk('name', '', { required: true })), h('div', { class: 'field' }, h('span', {}, 'موبایل‌ها'), mobs.el, h('small', {}, 'اولی شمارهٔ اصلی و پیامک است؛ مشتری با هر کدام وارد صفحه‌اش می‌شود')), field('تلفن', mk('phone', '', { dir: 'ltr' })), field('کد ملی', mk('national_id', '', { dir: 'ltr' })),
    field('ایمیل', mk('email', '', { dir: 'ltr' })), field('گروه', f.group), h('div', { class: 'field wide' }, h('span', {}, 'در کدام فهرست‌ها بیاید'), h('div', { class: 'ticks' }, roleBoxes), h('small', {}, 'فروشنده و گارانتی در فاکتور خرید و ارسال به گارانتی پیشنهاد می‌شود؛ «صاحب حساب» در «به حساب چه کسی ریخت» دریافت‌ها. هر مشتری چند فهرست را با هم می‌تواند داشته باشد.')),
    h('div', { class: 'field wide' }, h('span', {}, 'حساب‌های بانکی (برای وقتی پول به حساب این شخص می‌ریزد)'), accs.el), field('آدرس', f.address, '', 'wide'), field('یادداشت', f.notes, '', 'wide'),
    ro ? null : h('div', { class: 'row wide' }, h('button', { class: 'btn primary' }, 'ذخیره'), isNew ? nextBtn() : null));
  const acc = !isNew && (can('accounting') || can('payments')) ? accountSection(c) : null;   // acc.js: debts, invoices, deposits, the running balance
  const out = h('div', {}, title(isNew ? 'مشتری تازه' : c.name, acc && later(acc, a => a.pill, true),
    !isNew && can('jobs', 2) ? h('a', { class: 'btn', href: '#/job/new?cid=' + c.id }, '+ سرویس') : null, !isNew && can('builds', 2) ? h('a', { class: 'btn', href: '#/build/new?cid=' + c.id }, '+ سیستم نو') : null,
    !isNew ? h('button', { type: 'button', class: 'btn', onclick: () => historyDialog('customer', c.id, 'customers') }, 'تاریخچه') : null), form);
  if (acc) out.append(later(acc, a => a.debts));
  if (builds.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'سیستم‌های نو'), buildsTable(builds)));
  if (jobs.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'سرویس‌ها'), jobsTable(jobs)));
  if (acc) out.append(later(acc, a => a.history, true));
  return out;
}

/* ---------- live search under a field ---------- */
/** From 3 characters the closest matches drop down right under the input as one types (arrows and Enter pick, Esc closes); nothing else on the page is redrawn.
 *  load(q) resolves to [label, onPick] pairs. The box is fixed to the window so a table's or a dialog's scrolling never cuts it off. */
function suggest(inp, load, empty) {
  const box = h('div', { class: 'results dd', hidden: true }); let seq = 0, opts = [], at = -1;
  const place = () => { const r = inp.getBoundingClientRect(); Object.assign(box.style, { top: r.bottom + 2 + 'px', right: document.documentElement.clientWidth - r.right + 'px', minWidth: Math.max(r.width, 300) + 'px' }); };
  const hide = () => { box.hidden = true; window.removeEventListener('scroll', place, true); };
  const mark = i => { at = i; opts.forEach((o, k) => o.classList.toggle('on', k === i)); if (opts[i]) opts[i].scrollIntoView({ block: 'nearest' }); };
  inp.addEventListener('input', soon(async () => {
    const q = digits(inp.value).trim(), my = ++seq; if (q.length < minChars()) return hide();
    let items; try { items = await load(q); } catch (e) { return; }
    if (my !== seq || document.activeElement !== inp) return;
    clear(box); at = -1; opts = items.map(([label, pick]) => h('button', { type: 'button', class: 'opt', tabindex: -1, onmousedown: e => e.preventDefault(), onclick: () => { hide(); pick(); } }, label));
    box.append(...opts); if (!opts.length && empty) box.append(h('div', { class: 'opt muted' }, empty));
    if (!box.children.length) return hide();
    place(); box.hidden = false; window.addEventListener('scroll', place, true);
  }));
  inp.addEventListener('keydown', e => {
    if (box.hidden) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); mark(Math.max(0, Math.min(opts.length - 1, at + (e.key === 'ArrowDown' ? 1 : -1)))); }
    else if (e.key === 'Enter' && opts.length) { e.preventDefault(); e.stopPropagation(); opts[Math.max(0, at)].click(); }
    else if (e.key === 'Escape') { e.stopPropagation(); hide(); }
  });
  inp.addEventListener('blur', () => setTimeout(hide, 150));
  return h('span', { class: 'ddw' }, inp, box);
}
const productLabel = p => [h('b', {}, p.name), ' ', stockPill(p.stock), ' ', h('span', { class: 'lat muted' }, p.sell_price != null ? money(p.sell_price) : 'بی‌قیمت')];

/* ---------- the customer chooser of a build / job form ---------- */
/** Name, mobile and a second mobile in one place: typing in the name or a number lists the closest registered customers (any of their numbers matches), and picking one
 *  chooses them; with none picked the form makes a new customer from what was typed. Without the right to see customers the site matches the mobile itself. */
function customerPicker(cur, locked, onpick) {
  let sel = cur || null; const chose = c => { sel = c; draw(); if (onpick) onpick(c); };
  const box = h('div', { class: 'cpick' }), look = can('customers');
  const name = text('c_name', '', { placeholder: 'نام یا موبایل را بنویسید…' }), mobile = text('c_mobile', '', { dir: 'ltr', placeholder: '09121234567' }), mobile2 = text('c_mobile2', '', { dir: 'ltr' });
  const load = async v => look ? (await GET('staff/customers' + qs({ q: v, per: 8 }))).items.map(c => [[h('b', {}, c.name), ' ', h('span', { class: 'lat muted' }, (c.mobiles || [c.mobile, c.mobile2]).concat(c.phone ? [c.phone] : []).filter(Boolean).join(' · '))], () => chose(c)]) : [];
  const none = look ? 'مشتری با این مشخصات ثبت نشده؛ با ذخیره، مشتری تازه ساخته می‌شود.' : null, nameBox = suggest(name, load, none), mobileBox = suggest(mobile, load, none);
  const draw = () => {
    clear(box);
    if (sel) { box.append(h('div', { class: 'chosen' }, h('b', {}, sel.name), ' ', h('span', { class: 'lat muted' }, (sel.mobiles || [sel.mobile, sel.mobile2]).filter(Boolean).join(' · ')), ' ', h('a', { href: '#/customer/' + sel.id }, 'پرونده'), locked ? null : h('button', { type: 'button', class: 'link', onclick: () => { chose(null); setTimeout(() => name.focus(), 0); } }, 'تغییر'))); return; }
    box.append(h('div', { class: 'three' }, field('نام مشتری', nameBox), field('موبایل', mobileBox), field('موبایل دوم (اختیاری)', mobile2)));
  };
  draw();
  return { el: box, body: () => sel ? { customer_id: sel.id } : { c_mobile: digits(mobile.value), c_mobile2: digits(mobile2.value), c_name: name.value }, error: () => !sel && !digits(mobile.value).trim() ? 'مشتری را از فهرست انتخاب کنید یا موبایلش را بنویسید.' : '' };
}

/** The programs the customer asked for: rows picked from the shop's list as one types (or any other name), an "installed" mark, and the request in words. */
function softEditor(rec, ro) {
  const dl = h('datalist', { id: 'softlist' }, (S.cfg.software || []).map(n => h('option', { value: n })));
  const rows = rowsEditor([{ k: 'name', label: 'نرم‌افزار (از فهرست یا نام تازه)', list: 'softlist' }, { k: 'done', label: 'نصب و اجرا شد', type: 'check' }], rec.software || [], { readOnly: ro });
  const note = area('software_note', rec.software_note, { readOnly: ro, rows: 2, placeholder: 'درخواست‌های نرم‌افزاری (نسخه، زبان، تنظیمات …)' });
  const el = h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'نرم‌افزارهای درخواستی', rec.software_by_customer ? h('span', { class: 'pill ok' }, ' مشتری خودش پر کرده') : null), rows.el, note, dl);
  return { el, body: () => ({ software: rows.get().filter(r => r.name.trim()).map(r => ({ name: r.name.trim(), done: r.done })), software_note: note.value }) };
}

/** The tick lists of a record: what came in with it (a service; no recvTitle for a new computer) and the checks before it leaves; the boxes are the chosen device type's and change with it. */
function checksEditor(rec, dtype, ro, recvTitle) {
  const c = rec.checks || { recv: [], check: [], note: '' }, on = { recv: new Set(c.recv), check: new Set(c.check) }, lists = S.cfg.checklists || { recv: {}, check: {} };
  const boxes = { recv: h('div', { class: 'ticks' }), check: h('div', { class: 'ticks' }) }, note = area('checks_note', c.note, { readOnly: ro, rows: 2, placeholder: 'توضیحات لوازم دریافتی' });
  const wrap = { recv: h('div', { class: 'wide' }, h('label', { class: 'lbl' }, recvTitle), boxes.recv, note), check: h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'چک کلی'), boxes.check) };
  const draw = () => ['recv', 'check'].forEach(l => {
    const items = Object.entries(lists[l][dtype.value] || {}); clear(boxes[l]); wrap[l].hidden = (l === 'check' && !items.length) || (l === 'recv' && !recvTitle);
    items.forEach(([k, label]) => boxes[l].append(h('label', { class: 'tick' }, h('input', { type: 'checkbox', checked: on[l].has(k), disabled: ro, onchange: e => e.target.checked ? on[l].add(k) : on[l].delete(k) }), label)));
  });
  dtype.addEventListener('change', draw); draw();
  return { el: [wrap.recv, wrap.check], body: () => ({ checks: { recv: [...on.recv], check: [...on.check], note: note.value } }) };
}

/* ---------- editable row lists (parts, payments) ---------- */
function rowsEditor(cols, rows, o) {
  o = o || {}; const body = h('tbody'), ro = !!o.readOnly, picks = cols.some(c => c.type === 'product');
  const add = r => {
    const tr = h('tr', { 'data-pid': r && r.product_id ? r.product_id : '' });
    cols.forEach(c => {
      const v = r ? r[c.k] : (c.def == null ? '' : c.def);
      const inp = c.type === 'product' ? productInput(c, v, tr, ro) : c.type === 'select' ? select(c.k, c.opts, v || c.def, { disabled: ro }) : c.type === 'check' ? h('input', { type: 'checkbox', name: c.k, checked: !!v, disabled: ro }) : c.type === 'date' ? h('input', { type: 'date', name: c.k, value: v || '', readOnly: ro, 'aria-label': c.label }) :
        h('input', { type: 'text', inputmode: c.type === 'num' ? 'numeric' : null, name: c.k, value: v == null ? '' : v, dir: c.ltr || c.type === 'num' ? 'ltr' : null, list: c.list, autocomplete: c.list ? 'off' : null, readOnly: ro || c.readOnly, 'aria-label': c.label });
      if (c.money && !ro) { inp.value = grouped(inp.value); inp.addEventListener('input', () => groupDigits(inp)); }   // prices read by threes
      tr.append(h('td', { class: c.type === 'check' ? 'c' : '' }, inp));
    });
    if (!ro) tr.append(h('td', { class: 'c' }, h('button', { type: 'button', class: 'x', 'aria-label': 'حذف ردیف', onclick: () => { tr.remove(); o.onchange && o.onchange(); } }, '×')));
    if (o.onchange) tr.addEventListener('input', o.onchange); body.append(tr);
  };
  (rows || []).forEach(add);
  const el = h('div', { class: 'tablewrap rows' }, h('table', {}, h('thead', {}, h('tr', {}, cols.map(c => h('th', {}, c.label)), ro ? null : h('th', {}))), body), ro ? null : h('button', { type: 'button', class: 'btn sm', onclick: () => add(null) }, '+ ردیف'));
  const get = () => [...body.children].map(tr => { const r = {}; cols.forEach((c, i) => { const i2 = tr.children[i].querySelector('input,select,textarea'); r[c.k] = c.type === 'check' ? i2.checked : i2.value; }); if (picks) r.product_id = +tr.dataset.pid || null; return r; });
  return { el, get, add };
}

/** The name box of a part row that picks from the stock: the site's products drop down under it as one types, with their stock and price; the chosen one's id rides on the row,
 *  and the row's empty fields named in c.fill (row field: product field) are filled from it (c.always: even when not empty). Typing on leaves the row free (no stock link). */
function productInput(c, v, tr, ro) {
  const inp = h('input', { type: 'text', name: c.k, value: v == null ? '' : v, readOnly: ro, 'aria-label': c.label, placeholder: 'از انبار…', autocomplete: 'off', oninput: () => { tr.dataset.pid = ''; } });
  const pick = p => {
    inp.value = p.name; tr.dataset.pid = p.id;
    const put = (map, always) => Object.entries(map || {}).forEach(([k, pk]) => { const el = tr.querySelector(`[name="${k}"]`); if (el && p[pk] != null && (always || !el.value)) el.value = p[pk]; });
    put(c.always, true); put(c.fill, false); tr.dispatchEvent(new Event('input', { bubbles: true }));
  };
  return ro ? inp : suggest(inp, async q => (await GET('staff/products' + qs({ q, per: 15 }))).items.map(p => [productLabel(p), () => pick(p)]));
}

const mediaBox = (links, ro) => area('media', (links || []).join('\n'), { readOnly: ro, dir: 'ltr', rows: 2, placeholder: 'https://t.me/…  (هر لینک در یک خط)' });
const mediaOf = el => el.value.split(/\s+/).filter(Boolean);
const mediaLinks = links => (links || []).length ? h('div', { class: 'row' }, links.map((u, i) => h('a', { href: u, target: '_blank', rel: 'noopener' }, 'لینک ' + (i + 1)))) : null;
const priceNum = r => { for (const k of ['sell_price', 'buy_price', 'unit_price', 'unit_cost', 'qty', 'warranty_months']) if (k in r) r[k] = digits(r[k]).replace(/[^\d]/g, ''); return r; };

/* ---------- build (a new computer) ---------- */
async function viewBuild(id, q) {
  const isNew = id === 'new'; let b = { invoice_no: '', sold_at: today(), status: 'queue', device_type: 'system', notes: '', parts: [], report_id: '', software: [], software_note: '' }, cust = null;
  if (!isNew) { b = await GET('staff/builds/' + id); cust = { id: b.customer_id, name: b.customer_name, mobile: b.customer_mobile }; }
  else if (q.get('cid')) { const r = await GET('staff/customers/' + q.get('cid')); cust = r.customer; }
  const ro = !can('builds', 2), picker = customerPicker(cust, !isNew), soft = softEditor(b, ro);
  const f = { invoice: text('invoice_no', b.invoice_no, { readOnly: ro, dir: 'ltr', required: isNew }), sold: h('input', { type: 'date', name: 'sold_at', value: b.sold_at, readOnly: ro }),
    status: select('status', S.cfg.buildStatuses, b.status, { disabled: ro && !(can('tests', 2) && can('builds')) }), notes: area('notes', b.notes, { readOnly: ro }), dtype: select('device_type', S.cfg.deviceTypes || {}, b.device_type || 'system', { disabled: ro }) };
  const checks = checksEditor(b, f.dtype, ro);
  const cat = Object.assign({}, S.cfg.categories);
  const parts = rowsEditor([{ k: 'category', label: 'نوع', type: 'select', opts: cat, def: 'other' }, { k: 'model', label: 'مدل (از انبار)', type: 'product', always: { category: 'category' }, fill: { warranty_months: 'warranty_months' } },
    { k: 'serial', label: 'سریال', ltr: true }, { k: 'warranty_months', label: 'گارانتی (ماه)', type: 'num' }, { k: 'vendor', label: 'تأمین‌کننده / گارانتی' }, { k: 'has_box', label: 'جعبه', type: 'check' }, { k: 'qc', label: 'تست شد', type: 'check' }], b.parts, { readOnly: ro });   // no prices: the accounting's invoice holds them
  let force = false;
  const save = async e => {
    e.preventDefault(); const bad = picker.error(); if (bad) return toast(bad, 'err');
    const body = Object.assign({ id: isNew ? 0 : b.id, updated: b.updated, invoice_no: digits(f.invoice.value), sold_at: f.sold.value, status: f.status.value, notes: f.notes.value, force }, picker.body(), ro ? {} : Object.assign({ device_type: f.dtype.value }, soft.body(), checks.body()));
    if (isNew || can('builds', 2)) body.parts = parts.get().map(priceNum);
    try {
      const r = await POST('staff/builds', body); if (!r.queued) toast(isNew ? 'ثبت شد: فاکتور ' + r.number : 'ذخیره شد.'); (r.warnings || []).forEach(w => toast(w, 'err'));
      if (isNew) location.hash = r.id ? '#/build/' + r.id : '#/builds'; else route();
    } catch (err) {
      if (err.status === 409 && err.data && err.data.duplicate) { if (await ask(err.message + ' با همین شماره ثبت شود؟', 'ثبت کن')) { force = true; save(e); } } else if (err.status === 409) { toast(err.message, 'err'); if (await ask('رکورد را دوباره بارگذاری کنم؟ (تغییرات این صفحه از بین می‌رود)', 'بارگذاری')) route(); } else fail(err);
    }
  };
  const actions = isNew ? null : h('div', { class: 'row' }, h('button', { type: 'button', class: 'btn', onclick: () => historyDialog('build', b.id, 'builds') }, 'تاریخچه'), h('button', { type: 'button', class: 'btn', onclick: () => printLabel('build', b.id) }, 'چاپ برچسب'), h('button', { type: 'button', class: 'btn', onclick: () => sendReceipt('build', b.id) }, 'پیامک رسید'),
    h('button', { type: 'button', class: 'btn', onclick: () => printBuildSheet(b) }, 'برگهٔ اسمبل'),
    can('tests') ? h('button', { type: 'button', class: 'btn', onclick: () => reportDialog('build', b) }, b.report_id ? 'گزارش تست ✓' : 'گزارش تست') : null,
    can('accounting', 2) ? h('button', { type: 'button', class: 'btn', onclick: async () => { try { const v = await POST('staff/invoices/from-build', { build_id: b.id }); location.hash = '#/invoice/' + v.id; } catch (e) { fail(e); } } }, 'فاکتور فروش') : null);
  const page = h('div', {}, title(isNew ? 'سیستم نو' : `سیستم ${numOf(b)}`, actions),
    h('form', { class: 'panel grid', onsubmit: save }, h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'مشتری'), picker.el), field('شمارهٔ فاکتور حسابداری', f.invoice, 'سیستم نو با شمارهٔ فاکتور و نام خریدار شناخته می‌شود'), field('تاریخ فروش', f.sold), field('وضعیت', f.status), field('نوع دستگاه', f.dtype),
      h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'قطعات'), parts.el), checks.el,
      soft.el, mediaLinks(b.media), field('یادداشت', f.notes, '', 'wide'), ro && !(can('tests', 2) && can('builds')) ? null : h('div', { class: 'row wide' }, h('button', { class: 'btn primary' }, 'ذخیره'))));
  if (!isNew && can('builds', 2)) page.insertBefore(editLock('build', b.id, page), $('form', page));
  if (!isNew) { page.insertBefore(workflowPanel('build', b), $('form', page)); page.append(callsPanel('build', b)); }   // where the work is comes first; what was said, last
  return page;
}

/* ---------- job (a service) ---------- */
/** The people into whose account a customer may have paid for us. Asked once by who has no copy of the suppliers on this PC (a desk with the stock right answers it here). */
let payeesOnce = null;
const payees = () => { const ask = () => GET('staff/suppliers?role=payee').then(r => r.items); return can('stock') ? ask().catch(() => []) : (payeesOnce = payeesOnce || ask()).catch(() => { payeesOnce = null; return []; }); };
async function viewJob(id, q) {
  const isNew = id === 'new'; let j = { device: '', device_serial: '', device_type: 'system', media: [], complaint: '', work_done: '', status: 'received', received_at: today(), due_at: '', invoice_no: '', notes: '', parts: [], recv: [], pays: [], labor_price: 0, discount: 0, paid: 0, paid_note: '', is_mazesta: false, has_warranty: false, software: [], software_note: '' }, cust = null;
  if (!isNew) { j = await GET('staff/jobs/' + id); cust = { id: j.customer_id, name: j.customer_name, mobile: j.customer_mobile }; }
  else if (q.get('cid')) { const r = await GET('staff/customers/' + q.get('cid')); cust = r.customer; }
  const ro = !can('jobs', 2), money1 = can('payments'), money2 = can('payments', 2), picker = customerPicker(cust, !isNew), soft = softEditor(j, ro);
  // the money: the customer pays parts + services - discount; the costs we paid out are ours (the customer never sees them) and only lower the services' profit
  const out = { parts: h('b', { class: 'lat' }), svc: h('b', { class: 'lat' }), total: h('b', { class: 'lat' }), profit: h('b', { class: 'lat' }), got: h('b', { class: 'lat' }), left: h('b', { class: 'lat' }), leftWord: h('span') };
  const recalc = () => {
    if (!money1) return;
    const n = v => +digits(v).replace(/[^\d]/g, '') || 0; let p = 0, c = 0;
    parts.get().forEach(x => { const qn = n(x.qty) || 1; p += qn * n(x.unit_price); c += qn * n(x.buy_price); });
    const lab = n(f.labor.value) - Math.min(n(f.discount.value), p + n(f.labor.value));   // a discount never takes the bill below nothing, as on the site
    const got = pays.get().reduce((s, x) => s + n(x.amount), 0), left = p + lab - got; out.got.textContent = money(got); out.left.textContent = money(Math.abs(left)); out.leftWord.textContent = left < 0 ? 'اضافه‌دریافت (طلب مشتری)' : 'مانده (بدهی مشتری)';
    out.parts.textContent = money(p); out.svc.textContent = money(lab - n(f.paid.value)); out.total.textContent = money(p + lab); out.profit.textContent = money(p - c);
  };
  const f = { device: text('device', j.device, { readOnly: ro, placeholder: 'مثلاً: ASUS TUF F15' }), serial: text('device_serial', j.device_serial, { readOnly: ro, dir: 'ltr' }), dtype: select('device_type', S.cfg.deviceTypes || {}, j.device_type || 'system', { disabled: ro }),
    media: mediaBox(j.media, ro), complaint: area('complaint', j.complaint, { readOnly: ro, rows: 3 }), work: area('work_done', j.work_done, { rows: 3, readOnly: ro }), status: select('status', S.cfg.jobStatuses, j.status, { disabled: ro }),
    recv: h('input', { type: 'date', value: j.received_at || today(), readOnly: ro }), due: h('input', { type: 'date', value: j.due_at || '', readOnly: ro }), invoice: text('invoice_no', j.invoice_no, { dir: 'ltr', readOnly: ro }),
    labor: text('labor', j.labor_price || '', { dir: 'ltr', readOnly: !money2, oninput: () => recalc() }), discount: text('discount', j.discount || '', { dir: 'ltr', readOnly: !money2, oninput: () => recalc() }),
    paid: text('paid', j.paid || '', { dir: 'ltr', readOnly: !money2, oninput: () => recalc() }), paidNote: text('paid_note', j.paid_note, { readOnly: !money2 }),
    notes: area('notes', j.notes, { readOnly: ro }), maz: check('is_mazesta', j.is_mazesta, 'دستگاه از مازستا خریداری شده'), war: check('has_warranty', j.has_warranty, 'در گارانتی') };
  // a customer's computer case is known by its service number; a laptop (or a part) needs its model and serial number
  const devBox = h('div', { class: 'two wide' }, field('دستگاه (مدل)', f.device), field('شمارهٔ سریال دستگاه', f.serial));
  const devShow = () => { devBox.style.display = f.dtype.value === 'system' ? 'none' : ''; }; f.dtype.addEventListener('change', devShow); devShow();
  const partCols = [{ k: 'name', label: 'قطعهٔ اضافه‌شده (از انبار)', type: 'product', fill: { unit_price: 'sell_price', buy_price: 'buy_price', warranty_months: 'warranty_months' } }, { k: 'qty', label: 'تعداد', type: 'num', def: 1 }]
    .concat(money1 ? [{ k: 'unit_price', label: 'قیمت واحد', type: 'num', readOnly: !money2 }] : []).concat(S.cfg.costSeen ? [{ k: 'buy_price', label: 'قیمت خرید', type: 'num', readOnly: !S.cfg.costEdit }] : []).concat([{ k: 'serial', label: 'سریال', ltr: true }, { k: 'warranty_months', label: 'گارانتی (ماه)', type: 'num' }]);
  const parts = rowsEditor(partCols, j.parts, { readOnly: ro, onchange: recalc });
  const checks = checksEditor(j, f.dtype, ro, 'موارد دریافتی');
  const recv = rowsEditor([{ k: 'name', label: 'قطعه / لوازمی که مشتری آورده' }, { k: 'serial', label: 'سریال', ltr: true }, { k: 'has_box', label: 'جعبه', type: 'check' }], j.recv, { readOnly: ro });
  // whose account the money went to: ours, a person of the list (the sum then stands in that person's own account), or a name typed before the list was there
  const people = money1 ? await payees() : [], had = j.pays || [], whose = p => p.via_id ? p.via_id : p.holder ? 'n:' + p.holder : 0;
  const whom = Object.assign({ 0: 'حساب خودمان' }, Object.fromEntries(people.map(x => [x.id, x.name])), Object.fromEntries(had.filter(whose).map(p => [whose(p), p.holder])));
  const pays = money1 ? rowsEditor([{ k: 'paid_at', label: 'تاریخ', type: 'date', def: today() }, { k: 'amount', label: 'مبلغ (تومان)', type: 'num' }, { k: 'account', label: 'حساب / صندوق', type: 'select', opts: accountOpts(...(j.pays || []).map(p => p.account)) }, { k: 'tx', label: 'شمارهٔ پیگیری', ltr: true }, { k: 'who', label: 'به حساب چه کسی ریخت', type: 'select', opts: whom, def: 0 }], had.map(p => Object.assign({}, p, { who: whose(p) })), { readOnly: !money2, onchange: recalc }) : null;   // the same words as the payment form (acc.js)
  const save = async e => {
    e.preventDefault(); const bad = picker.error(); if (bad) return toast(bad, 'err');
    const body = Object.assign({ id: isNew ? 0 : j.id, updated: j.updated, device: f.device.value, device_serial: f.serial.value, device_type: f.dtype.value, media: mediaOf(f.media), complaint: f.complaint.value, work_done: f.work.value, status: f.status.value, received_at: f.recv.value, due_at: f.due.value,
      invoice_no: digits(f.invoice.value), notes: f.notes.value, is_mazesta: $('input', f.maz).checked, has_warranty: $('input', f.war).checked, parts: parts.get().map(priceNum), recv: recv.get() }, picker.body(), ro ? {} : Object.assign(soft.body(), checks.body()));
    if (money2) { Object.assign(body, { labor_price: digits(f.labor.value), discount: digits(f.discount.value), paid: digits(f.paid.value), paid_note: f.paidNote.value, pays: pays.get().map(({ who, ...p }) => Object.assign(p, { amount: digits(p.amount), via_id: +who || 0, holder: who === '0' ? '' : whom[who] })) }); }
    try { const r = await POST('staff/jobs', body); if (!r.queued) toast(isNew ? 'ثبت شد: ' + r.service_no : 'ذخیره شد.'); if (isNew) { if (!r.queued) S.after = () => offerPrint(r); location.hash = r.id ? '#/job/' + r.id : '#/jobs'; } else route(); }
    catch (err) { if (err.status === 409) { toast(err.message, 'err'); if (await ask('رکورد را دوباره بارگذاری کنم؟ (تغییرات این صفحه از بین می‌رود)', 'بارگذاری')) route(); } else fail(err); }
  };
  const actions = isNew ? null : h('div', { class: 'row' }, h('button', { type: 'button', class: 'btn', onclick: () => historyDialog('job', j.id, 'jobs') }, 'تاریخچه'), h('button', { type: 'button', class: 'btn', onclick: () => printLabel('job', j.id) }, 'چاپ برچسب'), h('button', { type: 'button', class: 'btn', onclick: () => printReceipt(j) }, 'چاپ رسید'),
    h('button', { type: 'button', class: 'btn', onclick: () => sendReceipt('job', j.id) }, 'پیامک رسید'), can('tests') ? h('button', { type: 'button', class: 'btn', onclick: () => reportDialog('job', j) }, j.report_id ? 'گزارش تست ✓' : 'گزارش تست') : null);
  const costs = money1 ? h('div', { class: 'wide money' }, h('h3', { class: 'wide' }, 'هزینه‌ها'), field('هزینهٔ خدمات', f.labor), field('تخفیف', f.discount), field('هزینه‌های پرداخت‌شده', f.paid, 'خرجی که خودمان برای این سرویس دادیم؛ مشتری نمی‌بیند و از سود خدمات کم می‌شود'), field('توضیحات هزینهٔ پرداخت‌شده', f.paidNote),
    h('div', { class: 'sum' }, h('span', {}, 'هزینهٔ قطعات'), out.parts), h('div', { class: 'sum big' }, h('span', {}, 'هزینهٔ نهایی (از مشتری)'), out.total), h('div', { class: 'sum' }, h('span', {}, 'سود خدمات'), out.svc),
    S.cfg.costSeen ? h('div', { class: 'sum' }, h('span', {}, 'سود قطعات'), out.profit) : null, field('شمارهٔ فاکتور', f.invoice),
    pays ? h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'دریافت‌های مشتری'), pays.el) : null, h('div', { class: 'sum' }, h('span', {}, 'دریافت‌شده'), out.got), h('div', { class: 'sum big' }, out.leftWord, out.left)) : field('شمارهٔ فاکتور', f.invoice);
  const el = h('div', {}, title(isNew ? 'پذیرش سرویس' : `سرویس ${numOf(j)}`, actions),
    h('form', { class: 'panel grid', onsubmit: save }, h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'مشتری'), picker.el), field('نوع دستگاه', f.dtype), field('وضعیت', f.status), field('تاریخ پذیرش', f.recv), field('تاریخ قول تحویل', f.due), devBox,
      h('div', { class: 'checks' }, f.maz, f.war), field('مشکل اعلام‌شده', f.complaint, '', 'wide'), field('کار انجام‌شده', f.work, '', 'wide'),
      checks.el, h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'قطعات دیگری که مشتری تحویل داده'), recv.el), h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'قطعات اضافه‌شده'), parts.el),
      soft.el, costs, field('لینک عکس و فیلم در تلگرام', f.media, '', 'wide'), mediaLinks(j.media), field('یادداشت داخلی', f.notes, '', 'wide'), ro ? null : h('div', { class: 'row wide' }, h('button', { class: 'btn primary' }, 'ذخیره'))));
  if (!isNew && !ro) el.insertBefore(editLock('job', j.id, el), $('form', el));
  if (!isNew) { el.insertBefore(workflowPanel('job', j), $('form', el)); el.append(callsPanel('job', j)); }
  recalc(); return el;
}
function offerPrint(job) {
  modal('پذیرش ثبت شد', (b, close) => { b.append(h('p', {}, 'شمارهٔ پذیرش: ', h('b', { class: 'lat' }, job.service_no)), h('div', { class: 'row' },
    h('button', { class: 'btn primary', onclick: () => { close(); printLabel('job', job.id); } }, 'چاپ برچسب'), h('button', { class: 'btn', onclick: () => { close(); printReceipt(job); } }, 'چاپ رسید'),
    S.cfg.receiptReady ? h('button', { class: 'btn', onclick: () => { close(); sendReceipt('job', job.id); } }, 'پیامک رسید') : null, h('button', { class: 'btn', onclick: close }, 'بعداً'))); });
}

/* ---------- SMS receipt (printing is in print.js) ---------- */
async function sendReceipt(kind, id) {
  if (isTemp(id)) return toast('این پرونده هنوز شماره ندارد؛ بعد از رسیدن به سایت این کار شدنی است.', 'err');
  if (!S.cfg.receiptReady) return toast('پیامک روی سایت فعال نیست یا اجازهٔ فرستادن ندارید.', 'err');
  if (!await ask('پیامک رسید برای مشتری فرستاده شود؟', 'بفرست')) return;
  try { const r = await POST('staff/sms/receipt', { kind, id }); toast('پیامک به ' + r.to + ' فرستاده شد.'); } catch (e) { fail(e); }
}

/* ---------- the period report: money and counts ---------- */
async function viewStats(q) {
  const r = await GET('staff/stats' + qs({ period: q.get('period'), from: q.get('from'), to: q.get('to') }));
  const go = o => { location.hash = '#/stats' + qs(o); };
  const from = text('from', r.from_j, { dir: 'ltr', placeholder: '1405/07/01' }), to = text('to', r.to_j, { dir: 'ltr' });
  const card = (label, v, note) => h('div', { class: 'card' }, h('b', { class: 'lat' }, v), h('span', {}, label), note ? h('small', { class: 'err' }, note) : null);
  const m = v => v == null ? null : Number(v).toLocaleString('en-US'), miss = n => n ? `ناقص: ${n} قطعه قیمت خرید ندارد` : '';
  const counts = (by, names) => h('div', { class: 'chips' }, Object.entries(by).map(([k, n]) => h('span', { class: 'pill' }, (names[k] || k) + ': ' + n)));
  const out = h('div', {}, title('گزارش مالی و آمار', h('span', { class: 'muted' }, r.from_j + ' تا ' + r.to_j), h('span', { class: 'pill' }, 'مبالغ به تومان')),
    h('div', { class: 'filters' }, h('div', { class: 'chips' }, Object.entries(r.periods).map(([k, p]) => h('button', { class: 'chip' + (q.get('period') === k || (!q.get('period') && !q.get('from') && k === 'month') ? ' on' : ''), onclick: () => go({ period: k }) }, p.label))),
      h('label', { class: 'check' }, 'از ', from), h('label', { class: 'check' }, 'تا ', to), h('button', { class: 'btn', onclick: () => go({ from: digits(from.value), to: digits(to.value) }) }, 'نمایش')));
  const J = r.jobs, B = r.builds;
  if (J) out.append(h('section', { class: 'panel' }, h('h3', {}, 'سرویس‌ها (بر اساس تاریخ پذیرش)'), h('div', { class: 'cards' }, [card('تعداد', J.count), J.total != null ? card('هزینهٔ نهایی', m(J.total)) : null, J.received != null ? card('دریافت‌شده', m(J.received), J.total > J.received ? 'مانده ' + m(J.total - J.received) : '') : null,
    J.labor != null ? card('هزینهٔ خدمات', m(J.labor)) : null, J.parts_sell != null ? card('فروش قطعات', m(J.parts_sell)) : null, J.paid_out != null ? card('هزینه‌های پرداخت‌شده', m(J.paid_out)) : null, J.discount != null ? card('تخفیف', m(J.discount)) : null,
    J.parts_buy != null ? card('خرید قطعات', m(J.parts_buy)) : null, J.service_profit != null ? card('سود خدمات', m(J.service_profit)) : null, J.parts_profit != null ? card('سود قطعات', m(J.parts_profit), miss(J.missing_cost)) : null]), counts(J.by_status, S.cfg.jobStatuses)));
  if (B) out.append(h('section', { class: 'panel' }, h('h3', {}, 'سیستم‌های نو (بر اساس تاریخ فروش)'), h('div', { class: 'cards' }, [card('تعداد', B.count), B.sell != null ? card('فروش', m(B.sell), B.missing_price ? B.missing_price + ' قطعه قیمت فروش ندارد' : '') : null,
    B.buy != null ? card('خرید قطعات', m(B.buy)) : null, B.profit != null ? card('سود قطعات', m(B.profit), miss(B.missing_cost)) : null]), counts(B.by_status, S.cfg.buildStatuses)));
  if (r.sum) out.append(h('section', { class: 'panel' }, h('h3', {}, 'جمع سود این بازه'), h('div', { class: 'cards' }, card('سود خدمات', m(r.sum.service_profit)), card('سود قطعات (سرویس و سیستم نو)', m(r.sum.parts_profit), [miss(r.sum.missing_cost), r.sum.missing_price ? r.sum.missing_price + ' قطعه قیمت فروش ندارد' : ''].filter(Boolean).join(' · ')), card('سود کل', m(r.sum.profit)))));
  const mo = r.months; const hasMoney = mo.some(x => x.jobs_total != null || x.builds_sell != null);
  out.append(h('section', { class: 'panel' }, h('h3', {}, 'ماه به ماه'), table(['ماه'].concat(J ? ['سرویس'] : [], J && hasMoney ? ['مبلغ سرویس‌ها'] : [], J && mo.some(x => x.jobs_profit != null) ? ['سود سرویس‌ها'] : [], B ? ['سیستم نو'] : [], B && hasMoney ? ['فروش سیستم‌ها'] : [], B && mo.some(x => x.builds_profit != null) ? ['سود سیستم‌ها'] : []),
    mo.map(x => h('tr', {}, [x.month, x.jobs, m(x.jobs_total), m(x.jobs_profit), x.builds, m(x.builds_sell), m(x.builds_profit)].filter((v, i) => [true, !!J, J && hasMoney, J && x.jobs_profit != null, !!B, B && hasMoney, B && x.builds_profit != null][i]).map(v => h('td', { class: 'lat' }, v == null ? '—' : v)))), 'در این بازه چیزی ثبت نشده است.')));
  if (r.top.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'پرفروش‌ترین قطعات'), table(['قطعه', 'تعداد'].concat(r.top[0].revenue != null ? ['مبلغ فروش'] : []), r.top.map(x => h('tr', {}, h('td', {}, x.name), h('td', {}, x.qty), x.revenue != null ? h('td', { class: 'lat' }, m(x.revenue)) : null)))));
  out.append(h('p', { class: 'muted' }, 'مشتری فقط خدمات و قطعات (منهای تخفیف) را می‌پردازد. سود خدمات = هزینهٔ خدمات − تخفیف − هزینه‌های پرداخت‌شده. سود قطعات = فروش − خرید، در سرویس‌ها و سیستم‌های نو. اگر قطعه‌ای قیمت خرید نداشته باشد، سود قطعات «ناقص» است و سود واقعی کمتر است.'));
  return out;
}

/* ---------- test reports ---------- */
async function reportDialog(kind, rec) {
  modal('گزارش تست ' + (rec.number || rec.service_no), async (body, close) => {
    const list = h('div', { class: 'results tall' }), view = h('div', { class: 'rview' }, h('p', { class: 'muted' }, 'گزارشی را انتخاب کنید.'));
    const load = async (qv) => {
      clear(list).append(h('small', { class: 'muted' }, '…'));
      try {
        const r = await GET('staff/reports' + qs({ service: rec.number || rec.service_no, q: qv })); clear(list);
        if (!r.items.length) list.append(h('small', { class: 'muted' }, 'گزارشی پیدا نشد.'));
        r.items.forEach(x => list.append(h('button', { type: 'button', class: 'opt' + (x.id === rec.report_id ? ' on' : ''), onclick: () => show(x) }, x.match ? '★ ' : '', h('b', { class: 'lat' }, x.service || '—'), ' ', x.device || x.machine, h('small', { class: 'muted' }, ' ' + (x.created || '').slice(0, 10) + ' · ' + x.verdict))));
      } catch (e) { fail(e); }
    };
    const show = async x => {
      clear(view).append(h('p', { class: 'muted' }, '…'));
      try {
        const r = await GET('staff/reports/' + x.id);
        clear(view).append(h('div', { class: 'row' }, can('tests', 2) ? h('button', { class: 'btn primary', onclick: async () => { try { await POST('staff/attach', { kind, id: rec.id, report_id: x.id }); toast('گزارش به پرونده چسبید.'); close(); route(); } catch (e) { fail(e); } } }, 'چسباندن به این پرونده') : null,
          rec.report_id === x.id && can('tests', 2) ? h('button', { class: 'btn', onclick: async () => { await POST('staff/attach', { kind, id: rec.id, report_id: '' }); toast('گزارش برداشته شد.'); close(); route(); } }, 'برداشتن گزارش') : null),
          h('iframe', { sandbox: '', srcdoc: r.html, title: 'گزارش' }));
      } catch (e) { fail(e); }
    };
    body.append(h('input', { type: 'search', placeholder: 'جستجوی گزارش…', oninput: debounce(ev => load(ev.target.value), 300) }), h('div', { class: 'split' }, list, view)); load('');
  }, true);
}

async function viewReports(q) {
  const r = await GET('staff/reports' + qs({ q: q.get('q') })); const view = h('div', { class: 'rview' }, h('p', { class: 'muted' }, 'گزارشی را انتخاب کنید.'));
  const list = h('div', { class: 'results tall' }, r.items.map(x => h('button', { class: 'opt', onclick: async () => { try { const d = await GET('staff/reports/' + x.id); clear(view).append(h('iframe', { sandbox: '', srcdoc: d.html, title: 'گزارش' })); } catch (e) { fail(e); } } }, h('b', { class: 'lat' }, x.service || '—'), ' ', x.device || x.machine, h('small', { class: 'muted' }, ' ' + (x.created || '').slice(0, 10) + ' · ' + x.verdict))));
  return h('div', {}, title('گزارش‌های تست'), filterBar(q, '#/reports', null, 'شمارهٔ سرویس، دستگاه…'), h('div', { class: 'split panel' }, list, view));
}

/* ---------- stock: products, their history, purchase invoices ---------- */
const stockPill = n => pill(n + ' عدد', n > 0 ? 'ok' : n < 0 ? 'bad' : '');
/** A price typed straight into the list: saved on leaving the cell; a shop price left empty means "same as the selling price" (shown as the placeholder). */
function priceCell(p, key, fallback) {
  if (!can('stock', 2)) return money(p[key]);
  const inp = h('input', { class: 'lat price', dir: 'ltr', inputmode: 'numeric', value: p[key] == null ? '' : Number(p[key]).toLocaleString('en-US'), placeholder: fallback == null ? '' : Number(fallback).toLocaleString('en-US') });
  inp.onchange = async () => {
    const v = digits(inp.value).replace(/[^\d]/g, ''), was = p[key] == null ? '' : String(p[key]); if (v === was) return;
    try { const s = Object.assign({ updated: p.updated, [key]: v }, await POST('staff/products', { id: p.id, updated: p.updated, [key]: v })); p.updated = s.updated; p[key] = s[key]; inp.value = s[key] == null ? '' : Number(s[key]).toLocaleString('en-US'); if (!s.queued) toast('قیمت ذخیره شد.'); }
    catch (e) { inp.value = was === '' ? '' : Number(was).toLocaleString('en-US'); fail(e); }
  };
  return inp;
}

async function viewStock(q) {
  const page = Math.max(1, +q.get('page') || 1), r = await GET('staff/products' + qs({ q: q.get('q'), instock: q.get('instock'), page }));
  const hrefOf = p => { const x = new URLSearchParams(q); x.set('page', p); return '#/stock?' + x; };
  const only = h('label', { class: 'check' }, h('input', { type: 'checkbox', checked: q.get('instock') === '1', onchange: e => { const x = new URLSearchParams(q); if (e.target.checked) x.set('instock', '1'); else x.delete('instock'); x.delete('page'); location.hash = '#/stock?' + x; } }), 'فقط موجودها');
  return h('div', {}, title('انبار و کالاها', can('stock', 2) ? h('a', { class: 'btn', href: '#/purchase/new' }, '+ فاکتور خرید') : null, can('stock', 2) ? h('a', { class: 'btn primary', href: '#/product/new' }, '+ کالا') : null),
    h('div', { class: 'row' }, filterBar(q, '#/stock', null, 'نام، برند، پارت‌نامبر…'), only),
    table(['کالا', 'دسته', 'موجودی'].concat(S.cfg.costSeen ? ['میانگین خرید', 'آخرین خرید'] : [], ['قیمت فروش', 'قیمت سایت', 'تخفیف سایت']), r.items.map(p => h('tr', {},
      h('td', {}, h('a', { href: '#/product/' + p.id }, p.name)), h('td', {}, p.categoryText), h('td', {}, stockPill(p.stock)),
      ...(S.cfg.costSeen ? [h('td', {}, money(p.avg_cost)), h('td', {}, money(p.last_cost))] : []),
      h('td', {}, priceCell(p, 'sell_price')), h('td', {}, p.shop_on ? priceCell(p, 'shop_price', p.sell_price) : h('span', { class: 'muted' }, 'خارج از فروشگاه')), h('td', {}, p.shop_on ? priceCell(p, 'shop_sale_price') : '')))),
    pager(r.total, r.per, page, hrefOf));
}

async function viewProduct(id) {
  const isNew = id === 'new'; let r = { product: { name: '', category: 'other', brand: '', sku: '', sell_price: null, buy_price: null, warranty_months: null, warranty_type: '', shop_on: 0, shop_price: null, shop_sale_price: null, notes: '' }, bought: [], used: [], totals: null };
  if (!isNew) r = await GET('staff/products/' + id + '?lite=1');   // lite: the record as this PC holds it; where it was bought and used is the site's answer, below
  const p = r.product, ro = !can('stock', 2), f = {
    name: text('name', p.name, { readOnly: ro, required: true }), category: select('category', S.cfg.categories, p.category, { disabled: ro }), brand: text('brand', p.brand, { readOnly: ro }), sku: text('sku', p.sku, { readOnly: ro, dir: 'ltr' }),
    sell: text('sell_price', p.sell_price, { readOnly: ro, dir: 'ltr' }), buy: S.cfg.costSeen ? text('buy_price', p.buy_price, { readOnly: ro || !S.cfg.costEdit, dir: 'ltr' }) : null, w: text('warranty_months', p.warranty_months, { readOnly: ro, dir: 'ltr' }), wt: text('warranty_type', p.warranty_type, { readOnly: ro, placeholder: 'مثلاً گارانتی شرکتی - آواژنگ' }),
    shopOn: h('input', { type: 'checkbox', checked: !!p.shop_on, disabled: ro }), shopPrice: text('shop_price', p.shop_price, { readOnly: ro, dir: 'ltr' }), sale: text('shop_sale_price', p.shop_sale_price, { readOnly: ro, dir: 'ltr' }), pct: text('pct', '', { readOnly: ro, dir: 'ltr' }), notes: text('notes', p.notes, { readOnly: ro }) };
  const save = async e => {
    e.preventDefault();
    const body = { id: isNew ? 0 : p.id, updated: p.updated, name: f.name.value, category: f.category.value, brand: f.brand.value, sku: f.sku.value, sell_price: digits(f.sell.value), warranty_months: digits(f.w.value), warranty_type: f.wt.value, shop_on: f.shopOn.checked ? 1 : 0, shop_price: digits(f.shopPrice.value), shop_sale_price: digits(f.sale.value), notes: f.notes.value };
    if (f.buy && S.cfg.costEdit) body.buy_price = digits(f.buy.value);
    try { const s = await POST('staff/products', body); if (!s.queued) toast('ذخیره شد.'); if (again(e)) route(); else if (isNew) location.hash = s.id ? '#/product/' + s.id : '#/stock'; else route(); } catch (err) { fail(err); }
  };
  const regular = () => +digits(f.shopPrice.value).replace(/\D/g, '') || +digits(f.sell.value).replace(/\D/g, '') || 0;   // the discount is taken off the shop price, else the selling price
  f.pct.oninput = () => { const x = +digits(f.pct.value), r = regular(); if (x > 0 && x < 100 && r) f.sale.value = String(Math.round(r * (100 - x) / 100)); };
  f.sale.oninput = () => { const s = +digits(f.sale.value).replace(/\D/g, ''), r = regular(); f.pct.value = s && r && s < r ? String(Math.round((1 - s / r) * 1000) / 10) : ''; };
  f.sale.oninput();
  const totals = r => r.totals ? h('div', { class: 'cards' }, [['موجودی', stockPill(r.totals.stock)], ['خریده‌شده', r.totals.bought], ['به‌کاررفته', r.totals.used]].concat(r.totals.spent != null ? [['جمع خرید', money(r.totals.spent)]] : []).concat(r.totals.sold != null ? [['جمع فروش', money(r.totals.sold)]] : [])
    .map(([l, v]) => h('div', { class: 'card' }, h('b', {}, v), h('span', {}, l)))) : null;
  const trail = r => [r.bought.length ? h('section', { class: 'panel' }, h('h3', {}, 'از کجا خریده‌ایم'), table(['تاریخ', 'فروشنده', 'فاکتور', 'تعداد', 'قیمت واحد', 'سریال‌ها'],
    r.bought.map(x => clickRow('#/purchase/' + x.purchase_id, [h('span', { class: 'lat' }, x.bought_at_j), x.vendor_name, h('span', { class: 'lat' }, x.invoice_no), x.qty, x.unit_cost != null ? money(x.unit_cost) : '—', h('span', { class: 'lat' }, x.serials.join(', '))])))) : null,
    h('section', { class: 'panel' }, h('h3', {}, 'به چه کسی رفته'), table(['تاریخ', 'مشتری', 'پرونده', 'تعداد', 'قیمت', 'سریال'],
    r.used.map(x => clickRow('#/' + x.kind + '/' + x.id, [h('span', { class: 'lat' }, x.at_j), x.customer_name, (x.kind === 'build' ? 'سیستم ' : 'سرویس ') + x.number, x.qty, x.price != null ? money(x.price) : '—', h('span', { class: 'lat' }, x.serial)])), 'هنوز جایی به کار نرفته است.'))];
  const full = r.lite ? GET('staff/products/' + id) : null;
  const out = h('div', {}, title(isNew ? 'کالای تازه' : p.name, !isNew && can('stock', 2) ? h('a', { class: 'btn', href: '#/purchase/new?pid=' + p.id }, '+ خرید این کالا') : null, !isNew ? h('button', { type: 'button', class: 'btn', onclick: () => printForm('product', p, 'برچسب کالا') }, 'چاپ برچسب') : null, !isNew ? h('button', { type: 'button', class: 'btn', onclick: () => historyDialog('product', p.id, 'stock') }, 'تاریخچه') : null),
    full ? later(full, totals, true) : totals(r),
    h('form', { class: 'panel grid', onsubmit: save }, field('نام کالا', f.name, '', 'wide'), field('دسته', f.category), field('برند', f.brand), field('پارت‌نامبر / بارکد', f.sku), field('قیمت فروش', f.sell), f.buy ? field('قیمت خرید', f.buy, 'با هر فاکتور خرید به‌روز می‌شود') : null,
      field('گارانتی (ماه)', f.w), field('نوع گارانتی', f.wt, 'همراه ماه‌ها در صفحهٔ محصول سایت دیده می‌شود'),
      h('label', { class: 'check wide' }, f.shopOn, 'در فروشگاه آنلاین باشد (قیمت، تخفیف، موجودی و گارانتی با سایت هماهنگ می‌شود)'),
      field('قیمت فروشگاه آنلاین', f.shopPrice, 'خالی = همان قیمت فروش'), field('قیمت با تخفیف در سایت', f.sale, 'خالی = بدون تخفیف'), field('درصد تخفیف', f.pct, 'با نوشتن درصد، قیمت با تخفیف حساب می‌شود'),
      field('یادداشت', f.notes, '', 'wide'), h('p', { class: 'muted wide' }, 'موجودی دستی وارد نمی‌شود: از فاکتورهای خرید و قطعه‌های به‌کاررفته حساب می‌شود.'), ro ? null : h('div', { class: 'row wide' }, h('button', { class: 'btn primary' }, 'ذخیره'), isNew ? nextBtn() : null)));
  if (!isNew) out.append(...(full ? [later(full, trail)] : trail(r).filter(Boolean)));
  return out;
}

async function viewPurchases(q) {
  const page = Math.max(1, +q.get('page') || 1), r = await GET('staff/purchases' + qs({ q: q.get('q'), vendor: q.get('vendor'), page }));
  const hrefOf = p => { const x = new URLSearchParams(q); x.set('page', p); return '#/purchases?' + x; };
  return h('div', {}, title('فاکتورهای خرید', can('stock', 2) ? h('a', { class: 'btn primary', href: '#/purchase/new' }, '+ فاکتور خرید') : null), filterBar(q, '#/purchases', null, 'شمارهٔ فاکتور، فروشنده، کالا یا سریال…'),
    table(['تاریخ', 'فروشنده', 'شمارهٔ فاکتور', 'ردیف', 'موعد تسویه'].concat(S.cfg.costSeen ? ['جمع'] : []), r.items.map(u => clickRow('#/purchase/' + u.id, [h('span', { class: 'lat' }, u.bought_at_j), u.vendor_name, h('span', { class: 'lat' }, u.invoice_no), u.lines, u.settled_at ? pill('تسویه شد', 'ok') : u.due_at ? h('span', { class: 'lat' }, u.due_at_j) : ''].concat(S.cfg.costSeen ? [money(u.total)] : [])))),
    pager(r.total, r.per, page, hrefOf));
}

async function viewPurchase(id, q) {
  const isNew = id === 'new'; let u = { vendor_id: 0, invoice_no: '', bought_at: today(), notes: '', items: [] };
  if (!isNew) u = await GET('staff/purchases/' + id);
  else if (q.get('pid')) { const r = await GET('staff/products/' + q.get('pid') + '?lite=1'); u.items = [{ product_id: r.product.id, name: r.product.name, category: r.product.category, qty: 1, unit_cost: r.product.buy_price, serials: [] }]; }
  const ro = !can('stock', 2), sup = await GET('staff/suppliers'), sellers = sup.items.filter(v => (v.roles || []).includes('seller') || v.id === u.vendor_id);   // the sellers are customers with that list ticked
  const vendor = select('vendor_id', Object.assign({ 0: '— انتخاب کنید —' }, Object.fromEntries(sellers.map(v => [v.id, v.name]))), u.vendor_id, { disabled: ro });
  const f = { vendor, vnew: text('vendor_name', '', { readOnly: ro, placeholder: 'اگر در فهرست نیست' }), due: h('input', { type: 'date', value: u.due_at || '', readOnly: ro }), settled: check('settled', !!u.settled_at, 'تسویه شد'), invoice: text('invoice_no', u.invoice_no, { readOnly: ro, dir: 'ltr' }), date: h('input', { type: 'date', value: u.bought_at || today(), readOnly: ro }), notes: area('notes', u.notes, { readOnly: ro, rows: 2 }) };
  const items = rowsEditor([{ k: 'name', label: 'کالا (از انبار یا نام تازه)', type: 'product', always: { category: 'category' }, fill: { unit_cost: 'buy_price' } }, { k: 'category', label: 'دسته', type: 'select', opts: S.cfg.categories, def: 'other' },
    { k: 'qty', label: 'تعداد', type: 'num', def: 1 }, { k: 'unit_cost', label: 'قیمت خرید واحد', type: 'num' }, { k: 'sell_price', label: 'قیمت فروش تازه', type: 'num' }, { k: 'serials', label: 'سریال‌ها (با , جدا)', ltr: true }],
    u.items.map(x => Object.assign({}, x, { serials: (x.serials || []).join(', ') })), { readOnly: ro });
  let force = false;
  const save = async e => {
    e.preventDefault();
    const body = { id: isNew ? 0 : u.id, updated: u.updated, vendor_id: +f.vendor.value || 0, vendor_name: f.vnew.value, invoice_no: digits(f.invoice.value), bought_at: f.date.value, due_at: f.due.value, settled: $('input', f.settled).checked ? 1 : 0, notes: f.notes.value, force, items: items.get().map(priceNum) };
    try { const r = await POST('staff/purchases', body); toast('فاکتور خرید ثبت شد.'); if (isNew) location.hash = '#/purchase/' + r.id; else route(); }
    catch (err) { if (err.status === 409 && err.data && err.data.duplicate) { if (await ask(err.message + ' باز هم ثبت شود؟', 'ثبت کن')) { force = true; save(e); } } else fail(err); }
  };
  return h('div', {}, title(isNew ? 'فاکتور خرید تازه' : 'فاکتور خرید ' + (u.invoice_no || '#' + u.id), isNew ? null : h('button', { type: 'button', class: 'btn', onclick: () => printForm('purchase', u, 'فاکتور خرید ' + u.invoice_no) }, 'چاپ')),
    h('form', { class: 'panel grid', onsubmit: save }, field('فروشنده', f.vendor, 'از لیست مشتری‌ها که «فروشنده» دارند'), field('یا فروشندهٔ تازه', f.vnew, 'به لیست مشتری‌ها هم اضافه می‌شود'), field('شمارهٔ فاکتور خرید', f.invoice), field('تاریخ خرید', f.date),
      field('موعد تسویه', f.due, 'اگر این فاکتور موعد دارد؛ چند روز قبلش در داشبورد حسابداری یادآوری می‌شود.'), h('div', { class: 'field' }, h('span', {}, 'وضعیت'), f.settled),
      h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'کالاها'), items.el), field('یادداشت', f.notes, '', 'wide'), u.total != null ? h('div', { class: 'wide total' }, 'جمع: ', h('b', {}, money(u.total))) : null,
      ro ? null : h('div', { class: 'row wide' }, h('button', { class: 'btn primary' }, 'ذخیره'))));
}

/* ---------- the company's money accounts (cash box, card reader, bank): defined in the settings, picked in every receipt and payment ---------- */
/** The choices of an account box; a name typed before the list existed (or of a removed account) is kept as a choice of its own. */
const accountOpts = (...extra) => { const o = { '': '— انتخاب کنید —' }; (S.cfg.accounts || []).forEach(n => { o[n] = n; }); extra.forEach(n => { if (n && !o[n]) o[n] = n + ' (خارج از فهرست)'; }); return o; };
const accountSelect = (name, v, o) => select(name, accountOpts(v), v || '', o);
function accountsEditor() {
  const list = h('div', { class: 'wide' });
  const add = n => { const row = h('div', { class: 'acct' }, h('input', { type: 'text', name: 'account_name', value: n, maxlength: 80, 'data-was': n, 'aria-label': 'نام حساب', placeholder: 'مثلاً: کارتخوان ملت' }), h('button', { type: 'button', class: 'x', 'aria-label': 'غیرفعال کردن حساب', onclick: () => row.remove() }, '×')); list.append(row); };
  (S.cfg.accounts || []).forEach(add);
  const el = h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'حساب‌های پول شرکت (صندوق، کارتخوان، حساب بانکی)'), list, h('button', { type: 'button', class: 'btn sm', onclick: () => add('') }, '+ حساب'),
    h('small', { class: 'muted block' }, 'در دریافت و پرداخت از همین‌ها انتخاب می‌شود. عوض کردن نام، ثبت‌های قبلی را هم به نام تازه می‌برد؛ «×» فقط حساب را از انتخاب برمی‌دارد و ثبت‌های قبلی‌اش می‌ماند.'));
  return { el, get: () => [...list.querySelectorAll('input')].map(i => ({ name: i.value.trim(), was: i.dataset.was })).filter(r => r.name) };
}

/* ---------- the connection for AI programs (MCP): the site's address for the ones on the web, this program's own command for the ones on this PC ---------- */
function aiBox(session) {
  const box = h('details', { class: 'wide aibox' }, h('summary', {}, 'اتصال هوش مصنوعی (MCP)'));
  const one = (title, how, value) => box.append(h('h4', {}, title), h('p', { class: 'muted' }, how), h('pre', { dir: 'ltr' }, value),
    h('button', { type: 'button', class: 'btn sm', onclick: async () => { try { await navigator.clipboard.writeText(value); toast('کپی شد.'); } catch (e) { fail(e); } } }, 'کپی'));
  box.append(h('p', { class: 'muted' }, 'هوش مصنوعی می‌تواند با دسترسی خود شما مشتری، سرویس، انبار، فاکتور و آمار را بخواند و ثبت کند. هرچه بخواند برای شرکت سازنده‌اش فرستاده می‌شود.'));
  session.then(r => {
    const d = r.data || {}, server = d.server || 'https://www.dfmrendering.com';
    one('ChatGPT و Claude (سایت و موبایل)', 'در بخش Connectors یک اتصال تازه بسازید و این نشانی را بدهید؛ بعد با نام کاربری و رمز همین برنامه وارد شوید.', server + '/wp-json/mazesta/v1/mcp');
    if (!d.exe) return;
    one('Claude (برنامهٔ دسکتاپ)', 'در Claude: ‏Settings، بعد Developer، بعد Edit Config. این متن را در فایل بگذارید (اگر mcpServers از قبل هست فقط بخش mazesta-desk را اضافه کنید) و Claude را کامل ببندید و باز کنید. با ورود همین برنامه کار می‌کند.', JSON.stringify({ mcpServers: { 'mazesta-desk': { command: d.exe, args: ['--mcp'] } } }, null, 2));
    one('Claude Code', 'این فرمان را یک بار در ترمینال اجرا کنید.', 'claude mcp add --scope user mazesta-desk -- "' + d.exe + '" --mcp');
    one('Codex', 'این متن را به فایل ‎.codex\\config.toml‎ در پوشهٔ کاربری خود اضافه کنید.', "[mcp_servers.mazesta-desk]\ncommand = '" + d.exe + "'\nargs = [\"--mcp\"]");
  });
  return box;
}

/* ---------- settings ---------- */
function settingsDialog() {
  const p = prefs.get(), srv = text('server', '', { dir: 'ltr', placeholder: 'https://www.dfmrendering.com' });
  const accDays = can('accounting', 2) ? { valid: text('valid_days', (S.cfg.acc || {}).valid_days || 1, { dir: 'ltr' }), settle: text('settle_remind', (S.cfg.acc || {}).settle_remind == null ? 4 : S.cfg.acc.settle_remind, { dir: 'ltr' }) } : null;
  const session = bridge.session(); session.then(r => { if (r.data) srv.value = r.data.server; });
  const accounts = accDays && (S.cfg.acc || {}).accountsEdit ? accountsEditor() : null, accountsWere = accounts && JSON.stringify(accounts.get());
  modal('تنظیمات', (b, close) => {
    // the font list comes from Windows (the program only); a choice shows on the sample line at once and on the screens after saving
    const sample = h('div', { class: 'fontsample wide' }, 'نمونه: مشتری گرامی، سرویس شمارهٔ ۱۲۵۰ آمادهٔ تحویل است. RTX 4070 — 12,500,000');
    const preview = () => { sample.style.fontFamily = cssFont(fontPick.value) + ', "Segoe UI", Tahoma, sans-serif'; };
    const fontPick = fontSelect('font', p.font, 'وزیرمتن (پیش‌فرض برنامه)', preview); preview();
    b.append(h('div', { class: 'grid' }, field('نشانی سایت', srv, bridge.dev ? 'در حالت آزمایشی مرورگر این بخش اثری ندارد.' : 'با عوض شدن سایت باید دوباره وارد شوید.', 'wide'), field('فونت برنامه', fontPick, 'از فونت‌های نصب‌شدهٔ ویندوز؛ فونت چاپ در پیش‌نمایش چاپ انتخاب می‌شود.', 'wide'), sample,
      typeof printSetup === 'function' ? h('div', { class: 'wide' }, h('button', { type: 'button', class: 'btn', onclick: () => printSetup() }, 'سرفاکتور و توضیحات آمادهٔ چاپ…')) : null,
      updateBox(),
      aiBox(session),
      can('accounting', 2) ? [field('اعتبار فاکتور ذخیره‌شده (روز)', accDays.valid, 'بعد از این مدت اگر قطعی نشود، خودکار به بایگانی می‌رود.'), field('یادآوری موعد تسویهٔ فاکتور خرید (روز قبل)', accDays.settle, 'روی سایت برای همه ذخیره می‌شود.'), accounts ? accounts.el : null] : null),
      h('div', { class: 'row end' }, h('button', { class: 'btn primary', onclick: async () => {
        prefs.set({ font: fontPick.value }); applyFont(fontPick.value);
        if (can('accounting', 2) && accDays) { try { const changed = accounts && JSON.stringify(accounts.get()) !== accountsWere;   // sent only when touched: an untouched form must not put back a list someone else changed
          const a = await POST('staff/acc/settings', Object.assign({ valid_days: digits(accDays.valid.value), settle_remind: digits(accDays.settle.value) }, changed ? { accounts: accounts.get() } : {})); S.cfg.acc.valid_days = a.valid_days; S.cfg.acc.settle_remind = a.settle_remind;
          if (changed) { S.cfg = await GET('staff/config'); /* also refreshes the copy kept for working offline */ } } catch (e) { return fail(e); } }
        const r = await bridge.setServer(srv.value); if (r.status !== 200) return toast(r.error || 'نشانی سایت درست نیست.', 'err');
        close(); toast('ذخیره شد.');
      } }, 'ذخیره')));
  });
}

/* ---------- start (once every script is in: acc.js adds its menu items and routes) ---------- */
document.addEventListener('DOMContentLoaded', async function start() {
  const s = await bridge.session();
  if (s.data && s.data.signedIn) { try { S.me = await GET('staff/me'); return enter(); } catch (e) { /* fall through to the login page */ } }
  showLogin();
});
