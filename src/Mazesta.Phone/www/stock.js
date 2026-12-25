// The stock's pages: purchase invoices entered by scanning, the requests for parts, and what was sent to warranty. Loaded before phone.js, whose helpers they use when a page opens.
const nums = v => digits(v).replace(/\D/g, '');

/* ---------- purchase invoices ---------- */
const purchaseCard = u => card('#/purchase/' + u.id, u.vendor_name || 'بی‌نام', [u.invoice_no && 'شمارهٔ ' + u.invoice_no, u.bought_at_j].filter(Boolean).join(' · '), [u.lines + ' ردیف', u.total != null ? money(u.total) : ''].filter(Boolean).join(' · '), u.settled_at ? pill('تسویه شد', 'done') : u.due_at_j ? pill('تا ' + u.due_at_j, 'waiting_part') : null);
const viewPurchases = q => h('div', {}, head('فاکتورهای خرید'), listView('staff/purchases', { q: q.get('q') || '' }, purchaseCard, 'شمارهٔ فاکتور، فروشنده، کالا یا سریال').el, can('stock', 2) ? h('a', { class: 'btn primary big', href: '#/purchase/new' }, '+ فاکتور خرید') : null);
async function viewPurchase(id, q) {
  if (id === 'new' || q.get('edit')) return purchaseForm(id, q);
  const u = await soon('staff/purchases/' + id);
  return h('div', {}, head('فاکتور خرید ', lat(u.invoice_no || '#' + u.id)), area_('', line('فروشنده', u.vendor_name), line('تاریخ خرید', u.bought_at_j), line('موعد تسویه', u.due_at_j), line('تسویه', u.settled_at_j), u.total != null ? line('جمع', money(u.total)) : null),
    area_('کالاها', u.items.map(x => h('div', { class: 'part' }, h('b', { dir: 'auto' }, x.name), h('span', {}, lat(x.qty), ' عدد', x.unit_cost != null ? ' × ' + money(x.unit_cost) : ''), x.serials.length ? h('small', { class: 'lat muted pre' }, x.serials.join('\n')) : null))), u.notes ? area_('یادداشت', h('p', { class: 'pre' }, u.notes)) : null,
    can('stock', 2) ? h('a', { class: 'btn primary big', href: `#/purchase/${id}?edit=1` }, 'ویرایش') : null);
}

/** A product that is not in the stock yet, made over the page one is on, so the invoice being written stays as it is. */
function quickProduct(sku, done) {
  modal('کالای تازه', (b, close) => {
    const d = draftOf({ category: 'other' }, 'product:' + sku), f = { name: text('new_name', d.rec.name, { required: true, dir: 'auto' }), category: select('new_category', S.cfg.categories, d.rec.category), brand: text('new_brand', d.rec.brand, { dir: 'auto' }) }, body = () => ({ name: f.name.value.trim(), sku, category: f.category.value, brand: f.brand.value.trim() });
    const form = h('form', { onsubmit: saving(() => form, async () => { const p = await d.save('staff/products', body(), true); d.done(); close(); done(p); }) }, h('p', { class: 'muted' }, 'بارکد ', lat(sku), ' هنوز در کالاها نیست.'), field('نام کالا', f.name), field('دسته', f.category), field('برند', f.brand), saveBtn('ثبت و افزودن'));
    b.append(d.watch(form, 'کالای تازه', body)); f.name.focus();
  });
}

/** The lines of an invoice: a product scanned again raises its count; serials are read one after another until the camera is closed. */
function purchaseLines(rows) {
  const box = h('div', { class: 'cards' }), sum = h('b'), total = h('div', { class: 'line' }, h('span', {}, 'جمع'), sum), list = [];
  const count = () => { sum.textContent = money(list.reduce((n, r) => n + (+nums(r.qty.value) || 0) * (+nums(r.cost.value) || 0), 0)); total.hidden = !list.length; };
  const serials = r => [...new Set(r.serials.value.split(/[\n,،]+/).map(s => digits(s).trim()).filter(Boolean))];
  function add(x) {
    const had = x.product_id && list.find(r => r.product_id === x.product_id);
    if (had) { had.qty.value = (+nums(had.qty.value) || 0) + 1; count(); touched(); toast(had.name + ': ' + had.qty.value + ' عدد'); had.el.scrollIntoView({ block: 'nearest' }); return; }
    const r = { product_id: x.product_id, name: x.name, sku: x.sku || '', qty: text('qty', x.qty || 1, { dir: 'ltr', inputmode: 'numeric' }), cost: text('unit_cost', x.unit_cost == null ? '' : x.unit_cost, { dir: 'ltr', inputmode: 'numeric' }), sell: text('sell_price', x.new_sell, { dir: 'ltr', inputmode: 'numeric' }), serials: area('serials', (x.serials || []).join('\n'), { rows: 2, dir: 'ltr' }), category: x.product_id ? null : select('category', S.cfg.categories, x.category || 'other') };
    const costWords = moneyInput(r.cost), sellWords = moneyInput(r.sell), have = h('small'), fit = () => { const n = serials(r).length; have.textContent = n ? n + ' سریال' : ''; if (n > (+nums(r.qty.value) || 0)) r.qty.value = n; count(); };
    const scanMany = async () => {
      for (;;) {
        const v = digits(await bridge.scan(r.name + ' · سریال ' + (serials(r).length + 1))).trim(); if (!v) return;
        const got = serials(r);
        if (v === r.sku) toast('این بارکد خود کالاست، نه سریال.', 'err'); else if (got.includes(v)) toast('این سریال ثبت شده است.', 'err'); else { r.serials.value = got.concat(v).join('\n'); fit(); touched(); toast('سریال ' + (got.length + 1) + ': ' + v); }
        await new Promise(done => setTimeout(done, 900));   // time to move to the next box before the camera reads the same label again
      }
    };
    r.el = h('div', { class: 'card' }, h('div', {}, h('b', { dir: 'auto' }, r.name), h('button', { type: 'button', class: 'x', 'aria-label': 'برداشتن ' + r.name, onclick: async () => { if (await ask('«' + r.name + '» از فاکتور برداشته شود؟', 'بردار')) { list.splice(list.indexOf(r), 1); r.el.remove(); count(); touched(); } } }, '×')),
      h('div', { class: 'pair' }, field('تعداد', r.qty), field('قیمت خرید واحد', r.cost)), costWords, r.category ? field('دستهٔ کالای تازه', r.category) : null,
      field('سریال‌ها (هر خط یکی)', r.serials), h('div', { class: 'row between' }, btn('اسکن سریال‌ها', scanMany, 'sm'), have), h('details', {}, h('summary', {}, 'قیمت فروش تازه'), r.sell, sellWords));
    r.qty.addEventListener('input', count); r.cost.addEventListener('input', count); r.serials.addEventListener('input', fit);
    list.push(r); box.append(r.el); fit(); return r;
  }
  const addProduct = p => { const r = add({ product_id: p.id, name: p.name, sku: p.sku, category: p.category, unit_cost: p.buy_price || null }); touched(); if (r) r.el.scrollIntoView({ block: 'nearest' }); };
  rows.forEach(x => add(x));
  return {
    el: h('div', {}, box, total), addProduct,
    /** The rows as they stand, unfinished ones too: for the draft. */
    state: () => list.map(r => ({ product_id: r.product_id, name: r.name, sku: r.sku, qty: nums(r.qty.value), unit_cost: nums(r.cost.value), new_sell: nums(r.sell.value), serials: serials(r), category: r.category && r.category.value })),
    get: () => list.map(r => {
      const qty = +nums(r.qty.value), cost = nums(r.cost.value); if (!qty) { r.qty.focus(); throw new Error('تعداد «' + r.name + '» را بنویسید.'); } if (cost === '') { r.cost.focus(); throw new Error('قیمت خرید «' + r.name + '» را بنویسید (اگر رایگان است، 0).'); }
      return Object.assign({ product_id: r.product_id || 0, name: r.name, qty, unit_cost: +cost, serials: serials(r) }, r.category ? { category: r.category.value } : {}, nums(r.sell.value) ? { sell_price: +nums(r.sell.value) } : {});
    }),
  };
}

async function purchaseForm(id, q) {
  const isNew = id === 'new', pid = isNew && q.get('pid'), [rec, sup, first] = await Promise.all([isNew ? { vendor_id: 0, bought_at: today(), items: [] } : recent('staff/purchases/' + id), recent('staff/suppliers', 600), pid ? recent('staff/products/' + pid + '?lite=1') : null]), d = draftOf(rec), u = d.rec;
  const sellers = sup.items.filter(v => (v.roles || []).includes('seller') || v.id === u.vendor_id), vendor = select('vendor_id', Object.assign({ 0: '— انتخاب کنید —', new: '+ فروشندهٔ تازه' }, Object.fromEntries(sellers.map(v => [v.id, v.name]))), u.vendor_id), vnew = text('vendor_name', u.vendor_id === 'new' ? u.vendor_name : '', { placeholder: 'نام فروشندهٔ تازه', 'aria-label': 'نام فروشندهٔ تازه' });
  vendor.addEventListener('change', () => { vnew.hidden = vendor.value !== 'new'; if (!vnew.hidden) vnew.focus(); }); vnew.hidden = vendor.value !== 'new';
  const f = { invoice: text('invoice_no', u.invoice_no, { dir: 'ltr' }), date: h('input', { type: 'date', value: u.bought_at || '' }), due: h('input', { type: 'date', value: u.due_at || '' }), settled: check('settled', !!u.settled_at, 'تسویه شد'), notes: area('notes', u.notes, { rows: 2 }) }, lines = purchaseLines(u.items);
  const scanProduct = async () => { const c = digits(await bridge.scan('بارکد کالا')).trim(); if (!c) return; try { const p = await productByCode(c); if (p) lines.addProduct(p); else quickProduct(c, lines.addProduct); } catch (e) { fail(e); } };
  const head_ = () => Object.assign(isNew ? {} : { id: u.id, updated: u.updated }, { vendor_name: vendor.value === 'new' ? vnew.value.trim() : '', invoice_no: digits(f.invoice.value).trim(), bought_at: f.date.value, due_at: f.due.value, notes: f.notes.value });
  const send = async force => {
    const body = Object.assign(head_(), { vendor_id: +vendor.value || 0, settled: $('input', f.settled).checked ? 1 : 0, force, items: lines.get() });
    if (!body.vendor_id && !body.vendor_name) { vendor.focus(); throw new Error('فروشنده را انتخاب کنید.'); } if (!body.items.length) throw new Error('هنوز کالایی در فاکتور نیست؛ بارکدش را اسکن کنید.');
    try { const r = await d.save('staff/purchases', body, isNew); d.done(); toast('فاکتور خرید ثبت شد.'); leave('#/purchase/' + r.id); }
    catch (e) { if (e.status === 409 && e.data && e.data.duplicate) { if (await ask(e.message + ' باز هم ثبت شود؟', 'ثبت کن')) return send(true); return; } await conflict(e, d); }
  };
  // the keyboard's Enter goes to the next box: an invoice half written is not sent by it
  const form = h('form', { class: 'panel', onsubmit: saving(() => form, () => send(false)), onkeydown: e => { if (e.key !== 'Enter' || e.target.tagName !== 'INPUT') return; e.preventDefault(); const all = [...form.querySelectorAll('input:not([type=checkbox]), select, textarea')].filter(x => x.offsetParent); (all[all.indexOf(e.target) + 1] || e.target).focus(); } },
    field('فروشنده', vendor), vnew, h('div', { class: 'pair even' }, field('شمارهٔ فاکتور', f.invoice), field('تاریخ خرید', f.date)), h('h3', {}, 'کالاها'), lines.el, btn('+ کالا با نام', () => pickProduct(p => p.id ? lines.addProduct(p) : lines.addProduct({ name: p.name }), 'افزودن همین نام به‌عنوان کالای تازه', c => quickProduct(c, lines.addProduct)), 'big'),
    h('div', { class: 'pair even' }, field('موعد تسویه', f.due), h('div', { class: 'field' }, h('span', {}, 'وضعیت'), f.settled)), field('یادداشت', f.notes), saveBtn(isNew ? 'ثبت فاکتور' : 'ذخیره', btn('اسکن کالا', scanProduct)));
  if (first && !d.old) lines.addProduct(first.product);
  return h('div', {}, head(isNew ? 'فاکتور خرید تازه' : ['فاکتور خرید ', lat(u.invoice_no || '#' + u.id)]), d.watch(form, isNew ? 'فاکتور خرید تازه' : 'فاکتور خرید ' + (rec.invoice_no || '#' + u.id), () => Object.assign(head_(), { vendor_id: vendor.value, settled_at: $('input', f.settled).checked, items: lines.state() })));
}

/* ---------- requests for parts ---------- */
const SHORT_KINDS = { other: 'سایر', job: 'سرویس', build: 'سیستم نو', invoice: 'فاکتور' }, SHORT_TONE = { open: 'cancelled', looking: 'review', bought: 'done', arrived: 'done' };
function viewShortages(q) {
  const status = q.get('status') || 'active', draw = (x, r) => card(() => shortageDialog(x, r), x.qty + ' × ' + x.name, [(x.kindText || '') + (x.ref ? ' ' + x.ref : ''), x.customer_name].filter(Boolean).join(' · '), [x.who, x.created_j].filter(Boolean).join(' · '), pill(x.statusText, SHORT_TONE[x.status]));
  const l = listView('staff/shortages', { q: q.get('q') || '', status: status === 'all' ? '' : status }, draw, 'قطعه، شماره، مشتری یا درخواست‌دهنده');
  if (q.get('new')) setTimeout(() => { if (location.hash.includes('new=1')) shortageAsk(q); }); 
  return h('div', {}, head('درخواست قطعه‌ها'), chips({ active: 'باز', open: 'تازه', looking: 'در حال پیدا کردن', bought: 'خریداری شد', arrived: 'رسید', all: 'همه' }, status, k => l.set({ status: k === 'all' ? '' : k })), l.el, btn('+ درخواست قطعه', () => shortageAsk(new URLSearchParams()), 'primary big'));
}
function shortageAsk(q) {
  modal('درخواست قطعه', (b, close) => {
    const d = draftOf({ name: q.get('name'), qty: 1, kind: q.get('kind') || 'other', ref: q.get('ref') }, 'shortage?' + ['kind', 'ref', 'name'].map(k => q.get(k) || '').join(':')), r = d.rec, f = { name: text('name', r.name, { required: true, placeholder: 'مثلاً: پردازندهٔ Ryzen 5 7600' }), qty: text('qty', r.qty, { dir: 'ltr', inputmode: 'numeric' }), kind: select('kind', SHORT_KINDS, r.kind), ref: text('ref', r.ref, { dir: 'ltr' }), note: text('note', r.note, { placeholder: 'مدل دقیق، رنگ، عجله …' }) }, body = () => ({ name: f.name.value.trim(), qty: nums(f.qty.value), kind: f.kind.value, ref: digits(f.ref.value).trim(), note: f.note.value });
    const form = h('form', { onsubmit: saving(() => form, async () => { await d.save('staff/shortages', Object.assign(body(), { customer_id: +q.get('cid') || 0 }), true); d.done(); close(); toast('درخواست ثبت شد.'); if (location.hash.startsWith('#/shortages')) leave('#/shortages?t=' + Date.now()); }) },
      field('قطعه', f.name), h('div', { class: 'pair' }, field('تعداد', f.qty), field('برای', f.kind)), field('شمارهٔ سرویس / سیستم / فاکتور', f.ref), field('یادداشت', f.note), saveBtn('ثبت درخواست')); b.append(d.watch(form, 'درخواست قطعه', body));
  });
}
/** What each person may do is the site's rule: the buyers set the status, the seller and their note; the asker changes or withdraws an open request; the reception says it has arrived. */
async function shortageDialog(x, r) {
  const buyer = !!r.canAnswer, own = x.asked_by === r.uid && x.status === 'open', recv = !buyer && !!r.canReceive && !['arrived', 'cancelled'].includes(x.status), all = r.statuses;
  let vendors = []; if (buyer) try { vendors = (await recent('staff/suppliers?role=seller', 600)).items; } catch (e) { return fail(e); }
  const opts = Object.assign(buyer ? Object.assign({}, all) : { [x.status]: all[x.status] }, own && !buyer ? { cancelled: 'پس می‌گیرم (لغو)' } : {}, recv ? { arrived: all.arrived } : {});
  const d = draftOf(x, 'shortage:' + x.id); x = d.rec;
  modal('درخواست قطعه', (b, close) => {
    const f = { name: text('name', x.name, { readOnly: !(buyer || own) }), qty: text('qty', x.qty, { dir: 'ltr', inputmode: 'numeric', readOnly: !(buyer || own) }), note: text('note', x.note, { readOnly: !(buyer || own) }), status: select('status', opts, x.status, { disabled: Object.keys(opts).length < 2 }), vendor: select('vendor_id', Object.assign({ 0: '— مشخص نیست —' }, Object.fromEntries(vendors.map(v => [v.id, v.name])), x.vendor_id && !vendors.some(v => v.id === x.vendor_id) ? { [x.vendor_id]: x.vendor_name } : {}), x.vendor_id || 0), ans: text('ans_note', x.ans_note) };
    const body = () => Object.assign({ id: x.id, updated: x.updated, status: f.status.value }, buyer || own ? { name: f.name.value.trim(), qty: nums(f.qty.value), note: f.note.value } : {}, buyer ? { vendor_id: +f.vendor.value, ans_note: f.ans.value } : {});
    const send = async more => { try { await POST('staff/shortages', Object.assign(body(), more)); d.done(); close(); toast('ثبت شد.'); route(); } catch (e) { await conflict(e, d, send); } };
    const form = h('form', { onsubmit: saving(() => form, () => send()) }, h('p', { class: 'muted' }, [(x.kindText || '') + (x.ref ? ' ' + x.ref : ''), x.customer_name, x.who, x.created_j].filter(Boolean).join(' · ')), field('وضعیت', f.status), buyer ? field('خرید از', f.vendor) : line('خرید از', x.vendor_name), buyer ? field('یادداشت خریدار', f.ans) : line('یادداشت خریدار', x.ans_note), field('قطعه', f.name), field('تعداد', f.qty), field('یادداشت درخواست', f.note),
      buyer || own || recv ? saveBtn('ثبت') : null, x.history.length ? h('div', {}, h('h3', {}, 'تاریخچه'), [...x.history].reverse().map(e => h('div', { class: 'part' }, h('small', { class: 'muted' }, lat(e.at_j + ' ' + e.time), ' ', e.who), h('b', {}, e.statusText), e.note ? h('span', {}, e.note) : null))) : null);
    b.append(d.watch(form, 'درخواست قطعه', body));
  });
}

/* ---------- sent to warranty ---------- */
const SHIP_TONE = { sent: 'waiting_part', back: 'review', done: 'done' };
const shipCard = s => card('#/ship/' + s.id, s.part_name, [s.vendor_name, s.sent_at_j].filter(Boolean).join(' · '), [s.serial, s.owner === 'customer' ? s.customer_name || s.ref : 'مازستا'].filter(Boolean).join(' · '), pill(s.stateText, SHIP_TONE[s.state]));
function viewShips(q) {
  const status = q.get('status') || 'open', l = listView('staff/ships', { q: q.get('q') || '', status: status === 'all' ? '' : status }, shipCard, 'قطعه، سریال، مشتری یا شرکت');
  return h('div', {}, head('گارانتی'), chips({ open: 'تحویل‌نشده', sent: 'نزد گارانتی', back: 'برگشته', all: 'همه' }, status, k => l.set({ status: k === 'all' ? '' : k })), l.el, can('ships', 2) ? h('a', { class: 'btn primary big', href: '#/ship/new' }, '+ ارسال تازه') : null);
}
async function viewShip(id, q) {
  if (id === 'new' || q.get('edit')) return shipForm(id, q);
  const s = await soon('staff/ships/' + id);
  return h('div', {}, head(s.part_name), area_('', pill(s.stateText, SHIP_TONE[s.state]), line('سریال', s.serial), line('گارانتی', s.vendor_name), line('ارسال', s.sent_at_j), line('شمارهٔ پیگیری', s.tracking), line('مال', s.owner === 'customer' ? s.customer_name || s.ref : 'مازستا'), line('شمارهٔ سرویس / فاکتور', s.ref)), s.problem ? area_('خرابی', h('p', { class: 'pre' }, s.problem)) : null,
    s.vendor_reply || s.received_at ? area_('جواب و بازگشت', line('رسید', s.received_at_j), line('قطعهٔ برگشتی', s.back_part), line('سریال برگشتی', s.back_serial), line('قفسه', s.shelf), s.vendor_reply ? h('p', { class: 'pre' }, s.vendor_reply) : null, s.fix_notes ? h('p', { class: 'pre' }, s.fix_notes) : null) : null, s.customer_reply ? area_('جواب به مشتری', h('p', { class: 'pre' }, s.customer_reply)) : null,
    can('ships', 2) ? h('a', { class: 'btn primary big', href: `#/ship/${id}?edit=1` }, 'ویرایش و ثبت بازگشت') : null);
}
async function shipForm(id, q) {
  const isNew = id === 'new', [rec, list] = await Promise.all([isNew ? { owner: 'mazesta', sent_at: today(), serial: q.get('serial') || '' } : recent('staff/ships/' + id), recent('staff/ships?per=1', 600)]), d = draftOf(rec), s = d.rec, T = (k, o) => text(k, s[k], o), A = k => area(k, s[k], { rows: 2 }), D = k => h('input', { type: 'date', value: s[k] || '' });
  const f = { part_name: T('part_name', { required: true, dir: 'auto' }), serial: T('serial', { dir: 'ltr' }), problem: A('problem'), sent_at: D('sent_at'), tracking: T('tracking', { dir: 'ltr' }), vendor_reply: A('vendor_reply'), received_at: D('received_at'), back_part: T('back_part', { dir: 'auto' }), back_serial: T('back_serial', { dir: 'ltr' }), shelf: T('shelf'), fix_notes: A('fix_notes'), owner: select('owner', { mazesta: 'مال مازستا', customer: 'مال مشتری' }, s.owner), ref: T('ref', { dir: 'ltr' }), customer_reply: A('customer_reply') };
  const vendor = select('vendor_id', Object.assign({ 0: '— انتخاب کنید —', new: '+ شرکت تازه' }, Object.fromEntries(list.vendors.map(v => [v.id, v.name]))), s.vendor_id), vnew = text('vendor_new', s.vendor_new, { placeholder: 'نام شرکت گارانتی', 'aria-label': 'نام شرکت گارانتی تازه' }), picked = check('picked_up', s.picked_up, 'تحویل داده شد'), who = custPicker(s.customer_id ? { id: s.customer_id, name: s.customer_name } : null, true, s), owner = h('div', {}, field('شمارهٔ سرویس / فاکتور', f.ref, can('customers') ? 'یا مشتری را از فهرست انتخاب کنید' : ''), can('customers') ? who.el : null);
  const show = () => { vnew.hidden = vendor.value !== 'new'; owner.hidden = f.owner.value !== 'customer'; }; vendor.addEventListener('change', show); f.owner.addEventListener('change', show); show();
  const body = () => Object.assign(isNew ? {} : { id: s.id, updated: s.updated }, Object.fromEntries(Object.entries(f).map(([k, e]) => [k, /serial|tracking|ref/.test(k) ? digits(e.value).trim() : e.value.trim()])), { vendor_id: +vendor.value || 0, vendor_new: vendor.value === 'new' ? vnew.value.trim() : '', picked_up: $('input', picked).checked }, f.owner.value === 'customer' ? { customer_id: who.body().customer_id || 0 } : {});
  const send = async more => { try { const r = await d.save('staff/ships', Object.assign(body(), more), isNew); d.done(); toast('ثبت شد.'); leave('#/ship/' + r.id); } catch (e) { if (e.status === 409) e.data = { current: true }; await conflict(e, d, send); } };   // the site sends no newer copy of a shipment with its refusal
  const form = h('form', { class: 'panel', onsubmit: saving(() => form, () => send()) }, field('قطعه و مدل', f.part_name), field('سریال', scanBox(f.serial, 'سریال قطعه')), field('خرابی', f.problem), field('گارانتی / تعمیرگاه', vendor), vnew, h('div', { class: 'pair even' }, field('تاریخ ارسال', f.sent_at), field('شمارهٔ پیگیری', f.tracking)), field('مال چه کسی', f.owner), owner,
    isNew ? null : [h('h3', {}, 'جواب و بازگشت'), field('جواب شرکت', f.vendor_reply), h('div', { class: 'pair even' }, field('تاریخ رسیدن', f.received_at), field('قفسه', f.shelf)), field('قطعهٔ برگشتی', f.back_part), field('سریال برگشتی', scanBox(f.back_serial, 'سریال برگشتی')), field('کار انجام‌شده', f.fix_notes), picked, field('جواب به مشتری', f.customer_reply)], saveBtn(isNew ? 'ثبت ارسال' : 'ذخیره'));
  return h('div', {}, head(isNew ? 'ارسال به گارانتی' : 'ویرایش گارانتی'), d.watch(form, isNew ? 'ارسال به گارانتی' : 'ویرایش گارانتی', () => Object.assign(body(), { vendor_id: vendor.value }, who.state())));
}
