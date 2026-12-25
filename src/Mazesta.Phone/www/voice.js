// Spoken (or typed) commands: rules over the phrases below, no AI service. A command only opens a page or a form; it never saves. A new way of asking is a word in this table.
const PHRASES = {
  // go: the list, form: the new form, find: what the rest of the words is looked up in, area: the right it needs. A longer phrase beats a shorter one at the same place.
  places: [
    { say: ['مشتری', 'مشتریان', 'خریدار'], go: 'customers', form: 'customer/new', find: 'customers', area: 'customers' },
    { say: ['پذیرش', 'پذیرش سرویس', 'پذیرش دستگاه'], go: 'job/new', form: 'job/new', find: 'jobs', area: 'jobs', person: true },
    { say: ['سرویس', 'تعمیر', 'تعمیری', 'تعمیرات', 'دستگاه', 'لپ تاپ', 'لپتاپ'], go: 'jobs', form: 'job/new', find: 'jobs', area: 'jobs' },
    { say: ['سیستم', 'سیستم های نو', 'سیستمهای نو', 'کامپیوتر', 'اسمبل', 'فاکتور فروش'], go: 'builds', form: 'build/new', find: 'builds', area: 'builds' },
    { say: ['فاکتور'], go: 'purchases', form: 'purchase/new', find: '', area: 'stock' },
    { say: ['فاکتور خرید', 'فاکتور های خرید', 'فاکتورهای خرید', 'خرید', 'خرید انبار'], go: 'purchases', form: 'purchase/new', find: 'purchases', area: 'stock' },
    { say: ['درخواست', 'درخواست قطعه', 'درخواست خرید', 'کسری', 'کسری انبار', 'کمبود'], go: 'shortages', form: 'shortages?new=1', find: 'shortages' },
    { say: ['گارانتی', 'ارسال به گارانتی', 'وارانتی'], go: 'ships', form: 'ship/new', find: 'ships', area: 'ships' },
    { say: ['کالا', 'محصول', 'محصولات', 'انبار', 'موجودی', 'قیمت', 'قطعه', 'قطعات'], go: 'products', form: 'product/new', find: 'products', area: 'goods' },
    { say: ['کار', 'وظیفه', 'وظایف', 'نوبت من'], go: 'tasks', find: 'tasks' },
    { say: ['خانه', 'صفحه اصلی', 'صفحه اول'], go: '' },
    { say: ['اسکن', 'بارکد', 'دوربین', 'کیو آر'], go: 'scan' },
  ],
  fresh: ['تازه', 'جدید', 'نو', 'ثبت', 'اضافه', 'بساز', 'ایجاد', 'فرم'],
  skip: ('باز بازش کن کنید کنیم بیار بیارش بیارید برام برامون برای من ما مون نشون نشان بده بدید رو را لطفا لطفن میخوام میخواهم می خوام خواهم ببینم ببینیم پیدا پیداش بگرد دنبال جستجو جست جو اطلاعات اطلاعاتش مشخصات پرونده صفحه لیست فهرست همه همه‌ی کل ها های هایی هام هامون هامونو هایمان هاشون هارو هاش هستند هست است چیه کیه چنده چقدره ' +
    'چی کی شماره شمارهٔ موبایل تلفن سریال نام اسم به اسمه با از که یه یک بگو برو تو توی بخش قسمت این اون آن او الان بزن').split(' '),
};
const plain = s => digits(s).replace(/ي|ى/g, 'ی').replace(/ك/g, 'ک').replace(/ۀ|هٔ/g, 'ه').replace(/[\u064B-\u0652\u0654\u0670]/g, '').replace(/[\u200c\u200f\u200e_–.,،؛;:!?؟«»"']|(?<![a-z0-9])-|-(?![a-z0-9])/gi, ' ').replace(/\s+/g, ' ').trim().toLowerCase();
const ENDING = '(?:ها|ا)?(?:یی|ی|مون|یمان|شون|م|ش)?(?:و|رو)?';
const PLACES = PHRASES.places.flatMap(p => p.say.map(w => ({ p, re: new RegExp('(?:^| )(' + plain(w) + ENDING + ')(?= |$)') })));
const FRESH = new Set(PHRASES.fresh.map(plain)), SKIP = new Set(PHRASES.skip.map(plain));

/** What a sentence asks for: { place, form, status, q } - or no place when it only names someone or something. statuses: { jobs: {key: text}, builds: … }, the site's own. */
function voiceCommand(said, statuses) {
  let s = plain(said), at = null;
  for (const x of PLACES) { const m = x.re.exec(s); if (m && (!at || m.index < at.i || m.index === at.i && m[1].length > at.w.length)) at = { p: x.p, i: m.index, w: m[1] }; }
  let status = '';
  if (at) {
    s = (s.slice(0, at.i) + ' ' + s.slice(at.i).replace(at.w, ' ')).replace(/\s+/g, ' ').trim();
    const bare = s.split(' ').filter(w => !SKIP.has(w)).join(' ');
    for (const [k, t] of Object.entries((statuses || {})[at.p.go] || {})) { const n = plain(t); if (bare.length > 2 && (s.includes(n) || n.startsWith(bare))) { status = k; s = s.includes(n) ? s.replace(n, ' ') : ''; break; } }
  }
  let words = s.split(' ').filter(Boolean), form = false;
  if (at) words = words.filter(w => FRESH.has(w) ? (form = true, false) : true);
  words = words.filter(w => !SKIP.has(w)); let q = words.join(' '); if (/^[\d ]+$/.test(q)) q = q.replace(/ /g, '');   // a number is said in groups: 0912 123 4567
  return { place: at && at.p, form: form && !status && !!(at && at.p.form), status, q };
}

const mayGo = a => !a || (a === 'goods' ? seesStock() : can(a));
/** Does what was said. The phone gives a few readings of one sentence: the first that finds something is taken. */
async function obey(readings) {
  const all = readings.map(t => voiceCommand(t, { jobs: S.cfg.jobStatuses, builds: S.cfg.buildStatuses })), c = all.find(x => x.place) || all[0]; if (!c || !c.place && !c.q) return toast('متوجه نشدم؛ مثلاً بگویید «مشتری رضایی» یا «سرویس‌های آماده تحویل».', 'err');
  const p = c.place; if (p && p.go === 'scan') return scanOpen(); if (p && !mayGo(p.area)) return toast('دسترسی این بخش را ندارید.', 'err');
  if (p && (c.form || p.person) && p.form) {
    if (p.area && !can(p.area === 'goods' ? 'stock' : p.area, 2)) return toast('دسترسی ثبت در این بخش را ندارید.', 'err');
    if (['job/new', 'build/new'].includes(p.form) && c.q && can('customers')) { const r = await GET('staff/customers' + qs({ q: c.q, per: 2 })); return r.total === 1 ? go(`#/${p.form}?cid=${r.items[0].id}`) : r.total ? go('#/customers' + qs({ q: c.q })) : (go('#/' + p.form), toast('مشتری «' + c.q + '» پیدا نشد.', 'err')); }
    return go('#/' + p.form);
  }
  if (p && !c.q) return go('#/' + p.go + qs({ status: c.status }));
  if (p && p.find === undefined) return go('#/' + p.go);
  const tries = [...new Map(all.filter(x => x.q && x.place === p).map(x => [x.q, x])).values()].slice(0, 3);
  for (const x of tries) {
    if (p && p.find) {
      const kind = p.find === 'tasks' ? 'task' : { customers: 'customer', jobs: 'job', builds: 'build', purchases: 'purchase', ships: 'ship', products: 'product' }[p.find], r = await GET('staff/' + p.find + qs({ q: x.q, status: x.status, box: p.find === 'tasks' ? 'all' : '', per: 20 })), n = r.items.filter(y => /^\d+$/.test(x.q) && nums(y.number) === x.q);   // "سرویس ۸" is R-8, not all with an 8 in them
      if ((r.total === 1 || n.length === 1) && kind) return go(`#/${kind}/${(n[0] || r.items[0]).id}`); if (r.total) return go('#/' + p.find + qs({ q: x.q, status: x.status || (p.find === 'shortages' ? 'all' : ''), box: p.find === 'tasks' ? 'all' : '' }));
    } else {
      const r = await GET('staff/find' + qs({ q: x.q })), hits = [['customer', r.customers], ['build', r.builds], ['job', r.jobs]].flatMap(([k, l]) => l.map(y => `#/${k}/${y.id}`));
      if (hits.length === 1) return go(hits[0]); if (hits.length) return go('#/' + qs({ q: x.q }));
    }
  }
  toast('«' + c.q + '» پیدا نشد.', 'err');
}
const micBtn = () => h('button', { type: 'button', class: 'mic', 'aria-label': 'فرمان صوتی', onclick: async () => {
  if (!await mayLeave()) return; const said = await bridge.listen();
  if (!said) return toast('این گوشی تشخیص گفتار ندارد؛ فرمان را در جستجوی خانه بنویسید و Enter بزنید.', 'err'); if (said.length) try { await obey(said); } catch (e) { fail(e); }
}, html: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3a3 3 0 00-3 3v6a3 3 0 006 0V6a3 3 0 00-3-3zM5 11a7 7 0 0014 0M12 18v3"/></svg>' });
