// node src/Mazesta.Phone/voice-test.js - what each sentence is taken to ask for.
const fs = require('fs'), path = require('path'), vm = require('vm'), assert = require('assert');
const ui = fs.readFileSync(path.join(__dirname, '../Mazesta.Desk/wwwroot/js/ui.js'), 'utf8').match(/const digits = .*/)[0];
const run = vm.runInNewContext(ui + '\n' + fs.readFileSync(path.join(__dirname, 'www/voice.js'), 'utf8') + '\nvoiceCommand', {});
const st = { jobs: { received: 'پذیرش شد', diagnosing: 'در حال بررسی', waiting_part: 'منتظر قطعه', ready: 'آماده تحویل', delivered: 'تحویل شد' }, builds: { queue: 'در صف اسمبل', assembling: 'در حال اسمبل', testing: 'در حال تست' } };
const cases = [
  ['مشتری علی رضایی رو بیار', 'customers', false, '', 'علی رضایی'], ['اطلاعات مشتری ۰۹۱۲ ۱۲۳ ۴۵۶۷ را نشان بده', 'customers', false, '', '09121234567'], ['مشتری‌ها رو باز کن', 'customers', false, '', ''], ['مشتريهامونو بيار', 'customers', false, '', ''],
  ['فرم مشتری جدید', 'customers', true, '', ''], ['یه مشتری تازه ثبت کن', 'customers', true, '', ''], ['فرم پذیرش رو بیار', 'job/new', true, '', ''], ['پذیرش سرویس برای علی رضایی', 'job/new', false, '', 'علی رضایی'],
  ['سرویس‌های آماده تحویل', 'jobs', false, 'ready', ''], ['سرویس های آماده رو نشون بده', 'jobs', false, 'ready', ''], ['سرویس‌های منتظر قطعه', 'jobs', false, 'waiting_part', ''], ['سرویس شماره ۱۴۰۵', 'jobs', false, '', '1405'], ['سرویس شماره R-8', 'jobs', false, '', 'r-8'], ['سرویس‌های رضایی', 'jobs', false, '', 'رضایی'],
  ['سیستم‌های نو', 'builds', false, '', ''], ['سیستم نو', 'builds', true, '', ''], ['سیستم‌های در حال تست', 'builds', false, 'testing', ''],
  ['درخواست‌هامونو بیار برامون', 'shortages', false, '', ''], ['درخواست‌هامون', 'shortages', false, '', ''], ['درخواستهامونو', 'shortages', false, '', ''], ['درخواستامون', 'shortages', false, '', ''], ['درخواست قطعه جدید', 'shortages', true, '', ''],
  ['فاکتور خرید جدید', 'purchases', true, '', ''], ['فاکتورهای خرید', 'purchases', false, '', ''], ['ثبت فاکتور خرید', 'purchases', true, '', ''], ['فاکتور ۱۴۰۵۱۰۰۷۷', 'purchases', false, '', '140510077'], ['موجودی SSD سامسونگ', 'products', false, '', 'ssd سامسونگ'],
  ['کارهای من', 'tasks', false, '', ''], ['کارامو بیار', 'tasks', false, '', ''], ['گارانتی', 'ships', false, '', ''], ['اسکن کن', 'scan', false, '', ''], ['علی رضایی', null, false, '', 'علی رضایی'], ['۰۹۱۲ ۱۲۳ ۴۵۶۷', null, false, '', '09121234567'], ['مشتری کارگر', 'customers', false, '', 'کارگر'], ['', null, false, '', ''],
];
let bad = 0;
for (const [say, place, form, status, q] of cases) { const r = run(say, st), got = [r.place ? r.place.go : null, r.form, r.status, r.q]; try { assert.deepStrictEqual(JSON.stringify(got), JSON.stringify([place, form, status, q])); } catch (e) { bad++; console.log('FAIL', say, got); } }
console.log(bad ? bad + ' failed' : 'ok ' + cases.length); process.exit(bad ? 1 : 0);
