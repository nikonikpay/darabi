// The staff's phone pages: scan a label, a barcode or a serial, find people, take in a service, follow the work. h(), field(), modal()… come from the Desk's ui.js, date boxes from its dates.js.
const S = { me: null, cfg: null };
class ApiError extends Error { constructor(m, status, data) { super(m); this.status = status; this.data = data; } }
async function api(method, path, body, op) {
  const bad = method === 'POST' && [...document.querySelectorAll('input.date')].find(x => x.bad); if (bad) { bad.focus(); throw new ApiError(BAD_DATE, 0); }
  const r = await bridge.api(method, path, body, op), d = r.data;
  if (r.status >= 200 && r.status < 300 && d) return d;
  if (r.status === 401 && S.me) { S.me = null; login('نشست شما تمام شد؛ دوباره وارد شوید.'); }
  throw new ApiError((d && (d.error || d.message)) || (r.status ? 'سایت پاسخ درستی نداد (' + r.status + ').' : 'به سایت وصل نشد؛ اینترنت گوشی را ببینید.'), r.status, d);
}
/** The site takes a second or two for any answer, so its last answers are kept while the app is open (never on the phone's storage): a page seen before opens at once. */
const SEEN = new Map(), ASKED = new Map(); let saves = 0;
/** The same question is never on its way twice: who asks again before the answer comes gets that answer (not across a save, whose answer may tell what was before it). */
const GET = async p => {
  const at = saves, key = at + ' ' + p; if (!ASKED.has(key)) ASKED.set(key, api('GET', p).then(r => JSON.stringify(r)).finally(() => ASKED.delete(key)));
  const text = await ASKED.get(key);
  if (at === saves) { SEEN.delete(p); if (SEEN.size >= 200) SEEN.delete(SEEN.keys().next().value); SEEN.set(p, { text, time: Date.now() }); }
  return JSON.parse(text);
};
/** After a save no record is shown from before it; lists and counts are, until their new answer comes. Tasks change only by their own saves and by a new record. */
const POST = (p, b, op) => api('POST', p, b || {}, op).finally(() => { saves++; SEEN.forEach((v, k) => { if (b && b.id && k.startsWith('staff/tasks') && !p.startsWith('staff/tasks')) return; if (/[?&](page|box)=|counts(\?|$)/.test(k)) v.time = 0; else SEEN.delete(k); }); });
/** For a form: the answer of the last minute, else a new one (the site still refuses a save over a colleague's). */
const recent = async (p, secs = 60) => { const c = SEEN.get(p); return c && Date.now() - c.time < secs * 1000 ? JSON.parse(c.text) : GET(p); };
/** For a page: the last answer at once, and when it is older than a minute (five seconds when its lit tab is tapped: `asked`) a new one is asked for; `again` draws the page once more if it differs. */
let asked = 0;
async function soon(p, again = redraw) {
  const c = SEEN.get(p), at = routing; if (!c) return GET(p);
  if (Date.now() - c.time > (asked === at ? 5e3 : 6e4)) GET(p).then(r => { if (at === routing && JSON.stringify(r) !== c.text) again(); }, e => { if (at !== routing || !S.me) return; if (e.status >= 400 && e.status < 500) { SEEN.delete(p); again(); } else fail(e); });
  return JSON.parse(c.text);
}
const qs = o => { const s = Object.entries(o).filter(([, v]) => v !== '' && v != null).map(([k, v]) => k + '=' + encodeURIComponent(v)).join('&'); return s ? '?' + s : ''; };
const can = (area, level) => !!S.me && (S.me.perms[area] || 0) >= (level || 1);
const seesStock = () => can('stock') || can('builds', 2) || can('jobs', 2) || can('accounting');   // the site's own rule for the goods list
const fail = e => toast(e && e.message ? e.message : String(e), 'err');
/** An id of its own for a new record: sent again after a lost answer, the site gives back the one already made. */
const newOp = () => [...crypto.getRandomValues(new Uint8Array(16))].map(b => b.toString(16).padStart(2, '0')).join('');
const go = to => { if (location.hash === to) route(); else location.hash = to; };
const lat = (t, cls) => h('span', { class: 'lat ' + (cls || '') }, t);
const btn = (label, onclick, cls) => h('button', { type: 'button', class: 'btn ' + (cls || ''), onclick }, label);
const area_ = (title, ...kids) => h('section', { class: 'panel' }, title ? h('h3', {}, title) : null, kids);
const line = (k, v) => v === '' || v == null || v === false ? null : h('div', { class: 'line' }, h('span', {}, k), h('b', { dir: 'auto' }, v));
const TONE = { delivered: 'ok', ready: 'ok', tested: 'ok', done: 'ok', waiting_part: 'warn', review: 'warn', testing: 'warn', blocked: 'bad', cancelled: 'bad' };
const pill = (t, k) => h('span', { class: 'pill ' + (TONE[k] || '') }, t);

/* ---------- scanning ---------- */

/** What a scanned text is: the card on a case (…?mz=b:<number> a computer, j:<number> a service), or a plain code (a receipt's number, a barcode, a serial). */
function scanTarget(raw) {
  const s = digits(raw).trim(), m = s.match(/[?&]mz=([bj])(?::|%3A)([^&#]+)/i);
  if (!m) return { code: s };
  let number = m[2]; try { number = decodeURIComponent(number); } catch (e) { }
  return { kind: m[1].toLowerCase() === 'b' ? 'build' : 'job', number };
}
const same = (r, n) => [r.number, r.service_no, r.invoice_no].some(x => x && String(x).toLowerCase() === n.toLowerCase());
async function byNumber(kind, n) { if (!can(kind + 's')) return null; const r = await GET('staff/' + kind + 's' + qs({ q: n, per: 20 })); return r.items.find(x => same(x, n)) || null; }
/** The service or computer of a plain code, by one question for both; the site gives eight of each, so only a full list is asked for by itself. */
async function anyNumber(n) {
  const f = n.length > 1 ? await GET('staff/find' + qs({ q: n })) : null;
  for (const k of ['job', 'build']) { const l = f && f[k + 's'], r = l && l.find(x => same(x, n)) || (!l || l.length >= 8 ? await byNumber(k, n) : null); if (r) return `#/${k}/${r.id}`; }
  return '';
}

/** Scans and opens what the code names; a code nothing knows gets a page of what can be done with it. */
async function scanOpen() {
  const raw = await bridge.scan('برچسب، بارکد یا سریال'); if (!raw) return;
  const t = scanTarget(raw);
  try {
    if (t.kind) {
      if (!can(t.kind + 's')) return toast('دسترسی دیدن این پرونده را ندارید.', 'err');
      const r = await byNumber(t.kind, t.number); return r ? go(`#/${t.kind}/${r.id}`) : toast('پرونده‌ای با شمارهٔ ' + t.number + ' پیدا نشد.', 'err');
    }
    if (!t.code) return;
    const at = await anyNumber(t.code); if (at) return go(at);
    if (seesStock()) { const p = await productByCode(t.code); if (p) return go('#/product/' + p.id); }
    go('#/code?c=' + encodeURIComponent(t.code));
  } catch (e) { fail(e); }
}
async function productByCode(code) { const r = await GET('staff/products' + qs({ q: code, per: 20 })); return r.items.find(p => String(p.sku).toLowerCase() === code.toLowerCase()) || null; }
/** A text box with a scan button beside it. */
const scanBox = (input, what) => h('div', { class: 'scanbox' }, input, h('button', { type: 'button', class: 'btn', 'aria-label': 'اسکن ' + what, onclick: async () => { const v = await bridge.scan(what); if (v) { input.value = v.trim(); input.dispatchEvent(new Event('input', { bubbles: true })); } } }, 'اسکن'));

async function viewCode(q) {
  const c = q.get('c') || '', t = c.length >= 3 ? await soon('staff/serial' + qs({ q: c })) : { bought: [], builds: [], jobs: [], ships: [] };
  const rows = [
    ...t.builds.map(x => card('#/build/' + x.id, x.service_no || x.invoice_no || '#' + x.id, x.model || x.title, x.customer_name)), ...t.jobs.map(x => card('#/job/' + x.id, x.service_no, x.part || x.device, x.customer_name)),
    ...t.bought.map(x => card(x.product_id ? '#/product/' + x.product_id : null, x.product_name || 'خرید', 'خریده شده', x.vendor_name)), ...t.ships.map(x => card(null, x.part_name || x.serial, x.received_at ? 'از گارانتی برگشته' : 'نزد گارانتی است', x.vendor_name))];
  return h('div', {}, head('کد ' , lat(c)), rows.length ? [h('p', { class: 'muted' }, 'این سریال اینجاها ثبت شده است:'), h('div', { class: 'cards' }, rows)] : area_('', h('p', {}, 'این کد در پرونده‌ها، کالاها و سریال‌ها نیست.')),
    can('stock', 2) ? h('a', { class: 'btn primary big', href: '#/product/new?sku=' + encodeURIComponent(c) }, 'ثبت کالای تازه با این بارکد') : null,
    can('jobs', 2) ? h('a', { class: 'btn big', href: '#/job/new?serial=' + encodeURIComponent(c) }, 'پذیرش دستگاه با این سریال') : null, can('ships', 2) ? h('a', { class: 'btn big', href: '#/ship/new?serial=' + encodeURIComponent(c) }, 'ارسال قطعه‌ای با این سریال به گارانتی') : null);
}

/* ---------- drafts ---------- */
/** A form not saved yet stays on the phone as it is typed, so closing the app, a call or a walk to another page loses nothing: opened again, it is as it was left. */
const DRAFT = { open: [], timer: 0, mine: () => bridge.session().server + '|' + S.me.id + '|' };
const drafts = () => { const m = DRAFT.mine(); return Object.entries(bridge.drafts()).filter(([k]) => k.startsWith(m)).map(([k, t]) => Object.assign({ key: k, at: k.slice(m.length) }, JSON.parse(t))).sort((a, b) => b.time - a.time); };
/** A form's record with its draft laid over it. The draft keeps the record's `updated` as it was then (a colleague's change since is still noticed) and the id of a new record (sent twice, it is made once). */
function draftOf(rec, at) {
  keepDrafts(); at = at || location.hash; const old = drafts().find(d => d.at === at), d = { key: DRAFT.mine() + at, op: old ? old.op : newOp(), old: !!old, sent: old && old.sent, rec: old ? Object.assign({}, rec, old.data) : rec };
  d.watch = (form, title, get) => { Object.assign(d, { form, title, get }); DRAFT.open.push(d); if (old) form.prepend(h('div', { class: 'draft' }, h('span', {}, 'نوشته‌های قبلی شما برگشت؛ هنوز ذخیره نشده.'), btn('از نو', async () => { if (await ask('نوشته‌های ذخیره‌نشدهٔ این فرم پاک شود؟', 'پاک کن')) { d.done(); route(); } }, 'sm'))); return form; };
  // a new record whose first answer was lost and which was changed since: the site gives back the one it made, so what was changed is saved onto it
  d.save = async (path, body, isNew) => {
    if (!isNew) return POST(path, body); const first = d.sent, now = JSON.stringify(body); if (!first) d.sent = now; d.changed = true; keepDrafts();
    try { const r = await POST(path, body, d.op); return first && first !== now ? await POST(path, Object.assign({}, r, body, { id: r.id, updated: r.updated })) : r; }
    catch (e) { if (!first && e.status && e.status < 500) { d.sent = null; d.changed = true; keepDrafts(); } throw e; }   // refused: nothing was made
  };
  d.done = () => { d.get = null; bridge.draft(d.key, ''); }; return d;
}
function keepDrafts() { clearTimeout(DRAFT.timer); DRAFT.timer = 0; DRAFT.open.forEach(d => { if (d.get && d.changed) { d.changed = false; d.old = true; bridge.draft(d.key, JSON.stringify({ time: Date.now(), title: d.title, op: d.op, sent: d.sent, data: d.get() })); } }); }
/** Something in a form changed: the form given, else the page's own (a part picked, a serial scanned). */
function touched(form) { const d = DRAFT.open.find(x => x.get && (form ? x.form === form : $('#view').contains(x.form))); if (!d) return; d.changed = true; if (!DRAFT.timer) DRAFT.timer = setTimeout(keepDrafts, 400); }
document.addEventListener('input', e => touched(e.target.closest('form') || {}));
document.addEventListener('visibilitychange', keepDrafts); window.addEventListener('pagehide', keepDrafts);

/* ---------- pieces ---------- */
const head = (...t) => h('header', { class: 'head' }, h('button', { type: 'button', class: 'back', 'aria-label': 'برگشت', onclick: () => phoneBack() || go('#/') }, '›'), h('h2', {}, t), micBtn());
const card = (href, title, sub, extra, tag) => h(typeof href === 'function' ? 'button' : href ? 'a' : 'div', typeof href === 'function' ? { type: 'button', class: 'card', onclick: href } : { class: 'card', href }, h('div', {}, h('b', { dir: 'auto' }, title), tag || null), sub ? h('div', { dir: 'auto' }, sub) : null, extra ? h('small', { class: 'muted', dir: 'auto' }, extra) : null);
const jobCard = j => card('#/job/' + j.id, j.number, [j.device || j.deviceText, j.received_at_j].filter(Boolean).join(' · '), j.customer_name, pill(j.statusText, j.status));
const buildCard = b => card('#/build/' + b.id, b.number || '#' + b.id, b.title, [b.customer_name, b.sold_at_j].filter(Boolean).join(' · '), pill(b.statusText, b.status));
const custCard = c => card('#/customer/' + c.id, c.name || 'بی‌نام', lat(c.mobile), c.groupText === 'مشتری' ? '' : c.groupText);
const productCard = p => card('#/product/' + p.id, p.name, [p.categoryText, p.brand].filter(Boolean).join(' · '), p.sku, h('span', { class: 'pill ' + (p.stock > 0 ? 'ok' : '') }, 'موجودی ', lat(p.stock)));

/** A list that searches as one types and adds its next page on a tap. */
function listView(path, params, draw, hint) {
  const box = h('div', { class: 'cards' }), more = btn('بیشتر', () => load(page + 1), 'big'), input = h('input', { type: 'search', placeholder: hint, value: params.q || '', autocomplete: 'off', enterkeyhint: 'search' }); let page = 1, turn = 0;
  const load = async n => {
    const mine = ++turn; more.disabled = true;
    try { const p = path + qs(Object.assign({}, params, { page: n })), r = await (n === 1 ? soon(p, () => { if (mine === turn) load(1); }) : GET(p)); if (mine !== turn) return; if (n === 1) clear(box); page = n; box.append(...r.items.map(x => draw(x, r))); if (!r.total) box.append(h('p', { class: 'muted empty' }, 'موردی پیدا نشد.')); more.hidden = n * r.per >= r.total; }
    catch (e) { if (mine === turn) fail(e); } finally { more.disabled = false; }
  };
  const find = debounce(() => load(1), 600); input.addEventListener('input', () => { params.q = digits(input.value).trim(); find(); }); more.hidden = true; load(1);
  return { el: [input, box, more], set: o => { Object.assign(params, o); load(1); } };
}
function chips(opts, value, pick) {
  const row = h('div', { class: 'chips' }); const draw = v => { clear(row); Object.entries(opts).forEach(([k, t]) => row.append(h('button', { type: 'button', class: 'chip' + (k === v ? ' on' : ''), 'aria-pressed': String(k === v), onclick: () => { draw(k); pick(k); } }, t))); };
  draw(value); return row;
}
/** Saves once: the button waits for the answer, an error stays on the page with what was typed. */
const saving = (form, work) => async e => { e.preventDefault(); const b = form().querySelector('.btn.save'); if (b.disabled) return; b.disabled = true; keepDrafts(); try { await work(); } catch (x) { fail(x); } finally { b.disabled = false; } };
/** Stays at the bottom of the screen while the form scrolls: one box changed is saved from where one is. */
const saveBtn = (t, ...beside) => h('div', { class: 'savebar' }, beside, h('button', { class: 'btn primary save' }, t || 'ذخیره'));

function custPicker(cur, known, was = {}) {
  let sel = cur; const box = h('div'), mobile = text('c_mobile', was.c_mobile, { dir: 'ltr', inputmode: 'tel', placeholder: '09121234567' }), name = text('c_name', was.c_name, { placeholder: 'نام مشتری' }), found = h('div', { class: 'cards' }); let turn = 0;
  const look = debounce(async v => { const mine = ++turn; if (!can('customers') || v.length < 3) return clear(found); try { const r = await recent('staff/customers' + qs({ q: v, per: 5 })); if (mine === turn) clear(found).append(...r.items.map(c => h('button', { type: 'button', class: 'card', onclick: () => { sel = c; touched(); draw(); } }, h('b', {}, c.name || 'بی‌نام'), ' ', lat(c.mobile)))); } catch (e) { } }, 600);
  mobile.addEventListener('input', () => look(digits(mobile.value).trim())); name.addEventListener('input', () => look(name.value.trim()));
  const draw = () => { clear(box); clear(found); if (sel) box.append(h('div', { class: 'chosen' }, h('b', {}, sel.name || 'بی‌نام'), ' ', lat(sel.mobile), btn('تغییر', () => { sel = null; touched(); draw(); }, 'sm'))); else box.append(field('موبایل مشتری', mobile), field('نام مشتری', name, !known && can('customers', 2) ? 'اگر ثبت نشده باشد، با ذخیره ساخته می‌شود.' : ''), found); };
  draw(); return { el: box, error: () => sel || digits(mobile.value).trim() ? '' : 'مشتری را انتخاب کنید یا موبایلش را بنویسید.', state: () => sel ? { customer_id: sel.id, customer_name: sel.name, customer_mobile: sel.mobile } : { customer_id: 0, c_mobile: mobile.value, c_name: name.value }, body: () => sel ? { customer_id: sel.id } : { c_mobile: digits(mobile.value).trim(), c_name: name.value.trim() } };
}

/** The customer of a record or its draft; a new one may be opened for a customer already chosen (?cid=). */
const custOf = async (r, q) => custPicker(r.customer_id ? { id: r.customer_id, name: r.customer_name, mobile: r.customer_mobile } : r.c_mobile == null && q.get('cid') ? (await recent('staff/customers/' + q.get('cid'))).customer : null, false, r);

/** The ticks of what came in with a device (and the checks before it leaves), for the device type chosen. */
function ticks(rec, dtype, lists) {
  const c = rec.checks || { recv: [], check: [], note: '' }, on = { recv: new Set(c.recv), check: new Set(c.check) }, all = S.cfg.checklists || {}, note = area('checks_note', c.note, { rows: 2, placeholder: 'توضیح لوازم دریافتی' }), box = h('div');
  const draw = () => { clear(box); lists.forEach(([l, label]) => { const items = Object.entries((all[l] || {})[dtype.value] || {}); if (items.length) box.append(h('fieldset', {}, h('legend', {}, label), h('div', { class: 'ticks' }, items.map(([k, t]) => h('label', { class: 'tick' }, h('input', { type: 'checkbox', checked: on[l].has(k), onchange: e => e.target.checked ? on[l].add(k) : on[l].delete(k) }), t))))); }); box.append(note); };
  dtype.addEventListener('change', draw); draw(); return { el: box, body: () => ({ recv: [...on.recv], check: [...on.check], note: note.value }) };
}

/** The parts of a computer or a service. A row keeps every value it came with (prices, warranty, vendor); the phone changes its name, its serial and its ticks. */
function partsEditor(rows, key, o) {
  const { money: priced, changed = () => { } } = o || {};
  const list = rows.map(r => Object.assign({}, r)), box = h('div', { class: 'cards' });
  const draw = () => { clear(box); list.forEach((r, i) => { const sn = text('serial', r.serial, { dir: 'ltr', placeholder: 'سریال', oninput: e => { r.serial = e.target.value; } });
    box.append(h('div', { class: 'card' }, h('div', {}, h('b', { dir: 'auto' }, r[key]), h('button', { type: 'button', class: 'x', 'aria-label': 'برداشتن ' + r[key], onclick: async () => { if (await ask('«' + r[key] + '» از فهرست برداشته شود؟', 'بردار')) { list.splice(i, 1); touched(); draw(); changed(); } } }, '×')), key === 'name' ? partCost(r, priced) : null, scanBox(sn, 'سریال'),
      key === 'model' ? h('div', { class: 'row' }, h('label', { class: 'tick' }, h('input', { type: 'checkbox', checked: !!r.qc, onchange: e => { r.qc = e.target.checked; } }), 'تست شد'), h('label', { class: 'tick' }, h('input', { type: 'checkbox', checked: !!r.has_box, onchange: e => { r.has_box = e.target.checked; } }), 'جعبه دارد')) : null)); }); };
  const add = p => { list.push(Object.assign({ [key]: p.name, serial: '' }, p.id ? { product_id: p.id, warranty_months: p.warranty_months } : {}, key === 'model' ? { category: p.category || 'other' } : { qty: 1 }, priced && p.sell_price != null ? { unit_price: p.sell_price } : {})); touched(); draw(); changed(); };
  draw(); return { el: h('div', {}, box, btn('+ قطعه', () => pickProduct(add), 'big')), get: () => list };
}
/** How many of a service's part, and what the customer pays for one (only for who may set prices; a price left empty is the product's own, by the site). */
function partCost(r, priced) {
  const qty = text('qty', r.qty || 1, { dir: 'ltr', inputmode: 'numeric', oninput: e => { r.qty = nums(e.target.value); } }); if (!priced) return field('تعداد', qty);
  const unit = text('unit_price', r.unit_price == null ? '' : r.unit_price, { dir: 'ltr', inputmode: 'numeric', oninput: e => { r.unit_price = nums(e.target.value); } }), words = moneyInput(unit); return h('div', {}, h('div', { class: 'pair' }, field('تعداد', qty), field('قیمت واحد', unit)), words);
}
/** A list of small cards that grows and shrinks: what the customer handed over, the programs asked for, the money received. draw(row) gives a card's boxes and writes into the row. */
function cardList(rows, draw, addLabel, add, changed) {
  const list = (rows || []).map(r => Object.assign({}, r)), box = h('div', { class: 'cards' });
  const paint = () => { clear(box); list.forEach((r, i) => box.append(h('div', { class: 'card' }, h('div', { class: 'row between' }, h('b', {}, addLabel.replace('+ ', '') + ' ' + (i + 1)), h('button', { type: 'button', class: 'x', 'aria-label': 'برداشتن ' + addLabel.replace('+ ', '') + ' ' + (i + 1), onclick: async () => { if (Object.values(r).some(Boolean) && !await ask('این ردیف برداشته شود؟', 'بردار')) return; list.splice(list.indexOf(r), 1); touched(); paint(); changed && changed(); } }, '×')), draw(r)))); };
  const put = r => { list.push(r); touched(); paint(); }; paint();
  return { el: h('div', {}, box, btn(addLabel, () => add ? add(put, list) : (put({}), box.lastChild.querySelector('input').focus()), 'big')), get: () => list };
}
const into = (r, k, o) => text(k, r[k], Object.assign({ oninput: e => { r[k] = e.target.value; } }, o)), tick = (r, k, label) => h('label', { class: 'tick' }, h('input', { type: 'checkbox', name: k, checked: !!r[k], onchange: e => { r[k] = e.target.checked; } }), label);
const recvEditor = rows => cardList(rows, r => [field('نام قطعه', into(r, 'name')), scanBox(into(r, 'serial', { dir: 'ltr', placeholder: 'سریال', 'aria-label': 'سریال' }), 'سریال'), tick(r, 'has_box', 'جعبه دارد')], '+ مورد تحویلی');
/** The programs the customer asked for: tapped from the shop's own list, any other name typed; and the request in words. */
function softEditor(rec) {
  const note = area('software_note', rec.software_note, { rows: 2, placeholder: 'نسخه، زبان، تنظیمات…' });
  const list = cardList(rec.software, r => [h('b', { dir: 'auto' }, r.name), tick(r, 'done', 'نصب و اجرا شد')], '+ نرم‌افزار', (put, have) => modal('نرم‌افزار', b => {
    const q = h('input', { type: 'search', placeholder: 'نام نرم‌افزار', 'aria-label': 'نام نرم‌افزار' }), box = h('div', { class: 'cards' }), take = name => { if (!have.some(x => x.name === name)) put({ name, done: false }); toast('«' + name + '» اضافه شد.'); q.value = ''; draw(); };
    const draw = () => { const v = q.value.trim(), left = (S.cfg.software || []).filter(n => !have.some(x => x.name === n) && n.toLowerCase().includes(v.toLowerCase())); clear(box).append(...left.map(n => h('button', { type: 'button', class: 'card', dir: 'auto', onclick: () => take(n) }, n)), v && !left.some(n => n.toLowerCase() === v.toLowerCase()) ? btn('افزودن «' + v + '»', () => take(v), 'big') : ''); };
    q.addEventListener('input', draw); draw(); b.append(q, box);
  }, true));
  return { el: h('div', {}, list.el, field('توضیح درخواست', note)), body: () => ({ software: list.get().map(r => ({ name: r.name, done: !!r.done })), software_note: note.value }) };
}
const softLines = r => (r.software || []).length || r.software_note ? area_('نرم‌افزارهای درخواستی', (r.software || []).map(x => line(x.name, x.done ? 'نصب شد' : 'مانده')), r.software_note ? h('p', { class: 'pre' }, r.software_note) : null) : null;
/** A part of a long form that opens with a tap, so the boxes of every day stay together; `n` says what is already in it. */
const fold = (title, n, ...kids) => h('details', { class: 'fold' }, h('summary', {}, title, n ? pill(String(n)) : null), h('div', {}, kids));
/** The receipt SMS goes to the customer, so it is asked first. */
const receiptBtn = (kind, r) => S.cfg.receiptReady && can('sms', 2) ? btn('پیامک رسید', async () => { if (!await ask('پیامک رسید برای مشتری فرستاده شود؟', 'بفرست')) return; try { const x = await POST('staff/sms/receipt', { kind, id: r.id }); toast('پیامک به ' + x.to + ' فرستاده شد.'); } catch (e) { fail(e); } }, 'big') : null;
/** A service's money: the customer pays the parts and the services less the discount; what the shop spent is its own and only lowers its profit. */
function costEditor(j, parts) {
  const box = {}, one = (k, label, hint) => { const e = box[k] = text(k, j[k] || '', { dir: 'ltr', inputmode: 'numeric' }), w = moneyInput(e); return h('div', {}, field(label, e, hint), w); };
  const note = text('paid_note', j.paid_note), total = h('b', { class: 'lat' }), got = h('b', { class: 'lat' }), accounts = v => Object.assign({ '': '— حساب / صندوق —' }, Object.fromEntries((S.cfg.accounts || []).concat(v || []).map(n => [n, n])));
  const pays = cardList(j.pays, r => { const e = into(r, 'amount', { dir: 'ltr', inputmode: 'numeric' }), w = moneyInput(e); return [field('مبلغ (تومان)', e), w, field('حساب', select('account', accounts(r.account), r.account, { onchange: x => { r.account = x.target.value; } })), field('شمارهٔ پیگیری', into(r, 'tx', { dir: 'ltr' })), field('به حساب چه کسی ریخت', into(r, 'holder', { oninput: e => { r.holder = e.target.value; delete r.via_id; } }))]; }, '+ دریافتی', null, () => sum());
  const num = v => +nums(v) || 0, sum = () => { total.textContent = money(Math.max(0, parts().reduce((n, p) => n + (num(p.qty) || 1) * num(p.unit_price), 0) + num(box.labor_price.value) - num(box.discount.value))); got.textContent = money(pays.get().reduce((n, p) => n + num(p.amount), 0)); };
  const el = [one('labor_price', 'هزینهٔ خدمات'), one('discount', 'تخفیف'), h('h3', {}, 'دریافت‌های مشتری'), pays.el, h('div', { class: 'line' }, h('span', {}, 'دریافت‌شده'), got), one('paid', 'هزینه‌های پرداخت‌شدهٔ خودمان', 'مشتری نمی‌بیند؛ از سود خدمات کم می‌شود'), field('توضیح هزینه', note)];
  return { el, sum, total: h('div', { class: 'line' }, h('span', {}, 'هزینهٔ نهایی (از مشتری)'), total), body: () => ({ labor_price: nums(box.labor_price.value), discount: nums(box.discount.value), paid: nums(box.paid.value), paid_note: note.value, pays: pays.get().map(p => Object.assign({}, p, { amount: nums(p.amount) })) }) };
}
function pickProduct(done, byName, unknown) {
  modal('افزودن قطعه', (b, close) => {
    const pick = p => { close(); done(p); }, l = listView('staff/products', { per: 10 }, p => h('button', { type: 'button', class: 'card', onclick: () => pick(p) }, h('b', { dir: 'auto' }, p.name), h('small', { class: 'muted' }, ' موجودی ', lat(p.stock))), 'نام یا پارت‌نامبر کالا');
    b.append(btn('اسکن بارکد کالا', async () => { const c = (await bridge.scan('بارکد کالا')).trim(); if (!c) return; try { const p = await productByCode(c); if (p) pick(p); else if (unknown) { close(); unknown(c); } else toast('کالایی با این بارکد ثبت نشده است.', 'err'); } catch (e) { fail(e); } }, 'primary big'),
      h('div', {}, l.el), btn(byName || 'افزودن همین نام، بدون کالای انبار', () => { const n = b.querySelector('input[type=search]').value.trim(); if (n) pick({ name: n }); else toast('نام قطعه را بنویسید.', 'err'); }, 'big'));
  }, true);
}

/** The buttons of a record's status: a tap asks, then moves it. */
function statusBox(kind, r, map, allowed) {
  const s = select('status', map, r.status, { disabled: !allowed, 'aria-label': 'وضعیت' });
  s.addEventListener('change', async () => { const v = s.value; if (!await ask('وضعیت «' + map[v] + '» شود؟', 'تغییر بده')) { s.value = r.status; return; } try { await POST('staff/' + kind + 's/status', { id: r.id, status: v, updated: r.updated }); toast('وضعیت عوض شد.'); route(); } catch (e) { s.value = r.status; fail(e); if (e.status === 409) route(); } });
  return field('وضعیت', s);
}
const custLine = r => r.customer_id ? h('div', { class: 'row between' }, can('customers') ? h('a', { href: '#/customer/' + r.customer_id }, r.customer_name) : h('b', {}, r.customer_name), r.customer_mobile ? h('a', { class: 'btn sm', href: 'tel:' + r.customer_mobile }, 'تماس ', lat(r.customer_mobile)) : null) : null;
/** Somebody else saved the record first. `merge(more)` sends the same save as a late one, which the site puts together with theirs, field by field; with no merge only the new version can be opened. */
const conflict = async (e, d, merge) => {
  if (e.status !== 409 || !e.data || !e.data.current) throw e;
  if (merge) { if (await ask(e.message + ' نوشته‌های شما با تغییر او یکی شود؟', 'یکی کن')) return merge({ offline_at: new Date().toISOString().replace(/\.\d+/, '') }); return; }
  toast(e.message, 'err'); if (await ask('نسخهٔ تازه باز شود؟ آنچه نوشته‌اید از بین می‌رود.', 'باز کن')) { d.done(); route(); }
};

const askPart = (kind, r) => btn('درخواست قطعه برای این پرونده', () => shortageAsk(new URLSearchParams({ kind, ref: r.number || '', cid: r.customer_id || '' })), 'big');

/* ---------- what is waiting ---------- */

const HOME = 'staff/counts?home=1';
/** The first page's one question; a site with the old plugin answers it with the counts alone, so the tasks are asked as before. */
const homeData = async again => { const c = await soon(HOME, again); return c.home ? c : Object.assign({}, c, { home: { tasks: (await soon('staff/tasks?box=mine&per=5', again)).items, news: [], followups: [], settled: [] } }); };
/** What was seen already, per person, kept on the phone: only numbers, nothing of a record. */
const seenKey = () => 'seen|' + bridge.session().server + '|' + S.me.id;
const seen = () => Object.assign({ log: 0, ids: [] }, JSON.parse(bridge.drafts()[seenKey()] || '{}'));
const lastNews = h => h && h.news.length ? h.news[0].id : 0;
const homeIds = h => h ? h.followups.map(f => 'f' + f.id).concat(h.settled.map(b => 's' + b.id)) : [];
/** The yellow dot beside a tab's name: something there that this person has not opened yet. */
function dots(look) {
  if (!S.me) return; const c = SEEN.get(HOME), d = c && JSON.parse(c.text).home, s = seen(); if (!d) return;
  if (look === '' || look === 'tasks') { if (look) s.log = lastNews(d); else s.ids = homeIds(d); bridge.draft(seenKey(), JSON.stringify(s)); }
  const on = { '#/': homeIds(d).some(x => !s.ids.includes(x)), '#/tasks': lastNews(d) > s.log };
  $('#tabs').querySelectorAll('a').forEach(a => { const to = a.getAttribute('href'), old = $('.dot', a); if (old) old.remove(); if (on[to]) $('span', a).append(h('em', { class: 'dot', role: 'img', 'aria-label': 'پیام تازه' })); });
}

/* ---------- pages ---------- */
async function viewHome(p) {
  const q = h('input', { type: 'search', placeholder: 'نام، موبایل، شماره یا یک فرمان…', value: p.get('q') || '', autocomplete: 'off', enterkeyhint: 'search' }), out = h('div'), rest = h('div'), work = h('div', { class: 'live' }), live = h('div', { class: 'live' }, waiting()); let turn = 0;
  const find = debounce(async () => {
    const v = digits(q.value).trim(), mine = ++turn; rest.hidden = v.length >= 2; if (v.length < 2) return clear(out);
    try {
      const c = voiceCommand(v), w = c.q && (!c.place || c.place.find !== undefined && mayGo(c.place.area)) ? lookups(c)[0] : null, l = w ? await nearest({ place: w.place, qs: [w.cat ? partIn(c.q).q : c.q], cat: w.cat }, 2) : []; if (mine !== turn) return; clear(out);
      const g = [['customer', 'مشتری‌ها'], ['build', 'سیستم‌ها'], ['job', 'سرویس‌ها'], ['product', 'کالاها'], ['', 'نزدیک‌ترین‌ها']].map(([k, t]) => [t, l.filter(o => k ? o.kind === k : !['customer', 'build', 'job', 'product'].includes(o.kind))]).filter(x => x[1].length); out.append(...g.map(([t, x]) => h('div', {}, h('h3', {}, t), h('div', { class: 'cards' }, x.map(o => nearCard(o))))));
      if (!g.length) out.append(h('p', { class: 'muted empty' }, c.place && !c.q ? 'برای باز شدن، Enter را بزنید.' : 'چیزی پیدا نشد؛ با Enter جستجوی بیشتری می‌شود.'));
    } catch (e) { fail(e); }
  }, 600); q.addEventListener('input', find); q.addEventListener('keydown', e => { if (e.key === 'Enter' && q.value.trim()) { q.blur(); obey([q.value]).catch(fail); } }); if (q.value) find();
  const tiles = (counts, kind, title, map) => counts[kind] ? h('div', {}, h('h3', {}, title), h('div', { class: 'tiles' }, Object.entries(map).filter(([k]) => k !== 'cancelled' && k !== 'delivered').map(([k, t]) => h('a', { class: 'tile', href: `#/${kind}?status=${k}` }, lat(counts[kind][k] || 0), h('span', {}, t))))) : null;
  const kept = drafts().filter(d => d.at.startsWith('#/'));
  rest.append(h('div', { class: 'row grow' }, can('jobs', 2) ? h('a', { class: 'btn primary', href: '#/job/new' }, 'پذیرش سرویس') : null, can('customers', 2) ? h('a', { class: 'btn', href: '#/customer/new' }, 'مشتری تازه') : null, can('builds', 2) ? h('a', { class: 'btn', href: '#/build/new' }, 'سیستم نو') : null, can('stock', 2) ? h('a', { class: 'btn', href: '#/purchase/new' }, 'فاکتور خرید') : null, h('a', { class: 'btn', href: '#/shortages' }, 'درخواست قطعه‌ها'), can('ships') ? h('a', { class: 'btn', href: '#/ships' }, 'گارانتی') : null),
    work);
  if (kept.length) rest.append(h('div', {}, h('h3', {}, 'فرم‌های ذخیره‌نشده'), h('div', { class: 'cards' }, kept.map(d => { const x = d.data, el = h('div', { class: 'keptrow' }, card(d.at, d.title, x.customer_name || x.c_name || x.c_mobile || x.part_name || x.name || x.vendor_name || (d.title.includes(x.invoice_no) ? '' : x.invoice_no) || '', new Date(d.time).toLocaleString('fa-IR', { dateStyle: 'short', timeStyle: 'short' })), h('button', { type: 'button', class: 'x', 'aria-label': 'پاک کردن ' + d.title, onclick: async () => { if (await ask('نوشته‌های ذخیره‌نشدهٔ «' + d.title + '» پاک شود؟', 'پاک کن')) { bridge.draft(d.key, ''); route(); } } }, '×')); return el; }))));
  rest.append(
    live,
    h('div', { class: 'row between foot' }, h('span', { class: 'muted' }, S.me.name), btn('خروج', async () => { const left = drafts(); if (await ask('از حساب خارج می‌شوید؟' + (left.length ? ' ' + left.length + ' فرم ذخیره‌نشده از این گوشی پاک می‌شود.' : ''), 'خروج')) { left.forEach(d => bridge.draft(d.key, '')); await bridge.logout(); S.me = null; login(); } }, 'sm')));
  const at = routing, fill = async () => {
    try {
      const counts = await homeData(fill), d = counts.home;
      const box = (title, cards) => cards.length ? h('div', {}, h('h3', {}, title), h('div', { class: 'cards' }, cards)) : null;
      clear(work).append(...[box('تسویه‌شده، هماهنگی تحویل', d.settled.map(b => settledCard(b, fill))),
        box('نوبت من', d.tasks.map(taskCard)),
        box('پیام‌ها', d.news.map(n => card('#/task/' + n.task_id, n.title, [n.who, n.actionText].filter(Boolean).join(': '), [n.note, n.at_j].filter(Boolean).join(' · ')))),
        box('پیگیری مشتری', d.followups.map(f => card(`#/${f.kind}/${f.record}`, f.customer_name || f.number, [f.reasonText, f.resultText].filter(Boolean).join(' · '), [f.number, f.note, f.next_at_j].filter(Boolean).join(' · '))))].filter(Boolean));
      clear(live).append(...[tiles(counts, 'jobs', 'سرویس‌ها', S.cfg.jobStatuses), tiles(counts, 'builds', 'سیستم‌های نو', S.cfg.buildStatuses)].filter(Boolean));
      if (at === routing) dots('');
    } catch (e) { clear(live).append(area_('', h('p', {}, e.message), btn('دوباره', () => { clear(live).append(waiting()); fill(); }, 'big'))); }
  };
  fill(); return h('div', {}, h('div', { class: 'brand' }, h('h1', { class: 'logo', role: 'img', 'aria-label': 'مازستا' }), micBtn()), q, out, rest);
}

/** A computer paid for and not handed over: call, and say the time is agreed so it leaves the list. */
function settledCard(b, again) {
  const op = newOp(), agreed = btn('هماهنگ شد', async () => { if (!await ask('وقت تحویل با ' + (b.customer_name || 'مشتری') + ' هماهنگ شده است؟', 'بله، ثبت کن')) return; agreed.disabled = true; try { await POST('staff/calls', { kind: 'build', ref: b.id, reason: 'ready', result: 'pickup' }, op); toast('ثبت شد.'); again(); } catch (e) { agreed.disabled = false; fail(e); } }, 'sm');
  return h('div', { class: 'card' }, h('a', { href: '#/build/' + b.id }, h('b', { dir: 'auto' }, [b.customer_name, b.number].filter(Boolean).join(' · ')), h('div', { class: 'muted', dir: 'auto' }, b.title), pill(b.statusText, b.status)), h('div', { class: 'row grow' }, b.customer_mobile ? h('a', { class: 'btn sm', href: 'tel:' + b.customer_mobile }, 'تماس ', lat(b.customer_mobile)) : null, agreed));
}

const viewCustomers = q => h('div', {}, head('مشتری‌ها'), listView('staff/customers', { q: q.get('q') || '' }, custCard, 'نام، موبایل یا تلفن').el, can('customers', 2) ? h('a', { class: 'btn primary big', href: '#/customer/new' }, '+ مشتری تازه') : null);
async function viewCustomer(id, q) {
  if (id === 'new' || q.get('edit')) return customerForm(id);
  const r = await soon('staff/customers/' + id), c = r.customer;
  return h('div', {}, head(c.name || 'بی‌نام'), area_('', h('div', { class: 'row grow' }, (c.mobiles || []).map(m => h('a', { class: 'btn', href: 'tel:' + m }, 'تماس ', lat(m)))), line('تلفن', c.phone), line('گروه', c.groupText), line('ایمیل', c.email), line('نشانی', c.address), line('یادداشت', c.notes),
    can('customers', 2) ? h('a', { class: 'btn big', href: `#/customer/${id}?edit=1` }, 'ویرایش') : null), can('jobs', 2) ? h('a', { class: 'btn primary big', href: '#/job/new?cid=' + id }, 'پذیرش سرویس برای این مشتری') : null,
    r.jobs.length ? h('div', {}, h('h3', {}, 'سرویس‌ها'), h('div', { class: 'cards' }, r.jobs.map(jobCard))) : null, r.builds.length ? h('div', {}, h('h3', {}, 'سیستم‌ها'), h('div', { class: 'cards' }, r.builds.map(buildCard))) : null);
}
async function customerForm(id) {
  const isNew = id === 'new', d = draftOf(isNew ? { group: 'customer', mobiles: [] } : (await recent('staff/customers/' + id)).customer), c = d.rec;
  const f = { name: text('name', c.name, { required: true }), mobile: text('mobile', c.mobiles[0] || c.mobile, { dir: 'ltr', inputmode: 'tel', required: true }), mobile2: text('mobile2', c.mobiles[1] || '', { dir: 'ltr', inputmode: 'tel' }), phone: text('phone', c.phone, { dir: 'ltr', inputmode: 'tel' }), group: select('group', S.cfg.groups, c.group), address: area('address', c.address), notes: area('notes', c.notes) };
  // the site takes the whole record: what this page has no box for goes back as it came
  const body = () => { const b = Object.assign({}, isNew ? {} : { id: c.id, updated: c.updated, national_id: c.national_id, email: c.email }, { name: f.name.value.trim(), mobiles: [f.mobile.value, f.mobile2.value].map(x => digits(x).trim()).concat(c.mobiles.slice(2)).filter(Boolean), phone: digits(f.phone.value), group: f.group.value, address: f.address.value, notes: f.notes.value }); b.mobile = b.mobiles[0]; return b; };
  const send = async more => { try { const r = await d.save('staff/customers', Object.assign(body(), more), isNew); d.done(); toast('ذخیره شد.'); leave('#/customer/' + r.id); } catch (e) { await conflict(e, d, send); } };
  const form = h('form', { class: 'panel', onsubmit: saving(() => form, () => send()) }, field('نام', f.name), field('موبایل', f.mobile), field('موبایل دوم', f.mobile2), field('تلفن ثابت', f.phone), field('گروه', f.group), field('نشانی', f.address), field('یادداشت', f.notes), saveBtn());
  return h('div', {}, head(isNew ? 'مشتری تازه' : 'ویرایش مشتری'), d.watch(form, isNew ? 'مشتری تازه' : 'ویرایش مشتری', body));
}

function viewList(kind, title, map, draw, q) {
  const status = q.get('status') || '', l = listView('staff/' + kind, { q: q.get('q') || '', status }, draw, 'نام مشتری، شماره یا دستگاه');
  return h('div', {}, head(title), chips(Object.assign({ '': 'همه' }, map), status, k => l.set({ status: k })), l.el, can(kind, 2) ? h('a', { class: 'btn primary big', href: `#/${kind.slice(0, -1)}/new` }, kind === 'jobs' ? '+ پذیرش سرویس' : '+ سیستم نو') : null);
}

async function viewJob(id, q) {
  if (id === 'new' || q.get('edit')) return jobForm(id, q);
  const work = tasksOf('job', id), j = await soon('staff/jobs/' + id), w = can('jobs', 2), lists = (S.cfg.checklists || {}).recv || {}, got = (j.checks.recv || []).map(k => (lists[j.device_type] || {})[k] || k);
  return h('div', {}, head('سرویس ', lat(j.number)), area_('', statusBox('job', j, S.cfg.jobStatuses, w), custLine(j), line('دستگاه', [j.deviceText, j.device].filter(Boolean).join(' · ')), line('سریال', j.device_serial), line('پذیرش', j.received_at_j), line('موعد تحویل', j.due_at_j),
    line('از مازستا', j.is_mazesta ? 'بله' : ''), line('گارانتی', j.has_warranty ? 'دارد' : ''), line('شمارهٔ فاکتور', j.invoice_no)), area_('ایراد اعلام‌شده', h('p', { class: 'pre' }, j.complaint || '—')), j.work_done ? area_('کار انجام‌شده', h('p', { class: 'pre' }, j.work_done)) : null,
    got.length || j.checks.note || j.recv.length ? area_('لوازم دریافتی', got.length ? h('p', {}, got.join('، ')) : null, j.recv.map(p => line(p.name + (p.has_box ? ' (با جعبه)' : ''), p.serial || '—')), j.checks.note ? h('p', { class: 'pre' }, j.checks.note) : null) : null, j.parts.length ? area_('قطعه‌ها', j.parts.map(p => line(p.name + (p.qty > 1 ? ' × ' + p.qty : ''), p.serial || '—'))) : null, softLines(j), jobMoney(j), (j.media || []).length ? area_('عکس و فیلم', h('div', { class: 'row' }, j.media.map((u, i) => h('a', { class: 'btn sm', href: u, target: '_blank', rel: 'noopener' }, 'لینک ' + (i + 1))))) : null, j.notes ? area_('یادداشت', h('p', { class: 'pre' }, j.notes)) : null,
    w ? h('a', { class: 'btn primary big', href: `#/job/${id}?edit=1` }, 'ویرایش و ثبت کار') : null, receiptBtn('job', j), askPart('job', j), await work);
}
const jobMoney = j => { if (!can('payments')) return null; const m = v => v ? money(v) : '', parts = j.parts.reduce((n, p) => n + p.qty * p.unit_price, 0), got = j.pays.reduce((n, p) => n + p.amount, 0), total = Math.max(0, parts + j.labor_price - j.discount);
  return total || got || j.paid ? area_('هزینه‌ها', line('قطعات', m(parts)), line('خدمات', m(j.labor_price)), line('تخفیف', m(j.discount)), line('هزینهٔ نهایی', money(total)), line('دریافت‌شده', m(got)), line(got > total ? 'اضافه‌دریافت' : 'مانده', m(Math.abs(total - got))), line('خرج خودمان', m(j.paid))) : null; };
async function jobForm(id, q) {
  const isNew = id === 'new', d = draftOf(isNew ? { device_type: 'system', device_serial: q.get('serial') || '', parts: [], received_at: today() } : await recent('staff/jobs/' + id)), j = d.rec;
  const who = await custOf(j, q);
  const f = { type: select('device_type', S.cfg.deviceTypes, j.device_type || 'system'), device: text('device', j.device, { placeholder: 'مثلاً ASUS TUF F15' }), serial: text('device_serial', j.device_serial, { dir: 'ltr' }), complaint: area('complaint', j.complaint, { rows: 3, required: isNew }), work: area('work_done', j.work_done, { rows: 3 }), due: h('input', { type: 'date', value: j.due_at || '' }),
    notes: area('notes', j.notes, { rows: 2 }), maz: check('is_mazesta', j.is_mazesta, 'از مازستا خریده شده'), war: check('has_warranty', j.has_warranty, 'گارانتی دارد') }, t = ticks(j, f.type, isNew ? [['recv', 'لوازم دریافتی']] : [['recv', 'لوازم دریافتی'], ['check', 'بررسی پیش از تحویل']]), priced = can('payments', 2), recv = recvEditor(j.recv), soft = softEditor(j), cost = isNew || !priced ? null : costEditor(j, () => parts.get()), parts = isNew ? null : partsEditor(j.parts, 'name', { money: priced, changed: () => cost && cost.sum() });
  Object.assign(f, { status: isNew ? null : select('status', S.cfg.jobStatuses, j.status), recv: h('input', { type: 'date', value: j.received_at || today() }), inv: text('invoice_no', j.invoice_no, { dir: 'ltr' }), media: area('media', (j.media || []).join('\n'), { dir: 'ltr', rows: 2, placeholder: 'https://t.me/…' }) });
  // a computer is known by its service number; only a laptop or a part needs its model and serial
  const dev = h('div', {}, field('مدل دستگاه', f.device), field('سریال دستگاه', scanBox(f.serial, 'سریال دستگاه'))), devShow = () => { dev.hidden = f.type.value === 'system' && !f.device.value && !f.serial.value; }; f.type.addEventListener('change', devShow); devShow();
  const body = () => Object.assign(isNew ? {} : { id: j.id, updated: j.updated, status: f.status.value, work_done: f.work.value, parts: parts.get() }, who.body(), soft.body(), cost ? cost.body() : {}, { received_at: f.recv.value, invoice_no: digits(f.inv.value).trim(), media: f.media.value.split(/\s+/).filter(Boolean), recv: recv.get(), device_type: f.type.value, device: f.device.value.trim(), device_serial: digits(f.serial.value).trim(), complaint: f.complaint.value, due_at: f.due.value, notes: f.notes.value, is_mazesta: $('input', f.maz).checked, has_warranty: $('input', f.war).checked, checks: t.body() });
  const send = async more => { try { const r = await d.save('staff/jobs', Object.assign(body(), more), isNew); d.done(); toast(isNew ? 'ثبت شد: ' + r.service_no : 'ذخیره شد.'); leave('#/job/' + r.id); } catch (e) { await conflict(e, d, send); } };
  const form = h('form', { class: 'panel', onsubmit: saving(() => form, async () => {
    const bad = who.error(); if (bad) throw new Error(bad);
    // the site leaves out a row without its name or amount: said here, so nothing typed is lost quietly
    if (recv.get().some(r => !(r.name || '').trim() && (r.serial || r.has_box))) throw new Error('نام قطعهٔ تحویلی را بنویسید.');
    if (cost && cost.body().pays.some(p => !+p.amount && (p.account || p.tx || p.holder))) throw new Error('مبلغ دریافتی را بنویسید.');
    await send();
  }) }, who.el, isNew ? field('نوع دستگاه', f.type) : h('div', { class: 'pair even' }, field('وضعیت', f.status), field('نوع دستگاه', f.type)), dev, field('ایراد از زبان مشتری', f.complaint), isNew ? null : field('کار انجام‌شده', f.work), t.el, h('div', { class: 'checks' }, f.maz, f.war), h('div', { class: 'pair even' }, field('تاریخ پذیرش', f.recv), field('موعد تحویل', f.due)), parts ? h('div', {}, h('h3', {}, 'قطعه‌های اضافه‌شده'), parts.el) : null, cost ? cost.total : null, cost ? fold('هزینه‌ها و دریافتی‌ها', j.pays.length, cost.el) : null,
    fold('قطعه‌هایی که مشتری تحویل داده', (j.recv || []).length, recv.el), fold('نرم‌افزارهای درخواستی', (j.software || []).length, soft.el), fold('شمارهٔ فاکتور و لینک عکس‌ها', (j.media || []).length, field('شمارهٔ فاکتور', f.inv), field('لینک عکس و فیلم (هر خط یکی)', f.media)), field('یادداشت داخلی', f.notes), saveBtn(isNew ? 'ثبت پذیرش' : 'ذخیره'));
  if (cost) { form.addEventListener('input', cost.sum); cost.sum(); }
  return h('div', {}, head(isNew ? 'پذیرش سرویس' : ['سرویس ', lat(j.number)]), d.watch(form, isNew ? 'پذیرش سرویس' : 'سرویس ' + j.number, () => Object.assign(body(), who.state())));
}

async function viewBuild(id, q) {
  if (id === 'new' || q.get('edit')) return buildForm(id, q);
  const work = tasksOf('build', id), b = await soon('staff/builds/' + id), w = can('builds', 2);
  return h('div', {}, head('سیستم ', lat(b.number || '#' + b.id)), area_('', statusBox('build', b, S.cfg.buildStatuses, w || can('tests', 2)), custLine(b), line('تاریخ فروش', b.sold_at_j), line('شمارهٔ سرویس', b.service_no), line('گزارش تست', b.report_id ? 'دارد' : 'ندارد')),
    area_('قطعه‌ها', b.parts.length ? b.parts.map(p => h('div', { class: 'part' }, h('small', { class: 'muted' }, S.cfg.categories[p.category] || ''), h('b', { dir: 'auto' }, p.model), h('span', { class: p.serial ? 'lat' : 'muted' }, p.serial || 'بدون سریال'), p.qc ? pill('تست شد', 'done') : null)) : h('p', { class: 'muted' }, 'قطعه‌ای ثبت نشده است.')), softLines(b), b.notes ? area_('یادداشت', h('p', { class: 'pre' }, b.notes)) : null,
    w ? h('a', { class: 'btn primary big', href: `#/build/${id}?edit=1` }, 'ویرایش و ثبت سریال‌ها') : null, receiptBtn('build', b), askPart('build', b), await work);
}
async function buildForm(id, q) {
  const isNew = id === 'new', d = draftOf(isNew ? { device_type: 'system', parts: [], sold_at: today() } : await recent('staff/builds/' + id)), b = d.rec;
  const who = await custOf(b, q);
  const f = { inv: text('invoice_no', b.invoice_no, { dir: 'ltr', inputmode: 'numeric', required: isNew }), sold: h('input', { type: 'date', value: b.sold_at || '' }), type: select('device_type', S.cfg.deviceTypes, b.device_type || 'system'), notes: area('notes', b.notes, { rows: 2 }) }, parts = partsEditor(b.parts, 'model'), t = ticks(b, f.type, [['check', 'چک کلی']]), soft = softEditor(b);
  const body = () => Object.assign(isNew ? {} : { id: b.id, updated: b.updated }, who.body(), { invoice_no: digits(f.inv.value).trim(), sold_at: f.sold.value, device_type: f.type.value, notes: f.notes.value, parts: parts.get(), checks: t.body() }, soft.body());
  const send = async more => {
    try { const r = await d.save('staff/builds', Object.assign(body(), more), isNew); d.done(); toast('ذخیره شد.'); (r.warnings || []).forEach(x => toast(x, 'err')); leave('#/build/' + r.id); }
    catch (e) { if (e.status === 409 && e.data && e.data.duplicate) { if (await ask(e.message + ' با همین شماره ثبت شود؟', 'ثبت کن')) return send(Object.assign({}, more, { force: true })); return; } await conflict(e, d, x => send(Object.assign({}, more, x))); }
  };
  const form = h('form', { class: 'panel', onsubmit: saving(() => form, async () => { const bad = who.error(); if (bad) throw new Error(bad); await send(); }) }, who.el, field('شمارهٔ فاکتور', f.inv), field('تاریخ فروش', f.sold), field('نوع دستگاه', f.type), h('h3', {}, 'قطعه‌ها'), parts.el, t.el, fold('نرم‌افزارهای درخواستی', (b.software || []).length, soft.el), field('یادداشت', f.notes), saveBtn());
  return h('div', {}, head(isNew ? 'سیستم نو' : ['سیستم ', lat(b.number || '#' + b.id)]), d.watch(form, isNew ? 'سیستم نو' : 'سیستم ' + (b.number || '#' + b.id), () => Object.assign(body(), who.state())));
}

function viewProducts(q) { return h('div', {}, head('کالاها', S.cfg.categories[q.get('category')] ? ' · ' + S.cfg.categories[q.get('category')] : ''), can('stock') ? h('a', { class: 'btn big', href: '#/purchases' }, 'فاکتورهای خرید') : null, listView('staff/products', { q: q.get('q') || '', category: q.get('category') }, productCard, 'نام، برند یا بارکد').el, can('stock', 2) ? h('a', { class: 'btn primary big', href: '#/product/new' }, '+ کالای تازه') : null); }
async function viewProduct(id, q) {
  if (id === 'new' || q.get('edit')) return productForm(id, q);
  const r = await soon('staff/products/' + id), p = r.product;
  return h('div', {}, head(p.name), area_('', line('موجودی', p.stock), line('دسته', p.categoryText), line('برند', p.brand), line('بارکد / پارت‌نامبر', p.sku), p.sell_price != null ? line('قیمت فروش', money(p.sell_price)) : null, line('گارانتی', p.warranty_months ? p.warranty_months + ' ماه' : ''), line('یادداشت', p.notes), can('stock', 2) ? h('a', { class: 'btn big', href: `#/product/${id}?edit=1` }, 'ویرایش') : null), can('stock', 2) ? h('a', { class: 'btn primary big', href: '#/purchase/new?pid=' + id }, 'ثبت خرید این کالا') : null,
    btn('درخواست این کالا', () => shortageAsk(new URLSearchParams({ name: p.name })), 'big'));
}
async function productForm(id, q) {
  const isNew = id === 'new', d = draftOf(isNew ? { category: 'other', sku: q.get('sku') || '' } : (await recent('staff/products/' + id)).product), p = d.rec, pay = can('payments', 2);
  const price = text('sell_price', p.sell_price == null ? '' : p.sell_price, { dir: 'ltr', inputmode: 'numeric' }), words = moneyInput(price);
  const f = { name: text('name', p.name, { required: true, dir: 'auto' }), sku: text('sku', p.sku, { dir: 'ltr' }), category: select('category', S.cfg.categories, p.category), brand: text('brand', p.brand, { dir: 'auto' }), war: text('warranty_months', p.warranty_months == null ? '' : p.warranty_months, { dir: 'ltr', inputmode: 'numeric' }), notes: area('notes', p.notes, { rows: 2 }) };
  const body = () => Object.assign(isNew ? {} : { id: p.id, updated: p.updated }, { name: f.name.value.trim(), sku: f.sku.value.trim(), category: f.category.value, brand: f.brand.value.trim(), warranty_months: digits(f.war.value), notes: f.notes.value }, pay ? { sell_price: digits(price.value).replace(/\D/g, '') } : {});
  const send = async more => { try { const r = await d.save('staff/products', Object.assign(body(), more), isNew); d.done(); toast('ذخیره شد.'); leave('#/product/' + r.id); } catch (e) { await conflict(e, d, send); } };
  const form = h('form', { class: 'panel', onsubmit: saving(() => form, () => send()) }, field('نام کالا', f.name), field('بارکد / پارت‌نامبر', scanBox(f.sku, 'بارکد کالا')), field('دسته', f.category), field('برند', f.brand), pay ? h('div', {}, field('قیمت فروش (تومان)', price), words) : null, field('گارانتی (ماه)', f.war), field('یادداشت', f.notes), saveBtn());
  return h('div', {}, head(isNew ? 'کالای تازه' : 'ویرایش کالا'), d.watch(form, isNew ? 'کالای تازه' : 'ویرایش کالا', body));
}

const taskCard = t => card('#/task/' + t.id, t.title, (t.steps[t.step] || {}).title, [t.customer_name, t.due_at_j ? 'تا ' + t.due_at_j : ''].filter(Boolean).join(' · '), pill(t.statusText, t.status));
async function tasksOf(kind, id) { const r = await soon('staff/tasks' + qs({ ref_kind: kind, ref_id: id })); return r.items.length ? h('div', {}, h('h3', {}, 'کارهای این پرونده'), h('div', { class: 'cards' }, r.items.map(taskCard))) : null; }
function viewTasks(q) { const box = q.get('box') || 'mine', l = listView('staff/tasks', { q: q.get('q') || '', box }, taskCard, 'جستجو در کارها'); return h('div', {}, head('کارها'), chips({ mine: 'نوبت من', review: 'منتظر تأیید من', sent: 'فرستاده‌ام', all: 'همهٔ باز', done: 'تمام‌شده' }, box, k => l.set({ box: k })), l.el); }
async function viewTask(id) {
  const t = await soon('staff/tasks/' + id), step = t.steps[t.step] || {};
  const act = (action, title, need) => modal(title, (b, close) => {
    const d = draftOf({ note: '', progress: t.progress }, ['task', t.id, action, t.step].join(':')), note = area('note', d.rec.note, { rows: 3 }), pr = action === 'progress' ? h('input', { type: 'range', min: 0, max: 100, step: 5, value: d.rec.progress, 'aria-label': 'درصد پیشرفت', oninput: () => { out.textContent = pr.value + '٪'; } }) : null, out = lat(d.rec.progress + '٪'), op = d.op;
    const form = h('form', { onsubmit: saving(() => form, async () => { if (need && !note.value.trim()) throw new Error('توضیح را بنویسید.'); try { await POST('staff/tasks/act', Object.assign({ task: t.id, action, step: t.step, note: note.value.trim() }, pr ? { progress: +pr.value } : {}), op); d.done(); close(); toast('ثبت شد.'); route(); } catch (e) { if (e.status === 409) { close(); route(); } throw e; } }) }, pr ? h('div', { class: 'row' }, pr, out) : null, field(need ? 'توضیح' : 'توضیح (اختیاری)', note), saveBtn('ثبت')); b.append(d.watch(form, title, () => Object.assign({ note: note.value }, pr ? { progress: +pr.value } : {})));
  });
  return h('div', {}, head(t.title), area_('', h('div', { class: 'row between' }, pill(t.statusText, t.status), lat(t.percent + '٪')), line('مرحله', step.title), step.hint ? h('p', { class: 'pre' }, step.hint) : null, t.body ? h('p', { class: 'pre' }, t.body) : null, line('از', t.who), line('موعد', t.due_at_j), t.ref_label ? h('a', { href: `#/${t.ref_kind}/${t.ref_id}` }, t.ref_label) : null),
    t.can_act ? h('div', { class: 'row grow' }, btn('انجام شد', () => act('done', 'مرحله انجام شد'), 'primary'), btn('پیشرفت', () => act('progress', 'پیشرفت کار')), btn('انجام نشد', () => act('fail', 'چرا انجام نشد؟', true)), t.step > 0 ? btn('برگردان', () => act('back', 'برگشت به مرحلهٔ قبل', true)) : null) : null,
    t.status === 'review' && t.boss ? h('div', { class: 'row grow' }, btn('تأیید', () => act('confirm', 'تأیید کار'), 'primary'), btn('تأیید نمی‌کنم', () => act('reject', 'چرا تأیید نشد؟', true))) : null, btn('+ یادداشت', () => act('note', 'یادداشت', true), 'big'),
    area_('آنچه گذشت', [...t.log].reverse().map(l => h('div', { class: 'part' }, h('small', { class: 'muted' }, lat(l.at_j), ' ', l.who), h('b', {}, l.actionText), l.note ? h('span', { class: 'pre' }, l.note) : null))));
}

function login(why) {
  saves++; SEEN.clear(); bridge.draft('start', '');
  $('#tabs').hidden = true; const s = bridge.session(), user = text('user', '', { dir: 'ltr', autocomplete: 'username', autocapitalize: 'none', required: true }), pass = h('input', { type: 'password', name: 'pass', dir: 'ltr', autocomplete: 'current-password', required: true }), server = text('server', s.server, { dir: 'ltr', inputmode: 'url' });
  const form = h('form', { class: 'panel login', onsubmit: saving(() => form, async () => {
    if (server.value.trim() !== s.server && !bridge.setServer(server.value.trim())) throw new Error('نشانی سایت باید با https:// شروع شود.');
    const r = await bridge.login(user.value.trim(), pass.value); if (r.status !== 200) throw new Error((r.data && (r.data.error || r.data.message)) || 'به سایت وصل نشد؛ اینترنت گوشی را ببینید.'); pass.value = ''; await start();
  }) }, h('div', { class: 'brand' }, h('h1', { class: 'logo', role: 'img', 'aria-label': 'مازستا' })), why ? h('p', { class: 'err' }, why) : null, field('نام کاربری', user), field('رمز', pass), h('details', {}, h('summary', {}, 'نشانی سایت'), server), saveBtn('ورود'));
  clear($('#view')).append(form);
}

/* ---------- the way around ---------- */
const TABS = [['#/', 'خانه', () => true, 'M4 11l8-7 8 7v9h-5v-6H9v6H4z'], ['#/customers', 'مشتری‌ها', () => can('customers'), 'M12 12a4 4 0 100-8 4 4 0 000 8zm-8 8c0-4 4-6 8-6s8 2 8 6z'], ['scan', 'اسکن', () => true, 'M4 8V4h4M16 4h4v4M20 16v4h-4M8 20H4v-4M7 9v6M10 9v6M13 9v6M17 9v6'], ['#/products', 'کالاها', seesStock, 'M4 8l8-4 8 4v8l-8 4-8-4zM4 8l8 4 8-4M12 12v8'], ['#/tasks', 'کارها', () => true, 'M5 12l4 4L19 6']];
function tabs(at) {
  const nav = clear($('#tabs')); nav.hidden = false;
  TABS.filter(t => t[2]()).forEach(([to, label, , d]) => { const icon = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${d}"/></svg>`, on = to === '#/' ? at === '' : to.slice(2) === at; nav.append(to === 'scan' ? h('button', { type: 'button', class: 'scan', onclick: scanOpen }, h('i', { html: icon }), label) : h('a', { href: to, onclick: e => { if ((location.hash || '#/') === to) { e.preventDefault(); asked = routing + 1; route(); } }, class: on ? 'on' : '', 'aria-current': on ? 'page' : null }, h('i', { html: icon }), h('span', {}, label))); });
}
/** After a save: the form's page is replaced, so "back" does not open the form again. */
const leave = to => { location.replace(to); if (location.hash === to) return; };
/** The phone's back button: closes a dialog, else goes a page back. False on the first page (the app closes). */
window.phoneBack = () => { const d = [...document.querySelectorAll('.backdrop')].pop(); if (d) { d.querySelector('.x').click(); return true; } if (!S.me || ['', '#/'].includes(location.hash)) return false; history.back(); return true; };

let routing = 0, shown = null;
const waiting = () => h('div', { class: 'wait', role: 'status', 'aria-label': 'در حال گرفتن از سایت' }, h('i'), h('i'), h('i'));
/** A newer answer came for the page on screen: drawn where it was scrolled to, but never under an open dialog or a box being filled. */
function redraw() { const at = routing, e = document.activeElement; if (document.querySelector('.backdrop, .cal') || $('#view').contains(e) && e.matches('input, select, textarea')) return setTimeout(() => { if (at === routing) redraw(); }, 1000); route(true); }
async function route(still) {
  if (!S.me) return; keepDrafts(); if (DRAFT.open.some(d => d.get && d.old && $('#view').contains(d.form))) toast('نوشته‌ها ماند؛ از «خانه» ادامه‌اش دهید.'); DRAFT.open = []; const mine = ++routing, [path, query] = (location.hash || '#/').slice(2).split('?'), [at, id] = path.split('/'), q = new URLSearchParams(query || ''), view = $('#view');
  document.querySelectorAll('.backdrop, .cal').forEach(x => x.remove()); view.setAttribute('aria-busy', 'true'); const top = still === true ? view.scrollTop : 0, slow = shown === location.hash ? 0 : setTimeout(() => { if (mine === routing) { shown = null; clear(view).append(waiting()); } }, 80); tabs({ customer: 'customers', product: 'products', purchase: 'products', purchases: 'products', task: 'tasks' }[at] || at);
  dots(); const home = SEEN.get(HOME); if (at === 'tasks') dots('tasks'); else if (at !== '' && home && Date.now() - home.time > 3e5) GET(HOME).then(() => dots(), () => { });
  try {
    const P = { '': () => viewHome(q), near: () => viewNear(q), code: () => viewCode(q), customers: () => viewCustomers(q), customer: () => viewCustomer(id, q), jobs: () => viewList('jobs', 'سرویس‌ها', S.cfg.jobStatuses, jobCard, q), job: () => viewJob(id, q), builds: () => viewList('builds', 'سیستم‌های نو', S.cfg.buildStatuses, buildCard, q), build: () => viewBuild(id, q), products: () => viewProducts(q), product: () => viewProduct(id, q), tasks: () => viewTasks(q), task: () => viewTask(id),
      purchases: () => viewPurchases(q), purchase: () => viewPurchase(id, q), shortages: () => viewShortages(q), ships: () => viewShips(q), ship: () => viewShip(id, q) };
    const page = await (P[at] || P[''])(); if (mine !== routing || !S.me) return; clear(view).append(page); view.scrollTop = top; shown = location.hash;
  } catch (e) { if (mine === routing && S.me) clear(view).append(h('div', {}, head('باز نشد'), area_('', h('p', {}, e.message), btn('دوباره', route, 'primary big')))); }
  finally { clearTimeout(slow); if (mine === routing) view.removeAttribute('aria-busy'); }
}
async function start() {
  if (!bridge.session().signedIn) return login();
  // who this is and the shop's lists, as they were last time: the first page needs no answer. The site checks every right itself, so an old copy opens nothing.
  const first = () => { if (location.hash.length > 2 && history.length === 1) { const at = location.hash; history.replaceState(null, '', '#/'); history.pushState(null, '', at); } route(); };   // the app opened again on an inner page: back still goes home
  const old = bridge.drafts().start; if (old) { [S.me, S.cfg] = JSON.parse(old); first(); }
  try { const now = await Promise.all([GET('staff/me'), GET('staff/config')]), t = JSON.stringify(now); if (old && !S.me || t === old) return; [S.me, S.cfg] = now; bridge.draft('start', t); old ? redraw() : first(); }
  catch (e) { if (old && e.status !== 401) return; S.me = null; if (e.status === 401 || !bridge.session().signedIn) return login(); clear($('#view')).append(area_('', h('p', {}, e.message), btn('دوباره', start, 'primary big'))); }
}
/** The long boxes (what is wrong, what was done, notes) can be spoken: each gets a button that writes at the end of what is there. */
const SPOKEN = 'textarea:not([dir=ltr]), input[name=note], input[name=ans_note], input[name=paid_note]';
async function dictate(box) {
  const said = await bridge.listen('بگویید تا نوشته شود');
  if (!said) return toast('این گوشی تشخیص گفتار ندارد.', 'err'); if (!said.length) return;
  if (!box.isConnected) box = document.querySelector('[name="' + box.name + '"]'); if (!box) return toast('فرم دوباره باز شد؛ یک بار دیگر بگویید.', 'err');
  box.value = (box.value.trim() ? box.value.replace(/\s+$/, '') + ' ' : '') + said[0]; box.dispatchEvent(new Event('input', { bubbles: true }));
}
const giveMics = () => document.querySelectorAll(SPOKEN).forEach(box => {
  if (box.readOnly || box.nextElementSibling && box.nextElementSibling.matches('.dictate')) return;
  box.after(h('button', { type: 'button', class: 'dictate', onclick: () => dictate(box).catch(fail) }, micIcon(), ' گفتن'));
});
new MutationObserver(giveMics).observe(document.body, { childList: true, subtree: true });
window.addEventListener('hashchange', route); start();
