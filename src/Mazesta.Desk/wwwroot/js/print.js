// Printing: the invoice's templates (the customer's A4 page, an A5 one, the assembly sheet), a service's intake receipt and the label. Each is shown as a page of its real
// size with its look chosen beside it, then printed. The look, the shop's header and the ready texts are this PC's own (prefs.print); the lines and the amounts always
// come from the saved record - the preview never changes them.

/* ---------- what is kept ---------- */
const PAPER = { A4: [210, 297], A5: [148, 210] };
const BASE = { paper: 'A4', land: false, margin: 10, font: '', size: 10, color: '#14533c', fa: true };
const SHEETS = {
  full: { name: 'فاکتور مشتری (A4)', d: Object.assign({}, BASE, { logo: true, seller: true, buyer: true, no: true, cat: true, serials: true, warranty: true, words: true, pays: true, pay: true, notes: true, sign: true }) },
  a5: { name: 'فاکتور A5 (کالای کم)', d: Object.assign({}, BASE, { paper: 'A5', margin: 7, size: 8.5, logo: true, seller: true, buyer: true, no: true, cat: false, serials: true, warranty: true, words: true, pays: true, pay: true, notes: true, sign: true }) },
  assembly: { name: 'برگهٔ اسمبل (بدون قیمت)', d: Object.assign({}, BASE, { size: 11, logo: true, no: false, cat: true, serials: true, address: false, tick: true, notes: true, sign: true }) },
  receipt: { name: 'رسید پذیرش', d: Object.assign({}, BASE, { paper: 'A5', size: 10.5, logo: true, qr: true, notes: true, sign: true }) },
  label: { name: 'برچسب', d: { w: 70, h: 50, font: 'Segoe UI', size: 9, fa: false } },
  case: { name: 'شناسنامهٔ دستگاه (پشت کیس)', d: { w: 100, h: 70, font: 'Segoe UI', size: 8.5, fa: false } },
  addr: { name: 'برچسب آدرس بسته', d: { w: 80, h: 200, font: '', size: 11, fa: true } },
};
const FLAGS = { logo: 'لوگو', seller: 'مشخصات فروشنده', buyer: 'مشخصات خریدار', no: 'شمارهٔ فاکتور', cat: 'ستون نوع کالا', serials: 'سریال‌ها', warranty: 'گارانتی', words: 'مبلغ به حروف', pays: 'دریافتی‌ها و مانده', pay: 'اطلاعات واریز', address: 'نشانی مشتری', tick: 'ستون تیک مونتاژ', qr: 'کد QR', notes: 'توضیحات', sign: 'جای امضا' };
const NOTE_KINDS = { sale: 'فاکتور فروش', proforma: 'پیش‌فاکتور', return: 'برگشت از فروش', assembly: 'برگهٔ اسمبل', receipt: 'رسید پذیرش' };

const printCfg = () => Object.assign({ shop: {}, notes: null, tpl: {}, last: {}, forms: [] }, prefs.get().print || {});
const setPrint = o => prefs.set({ print: Object.assign(printCfg(), o) });
/** A template's look: its own start, then what the older settings held (the receipt's paper, the label's size), then what was chosen in the preview. */
function sheetOpts(key) {
  const form = formOf(key); if (form) return Object.assign({}, form.page, { notes: formHas(form, 'notes'), pays: formHas(form, 'totals', 'pays'), flow: formHas(form, 'items') });   // a drawn form carries its own look, the same on every PC
  const p = prefs.get(), old = key === 'receipt' ? { paper: p.paper } : key === 'label' ? { w: p.labelW, h: p.labelH } : {};
  return Object.assign({}, SHEETS[key].d, old, printCfg().tpl[key]);
}
/** The seller as it is printed: what was written on this PC, else what the site's settings page says. */
function shopInfo() {
  const s = printCfg().shop, a = (S.cfg && S.cfg.acc) || {}, p = prefs.get();
  return Object.assign({}, s, { name: s.name || a.shop || p.shop, phone: s.phone || a.phone || p.phone, address: s.address || a.address || '', foot: s.foot || a.foot || '' });
}
const defaultNotes = () => [
  { id: 'warranty', title: 'گارانتی', text: 'برای استفاده از خدمات گارانتی، ارائهٔ این فاکتور لازم است.', on: ['sale'] },
  { id: 'valid', title: 'اعتبار پیش‌فاکتور', text: 'قیمت‌ها تا تاریخ اعتبار درج‌شده معتبر است.', on: ['proforma'] },
  { id: 'receipt', title: 'همراه داشتن رسید', text: prefs.get().foot, on: ['receipt'] },
  { id: 'build', title: 'کنترل اسمبل', text: 'سریال قطعات و نتیجهٔ کنترل نهایی روی همین برگه ثبت شود.', on: ['assembly'] },
];
const printNotes = () => printCfg().notes || defaultNotes();

/* ---------- pieces of a page ---------- */
/** Numbers of one page: Persian digits when chosen, always read left to right. Names, models and serials are never rewritten. */
function numbers(o) {
  const fa = x => o.fa ? String(x).replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[d]) : String(x);
  const n = x => x == null || x === '' ? null : h('span', { class: 'n' }, fa(x));
  return { fa, n, m: v => n(v == null ? '—' : Number(v).toLocaleString('en-US')) };
}
const kv = rows => { const r = rows.filter(x => x && x[1] != null && x[1] !== '' && x[1] !== false); return r.length ? h('dl', {}, r.map(x => h('div', {}, h('dt', {}, x[0]), h('dd', {}, x[1])))) : null; };
const box = (head, rows) => h('section', { class: 'box' }, h('h3', {}, head), kv(rows));
function sheetHead(o, title, meta, extra) {
  const s = shopInfo(), N = numbers(o);
  return h('header', {}, h('div', { class: 'shop' }, o.logo && s.logo ? h('img', { class: 'logo', src: s.logo, alt: '' }) : null,
    h('div', {}, h('h1', {}, s.name), s.slogan ? h('p', {}, s.slogan) : null, s.web ? h('p', {}, h('span', { class: 'n' }, s.web)) : null, !o.seller && s.phone ? h('p', {}, N.n(s.phone)) : null, !o.seller && s.address ? h('p', {}, N.fa(s.address)) : null)),
    h('h2', {}, title), h('div', { class: 'meta' }, kv(meta), extra || null));
}
const sellerBox = (o, head) => { const s = shopInfo(), N = numbers(o); return box(head || 'فروشنده', [['نام', s.name], ['شناسه / کد ملی', N.n(s.nid)], ['کد اقتصادی', N.n(s.eco)], ['شمارهٔ ثبت', N.n(s.reg)], ['تلفن', N.n(s.phone)], ['کد پستی', N.n(s.postal)], ['نشانی', s.address ? N.fa(s.address) : '']]); };
const noteBlock = (o, texts) => o.notes && texts.length ? h('section', { class: 'notes' }, h('h3', {}, 'توضیحات'), texts.map(t => h('p', {}, t))) : null;
const signs = (o, names) => o.sign ? h('div', { class: 'sign' }, names.map(t => h('span', {}, t))) : null;
// the end of a page stays together: the signatures are not parted from the text under them
const tail = (...kids) => h('div', { class: 'tail' }, kids);
const catCell = (o, x) => o.cat ? h('td', { class: 'cat' }, (S.cfg.categories || {})[x.category] || '') : undefined;
const serialList = list => list.map((s, i) => [i ? '، ' : null, h('span', { class: 'n serialno' }, s)]);
// a cell left out by its template is `undefined`; an empty one is still a cell
const itemsTable = (heads, rows) => h('table', { class: 'lines' }, h('thead', {}, h('tr', {}, heads.filter(Boolean).map(x => h('th', {}, x)))), h('tbody', {}, rows.map(r => h('tr', {}, r.filter(c => c !== undefined)))));

/* ---------- the invoice ---------- */
// a payment by a bounced or cancelled cheque never arrived: the site leaves it out of what was paid, and so does the page
const deadPay = p => !!p.cheque && (p.cheque.status === 'bounced' || p.cheque.status === 'cancelled');
/** The invoice's amounts as every page prints them: `rows` of its totals box and `sections`, the tables of what was received. */
function invoiceMoney(v, o, more) {
  const N = numbers(o), settled = (v.kind === 'sale' || v.kind === 'return') && v.status === 'final';
  // received and remaining are the invoice's own account; a ticked deposit not tied to it (علی‌الحساب) is shown apart, never mixed into them
  const pays = settled && o.pays ? (v.payments || []).filter(p => !deadPay(p)) : [], held = settled && o.pays ? more.extra : [];
  const sign = p => (p.direction === 'in') === (v.kind === 'sale') ? 1 : -1;   // on a return, money paid back is what settles it
  const sum = list => list.reduce((a, p) => a + sign(p) * p.amount, 0), paid = sum(pays), left = v.total - paid, adv = sum(held);
  const rest = (n, owed, over, even, cls) => n > 0 ? [owed, n, cls] : n < 0 ? [over, -n, cls] : [even, 0, cls];
  const how = p => [p.methodText, p.cheque ? [' ', N.n(p.cheque.no), p.cheque.due_at_j ? [' — سررسید ', N.n(p.cheque.due_at_j)] : null, p.cheque.status === 'pending' ? ' (در جریان)' : null] : null];
  const paySection = (title, list, cls) => list.length ? h('section', { class: cls }, h('h3', {}, title), itemsTable(['تاریخ', 'روش', 'پیگیری', 'مبلغ (تومان)'], list.map(p => [h('td', {}, N.n(p.at_j)), h('td', {}, how(p)), h('td', {}, N.n(p.tx)), h('td', { class: 'amt' }, sign(p) < 0 ? 'برگشتی ' : null, N.m(p.amount))]))) : null;
  return { settled, paid, left, sections: [paySection(v.kind === 'return' ? 'مبالغ بازپرداخت‌شده' : 'دریافتی‌ها', pays, 'pays'), paySection('علی‌الحساب (به این فاکتور وصل نیست)', held, 'pays held')],
    rows: [['جمع کل', v.subtotal], v.discount ? ['تخفیف', v.discount] : null, v.discount && v.tax ? ['پس از تخفیف', v.subtotal - v.discount] : null, v.tax ? ['مالیات بر ارزش افزوده (' + N.fa(v.tax_pct) + '٪)', v.tax] : null, ['مبلغ قابل پرداخت', v.total, 'big'],
      settled && o.pays ? [v.kind === 'return' ? 'بازپرداخت‌شده' : 'دریافت‌شده', paid, 'paid'] : null, settled && o.pays ? rest(left, 'مانده', 'اضافه‌دریافت (بستانکار)', 'مانده (تسویه)', 'left') : null,
      held.length ? ['علی‌الحساب', adv, 'held'] : null, held.length ? rest(left - adv, 'مانده پس از کسر علی‌الحساب', 'بستانکار پس از کسر علی‌الحساب', 'تسویه با علی‌الحساب', 'after') : null].filter(Boolean) };
}
const totalsBox = (o, rows) => h('dl', { class: 'totals' }, rows.map(x => h('div', { class: x[2] || '' }, h('dt', {}, x[0]), h('dd', {}, numbers(o).m(x[1])))));
const invoiceStamp = v => v.status === 'void' ? 'باطل شده' : v.status === 'draft' && v.kind !== 'proforma' ? 'پیش‌نویس' : '';
function invoiceSheet(v, o, more) {
  const N = numbers(o), s = shopInfo(), sums = invoiceMoney(v, o, more), stamp = invoiceStamp(v);
  return h('div', { class: 'sheet invoice' },
    sheetHead(o, v.kindText, [o.no ? ['شماره', N.n(v.no || '—')] : null, ['تاریخ', N.n(v.at_j)], v.kind === 'proforma' ? ['اعتبار تا', N.n(v.valid_until_j)] : null],
      stamp ? h('div', { class: 'stamp' }, stamp) : null),
    o.seller || o.buyer ? h('div', { class: 'parties' }, o.seller ? sellerBox(o) : null, o.buyer ? box('خریدار', [['نام', v.customer_name], ['موبایل', N.n(v.customer_mobile)], ['کد ملی', N.n(v.customer_national_id)], ['نشانی', v.customer_address ? N.fa(v.customer_address) : '']]) : null) : null,
    itemsTable(['ردیف', o.cat ? 'نوع' : null, 'شرح کالا یا خدمت', 'تعداد', 'قیمت واحد (تومان)', 'مبلغ (تومان)'], v.items.map((x, i) => { const sn = o.serials && x.serials.length, w = o.warranty && x.warranty_months;
      return [h('td', { class: 'c' }, N.n(i + 1)), catCell(o, x),
        h('td', { class: 'desc' }, h('bdi', {}, x.name), sn || w ? h('div', { class: 'sub' }, w ? h('span', {}, N.n(x.warranty_months), ' ماه گارانتی') : null, sn ? h('span', {}, 'سریال: ', serialList(x.serials)) : null) : null),
        h('td', { class: 'c' }, N.n(x.qty)), h('td', { class: 'amt' }, N.m(x.unit_price)), h('td', { class: 'amt' }, N.m(x.line_total))]; })),
    h('div', { class: 'bottom' },
      h('div', { class: 'side' }, o.words && v.total > 0 ? h('p', { class: 'words' }, 'مبلغ به حروف: ', h('b', {}, toWords(v.total) + ' تومان')) : null,
        sums.sections,
        o.pay && s.pay && v.kind !== 'return' ? h('p', { class: 'payinfo' }, 'اطلاعات واریز: ', N.fa(s.pay)) : null, noteBlock(o, (v.notes ? [v.notes] : []).concat(more.notes))),
      totalsBox(o, sums.rows)),
    tail(signs(o, ['مهر و امضای فروشنده', 'امضای خریدار']), s.foot ? h('p', { class: 'foot' }, s.foot) : null));
}

/* ---------- the assembly sheet: who it is for and which parts - never a price ---------- */
function assemblySheet(d, o, more) {
  const N = numbers(o), lines = d.lines.filter((x, i) => !more.skip.has(i));
  return h('div', { class: 'sheet assembly' }, sheetHead(Object.assign({}, o, { seller: true }), 'برگهٔ اسمبل', [o.no ? ['شمارهٔ فاکتور', N.n(d.no || '—')] : null, ['تاریخ', N.n(d.date)]]),
    h('div', { class: 'parties one' }, box('مشتری', [['نام', d.customer.name], ['موبایل', N.n(d.customer.mobile)], o.address ? ['نشانی', d.customer.address ? N.fa(d.customer.address) : ''] : null])),
    itemsTable(['ردیف', o.cat ? 'نوع' : null, 'قطعه', 'تعداد', o.serials ? 'سریال' : null, o.tick ? 'نصب شد' : null], lines.map((x, i) => [h('td', { class: 'c' }, N.n(i + 1)), catCell(o, x), h('td', { class: 'desc' }, h('bdi', {}, x.name)), h('td', { class: 'c' }, N.n(x.qty)),
      o.serials ? h('td', { class: 'serial' }, serialList(x.serials)) : undefined, o.tick ? h('td', { class: 'c' }, h('span', { class: 'tickbox' })) : undefined])),
    noteBlock(o, (d.notes ? [d.notes] : []).concat(more.notes)), tail(signs(o, ['اسمبل‌کننده', 'کنترل نهایی'])));
}

/* ---------- the intake receipt of a service ---------- */
const recvText = j => ((j.checks || {}).recv || []).map(k => (((S.cfg.checklists || { recv: {} }).recv[j.device_type]) || {})[k]).filter(Boolean).concat((j.recv || []).map(x => x.name + (x.serial ? ' (' + x.serial + ')' : ''))).join('، ');
function receiptSheet(j, o, more) {
  const N = numbers(o), recv = recvText(j);
  const s = shopInfo(), contact = [s.phone ? N.n(s.phone) : null, s.address ? N.fa(s.address) : null].filter(Boolean);
  return h('div', { class: 'sheet receipt' }, sheetHead(Object.assign({}, o, { seller: true }), 'رسید پذیرش',[['شمارهٔ پذیرش', h('b', { class: 'n big' }, j.service_no)], ['تاریخ پذیرش', N.n(j.received_at_j)], ['قول تحویل', N.n(j.due_at_j)]], o.qr ? h('div', { class: 'qr', html: qrSvg(j.service_no, 5) }) : null),
    h('div', { class: 'parties one' }, box('مشتری', [['نام', j.customer_name], ['موبایل', N.n(j.customer_mobile)]])),
    box('دستگاه', [['دستگاه', j.device], ['سریال', j.device_serial ? h('span', { class: 'n' }, j.device_serial) : null], ['مشکل اعلام‌شده', j.complaint], ['لوازم تحویل‌گرفته‌شده', recv], ['توضیحات لوازم', (j.checks || {}).note]]),
    noteBlock(o, more.notes), tail(signs(o, ['امضای تحویل‌دهنده (مشتری)', 'امضای تحویل‌گیرنده']), contact.length ? h('p', { class: 'foot' }, contact.map((c, i) => [i ? ' — ' : null, c])) : null));
}

/* ---------- the preview ---------- */
let winFonts = null;
/** The Windows fonts as a select (the program asks Windows once); `own` names the choice kept as ''. */
function fontSelect(name, value, own, onchange) {
  const el = select(name, Object.assign({ '': own }, value ? { [value]: value } : {}), value, onchange ? { onchange } : {});
  (winFonts || (winFonts = bridge.fonts())).then(r => { const now = el.value; clear(el).append(h('option', { value: '' }, own), ...((r.data && r.data.fonts) || []).filter(f => f !== 'Vazirmatn').map(f => h('option', { value: f }, f))); el.value = now; });
  return el;
}

/** Gives a page its size and look; label: a built-in sticker, which keeps its own margins. */
function dressSheet(node, o, label) {
  // a form's own size is a card that must hold everything, unless it has a table: that one goes on to further pages
  const custom = label || o.paper === 'custom', fixed = label || (custom && !o.flow), [w, hh] = custom ? [o.w, o.h] : o.land ? PAPER[o.paper].slice().reverse() : PAPER[o.paper], margin = label ? 0 : o.margin;
  node.style.setProperty('--pfont', cssFont(o.font) + ', "Segoe UI", Tahoma, sans-serif'); node.style.setProperty('--psize', o.size + 'pt'); if (o.color) node.style.setProperty('--pc', o.color);
  node.style.width = w + 'mm'; node.style[fixed ? 'height' : 'minHeight'] = hh + 'mm'; if (!label) node.style.padding = margin + 'mm';
  return { w, hh, margin, fixed };
}
/** A card keeps its size and its letters shrink until everything is on it; one too small even for the smallest says so. `list`: the part that may overflow. */
function fitCard(node, list, size) {
  let s = size; const over = () => list.scrollHeight > list.clientHeight + 1; while (s > 5 && over()) node.style.setProperty('--psize', (s -= .25) + 'pt');
  return !over();
}
/** The copy that is printed, with its paper. */
function layPage(node, o, { w, hh, margin, fixed }) {
  // the other margin boxes are set empty so the print window does not write its own date, title and address in them
  const count = o.fa ? ',persian' : '', pages = margin >= 5 && !fixed ? `@top-left{content:""}@top-center{content:""}@top-right{content:""}@bottom-left{content:""}@bottom-right{content:""}@bottom-center{content:counter(page${count}) " از " counter(pages${count});font:7pt Tahoma;color:#666}` : '';
  document.getElementById('printcss')?.remove(); document.head.append(h('style', { id: 'printcss' }, `@page{size:${w}mm ${hh}mm;margin:${margin}mm;background:#fff;${pages}}`));
  const copy = node.cloneNode(true); copy.style.zoom = ''; if (fixed && margin) copy.style.height = hh - 2 * margin + 'mm';   // its margins are the paper's now
  document.getElementById('printArea')?.remove(); document.body.append(h('div', { id: 'printArea' }, copy));
}
/** A page's name and its own look: a built-in one, a form people drew ('f:' and its number), or the ready form of a section that has no built-in page ('s:' and the section). */
const sheetOf = key => { const f = formOf(key); return f ? { name: f.name, d: f.page } : SHEETS[key]; };

/**
 * The preview: the page beside the choices that shape it; every change draws the page, the copy that is printed and the page size again.
 * spec: keys (the templates offered), kind (whose ready texts are ticked and whose last template is remembered), build(key, opts, more) → the page,
 * extra (customer deposits that may be added), lines (the assembly sheet's rows, to leave some out), forms: the drawn forms that fit this record are offered too - each section's name and the record as its forms read it.
 */
function printWindow(titleText, spec) {
  spec.keys = spec.keys.concat(Object.keys(spec.forms).flatMap(k => formsFor(k, spec.kind).map(f => 'f:' + f.id)));
  const last = printCfg().last[spec.kind]; let key = spec.keys.includes(last) ? last : spec.keys[0];
  const drawn = () => formOf(key), assembly = () => key === 'assembly' || (drawn() || {}).kind === 'assembly';
  const kindOf = () => assembly() ? 'assembly' : spec.kind, ticked = () => new Set(printNotes().filter(n => (n.on || []).includes(kindOf())).map(n => n.id));
  const picks = { extra: new Set(), skip: new Set(), notes: ticked() };
  modal(titleText, body => {
    const side = h('div', { class: 'pside' }), stage = h('div', { class: 'pstage' });
    const draw = () => {
      const o = sheetOpts(key), label = ['label', 'case', 'addr'].includes(key);
      const more = { extra: (spec.extra || []).filter(p => picks.extra.has(p.id)), skip: picks.skip, notes: printNotes().filter(n => picks.notes.has(n.id)).map(n => n.text) }, form = drawn();
      const node = form ? formSheet(form, spec.forms[form.kind], more) : spec.build(key, o, more), size = dressSheet(node, o, label);
      clear(stage).append(node);
      if (key === 'case' && !fitCard(node, node.querySelector('dl'), o.size)) toast('همهٔ قطعات روی این اندازهٔ برچسب جا نمی‌شود؛ ارتفاع را بیشتر کنید.', 'err');
      if (form && size.fixed && !fitCard(node, node, o.size)) toast('همهٔ بخش‌های این فرم روی این اندازهٔ کاغذ جا نمی‌شود.', 'err');
      layPage(node, o, size);
      const room = stage.clientWidth - 32; if (room > 0 && node.offsetWidth) node.style.zoom = Math.min(size.fixed ? 2.5 : 1, room / node.offsetWidth);
    };
    const keep = (k, v) => { const t = printCfg().tpl; setPrint({ tpl: Object.assign(t, { [key]: Object.assign({}, t[key], { [k]: v }) }) }); draw(); };
    const tick = (label, on, onchange) => h('label', { class: 'check' }, h('input', { type: 'checkbox', checked: on, onchange: e => onchange(e.target.checked) }), label);
    const flip = (set, id) => on => { if (on) set.add(id); else set.delete(id); draw(); };
    const print = async dialog => { draw(); await document.fonts.ready; bridge.print(dialog); };
    const controls = () => {
      const o = sheetOpts(key), label = ['label', 'case', 'addr'].includes(key);
      const num = (k, min, max, step) => h('input', { type: 'number', name: k, value: o[k], min, max, step: step || 1, dir: 'ltr', onchange: e => { const x = parseFloat(e.target.value), v = Math.min(max, Math.max(min, Number.isFinite(x) ? x : sheetOf(key).d[k])); e.target.value = v; keep(k, v); } });
      const tpl = spec.keys.length > 1 ? field('قالب', select('tpl', Object.fromEntries(spec.keys.map(k => [k, sheetOf(k).name])), key, { onchange: e => { key = e.target.value; setPrint({ last: Object.assign(printCfg().last, { [spec.kind]: key }) }); picks.notes = ticked(); controls(); draw(); } })) : null;
      const notes = o.notes ? printNotes() : [];
      const form = drawn(), mine = !form || key.startsWith('s:');   // mine: not a form that can be changed as it is, only copied
      const design = can('accounting', 2) ? h('button', { type: 'button', class: 'btn', onclick: () => { const kind = form ? form.kind : Object.keys(spec.forms).find(k => SEEDS[k].includes(key)); S.formData = { kind, data: spec.forms[kind], last: spec.kind }; location.hash = mine ? '#/form/new?from=' + encodeURIComponent(key) : '#/form/' + form.id; } }, mine ? 'ساخت فرم دلخواه از روی این قالب…' : 'ویرایش گرافیکی این فرم…') : null;
      clear(side).append(...[
        h('div', { class: 'row' }, h('button', { type: 'button', class: 'btn primary', onclick: () => print('') }, 'چاپ…'), h('button', { type: 'button', class: 'btn', title: 'برای چاپگرهایی که کاغذشان فقط از پنجرهٔ خود ویندوز تنظیم می‌شود', onclick: () => print('system') }, 'پنجرهٔ چاپ ویندوز')),
        tpl, design,
        ...(form ? [] : [label ? h('div', { class: 'two' }, field('عرض (mm)', num('w', 20, 200)), field('ارتفاع (mm)', num('h', 20, 200)))
          : h('div', { class: 'two' }, field('کاغذ', select('paper', { A4: 'A4', A5: 'A5' }, o.paper, { onchange: e => keep('paper', e.target.value) })), field('جهت', select('land', { '': 'عمودی', 1: 'افقی' }, o.land ? 1 : '', { onchange: e => keep('land', !!e.target.value) }))),
        field('فونت چاپ', fontSelect('pfont', o.font, 'وزیرمتن', e => keep('font', e.target.value))),
        h('div', { class: 'two' }, field('اندازهٔ حروف', num('size', 6, 18, 0.5)), label ? null : field('حاشیه (mm)', num('margin', 0, 30))),
        label ? null : h('div', { class: 'two' }, field('رنگ', h('input', { type: 'color', name: 'color', value: o.color, onchange: e => keep('color', e.target.value) })), tick('ارقام فارسی', o.fa, v => keep('fa', v))),
        label ? null : h('fieldset', {}, h('legend', {}, 'در برگه بیاید'), Object.keys(FLAGS).filter(f => f in SHEETS[key].d).map(f => tick(FLAGS[f], o[f], v => { keep(f, v); if (f === 'notes') controls(); })))]),
        !o.notes && spec.notes ? h('p', { class: 'err' }, form ? 'این برگه توضیحات نوشته‌شده دارد، ولی این فرم بخش «توضیحات» ندارد و چاپ نمی‌شود.' : 'این برگه توضیحات نوشته‌شده دارد، ولی تیک «توضیحات» در این قالب برداشته شده است و چاپ نمی‌شود.') : null,
        notes.length ? h('fieldset', { class: 'pnotes' }, h('legend', {}, 'توضیحات آماده'), notes.map(n => tick(n.title || n.text.slice(0, 30), picks.notes.has(n.id), flip(picks.notes, n.id)))) : null,
        (key === 'full' || key === 'a5' || (form && form.kind === 'invoice')) && o.pays && (spec.extra || []).length ? h('fieldset', { class: 'pextra' }, h('legend', {}, 'دریافتی‌های دیگر مشتری (به این فاکتور وصل نیست)'), spec.extra.map(p => tick(p.at_j + ' — ' + p.methodText + ' — ' + money(p.amount), picks.extra.has(p.id), flip(picks.extra, p.id)))) : null,
        assembly() && spec.lines ? h('fieldset', { class: 'plines' }, h('legend', {}, 'ردیف‌های برگه'), spec.lines.map((x, i) => tick(x.name, !picks.skip.has(i), on => { if (on) picks.skip.delete(i); else picks.skip.add(i); draw(); }))) : null,
        typeof printSetup === 'function' && !label ? h('button', { type: 'button', class: 'btn', onclick: () => printSetup(() => { picks.notes = ticked(); controls(); draw(); }) }, 'سرفاکتور و توضیحات آماده…') : null,
        form ? null : h('button', { type: 'button', class: 'link', onclick: () => { const t = printCfg().tpl; delete t[key]; setPrint({ tpl: t }); controls(); draw(); } }, 'برگشت به ظاهر اولیهٔ این قالب'),
      ].filter(Boolean));
    };
    body.append(side, stage); controls(); draw();
  }, 'full');
}

async function printInvoice(v) {
  if (!v.id) return;
  let extra = [];
  if (v.kind === 'sale' && v.status === 'final' && v.customer_id) {
    // money the customer paid that was entered without an invoice (a deposit before it was made): offered in the preview, added only if ticked
    try { extra = (await GET('staff/payments' + qs({ customer: v.customer_id, direction: 'in', per: 50 }))).items.filter(p => !p.invoice_id && !deadPay(p)); } catch (e) { toast('دریافتی‌های دیگر مشتری خوانده نشد: ' + e.message, 'err'); }
  }
  const lines = v.items.map(x => ({ category: x.category, name: x.name, qty: x.qty, serials: x.serials }));
  const sheet = { no: v.no, date: v.at_j, title: v.title, customer: { name: v.customer_name, mobile: v.customer_mobile, address: v.customer_address }, lines, notes: v.notes };
  printWindow(v.kindText + ' ' + (v.no || ''), { kind: v.kind, keys: ['full', 'a5', 'assembly'], extra, lines, notes: v.notes, forms: { invoice: v, assembly: sheet },
    build: (key, o, more) => key === 'assembly' ? assemblySheet(sheet, o, more) : invoiceSheet(v, o, more) });
}

/** The assembly sheet of a new computer, from its own parts: the people who build it need no accounting access. */
function printBuildSheet(b) {
  const lines = b.parts.map(x => ({ category: x.category, name: x.model, qty: 1, serials: x.serial ? [x.serial] : [] }));
  const sheet = { no: b.invoice_no || b.number, date: b.sold_at_j, title: b.title, customer: { name: b.customer_name, mobile: b.customer_mobile }, lines, notes: b.notes };
  printWindow('برگهٔ اسمبل ' + b.number, { kind: 'assembly', keys: ['assembly'], lines, notes: b.notes, forms: { assembly: sheet }, build: (key, o, more) => assemblySheet(sheet, o, more) });
}

function printReceipt(j) {
  if (isTemp(j.id)) return toast('این پرونده هنوز شماره ندارد؛ بعد از رسیدن به سایت این کار شدنی است.', 'err');
  printWindow('رسید ' + j.service_no, { kind: 'receipt', keys: ['receipt'], forms: { receipt: j }, build: (key, o, more) => receiptSheet(j, o, more) });
}

/**
 * The device's own card, stuck on the back of the case for years: what is inside, when it was sold or serviced and a QR. No customer name or number: anyone can read it. The QR is an
 * address of the site (?mz=b:number or j:number): a customer's phone opens their history there after signing in, the staff app opens the record.
 */
const caseUrl = (kind, r, server) => server.replace(/\/+$/, '') + '/?mz=' + (kind === 'build' ? 'b:' : 'j:') + encodeURIComponent(r.number);
const caseParts = (kind, r) => (kind === 'build' ? r.parts.filter(p => p.model).map(p => [(S.cfg.categories || {})[p.category] || 'قطعه', p.model]) : [['دستگاه', r.device], ['سریال', r.device_serial]].concat(r.parts.filter(p => p.name).map(p => ['قطعهٔ تعویضی', p.name]))).filter(p => p[1]);
function caseLabel(kind, r, o, server) {
  const N = numbers(o), s = shopInfo(), build = kind === 'build', url = caseUrl(kind, r, server), parts = caseParts(kind, r);
  return h('div', { class: 'label case' }, h('div', { class: 'lhead' }, h('div', {}, h('div', { class: 'cshop' }, s.name), h('div', { class: 'lnum lat' }, r.number), h('div', {}, build ? 'تاریخ فروش: ' : 'تاریخ سرویس: ', N.n((build ? r.sold_at_j : r.received_at_j) || '—'))), h('div', { class: 'lqr', html: qrSvg(url) })),
    h('dl', {}, parts.map(p => [h('dt', {}, p[0]), h('dd', {}, h('bdi', {}, p[1]))])),
    h('p', { class: 'cfoot' }, 'سوابق و گزارش تست: کد را اسکن کنید', s.phone ? [' — ', N.n(s.phone)] : null));
}

async function printLabel(kind, id) {
  if (isTemp(id)) return toast('این پرونده هنوز شماره ندارد؛ بعد از رسیدن به سایت این کار شدنی است.', 'err');
  try {
    const d = await GET(`staff/label/${kind}/${id}`);
    const rec = await GET(`staff/${kind}s/${id}`), ses = await bridge.session(), server = (ses.data && ses.data.server) || 'https://www.dfmrendering.com';
    const r = rec.build || rec.job || rec;
    printWindow('برچسب ' + d.number, { kind: 'label', keys: ['label', 'case'], forms: { label: { kind, r, d }, case: { kind, r, url: caseUrl(kind, r, server) } }, build: (key, o) => key === 'case' ? caseLabel(kind, r, o, server) : h('div', { class: 'label' }, h('div', { class: 'lhead' }, h('div', { class: 'lnum lat' }, d.number), h('div', { class: 'lqr', html: qrSvg(d.qr) })),
      h('dl', {}, d.lines.filter(l => l.key !== 'service_no' && l.value).map(l => [h('dt', {}, l.label), h('dd', {}, l.value)]))) });
  } catch (e) { fail(e); }
}
