// What the manager decides: two saves of one record that overlapped (made without the site). Each shows both sides; the manager takes fields from the other one, or keeps the record as it is.
NAV.push(['#/conflicts', 'تداخل‌ها', () => can('manage', 2)]);   // (only a plugin that keeps overlaps gives anyone the "manage" area)
routes.push([/^\/conflicts$/, () => viewConflicts()]);

const ENTITIES = { customer: ['مشتری', 'customer'], build: ['سیستم', 'build'], job: ['سرویس', 'job'], invoice: ['فاکتور', 'invoice'], product: ['کالا', 'product'], ship: ['ارسال به گارانتی'], shortage: ['درخواست قطعه'] };

/** The number beside a menu line. */
function navBadge(href, n) {
  const a = $(`aside nav a[data-r="${href}"]`); if (!a) return;
  let b = $('.badge', a); if (!n) { if (b) b.remove(); return; }
  if (!b) a.append(b = h('span', { class: 'badge' }));
  b.textContent = n;
}

/** Called once the program opens and whenever the copy brought something new. */
function onSynced() { conflictBadge(); if (typeof taskBadge === 'function') taskBadge(); }

let conflictsAsked = 0;
async function conflictBadge(now) {
  if (!can('manage', 2) || !now && Date.now() - conflictsAsked < 600000) return;   // only the site knows them: asked once in ten minutes, not after every change
  conflictsAsked = Date.now();
  try { const r = await GET('staff/conflicts?count=1'); navBadge('#/conflicts', r.count); } catch (e) { }
}

async function viewConflicts() {
  const r = await GET('staff/conflicts');
  navBadge('#/conflicts', r.items.length);
  return h('div', {}, title('تداخل‌ها'),
    h('p', { class: 'muted' }, 'وقتی دو نفر بدون اتصال یک پرونده را عوض کنند، تغییر هر دو در پرونده می‌نشیند. فقط اگر هر دو یک فیلد را عوض کرده باشند، نوشتهٔ دیرتر می‌ماند و دیگری اینجا منتظر تصمیم شماست: جایگزین شود، یا اگر هر دو درست است، پیش یا پس از متن فعلی بیاید.'),
    r.items.length ? r.items.map(conflictCard) : h('div', { class: 'panel empty' }, 'تداخلی در انتظار تصمیم نیست.'));
}

function conflictCard(x) {
  const [label, route_] = ENTITIES[x.entity] || [x.entity];
  const ch = fieldChooser(x.fields, `الان در پرونده: ${x.now_who || '—'} (${x.now_at || '—'})`, `نوشتهٔ دیگر: ${x.who} (${x.at})`);
  const done = text => { toast(text); route(); conflictBadge(true); };
  return h('section', { class: 'panel conflict' },
    h('header', {}, h('h3', {}, label, ' ', route_ ? h('a', { href: `#/${route_}/${x.id}` }, x.name || '#' + x.id) : h('b', {}, x.name || '#' + x.id)),
      pill('یک فیلد، دو نوشته', 'bad')),
    ch.el,
    h('div', { class: 'row end' },
      h('button', { class: 'btn', onclick: async () => { try { await POST('staff/conflicts/resolve', { rev: x.rev }); done('همان حالت فعلی ماند.'); } catch (e) { fail(e); } } }, 'حالت فعلی درست است'),
      h('button', { class: 'btn primary', onclick: async () => {
        const p = ch.body(); if (!p) return;
        try { await POST('staff/revisions/pick', { rev: x.rev, clash: true, ...p }); done('فیلدهای انتخاب‌شده در پرونده نشست.'); } catch (e) { fail(e); }
      } }, 'ثبت انتخاب‌ها')));
}
