// This PC's copy of the site's records: brought up to date before the program opens, its age shown at the top, and a warning once it is more than an hour old.
const STALE_MINUTES = 60;
const LIST_PAGES = ['/', '/customers', '/builds', '/jobs', '/stock', '/purchases', '/invoices', '/payments', '/cheques', '/ships', '/shortages', '/tasks'];
const SYNC = { rev: 0, on: false, bar: null, chip: null };   // rev: the copy as the page on the screen was drawn from it; on: lists are answered on this PC

const syncState = async () => { const r = await bridge.syncState(); return r.data || { supported: false }; };

/** Between signing in and the first page: with a whole copy already here the program opens at once and the changes come in behind it; the first copy is waited for, and never opened on half of it. */
async function syncGate() {
  for (;;) {
    const before = await syncState();
    if (!before.supported) return true;   // the site's plugin keeps no changes yet: everything is read from the site as before
    if (before.ready) { SYNC.rev = before.revision; SYNC.on = true; bridge.sync().then(syncWatch); return true; }
    const note = h('p', { class: 'muted', role: 'status' }, 'در حال گرفتن از سایت…');
    document.body.classList.remove('in');
    clear($('#app')).append(h('div', { class: 'login' }, h('div', { class: 'mark' }, 'M'), h('h1', {}, 'دریافت اطلاعات برای اولین بار'),
      h('p', { class: 'muted' }, 'پرونده‌ها یک بار کامل گرفته و روی همین کامپیوتر نگه داشته می‌شوند؛ دفعه‌های بعد فقط تغییرها می‌آیند.'), h('progress', {}), note));
    const timer = setInterval(async () => { const s = await syncState(); if (s.received) note.textContent = s.received + ' پرونده دریافت شد…'; }, 400);
    let s; try { s = (await bridge.sync()).data || before; } finally { clearInterval(timer); }
    SYNC.rev = s.revision; SYNC.on = s.supported && s.ready;
    if (!s.supported || s.ready) return true;
    if (!s.known) return true;   // the site never answered with a copy on this PC: the program works from the site, as before
    const again = await new Promise(done => {
      clear($('#app')).append(h('div', { class: 'login' }, h('div', { class: 'mark' }, 'M'), h('h1', {}, 'اطلاعات کامل نرسید'), h('p', { class: 'err', role: 'alert' }, s.error || 'دریافت اطلاعات قطع شد.'),
        h('p', { class: 'muted' }, 'اولین دریافت باید کامل شود تا فهرست‌ها درست باشند. اتصال اینترنت را بررسی کنید؛ از همان‌جا که مانده ادامه پیدا می‌کند.'),
        h('button', { class: 'btn primary big', onclick: () => done(true) }, 'دوباره'), h('button', { class: 'link', onclick: () => done(false) }, 'خروج')));
    });
    if (!again) { await bridge.logout(); S.me = null; showLogin(); return false; }
  }
}

/** The button at the top: how fresh the copy is; a press asks the site now. */
function syncChip() {
  const b = SYNC.chip = h('button', { class: 'syncchip', type: 'button', hidden: true, title: 'همگام‌سازی با سایت', onclick: async () => {
    SYNC.busy = true; if (SYNC.bar) { SYNC.bar.remove(); SYNC.bar = null; }   // the warning goes at once: only the loading chip stays
    b.disabled = true; b.className = 'syncchip busy'; b.textContent = 'در حال همگام‌سازی…';
    try {
      // a press never waits without end: the program's answer may be lost, and the button must come back
      const r = await Promise.race([bridge.sync(), new Promise(done => setTimeout(done, 120000, null))]);
      if (!r) toast('پاسخ سایت دیر شد؛ دوباره امتحان کنید.', 'err'); else if (r.data && r.data.error) toast(r.data.error, 'err');
    } finally { SYNC.busy = false; b.disabled = false; await syncWatch(); }
  } });
  setTimeout(syncWatch, 0);
  return b;
}

async function syncWatch() {
  if (!S.me || !window.bridge) return;
  const s = await syncState();
  const on = SYNC.on = s.supported && s.ready, stale = on && s.ageMinutes >= STALE_MINUTES;
  if (SYNC.chip) {
    SYNC.chip.hidden = !on;
    SYNC.chip.className = 'syncchip' + (s.syncing || SYNC.busy ? ' busy' : stale || s.error ? ' old' : '');
    const when = s.ageMinutes <= 1 ? 'همین حالا' : s.ageMinutes < 90 ? s.ageMinutes + ' دقیقه پیش' : s.lastSync;
    SYNC.chip.textContent = s.syncing ? 'در حال همگام‌سازی…' : s.error ? 'بدون اتصال · آخرین بار ' + when : s.ageMinutes <= 1 ? '✓ به‌روز' : 'به‌روزرسانی ' + when;
  }
  if (SYNC.bar) { SYNC.bar.remove(); SYNC.bar = null; }
  if (stale && !s.syncing && !SYNC.busy) {
    SYNC.bar = h('div', { class: 'offbar bad', role: 'alert' }, h('span', {}, 'اطلاعات این کامپیوتر ' + (s.ageMinutes < 180 ? s.ageMinutes + ' دقیقه' : Math.floor(s.ageMinutes / 60) + ' ساعت') + ' است که با سایت همگام نشده (آخرین بار ' + s.lastSync + '). اتصال اینترنت را بررسی کنید.'),
      h('button', { class: 'btn', onclick: () => SYNC.chip && SYNC.chip.click() }, 'همگام‌سازی'));
    document.body.prepend(SYNC.bar);
  }
  // others changed something: a list (not a form being typed into) is drawn again
  if (!on || s.revision === SYNC.rev || !LIST_PAGES.includes(parseHash().path)) { if (on) SYNC.rev = s.revision; return; }
  const at = document.activeElement, busy = $('.backdrop') || (at && $('#main').contains(at) && (/^(TEXTAREA|SELECT)$/.test(at.tagName) || at.tagName === 'INPUT' && at.type !== 'search'));
  if (busy) return;   // still being typed in: drawn at a later look
  SYNC.rev = s.revision; S.soft = true; route();
}

/** The person's rights or the site's settings are not what the program opened with. The page on the screen stays (it may be half filled); the menu and the next page are drawn with the new ones. */
async function meChanged() {
  if (!S.me) return;
  try { S.me = await GET('staff/me'); S.cfg = await GET('staff/config'); }
  catch (e) { if (e.status === 401) { S.me = null; showLogin(e.message); } return; }
  if ($('#main')) pluginBar();
  const nav = $('aside nav'); if (nav) { nav.replaceWith(drawNav()); const line = navOf(parseHash().path); document.querySelectorAll('aside nav a').forEach(a => a.classList.toggle('on', a.dataset.r === line)); onSynced(); }
}
if (window.bridge) bridge.onChanged = what => { if (what === 'me') meChanged(); else if (S.me) { syncWatch(); onSynced(); } };
