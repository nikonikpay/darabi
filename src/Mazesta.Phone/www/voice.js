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
  fresh: ['تازه', 'جدید', 'نو', 'ثبت', 'اضافه', 'بساز', 'ایجاد', 'فرم'], record: ['فرم'],   // record: also what people call a record already there ("فرم 3577")
  skip: ('باز بازش کن کنید کنیم بیار بیارش بیارید برام برامون برای من ما مون نشون نشان بده بدید رو را لطفا لطفن میخوام میخواهم می خوام خواهم ببینم ببینیم پیدا پیداش بگرد دنبال جستجو جست جو اطلاعات اطلاعاتش مشخصات پرونده صفحه لیست فهرست همه همه‌ی کل ها های هایی هام هامون هامونو هایمان هاشون هارو هاش هستند هست است چیه کیه چنده چقدره ' +
    'چی کی شماره شمارهٔ موبایل تلفن سریال نام اسم به اسمه با از که یه یک بگو برو بهم بهمون واسه داره داریم دارند آقا آقای خانم خانوم مهندس دکتر مدل تو توی بخش قسمت این اون آن او الان بزن').split(' '),
};
const plain = s => digits(s).replace(/ي|ى/g, 'ی').replace(/ك/g, 'ک').replace(/ۀ|هٔ/g, 'ه').replace(/[\u064B-\u0652\u0654\u0670]/g, '').replace(/[\u200c\u200f\u200e_–.,،؛;:!?؟«»"']|(?<![a-z0-9])-|-(?![a-z0-9])/gi, ' ').replace(/\s+/g, ' ').trim().toLowerCase();
const ENDING = '(?:ها|ا)?(?:یی|ی|مون|یمان|شون|م|ش)?(?:و|رو)?';
const PLACES = PHRASES.places.flatMap(p => p.say.map(w => ({ p, re: new RegExp('(?:^| )(' + plain(w) + ENDING + ')(?= |$)') })));
const FRESH = new Set(PHRASES.fresh.map(plain)), RECORD = new Set(PHRASES.record.map(plain)), SKIP = new Set(PHRASES.skip.map(plain));

const ONES = { صفر: 0, یک: 1, دو: 2, سه: 3, چهار: 4, پنج: 5, شش: 6, شیش: 6, هفت: 7, هشت: 8, نه: 9, ده: 10, یازده: 11, دوازده: 12, سیزده: 13, چهارده: 14, پانزده: 15, پونزده: 15, شانزده: 16, شونزده: 16, هفده: 17, هجده: 18, هیجده: 18, نوزده: 19, بیست: 20, سی: 30, چهل: 40, پنجاه: 50, شصت: 60, هفتاد: 70, هشتاد: 80, نود: 90, صد: 100, یکصد: 100, دویست: 200, سیصد: 300, چهارصد: 400, پانصد: 500, پونصد: 500, ششصد: 600, شیشصد: 600, هفتصد: 700, هشتصد: 800, نهصد: 900 };
const NUMBER_RUN = new RegExp('(?<= |^)(?:' + Object.keys(ONES).concat('هزار').join('|') + ')(?: (?:و )?(?:' + Object.keys(ONES).concat('هزار').join('|') + '))+(?= |$)', 'g');
/** A number said in words, two or more of them ("سه هزار و پانصد و هفتاد و هفت", "سه پنج هفت هفت"); one alone may be a name. */
const spoken = s => s.replace(NUMBER_RUN, run => {
  let out = '', sum = 0, room = Infinity, any = false; const end = () => { if (any) out += sum; sum = 0; room = Infinity; any = false; };
  for (const w of run.split(' ')) { if (w === 'و') continue; if (w === 'هزار') { if (sum >= 1000) end(); sum = (sum || 1) * 1000; room = 1000; any = true; continue; } const n = ONES[w]; if (n >= room || !n) end(); sum += n; any = true; room = n >= 100 ? 100 : n >= 20 ? 10 : 0; }
  end(); return out;
});

/** What a sentence asks for: { place, form, status, q } - or no place when it only names someone or something. statuses: { jobs: {key: text}, builds: … }, the site's own. */
function voiceCommand(said, statuses) {
  let s = spoken(plain(said)), at = null;
  for (const x of PLACES) { const m = x.re.exec(s); if (m && (!at || m.index < at.i || m.index === at.i && m[1].length > at.w.length)) at = { p: x.p, i: m.index, w: m[1] }; }
  let status = '';
  if (at) {
    s = (s.slice(0, at.i) + ' ' + s.slice(at.i).replace(at.w, ' ')).replace(/\s+/g, ' ').trim();
    const bare = s.split(' ').filter(w => !SKIP.has(w)).join(' ');
    for (const [k, t] of Object.entries((statuses || {})[at.p.go] || {})) { const n = plain(t); if (bare.length > 2 && (s.includes(n) || n.startsWith(bare))) { status = k; s = s.includes(n) ? s.replace(n, ' ') : ''; break; } }
  }
  let words = s.split(' ').filter(Boolean), form = false, record = false;
  words = words.filter(w => RECORD.has(w) ? (record = true, false) : at && FRESH.has(w) ? (form = true, false) : true).filter(w => !SKIP.has(w)); if (at && record && (!words.length || at.p.person)) form = true; let q = words.join(' '); if (/^[\d ]+$/.test(q)) q = q.replace(/ /g, '');   // a number is said in groups: 0912 123 4567
  return { place: at && at.p, form: form && !status && !!(at && at.p.form), status, q };
}

const mayGo = a => !a || (a === 'goods' ? seesStock() : can(a));
/** Does what was said. The phone gives a few readings of one sentence: the first that finds something is taken. */
async function obey(readings) {
  const all = readings.map(t => voiceCommand(t, { jobs: S.cfg.jobStatuses, builds: S.cfg.buildStatuses })), c = all.find(x => x.place) || all[0]; if (!c || !c.place && !c.q) return toast('متوجه نشدم؛ مثلاً بگویید «مشتری رضایی» یا «سرویس‌های آماده تحویل».', 'err');
  const p = c.place; if (p && p.go === 'scan') return scanOpen(); if (p && !mayGo(p.area)) return toast('دسترسی این بخش را ندارید.', 'err');
  const other = (x, cat) => qs({ in: x, q: [...new Set(all.filter(y => y.q && y.place === p).map(y => cat === undefined ? y.q : partIn(y.q).q))].slice(0, 2).join('|'), cat, status: c.status, say: c.q });
  if (p && p.form && (c.form || p.person && !/^(r-)?\d{1,8}$/.test(c.q))) {   // "پذیرش ۳۵۷۷" is a service already there
    if (p.area && !can(p.area === 'goods' ? 'stock' : p.area, 2)) return toast('دسترسی ثبت در این بخش را ندارید.', 'err');
    if (!['job/new', 'build/new'].includes(p.form) || !c.q || !can('customers')) return go('#/' + p.form);
    const l = await nearest({ place: 'customers', qs: [c.q] }), one = theOne(l); if (one) return go(`#/${p.form}?cid=${one.x.id}`); if (l.length) return go('#/near' + other('customers') + '&form=' + p.form); go('#/' + p.form); return toast('مشتری «' + c.q + '» پیدا نشد.', 'err');
  }
  if (p && (!c.q || p.find === undefined)) return go('#/' + p.go + qs({ status: c.status }));
  const ways = lookups(c); let best = null;
  for (const w of ways) {
    const u = new URLSearchParams(other(w.place, w.cat)), l = await nearest({ place: w.place, qs: (u.get('q') || '').split('|'), cat: w.cat, status: c.status }, ways.length === 1 ? 4 : w !== ways[0] && w.place ? 1 : 3); if (!l.length) continue;
    if (w.cat && !u.get('q')) return go('#/products' + qs({ category: w.cat })); if (!best || l[0].score > best.l[0].score) best = { l, at: '#/near?' + u }; if (w.cat || l[0].exact || l[0].score >= SURE) break;
  }
  if (best) { const one = theOne(best.l); return go(one && one.kind !== 'shortage' ? `#/${one.kind}/${one.x.id}` : best.at); }
  toast('چیزی نزدیک به «' + c.q + '» پیدا نشد.', 'err');
}
/** Where a command's words are looked up, one after another until something is near: the list it names; for a part's name the goods; else people, computers and services. */
function lookups(c) {
  const place = c.place ? c.place.find : '', part = partIn(c.q);
  if (part.cat && (place === 'products' || !c.place && seesStock())) return [{ place: 'products', cat: part.cat }].concat(c.place ? [] : { place: '' });
  if (c.place || !seesStock() || /^\d{9,}$/.test(c.q)) return [{ place }]; const goods = { place: 'products' }; return wordsOf(c.q).some(t => t.old) ? [goods, { place }] : [{ place }, goods];
}
const micIcon = () => h('span', { html: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3a3 3 0 00-3 3v6a3 3 0 006 0V6a3 3 0 00-3-3zM5 11a7 7 0 0014 0M12 18v3"/></svg>' });
const micBtn = () => h('button', { type: 'button', class: 'mic', 'aria-label': 'فرمان صوتی', onclick: async () => {
  const said = await bridge.listen();
  if (!said) return toast('این گوشی تشخیص گفتار ندارد؛ فرمان را در جستجوی خانه بنویسید و Enter بزنید.', 'err'); if (said.length) try { await obey(said); } catch (e) { fail(e); }
} }, micIcon());
