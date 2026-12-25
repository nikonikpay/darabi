// node src/Mazesta.Phone/voice-test.js - what each sentence is taken to ask for.
const fs = require('fs'), path = require('path'), vm = require('vm'), assert = require('assert');
const ui = fs.readFileSync(path.join(__dirname, '../Mazesta.Desk/wwwroot/js/ui.js'), 'utf8').match(/const digits = .*/)[0];
const www = f => fs.readFileSync(path.join(__dirname, 'www', f), 'utf8');
// a small shop, searched as the site does it: the text as it is, anywhere in a record; the site also reads what its lists do not show (parts, complaint)
const shop = {
  customers: ['علی رضایی', 'محمدعلی رضایی', 'سعید غلامی', 'مریم کاظمی', 'رضا محمودی', 'علی احمدی'].map((name, i) => ({ id: i + 1, name, mobile: '0912000' + (1111 * (i + 1)), mobiles: [] })),
  jobs: [['R-3577', 'ASUS TUF F15', 'علی رضایی'], ['R-3570', '', 'سعید غلامی'], ['R-3757', 'Lenovo Legion', 'مریم کاظمی'], ['R-8', '', 'علی احمدی'], ['R-18', '', 'رضا محمودی']].map(([number, device, customer_name], i) => ({ id: i + 1, number, device, customer_name, customer_mobile: '09350003577', complaint: i === 2 ? 'صفحه آبی می‌دهد' : '' })),
  builds: [['140510077', 'Ryzen 7 9700X', 'رضا محمودی']].map(([number, title, customer_name], i) => ({ id: i + 1, number, title, customer_name, parts: 'RTX 5070 Ti' })),
  products: [['Intel Core Ultra 7 270K Plus', 'cpu'], ['Intel Core i7-14700K', 'cpu'], ['AMD Ryzen 7 9700X', 'cpu'], ['ASUS ROG Strix RTX 5090', 'gpu'], ['Gigabyte RTX 5070 Ti', 'gpu'], ['Noctua NH-D15 270mm', 'cooler'], ['Samsung 990 Pro 2TB', 'ssd'], ['Corsair RM850x', 'psu'], ['Intel Core Ultra 9 285K', 'cpu'], ['Intel Core Ultra 7 270K', 'cpu']].map(([name, category], i) => ({ id: i + 1, name, category, stock: 1 })),
  purchases: [], ships: [], shortages: [], tasks: [],
};
let questionsAsked = 0; const site = async p => {
  questionsAsked++; const [at, s] = p.replace('staff/', '').split('?'), u = new URLSearchParams(s), q = (u.get('q') || '').toLowerCase(), hit = l => shop[l].filter(x => (!q || Object.entries(x).some(([k, v]) => !['id', 'category'].includes(k) && String(v).toLowerCase().includes(q))) && (!u.get('category') || x.category === u.get('category')));
  if (at === 'find') return { customers: hit('customers').slice(0, 8), builds: hit('builds').slice(0, 8), jobs: hit('jobs').slice(0, 8) }; const items = hit(at); return { total: items.length, items };
};
const env = { URLSearchParams, recent: site, S: { cfg: { jobStatuses: {}, buildStatuses: {} } }, can: () => true, seesStock: () => true, went: '', toasts: [], toast: t => env.toasts.push(t), scanOpen() { } }; env.go = to => { env.went = to; };
const { run, obey } = vm.runInNewContext(ui + '\n' + www('stock.js').match(/const nums = .*/)[0] + '\n' + www('phone.js').match(/const qs = .*/)[0] + '\n' + www('voice.js') + '\n' + www('near.js') + '\n({ run: voiceCommand, obey })', env);
const st = { jobs: { received: 'پذیرش شد', diagnosing: 'در حال بررسی', waiting_part: 'منتظر قطعه', ready: 'آماده تحویل', delivered: 'تحویل شد' }, builds: { queue: 'در صف اسمبل', assembling: 'در حال اسمبل', testing: 'در حال تست' } };
const cases = [
  ['مشتری علی رضایی رو بیار', 'customers', false, '', 'علی رضایی'], ['اطلاعات مشتری ۰۹۱۲ ۱۲۳ ۴۵۶۷ را نشان بده', 'customers', false, '', '09121234567'], ['مشتری‌ها رو باز کن', 'customers', false, '', ''], ['مشتريهامونو بيار', 'customers', false, '', ''],
  ['فرم مشتری جدید', 'customers', true, '', ''], ['یه مشتری تازه ثبت کن', 'customers', true, '', ''], ['فرم پذیرش رو بیار', 'job/new', true, '', ''], ['پذیرش سرویس برای علی رضایی', 'job/new', false, '', 'علی رضایی'],
  ['سرویس‌های آماده تحویل', 'jobs', false, 'ready', ''], ['سرویس های آماده رو نشون بده', 'jobs', false, 'ready', ''], ['سرویس‌های منتظر قطعه', 'jobs', false, 'waiting_part', ''], ['سرویس شماره ۱۴۰۵', 'jobs', false, '', '1405'], ['سرویس شماره R-8', 'jobs', false, '', 'r-8'], ['سرویس‌های رضایی', 'jobs', false, '', 'رضایی'],
  ['سیستم‌های نو', 'builds', false, '', ''], ['سیستم نو', 'builds', true, '', ''], ['سیستم‌های در حال تست', 'builds', false, 'testing', ''],
  ['درخواست‌هامونو بیار برامون', 'shortages', false, '', ''], ['درخواست‌هامون', 'shortages', false, '', ''], ['درخواستهامونو', 'shortages', false, '', ''], ['درخواستامون', 'shortages', false, '', ''], ['درخواست قطعه جدید', 'shortages', true, '', ''],
  ['فاکتور خرید جدید', 'purchases', true, '', ''], ['فاکتورهای خرید', 'purchases', false, '', ''], ['ثبت فاکتور خرید', 'purchases', true, '', ''], ['فاکتور ۱۴۰۵۱۰۰۷۷', 'purchases', false, '', '140510077'], ['موجودی SSD سامسونگ', 'products', false, '', 'ssd سامسونگ'],
  ['کارهای من', 'tasks', false, '', ''], ['کارامو بیار', 'tasks', false, '', ''], ['گارانتی', 'ships', false, '', ''], ['اسکن کن', 'scan', false, '', ''], ['علی رضایی', null, false, '', 'علی رضایی'], ['۰۹۱۲ ۱۲۳ ۴۵۶۷', null, false, '', '09121234567'], ['مشتری کارگر', 'customers', false, '', 'کارگر'], ['', null, false, '', ''],
  ['فرم 3577 رو بیار', null, false, '', '3577'], ['فرم سرویس ۳۵۷۷', 'jobs', false, '', '3577'], ['فرم سرویس رضایی', 'jobs', false, '', 'رضایی'], ['قطعه سی پی یو 270 رو بهم نشون بده', 'products', false, '', 'سی پی یو 270'],
  ['سرویس سه هزار و پانصد و هفتاد و هفت', 'jobs', false, '', '3577'], ['سرویس سه پنج هفت هفت', 'jobs', false, '', '3577'], ['مشتری صفر نهصد و دوازده صد و بیست و سه چهل و پنج شصت و هفت', 'customers', false, '', '09121234567'], ['مشتری هزار جریبی', 'customers', false, '', 'هزار جریبی'],
];
// what opens, or for a list to choose from what stands first in it; the last number: the most questions the site may be asked
const near = [
  ['فرم 3577 رو بیار', '#/job/1', 1], ['فرم R-3577', '#/job/1', 1], ['سرویس 3577', '#/job/1', 1], ['پذیرش 3577', '#/job/1', 1], ['سرویس ۸', '#/job/4', 1], ['سرویس 3578', ['job', 1], 4], ['فرم 3578', ['job', 1], 4],
  ['قطعه سی پی یو 270 رو بهم نشون بده', ['product', 1], 1], ['سی پی یو 270 پلاس', '#/product/1', 3], ['سی پی یو 280', ['product', 9], 2], ['سی پی یو 9700', '#/product/3', 1], ['پردازنده رایزن 9700', '#/product/3', 2], ['کارت گرافیک ایسوس 5090', '#/product/4', 2], ['سی پی یو ها رو نشون بده', '#/products?category=cpu', 1], ['قیمت ۵۰۷۰ تی آی', '#/product/5', 2], ['قطعه آی 7 14700', '#/product/2', 2], ['سامسونگ 990', '#/product/7', 4],
  ['مشتری علی رضایی', ['customer', 1], 1], ['مشتری قلامی', ['customer', 3], 4], ['مشتری کاضمی', ['customer', 4], 4], ['مشتری رضایی علی', ['customer', 1], 3], ['سرویس ایسوس رضایی', '#/job/1', 3], ['پذیرش سرویس برای غلامی', '#/job/new?cid=3', 1], ['سرویس صفحه آبی', '#/job/3', 2], ['مشتری زرتشت خسروپور', 'none', 4], ['کالا بیسکویت', 'none', 4],
];
let bad = 0;
for (const [say, place, form, status, q] of cases) { const r = run(say, st), got = [r.place ? r.place.go : null, r.form, r.status, r.q]; try { assert.deepStrictEqual(JSON.stringify(got), JSON.stringify([place, form, status, q])); } catch (e) { bad++; console.log('FAIL', say, got); } }
(async () => {
  for (const [say, to, most] of near) {
    env.went = ''; env.toasts = []; questionsAsked = 0; await obey([say]); let got = env.went || 'none'; const n = questionsAsked;
    if (Array.isArray(to) && got.startsWith('#/near')) { const u = new URLSearchParams(got.split('?')[1]), l = await vm.runInContext('nearest', env)({ place: u.get('in') || '', qs: u.get('q').split('|'), cat: u.get('cat') || '' }); got = [l[0].kind, l[0].x.id]; }
    if (JSON.stringify(got) !== JSON.stringify(to) || n > most) { bad++; console.log('FAIL', say, got, n + ' questions'); }
  }
  console.log(bad ? bad + ' failed' : 'ok ' + (cases.length + near.length)); process.exit(bad ? 1 : 0);
})();
