// The hand never has to leave the keyboard: Ctrl+K searches, Ctrl+S saves the form (or the dialog) in front, the arrows walk through a list; and a half-filled form is not lost by a stray click.
const REC = /^\/(customer|build|job|product|purchase|invoice|task|flow|form)\/(new|\w+)$/;
/** A search waits for a pause in the typing: short when this PC answers, longer when every answer is a request to the site. */
const soon = f => { let t; return (...a) => { clearTimeout(t); t = setTimeout(() => f(...a), SYNC.on ? 90 : 300); }; };
const minChars = () => SYNC.on ? 2 : 3;

document.addEventListener('input', e => { if (S.me && REC.test(parseHash().path) && e.target.closest('#main') && !e.target.closest('.filters, .callform')) S.dirty = true; });

document.addEventListener('keydown', e => {
  if (!S.me) return;
  const dlg = [...document.querySelectorAll('.backdrop')].pop();
  if (e.ctrlKey && !e.altKey && !e.shiftKey && e.code === 'KeyS') {   // the key's place, not its letter: the keyboard is mostly on Persian
    e.preventDefault(); if (e.repeat) return;
    if (dlg) { const b = $('input, select, textarea', dlg) && $('.row.end .btn.primary', dlg); if (b && !b.disabled) b.click(); return; }   // a dialog that only asks "are you sure" is not answered by a save key
    const here = S.keys && S.keys.hash === location.hash ? S.keys : {}; if (here.F8) return here.F8();
    const b = $('#main form.panel button.primary'); if (b && !b.disabled) b.click(); return;
  }
  if (dlg) return;
  if (e.ctrlKey && !e.altKey && e.code === 'KeyK') { e.preventDefault(); const s = $('#gsearch'); if (s) { s.focus(); s.select(); } return; }
  if (e.altKey && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) { e.preventDefault(); return e.key === 'ArrowRight' ? history.back() : history.forward(); }   // right to left: back is to the right
  if ((e.key === 'ArrowDown' || e.key === 'ArrowUp') && !e.defaultPrevented && !e.ctrlKey && !e.altKey) {
    const tr = document.activeElement.closest('tr.click'), box = document.activeElement.closest('.filters input');
    if (!tr && !(box && e.key === 'ArrowDown')) return;
    const all = [...$('#main').querySelectorAll('tr.click[tabindex]')], to = tr ? all.indexOf(tr) + (e.key === 'ArrowDown' ? 1 : -1) : 0;
    e.preventDefault(); if (all[to]) all[to].focus(); else if (to < 0) { const f = $('#main .filters input'); if (f) f.focus(); }
  }
});

// Going away from a form with something typed in it asks first; a save (any answered POST) or the page being drawn again clears the mark (app.js).
if (window.navigation) navigation.addEventListener('navigate', e => {
  S.back = e.navigationType === 'traverse';
  if (!S.dirty || !S.me || !e.hashChange || !e.cancelable) return;
  const to = new URL(e.destination.url).hash; if (to.split('?')[0] === location.hash.split('?')[0]) return;
  e.preventDefault();
  ask('این فرم هنوز ذخیره نشده است. بدون ذخیره بیرون بروید؟', 'بیرون می‌روم').then(yes => { if (yes) { S.dirty = false; location.hash = to; } });
});
