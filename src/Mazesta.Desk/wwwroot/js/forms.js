// The print forms people draw themselves (form-edit.js is the page they draw them on). A form is data: rows of cells of blocks. This file knows what each section of the
// program can put on a page and turns a form and a record into that page - the same code for the drawing page, the preview and the paper. Amounts come from the record and from
// print.js's own sums, never from the form; every text is written as text, never as HTML.

/* ---------- what can be printed about each section ----------
 * fields: key → [name, value(record), type]: '' a text, 'fa' a text whose digits follow the page, 'n' a number or code read left to right, 'm' an amount.
 * What must not be on a page is simply not here: buying prices, what the shop itself spent on a service, the customer's name on the card behind the case. */
const FORM_KINDS = {
  invoice: {
    name: 'فاکتور و پیش‌فاکتور', qr: 'no',
    fields: { kind: ['نوع برگه', v => v.kindText], no: ['شماره', v => v.no || '—', 'n'], date: ['تاریخ', v => v.at_j, 'n'], valid: ['اعتبار تا', v => v.kind === 'proforma' ? v.valid_until_j : '', 'n'], title: ['عنوان', v => v.title], customer: ['نام مشتری', v => v.customer_name],
      mobile: ['موبایل مشتری', v => v.customer_mobile, 'n'], national: ['کد ملی مشتری', v => v.customer_national_id, 'n'], address: ['نشانی مشتری', v => v.customer_address, 'fa'], subtotal: ['جمع کل', v => v.subtotal, 'm'], discount: ['تخفیف', v => v.discount || null, 'm'], tax: ['مالیات', v => v.tax || null, 'm'],
      total: ['مبلغ قابل پرداخت', v => v.total, 'm'], words: ['مبلغ به حروف', v => v.total > 0 ? toWords(v.total) + ' تومان' : ''], paid: ['دریافت‌شده', v => v.status === 'final' && v.kind !== 'proforma' ? invoiceMoney(v, { pays: true }, { extra: [] }).paid : null, 'm'],
      left: ['مانده', v => v.status === 'final' && v.kind !== 'proforma' ? invoiceMoney(v, { pays: true }, { extra: [] }).left : null, 'm'], sent: ['تاریخ ارسال', v => v.sent_at_j, 'n'], delivered: ['تاریخ تحویل', v => v.delivered_at_j, 'n'], notes: ['توضیحات نوشته‌شده', v => v.notes] },
    party: v => ['خریدار', [['نام', v.customer_name], ['موبایل', v.customer_mobile, 'n'], ['کد ملی', v.customer_national_id, 'n'], ['نشانی', v.customer_address, 'fa']]],
    items: v => v.items, start: ['row', 'cat', 'desc', 'qty', 'price', 'sum'],
    cols: { row: 1, cat: 1, desc: ['شرح کالا یا خدمت', 'desc', (x, i, N, b) => [h('bdi', {}, x.name), !b.nosub && (x.serials.length || x.warranty_months) ? h('div', { class: 'sub' }, x.warranty_months ? h('span', {}, N.n(x.warranty_months), ' ماه گارانتی') : null, x.serials.length ? h('span', {}, 'سریال: ', serialList(x.serials)) : null) : null]],
      name: 1, qty: 1, price: ['قیمت واحد (تومان)', 'amt', (x, i, N) => N.m(x.unit_price)], sum: ['مبلغ (تومان)', 'amt', (x, i, N) => N.m(x.line_total)], serials: 1, warranty: 1 },
    totals: (v, o, more) => invoiceMoney(v, o, more).rows, pays: (v, o, more) => invoiceMoney(v, o, more).sections, notes: v => v.notes, stamp: invoiceStamp, signs: ['مهر و امضای فروشنده', 'امضای خریدار'],
  },
  assembly: {   // the people who build see no price
    name: 'برگهٔ اسمبل', qr: 'no',
    fields: { no: ['شمارهٔ فاکتور', d => d.no || '—', 'n'], date: ['تاریخ', d => d.date, 'n'], title: ['نام سیستم', d => d.title], customer: ['نام مشتری', d => d.customer.name], mobile: ['موبایل مشتری', d => d.customer.mobile, 'n'], address: ['نشانی مشتری', d => d.customer.address, 'fa'], notes: ['توضیحات نوشته‌شده', d => d.notes] },
    party: d => ['مشتری', [['نام', d.customer.name], ['موبایل', d.customer.mobile, 'n']]], items: (d, more) => d.lines.filter((x, i) => !more.skip.has(i)), start: ['row', 'cat', 'name', 'qty', 'serials', 'tick'],
    cols: { row: 1, cat: 1, name: ['قطعه', 'desc', x => h('bdi', {}, x.name)], qty: 1, serials: 1, tick: 1 }, notes: d => d.notes, signs: ['اسمبل‌کننده', 'کنترل نهایی'],
  },
  receipt: {
    name: 'سرویس (رسید پذیرش، فاکتور سرویس)', qr: 'no',
    fields: { no: ['شمارهٔ پذیرش', j => j.service_no, 'n'], received: ['تاریخ پذیرش', j => j.received_at_j, 'n'], due: ['قول تحویل', j => j.due_at_j, 'n'], closed: ['تاریخ تحویل', j => J.show(j.closed_at), 'n'], status: ['وضعیت', j => j.statusText], customer: ['نام مشتری', j => j.customer_name], mobile: ['موبایل مشتری', j => j.customer_mobile, 'n'],
      device: ['دستگاه', j => j.device], dtype: ['نوع دستگاه', j => j.deviceText], serial: ['سریال دستگاه', j => j.device_serial, 'n'], complaint: ['مشکل اعلام‌شده', j => j.complaint], recv: ['لوازم تحویل‌گرفته‌شده', recvText], recvnote: ['توضیحات لوازم', j => (j.checks || {}).note], diagnosis: ['تشخیص', j => j.diagnosis], work: ['کار انجام‌شده', j => j.work_done],
      invoice: ['شمارهٔ فاکتور', j => j.invoice_no, 'n'], labor: ['هزینهٔ خدمات', j => j.labor_price, 'm'], total: ['مبلغ قابل پرداخت', j => j.total, 'm'], words: ['مبلغ به حروف', j => j.total > 0 ? toWords(j.total) + ' تومان' : ''], paid: ['دریافت‌شده', j => j.pays ? jobPaid(j) : null, 'm'], left: ['مانده', j => j.pays ? j.total - jobPaid(j) : null, 'm'] },
    party: j => ['مشتری', [['نام', j.customer_name], ['موبایل', j.customer_mobile, 'n']]], items: j => j.parts || [], itemsName: 'قطعه‌های به‌کاررفته', start: ['row', 'name', 'qty', 'serials', 'price', 'sum'],
    cols: { row: 1, name: ['قطعه', 'desc', x => h('bdi', {}, x.name)], qty: 1, serials: ['سریال', 'serial', x => x.serial ? serialList([x.serial]) : null], warranty: 1, price: ['قیمت واحد (تومان)', 'amt', (x, i, N) => x.unit_price == null ? null : N.m(x.unit_price)], sum: ['مبلغ (تومان)', 'amt', (x, i, N) => x.unit_price == null ? null : N.m(x.qty * x.unit_price)] },
    totals: (j, o) => j.pays ? [['قطعات', j.parts.reduce((a, p) => a + p.qty * p.unit_price, 0)], ['هزینهٔ خدمات', j.labor_price], j.discount ? ['تخفیف', j.discount] : null, ['مبلغ قابل پرداخت', j.total, 'big'], o.pays ? ['دریافت‌شده', jobPaid(j), 'paid'] : null, o.pays ? [j.total < jobPaid(j) ? 'اضافه‌دریافت (بستانکار)' : 'مانده', Math.abs(j.total - jobPaid(j)), 'left'] : null].filter(Boolean) : [],
    pays: (j, o) => j.pays && j.pays.length ? [h('section', { class: 'pays' }, h('h3', {}, 'دریافتی‌ها'), itemsTable(['تاریخ', 'حساب', 'پیگیری', 'مبلغ (تومان)'], j.pays.map(p => [h('td', {}, numbers(o).n(p.paid_at_j)), h('td', {}, p.account || p.holder || ''), h('td', {}, numbers(o).n(p.tx)), h('td', { class: 'amt' }, numbers(o).m(p.amount))])))] : [],
    notes: () => '', signs: ['امضای تحویل‌دهنده (مشتری)', 'امضای تحویل‌گیرنده'],
  },
  label: {
    name: 'برچسب سیستم و سرویس', qr: 'code',
    fields: { no: ['شماره', d => d.d.number, 'n'], code: ['متن کد QR', d => d.d.qr, 'n'], customer: ['نام مشتری', d => d.r.customer_name], mobile: ['موبایل مشتری', d => d.r.customer_mobile, 'n'], device: ['دستگاه یا سیستم', d => d.r.device || d.r.title], serial: ['سریال دستگاه', d => d.r.device_serial, 'n'], received: ['تاریخ پذیرش', d => d.r.received_at_j, 'n'], due: ['قول تحویل', d => d.r.due_at_j, 'n'],
      sold: ['تاریخ فروش', d => d.r.sold_at_j, 'n'], complaint: ['مشکل اعلام‌شده', d => d.r.complaint], status: ['وضعیت', d => d.r.statusText], invoice: ['شمارهٔ فاکتور', d => d.r.invoice_no, 'n'] },
    lines: d => d.d.lines.filter(l => l.key !== 'service_no' && l.value).map(l => [l.label, l.value]),
  },
  case: {   // stuck on the case for years, anyone can read it: no customer here
    name: 'شناسنامهٔ دستگاه (پشت کیس)', qr: 'code',
    fields: { no: ['شماره', d => d.r.number, 'n'], code: ['نشانی سوابق (کد QR)', d => d.url, 'n'], device: ['دستگاه یا سیستم', d => d.r.device || d.r.title], serial: ['سریال دستگاه', d => d.r.device_serial, 'n'], date: ['تاریخ فروش یا سرویس', d => (d.kind === 'build' ? d.r.sold_at_j : d.r.received_at_j) || '—', 'n'] },
    lines: d => caseParts(d.kind, d.r),
  },
  addr: {
    name: 'برچسب آدرس بسته', qr: 'no',
    fields: { no: ['شمارهٔ فاکتور', d => d.v.no, 'n'], to: ['نام گیرنده', d => d.to.name], mobile: ['موبایل گیرنده', d => d.to.mobile, 'n'], province: ['استان', d => d.to.province], city: ['شهر', d => d.to.city], address: ['نشانی گیرنده', d => d.to.address, 'fa'], postcode: ['کد پستی گیرنده', d => d.to.postcode, 'n'],
      from: ['نام فرستنده', d => d.s.name], fromtel: ['تلفن فرستنده', d => d.s.phone, 'n'], fromaddr: ['نشانی فرستنده', d => d.s.address, 'fa'] },
    party: d => ['گیرنده', [['نام', d.to.name], ['موبایل', d.to.mobile, 'n'], ['نشانی', d.to.address, 'fa'], ['کد پستی', d.to.postcode, 'n']]],
  },
  payment: {
    name: 'رسید دریافت و پرداخت', qr: 'no',
    fields: { kind: ['نوع رسید', p => p.direction === 'in' ? 'رسید دریافت' : 'رسید پرداخت'], no: ['شمارهٔ رسید', p => p.id > 0 ? p.id : '—', 'n'], date: ['تاریخ', p => p.at_j, 'n'], party: ['طرف حساب', p => p.customer_name || p.vendor_name || p.category], amount: ['مبلغ', p => p.amount, 'm'], words: ['مبلغ به حروف', p => toWords(p.amount) + ' تومان'], method: ['روش', p => p.methodText],
      account: ['حساب', p => p.account], via: ['به حساب شخص دیگر', p => p.via_name], tx: ['شمارهٔ پیگیری', p => p.tx, 'n'], invoice: ['بابت فاکتور', p => p.invoice_no, 'n'], chequeno: ['شمارهٔ چک', p => (p.cheque || {}).no, 'n'], chequedue: ['سررسید چک', p => (p.cheque || {}).due_at_j, 'n'], chequestate: ['وضعیت چک', p => (p.cheque || {}).statusText], notes: ['شرح', p => p.notes] },
    party: p => [p.direction === 'in' ? 'دریافت از' : 'پرداخت به', [['نام', p.customer_name || p.vendor_name || p.category]]], notes: p => p.notes, stamp: p => deadPay(p) ? 'چک ' + p.cheque.statusText : '', signs: ['تحویل‌دهنده', 'تحویل‌گیرنده'],
  },
  purchase: {
    name: 'فاکتور خرید', qr: 'no',
    fields: { no: ['شمارهٔ فاکتور', u => u.invoice_no || '—', 'n'], date: ['تاریخ خرید', u => u.bought_at_j || J.show(u.bought_at), 'n'], vendor: ['فروشنده', u => u.vendor_name], due: ['موعد تسویه', u => J.show(u.due_at), 'n'], settled: ['تاریخ تسویه', u => J.show(u.settled_at), 'n'], count: ['تعداد کالا', u => u.items.reduce((a, x) => a + x.qty, 0), 'n'], total: ['جمع خرید', u => buySum(u), 'm'], notes: ['توضیحات نوشته‌شده', u => u.notes] },
    party: u => ['فروشنده', [['نام', u.vendor_name]]], buyer: 'خریدار', items: u => u.items, start: ['row', 'cat', 'name', 'qty', 'serials', 'price', 'sum'],
    // only for those who may see what was paid for the goods
    cols: { row: 1, cat: 1, name: 1, qty: 1, serials: 1, price: ['قیمت خرید (تومان)', 'amt', (x, i, N) => N.m(x.unit_cost), () => S.cfg.costSeen], sum: ['مبلغ (تومان)', 'amt', (x, i, N) => N.m(x.qty * x.unit_cost), () => S.cfg.costSeen] },
    totals: u => buySum(u) == null ? [] : [['جمع خرید', buySum(u), 'big']], notes: u => u.notes, signs: ['تحویل‌دهنده', 'تحویل‌گیرندهٔ انبار'],
  },
  account: {
    name: 'صورت‌حساب', qr: '',
    fields: { name: ['نام', d => d.c.name], mobile: ['موبایل', d => d.c.mobile, 'n'], national: ['کد ملی', d => d.c.national_id, 'n'], address: ['نشانی', d => d.c.address, 'fa'], date: ['تاریخ صورت‌حساب', () => J.show(today()), 'n'], balance: ['مانده', d => Math.abs(d.r.balance), 'm'], state: ['وضعیت حساب', d => accountState(d)] },
    // a seller's account is kept from the other side (its balance is what the shop owes): turned round, so the same words mean the same thing on every statement
    party: d => ['طرف حساب', [['نام', d.c.name], ['موبایل', d.c.mobile, 'n'], ['نشانی', d.c.address, 'fa']]], items: d => d.r.ledger.filter(x => !x.dead).map(x => d.vendor ? Object.assign({}, x, { debit: x.credit, credit: x.debit, balance: -x.balance }) : x), itemsName: 'گردش حساب', start: ['row', 'date', 'text', 'debit', 'credit', 'balance'],
    cols: { row: 1, date: ['تاریخ', 'c', (x, i, N) => N.n(x.at_j)], text: ['شرح', 'desc', x => x.text], debit: ['بدهکار (تومان)', 'amt', (x, i, N) => x.debit ? N.m(x.debit) : null], credit: ['بستانکار (تومان)', 'amt', (x, i, N) => x.credit ? N.m(x.credit) : null], balance: ['مانده (تومان)', 'amt', (x, i, N) => N.m(x.balance)] },
    totals: d => [[accountState(d), Math.abs(d.r.balance), 'big']], notes: () => '', signs: ['مهر و امضای فروشگاه', 'امضای طرف حساب'],
  },
  ship: {
    name: 'ارسال به گارانتی', qr: 'serial',
    fields: { part: ['قطعه', s => s.part_name], serial: ['سریال', s => s.serial, 'n'], problem: ['ایراد', s => s.problem], vendor: ['گارانتی', s => s.vendor_name], sent: ['تاریخ ارسال', s => s.sent_at_j || J.show(s.sent_at), 'n'], tracking: ['شمارهٔ مرسوله', s => s.tracking, 'n'], received: ['تاریخ برگشت', s => s.received_at_j || J.show(s.received_at), 'n'], reply: ['پاسخ گارانتی', s => s.vendor_reply], fix: ['کار انجام‌شده', s => s.fix_notes],
      backpart: ['قطعهٔ برگشتی', s => s.back_part], backserial: ['سریال قطعهٔ برگشتی', s => s.back_serial, 'n'], shelf: ['قفسه', s => s.shelf], customer: ['نام مشتری', s => s.customer_name], ref: ['پرونده', s => s.ref, 'n'], state: ['وضعیت', s => s.stateText] },
    party: s => ['گیرنده (گارانتی)', [['نام', s.vendor_name]]], notes: () => '', signs: ['تحویل‌دهنده', 'تحویل‌گیرنده'],
  },
  product: {
    name: 'برچسب کالا', qr: 'sku',
    fields: { name: ['نام کالا', p => p.name], brand: ['برند', p => p.brand], cat: ['دسته', p => (S.cfg.categories || {})[p.category]], sku: ['پارت‌نامبر / بارکد', p => p.sku, 'n'], price: ['قیمت فروش', p => p.sell_price, 'm'], shop: ['قیمت فروشگاه آنلاین', p => p.shop_price, 'm'], sale: ['قیمت با تخفیف', p => p.shop_sale_price, 'm'], warranty: ['گارانتی (ماه)', p => p.warranty_months, 'n'], wtype: ['نوع گارانتی', p => p.warranty_type] },
  },
};
// the columns most tables have
const FORM_COLS = {
  row: ['ردیف', 'c', (x, i, N) => N.n(i + 1)], cat: ['نوع', 'cat', x => (S.cfg.categories || {})[x.category] || ''], name: ['نام کالا', 'desc', x => h('bdi', {}, x.name)], qty: ['تعداد', 'c', (x, i, N) => N.n(x.qty)],
  serials: ['سریال', 'serial', x => serialList(x.serials || [])], warranty: ['گارانتی (ماه)', 'c', (x, i, N) => N.n(x.warranty_months || '')], tick: ['نصب شد', 'c', () => h('span', { class: 'tickbox' })],
};
/** What every page may carry, whatever it is about. */
const SHOP_FORM_FIELDS = { shop_name: ['نام فروشگاه', 'name'], shop_slogan: ['زیر نام', 'slogan'], shop_phone: ['تلفن فروشگاه', 'phone', 'n'], shop_web: ['وب‌سایت', 'web', 'n'], shop_address: ['نشانی فروشگاه', 'address', 'fa'], shop_postal: ['کد پستی فروشگاه', 'postal', 'n'], shop_nid: ['شناسه / کد ملی فروشگاه', 'nid', 'n'],
  shop_eco: ['کد اقتصادی', 'eco', 'n'], shop_reg: ['شمارهٔ ثبت', 'reg', 'n'], shop_pay: ['اطلاعات واریز', 'pay', 'fa'], shop_foot: ['متن پایین فاکتور', 'foot'], print_date: ['تاریخ چاپ', null, 'n'], print_by: ['چاپ‌کننده', null] };

const jobPaid = j => j.pays.reduce((a, p) => a + p.amount, 0);
const buySum = u => S.cfg.costSeen ? u.items.reduce((a, x) => a + x.qty * (x.unit_cost || 0), 0) : null;
/** Who owes whom, said of the person whose account it is. */
const accountState = d => { const b = d.vendor ? -d.r.balance : d.r.balance; return b > 0 ? 'بدهکار به فروشگاه' : b < 0 ? 'بستانکار از فروشگاه' : 'تسویه'; };

const fieldDef = (kind, k) => {
  const own = FORM_KINDS[kind].fields; if (Object.hasOwn(own, k)) return own[k]; if (!Object.hasOwn(SHOP_FORM_FIELDS, k)) return null;
  const s = SHOP_FORM_FIELDS[k]; return [s[0], k === 'print_date' ? () => J.show(today()) : k === 'print_by' ? () => S.me.name : () => shopInfo()[s[1]], s[2]];
};
const colDef = (kind, k) => { const c = (FORM_KINDS[kind].cols || {})[k]; return c === 1 ? FORM_COLS[k] : c && (!c[3] || c[3]()) ? c : null; };
const formCols = (kind, b) => (b.cols || FORM_KINDS[kind].start.map(k => ({ k }))).filter(c => colDef(kind, c.k));

/* ---------- the forms there are ---------- */
/** The site's, and those kept on this PC alone (made while the site's plugin was older than the forms). */
const allForms = () => ((S.cfg && S.cfg.forms) || []).concat(printCfg().forms);
const formHas = (form, ...types) => form.rows.some(r => r.cells.some(c => c.blocks.some(b => types.includes(b.t) && !(b.t === 'totals' && b.nopays))));
const formsFor = (kind, sub) => allForms().filter(f => FORM_KINDS[f.kind] && f.kind === kind && (kind !== 'invoice' || !f.on.length || f.on.includes(sub)));
/** 'f:' and a number: a drawn form; 's:' and a name: a ready one of this program; anything else is a built-in page of print.js, not a form. */
const formOf = key => key.startsWith('f:') ? allForms().find(f => 'f:' + f.id === key) : key.startsWith('s:') ? seedForm(key) : null;

/* ---------- a form and a record make a page ---------- */
/** `drawing`: for the drawing page, where a part this record has nothing for is still shown, greyed, so it can be picked. Each element knows its part of the form (.block, .cell, .row). */
function formSheet(form, d, more, drawing) {
  const o = form.page, N = numbers(o), K = FORM_KINDS[form.kind], shop = shopInfo();
  const show = (v, type) => v == null || v === '' ? null : type === 'm' ? [N.m(v), ' تومان'] : type === 'n' ? /[a-z]/i.test(v) ? h('span', { class: 'n' }, String(v)) : N.n(v) : type === 'fa' ? N.fa(v) : String(v);
  const rowsOf = list => list.map(x => [x[0], show(x[1], x[2])]), color = c => c === 'pc' ? 'var(--pc)' : c, none = t => drawing ? h('span', { class: 'fnone' }, t) : null;
  const make = {
    field: b => {
      const f = fieldDef(form.kind, b.k); if (!f) return none('این مشخصه دیگر وجود ندارد'); const v = show(f[1](d), f[2]); if (v == null && !drawing) return null;
      return [b.nolabel ? null : h('span', { class: 'fl' }, (b.label || f[0]) + ':'), h('span', { class: 'fv' }, v == null ? none(b.nolabel ? '«' + f[0] + '» خالی است' : 'خالی') : v)];
    },
    text: b => b.text ? h('span', { class: 'fv' }, b.text) : none('متن را بنویسید'),
    image: b => b.src ? h('img', { src: b.src, alt: '', style: 'height:' + (b.h || 20) + 'mm' }) : none('تصویری انتخاب نشده'),
    logo: b => shop.logo ? h('img', { src: shop.logo, alt: '', style: 'height:' + (b.h || 16) + 'mm' }) : none('لوگو (در «سرفاکتور» انتخاب نشده)'),
    line: b => h('div', { style: 'border-top:' + (b.h || .4) + 'mm solid ' + (color(b.c) || 'currentColor') }),
    space: b => h('div', { style: 'height:' + (b.h || 5) + 'mm' }),
    qr: b => { const f = fieldDef(form.kind, b.k || K.qr), v = f && f[1](d); return v ? h('div', { class: 'fqr', style: `width:${b.h || 20}mm;height:${b.h || 20}mm`, html: qrSvg(v) }) : none('کد QR (این برگه چیزی برای آن ندارد)'); },
    seller: b => sellerBox(o, b.label || K.buyer),
    party: b => { if (!K.party) return none('این برگه طرف حساب ندارد'); const p = K.party(d); return box(b.label || p[0], rowsOf(p[1])); },
    items: b => {
      if (!K.items) return none('این برگه جدول ندارد'); const cols = formCols(form.kind, b), rows = K.items(d, more); if (!rows.length && !drawing) return null;
      return itemsTable(cols.map(c => c.label || colDef(form.kind, c.k)[0]), rows.map((x, i) => cols.map(c => { const def = colDef(form.kind, c.k); return h('td', { class: def[1] }, def[2](x, i, N, b)); })));
    },
    totals: b => { const rows = K.totals ? K.totals(d, Object.assign({}, o, { pays: !b.nopays }), more) : []; return rows.length ? totalsBox(o, rows) : none('جمع مبلغ‌ها (این برگه ندارد)'); },
    pays: () => { const list = K.pays ? K.pays(d, Object.assign({}, o, { pays: true }), more).filter(Boolean) : []; return list.length ? list : none('دریافتی‌ها (این برگه دریافتی ندارد)'); },
    notes: b => { const own = K.notes && K.notes(d), el = noteBlock({ notes: true }, (own ? [own] : []).concat(more.notes)); if (el && b.label) el.querySelector('h3').textContent = b.label; return el || none('توضیحات (این برگه توضیحی ندارد)'); },
    signs: b => h('div', { class: 'sign' }, (b.names || K.signs || ['امضا']).map(t => h('span', {}, t))),
    lines: b => { const list = K.lines ? K.lines(d) : []; return list.length ? h('div', { class: 'flines' }, list.map(x => h('div', {}, b.nolabel ? null : h('span', { class: 'fl' }, x[0] + ':'), h('bdi', { class: 'fv' }, x[1])))) : none('فهرست مشخصات خالی است'); },
  };
  const block = b => {
    const inner = make[b.t] && make[b.t](b); if (inner == null) return null;
    const el = h('div', { class: ['fb', 'fb-' + b.t, b.b ? 'fbold' : '', b.stack ? 'fstack' : '', b.bd ? 'fbd' : '', b.bg ? 'fbg' : '', b.a ? 'fa-' + b.a : ''].filter(Boolean).join(' ') }, inner);
    if (b.size) el.style.fontSize = b.size + 'em'; if (b.c) el.style.color = color(b.c); if (b.bg) el.style.background = color(b.bg);
    el.block = b; return el;
  };
  const line = r => {
    const cells = r.cells.map(c => { const el = h('div', { class: 'fcell' }, c.blocks.map(block)); el.cell = c; return el; });
    if (!drawing && cells.every(c => !c.firstChild)) return null;   // nothing of this row is known for this record: it leaves no gap
    const el = h('div', { class: 'frow' + (r.cells.length > 1 ? ' fmany' : '') }, cells); if (r.cells.length > 1) el.style.gridTemplateColumns = r.cells.map(c => `minmax(0,${c.w}fr)`).join(' ');
    el.row = r; return el;
  };
  // a void or unfinished paper says so on every form: that is not the drawer's choice
  const stamp = K.stamp && K.stamp(d), node = h('div', { class: 'sheet form' }, stamp ? h('div', { class: 'stamp' }, stamp) : null, form.rows.map(line)); node.style.gap = o.gap + 'mm';
  return node;
}

/* ---------- where a new form starts ---------- */
/** The built-in pages each section already has, and the ready forms: what a new form may be started from. The first is offered first. */
const SEEDS = { invoice: ['full', 'a5'], assembly: ['assembly'], receipt: ['receipt', 's:service'], label: ['label'], case: ['case'], addr: ['addr'], payment: ['s:payment'], purchase: ['s:purchase'], account: ['s:account'], ship: ['s:ship'], product: ['s:product'] };
const SEED = (() => {
  const B = (t, o) => Object.assign({ t }, o), F = (k, o) => B('field', Object.assign({ k }, o)), row = (...cells) => ({ cells: cells.map(c => ({ w: c[0], blocks: c.slice(1).filter(Boolean) })) }), cols = (...k) => k.filter(Boolean).map(x => ({ k: x }));
  const big = { b: 1, size: 1.35, a: 'center' }, name = F('kind', Object.assign({ nolabel: 1 }, big)), words = text => B('text', Object.assign({ text }, big)), sign = row([100, B('signs')]), foot = row([100, F('shop_foot', { nolabel: 1, a: 'center', size: .9 })]);
  /** A page's heading: the shop at one side, the paper's name in the middle, its numbers at the other side. */
  const head = (title, ...meta) => [row([38, B('logo', { h: 14 }), F('shop_name', { nolabel: 1, b: 1, size: 1.6, c: 'pc' }), F('shop_slogan', { nolabel: 1, size: .88 })], [28, title], [34, ...meta]), row([100, B('line', { h: .8, c: 'pc' })])];
  const look = (o, extra) => { const p = { paper: 'A4', w: 210, h: 297, margin: 10, gap: 2.5, size: 10, land: false, fa: true, font: '', color: '#14533c' }; for (const k of Object.keys(p)) if (o && o[k] != null) p[k] = o[k]; return Object.assign(p, extra); };
  const sticker = (key, gap) => look(sheetOpts(key), { paper: 'custom', margin: 3, gap });
  const invoice = key => () => {
    const o = sheetOpts(key), sides = [o.seller ? [53, B('seller')] : null, o.buyer ? [47, B('party')] : null].filter(Boolean);
    return { kind: 'invoice', page: look(o), rows: [...head(name, o.no && F('no'), F('date'), F('valid')), ...(sides.length ? [row(...sides)] : []), row([100, B('items', Object.assign({ cols: cols('row', o.cat && 'cat', 'desc', 'qty', 'price', 'sum') }, o.serials || o.warranty ? {} : { nosub: 1 }))]),
      row([62, o.words && F('words'), o.pays && B('pays'), o.pay && F('shop_pay'), o.notes && B('notes')], [38, B('totals', o.pays ? {} : { nopays: 1 })]), ...(o.sign ? [sign] : []), foot] };
  };
  return {
    full: invoice('full'), a5: invoice('a5'),
    assembly: () => { const o = sheetOpts('assembly'); return { kind: 'assembly', page: look(o), rows: [...head(words('برگهٔ اسمبل'), F('no'), F('date')), row([100, B('party')]), row([100, B('items', { cols: cols('row', o.cat && 'cat', 'name', 'qty', o.serials && 'serials', o.tick && 'tick') })]), row([100, B('notes')]), sign] }; },
    receipt: () => ({ kind: 'receipt', page: look(sheetOpts('receipt')), rows: [...head(words('رسید پذیرش'), F('no', { b: 1, size: 1.3 }), F('received'), F('due'), B('qr', { h: 18 })), row([100, B('party')]), row([100, F('device'), F('serial'), F('complaint'), F('recv'), F('recvnote')]), row([100, B('notes')]), sign, row([40, F('shop_phone')], [60, F('shop_address')])] }),
    's:service': () => ({ name: 'فاکتور سرویس (با قیمت)', kind: 'receipt', page: look(), rows: [...head(words('فاکتور سرویس'), F('no', { b: 1 }), F('received'), F('closed'), F('invoice')), row([53, B('seller')], [47, B('party')]), row([50, F('device'), F('serial')], [50, F('complaint')]), row([100, F('work', { stack: 1 })]), row([100, B('items')]), row([62, F('words'), B('pays'), F('shop_pay'), B('notes')], [38, B('totals')]), sign, foot] }),
    label: () => ({ kind: 'label', page: sticker('label', 1.2), rows: [row([70, F('no', { nolabel: 1, b: 1, size: 1.9 })], [30, B('qr', { h: 15, a: 'end' })]), row([100, B('lines')])] }),
    case: () => ({ kind: 'case', page: sticker('case', 1.5), rows: [row([72, F('shop_name', { nolabel: 1, b: 1, size: 1.3 }), F('no', { nolabel: 1, b: 1, size: 1.6 }), F('date')], [28, B('qr', { h: 24, a: 'end' })]), row([100, B('lines')]), row([100, B('line', { h: .3 }), B('text', { text: 'سوابق و گزارش تست: کد را اسکن کنید' }), F('shop_phone', { nolabel: 1 })])] }),
    addr: () => ({ kind: 'addr', page: sticker('addr', 3), rows: [row([100, B('text', { text: 'فرستنده', size: .72 }), F('from', { nolabel: 1, b: 1, size: 1.1 }), F('fromaddr', { nolabel: 1, size: .85 }), F('fromtel', { nolabel: 1, size: .85 })]), row([100, B('line', { h: .5 })]),
      row([100, B('text', { text: 'گیرنده', size: .72 }), F('province', { nolabel: 1, b: 1, size: 2.1 }), F('city', { nolabel: 1, b: 1, size: 2.9 }), F('to', { nolabel: 1, b: 1, size: 1.7 }), F('mobile', { nolabel: 1, b: 1, size: 1.7 }), F('address', { nolabel: 1, size: 1.35 }), F('postcode', { size: 1.1 })])] }),
    's:payment': () => ({ name: 'رسید (آماده)', kind: 'payment', page: look({ paper: 'A5', land: true, margin: 8, size: 11 }), rows: [...head(name, F('no'), F('date')), row([100, B('party')]), row([60, F('amount', { b: 1, size: 1.3 }), F('words')], [40, F('method'), F('account'), F('tx'), F('invoice')]), row([50, F('chequeno')], [50, F('chequedue')]), row([100, B('notes', { label: 'شرح' })]), sign] }),
    's:purchase': () => ({ name: 'فاکتور خرید (آماده)', kind: 'purchase', page: look(), rows: [...head(words('فاکتور خرید'), F('no'), F('date'), F('due')), row([47, B('party')], [53, B('seller')]), row([100, B('items')]), row([62, B('notes')], [38, B('totals')]), sign] }),
    's:account': () => ({ name: 'صورت‌حساب (آماده)', kind: 'account', page: look({ size: 9.5 }), rows: [...head(words('صورت‌حساب'), F('date')), row([100, B('party')]), row([100, B('items')]), row([62, F('shop_pay'), B('notes')], [38, B('totals')]), sign] }),
    's:ship': () => ({ name: 'برگهٔ گارانتی (آماده)', kind: 'ship', page: look({ paper: 'A5', size: 11, margin: 8 }), rows: [...head(words('ارسال به گارانتی'), F('sent'), F('tracking')), row([53, B('seller', { label: 'فرستنده' })], [47, B('party')]), row([100, F('part', { b: 1, size: 1.2 }), F('serial', { b: 1, size: 1.2 }), F('problem', { stack: 1 }), F('ref')]), row([100, B('notes')]), sign] }),
    's:product': () => ({ name: 'برچسب کالا (آماده)', kind: 'product', page: look({ paper: 'custom', w: 60, h: 40, size: 9, margin: 2, gap: 1 }), rows: [row([100, F('name', { nolabel: 1, b: 1, size: 1.1 })]), row([65, F('price', { nolabel: 1, b: 1, size: 1.4 }), F('warranty'), F('sku', { nolabel: 1 })], [35, B('qr', { h: 15, a: 'end' })]), row([100, F('shop_name', { nolabel: 1, size: .85, a: 'center' })])] }),
  };
})();
/** A form ready to be changed, not saved yet: a copy of a drawn one, or a built-in page rebuilt from blocks. */
function seedForm(key) {
  const own = key.startsWith('f:') ? formOf(key) : null; if (!own && !Object.hasOwn(SEED, key)) return null;
  const f = JSON.parse(JSON.stringify(own || SEED[key]())); return { name: f.name || SHEETS[key].name, kind: f.kind, on: f.on || [], page: f.page, rows: f.rows };
}

/** The print window of a section that has no built-in page: its ready form and the ones people drew for it. */
function printForm(kind, d, titleText) {
  const K = FORM_KINDS[kind]; printWindow(titleText, { kind, keys: ['s:' + kind], forms: { [kind]: d }, notes: K.notes && K.notes(d) });
}
