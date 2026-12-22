// A date box in the Persian calendar. Its .value is still YYYY-MM-DD (Gregorian), what the site takes; on the screen it is 1405/10/02.
// Typed quickly: 12 = this month's 12th, 11/5 = this year, 14051105, +3 = three days from today; arrows up and down move a day, a click opens the month.
const J = (() => {
  const f = new Intl.DateTimeFormat('en-US-u-ca-persian-nu-latn', { timeZone: 'UTC', year: 'numeric', month: 'numeric', day: 'numeric' }), DAY = 864e5;
  const of = t => { const p = {}; f.formatToParts(t).forEach(x => { p[x.type] = parseInt(x.value, 10); }); return [p.year, p.month, p.day]; };
  const iso = t => new Date(t).toISOString().slice(0, 10), ms = s => Date.parse(s + 'T00:00:00Z'), pad = n => String(n).padStart(2, '0');
  /** The day's time, or null for a date that does not exist (30 Esfand of a common year). */
  const time = (y, m, d) => {
    if (!(y >= 1200 && y <= 1600 && m >= 1 && m <= 12 && d >= 1 && d <= 31)) return null;
    const t = Date.UTC(y + 621, 2, 18) + ((m <= 7 ? (m - 1) * 31 : 186 + (m - 7) * 30) + d - 1) * DAY;
    for (let i = 0; i < 7; i++) { const [a, b, c] = of(t + i * DAY); if (a === y && b === m && c === d) return t + i * DAY; }
    return null;
  };
  const show = s => { const t = ms(s); if (isNaN(t)) return ''; const [y, m, d] = of(t); return y + '/' + pad(m) + '/' + pad(d); };
  /** What was typed as YYYY-MM-DD; '' for an empty box, null for no date. */
  const parse = (text, now) => {
    const s = digits(text).trim(); now = now || today(); if (!s) return '';
    let m = s.match(/^([+-])(\d{1,3})$/); if (m) return iso(ms(now) + (m[1] === '-' ? -1 : 1) * m[2] * DAY);
    m = s.match(/^(\d{4})(\d\d)(\d\d)$/); let p = m ? m.slice(1).map(Number) : s.split(/[^\d]+/).filter(Boolean).map(Number); const [y, mo] = of(ms(now));
    if (p.length === 1) p = [y, mo, p[0]]; else if (p.length === 2) p = [y, p[0], p[1]]; else if (p.length !== 3) return null;
    if (p[2] > 31) p.reverse(); if (p[0] < 100) p[0] += 1400;
    if (p[0] > 1700) { const g = p[0] + '-' + pad(p[1]) + '-' + pad(p[2]), t = ms(g); return isNaN(t) || iso(t) !== g ? null : g; }
    const t = time(...p); return t == null ? null : iso(t);
  };
  return { of, iso, ms, time, show, parse, DAY };
})();
const BAD_DATE = 'تاریخ خوانده نشد؛ مثلاً 1405/10/02 بنویسید.';
const MONTHS = ['فروردین', 'اردیبهشت', 'خرداد', 'تیر', 'مرداد', 'شهریور', 'مهر', 'آبان', 'آذر', 'دی', 'بهمن', 'اسفند'];

/** Turns a plain input into a date box (h() calls it for type "date"). */
function dateBox(el) {
  const raw = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value'), text = v => raw.set.call(el, v); let good = '', box = null;
  Object.assign(el, { type: 'text', dir: 'ltr', autocomplete: 'off', placeholder: 'روز، ماه/روز یا +روز' }); el.classList.add('date'); el.title = '12 = دوازدهم همین ماه · 11/5 = پنجم بهمن امسال · +3 = سه روز دیگر · ↑ ↓ یک روز';
  Object.defineProperty(el, 'value', { get: () => { const v = J.parse(raw.get.call(el)); return v == null ? good : v; }, set: v => { el.classList.remove('bad'); good = J.parse(v || '') || ''; text(J.show(good)); } });
  Object.defineProperty(el, 'bad', { get: () => J.parse(raw.get.call(el)) == null });   // unreadable: nothing is saved until it is put right (api in app.js)
  const tell = () => { el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); };
  const shut = () => { if (box) box.remove(); box = null; window.removeEventListener('scroll', shut, true); };
  const open = (y, m) => {
    shut(); if (el.readOnly || el.disabled) return;
    const cur = J.ms(el.value || today()), [cy, cm] = J.of(cur); y = y || cy; m = m || cm;
    const step = n => { const k = y * 12 + m - 1 + n; open(Math.floor(k / 12), k % 12 + 1); }, first = J.time(y, m, 1), lead = (new Date(first).getUTCDay() + 1) % 7, cells = [];
    for (let i = 0; i < lead; i++) cells.push(h('span', {}));
    for (let t = first; J.of(t)[1] === m; t += J.DAY) cells.push(h('button', { type: 'button', tabindex: -1, class: (J.iso(t) === el.value ? 'on' : '') + (J.iso(t) === today() ? ' now' : ''), onclick: () => { el.value = J.iso(t); shut(); tell(); } }, String(J.of(t)[2])));
    const r = el.getBoundingClientRect();
    box = h('div', { class: 'cal', onmousedown: e => e.preventDefault() }, h('header', {}, h('button', { type: 'button', tabindex: -1, 'aria-label': 'ماه قبل', onclick: () => step(-1) }, '›'), h('b', {}, MONTHS[m - 1] + ' ' + y), h('button', { type: 'button', tabindex: -1, 'aria-label': 'ماه بعد', onclick: () => step(1) }, '‹')),
      h('div', { class: 'days' }, ['ش', 'ی', 'د', 'س', 'چ', 'پ', 'ج'].map(x => h('i', {}, x)), cells));
    document.body.append(box);
    Object.assign(box.style, { left: Math.max(4, Math.min(r.right, innerWidth - 4) - box.offsetWidth) + 'px', top: (r.bottom + box.offsetHeight + 6 > innerHeight ? Math.max(4, r.top - box.offsetHeight - 2) : r.bottom + 2) + 'px' });
    window.addEventListener('scroll', shut, true);
  };
  el.addEventListener('click', () => open()); el.addEventListener('input', shut);
  el.addEventListener('blur', () => {
    shut(); const v = J.parse(raw.get.call(el));
    el.classList.toggle('bad', v == null); if (v == null) toast(BAD_DATE, 'err'); else { good = v; text(J.show(v)); }
  });
  el.addEventListener('keydown', e => {
    if (e.key === 'Escape' && box) { e.stopPropagation(); shut(); }
    else if ((e.key === 'ArrowUp' || e.key === 'ArrowDown') && !el.readOnly) { e.preventDefault(); shut(); el.value = J.iso(J.ms(el.value || today()) + (e.key === 'ArrowUp' ? J.DAY : -J.DAY)); el.select(); tell(); }
  });
}
