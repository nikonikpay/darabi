// Finds what was meant, not only what was said: the site looks for the exact text, so a sentence is asked for by its telling words and the answers are put in order of nearness here. A new spelling is a word in these tables.
/** What people call a part of a kind; the keys are the site's own categories. */
const PARTS = {
  cpu: ['سی پی یو', 'سیپیو', 'سی پیو', 'پردازنده', 'پردازشگر', 'cpu'], motherboard: ['مادربرد', 'مادر برد', 'مادربورد', 'مادر بورد', 'مین برد', 'motherboard'], ram: ['رم', 'حافظه رم', 'ram'],
  gpu: ['کارت گرافیک', 'کارت گرافیکی', 'گرافیک', 'جی پی یو', 'وی جی ای', 'gpu', 'vga'], ssd: ['اس اس دی', 'اساسدی', 'ان وی ام ای', 'ssd', 'nvme'], hdd: ['هارد', 'هارد دیسک', 'اچ دی دی', 'hdd'], psu: ['پاور', 'منبع تغذیه', 'psu'],
  case: ['کیس', 'case'], cooler: ['کولر', 'خنک کننده', 'واتر کولر', 'واترکولر', 'فن سی پی یو', 'cooler'], fan: ['فن', 'fan'], monitor: ['مانیتور', 'نمایشگر', 'monitor'],
};
/** Names the phone writes in Persian and the shop in English. */
const LATIN = {
  asus: ['ایسوس', 'اسوس', 'ازوس'], acer: ['ایسر'], msi: ['ام اس ای', 'ام اسای'], gigabyte: ['گیگابایت', 'گیگا بایت'], asrock: ['ازراک', 'اسراک'], intel: ['اینتل'], amd: ['ای ام دی'], ryzen: ['رایزن', 'رایزین'], ultra: ['اولترا', 'الترا'], core: ['کور'], nvidia: ['انویدیا'], geforce: ['جیفورس', 'جی فورس'], radeon: ['رادئون', 'رادیون'],
  rtx: ['ار تی ایکس'], gtx: ['جی تی ایکس'], rx: ['ار ایکس'], ti: ['تی ای'], super: ['سوپر'], plus: ['پلاس'], pro: ['پرو'], max: ['مکس'], evo: ['ایوو', 'اوو'], samsung: ['سامسونگ'], kingston: ['کینگستون'], corsair: ['کورسیر', 'کرسیر'], crucial: ['کروشیال'], adata: ['ای دیتا'], 'g.skill': ['جی اسکیل'], lexar: ['لکسار', 'لگزار'],
  western: ['وسترن'], seagate: ['سیگیت'], deepcool: ['دیپ کول', 'دیپکول'], cooler: ['کولر مستر'], noctua: ['نوکتوا', 'ناکتوا'], green: ['گرین'], palit: ['پلیت'], zotac: ['زوتک'], lenovo: ['لنوو', 'لنوا'], hp: ['اچ پی'], dell: ['دل'], apple: ['اپل'], macbook: ['مک بوک'], lg: ['ال جی'], tuf: ['تاف'], rog: ['راگ'], strix: ['استریکس'], prime: ['پرایم'], tb: ['ترابایت', 'ترا'], gb: ['گیگ', 'گیگابایتی'], laptop: ['لپ تاپ', 'لپتاپ'],
};
const flat = s => ' ' + plain(s).replace(/[آأإ]/g, 'ا').replace(/[-/\\()+|*&#]/g, ' ').replace(/(?<= |^)ا?ی ?(?=[3579](?: |$))/g, 'i').replace(/\s+/g, ' ').trim() + ' ';
const byLength = t => Object.entries(t).flatMap(([k, l]) => l.map(w => [flat(w), k])).sort((a, b) => b[0].length - a[0].length), PART_WORDS = byLength(PARTS), LATIN_WORDS = byLength(LATIN);

/** The kind of part a text names, and the text without it. */
function partIn(q) { const s = flat(q), x = PART_WORDS.find(([w]) => s.includes(w)); return x ? { cat: x[1], q: s.replace(x[0], ' ').trim() } : { cat: '', q }; }
/** The words to look for: { w, old } - old is how it was said when w is its English name. Numbers count most, then the longer word. */
function wordsOf(q, people) {
  let s = flat(q); const out = [], put = (w, old) => out.push({ w, old, number: /\d/.test(w), weight: /\d/.test(w) ? 2 : w.length < 2 ? .3 : 1 });
  if (!people) for (const [w, k] of LATIN_WORDS) if (s.includes(w)) { s = s.replace(w, ' '); put(k, w.trim()); }
  s.replace(/([a-z]{2,})(\d{3,})(?= )/g, '$1 $2').split(' ').filter(Boolean).forEach(w => put(w)); return out.sort((a, b) => b.weight - a.weight || b.w.length - a.w.length);
}

/** Letters that sound the same are one, so غلامی is near قلامی. */
const sound = s => s.replace(/[صث]/g, 'س').replace(/[ذضظ]/g, 'ز').replace(/ط/g, 'ت').replace(/ح/g, 'ه').replace(/غ/g, 'ق').replace(/[ئء]/g, 'ی').replace(/ؤ/g, 'و').replace(/ع/g, 'ا').replace(/(.)\1+/g, '$1');
/** 1 for the same text down to 0: how many letters are to be changed, added, left out or swapped. */
function alike(a, b) {
  if (Math.abs(a.length - b.length) > 2) return 0; let p2, p = [...Array(b.length + 1).keys()];
  for (let i = 1; i <= a.length; i++) { const r = [i]; for (let j = 1; j <= b.length; j++) { r[j] = Math.min(p[j] + 1, r[j - 1] + 1, p[j - 1] + (a[i - 1] !== b[j - 1])); if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1]) r[j] = Math.min(r[j], p2[j - 2] + 1); } p2 = p; p = r; }
  return 1 - p[b.length] / Math.max(a.length, b.length);
}
const NUMBERS = ['number', 'service_no', 'invoice_no', 'sku'], FIELDS = [...NUMBERS, 'name', 'title', 'device', 'deviceText', 'device_serial', 'brand', 'categoryText', 'customer_name', 'customer_mobile', 'mobile', 'mobile2', 'phone', 'national_id', 'vendor_name', 'part_name', 'serial', 'ref', 'who', 'body'];
const isNumber = (x, n) => NUMBERS.some(k => x[k] && (nums(x[k]) === n || plain(x[k]) === n));
/** How near a record is to the words, 0 to 1. `sure(word)`: what the site's own search says of it (it also reads what the list does not show: parts, complaints). */
function nearness(x, words, cat, sure) {
  const hay = FIELDS.map(k => x[k]).concat(x.mobiles || []).filter(Boolean).map(flat).join(''), tokens = hay.split(' ').filter(Boolean); let got = 0, all = 0;
  if (cat) { all++; got += x.category === cat || PART_WORDS.some(([w, k]) => k === cat && hay.includes(w)) ? 1 : x.category === 'other' ? .5 : 0; }
  for (const t of words) {
    let s = sure(t);
    for (const w of [t.w, t.old].filter(Boolean).map(y => flat(y).trim())) {
      if (hay.includes(' ' + w + ' ')) s = 1; else if (hay.includes(' ' + w)) s = Math.max(s, .9); else if (w.length > 1 && hay.includes(w)) s = Math.max(s, .75);
      else for (const o of tokens) { const n = t.number ? (w.length > 2 && /\d/.test(o) ? Math.max(alike(w, o), alike(nums(w), nums(o)) - Math.min(.05, Math.abs(nums(w) - nums(o)) / nums(w))) : 0) : w.length > 2 ? alike(sound(w), sound(o)) : 0; if (n >= .6) s = Math.max(s, n * .8); }
    }
    all += t.weight; got += t.weight * s;
  }
  return all ? got / all : 0;
}

const LISTS = { customers: 'customer', jobs: 'job', builds: 'build', products: 'product', purchases: 'purchase', ships: 'ship', shortages: 'shortage', tasks: 'task' }, SURE = .85;
/** What the site is asked for one reading, the likeliest first. A number not found is asked for again without its last, then its first digit; a word by its halves: one wrong letter leaves the other half right.
 * ponytail: the site gives 50 rows for a half of a word, newest first; with thousands of customers a misspelt old one may be missed - then the site itself has to rank. */
function questions(place, q, words) {
  const n = /^(?:r-?)?(\d+)$/.exec(q), out = [];
  if (n && n[1].length < 8) { const r = !place || place === 'jobs', d = n[1]; out.push(...(place === 'jobs' ? ['R-' + d, d] : r ? [d, 'R-' + d] : [d])); if (d.length > 2) out.push((r ? 'R-' : '') + d.slice(0, -1), d.slice(1)); return out; }
  const said = words.some(t => t.old) ? (t => { for (const [w, k] of LATIN_WORDS) t = t.replace(w, ' ' + k + ' '); return t.replace(/\s+/g, ' ').trim(); })(flat(q)) : q, long = words.filter(t => t.w.length > 1);
  out.push(said, ...long.map(t => t.w), ...long.filter(t => t.old).map(t => t.old), ...long.filter(t => !t.old && !t.number && t.w.length > 3).flatMap(t => { const m = t.w.length >> 1; return [t.w.slice(m), t.w.slice(0, m)]; })); return out;
}
/** The records nearest to what was said, the nearest first: [{ kind, x, score, exact }]. `c`: { place (a list's name or ''), qs: readings, cat, status }. It stops asking at the first sure answer and never asks more than `most` times. */
async function nearest(c, most = 4) {
  const reads = c.qs.map(q => { const words = wordsOf(q, c.place === 'customers'); return { q, words, ask: q ? questions(c.place, q, words) : [''] }; }), asked = new Set(), found = new Map(); let left = most;
  if (c.cat) reads.forEach(r => r.ask.splice(1, 0, ''));   // not there by its number: the others of its kind, one question, put in order here
  const ask = async (list, q) => {
    const r = await recent(list ? 'staff/' + list + qs({ q, status: c.status, category: list === 'products' && !q ? c.cat : '', box: list === 'tasks' ? 'all' : '', per: 50 }) : 'staff/find' + qs({ q }));
    if (c.cat && !q && r.total <= 50) left = 0;   // the whole kind has been seen
    (list ? [[LISTS[list], r.items]] : [['customer', r.customers], ['build', r.builds], ['job', r.jobs]]).forEach(([kind, l]) => l.forEach(x => { const k = kind + x.id, o = found.get(k) || { kind, x, by: [] }; o.by.push(q); found.set(k, o); }));
  };
  const rank = () => [...found.values()].map(o => {
    const by = o.by.map(b => flat(b)), score = Math.max(...reads.map(r => nearness(o.x, r.words, c.cat, t => by.some(b => b.includes(' ' + t.w + ' ') || t.old && b.includes(' ' + t.old + ' ')) ? (t.number && t.w.length < 6 && o.kind !== 'customer' ? .6 : .86) : 0)));
    return { kind: o.kind, x: o.x, score, exact: reads.some(r => /^(r-?)?\d+$/.test(r.q) && (isNumber(o.x, nums(r.q)) || isNumber(o.x, r.q))) };
  }).sort((a, b) => b.exact - a.exact || b.score - a.score);
  for (let i = 0; left > 0 && i < 9; i++) for (const r of reads) {
    const q = r.ask[i]; if (q === undefined || asked.has(q) || !c.place && q.length < 2 || !left) continue; asked.add(q); left--; await ask(c.place, q);
    const top = rank()[0]; if (top && (top.exact || top.score >= SURE && !reads.some(y => /^(r-?)?\d{1,5}$/.test(y.q) && !['customer', 'product'].includes(top.kind)))) left = 0;
  }
  const all = rank(), best = all.length ? all[0].score : 0; return all.filter(o => o.exact || o.score >= Math.max(.4, best * .7)).slice(0, 20);
}
/** The one that was meant, when there is no doubt: its number, or clearly nearer than the next. */
function theOne(l) { const sure = l.filter(o => o.exact); if (sure.length) return sure.length === 1 ? sure[0] : null; return l.length && l[0].score >= SURE && (!l[1] || l[0].score - l[1].score >= .15) ? l[0] : null; }
const nearCard = (o, form) => o.kind === 'customer' && form ? card(`#/${form}?cid=${o.x.id}`, o.x.name || 'بی‌نام', lat(o.x.mobile)) : o.kind === 'shortage' ? card('#/shortages' + qs({ status: 'all', q: o.x.name }), o.x.qty + ' × ' + o.x.name, o.x.customer_name, o.x.who) : ({ customer: custCard, job: jobCard, build: buildCard, product: productCard, purchase: purchaseCard, ship: shipCard, task: taskCard })[o.kind](o.x);
/** The nearest ones to choose from. */
async function viewNear(q) {
  const l = await nearest({ place: q.get('in') || '', qs: (q.get('q') || '').split('|'), cat: q.get('cat') || '', status: q.get('status') || '' });
  return h('div', {}, head('نزدیک‌ترین‌ها'), h('p', { class: 'muted' }, q.get('form') ? 'کدام مشتری؟' : 'کدام را می‌خواستید؟', ' «', q.get('say') || q.get('q'), '»'), h('div', { class: 'cards' }, l.length ? l.map(o => nearCard(o, q.get('form'))) : h('p', { class: 'muted empty' }, 'چیزی نزدیک به این پیدا نشد.')));
}
