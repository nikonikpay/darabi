// The page where people draw their own print forms (forms.js turns them into paper). The page shown is the real one, drawn by the same code that prints: parts are dragged onto it from
// the list beside it, dragged about on it, and changed in the box at its other side. A form is kept on the site, for every PC; with a plugin too old for that, on this PC alone.
NAV.push(['#/forms', 'فرم‌های چاپ', () => can('accounting', 2)]);
routes.push([/^\/forms$/, () => viewForms()], [/^\/form\/(new|\w+)$/, (m, q) => viewForm(m[1], q)]);

const PARTS = { field: 'مشخصه', text: 'متن دلخواه', image: 'تصویر', logo: 'لوگوی فروشگاه', line: 'خط', space: 'فاصلهٔ خالی', qr: 'کد QR', seller: 'کادر فروشگاه', party: 'کادر طرف حساب', items: 'جدول ردیف‌ها', totals: 'کادر جمع مبلغ‌ها', pays: 'جدول دریافتی‌ها', notes: 'توضیحات', signs: 'جای امضا', lines: 'فهرست مشخصات' };
const FORM_ON = { sale: 'فاکتور فروش', proforma: 'پیش‌فاکتور', return: 'برگشت از فروش' };
/** What a form is drawn on when it was not opened from a real record. Made up, and the page says so. */
const formSample = kind => {
  const items = [{ category: 'cpu', name: 'Intel Core i5-14600K', qty: 1, serials: ['SAMPLE-0001'], unit_price: 21500000, line_total: 21500000, unit_cost: 20000000, warranty_months: 36 }, { category: 'ram', name: 'DDR5 32GB 6000MHz', qty: 2, serials: ['SAMPLE-0002', 'SAMPLE-0003'], unit_price: 9000000, line_total: 18000000, unit_cost: 8200000, warranty_months: 60 }];
  const name = 'مشتری نمونه', mobile = '09120000000', address = 'تهران، خیابان نمونه، پلاک ۱', day = J.show(today()), notes = 'این متن نمونه است؛ توضیحات نوشته‌شده روی هر برگه اینجا می‌آید.';
  const pay = { id: 1, direction: 'in', amount: 20000000, methodText: 'کارت به کارت', account: 'حساب نمونه', at_j: day, paid_at_j: day, tx: '123456' };
  const job = { id: 1, number: 'S-1001', service_no: 'S-1001', device: 'لپ‌تاپ نمونه', deviceText: 'لپ‌تاپ', device_serial: 'SAMPLE-SN', device_type: 'laptop', statusText: 'آمادهٔ تحویل', received_at_j: day, due_at_j: day, sold_at_j: day, closed_at: today(), customer_name: name, customer_mobile: mobile, complaint: 'روشن نمی‌شود', diagnosis: 'خرابی منبع تغذیه', work_done: 'تعویض منبع تغذیه و سرویس کامل', checks: {}, recv: [{ name: 'شارژر', serial: '' }],
    parts: [{ name: 'منبع تغذیهٔ نمونه', qty: 1, serial: 'SAMPLE-0004', warranty_months: 12, unit_price: 4500000 }], labor_price: 1500000, discount: 0, total: 6000000, pays: [Object.assign({}, pay, { amount: 2000000 })], invoice_no: '1001' };
  return {
    invoice: () => ({ kind: 'sale', kindText: 'فاکتور فروش', status: 'final', no: '1001', at_j: day, title: 'سیستم نمونه', customer_name: name, customer_mobile: mobile, customer_national_id: '0000000000', customer_address: address, items, subtotal: 39500000, discount: 500000, tax_pct: 0, tax: 0, total: 39000000, payments: [pay], notes }),
    assembly: () => ({ no: '1001', date: day, title: 'سیستم نمونه', customer: { name, mobile, address }, lines: items, notes }), receipt: () => job,
    label: () => ({ kind: 'job', r: job, d: { number: 'S-1001', qr: 'S-1001', lines: [{ key: 'customer', label: 'مشتری', value: name }, { key: 'device', label: 'دستگاه', value: job.device }] } }), case: () => ({ kind: 'job', r: job, url: 'https://example.com/?mz=j:S-1001' }),
    addr: () => ({ v: { no: '1001' }, s: { name: shopInfo().name, phone: shopInfo().phone, address: shopInfo().address }, to: { name, mobile, province: 'تهران', city: 'تهران', address, postcode: '1234567890' } }),
    payment: () => Object.assign({}, pay, { customer_name: name, invoice_no: '1001', notes: 'بابت پیش‌پرداخت' }), purchase: () => ({ vendor_name: 'فروشندهٔ نمونه', invoice_no: '2001', bought_at_j: day, items, notes }),
    account: () => ({ c: { name, mobile, address }, r: { balance: 19000000, ledger: [{ at_j: day, text: 'فاکتور فروش 1001', debit: 39000000, credit: 0, balance: 39000000 }, { at_j: day, text: 'دریافت کارت به کارت', debit: 0, credit: 20000000, balance: 19000000 }] } }),
    ship: () => ({ part_name: 'کارت گرافیک نمونه', serial: 'SAMPLE-0005', problem: 'تصویر ندارد', vendor_name: 'گارانتی نمونه', sent_at_j: day, tracking: '987654321', ref: 'S-1001', customer_name: name, stateText: 'ارسال‌شده' }),
    product: () => ({ name: 'کالای نمونه 1TB NVMe', brand: 'نمونه', category: 'storage', sku: 'SAMPLE-SKU-1', sell_price: 7800000, warranty_months: 60, warranty_type: 'شرکتی' }),
  }[kind]();
};

/* ---------- keeping them ---------- */
const formsOnSite = () => Array.isArray(S.cfg.forms);
/** The copies in memory, then the settings read once more: that answer is what this PC opens with when it is offline. */
const keepForms = async list => { S.cfg.forms = list; try { S.cfg = await GET('staff/config'); } catch (e) { /* saved already; the next sign-in reads them */ } };
function setLocalForms(list) { setPrint({ forms: list }); if (JSON.stringify(printCfg().forms) !== JSON.stringify(list)) throw new Error('روی این کامپیوتر ذخیره نشد؛ جای ذخیره‌سازی پر است. تصویرهای فرم را کوچک‌تر کنید.'); }
const isLocalForm = id => printCfg().forms.some(f => f.id === id);
/** `was`: the stored form this one changes, or null for a new one. Gives back the form as it is stored. */
async function saveForm(form, was) {
  const body = { name: form.name, kind: form.kind, on: form.on, page: form.page, rows: form.rows };
  if (!formsOnSite()) {
    const f = Object.assign({ id: was ? was.id : 'p' + Date.now() }, body, { updated: String(Date.now()), by: S.me.name }), all = printCfg().forms;
    setLocalForms(was ? all.map(x => x.id === was.id ? f : x) : all.concat(f)); return f;
  }
  const local = was && isLocalForm(was.id) ? was.id : null;
  const f = await POST('staff/forms', was && !local ? { form: body, id: was.id, updated: was.updated } : { form: body });
  if (local) setLocalForms(printCfg().forms.filter(x => x.id !== local));   // it is everybody's now
  await keepForms(S.cfg.forms.filter(x => x.id !== f.id).concat(f)); return f;
}
async function dropForm(f) {
  if (isLocalForm(f.id)) return setLocalForms(printCfg().forms.filter(x => x.id !== f.id));
  await POST('staff/forms/delete', { id: f.id }); await keepForms(S.cfg.forms.filter(x => x.id !== f.id));
}

/* ---------- the list ---------- */
function viewForms() {
  if (!can('accounting', 2)) return h('p', { class: 'panel' }, 'ساختن فرم چاپ دسترسی ویرایش حسابداری می‌خواهد.');
  S.formData = null;
  const go = q => { location.hash = '#/form/new' + qs(q); };
  const act = async f => { try { await f(); route(); } catch (e) { fail(e); } };
  const one = f => h('div', { class: 'fitem' }, h('a', { href: '#/form/' + f.id }, h('b', {}, f.name)), f.kind === 'invoice' ? h('span', { class: 'muted' }, f.on.length ? f.on.map(k => FORM_ON[k]).join('، ') : 'همهٔ فاکتورها') : null,
    isLocalForm(f.id) ? h('span', { class: 'pill warn' }, 'فقط روی این کامپیوتر') : h('span', { class: 'muted' }, f.by), h('span', { class: 'grow' }),
    isLocalForm(f.id) && formsOnSite() ? h('button', { class: 'btn sm', onclick: () => act(() => saveForm(f, f)) }, 'فرستادن به سایت') : null,
    h('button', { class: 'btn sm', onclick: () => go({ from: 'f:' + f.id }) }, 'کپی'), h('button', { class: 'btn sm', onclick: async () => { if (await ask('فرم «' + f.name + '» برای همه پاک شود؟ برگشت ندارد.', 'پاک شود')) act(() => dropForm(f)); } }, 'حذف'));
  return h('div', {}, title('فرم‌های چاپ'),
    h('p', { class: 'muted' }, 'برای هر بخش هر چند فرم که خواستید بسازید. فرم‌ها در پنجرهٔ چاپ همان بخش، در فهرست «قالب» می‌آیند.' + (formsOnSite() ? ' فرم‌ها روی سایت می‌مانند و برای همهٔ کامپیوترها هستند.' : ' افزونهٔ سایت هنوز فرم‌ها را نگه نمی‌دارد؛ تا به‌روز شدن آن، فرم‌ها فقط روی همین کامپیوتر می‌مانند.')),
    Object.entries(FORM_KINDS).map(([kind, K]) => h('section', { class: 'panel' }, h('h3', {}, K.name), allForms().filter(f => f.kind === kind).map(one),
      h('div', { class: 'row fnew' }, h('span', { class: 'muted' }, 'فرم تازه از روی:'), SEEDS[kind].map(k => h('button', { class: 'btn sm', onclick: () => go({ from: k }) }, sheetOf(k).name)), h('button', { class: 'btn sm', onclick: () => go({ kind }) }, 'صفحهٔ خالی')))));
}

/* ---------- the drawing page ---------- */
function viewForm(id, q) {
  if (!can('accounting', 2)) return h('p', { class: 'panel' }, 'ساختن فرم چاپ دسترسی ویرایش حسابداری می‌خواهد.');
  let was = id === 'new' ? null : allForms().find(f => String(f.id) === id); if (id !== 'new' && !was) throw new Error('این فرم پیدا نشد؛ شاید پاک شده باشد.');
  const copyOf = x => JSON.parse(JSON.stringify(x)), from = q.get('from'), first = was || (from ? seedForm(from) : null);
  let form = first ? copyOf(first) : { name: '', kind: Object.hasOwn(FORM_KINDS, q.get('kind') || '') ? q.get('kind') : 'invoice', on: [], page: { paper: 'A4', w: 210, h: 297, margin: 10, gap: 2.5, size: 10, land: false, fa: true, font: '', color: '#14533c' }, rows: [] };
  if (!was && first) form.name = first.name + ' (کپی)';
  const kind = form.kind, K = FORM_KINDS[kind], real = S.formData && S.formData.kind === kind ? S.formData : null, data = real ? real.data : formSample(kind), more = { extra: [], skip: new Set(), notes: [] };

  /* what is chosen, and going back */
  let sel = null, past = [], ahead = [], lastKey = '', lastAt = 0;   // sel: { r, c, b } - the row, the cell and (unless the cell itself was clicked) the part
  const spot = () => { if (!sel) return null; const r = form.rows.indexOf(sel.r); return [r, sel.r.cells.indexOf(sel.c), sel.b ? sel.c.blocks.indexOf(sel.b) : -1]; };
  const pick = at => { const r = at && form.rows[at[0]], c = r && r.cells[at[1]]; sel = c ? { r, c, b: c.blocks[at[2]] || null } : null; };
  /** Every change goes through here. `key`: changes of one box typed one after another are undone together. */
  const change = (f, key) => {
    const now = Date.now(); if (!key || key !== lastKey || now - lastAt > 900) { past.push({ form: JSON.stringify(form), at: spot() }); if (past.length > 100) past.shift(); } lastKey = key || ''; lastAt = now; ahead = [];
    f(); S.dirty = true; draw(); if (!key) panel();
  };
  const travel = (a, b) => { const x = a.pop(); if (!x) return; b.push({ form: JSON.stringify(form), at: spot() }); form = JSON.parse(x.form); pick(x.at); lastKey = ''; S.dirty = true; nameBox.value = form.name; draw(); panel(); };
  const undo = () => travel(past, ahead), redo = () => travel(ahead, past);

  /* moving parts */
  const isTable = r => r.cells.some(c => c.blocks.some(b => b.t === 'items'));
  /** Shares of a row always add up to a hundred, and none is too thin to hold. */
  const even = r => { const sum = r.cells.reduce((a, c) => a + c.w, 0); r.cells.forEach(c => { c.w = Math.max(5, Math.round(c.w / sum * 1000) / 10); }); };
  const dropCell = (r, c) => { r.cells.splice(r.cells.indexOf(c), 1); if (r.cells.length) even(r); else form.rows.splice(form.rows.indexOf(r), 1); };
  const holder = b => { for (const r of form.rows) for (const c of r.cells) if (c.blocks.includes(b)) return { r, c }; return null; };
  /** Puts part `b` where `to` says and chooses it. to: { row } before that row (null: at the end) · { r, side } a new column before that cell (null: last) · { c, before } inside a cell. */
  const put = (b, to) => {
    let r, c;
    if ('row' in to) { c = { w: 100, blocks: [b] }; r = { cells: [c] }; form.rows.splice(to.row ? form.rows.indexOf(to.row) : form.rows.length, 0, r); }
    else if ('side' in to) { r = to.r; c = { w: Math.max(...r.cells.map(x => x.w)) / 2, blocks: [b] }; r.cells.splice(to.side ? r.cells.indexOf(to.side) : r.cells.length, 0, c); even(r); }
    else { c = to.c; r = form.rows.find(x => x.cells.includes(c)); c.blocks.splice(to.before ? c.blocks.indexOf(to.before) : c.blocks.length, 0, b); }
    sel = { r, c, b };
  };
  const full = to => 'row' in to ? form.rows.length >= 80 : 'side' in to ? to.r.cells.length >= 6 : to.c.blocks.length >= 40;
  const add = (b, to) => {
    if (!to) to = b.t === 'items' || !sel || isTable(sel.r) ? { row: sel ? form.rows[form.rows.indexOf(sel.r) + 1] || null : null } : { c: sel.c, before: sel.b ? sel.c.blocks[sel.c.blocks.indexOf(sel.b) + 1] || null : null };
    if (full(to)) return toast('اینجا دیگر جا ندارد.', 'err'); change(() => put(b, to));
  };
  const move = (b, to) => {
    if (to.before === b) return; if (full(to) && !('c' in to && to.c.blocks.includes(b))) return toast('اینجا دیگر جا ندارد.', 'err');
    change(() => { const old = holder(b), nb = copyOf(b); put(nb, to); old.c.blocks.splice(old.c.blocks.indexOf(b), 1); if (!old.c.blocks.length) dropCell(old.r, old.c); });
  };
  const remove = () => {
    if (!sel) return; const { r, c, b } = sel;
    change(() => { if (b) { const i = c.blocks.indexOf(b); c.blocks.splice(i, 1); sel = c.blocks.length ? { r, c, b: c.blocks[Math.min(i, c.blocks.length - 1)] } : null; if (!c.blocks.length) dropCell(r, c); } else { dropCell(r, c); sel = null; } });
  };
  /** One step up or down: within its cell, then out of it as a row of its own. */
  const step = d => {
    if (!sel || !sel.b) return; const { r, c, b } = sel, i = c.blocks.indexOf(b), at = form.rows.indexOf(r);
    if (c.blocks[i + d]) return change(() => { c.blocks.splice(i, 1); c.blocks.splice(i + d, 0, b); });
    if (r.cells.length === 1 && c.blocks.length === 1) return stepRow(d);
    move(b, { row: d < 0 ? r : form.rows[at + 1] || null });
  };
  const stepRow = d => { const i = form.rows.indexOf(sel.r); if (form.rows[i + d]) change(() => { const r = form.rows.splice(i, 1)[0]; form.rows.splice(i + d, 0, r); }); };

  /* the page */
  const stage = h('div', { class: 'fstage', tabindex: 0, 'aria-label': 'صفحهٔ فرم؛ با کلیدهای بالا و پایین بین بخش‌ها بروید' }), mark = h('div', { class: 'fmark', hidden: true }), ghost = h('div', { class: 'fghost', hidden: true }), warn = h('p', { class: 'err fwarn' }); let node = null, size = null;
  const opts = () => Object.assign({}, form.page, { flow: formHas(form, 'items') });
  const draw = () => {
    const x = stage.scrollLeft, y = stage.scrollTop, o = opts(); node = formSheet(form, data, more, true); size = dressSheet(node, o, false); node.classList.add('fdraw'); clear(stage).append(node);
    if (!form.rows.length) node.append(h('p', { class: 'fnone fempty' }, 'از فهرست کنار، بخش‌ها را بگیرید و اینجا رها کنید.'));
    node.querySelectorAll('.fmany > .fcell + .fcell').forEach(c => c.append(h('i', { class: 'fgrip', title: 'برای تغییر عرض ستون‌ها بکشید' })));
    if (sel) { const c = [...node.querySelectorAll('.fcell')].find(e => e.cell === sel.c), b = c && sel.b && [...c.children].find(e => e.block === sel.b); if (c) c.classList.add('fin'); if (b || c) (b || c).classList.add('fsel'); }
    warn.textContent = size.fixed && node.scrollHeight > node.clientHeight + 1 ? 'همهٔ بخش‌ها روی این اندازهٔ کاغذ جا نمی‌شود؛ در چاپ حروف کوچک‌تر می‌شود.' : '';
    const room = stage.clientWidth - 40; if (room > 0 && node.offsetWidth) node.style.zoom = Math.min(size.fixed ? 2.5 : 1.4, room / node.offsetWidth); stage.scrollLeft = x; stage.scrollTop = y;
  };

  /* dragging */
  const rtlX = (rect, x) => rect.right - x;   // how far from where a line starts: the page reads right to left
  /** Where a part let go at this point would land, and the line that shows it. */
  const target = (x, y, table) => {
    const paper = node.getBoundingClientRect(), box = stage.getBoundingClientRect(); if (x < box.left || x > box.right || y < box.top || y > box.bottom) return null;
    const rows = [...node.querySelectorAll('.frow')], across = (r, top) => ({ left: r.left, top: top - 2, width: r.width, height: 4 }), tall = (r, left) => ({ left: left - 2, top: r.top, width: 4, height: r.height });
    for (const el of rows) {
      const r = el.getBoundingClientRect(), edge = Math.min(8, r.height / 4), flat = table || isTable(el.row);
      if (y < (flat ? r.top + r.height / 2 : r.top + edge)) return { to: { row: el.row }, line: across(r, r.top) };
      if (flat || y > r.bottom - edge) continue;
      const cells = [...el.children].filter(e => e.cell), cell = cells.find(e => { const c = e.getBoundingClientRect(); return x >= c.left && x <= c.right; }) || (rtlX(r, x) < 0 ? cells[0] : cells[cells.length - 1]), c = cell.getBoundingClientRect(), side = Math.min(16, c.width * .15), at = cells.indexOf(cell);
      if (rtlX(c, x) < side) return { to: { r: el.row, side: cell.cell }, line: tall(r, c.right) };
      if (c.width - rtlX(c, x) < side) return { to: { r: el.row, side: cells[at + 1] ? cells[at + 1].cell : null }, line: tall(r, c.left) };
      const parts = [...cell.children].filter(e => e.block), next = parts.find(e => { const b = e.getBoundingClientRect(); return y < b.top + b.height / 2; });
      return { to: { c: cell.cell, before: next ? next.block : null }, line: across(c, next ? next.getBoundingClientRect().top : parts.length ? parts[parts.length - 1].getBoundingClientRect().bottom : c.top + c.height / 2) };
    }
    const end = rows.length ? rows[rows.length - 1].getBoundingClientRect() : { left: paper.left + 20, width: paper.width - 40, bottom: paper.top + 24 };
    return { to: { row: null }, line: across(end, end.bottom) };
  };
  /** Follows the pointer until it is let go. `drop(to)` when it is over the page; `click` when it never moved. */
  const drag = (e, name, table, drop, click) => {
    if (e.button) return; e.preventDefault(); const sx = e.clientX, sy = e.clientY; let on = false, at = null;
    const go = m => {
      if (!on && Math.hypot(m.clientX - sx, m.clientY - sy) < 5) return; on = true;
      const box = stage.getBoundingClientRect(); if (m.clientY < box.top + 30) stage.scrollTop -= 12; else if (m.clientY > box.bottom - 30) stage.scrollTop += 12;
      ghost.hidden = false; ghost.textContent = name; ghost.style.left = m.clientX + 12 + 'px'; ghost.style.top = m.clientY + 12 + 'px';
      at = target(m.clientX, m.clientY, table); mark.hidden = !at; if (at) for (const k of ['left', 'top', 'width', 'height']) mark.style[k] = at.line[k] + 'px';
    };
    const end = drop1 => { document.removeEventListener('pointermove', go); document.removeEventListener('pointerup', up); document.removeEventListener('pointercancel', no); document.removeEventListener('keydown', esc, true); mark.hidden = ghost.hidden = true; if (drop1) { if (!on) click(); else if (at) drop(at.to); } };
    const up = () => end(true), no = () => end(false), esc = k => { if (k.key === 'Escape') { k.stopPropagation(); end(false); } };
    document.addEventListener('pointermove', go); document.addEventListener('pointerup', up); document.addEventListener('pointercancel', no); document.addEventListener('keydown', esc, true);
  };
  const resize = (e, cellEl) => {
    e.preventDefault(); const rowEl = cellEl.parentElement, r = rowEl.row, i = r.cells.indexOf(cellEl.cell), a = r.cells[i - 1], b = r.cells[i], wa = a.w, both = a.w + b.w, sum = r.cells.reduce((x, c) => x + c.w, 0), width = rowEl.getBoundingClientRect().width, sx = e.clientX; let now = wa;
    const show = v => { rowEl.style.gridTemplateColumns = r.cells.map(c => `minmax(0,${c === a ? v : c === b ? both - v : c.w}fr)`).join(' '); };
    const go = m => { now = Math.min(both - 5, Math.max(5, Math.round((wa + (sx - m.clientX) / width * sum) * 10) / 10)); show(now); };   // to the left is wider: the first of the two stands at the right
    const up = () => { document.removeEventListener('pointermove', go); document.removeEventListener('pointerup', up); document.removeEventListener('pointercancel', up); if (now !== wa) change(() => { a.w = now; b.w = Math.round((both - now) * 10) / 10; }); };
    document.addEventListener('pointermove', go); document.addEventListener('pointerup', up); document.addEventListener('pointercancel', up);
  };
  const label = b => b.t === 'field' ? (fieldDef(kind, b.k) || ['مشخصهٔ ناشناخته'])[0] : PARTS[b.t] || b.t;
  stage.addEventListener('pointerdown', e => {
    const grip = e.target.closest('.fgrip'); if (grip) return resize(e, grip.parentElement);
    const cell = e.target.closest('.fcell'), part = e.target.closest('.fb'); stage.focus({ preventScroll: true });
    if (!cell) { if (e.target === stage || node.contains(e.target)) { sel = null; draw(); panel(); } return; }
    const r = cell.parentElement.row, choose = b => { sel = { r, c: cell.cell, b }; draw(); panel(); };
    if (!part) return choose(null);
    drag(e, label(part.block), part.block.t === 'items', to => move(part.block, to), () => choose(part.block));
  });
  stage.addEventListener('dblclick', () => { const box = side.querySelector('textarea, input[type=text]'); if (sel && sel.b && box) { box.focus(); box.select(); } });
  const keys = e => {
    const typing = e.target.closest('input, textarea, select');
    if (e.ctrlKey && !e.altKey && (e.code === 'KeyZ' || e.code === 'KeyY') && !(typing && typing.matches('textarea, input[type=text]'))) { e.preventDefault(); return e.code === 'KeyY' || e.shiftKey ? redo() : undo(); }
    if (e.target !== stage) return;
    if (e.key === 'Delete' || e.key === 'Backspace') { e.preventDefault(); return remove(); } if (e.key === 'Escape') { sel = null; draw(); return panel(); }
    if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return; e.preventDefault(); const d = e.key === 'ArrowDown' ? 1 : -1; if (e.ctrlKey) return step(d);
    const all = form.rows.flatMap(r => r.cells.flatMap(c => c.blocks.map(b => ({ r, c, b })))), i = sel ? all.findIndex(x => x.b === sel.b) : -1, to = all[i < 0 ? 0 : i + d]; if (to) { sel = to; draw(); panel(); const el = $('.fsel', node); if (el) el.scrollIntoView({ block: 'nearest' }); }
  };

  /* the list of parts */
  const chip = (name, make) => h('button', { type: 'button', class: 'fchip', title: 'بکشید روی صفحه، یا بزنید تا زیر بخش انتخاب‌شده بیاید', onpointerdown: e => drag(e, name, make().t === 'items', to => add(make(), to), () => add(make())), onclick: e => { if (!e.detail) add(make()); } }, name);   // detail 0: pressed with the keyboard
  const blocksHere = Object.keys(PARTS).filter(t => t !== 'field' && !(t === 'party' && !K.party) && !(t === 'items' && !K.items) && !(t === 'totals' && !K.totals) && !(t === 'pays' && !K.pays) && !(t === 'lines' && !K.lines));
  const start = { text: { text: 'متن دلخواه' }, image: { h: 20 }, logo: { h: 16 }, line: { h: .4 }, space: { h: 5 }, qr: { h: 20 } };
  const palette = h('div', { class: 'fpal' }, h('h3', {}, 'بخش‌های آماده'), h('div', { class: 'fchips' }, blocksHere.map(t => chip(t === 'items' && K.itemsName ? K.itemsName : PARTS[t], () => Object.assign({ t }, start[t])))),
    h('h3', {}, 'مشخصه‌های ' + K.name), h('div', { class: 'fchips' }, Object.entries(K.fields).map(([k, f]) => chip(f[0], () => ({ t: 'field', k })))),
    h('h3', {}, 'فروشگاه و چاپ'), h('div', { class: 'fchips' }, Object.entries(SHOP_FORM_FIELDS).map(([k, f]) => chip(f[0], () => ({ t: 'field', k })))));

  /* the box of the chosen part */
  const side = h('div', { class: 'fside' });
  const put1 = (o, k, v) => { if (v == null || v === '' || v === false) delete o[k]; else o[k] = v; };
  const num = (o, k, min, max, stepBy, def) => h('input', { type: 'number', name: k, dir: 'ltr', min, max, step: stepBy, value: o[k] == null ? def : o[k], oninput: e => { const v = parseFloat(e.target.value); if (Number.isFinite(v) && v >= min && v <= max) change(() => { o[k] = v; }, 'n' + k); }, onchange: e => { e.target.value = o[k] == null ? def : o[k]; } });
  const tick = (name, on, f) => h('label', { class: 'check' }, h('input', { type: 'checkbox', checked: !!on, onchange: e => change(() => f(e.target.checked)) }), name);
  const words = (o, k, hint) => text(k, o[k], { placeholder: hint || '', maxlength: 60, oninput: e => change(() => put1(o, k, e.target.value), 't' + k) });
  const colour = (o, k, name) => h('div', { class: 'fcolor' }, h('span', { class: 'lbl' }, name), h('div', { class: 'row' }, h('input', { type: 'color', name: k, 'aria-label': name, value: o[k] && o[k] !== 'pc' ? o[k] : form.page.color, oninput: e => change(() => { o[k] = e.target.value; }, 'c' + k) }),
    h('button', { type: 'button', class: 'btn sm', onclick: () => change(() => { o[k] = 'pc'; }) }, 'رنگ فرم'), h('button', { type: 'button', class: 'btn sm', disabled: !o[k], onclick: () => change(() => { delete o[k]; }) }, 'بی‌رنگ')));
  const btn = (name, f, off, cls) => h('button', { type: 'button', class: 'btn sm ' + (cls || ''), disabled: !!off, onclick: f }, name);
  const columns = b => {
    const cols = formCols(kind, b), put2 = list => change(() => { b.cols = list; }), left = Object.keys(K.cols).filter(k => colDef(kind, k) && !cols.some(c => c.k === k));
    return h('fieldset', {}, h('legend', {}, 'ستون‌های جدول'), cols.map((c, i) => h('div', { class: 'fcol' }, text('col', c.label, { placeholder: colDef(kind, c.k)[0], maxlength: 60, 'aria-label': 'عنوان ستون ' + colDef(kind, c.k)[0], oninput: e => change(() => { b.cols = cols; put1(c, 'label', e.target.value); }, 'col' + c.k) }),
      h('button', { type: 'button', class: 'btn sm', title: 'یک ستون جلوتر', 'aria-label': 'یک ستون جلوتر', disabled: !i, onclick: () => { const l = cols.slice(); l.splice(i - 1, 0, l.splice(i, 1)[0]); put2(l); } }, '↑'), h('button', { type: 'button', class: 'btn sm', title: 'برداشتن ستون', 'aria-label': 'برداشتن ستون', disabled: cols.length < 2, onclick: () => put2(cols.filter(x => x !== c)) }, '×'))),
      left.length ? h('div', { class: 'fchips' }, left.map(k => btn('+ ' + colDef(kind, k)[0], () => put2(cols.concat({ k })), cols.length >= 12))) : null,
      K.cols.desc && cols.some(c => c.k === 'desc') ? tick('سریال و گارانتی زیر نام کالا', !b.nosub, v => put1(b, 'nosub', v ? 0 : 1)) : null);
  };
  const picture = b => h('label', { class: 'btn sm filebtn' }, b.src ? 'تصویر دیگر…' : 'انتخاب تصویر…', h('input', { type: 'file', accept: 'image/*', onchange: async e => { const f = e.target.files[0]; if (!f) return; try { const src = await smallImage(f, 40000); change(() => { b.src = src; }); } catch (err) { fail(err); } } }));
  const signNames = b => { const now = b.names || K.signs || ['امضا'], keep = list => { b.names = list; }; return h('fieldset', {}, h('legend', {}, 'جاهای امضا'), now.map((n, i) => h('div', { class: 'fcol' }, text('sign', n, { maxlength: 80, 'aria-label': 'عنوان امضای ' + (i + 1), oninput: e => change(() => keep((b.names || now).map((x, j) => j === i ? e.target.value : x)), 'sign' + i) }), h('button', { type: 'button', class: 'btn sm', 'aria-label': 'برداشتن', disabled: now.length < 2, onclick: () => change(() => keep(now.filter((x, j) => j !== i))) }, '×'))), btn('+ امضای دیگر', () => change(() => keep(now.concat('امضا'))), now.length >= 6)); };
  const partBox = b => {
    const box = ['text', 'field', 'lines', 'notes', 'party', 'seller', 'totals', 'pays', 'items', 'signs'].includes(b.t), one = b.t === 'text' || b.t === 'field' || b.t === 'lines';
    return [
      b.t === 'text' ? field('متن', area('text', b.text, { rows: 4, maxlength: 3000, oninput: e => change(() => { b.text = e.target.value; }, 'text') })) : null,
      b.t === 'field' ? field('عنوان', words(b, 'label', (fieldDef(kind, b.k) || [''])[0]), 'خالی = همان نام خودش') : null, ['party', 'seller', 'notes'].includes(b.t) ? field('عنوان کادر', words(b, 'label', 'همان نام خودش')) : null,
      b.t === 'field' || b.t === 'lines' ? tick('عنوان چاپ شود', !b.nolabel, v => put1(b, 'nolabel', v ? 0 : 1)) : null, b.t === 'field' ? tick('عنوان بالای مقدار باشد', b.stack, v => put1(b, 'stack', v ? 1 : 0)) : null,
      b.t === 'image' ? picture(b) : null, b.t === 'logo' ? h('p', { class: 'muted' }, 'لوگو در «سرفاکتور» هر کامپیوتر انتخاب می‌شود. ', h('button', { type: 'button', class: 'link', onclick: () => printSetup(() => { draw(); panel(); }) }, 'سرفاکتور…')) : null,
      b.t === 'qr' ? field('کد از روی', select('k', Object.fromEntries(Object.entries(K.fields).filter(([, f]) => f[2] === 'n' || f[2] === 'm').map(([k, f]) => [k, f[0]]).concat([['shop_web', 'وب‌سایت'], ['shop_phone', 'تلفن فروشگاه']])), b.k || K.qr, { onchange: e => change(() => { b.k = e.target.value; }) })) : null,
      ['image', 'logo', 'qr', 'space'].includes(b.t) ? field('ارتفاع (mm)', num(b, 'h', 1, 200, 1, start[b.t].h)) : null, b.t === 'line' ? field('ضخامت (mm)', num(b, 'h', .2, 10, .1, .4)) : null,
      b.t === 'items' ? columns(b) : null, b.t === 'signs' ? signNames(b) : null, b.t === 'totals' && kind !== 'purchase' && kind !== 'account' ? tick('دریافت‌شده و مانده هم بیاید', !b.nopays, v => put1(b, 'nopays', v ? 0 : 1)) : null,
      box ? field('اندازهٔ حروف (برابر حروف فرم)', num(b, 'size', .5, 6, .1, 1)) : null, one ? tick('پررنگ', b.b, v => put1(b, 'b', v ? 1 : 0)) : null,
      !['space', 'line', 'items', 'totals', 'pays', 'notes', 'party', 'seller', 'signs'].includes(b.t) ? field('چیدن', select('a', { '': 'از راست', center: 'وسط', end: 'از چپ' }, b.a || '', { onchange: e => change(() => put1(b, 'a', e.target.value)) })) : null,
      one || b.t === 'line' ? colour(b, 'c', b.t === 'line' ? 'رنگ خط' : 'رنگ نوشته') : null, one ? colour(b, 'bg', 'رنگ زمینه') : null, one ? tick('کادر دور', b.bd, v => put1(b, 'bd', v ? 1 : 0)) : null,
    ];
  };
  const pageBox = () => {
    const p = form.page, custom = p.paper === 'custom';
    return [h('h3', {}, 'کاغذ و ظاهر فرم'),
      kind === 'invoice' ? h('fieldset', {}, h('legend', {}, 'برای کدام فاکتورها (هیچ‌کدام = همه)'), Object.entries(FORM_ON).map(([k, n]) => tick(n, form.on.includes(k), v => { form.on = v ? form.on.concat(k) : form.on.filter(x => x !== k); }))) : null,
      field('کاغذ', select('paper', { A4: 'A4', A5: 'A5', custom: 'اندازهٔ دلخواه (برچسب و…)' }, p.paper, { onchange: e => change(() => { if (e.target.value === 'custom') { [p.w, p.h] = p.land ? PAPER[p.paper].slice().reverse() : PAPER[p.paper]; } p.paper = e.target.value; }) })),
      custom ? h('div', { class: 'two' }, field('عرض (mm)', num(p, 'w', 20, 420, 1, 70)), field('ارتفاع (mm)', num(p, 'h', 15, 420, 1, 50))) : field('جهت', select('land', { '': 'عمودی', 1: 'افقی' }, p.land ? 1 : '', { onchange: e => change(() => { p.land = !!e.target.value; }) })),
      h('div', { class: 'two' }, field('حاشیه (mm)', num(p, 'margin', 0, 30, 1, 10)), field('فاصلهٔ سطرها (mm)', num(p, 'gap', 0, 15, .5, 2.5))),
      field('فونت چاپ', fontSelect('font', p.font, 'وزیرمتن', e => change(() => { p.font = e.target.value; }))), h('div', { class: 'two' }, field('اندازهٔ حروف', num(p, 'size', 5, 24, .5, 10)), field('رنگ فرم', h('input', { type: 'color', name: 'color', value: p.color, oninput: e => change(() => { p.color = e.target.value; }, 'pcolor') }))),
      tick('ارقام فارسی', p.fa, v => { p.fa = v; }), h('p', { class: 'muted' }, 'برای تغییر هر بخش، روی آن در صفحه بزنید.')];
  };
  const panel = () => {
    undoB.disabled = !past.length; redoB.disabled = !ahead.length; if (!sel) { clear(side).append(...pageBox().filter(Boolean)); return; }
    const { r, c, b } = sel, at = form.rows.indexOf(r), i = r.cells.indexOf(c);
    clear(side).append(...[btn('→ کاغذ و ظاهر فرم', () => { sel = null; draw(); panel(); }), h('h3', {}, b ? label(b) : 'ستون خالی'),
      h('div', { class: 'row' }, b ? [btn('بالاتر', () => step(-1)), btn('پایین‌تر', () => step(1)), btn('کپی', () => add(copyOf(b)))] : null, btn('حذف', remove, false, 'fdel')), ...(b ? partBox(b) : []),
      h('fieldset', {}, h('legend', {}, 'سطر'), h('div', { class: 'row' }, btn('سطر بالاتر', () => stepRow(-1), at < 1), btn('سطر پایین‌تر', () => stepRow(1), at === form.rows.length - 1), btn('+ ستون کنارش', () => change(() => { r.cells.splice(i + 1, 0, { w: c.w / 2, blocks: [] }); c.w /= 2; even(r); sel = { r, c: r.cells[i + 1], b: null }; }), r.cells.length >= 6 || isTable(r)), btn('حذف سطر', () => change(() => { form.rows.splice(at, 1); sel = null; }))),
        r.cells.length > 1 ? field('سهم این ستون از عرض (٪)', num(c, 'w', 5, 95, 1, 50), 'یا خط بین ستون‌ها را در صفحه بکشید') : null)].flat().filter(Boolean));
  };

  /* saving */
  const nameBox = text('name', form.name, { placeholder: 'نام فرم', 'aria-label': 'نام فرم', maxlength: 80, class: 'fname', oninput: e => change(() => { form.name = e.target.value; }, 'name') });
  let busy = false;
  const save = async () => {
    if (busy) return; if (!form.name.trim()) { nameBox.focus(); return toast('برای فرم نامی بنویسید.', 'err'); } if (!form.rows.some(r => r.cells.some(c => c.blocks.length))) return toast('فرم خالی است؛ دست‌کم یک بخش در آن بگذارید.', 'err');
    busy = saveB.disabled = true; const sent = JSON.stringify(form);
    const done = f => {
      was = f; toast(formsOnSite() ? 'فرم ذخیره شد؛ در پنجرهٔ چاپ همهٔ کامپیوترها می‌آید.' : 'فرم روی همین کامپیوتر ذخیره شد.');
      if (real && real.last) setPrint({ last: Object.assign(printCfg().last, { [real.last]: 'f:' + f.id }) });   // the paper it was made for opens with it next time
      if (!root.isConnected) return;   // the person went on to another page while it was being saved
      S.dirty = JSON.stringify(form) !== sent; asNewB.hidden = false;   // what was drawn meanwhile is still to be saved
      history.replaceState(null, '', '#/form/' + f.id); S.hash = S.keys.hash = location.hash; S.path = '/form/' + f.id;   // its own address, without drawing the page again
    };
    try { done(await saveForm(form, was)); }
    catch (e) {
      const other = e.status === 409 && e.data && e.data.form;
      if (other) { if (await ask(e.message + ' تغییرهای شما جای آن بنشیند؟ (نه = صفحه همین‌طور می‌ماند و می‌توانید با نام دیگری نسخهٔ تازه بسازید)', 'جایگزین شود')) try { done(await saveForm(form, other)); } catch (x) { fail(x); } }
      else if (e.status === 404 && was && e.data && e.data.error) { was = null; toast(e.message + ' دوباره «ذخیره» را بزنید.', 'err'); }
      else if (!e.status || e.status >= 500) toast('ذخیره نشد: ' + e.message + ' فرم در همین صفحه مانده است؛ با وصل شدن اینترنت دوباره بزنید.', 'err');
      else fail(e);
    } finally { busy = saveB.disabled = false; }
  };
  const saveB = h('button', { class: 'btn primary', onclick: save, title: 'Ctrl+S' }, 'ذخیره'), undoB = h('button', { class: 'btn', onclick: undo, title: 'Ctrl+Z' }, 'برگرداندن'), redoB = h('button', { class: 'btn', onclick: redo, title: 'Ctrl+Y' }, 'دوباره');
  const asNew = () => { was = null; form.name = (form.name.trim() || 'فرم') + ' (کپی)'; nameBox.value = form.name; save(); };
  const asNewB = h('button', { class: 'btn', hidden: !was, onclick: asNew }, 'ذخیره با نام دیگر');
  /** The paper itself, as it is now, saved or not. */
  const paper = async () => {
    const o = opts(), n = formSheet(form, data, more), z = dressSheet(n, o, false), room = h('div', { class: 'fmeasure' }, n); document.body.append(room); if (z.fixed) fitCard(n, n, o.size); layPage(n, o, z); room.remove(); await document.fonts.ready; bridge.print('');
  };
  const root = h('div', { class: 'fedit', onkeydown: keys }, h('div', { class: 'title' }, h('div', { class: 'row fhead' }, nameBox, h('span', { class: 'pill' }, K.name), h('span', { class: 'pill' + (real ? ' ok' : ' warn') }, real ? 'با همین برگهٔ واقعی' : 'با اطلاعات نمونه')), h('div', { class: 'row' }, undoB, redoB, h('button', { class: 'btn', onclick: paper }, 'چاپ آزمایشی'), asNewB, h('button', { class: 'btn', onclick: () => history.back() }, 'بازگشت'), saveB)),
    warn, h('div', { class: 'fwork' }, palette, stage, side), mark, ghost);
  S.after = () => { S.keys = { hash: location.hash, F8: save }; draw(); };   // the page is measured once it is on the screen
  panel(); return root;
}
