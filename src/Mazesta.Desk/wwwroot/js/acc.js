// The accounting screens: sales invoices, returns, proformas and ready-made invoices (templates), payments, cheques, a customer's account, the period's money.
// F1–F12 work on every screen once signed in (F1 lists them); on an invoice they act on that invoice. The site decides what each person may do (the "accounting" area).
NAV.push(['#/invoices', 'فاکتورها', () => can('accounting')], ['#/payments', 'دریافت و پرداخت', () => can('accounting')], ['#/cheques', 'چک‌ها', () => can('accounting')], ['#/outbox', 'ارسال بسته‌ها', () => can('accounting') || can('payments')], ['#/acc', 'خلاصهٔ مالی', () => can('accounting')], ['#/ledger', 'دفتر کل', () => can('ledger')]);
routes.push([/^\/invoices$/, (m, q) => viewInvoices(q)], [/^\/invoice\/(new|\d+)$/, (m, q) => viewInvoice(m[1], q)], [/^\/payments$/, (m, q) => viewPayments(q)], [/^\/cheques$/, (m, q) => viewCheques(q)], [/^\/outbox$/, () => viewOutbox()], [/^\/acc$/, (m, q) => viewAccSummary(q)], [/^\/ledger$/, (m, q) => viewLedger(q)]);

const A = () => S.cfg.acc;
const kindPill = v => pill(v.kindText + (v.no ? ' ' + v.no : ''), v.kind === 'proforma' ? '' : v.kind === 'return' ? 'bad' : 'ok');
const stPill = v => pill(v.statusText, v.status === 'final' ? 'ok' : v.status === 'void' ? 'bad' : '');
// a final sale or return: what is left of it, what came too much, or settled ('' for any other document)
const settled = v => ['sale', 'return'].includes(v.kind) && v.status === 'final';
const leftOf = v => !settled(v) ? '' : v.remaining > 0 ? h('b', { class: 'err' }, money(v.remaining)) : v.remaining < 0 ? pill((v.kind === 'sale' ? 'اضافه‌دریافت ' : 'اضافه‌پرداخت ') + money(-v.remaining), 'bad') : pill('تسویه', 'ok');
const plusDays = n => { const d = new Date(); d.setDate(d.getDate() + n); return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0'); };
const num = v => +digits(v).replace(/[^\d]/g, '') || 0;

/* ---------- keys ---------- */
const KEYS = [['F1', 'راهنمای کلیدها'], ['F2', 'فاکتور فروش تازه'], ['F3', 'جستجوی کالا و افزودن به فاکتور'], ['F4', 'انتخاب از پیش‌فاکتورهای آماده'], ['F5', 'انتخاب مشتری'], ['F6', 'ثبت دریافت / پرداخت'],
  ['F7', 'تخفیف'], ['F8', 'ذخیرهٔ پیش‌نویس'], ['F9', 'قطعی کردن فاکتور'], ['F10', 'چاپ'], ['F11', 'پیش‌فاکتور تازه'], ['F12', 'فهرست فاکتورها'], ['Ctrl+K', 'جستجوی بالای صفحه'], ['Ctrl+S', 'ذخیرهٔ فرم یا پنجرهٔ باز'], ['↑ ↓ Enter', 'رفتن بین ردیف‌های فهرست و باز کردن'], ['Alt+→', 'برگشت به صفحهٔ قبل'], ['Esc', 'بستن پنجره']];
document.addEventListener('keydown', e => {
  if (!/^F([1-9]|1[0-2])$/.test(e.key) || !S.me) return;
  e.preventDefault();   // F5 must not reload the program, F7 must not turn on caret browsing
  if ($('.backdrop')) return;   // a dialog is open: a second F1 (or F4, F6) must not stack another one on it
  const here = S.keys && S.keys.hash === location.hash ? S.keys : {};
  if (here[e.key]) return here[e.key]();
  // right after a save the next invoice page is not drawn yet: a save, final or print key says so instead of doing nothing
  if (/^F(8|9|10)$/.test(e.key) && location.hash.startsWith('#/invoice/')) return toast('صفحهٔ فاکتور هنوز در حال باز شدن است؛ کلید را دوباره بزنید.', 'err');
  if (e.key === 'F1') return keysHelp();
  if (!can('accounting')) return;
  ({ F2: () => { location.hash = '#/invoice/new'; }, F4: () => pickTemplate(), F6: () => paymentDialog({}), F11: () => { location.hash = '#/invoice/new?kind=proforma'; }, F12: () => { location.hash = '#/invoices'; }, F3: () => { location.hash = '#/stock'; }, F5: () => { location.hash = '#/customers'; } }[e.key] || (() => { }))();
});
function keysHelp() { modal('کلیدهای میانبر', b => b.append(table(['کلید', 'کار'], KEYS.map(([k, t]) => h('tr', {}, h('td', {}, h('b', { class: 'lat' }, k)), h('td', {}, t)))))); }
const keyBtn = (label, key, onclick, cls) => h('button', { type: 'button', class: 'btn ' + (cls || ''), onclick, title: key }, label, ' ', h('small', { class: 'lat muted' }, key));

/* ---------- lists ---------- */
async function viewInvoices(q) {
  const page = Math.max(1, +q.get('page') || 1), kind = q.get('kind') || '';
  const r = await GET('staff/invoices' + qs({ kind, status: q.get('status'), q: q.get('q'), page }));
  const hrefOf = p => { const x = new URLSearchParams(q); x.set('page', p); return '#/invoices?' + x; };
  const go = o => { const x = new URLSearchParams(q); for (const [k, v] of Object.entries(o)) { if (v) x.set(k, v); else x.delete(k); } x.delete('page'); location.hash = '#/invoices?' + x; };
  const kinds = h('div', { class: 'chips' }, h('button', { class: 'chip' + (kind ? '' : ' on'), onclick: () => go({ kind: '' }) }, 'همه'), Object.entries(A().kinds).map(([k, t]) => h('button', { class: 'chip' + (kind === k ? ' on' : ''), onclick: () => go({ kind: k }) }, t)));
  const add = can('accounting', 2) ? [keyBtn('+ فاکتور فروش', 'F2', () => { location.hash = '#/invoice/new'; }, 'primary'), keyBtn('+ پیش‌فاکتور', 'F11', () => { location.hash = '#/invoice/new?kind=proforma'; }), keyBtn('از پیش‌فاکتور آماده', 'F4', () => pickTemplate()), h('a', { class: 'btn', href: '#/invoice/new?kind=template' }, '+ پیش‌فاکتور آماده')] : [];
  return h('div', {}, title('فاکتورها', ...add), h('div', { class: 'row' }, filterBar(q, '#/invoices', A().statuses, 'شماره، مشتری، کالا یا سریال…'), kinds),
    table(['نوع', 'تاریخ', 'مشتری / نام', 'وضعیت', 'ردیف', 'مبلغ', 'پرداخت‌شده', 'مانده'], r.items.map(v => clickRow('#/invoice/' + v.id, [kindPill(v), h('span', { class: 'lat' }, v.at_j), v.customer_name || v.title, [stPill(v), waits(v), v.short && v.short.length ? pill(v.short.length + ' قطعه ناموجود', 'bad') : null], v.lines, money(v.total),
      settled(v) ? money(v.paid) : '', leftOf(v)]))), pager(r.total, r.per, page, hrefOf));
}

/** The ready-made invoices: pick one and it becomes a new draft sale (or proforma) at today's prices, to change and finish. */
async function pickTemplate(kind) {
  if (!can('accounting', 2)) return;
  let r; try { r = await GET('staff/invoices' + qs({ kind: 'template', per: 50 })); } catch (e) { return fail(e); }
  let busy = false;
  modal('انتخاب از پیش‌فاکتورهای آماده', (b, close) => {
    const to = select('to', { proforma: 'پیش‌فاکتور (بعداً به فاکتور تبدیل می‌شود)', sale: 'فاکتور فروش' }, kind || 'proforma');
    const list = h('div', { class: 'results tall' }, r.items.length ? r.items.map((t, i) => h('button', { class: 'opt', type: 'button', autofocus: i === 0, onclick: async () => {
      if (busy) return; busy = true; list.classList.add('busy'); toast('در حال ساختن…');   // a slow site must not turn a second click into a second invoice
      try { const v = await POST('staff/invoices/copy', { id: t.id, kind: to.value }); close(); location.hash = '#/invoice/' + v.id; toast('از «' + t.title + '» ساخته شد؛ مشتری و قطعات را تغییر دهید.'); } catch (e) { busy = false; list.classList.remove('busy'); fail(e); }
    } }, h('b', {}, t.title), ' ', h('span', { class: 'muted' }, t.lines + ' ردیف — ' + money(t.total)), t.short && t.short.length ? [' ', pill('ناموجود: ' + t.short.map(s => s.name).join('، '), 'bad')] : null)) : h('p', { class: 'muted' }, 'هنوز پیش‌فاکتور آماده‌ای نیست؛ یک فاکتور را «ذخیره به‌عنوان پیش‌فاکتور آماده» کنید.'));
    b.append(field('بساز به‌عنوان', to), list);
    setTimeout(() => { const f = $('.opt', list); if (f) f.focus(); }, 0);
  }, true);
}

/* ---------- one invoice ---------- */
async function viewInvoice(id, q) {
  const isNew = id === 'new'; const kind0 = isNew ? (q.get('kind') || 'sale') : null;
  let v = { kind: kind0, status: 'draft', no: null, at: today(), valid_until: isNew && (kind0 === 'sale' || kind0 === 'proforma') ? plusDays(+A().valid_days || 1) : '', ship_to: {}, discount: 0, tax_pct: A().tax, notes: '', title: '', items: [], payments: [], total: 0, paid: 0 }, cust = null;
  if (!isNew) { v = await GET('staff/invoices/' + id); if (v.customer_id) cust = { id: v.customer_id, name: v.customer_name, mobile: v.customer_mobile }; }
  else if (q.get('cid')) cust = (await GET('staff/customers/' + q.get('cid'))).customer;
  const draft = v.status === 'draft', ro = !draft || !can('accounting', 2), tpl = v.kind === 'template', sale = v.kind === 'sale' || v.kind === 'return';
  const picker = tpl ? null : customerPicker(cust, ro);
  const ship = v.kind === 'sale' && !tpl ? shipBox(v, () => cust, ro) : null;
  const f = { at: h('input', { type: 'date', value: v.at || today(), readOnly: ro }), valid: h('input', { type: 'date', value: v.valid_until || '', readOnly: ro }), title: text('title', v.title, { readOnly: ro, placeholder: tpl ? 'مثلاً: سیستم گیمینگ اقتصادی' : 'اختیاری' }),
    discount: text('discount', v.discount || '', { dir: 'ltr', readOnly: ro, oninput: () => recalc() }), notes: area('notes', v.notes, { readOnly: ro, rows: 2 }) };
  // VAT is a tick: on it is the site's rate (10% when none is set), off it is none; an old invoice keeps the rate it was made with
  const vatRate = +v.tax_pct > 0 ? +v.tax_pct : (+A().tax > 0 ? +A().tax : 10), vatBox = check('tax_on', +v.tax_pct > 0, 'مالیات بر ارزش افزوده ' + vatRate + '٪');
  $('input', vatBox).disabled = ro; vatBox.addEventListener('change', () => recalc());
  f.tax = { get value() { return $('input', vatBox).checked ? String(vatRate) : '0'; } };
  const discWords = moneyInput(f.discount);
  const cols = [{ k: 'category', label: 'نوع کالا', type: 'select', opts: Object.assign({}, S.cfg.categories), def: 'other' }, { k: 'name', label: 'مدل / کالا یا خدمت (از انبار یا نام آزاد)', type: 'product', always: { category: 'category' }, fill: { unit_price: 'sell_price', buy_price: 'buy_price', warranty_months: 'warranty_months' } }, { k: 'qty', label: 'تعداد', type: 'num', def: 1 }, { k: 'unit_price', label: 'قیمت واحد', type: 'num', money: true }]
    .concat(S.cfg.costSeen ? [{ k: 'buy_price', label: 'قیمت خرید', type: 'num', money: true, readOnly: !S.cfg.costEdit }] : []).concat([{ k: 'serials', label: 'سریال‌ها (با , جدا)', ltr: true }, { k: 'warranty_months', label: 'گارانتی (ماه)', type: 'num' }]);
  const rows = rowsEditor(cols, v.items.map(x => Object.assign({}, x, { serials: (x.serials || []).join(', ') })), { readOnly: ro, onchange: () => recalc() });
  const out = { sub: h('b', { class: 'lat' }), tax: h('b', { class: 'lat' }), total: h('b', { class: 'lat' }), profit: h('b', { class: 'lat' }), words: h('small', { class: 'words' }) };
  const recalc = () => {
    let s = 0, c = 0; rows.get().forEach(x => { const n = num(x.qty) || 1; s += n * num(x.unit_price); c += n * num(x.buy_price); });
    const d = Math.min(s, num(f.discount.value)), pct = Math.max(0, Math.min(100, parseFloat(digits(f.tax.value)) || 0)), t = Math.round((s - d) * pct / 100);
    out.sub.textContent = money(s); out.tax.textContent = money(t); out.total.textContent = money(s - d + t); out.words.textContent = s - d + t > 0 ? toWords(s - d + t) + ' تومان' : ''; out.profit.textContent = money(s - d - c);
  };
  // F3: type part of a name, Enter adds the first match (or one more of a line already there)
  const finder = h('input', { type: 'search', placeholder: 'نام، برند یا کد کالا… (↓ و Enter: افزودن)', autocomplete: 'off' });
  const addProduct = p => {
    const tr = rows.el.querySelector(`tr[data-pid="${p.id}"]`);
    if (tr) { const qn = tr.querySelector('[name=qty]'); qn.value = (num(qn.value) || 1) + 1; } else rows.add({ product_id: p.id, category: p.category, name: p.name, qty: 1, unit_price: p.sell_price, buy_price: p.buy_price, warranty_months: p.warranty_months });
    recalc(); finder.value = ''; finder.focus();
  };
  const found = suggest(finder, async qv => (await GET('staff/products' + qs({ q: qv, per: 12 }))).items.map(p => [productLabel(p), () => addProduct(p)]), 'کالایی با این نام در انبار نیست؛ با «+ ردیف» نام آزاد بنویسید.');

  const body = () => {
    const b = { id: isNew ? 0 : v.id, updated: v.updated, at: f.at.value, discount: digits(f.discount.value), tax_pct: digits(f.tax.value), notes: f.notes.value, title: f.title.value,
      items: rows.get().map(x => priceNum(Object.assign(x, { serials: String(x.serials || '').split(/[,،\s]+/).filter(Boolean) }))) };
    if (isNew) b.kind = kind0;
    if (v.kind === 'proforma' || v.kind === 'sale') b.valid_until = f.valid.value;
    if (ship) b.ship_to = ship.get();
    return picker ? Object.assign(b, picker.body()) : b;
  };
  const save = async (quiet, after) => {
    if (ro) return v;
    try {
      const r = await POST('staff/invoices', body()); if (after && r.id) S.after = after;
      if (isNew) { location.hash = r.id ? '#/invoice/' + r.id : '#/invoices'; return null; }
      if (!quiet) { if (!r.queued) toast('ذخیره شد.'); route(); } return r;
    } catch (err) { if (err.status === 409) { toast(err.message, 'err'); if (await ask('فاکتور را دوباره بارگذاری کنم؟ (تغییرات این صفحه از بین می‌رود)', 'بارگذاری')) route(); } else fail(err); return null; }
  };
  const finalize = async () => {
    if (!sale || !draft || !can('accounting', 2)) return;
    const saved = await save(true); if (!saved) return;
    if (saved.queued) { toast('فاکتور قطعی نشد: اتصال به سایت نیست. پیش‌نویس در صف ماند؛ بعد از وصل شدن دوباره «قطعی» را بزنید.', 'err'); return route(); }
    let makeBuild = false;
    const okd = await new Promise(res => modal('قطعی کردن ' + v.kindText, (b, close) => {
      const mb = check('make_build', false, 'سیستم نو است: به صف اسمبل برود (قطعات از همین فاکتور)');
      b.append(h('p', {}, 'مبلغ: ', h('b', {}, money(saved.total)), '. فاکتور قطعی دیگر تغییر نمی‌کند (فقط ابطال یا برگشت).'), v.kind === 'sale' && can('builds', 2) && !saved.build_id ? mb : null,
        h('div', { class: 'row end' }, h('button', { class: 'btn', onclick: () => { close(); res(false); } }, 'نه'), h('button', { class: 'btn primary', autofocus: true, onclick: () => { makeBuild = $('input', mb).checked; close(); res(true); } }, 'قطعی شود')));
    }));
    if (!okd) return;
    try {
      const r = await POST('staff/invoices/finalize', { id: saved.id, updated: saved.updated, make_build: makeBuild });
      toast(r.kindText + ' ' + r.no + ' قطعی شد.'); (r.warnings || []).forEach(w => toast(w, 'err')); if (r.build_id && makeBuild) toast('سیستم نو در صف اسمبل ساخته شد.');
      route();
    } catch (e) { fail(e); }
  };
  const act = async (path, body2, msg) => { try { const r = await POST(path, body2); toast(msg); location.hash = '#/invoice/' + r.id; route(); } catch (e) { fail(e); } };
  const voidIt = async () => modal('ابطال ' + v.kindText + ' ' + (v.no || ''), (b, close) => {
    const reason = text('reason', '', { placeholder: 'دلیل ابطال', required: true, autofocus: true });
    b.append(h('p', {}, 'شمارهٔ فاکتور باطل‌شده دیگر به کار نمی‌رود؛ پرداخت‌هایش برای مشتری می‌ماند.'), reason, h('div', { class: 'row end' }, h('button', { class: 'btn primary', onclick: async () => { if (!reason.value.trim()) return; close(); await act('staff/invoices/void', { id: v.id, updated: v.updated, reason: reason.value }, 'باطل شد.'); } }, 'باطل شود')));
  });
  const del = async () => { if (await ask('این پیش‌نویس پاک شود؟', 'پاک کن')) { try { await POST('staff/invoices/delete', { id: v.id, updated: v.updated }); toast('پاک شد.'); location.hash = '#/invoices'; } catch (e) { fail(e); } } };
  const pay = () => paymentDialog({ invoice: v, customer: cust });

  S.keys = { hash: location.hash, F3: () => { if (!ro) finder.focus(); }, F5: () => { const i = picker && $('input', picker.el); if (i) i.focus(); }, F6: () => settled(v) ? pay() : paymentDialog({ customer: cust }),
    F7: () => { if (!ro) f.discount.focus(); }, F8: () => save(), F9: () => finalize(), F10: () => print(), F4: () => pickTemplate('proforma') };
  // what is printed is the saved invoice: what was typed since (the notes, a line) is saved first, then the page drawn again prints itself. An untouched page is printed with no request.
  let clean = null, printing = false;
  const print = async () => {
    if (ro || (!isNew && JSON.stringify(body()) === clean)) return printInvoice(v);
    if (printing) return; printing = true; try { await save(false, () => S.keys.F10()); } finally { printing = false; }
  };

  const can2 = can('accounting', 2);
  const actions = h('div', { class: 'row' },
    !ro ? keyBtn('ذخیره', 'F8', () => save(), sale ? '' : 'primary') : null, !ro && sale ? keyBtn('قطعی', 'F9', finalize, 'primary') : null, !tpl && (!isNew || !ro) ? keyBtn('چاپ', 'F10', print) : null,
    can2 && sale && v.status === 'final' && v.kind === 'sale' ? keyBtn('دریافت', 'F6', pay) : can2 && settled(v) ? keyBtn('پس دادن پول', 'F6', pay) : null,
    can2 && v.kind === 'proforma' && v.status === 'draft' && !isNew ? h('button', { class: 'btn primary', onclick: () => act('staff/invoices/copy', { id: v.id, kind: 'sale' }, 'فاکتور فروش از پیش‌فاکتور ساخته شد.') }, 'تبدیل به فاکتور فروش') : null,
    can2 && v.kind === 'sale' && v.status === 'final' ? h('button', { class: 'btn', onclick: () => act('staff/invoices/copy', { id: v.id, kind: 'return' }, 'پیش‌نویس برگشت ساخته شد؛ ردیف‌های برنگشته را حذف کنید.') }, 'برگشت از فروش') : null,
    can2 && tpl && !isNew ? h('button', { class: 'btn primary', onclick: () => act('staff/invoices/copy', { id: v.id, kind: 'sale' }, 'فاکتور فروش ساخته شد.') }, 'فاکتور فروش از این') : null,
    can2 && v.status === 'archive' ? h('button', { class: 'btn primary', onclick: () => act('staff/invoices/copy', { id: v.id, kind: v.kind }, 'پیش‌نویس تازه از روی فاکتور بایگانی‌شده ساخته شد.') }, 'دوباره بساز') : null,
    can2 && !tpl && !isNew ? h('button', { class: 'btn', onclick: () => act('staff/invoices/copy', { id: v.id, kind: 'template' }, 'به پیش‌فاکتورهای آماده اضافه شد.') }, 'ذخیره به‌عنوان پیش‌فاکتور آماده') : null,
    can2 && !isNew && (v.status === 'final' || (v.kind === 'proforma' && v.status === 'draft')) ? h('button', { class: 'btn', onclick: voidIt }, 'ابطال') : null,
    can2 && !isNew && (tpl || (draft && !v.no)) ? h('button', { class: 'btn', onclick: del }, 'حذف') : null,
    !isNew && !tpl ? h('button', { class: 'btn', onclick: () => shortageAsk({ kind: 'invoice', ref: (v.kindText || '') + ' ' + (v.no || (isTemp(v.id) ? 'پیش‌نویس' : 'پیش‌نویس ' + v.id)), customer_id: v.customer_id }) }, 'کسری قطعه') : null,
    !isNew ? h('button', { class: 'btn', onclick: () => historyDialog('invoice', v.id, 'accounting') }, 'تاریخچه') : null);
  const head = isNew ? A().kinds[kind0] + ' تازه' : v.kindText + ' ' + (v.no || (tpl ? v.title : '(پیش‌نویس)'));
  const el = h('div', {}, title(head, !isNew ? stPill(v) : null, actions),
    v.status === 'void' ? h('p', { class: 'panel err' }, 'باطل شد: ' + v.void_reason) : null,
    v.waiting_paid ? h('p', { class: 'panel waitnote', role: 'status' }, 'پرداخت ', h('b', {}, money(v.waiting_paid)), ' برای این فاکتور ثبت شده و در صف فرستادن به سایت است؛ دوباره ثبتش نکنید.') : null,
    shortNote(v),   // followup.js: an offer whose parts the stock is short of
    tpl && !isNew ? h('p', { class: 'muted' }, 'قیمت ردیف‌های این پیش‌فاکتور آماده با تغییر قیمت فروش کالا در انبار خودکار به‌روز می‌شود.') : null,
    v.build_id ? h('p', { class: 'panel' }, 'این فاکتور سیستم نو است: ', h('a', { href: '#/build/' + v.build_id }, 'باز کردن سیستم'), ' (موجودی با قطعات همان سیستم حساب می‌شود)') : null,
    v.wc_order_id ? h('p', { class: 'panel' }, 'از سفارش شمارهٔ ' + v.wc_order_id + ' سایت') : null,
    // the customer's three boxes and the date(s) on one line
    h('div', { class: 'panel grid' }, tpl ? field('نام پیش‌فاکتور آماده', f.title, '', 'wide') : h('div', { class: 'wide invhead' }, h('div', {}, h('label', { class: 'lbl' }, 'مشتری ', h('small', { class: 'lat muted' }, 'F5')), picker.el),
      field('تاریخ', f.at), v.kind === 'proforma' || v.kind === 'sale' ? field('اعتبار تا', f.valid, v.kind === 'sale' ? 'اگر تا این روز قطعی نشود، خودکار به بایگانی می‌رود و کسری‌هایش پس گرفته می‌شود.' : '') : null),
      ro ? null : h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'افزودن کالا ', h('small', { class: 'lat muted' }, 'F3')), found),
      h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'ردیف‌ها'), rows.el),
      h('div', { class: 'wide money' }, field('تخفیف (تومان) — F7', f.discount, discWords), vatBox, h('div', { class: 'sum' }, h('span', {}, 'جمع ردیف‌ها'), out.sub), h('div', { class: 'sum' }, h('span', {}, 'مالیات'), out.tax),
        h('div', { class: 'sum big' }, h('span', {}, 'مبلغ نهایی'), out.total), out.words, S.cfg.costSeen ? h('div', { class: 'sum' }, h('span', {}, 'سود (بدون مالیات)'), out.profit) : null,
        !isNew && settled(v) ? [h('div', { class: 'sum' }, h('span', {}, v.kind === 'sale' ? 'پرداخت‌شده' : 'پس داده‌شده'), h('b', {}, money(v.paid))), h('div', { class: 'sum' }, h('span', {}, 'مانده'), h('b', {}, leftOf(v)))] : null),
      tpl ? null : field('توضیحات', f.notes, 'روی فاکتور هم چاپ می‌شود.', 'wide')));
  if (v.payments && v.payments.length) el.append(h('section', { class: 'panel' }, h('h3', {}, 'پرداخت‌های این فاکتور'), paymentsTable(v.payments)));
  if (!isNew && !ro) el.insertBefore(editLock('invoice', v.id, el), el.children[1]);
  if (ship) el.insertBefore(ship.el, el.querySelector('.panel.grid').nextSibling);
  if (!isNew && sale && v.kind === 'sale' && v.status === 'final') el.append(deliveryPanel(v));
  recalc(); if (!ro && !isNew) clean = JSON.stringify(body()); return el;
}

/* ---------- payments ---------- */
const paymentsTable = items => table(['تاریخ', 'نوع', 'طرف حساب / سرفصل', 'روش', 'حساب', 'شمارهٔ پیگیری', 'مبلغ', 'فاکتور', 'تأیید'], items.map(p => h('tr', { class: p.job_id || can('accounting', 2) ? 'click' : '', onclick: () => { if (p.job_id) location.hash = '#/job/' + p.job_id; else if (can('accounting', 2)) paymentDialog({ payment: p }); } },   // a service's payment is changed on the service itself
  h('td', { class: 'lat' }, p.at_j), h('td', {}, p.direction === 'in' ? pill('دریافت', 'ok') : pill('پرداخت', 'bad')), h('td', {}, p.customer_name || p.vendor_name || p.category, ' ', waits(p)), h('td', {}, p.methodText, p.cheque ? [' ', h('span', { class: 'lat' }, p.cheque.no), ' ', pill(p.cheque.statusText, p.cheque.status === 'bounced' ? 'bad' : '')] : null, p.via_name ? [' ', pill('به حساب «' + p.via_name + '»', 'bad')] : null),
  h('td', {}, p.via_name ? [h('div', {}, p.via_name), h('small', { class: 'lat muted' }, p.via_account)] : p.account), h('td', { class: 'lat' }, p.tx), h('td', { class: 'lat' }, money(p.amount)), h('td', {}, p.invoice_id ? h('a', { href: '#/invoice/' + p.invoice_id, onclick: e => e.stopPropagation() }, p.invoice_no || 'باز کردن') : ''),
  h('td', {}, p.direction !== 'in' || p.cheque || p.job_id ? '' : p.confirmed ? [pill('تأیید شد', 'ok'), p.confirmed_at_j ? h('small', { class: 'lat muted' }, ' ' + p.confirmed_at_j) : null] : [pill('تأییدنشده', 'bad'), can('accounting', 2) ? [' ', h('button', { class: 'btn sm', onclick: e => { e.stopPropagation(); confirmPayment(p, true); } }, 'پول نشست')] : null]))), 'پرداختی نیست.');

async function viewPayments(q) {
  const page = Math.max(1, +q.get('page') || 1), r = await GET('staff/payments' + qs({ q: q.get('q'), direction: q.get('direction'), expense: q.get('expense'), confirmed: q.get('confirmed'), page }));
  const hrefOf = p => { const x = new URLSearchParams(q); x.set('page', p); return '#/payments?' + x; };
  const chip = (label, o) => { const on = Object.entries(o).every(([k, v2]) => (q.get(k) || '') === v2); return h('button', { class: 'chip' + (on ? ' on' : ''), onclick: () => { location.hash = '#/payments' + qs(o); } }, label); };
  const add = can('accounting', 2) ? [keyBtn('+ دریافت', 'F6', () => paymentDialog({ direction: 'in' }), 'primary'), h('button', { class: 'btn', onclick: () => paymentDialog({ direction: 'out' }) }, '+ پرداخت'), h('button', { class: 'btn', onclick: () => paymentDialog({ direction: 'out', expense: true }) }, '+ هزینه')] : [];
  return h('div', {}, title('دریافت و پرداخت', ...add), h('div', { class: 'row' }, filterBar(q, '#/payments', null, 'مشتری، فروشنده، صاحب حساب، شمارهٔ تراکنش، شرح…'), h('div', { class: 'chips' }, chip('همه', { direction: '', expense: '', confirmed: '' }), chip('دریافت‌ها', { direction: 'in', expense: '', confirmed: '' }), chip('پرداخت‌ها', { direction: 'out', expense: '', confirmed: '' }), chip('هزینه‌ها', { direction: '', expense: '1', confirmed: '' }), chip('تأییدنشده', { direction: 'in', confirmed: '0', expense: '' }))),
    paymentsTable(r.items), pager(r.total, r.per, page, hrefOf));
}

/**
 * Receive or pay money. o.invoice (with o.customer): a payment of that invoice; o.customer: a deposit of that customer (o.invoices: their invoices, when the page already has them); o.vendor; o.expense; o.payment: change that one.
 * A cheque payment asks the cheque's number, bank and due date and enters the cheque too.
 */
async function paymentDialog(o) {
  const old = o.payment || null, inv = o.invoice || null;
  let people = []; try { people = can('stock') ? (await GET('staff/suppliers')).items : await payees(); } catch (e) { }   // one list of people: sellers and account holders are customers with that role ticked
  const sellers = people.filter(x => (x.roles || []).includes('seller') || (old && x.id === old.vendor_id) || x.id === o.vendor), payees = people.filter(x => (x.roles || []).includes('payee') || (old && x.id === old.via_id));
  modal(old ? 'ویرایش پرداخت' : inv ? (inv.kind === 'return' ? 'پس دادن پول ' : 'دریافت برای ') + inv.kindText + ' ' + inv.no : 'دریافت / پرداخت', (b, close) => {
    const dir = select('direction', { in: 'دریافت (پول آمد)', out: 'پرداخت (پول رفت)' }, old ? old.direction : (o.direction || (inv && inv.kind === 'return' ? 'out' : 'in')), { disabled: !!inv });
    const party = select('party', { customer: 'مشتری', vendor: 'فروشنده / تأمین‌کننده', expense: 'هزینه / سایر (بدون طرف حساب)' }, old ? (old.customer_id ? 'customer' : old.vendor_id ? 'vendor' : 'expense') : (o.expense ? 'expense' : o.vendor ? 'vendor' : 'customer'), { disabled: !!inv });
    const cust = customerPicker(old && old.customer_id ? { id: old.customer_id, name: old.customer_name } : (o.customer || (inv && inv.customer_id ? { id: inv.customer_id, name: inv.customer_name } : null)), !!inv, c => loadInvoices(c));
    const vend = select('vendor_id', Object.assign({ 0: '— انتخاب کنید —' }, Object.fromEntries(sellers.map(x => [x.id, x.name]))), old ? old.vendor_id : (o.vendor || 0));
    const cat = text('category', old ? old.category : '', { list: 'expl', placeholder: 'اجاره، حقوق، …' }), expl = h('datalist', { id: 'expl' }, (A().expenses || []).map(x => h('option', { value: x })));
    const amount = text('amount', old ? old.amount : (inv ? Math.max(0, inv.total - inv.paid) : ''), { dir: 'ltr', required: true, autofocus: true }), amountWords = moneyInput(amount);
    // which invoice the customer's money is for: without it the invoice stays unpaid though the account is right
    const forInv = h('select', { name: 'invoice_id' }), forBox = field('بابت کدام فاکتور', forInv); let bills = [], asked = 0, filled = '', turned = false;
    const loadInvoices = async c => {
      const turn = ++asked, keep = old && c && c.id === old.customer_id ? old.invoice_id : 0; bills = []; filled = '';
      const draw = () => clear(forInv).append(h('option', { value: 0 }, 'هیچ‌کدام (علی‌الحساب)'), ...(keep && !bills.some(v => v.id === keep) ? [h('option', { value: keep, selected: true }, 'فاکتور ' + (old.invoice_no || keep))] : []),
        ...bills.map(v => h('option', { value: v.id, selected: v.id === keep }, v.kindText + ' ' + v.no + ' — ' + v.at_j + ' — ' + (v.remaining > 0 ? 'مانده ' + money(v.remaining) : v.remaining < 0 ? 'اضافه ' + money(-v.remaining) : 'تسویه'))));
      draw(); if (!c || inv) return;
      let list = (o.invoices || []).filter(v => v.customer_id === c.id);
      if (!list.length && can('accounting')) try { list = (await GET('staff/invoices' + qs({ customer: c.id, status: 'final', per: 100 }))).items; } catch (e) { toast('فاکتورهای مشتری خوانده نشد: ' + e.message, 'err'); }
      if (turn !== asked) return;
      bills = list.filter(settled).sort((a, b2) => !a.remaining - !b2.remaining); draw();   // the open ones first
    };
    forInv.addEventListener('change', () => {   // a new payment takes what is left of the chosen invoice, unless a sum was typed
      const v = bills.find(x => x.id === +forInv.value), back = !!v && v.kind === 'return'; if (old) return;
      if (back ? dir.value === 'in' : turned) { dir.value = back ? 'out' : 'in'; turned = back; dir.dispatchEvent(new Event('change')); }   // a return is settled by giving money back
      if (amount.value && amount.value !== filled) return;
      amount.value = v && v.remaining > 0 && (v.kind === 'sale') === (dir.value === 'in') ? v.remaining : ''; amount.dispatchEvent(new Event('input')); filled = amount.value;
    });
    const method = select('method', A().methods, old ? old.method : 'cash'), account = accountSelect('account', old ? old.account : '');
    const at = h('input', { type: 'date', value: old ? old.at : today() }), tx = text('tx', old ? old.tx : '', { dir: 'ltr' }), notes = text('notes', old ? old.notes : '');
    // money from a customer can go to the shop's own accounts or to someone else's (a seller or a person the shop named, kept in the customers' list with its accounts): then it is booked as paid to that party
    const dest = select('dest', { ours: 'حساب‌های شرکت', other: 'حساب دیگران (به جای ما)' }, old && old.via_id ? 'other' : 'ours'), via = select('via_id', Object.assign({ 0: '— طرف حساب را انتخاب کنید —' }, Object.fromEntries(payees.map(x => [x.id, x.name]))), old ? old.via_id : 0);
    const viaAcc = text('via_account', old ? old.via_account : '', { list: 'viaacc', dir: 'ltr', placeholder: 'شمارهٔ کارت یا حساب' }), viaList = h('datalist', { id: 'viaacc' });
    const fillAccounts = () => { const x = payees.find(p => p.id === +via.value); clear(viaList).append(...((x && x.accounts) || []).map(c => h('option', { value: c.no }, [c.bank, c.holder].filter(Boolean).join(' — ')))); if (x && x.accounts && x.accounts.length === 1 && !viaAcc.value) viaAcc.value = x.accounts[0].no; };
    via.addEventListener('change', () => { viaAcc.value = ''; fillAccounts(); }); fillAccounts();
    const viaField = field('به حساب چه کسی ریخت', via, payees.length ? 'فهرست از «مشتری‌ها» می‌آید: در پروفایل هر شخص «دریافت پول به جای ما» را بزنید.' : 'هنوز کسی در لیست مشتری‌ها «دریافت پول به جای ما» نشده است.'), viaAccField = field('به کدام شمارهٔ حساب', viaAcc, 'حساب‌های ثبت‌شدهٔ آن شخص پیشنهاد می‌شود؛ حساب دیگر را هم می‌نویسید.');
    const destBox = h('div', { class: 'wide grid' }, field('پول به کجا رفت', dest), viaField, viaAccField), accField = field('حساب / صندوق', account, (S.cfg.accounts || []).length ? '' : 'هنوز حسابی تعریف نشده: «تنظیمات» ← حساب‌های پول شرکت.'), txField = field('شمارهٔ پیگیری', tx);
    const cq = { no: text('cno', old && old.cheque ? old.cheque.no : '', { dir: 'ltr', placeholder: 'شمارهٔ صیادی یا سری' }), bank: text('cbank', ''), due: h('input', { type: 'date', value: old && old.cheque ? old.cheque.due_at : '' }) };
    const chequeBox = h('div', { class: 'three' }, field('شمارهٔ چک', cq.no), field('بانک', cq.bank), field('سررسید', cq.due));
    // a received sum is "unconfirmed" until someone has seen it in the bank
    const sure = check('confirmed', old ? old.confirmed : true, 'پول به حساب نشسته و تأیید شد'), sureBox = h('div', { class: 'wide' }, sure, h('small', { class: 'muted' }, ' تا تأیید نشود، دریافت در فهرست «تأییدنشده» می‌ماند.'));
    const boxes = { customer: h('div', {}, cust.el, inv ? null : forBox), vendor: field('فروشنده', vend), expense: field('سرفصل', cat) };
    const toOther = () => party.value === 'customer' && dir.value === 'in' && dest.value === 'other';
    const show = () => {
      Object.entries(boxes).forEach(([k, el]) => { el.style.display = party.value === k ? '' : 'none'; }); chequeBox.style.display = method.value === 'cheque' ? '' : 'none';
      destBox.style.display = party.value === 'customer' && dir.value === 'in' ? '' : 'none'; viaField.style.display = viaAccField.style.display = dest.value === 'other' ? '' : 'none'; accField.style.display = toOther() ? 'none' : '';
      sureBox.style.display = dir.value === 'in' && method.value !== 'cheque' ? '' : 'none';
      $('span', accField).textContent = dir.value === 'in' ? 'به کدام حساب / صندوق آمد' : 'از کدام حساب / صندوق رفت';
      $('span', txField).textContent = method.value === 'pos' ? 'کد پوز (روی رسید دستگاه)' : method.value === 'cash' ? 'شمارهٔ پیگیری (اختیاری)' : 'شمارهٔ پیگیری واریز';
    };
    // changing the method of a new receipt re-ticks "confirmed" the way the site decides it (cash and POS are confirmed, a card to card or a transfer waits for the bank)
    method.addEventListener('change', () => { if (!old) $('input', sure).checked = !['card', 'transfer'].includes(method.value); });
    if (!old) $('input', sure).checked = !['card', 'transfer'].includes(method.value);
    party.addEventListener('change', show); method.addEventListener('change', show); dest.addEventListener('change', show); dir.addEventListener('change', show);
    const ok = h('button', { class: 'btn primary', onclick: () => save() }, 'ثبت');
    const save = async () => {
      if (ok.disabled) return;
      if (toOther() && !+via.value) return toast('نام آن طرف را انتخاب کنید.', 'err');
      if (toOther() && !viaAcc.value.trim()) return toast('شمارهٔ حسابی که پول به آن ریخته شد را بنویسید یا انتخاب کنید.', 'err');
      if (toOther() && method.value !== 'cash' && !tx.value.trim()) return toast('شمارهٔ پیگیری را بنویسید؛ برای حساب‌وکتاب با آن طرف لازم است.', 'err');
      const body = { id: old ? old.id : 0, updated: old ? old.updated : undefined, direction: dir.value, amount: digits(amount.value), method: method.value, account: toOther() ? '' : account.value, via_id: toOther() ? +via.value : 0, via_account: toOther() ? digits(viaAcc.value) : '', at: at.value, tx: digits(tx.value), notes: notes.value, invoice_id: inv ? inv.id : party.value === 'customer' ? +forInv.value : 0 };
      if (dir.value === 'in' && method.value !== 'cheque') body.confirmed = $('input', sure).checked ? 1 : 0;
      if (party.value === 'customer') { const cb = cust.body(); if (!cb.customer_id) return toast('مشتری را از فهرست انتخاب کنید.', 'err'); body.customer_id = cb.customer_id; body.vendor_id = 0; }
      else if (party.value === 'vendor') { body.vendor_id = +vend.value; body.customer_id = 0; if (!body.vendor_id) return toast('فروشنده را انتخاب کنید.', 'err'); }
      else { body.customer_id = 0; body.vendor_id = 0; body.category = cat.value; }
      if (method.value === 'cheque') body.cheque = { no: digits(cq.no.value), bank: cq.bank.value, due_at: cq.due.value };
      ok.disabled = true; toast('در حال ثبت…');
      try { const r = await POST('staff/payments', body); close(); if (!r.queued) toast('ثبت شد.'); route(); } catch (e) { ok.disabled = false; fail(e); }
    };
    b.append(h('div', { class: 'grid' }, field('نوع', dir), field('طرف حساب', party), h('div', { class: 'wide' }, boxes.customer, boxes.vendor, boxes.expense), field('مبلغ (تومان)', amount, amountWords), field('روش', method),
      destBox, h('div', { class: 'wide' }, chequeBox), accField, field('تاریخ', at), txField, field('شرح', notes), sureBox, expl, viaList),
      h('div', { class: 'row end' }, old && can('accounting', 2) ? h('button', { class: 'btn', onclick: async () => { if (await ask('این پرداخت پاک شود؟', 'پاک کن')) { try { await POST('staff/payments/delete', { id: old.id }); close(); toast('پاک شد.'); route(); } catch (e) { fail(e); } } } }, 'حذف') : null,
        old ? h('button', { class: 'btn', onclick: () => { close(); printForm('payment', old, (old.direction === 'in' ? 'رسید دریافت' : 'رسید پرداخت')); } }, 'چاپ رسید') : null, h('button', { class: 'btn', onclick: close }, 'انصراف'), ok));
    b.addEventListener('keydown', e => { if (e.key === 'Enter' && e.target.tagName === 'INPUT') { e.preventDefault(); save(); } });
    show(); loadInvoices(old && old.customer_id ? { id: old.customer_id } : o.customer);
  }, true);
}

/** The accountant has seen the money in the bank (or takes it back). */
async function confirmPayment(p, on) { try { await POST('staff/payments/confirm', { id: p.id, on: on ? 1 : 0 }); toast(on ? 'تأیید شد.' : 'تأیید برگشت.'); route(); } catch (e) { fail(e); } }

/* ---------- cheques ---------- */
const chequeRow = q => h('tr', {}, h('td', {}, h('span', { class: 'lat' }, q.due_at_j), ' ', q.status === 'pending' ? (q.days < 0 ? pill(-q.days + ' روز گذشته', 'bad') : q.days <= A().remind ? pill(q.days ? q.days + ' روز مانده' : 'امروز', 'bad') : h('small', { class: 'muted' }, q.days + ' روز')) : null),
  h('td', {}, q.direction === 'out' ? pill('پرداختنی', 'bad') : pill('دریافتنی', 'ok')), h('td', { class: 'lat' }, q.no), h('td', {}, q.bank), h('td', {}, q.customer_name || q.vendor_name || q.party), h('td', { class: 'lat' }, money(q.amount)), h('td', {}, pill(q.statusText, q.status === 'cleared' ? 'ok' : q.status === 'bounced' ? 'bad' : '')),
  h('td', {}, can('accounting', 2) && q.status === 'pending' ? [h('button', { class: 'btn sm', onclick: () => chequeStatus(q, 'cleared') }, 'پاس شد'), ' ', h('button', { class: 'btn sm', onclick: () => chequeStatus(q, 'bounced') }, 'برگشت خورد'), ' '] : null,
    can('accounting', 2) ? h('button', { class: 'btn sm', onclick: () => chequeDialog(q) }, 'ویرایش') : null));
const chequesTable = items => table(['سررسید', 'نوع', 'شماره', 'بانک', 'طرف حساب', 'مبلغ', 'وضعیت', ''], items.map(chequeRow), 'چکی نیست.');
async function chequeStatus(q, st) { try { await POST('staff/cheques', { id: q.id, updated: q.updated, status: st }); toast('چک ' + q.no + ': ' + A().chequeStatuses[st]); route(); } catch (e) { fail(e); } }

async function viewCheques(q) {
  const page = Math.max(1, +q.get('page') || 1), r = await GET('staff/cheques' + qs({ q: q.get('q'), due: q.get('due'), status: q.get('status'), direction: q.get('direction'), page }));
  const hrefOf = p => { const x = new URLSearchParams(q); x.set('page', p); return '#/cheques?' + x; };
  const chip = (label, o) => { const on = Object.entries(o).every(([k, v2]) => (q.get(k) || '') === v2) && [...q.keys()].filter(k => k !== 'q' && k !== 'page').every(k => k in o); return h('button', { class: 'chip' + (on ? ' on' : ''), onclick: () => { location.hash = '#/cheques' + qs(o); } }, label); };
  return h('div', {}, title('چک‌ها', can('accounting', 2) ? h('button', { class: 'btn primary', onclick: () => chequeDialog(null) }, '+ چک') : null),
    h('div', { class: 'row' }, filterBar(q, '#/cheques', null, 'شمارهٔ چک، بانک، طرف حساب…'), h('div', { class: 'chips' }, chip('همه', {}), chip('نزدیک سررسید', { due: 'soon' }), chip('سررسید گذشته', { due: 'late' }), chip('دریافتنی', { direction: 'in' }), chip('پرداختنی', { direction: 'out' }),
      Object.entries(A().chequeStatuses).map(([k, t]) => chip(t, { status: k })))), chequesTable(r.items), pager(r.total, r.per, page, hrefOf));
}

/** A cheque on its own (a guarantee cheque, or one entered before its payment): "also a payment" enters the payment of that customer or supplier with it. */
async function chequeDialog(q) {
  let vendors = []; try { vendors = (await GET('staff/suppliers')).items; } catch (e) { }
  modal(q ? 'چک ' + q.no : 'چک تازه', (b, close) => {
    const dir = select('direction', { in: 'دریافتنی (از دیگران گرفتیم)', out: 'پرداختنی (چک خودمان)' }, q ? q.direction : 'out');
    const f = { no: text('no', q ? q.no : '', { dir: 'ltr', required: true, autofocus: true }), bank: text('bank', q ? q.bank : ''), account: accountSelect('account', q ? q.account : ''), amount: text('amount', q ? q.amount : '', { dir: 'ltr' }),
      issued: h('input', { type: 'date', value: q ? q.issued_at : today() }), due: h('input', { type: 'date', value: q ? q.due_at : '' }), party: text('party', q ? q.party : '', { placeholder: 'اگر مشتری یا فروشندهٔ ثبت‌شده نیست' }), notes: text('notes', q ? q.notes : ''),
      status: select('status', A().chequeStatuses, q ? q.status : 'pending'), vendor: select('vendor_id', Object.assign({ 0: '—' }, Object.fromEntries(vendors.map(x => [x.id, x.name]))), q ? q.vendor_id : 0) };
    const cust = customerPicker(q && q.customer_id ? { id: q.customer_id, name: q.customer_name } : null, false), pay = check('pay', !q, 'به‌عنوان دریافت / پرداخت همین طرف حساب هم ثبت شود');
    const save = async () => {
      const cb = cust.body(); const body = { id: q ? q.id : 0, updated: q ? q.updated : undefined, direction: dir.value, no: digits(f.no.value), bank: f.bank.value, account: f.account.value, amount: digits(f.amount.value), issued_at: f.issued.value, due_at: f.due.value,
        party: f.party.value, notes: f.notes.value, status: f.status.value, vendor_id: +f.vendor.value, customer_id: cb.customer_id || 0, pay: !q && $('input', pay).checked };
      try { await POST('staff/cheques', body); close(); toast('ثبت شد.'); route(); } catch (e) { fail(e); }
    };
    b.append(h('div', { class: 'grid' }, field('نوع', dir), field('شمارهٔ چک', f.no), field('بانک', f.bank), field('مبلغ (تومان)', f.amount), field('تاریخ صدور', f.issued), field('سررسید', f.due), field('وضعیت', f.status), field('حساب', f.account),
      h('div', { class: 'wide' }, h('label', { class: 'lbl' }, 'مشتری (اگر هست)'), cust.el), field('فروشنده (اگر هست)', f.vendor), field('یا نام طرف حساب', f.party), field('شرح', f.notes, '', 'wide'), q ? null : h('div', { class: 'wide' }, pay)),
      h('div', { class: 'row end' }, h('button', { class: 'btn', onclick: close }, 'انصراف'), h('button', { class: 'btn primary', onclick: save }, 'ثبت')));
  }, true);
}

/** The accountant's home: cheques and purchase invoices near their due day, parts nobody has taken up yet, receipts not yet seen in the bank; filled in when the site answers (the home page does not wait for it). */
function duePanel() {
  const box = h('div');
  GET('staff/acc/dash').then(async r => {
    const pending = await GET('staff/shortages?status=pending&per=10').catch(() => ({ items: [], total: 0 }));
    if (!S.dueShown && (r.cheques.length || r.purchases.length)) { S.dueShown = true; toast((r.cheques.length + r.purchases.length) + ' مورد نزدیک سررسید یا موعد تسویه است.', 'err'); }
    if (r.cheques.length) box.append(h('section', { class: 'panel' }, h('h3', {}, 'چک‌های نزدیک سررسید (' + r.cheques.length + ')'), chequesTable(r.cheques)));
    if (r.purchases.length) box.append(h('section', { class: 'panel accent-warn' }, h('h3', {}, 'موعد تسویهٔ فاکتورهای خرید (' + r.purchases.length + ')'),
      table(['موعد', 'فروشنده', 'فاکتور', 'مانده', ''], r.purchases.map(u => h('tr', { class: 'click', onclick: () => { location.hash = '#/purchase/' + u.id; } }, h('td', {}, h('span', { class: 'lat' }, u.due_at_j), ' ', u.days < 0 ? pill(-u.days + ' روز گذشته', 'bad') : u.days <= r.settle_remind ? pill(u.days ? u.days + ' روز مانده' : 'امروز', 'bad') : null),
        h('td', {}, u.vendor_name), h('td', { class: 'lat' }, u.invoice_no || '#' + u.id), h('td', { class: 'lat' }, u.total ? money(u.remaining) : '—'),
        h('td', {}, can('accounting', 2) || can('stock', 2) ? h('button', { class: 'btn sm', onclick: async e => { e.stopPropagation(); try { await POST('staff/purchases/settle', { id: u.id, on: 1 }); toast('تسویه شد.'); route(); } catch (x) { fail(x); } } }, 'تسویه شد') : null))))));
    if (pending.items.length) box.append(h('section', { class: 'panel accent-bad' }, h('h3', {}, 'کسری‌هایی که هنوز تهیه نشده (' + pending.total + ')'),
      table(['قطعه', 'تعداد', 'برای', 'درخواست‌دهنده', 'وضعیت'], pending.items.map(x => clickRow('#/shortages?status=pending', [x.name, x.qty, (x.kindText || '') + ' ' + x.ref, x.who, x.statusText])))));
    if (r.unconfirmed) box.append(h('section', { class: 'panel' }, h('a', { href: '#/payments?direction=in&confirmed=0' }, r.unconfirmed + ' دریافت هنوز تأیید نشده که پولش در بانک دیده نشده است.')));
  }, () => { });
  return box;
}

/* ---------- where an invoice goes, and its delivery ---------- */

/** Who receives the parcel: a name, a mobile and an address that may be other than the customer's own profile (kept on this invoice only). */
function shipBox(v, getCustomer, ro) {
  const s = v.ship_to || {}, f = { name: text('s_name', s.name, { readOnly: ro }), mobile: text('s_mobile', s.mobile, { readOnly: ro, dir: 'ltr' }), province: text('s_province', s.province, { readOnly: ro }), city: text('s_city', s.city, { readOnly: ro }),
    address: area('s_address', s.address, { readOnly: ro, rows: 2 }), postcode: text('s_postcode', s.postcode, { readOnly: ro, dir: 'ltr' }) };
  const fill = () => { const c = getCustomer(); if (!c) return toast('اول مشتری را انتخاب کنید.', 'err'); f.name.value = c.name || ''; f.mobile.value = c.mobile || ''; if (c.address) f.address.value = c.address; };
  const el = h('section', { class: 'panel grid' }, h('div', { class: 'wide row' }, h('h3', {}, 'اطلاعات ارسال'), ro ? null : h('button', { type: 'button', class: 'btn sm', onclick: fill }, 'پر کردن از پروفایل مشتری'), h('small', { class: 'muted' }, 'اگر خالی بماند، مشخصات مشتری روی برچسب می‌آید. همین‌جا ثبت می‌شود و فقط برای همین فاکتور است.')),
    field('نام گیرنده', f.name), field('موبایل گیرنده', f.mobile), field('استان', f.province), field('شهر', f.city), field('آدرس', f.address, '', 'wide'), field('کد پستی', f.postcode));
  return { el, get: () => Object.fromEntries(Object.entries(f).map(([k, i]) => [k, i.value])) };
}

const SHIP_STATE = { ready: 'آمادهٔ ارسال', sent: 'ارسال شد', delivered: 'به دست مشتری رسید' };
const shipPill = v => v.ship_state ? pill(SHIP_STATE[v.ship_state] + (v.ship_state === 'delivered' && v.delivered_at_j ? ' — ' + v.delivered_at_j : v.ship_state === 'sent' && v.sent_at_j ? ' — ' + v.sent_at_j : ''), v.ship_state === 'delivered' ? 'ok' : v.ship_state === 'ready' ? 'bad' : '') : null;

/** On a final sale: where it is on its way, with the buttons of the secretary's steps. */
function deliveryPanel(v) {
  const may = can('accounting', 2) || can('payments', 2);
  return h('section', { class: 'panel' }, h('div', { class: 'row' }, h('h3', {}, 'ارسال و تحویل'), shipPill(v), v.delivered_by ? h('small', { class: 'muted' }, 'ثبت: ' + v.delivered_by) : null,
    may ? shipButtons(v) : null, h('button', { class: 'btn sm', onclick: () => printAddress(v) }, 'چاپ برچسب آدرس')));
}
/** The steps: sent (to the courier or post) and delivered (the customer has it), each with the day (today unless the box asks otherwise). */
function shipButtons(v) {
  const act = async (action, at) => { try { await POST('staff/outbox/act', { id: v.id, action, at }); toast('ثبت شد.'); route(); } catch (e) { fail(e); } };
  const when = (label, action) => h('button', { class: 'btn sm' + (action === 'delivered' ? ' primary' : ''), onclick: () => modal(label, (b, close) => { const d = dateIn(today());
    b.append(field('تاریخ', d), h('div', { class: 'row end' }, h('button', { class: 'btn', onclick: close }, 'انصراف'), h('button', { class: 'btn primary', onclick: () => { close(); act(action, d.value); } }, 'ثبت'))); }) }, label);
  return h('span', { class: 'row' }, v.ship_state === 'ready' || !v.ship_state ? when('ارسال شد', 'sent') : null, v.ship_state !== 'delivered' ? when('به دست مشتری رسید', 'delivered') : h('button', { class: 'btn sm', onclick: () => act('ready') }, 'برگشت به آمادهٔ ارسال'));
}

/** The secretary's list: sales that are final and not yet with the customer (and the last few delivered). */
async function viewOutbox() {
  const r = await GET('staff/outbox'), open = r.items.filter(v => v.ship_state !== 'delivered'), done = r.items.filter(v => v.ship_state === 'delivered');
  navBadge('#/outbox', r.items.filter(v => v.ship_state === 'ready').length);
  const row = v => h('tr', {}, h('td', { class: 'lat' }, '#' + (v.no || v.id)), h('td', {}, h('a', { href: '#/invoice/' + v.id }, v.customer_name)), h('td', {}, (v.ship_to.name || v.customer_name) + ' — ' + [v.ship_to.province, v.ship_to.city].filter(Boolean).join('، '), h('div', { class: 'muted' }, v.ship_to.address || v.customer_address || '')),
    h('td', { class: 'lat' }, v.ship_to.mobile || v.customer_mobile), h('td', {}, shipPill(v)), h('td', { class: 'row' }, can('accounting', 2) || can('payments', 2) ? shipButtons(v) : null, h('button', { class: 'btn sm', onclick: () => printAddress(v, r.shop) }, 'برچسب آدرس'), h('button', { class: 'btn sm', onclick: () => shipAddressDialog(v) }, 'ویرایش آدرس')));
  const heads = ['فاکتور', 'مشتری', 'گیرنده و آدرس', 'موبایل', 'وضعیت', ''];
  return h('div', {}, title('ارسال بسته‌ها', h('span', { class: 'muted' }, 'فاکتورهای قطعی‌شده‌ای که باید فرستاده شوند')),
    h('section', { class: 'panel' + (open.length ? ' accent-warn' : '') }, h('h3', {}, 'برای ارسال (' + open.length + ')'), table(heads, open.map(row), 'بسته‌ای برای ارسال نیست.')),
    h('section', { class: 'panel' }, h('h3', {}, 'تحویل‌شده‌های اخیر'), table(heads, done.map(row), 'هنوز تحویلی ثبت نشده.')));
}

/** The address of a sale already final (the secretary corrects it before posting). */
function shipAddressDialog(v) {
  modal('آدرس ارسال فاکتور ' + (v.no || ''), (b, close) => {
    const box = shipBox(Object.assign({}, v, { ship_to: Object.assign({ name: v.customer_name, mobile: v.customer_mobile, address: v.customer_address }, v.ship_to && Object.values(v.ship_to).some(Boolean) ? v.ship_to : {}) }), () => ({ name: v.customer_name, mobile: v.customer_mobile, address: v.customer_address }), false);
    b.append(box.el, h('div', { class: 'row end' }, h('button', { class: 'btn', onclick: close }, 'انصراف'), h('button', { class: 'btn primary', onclick: async () => { try { await POST('staff/outbox/act', { id: v.id, action: 'address', ship_to: box.get() }); close(); toast('آدرس ثبت شد.'); route(); } catch (e) { fail(e); } } }, 'ثبت')));
  });
}

/** The sticker for the parcel: the shop (the sender) small on top, the destination below it as large as the strip allows, the city and province biggest. */
async function printAddress(v, shop) {
  if (!shop) { try { shop = (await GET('staff/outbox')).shop; } catch (e) { shop = {}; } }
  const s = Object.assign({}, shopInfo(), shop && shop.name ? shop : {}), to = Object.assign({ name: v.customer_name, mobile: v.customer_mobile, address: v.customer_address }, Object.fromEntries(Object.entries(v.ship_to || {}).filter(([, x]) => x)));
  printWindow('برچسب آدرس فاکتور ' + (v.no || ''), { kind: 'addr', keys: ['addr'], forms: { addr: { v, s, to } }, build: () => h('div', { class: 'addrlabel' },
    h('div', { class: 'from' }, h('small', {}, 'فرستنده'), h('b', {}, s.name || ''), h('div', {}, s.address || ''), h('div', { class: 'n' }, s.phone || '')),
    h('div', { class: 'to' }, h('small', {}, 'گیرنده'), h('div', { class: 'where' }, to.province ? h('span', { class: 'prov' }, to.province) : null, to.city ? h('span', { class: 'city' }, to.city) : null),
      h('div', { class: 'who' }, to.name || ''), h('div', { class: 'tel n' }, to.mobile || ''), h('div', { class: 'addr' }, to.address || ''), to.postcode ? h('div', { class: 'post' }, 'کد پستی: ', h('span', { class: 'n' }, to.postcode)) : null)) });
}

/** The menu badge and a note on the home page: sales that are ready to be sent. */
async function outboxBadge(first) {
  if (!S.me || !(can('accounting') || can('payments'))) return;
  try { const r = await GET('staff/outbox'), n = r.items.filter(v => v.ship_state === 'ready').length; navBadge('#/outbox', n); if (n && first && !S.outShown) { S.outShown = true; toast(n + ' فاکتور تأییدشده آمادهٔ ارسال است.', 'err'); } return r; } catch (e) { }
}
function outboxPanel() {
  const box = h('div');
  outboxBadge(true).then(r => { const open = r ? r.items.filter(v => v.ship_state === 'ready') : []; if (open.length) box.append(h('section', { class: 'panel accent-warn' }, h('h3', {}, 'فاکتورهای تأییدشده، آمادهٔ ارسال (' + open.length + ')'),
    table(['فاکتور', 'مشتری', 'شهر'], open.map(v => clickRow('#/outbox', ['#' + (v.no || v.id), v.customer_name, [v.ship_to.province, v.ship_to.city].filter(Boolean).join('، ')]))))); });
  return box;
}
setInterval(() => outboxBadge(false), 300000);

/* ---------- a customer's account (on the customer page) ---------- */
/** Where a row of the account leads: its invoice, service or purchase, or the payment's own window (r: the account, whose lists hold the payment). Null: nowhere. */
function accountGo(x, r) {
  if (['invoice', 'job', 'purchase'].includes(x.ref)) return () => { location.hash = '#/' + x.ref + '/' + x.id; };
  if (isTemp(x.id)) return null;   // still in the queue
  const p = x.ref === 'payment' && can('accounting', 2) && r.payments.concat(r.received ? r.received.items : []).find(y => y.id === x.id);
  return p ? () => paymentDialog({ payment: p, invoices: r.invoices }) : null;
}
/** The customer page's money: `pill` (the balance, for the title), `debts` (what is owed and for what, both ways) and `history` (the running account, invoices, payments, cheques). */
async function accountSection(c) {
  let r; try { r = await GET('staff/customers/' + c.id + '/account'); } catch (e) { return { pill: null, debts: h('p', { class: 'err' }, e.message), history: null }; }
  const bal = r.balance, state = () => pill((bal > 0 ? 'بدهکار ' : bal < 0 ? 'بستانکار ' : 'تسویه ') + money(Math.abs(bal)), bal > 0 ? 'bad' : 'ok');
  const remove = async x => { if (!await ask('«' + x.text + '» به مبلغ ' + money(x.debit || x.credit) + ' پاک شود؟', 'پاک کن')) return; try { await POST('staff/dues/delete', { id: x.id }); toast('پاک شد.'); route(); } catch (e) { fail(e); } };
  const sec = h('section', { class: 'panel' }, h('div', { class: 'title' }, h('h3', {}, 'حساب مشتری'),
    h('div', { class: 'row' }, state(), r.site ? pill('حساب سایت: ' + r.site.login) : null,
      can('accounting', 2) ? h('a', { class: 'btn', href: '#/invoice/new?cid=' + c.id }, '+ فاکتور') : null, h('button', { class: 'btn', onclick: () => printForm('account', { c, r }, 'صورت‌حساب ' + c.name) }, 'چاپ صورت‌حساب'), can('accounting', 2) || can('payments', 2) ? h('button', { class: 'btn primary', onclick: () => paymentDialog({ customer: c, direction: 'in', invoices: r.invoices }) }, '+ واریزی') : null)),
    table(['تاریخ', 'شرح', 'بدهکار', 'بستانکار', 'مانده'], r.ledger.map(x => h('tr', { class: (accountGo(x, r) ? 'click' : '') + (x.dead ? ' muted' : ''), onclick: () => { const go = accountGo(x, r); if (go) go(); } },
      h('td', { class: 'lat' }, x.at_j), h('td', {}, x.ref === 'due' ? [pill(x.type), ' ', x.text, can('accounting', 2) ? [' ', h('button', { type: 'button', class: 'btn sm', onclick: () => remove(x) }, 'حذف')] : null] : [x.text, ' ', waits(x)]), h('td', {}, x.debit ? money(x.debit) : ''), h('td', {}, x.credit ? money(x.credit) : ''), h('td', {}, money(x.balance)))), 'گردش مالی ثبت نشده است.'));
  const out = h('div', {}, sec), got = r.received;   // money customers paid into this person's account for us: how many, how much, from whom and how (from plugin 2.28)
  if (got && got.count) out.append(h('section', { class: 'panel received' }, h('div', { class: 'title' }, h('h3', {}, 'پول‌هایی که به حساب این شخص آمده'), h('div', { class: 'row' }, pill(got.count + ' واریزی'), pill('جمع ' + money(got.total), 'ok'))),
    h('p', { class: 'muted' }, 'مشتری‌ها این مبلغ‌ها را به جای ما به حساب این شخص ریخته‌اند؛ در «حساب مشتری» بدهکار او شده و از طلبش از ما کم می‌شود.'), paymentsTable(got.items), got.count > got.items.length ? h('p', { class: 'muted' }, got.items.length + ' واریزی آخر نشان داده شده است.') : null));
  if (r.invoices.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'فاکتورها و پیش‌فاکتورها'), table(['فاکتور', 'تاریخ', 'وضعیت', 'تخفیف', 'مبلغ', 'پرداخت‌شده', 'مانده'], r.invoices.map(v => clickRow('#/invoice/' + v.id, [kindPill(v), h('span', { class: 'lat' }, v.at_j), stPill(v), v.discount ? money(v.discount) : '', money(v.total), settled(v) ? money(v.paid) : '', leftOf(v)])))));
  if (r.payments.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'واریزی‌ها و پرداخت‌ها'), paymentsTable(r.payments)));
  if (r.cheques.length) out.append(h('section', { class: 'panel' }, h('h3', {}, 'چک‌ها'), chequesTable(r.cheques)));
  return { pill: state(), debts: debtPanel(c, r), history: out };
}

/** Says when the debts written by hand may be missing or old: the account was worked out on this PC and the site's plugin (before 2.32) does not send them along. */
const duesNote = r => r.unsent ? h('p', { class: 'waitnote', role: 'status' }, 'برای این شخص چیزی در صف ارسال است که هنوز در این مانده حساب نشده؛ بعد از رسیدن به سایت حساب می‌شود.') : r.dues_at === undefined ? null : h('p', { class: 'waitnote', role: 'status' }, 'اتصال به سایت نیست. ' + (r.dues_at ? 'بدهی و طلب‌هایی که دستی ثبت شده‌اند تا ' + r.dues_at + ' در این حساب هستند.' : 'اگر برای این شخص بدهی یا طلب دستی ثبت شده باشد، در این حساب نیست.'));
/** What the customer owes and is owed, item by item (each invoice and service less its own payments; money tied to none is set off among itself). */
function debtPanel(c, r) {
  const o = r.open; if (!o) return h('p', { class: 'muted' }, 'برای ریز بدهی و ثبت طلب مشتری، افزونهٔ سایت باید نسخهٔ ۲٫۱۸ یا تازه‌تر باشد.');
  const items = (list, empty) => table(['تاریخ', 'بابت', 'مبلغ', 'تسویه‌شده', 'مانده'], list.map(x => { const go = accountGo(x, r);
    return h('tr', go ? { class: 'click', onclick: go } : {}, h('td', { class: 'lat' }, x.at_j), h('td', {}, h('b', {}, x.text), ' ', waits(x), x.what ? h('div', { class: 'muted' }, x.what) : null),
      h('td', {}, money(x.amount)), h('td', {}, x.settled ? money(x.settled) : ''), h('td', {}, h('b', {}, money(x.left)))); }), empty);
  const card = (label, v, cls) => h('div', { class: 'card ' + cls }, h('b', {}, money(v)), h('span', {}, label));
  return h('section', { class: 'panel debts' }, h('div', { class: 'title' }, h('h3', {}, 'بدهی و طلب'), can('accounting', 2) ? h('div', { class: 'row' },
      h('button', { type: 'button', class: 'btn', onclick: () => dueDialog(c, 'credit') }, '+ طلب مشتری از ما'), h('button', { type: 'button', class: 'btn', onclick: () => dueDialog(c, 'debit') }, '+ بدهی دیگر مشتری')) : null),
    duesNote(r), h('div', { class: 'cards' }, card('کل بدهی مشتری', o.owes_total, 'owes'), card('طلب مشتری از ما', o.owed_total, 'owed'), card(r.balance > 0 ? 'مانده: مشتری بدهکار است' : r.balance < 0 ? 'مانده: ما بدهکاریم' : 'حساب تسویه است', Math.abs(r.balance), 'net')),
    h('h4', {}, 'ریز بدهی مشتری'), items(o.owes, 'بدهی بازی ندارد.'),
    o.owed.length ? [h('h4', {}, 'ریز طلب مشتری از ما'), items(o.owed)] : null,
    o.owed.length || r.ledger.some(x => x.ref === 'due') ? h('p', { class: 'muted' }, 'از هر فاکتور و سرویس فقط پولی کم شده که به خودِ آن ثبت شده است. پول بدون فاکتور و طلب و بدهیِ دستی با هم تهاتر می‌شوند، از قدیمی‌ترین؛ ستون «تسویه‌شده» همین را نشان می‌دهد و همهٔ ردیف‌ها در «حساب مشتری» پایین‌تر هستند.') : null);
}

/** A debt or credit no document stands for: other work, a balance from before, money the shop owes the customer. */
function dueDialog(c, side) {
  modal((side === 'credit' ? 'طلب مشتری از ما — ' : 'بدهی دیگر مشتری — ') + c.name, (b, close) => {
    const amount = text('amount', '', { dir: 'ltr', autofocus: true }), words = moneyInput(amount), at = h('input', { type: 'date', value: today() });
    const why = text('text', '', { maxLength: 255, placeholder: side === 'credit' ? 'مثلاً: پول قطعهٔ برگشتی که هنوز پس نداده‌ایم' : 'مثلاً: خدمات شبکه در محل، ماندهٔ حساب قبلی' });
    const ok = h('button', { type: 'button', class: 'btn primary', onclick: () => save() }, 'ثبت');
    const save = async () => {
      if (ok.disabled) return;
      if (!+digits(amount.value).replace(/\D/g, '')) return toast('مبلغ را بنویسید.', 'err');
      if (!why.value.trim()) return toast('بنویسید بابت چیست.', 'err');
      ok.disabled = true;
      try { await POST('staff/dues', { customer_id: c.id, side, amount: digits(amount.value), at: at.value, text: why.value.trim() }); close(); toast('ثبت شد.'); route(); } catch (e) { ok.disabled = false; fail(e); }
    };
    b.append(h('div', { class: 'grid' }, field('مبلغ (تومان)', amount, words), field('تاریخ', at), field('بابت', why, '', 'wide')), h('p', { class: 'muted' }, 'پولی جابه‌جا نمی‌شود و فروشی ثبت نمی‌شود؛ فقط حساب این مشتری تغییر می‌کند. برای پرداخت یا دریافت پول، «+ واریزی» را بزنید.'),
      h('div', { class: 'row end' }, h('button', { type: 'button', class: 'btn', onclick: close }, 'انصراف'), ok));
    b.addEventListener('keydown', e => { if (e.key === 'Enter' && e.target.tagName === 'INPUT') { e.preventDefault(); save(); } });
  });
}

/* ---------- the period's money ---------- */
async function viewAccSummary(q) {
  const r = await GET('staff/acc/summary' + qs({ period: q.get('period'), from: q.get('from'), to: q.get('to') }));
  const card = (label, v, note) => h('div', { class: 'card' }, h('b', { class: 'lat' }, v), h('span', {}, label), note ? h('small', { class: 'err' }, note) : null);
  const m = v => Number(v).toLocaleString('en-US');
  const ins = r.flow.filter(x => x.direction === 'in'), outs = r.flow.filter(x => x.direction === 'out');
  return h('div', {}, title('خلاصهٔ مالی', h('span', { class: 'muted' }, r.from_j + ' تا ' + r.to_j), h('span', { class: 'pill' }, 'مبالغ به تومان')),
    h('div', { class: 'chips filters' }, Object.entries(r.periods).map(([k, p]) => h('button', { class: 'chip' + (q.get('period') === k || (!q.get('period') && k === 'month') ? ' on' : ''), onclick: () => { location.hash = '#/acc' + qs({ period: k }); } }, p.label))),
    h('div', { class: 'cards' }, card('فروش (' + r.sales.count + ' فاکتور)', m(r.sales.total)), card('برگشت از فروش', m(r.returns.total)), card('فروش خالص', m(r.net)), r.profit != null ? card('سود فاکتورها', m(r.profit), r.missing_cost ? r.missing_cost + ' ردیف قیمت خرید ندارد' : '') : null,
      card('دریافتی', m(ins.reduce((s, x) => s + x.amount, 0))), card('پرداختی', m(outs.reduce((s, x) => s + x.amount, 0))), card('هزینه‌ها', m(r.expenses.reduce((s, x) => s + x.amount, 0))),
      r.services ? [card('سرویس‌های تمام‌شده (' + r.services.count + ')', m(r.services.total)), card('تخفیف فاکتورها و سرویس‌ها', m(r.sales.discount + r.services.discount))] : null),
    h('div', { class: 'two' }, h('section', { class: 'panel' }, h('h3', {}, 'دریافت و پرداخت به روش'), table(['روش', 'دریافت', 'پرداخت'], [...new Set(r.flow.map(x => x.method))].map(k => h('tr', {}, h('td', {}, r.flow.find(x => x.method === k).methodText || A().methods[k]),
      h('td', { class: 'lat' }, m((ins.find(x => x.method === k) || { amount: 0 }).amount)), h('td', { class: 'lat' }, m((outs.find(x => x.method === k) || { amount: 0 }).amount)))))),
      h('section', { class: 'panel' }, h('h3', {}, 'هزینه‌ها'), table(['سرفصل', 'مبلغ'], r.expenses.map(x => h('tr', {}, h('td', {}, x.category), h('td', { class: 'lat' }, m(x.amount))))))),
    h('div', { class: 'two' }, h('section', { class: 'panel' }, h('h3', {}, 'موجودی حساب‌ها (از ابتدا)'), table(['حساب', 'مانده'], r.accounts.map(x => h('tr', {}, h('td', {}, x.account), h('td', { class: 'lat' }, m(x.balance)))))),
      h('section', { class: 'panel' }, h('h3', {}, 'بیشترین بدهی مشتریان'), table(['مشتری', 'موبایل', 'بدهی'], r.debtors.map(x => clickRow('#/customer/' + x.customer_id, [x.name, h('span', { class: 'lat' }, x.mobile), money(x.balance)]))))),
    r.cheques.length ? h('section', { class: 'panel' }, h('h3', {}, 'چک‌های نزدیک سررسید'), chequesTable(r.cheques)) : null,
    h('p', { class: 'muted' }, 'سود فاکتورها = فروش − قیمت خرید ردیف‌ها − تخفیف (بدون مالیات). موجودی حساب‌ها از همهٔ دریافت‌ها و پرداخت‌ها و پرداخت‌های سرویس است؛ چک تا پاس نشود در حساب نیست.'));
}

/* ---------- the ledger (trial balance, worked out from the documents; its own "ledger" area) ---------- */
async function viewLedger(q) {
  const r = await GET('staff/acc/ledger' + qs({ from: q.get('from'), to: q.get('to'), entries: 1 }));
  const m = v => Number(v).toLocaleString('en-US'), acct = {};
  r.rows.forEach(x => { acct[x.code] = x.name; });
  return h('div', {}, title('دفتر کل و تراز آزمایشی', h('span', { class: 'muted' }, (r.from_j ? r.from_j + ' تا ' : 'تا ') + r.to_j), h('span', { class: 'pill' }, 'مبالغ به تومان'),
    r.balanced ? pill('بدهکار = بستانکار', 'ok') : pill('تراز نیست: ' + r.unbalanced.join('، '), 'bad')),
    h('section', { class: 'panel' }, table(['کد', 'حساب', 'بدهکار', 'بستانکار', 'مانده (بدهکار − بستانکار)'], r.rows.map(x => h('tr', {}, h('td', { class: 'lat' }, x.code), h('td', {}, x.name), h('td', { class: 'lat' }, m(x.debit)), h('td', { class: 'lat' }, m(x.credit)), h('td', { class: 'lat' }, m(x.balance)))
      ).concat([h('tr', {}, h('td', {}), h('td', {}, h('b', {}, 'جمع')), h('td', { class: 'lat' }, m(r.debit)), h('td', { class: 'lat' }, m(r.credit)), h('td', {}))]))),
    h('section', { class: 'panel' }, h('h3', {}, 'اسناد (۳۰۰ سند آخر)'), table(['تاریخ', 'سند', 'ردیف‌ها'], (r.entries || []).slice().reverse().map(e => h('tr', {}, h('td', {}, e.at_j), h('td', {}, e.text),
      h('td', { class: 'lat' }, e.lines.map(l => (l[1] ? 'بد ' + l[0] + ' ' + m(l[1]) : 'بس ' + l[0] + ' ' + m(l[2]))).join(' | ')))))),
    h('p', { class: 'muted' }, 'دفتر کل از خود فاکتورها، سرویس‌ها، پرداخت‌ها، چک‌ها و فاکتورهای خرید حساب می‌شود و چیزی جدا ذخیره نمی‌کند. سرویس وقتی آماده یا تحویل شود حساب می‌شود، به تاریخ تحویل (تا تحویل نشده، تاریخ پذیرش). خرجی که برای سرویس داده‌اید (هزینهٔ پرداخت‌شده) در آن نیست، مگر آن را جدا به‌عنوان هزینه ثبت کنید. چک به وضعیت امروزش حساب می‌شود.'));
}
