// Unattended run (MainForm.RunSelfTestAsync, MazestaDesk.exe --selftest with MAZESTA_DESK_SELFTEST="server|user|password"): drives the real screens through the real
// bridge against a real site and returns a text report. Creates one customer, one service and one new computer on that site (with stock rights also a purchase invoice
// and a product) - use a test site.
window.deskSelfTest = async (server, user, pass) => {
  const log = []; let bad = 0;
  const ok = (name, cond, extra) => { if (!cond) bad++; log.push((cond ? 'PASS ' : 'FAIL ') + name + (extra ? '  ' + extra : '')); };
  const wait = async (cond, ms) => { const t = Date.now(); while (Date.now() - t < (ms || 8000)) { try { const v = cond(); if (v) return v; } catch (e) { } await new Promise(r => setTimeout(r, 80)); } return null; };
  const set = (el, v) => { el.value = v; el.dispatchEvent(new Event('input', { bubbles: true })); };
  const submit = form => form.dispatchEvent(new Event('submit', { cancelable: true, bubbles: true }));
  try {
    let r = await bridge.setServer(server); ok('server accepted', r.status === 200, JSON.stringify(r.data || r.error));
    r = await bridge.setServer('http://evil.example'); ok('plain-http foreign server refused', r.status === 400);
    await bridge.setServer(server);
    r = await bridge.api('GET', 'staff/config'); ok('call without sign-in refused (401)', r.status === 401);
    r = await bridge.api('GET', '../wp/v2/users'); ok('path outside /staff/ refused by the C# side', r.status === 0 && /مجاز/.test(r.error || ''), r.error);
    r = await bridge.api('POST', 'staff/jobs?x=1;DROP', {}); ok('odd characters in a path refused', r.status === 0);
    r = await bridge.login(user, pass + 'x'); ok('wrong password refused', r.status === 401, r.error || (r.data && r.data.error));
    // the real login screen
    showLogin(); const form = await wait(() => document.querySelector('form.login')); ok('login screen shown', !!form);
    set(form.querySelector('input[name=username]'), user); set(form.querySelector('input[name=password]'), pass); submit(form);
    ok('sign-in through the screen opens the shell', !!(await wait(() => document.querySelector('aside nav') && S.me, 120000)), S.me ? S.me.name : '');   // (a first sign-in takes the whole copy first)
    ok('token never reaches the page', !JSON.stringify(S.me).includes('token'));
    const cards = await wait(() => document.querySelectorAll('.card b').length && [...document.querySelectorAll('.card b')].every(b => b.textContent !== '…') && document.querySelectorAll('.card b'), 20000);
    ok('home counts loaded from the site', !!cards && [...cards].some(b => /^\d+$/.test(b.textContent)), cards ? [...cards].map(b => b.textContent).join(',') : '');
    const jc = document.querySelector('.card[href^="#/jobs?status="]');   // one request for all cards: its number must match the list's own total
    if (jc) { const k = jc.getAttribute('href').split('=')[1], l = await bridge.api('GET', 'staff/jobs?status=' + k + '&per=1'); ok('a home count matches its list', l.status === 200 && String(l.data.total) === jc.querySelector('b').textContent, jc.querySelector('b').textContent + ' / ' + (l.data && l.data.total)); }
    // a customer
    const mobile = '0912' + String(Math.floor(1000000 + Math.random() * 8999999));
    location.hash = '#/customer/new'; const cf = await wait(() => document.querySelector('form.panel input[name=name]') && document.querySelector('form.panel'));
    set(cf.querySelector('input[name=name]'), 'مشتری خودآزمون'); set(cf.querySelector('.rows input[name=number]'), '۰۹' + mobile.slice(2).replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[d]));
    const extra = ['0935' + mobile.slice(4), '0990' + mobile.slice(4)]; extra.forEach(x => { [...cf.querySelectorAll('button')].find(b => b.textContent.includes('ردیف')).click(); set([...cf.querySelectorAll('.rows input[name=number]')].pop(), x); }); submit(cf);
    const cid = await wait(() => (location.hash.match(/#\/customer\/(\d+)/) || [])[1]); ok('customer saved (Persian digits accepted)', !!cid, 'id=' + cid);
    const gc = cid ? await GET('staff/customers/' + cid) : null; ok('three mobile numbers kept, the first as the main one', gc && JSON.stringify(gc.customer.mobiles) === JSON.stringify([mobile].concat(extra)) && gc.customer.mobile === mobile, gc && JSON.stringify(gc.customer.mobiles));
    const fc = await GET('staff/customers' + qs({ q: extra[1].slice(-7) })); ok('found by the third number', fc.items.some(x => String(x.id) === cid));
    // a service for them: the customer found by typing part of their number, a laptop with its serial, the money, a program to install
    location.hash = '#/job/new'; const jf = await wait(() => document.querySelector('form.panel input[name=c_name]') && document.querySelector('form.panel'));
    jf.querySelector('input[name=c_mobile]').focus(); set(jf.querySelector('input[name=c_mobile]'), mobile.slice(-6));
    const opt = await wait(() => [...jf.querySelectorAll('.cpick .opt')].find(o => o.textContent.includes(mobile))); ok('typing part of the mobile suggests the customer', !!opt);
    if (opt) opt.click(); ok('customer chosen from the suggestions', !!(await wait(() => jf.querySelector('.cpick .chosen'))));
    const dt = jf.querySelector('select[name=device_type]'), devBox = jf.querySelector('input[name=device_serial]').closest('.two');
    ok('model and serial hidden for a computer case', devBox.style.display === 'none'); dt.value = 'laptop'; dt.dispatchEvent(new Event('change')); ok('model and serial shown for a laptop', devBox.style.display === '');
    const tick = (form, label) => { const l = [...form.querySelectorAll('.tick')].find(x => x.textContent === label); if (l) l.querySelector('input').click(); return !!l; };
    ok('the received-items list follows the device type (a laptop: charger, no case doors)', tick(jf, 'شارژر') && tick(jf, 'کیف') && ![...jf.querySelectorAll('.tick')].some(x => x.textContent === 'درِ سمت چپ'));
    set(jf.querySelector('textarea[name=checks_note]'), 'خودآزمون: خط روی درب');
    set(jf.querySelector('input[name=device]'), 'لپ‌تاپ آزمون'); set(jf.querySelector('input[name=device_serial]'), 'SN-' + mobile); set(jf.querySelector('textarea[name=complaint]'), 'خودآزمون: صفحه‌نمایش نمی‌آید');
    if (can('payments', 2)) {
      set(jf.querySelector('input[name=labor]'), '1000000'); set(jf.querySelector('input[name=paid]'), '300000'); set(jf.querySelector('input[name=discount]'), '100000'); set(jf.querySelector('input[name=paid_note]'), 'پیک');
      const tot = jf.querySelector('.sum.big b'), sp = [...jf.querySelectorAll('.sum')].find(x => x.textContent.startsWith('سود خدمات'));
      ok('customer pays services - discount (paid-out not on the bill); services profit = services - discount - paid-out', tot && tot.textContent === money(900000) && sp && sp.querySelector('b').textContent === money(600000), (tot && tot.textContent) + ' / ' + (sp && sp.textContent));
      const payBox = [...jf.querySelectorAll('.wide')].find(d => d.querySelector(':scope > label')?.textContent === 'دریافت‌های مشتری'); [...payBox.querySelectorAll('button')].find(b => b.textContent.includes('ردیف')).click();
      ok('the service receipt picks its account from the company\'s list', payBox.querySelector('select[name=account]').options.length === (S.cfg.accounts || []).length + 1, (S.cfg.accounts || []).join(' / '));
    }
    const softBox = [...jf.querySelectorAll('.wide')].find(d => d.querySelector('datalist#softlist')); [...softBox.querySelectorAll('button')].find(b => b.textContent.includes('ردیف')).click();
    set(softBox.querySelector('input[name=name]'), 'Blender'); ok('the software box suggests from the shop list', softBox.querySelector('input[name=name]').getAttribute('list') === 'softlist' && softBox.querySelectorAll('datalist option').length > 10);
    submit(jf);
    const jid = await wait(() => (location.hash.match(/#\/job\/(\d+)/) || [])[1]); ok('service saved', !!jid, 'id=' + jid);
    const offer = await wait(() => [...document.querySelectorAll('.modal h3')].find(x => x.textContent === 'پذیرش ثبت شد')); ok('print offer after a new service', !!offer);
    document.querySelectorAll('.backdrop').forEach(b => b.remove());
    await wait(() => document.querySelector('h2') && /R-\d+/.test(document.querySelector('h2').textContent)); const no = (document.querySelector('h2').textContent.match(/R-\d+/) || [])[0];
    ok('service number shown', !!no, no);
    const gj = await GET('staff/jobs/' + jid);
    ok('service saved with its ticks', JSON.stringify(gj.checks.recv) === '["charger","bag"]' && gj.checks.note === 'خودآزمون: خط روی درب', JSON.stringify(gj.checks));
    ok('service saved with laptop serial, software and money', gj.device_serial === 'SN-' + mobile && gj.software.length === 1 && gj.software[0].name === 'Blender' && (!can('payments') || (gj.paid === 300000 && gj.paid_note === 'پیک' && gj.total === 900000)), JSON.stringify({ s: gj.device_serial, sw: gj.software, t: gj.total }));
    // label
    await printLabel('job', +jid); const lab = await wait(() => document.querySelector('.modal .label'));
    { const pick = document.querySelector('.modal select[name=tpl]'); pick.value = 'case'; pick.dispatchEvent(new Event('change')); const c = document.querySelector('.modal .label.case'), dl = c && c.querySelector('dl');
      ok('the case card has the number, a QR, no mobile, and nothing cut', !!c && c.textContent.includes(no) && !!c.querySelector('svg') && !c.textContent.replace('SN-' + mobile, '').includes(mobile) && dl.scrollHeight <= dl.clientHeight); pick.value = 'label'; pick.dispatchEvent(new Event('change')); }
    ok('label preview has the number and a QR', !!lab && lab.textContent.includes(no) && !!lab.querySelector('svg'));
    ok('print copy is in the page for the print stylesheet', !!document.querySelector('#printArea .label'));
    document.querySelectorAll('.backdrop').forEach(b => b.remove());
    // the intake receipt: its page size, the chosen face, and a ready text made for it
    const printWas = prefs.get().print; setPrint({ tpl: { receipt: { font: 'Tahoma' } }, last: {}, notes: null, shop: {} });
    const pageRule = () => (document.getElementById('printcss') || {}).textContent || '';
    // the drawn forms: every ready form draws its own section's sample, whole and as text only
    const lame = Object.entries(SEEDS).flatMap(([k, l]) => l.filter(x => { const n = formSheet(seedForm(x), formSample(k), { extra: [], skip: new Set(), notes: [] }); return !n.textContent.trim() || n.querySelector('.fnone'); }));
    ok('every ready print form draws', !lame.length, lame.join(','));
    ok('a form writes its texts as text', !formSheet({ kind: 'addr', page: seedForm('addr').page, rows: [{ cells: [{ w: 100, blocks: [{ t: 'text', text: '<img src=x>' }] }] }] }, formSample('addr'), { extra: [], skip: new Set(), notes: [] }).querySelector('img'));
    printReceipt(gj); const rc = await wait(() => document.querySelector('.modal .sheet.receipt'));
    ok('receipt preview: number, customer, QR, its ready text, an A5 page', !!rc && rc.textContent.includes(no) && rc.textContent.includes('مشتری خودآزمون') && !!rc.querySelector('.qr svg') && rc.textContent.includes(prefs.get().foot) && pageRule().includes('size:148mm 210mm'), pageRule());
    ok('the chosen print font reaches the receipt', rc && /^"?Tahoma/.test(getComputedStyle(rc).fontFamily), rc && getComputedStyle(rc).fontFamily);
    setPrint({ tpl: {} }); document.querySelectorAll('.backdrop').forEach(b => b.remove());
    // find by service number (what a scanner types) opens the record
    location.hash = '#/'; await wait(() => document.querySelector('.cards') && ![...document.querySelectorAll('.card b')].some(b => b.textContent === '…'), 20000);   // away from the record first: the scan must be what opens it
    set(document.getElementById('gsearch'), no); document.getElementById('gsearch').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    ok('typing/scanning the number opens the service', !!(await wait(() => location.hash === '#/job/' + jid, 20000)));
    // with stock rights: a purchase invoice entered on its screen brings a new product into the stock
    const stamp = String(Date.now()), pname = 'کالای خودآزمون ' + stamp; let pid = 0;
    if (can('stock', 2)) {
      location.hash = '#/purchase/new'; const pf = await wait(() => document.querySelector('form.panel input[name=vendor_name]') && document.querySelector('form.panel'));
      set(pf.querySelector('input[name=vendor_name]'), 'فروشندهٔ خودآزمون'); set(pf.querySelector('input[name=invoice_no]'), 'P-' + stamp);
      [...pf.querySelectorAll('button')].find(b => b.textContent.includes('ردیف')).click();
      set(pf.querySelector('.rows input[name=name]'), pname); pf.querySelector('.rows select[name=category]').value = 'gpu';
      set(pf.querySelector('.rows input[name=qty]'), '۲'); set(pf.querySelector('.rows input[name=unit_cost]'), '1500000'); set(pf.querySelector('.rows input[name=serials]'), 'SA-' + stamp + ', SB-' + stamp); submit(pf);
      const uid = await wait(() => (location.hash.match(/#\/purchase\/(\d+)/) || [])[1]); ok('purchase invoice saved on its screen', !!uid, 'id=' + uid);
      let pr; const t0 = Date.now(); do { pr = await GET('staff/products' + qs({ q: pname })); if (!pr.items.length) await new Promise(r => setTimeout(r, 200)); } while (!pr.items.length && Date.now() - t0 < 10000);   // a product the site made comes with the sync right behind the save
      pid = pr.items.length ? pr.items[0].id : 0;
      ok('its product is in the stock with 2', pr.items.length === 1 && pr.items[0].stock === 2, JSON.stringify(pr.items));
    }
    // a new computer (known by its invoice number) with a part - picked from the stock when there is one
    location.hash = '#/build/new?cid=' + cid; const bf = await wait(() => document.querySelector('form.panel datalist#softlist') && !document.querySelector('form.panel input[name=device]') && document.querySelector('form.panel'));   // the system form: software box, no device box
    if (!bf) throw new Error('build page did not appear: ' + document.querySelector('#main').innerText.slice(0, 300) + ' @' + location.hash);
    ok('the system form has a device type and no title, Telegram, price or old service number field', !!bf.querySelector('select[name=device_type]') && !bf.querySelector('input[name=title], textarea[name=media], input[name=sell_price], input[name=buy_price]') && !bf.textContent.includes('شمارهٔ سرویس'));
    ok('a new computer has only the shop checks (nothing is received with it)', ![...bf.querySelectorAll('.tick')].some(x => !x.closest('[hidden]') && x.textContent === 'درِ سمت چپ') && tick(bf, 'Drivers') && tick(bf, 'لوگوی مازستا'));
    set(bf.querySelector('input[name=invoice_no]'), '۹' + stamp.slice(-6).replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[d]));
    [...bf.querySelectorAll('button')].find(b => b.textContent.includes('ردیف')).click();
    const row = bf.querySelector('.rows tbody tr'); row.querySelector('select[name=category]').value = 'gpu';
    const model = row.querySelector('input[name=model]'); model.focus(); set(model, pid ? pname : 'قطعهٔ آزمون');
    if (pid) {
      const po = await wait(() => [...document.querySelectorAll('#main .results.dd:not([hidden]) .opt')].find(o => o.textContent.includes(pname)), 15000);
      ok('the part box drops the products under itself with stock and price', !!po && po.textContent.includes('عدد'), po && po.textContent);
      if (po) po.click(); ok('picking the product links the row to the stock', !!(await wait(() => row.dataset.pid === String(pid))), 'pid=' + row.dataset.pid);
    }
    set(row.querySelector('input[name=serial]'), 'SA-' + stamp); set(row.querySelector('input[name=warranty_months]'), '۱۲'); submit(bf);
    const bid = await wait(() => (location.hash.match(/#\/build\/(\d+)/) || [])[1]); ok('new computer saved with a part', !!bid, 'id=' + bid);
    const got = await GET('staff/builds/' + bid);
    ok('saved by its invoice number (no service number), named after its graphics card', got.invoice_no === '9' + stamp.slice(-6) && got.service_no === '' && got.number === got.invoice_no && got.title === 'سیستم ' + got.parts[0].model, JSON.stringify({ n: got.number, s: got.service_no, t: got.title }));
    ok('new computer saved with its ticks', !got.checks.recv.length && JSON.stringify(got.checks.check) === '["logo","drivers"]', JSON.stringify(got.checks));
    ok('the part came back with its warranty', got.parts.length === 1 && got.parts[0].warranty_months === 12 && (!pid || got.parts[0].product_id === pid), JSON.stringify(got.parts));
    if (pid) { const pr = await GET('staff/products/' + pid); ok('the stock went down and the product knows where it went', pr.totals.stock === 1 && pr.used.length === 1 && pr.used[0].id === +bid, JSON.stringify(pr.totals)); }
    // accounting, by the keys: F2 a new sale, the customer, F3-style product search + Enter, F8 save, F9 final, F6 the payment, F10 print, F1 the key list
    if (can('accounting', 2) && pid) {
      const key = k => document.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }));
      location.hash = '#/'; await wait(() => document.querySelector('.cards') && ![...document.querySelectorAll('.card b')].some(b => b.textContent === '…'), 20000);   // the home page's counts first: a one-thread test server answers in turn
      key('F2'); const vf = await wait(() => location.hash === '#/invoice/new' && document.querySelector('#main input[type=search]')); ok('F2 opens a new sales invoice', !!vf, location.hash);
      const tops = ['c_name', 'c_mobile', 'c_mobile2'].map(n => document.querySelector('#main input[name=' + n + ']')).concat([document.querySelector('#main .invhead input.date')]).map(x => x && Math.round(x.getBoundingClientRect().top));
      ok('the invoice\'s customer boxes and date are on one line', tops.every(t => t != null && Math.abs(t - tops[0]) < 4), tops.join(','));
      document.querySelector('#main input[name=c_mobile]').focus(); set(document.querySelector('#main input[name=c_mobile]'), mobile.slice(-7));
      const co = await wait(() => [...document.querySelectorAll('#main .cpick .opt')].find(o => o.textContent.includes(mobile)), 15000); if (co) co.click(); ok('invoice customer picked', !!co);
      vf.focus(); set(vf, pname.slice(0, -3)); await wait(() => document.querySelector('#main .results .opt'), 15000);
      vf.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
      const line = await wait(() => document.querySelector(`#main .rows tr[data-pid="${pid}"]`)); ok('Enter in the product search adds the line', !!line, line && line.dataset.pid);
      set(line.querySelector('[name=unit_price]'), '2000000'); key('F8');
      const ivid = await wait(() => (location.hash.match(/#\/invoice\/(\d+)/) || [])[1]); ok('F8 saves the draft', !!ivid, location.hash);
      // the saved draft's own page, not the new invoice's rows still on screen: its keys are the ones F9 must reach
      await wait(() => S.keys && S.keys.hash === location.hash && /پیش‌نویس/.test(document.querySelector('#main h2').textContent) && document.querySelector('#main .rows tr[data-pid]'), 20000); key('F9');
      const fin = await wait(() => [...document.querySelectorAll('.modal button')].find(b => b.textContent === 'قطعی شود')); if (fin) fin.click();
      let gi = null;
      for (let i = 0; i < 40 && !(gi && gi.status === 'final'); i++) { await new Promise(r => setTimeout(r, 150)); gi = await GET('staff/invoices/' + ivid); }
      // on failure say what was on screen: the page, a dialog left open, the messages
      const seen = () => [location.hash, S.keys && S.keys.hash, fin ? 'confirmed' : 'no confirm button', (document.querySelector('.modal') || {}).textContent, document.querySelector('#toasts').textContent].join(' | ').slice(0, 400);
      ok('F9 makes it final with a number', gi && gi.status === 'final' && gi.no > 0, gi && gi.status + ' ' + gi.no + ' — ' + seen());
      const st = await GET('staff/products/' + pid); ok('the sale took the part out of the stock', st.totals.stock === 0, st.totals.stock);
      await wait(() => document.querySelector('#main h2') && document.querySelector('#main h2').textContent.includes(String(gi.no)));
      key('F6'); const pm = await wait(() => document.querySelector('.modal input[name=amount]')); ok('F6 opens the payment of this invoice with what is left', !!pm && digits(pm.value).replace(/\D/g, '') === '2000000', pm && pm.value);   // (the box groups the digits)
      if (pm) { [...document.querySelectorAll('.modal button')].find(b => b.textContent === 'ثبت').click(); }
      let gp = null; for (let i = 0; i < 40 && !(gp && gp.remaining === 0); i++) { await new Promise(r => setTimeout(r, 150)); gp = await GET('staff/invoices/' + ivid); }
      ok('payment recorded: nothing left', gp && gp.paid === 2000000 && gp.remaining === 0, gp && gp.remaining);
      document.querySelectorAll('.backdrop').forEach(b => b.remove());
      await wait(() => document.querySelector('#main h2')); key('F10'); const pv = await wait(() => document.querySelector('.modal .invoice')); const read = e => digits(e ? e.textContent : '');   // the page is in Persian digits
      ok('F10 previews the invoice (number, line, total, words)', !!pv && read(pv.querySelector('.meta')).includes(String(gi.no)) && read(pv.querySelector('.lines')).includes('2,000,000') && read(pv.querySelector('.totals .big')).includes('2,000,000') && pv.textContent.includes(toWords(2000000) + ' تومان'), pv && read(pv).slice(0, 200));
      const full = await GET('staff/invoices/' + ivid), got2 = pv && pv.querySelector('.totals .paid dd');
      ok('the payments on the page add up to what the site says was paid', pv && pv.querySelectorAll('.pays tbody tr').length === 1 && read(got2) === Number(full.paid).toLocaleString('en-US') && read(pv.querySelector('.totals .left dd')) === '0', read(got2) + ' / ' + full.paid);
      ok('a ready text made for a sale is on it', pv && pv.querySelector('.notes') && pv.querySelector('.notes').textContent.includes(defaultNotes()[0].text));
      const pick = (name, v) => { const el = document.querySelector('.modal .pside [name=' + name + ']'); el.value = v; el.dispatchEvent(new Event('change', { bubbles: true })); };
      const sheet = () => document.querySelector('.modal .sheet'), copy = () => document.querySelector('#printArea .sheet');
      ok('the full template prints on A4', pageRule().includes('size:210mm 297mm'), pageRule());
      pick('tpl', 'a5'); ok('the A5 template sets an A5 page, and the print copy follows', pageRule().includes('size:148mm 210mm') && copy().style.width === '148mm', pageRule());
      pick('pfont', ''); pick('size', '12'); ok('a look chosen in the preview reaches the print copy', copy().style.getPropertyValue('--psize') === '12pt' && /^"?Vazirmatn/.test(getComputedStyle(sheet()).fontFamily));
      pick('tpl', 'assembly'); const as = sheet();
      ok('the assembly sheet: customer and parts, no price and no invoice number', as.classList.contains('assembly') && as.textContent.includes('مشتری خودآزمون') && as.textContent.includes(pname) && !/تومان|مبلغ|قیمت|2,000,000/.test(read(as)) && !as.textContent.includes('شمارهٔ فاکتور') && copy().classList.contains('assembly'), read(as).slice(0, 200));
      document.querySelector('.modal .plines input').click(); ok('a line can be left off the assembly sheet', !sheet().textContent.includes(pname)); document.querySelector('.modal .plines input').click();
      setPrint({ tpl: {} }); pick('tpl', 'full');
      // the shop's header and a ready text of one's own
      [...document.querySelectorAll('.modal .pside button')].find(b => b.textContent.startsWith('سرفاکتور')).click();
      const sh = await wait(() => document.querySelector('.modal input[name=slogan]')); ok('the header dialog opens over the preview', !!sh);
      const top = sh.closest('.modal'); set(top.querySelector('input[name=slogan]'), 'آزمون سرفاکتور'); set(top.querySelector('input[name=eco]'), '411111111111');
      [...top.querySelectorAll('button')].find(b => b.textContent === '+ توضیح تازه').click(); const nr = [...top.querySelectorAll('.noterow')].pop(); set(nr.querySelector('input[name=title]'), 'آزمون'); set(nr.querySelector('textarea'), 'متن آمادهٔ خودآزمون'); nr.querySelector('input[name=sale]').click();
      [...top.querySelectorAll('button')].find(b => b.textContent === 'ذخیره').click();
      ok('the saved header and ready text show on the page', !!(await wait(() => sheet() && sheet().textContent.includes('آزمون سرفاکتور') && read(sheet()).includes('411111111111') && sheet().textContent.includes('متن آمادهٔ خودآزمون'), 4000)));
      setPrint(printWas || { tpl: {}, last: {}, notes: null, shop: {} });
      document.querySelectorAll('.backdrop').forEach(b => b.remove());
      key('F1'); const hp = await wait(() => [...document.querySelectorAll('.modal h3')].find(x => x.textContent === 'کلیدهای میانبر')); ok('F1 lists the keys', !!hp && document.querySelectorAll('.modal tbody tr').length === KEYS.length);
      key('F1'); key('F1'); await new Promise(r => setTimeout(r, 200)); ok('F1 again does not open a second key list', document.querySelectorAll('.modal').length === 1, document.querySelectorAll('.modal').length);
      document.querySelectorAll('.backdrop').forEach(b => b.remove());
      location.hash = '#/customer/' + cid; const acc = await wait(() => [...document.querySelectorAll('#main h3')].find(x => x.textContent === 'حساب مشتری'));
      ok('the customer page shows the account with the invoice and the payment', !!acc && document.querySelector('#main').textContent.includes('فاکتور فروش ' + gi.no), acc ? acc.closest('section').textContent.slice(0, 120) : '');
      // debts and credits: item by item, and one entered and removed by hand
      const was = await GET('staff/customers/' + cid + '/account'), debts = () => document.querySelector('#main .debts'), sum = c => +debts().querySelector('.card.' + c + ' b').textContent.replace(/\D/g, '');
      ok('debts: the open items add up to the balance, and the page shows their totals', !!was.open && was.open.owes_total - was.open.owed_total === was.balance && !!debts() && sum('owes') === was.open.owes_total && sum('owed') === was.open.owed_total, JSON.stringify(was.open).slice(0, 200));
      if (was.open && can('accounting', 2)) {
        const mine = 'طلب خودآزمون';
        [...debts().querySelectorAll('button')].find(b => b.textContent.startsWith('+ طلب')).click(); const why = await wait(() => document.querySelector('.modal input[name=text]')), dlg = why.closest('.modal');
        set(dlg.querySelector('input[name=amount]'), '1234000'); set(why, mine); [...dlg.querySelectorAll('button')].find(b => b.textContent === 'ثبت').click();
        const added = await wait(() => debts() && debts().textContent.includes(mine), 20000), now = await GET('staff/customers/' + cid + '/account');
        ok('a credit entered by hand shows with its reason and moves the balance', !!added && now.balance === was.balance - 1234000, now.balance + ' ' + was.balance);
        const del = await wait(() => [...document.querySelectorAll('#main tr')].filter(r => r.textContent.includes(mine)).map(r => r.querySelector('button')).find(Boolean)); del.click();
        (await wait(() => [...document.querySelectorAll('.modal button')].find(b => b.textContent === 'پاک کن'))).click();
        const gone = await wait(() => debts() && !debts().textContent.includes(mine), 20000);
        ok('removing it puts the balance back', !!gone && (await GET('staff/customers/' + cid + '/account')).balance === was.balance);
      }
    }
    // the period report
    location.hash = '#/stats'; const rep = await wait(() => [...document.querySelectorAll('#main h3')].find(x => x.textContent.startsWith('سرویس‌ها')) && document.querySelector('#main .cards'));
    ok('report page shows the cards of the period', !!rep && /\d/.test(rep.textContent), rep ? rep.textContent.slice(0, 80) : '');
    ok('report page says the amounts are in toman', [...document.querySelectorAll('#main .title .pill')].some(x => x.textContent.includes('تومان')));
    // live search: the top box lists the nearest records from minChars() characters, not before
    const gs = $('#gsearch'), gres = document.querySelector('.gfind .results');
    set(gs, mobile.slice(-1)); await new Promise(r => setTimeout(r, 700)); ok('top search does not search for a single character', gres.hidden);
    set(gs, mobile.slice(-7)); const hit = await wait(() => !gres.hidden && [...gres.querySelectorAll('.opt')].find(o => o.textContent.includes(mobile)));
    ok('top search lists the customer while typing', !!hit, gres.textContent.slice(0, 80));
    if (hit) { hit.click(); ok('picking a result opens it', !!(await wait(() => location.hash.startsWith('#/customer/')))); }
    location.hash = '#/customers'; const fb = await wait(() => document.querySelector('#main .filters input[type=search]'));
    let blank = false; const watch = new MutationObserver(() => { if (document.querySelector('#main .loading') || !fb.isConnected) blank = true; }); watch.observe(document.querySelector('#main'), { childList: true, subtree: true });
    fb.focus(); set(fb, mobile.slice(-7)); const one = await wait(() => location.hash.includes('q=') && document.querySelectorAll('#main tbody tr.click').length === 1 && document.activeElement === fb);
    watch.disconnect();
    ok('list filter follows the box as one types and keeps the focus', !!one, location.hash);
    ok('the list search changes only the rows: the box is never emptied or redrawn', !blank && fb.isConnected);
    // dates (dates.js): typed in the Persian calendar, kept as the site takes them
    const day = '2026-12-23', DT = [['1405/10/02', day], ['۱۴۰۵/۱۰/۲', day], ['2', day], ['10/2', day], ['14051002', day], ['05/10/2', day], ['2/10/1405', day], ['+3', '2026-12-26'], ['2026-12-23', day], ['1403/12/30', '2025-03-20'], ['1404/12/30', null], ['1405/13/1', null], ['', '']];
    const wrong = DT.filter(([a, b]) => J.parse(a, day) !== b); ok('dates are read as people write them', !wrong.length, JSON.stringify(wrong));
    let odd = ''; for (let t = Date.UTC(2015, 0, 1); t < Date.UTC(2036, 0, 1); t += J.DAY) if (J.parse(J.show(J.iso(t))) !== J.iso(t)) { odd = J.iso(t); break; } ok('every day from 2015 to 2035 comes back the same', !odd, odd);
    const db = h('input', { type: 'date', value: day }); document.body.append(db); const seen = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').get.call(db); db.click(); const cal = document.querySelector('.cal .on');
    ok('a date box shows the Persian date and opens its month', db.value === day && seen === '1405/10/02' && !!cal && cal.textContent === '2', seen); if (cal) cal.parentElement.lastElementChild.click(); ok('a day picked in the month is taken', db.value === '2027-01-20' && !document.querySelector('.cal'), db.value);
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(db, '1405/13/1'); const refused = await POST('staff/customers', { name: 'نباید ثبت شود' }).then(() => 'sent', e => e.message); ok('nothing is saved while a date cannot be read', refused === BAD_DATE, refused); db.remove();
    // the keyboard, and what has been typed (keys.js)
    const key = (el, k, more) => el.dispatchEvent(new KeyboardEvent('keydown', Object.assign({ key: k, bubbles: true, cancelable: true }, more)));
    location.hash = '#/customers'; await wait(() => !location.hash.includes('q=') && document.querySelectorAll('#main tbody tr.click').length); const lb = await wait(() => document.activeElement && document.activeElement.matches('#main .filters input') && document.activeElement);
    ok('a list opens with the caret in its search box', !!lb);
    key(lb || document.body, 'ArrowDown'); const r1 = document.activeElement; ok('arrow down goes to the first row', r1.matches('tr.click'));
    key(r1, 'Enter'); const nf = await wait(() => /#\/customer\/\d+/.test(location.hash) && document.querySelector('form.panel textarea[name=notes]')); ok('Enter opens the row', !!nf);
    set(nf, 'نیمه‌کاره'); const at = location.hash; location.hash = '#/jobs'; const asked = await wait(() => document.querySelector('.backdrop')); await new Promise(r => setTimeout(r, 200));
    ok('leaving a half-filled form asks first and stays', !!asked && location.hash === at && nf.isConnected && nf.value === 'نیمه‌کاره', location.hash);
    if (asked) { key(document.body, 's', { code: 'KeyS', ctrlKey: true }); ok('the save key does not answer that question', !!document.querySelector('.backdrop')); [...asked.querySelectorAll('button')].find(b => b.textContent === 'نه').click(); }
    key(document.body, 'س', { code: 'KeyS', ctrlKey: true }); ok('Ctrl+S saves on the Persian keyboard', !!(await wait(() => !S.dirty && document.querySelector('form.panel textarea[name=notes]') !== nf)) && (await GET('staff/customers/' + at.split('/')[2])).customer.notes === 'نیمه‌کاره');
    location.hash = '#/jobs'; ok('after the save nothing is asked', !!(await wait(() => location.hash === '#/jobs' && document.querySelector('#main .filters') && !document.querySelector('.backdrop'))));
    location.hash = '#/customer/new'; const n1 = await wait(() => document.activeElement && document.activeElement.matches('form.panel input[name=name]') && document.activeElement); ok('a new form opens with the caret in its first box', !!n1);
    if (n1) {
      set(n1, 'مشتری پشت‌سرهم'); set(n1.form.querySelector('.rows input[name=number]'), '0913' + mobile.slice(4)); n1.form.querySelector('button[name=again]').click();
      const n2 = await wait(() => { const e = document.querySelector('form.panel input[name=name]'); return e && e !== n1 && document.activeElement === e && e; }); ok('"save and next" saves and gives an empty form', !!n2 && n2.value === '' && (await GET('staff/customers' + qs({ q: '0913' + mobile.slice(4) }))).items.length === 1);
    }
    // permissions seen by this person
    ok('screens follow the permissions (nav items = areas with at least view)', document.querySelectorAll('aside nav a').length === NAV.filter(n => n[2]()).length);
    ok('every menu line and group heading has its own drawing', NAV.every(n => ICONS[n[0].slice(2) || 'home']) && NAV_GROUPS.every(g => ICONS['sec-' + g[0]]) && [...document.querySelectorAll('aside nav a, aside .navhead')].every(e => e.querySelector('.ico svg')));
    const fonts = (await bridge.fonts()).data.fonts, face = () => getComputedStyle(document.body).fontFamily, was = prefs.get().font;
    applyFont(''); const own = (await document.fonts.load('14px Vazirmatn', 'م')).length > 0 && /^"?Vazirmatn/.test(face());
    ok('the program\'s own typeface is loaded and used', own, face());
    applyFont('Tahoma'); const chosen = face(); applyFont(was);
    ok('Windows fonts are listed and a chosen one is used', fonts.length > 10 && fonts.includes('Tahoma') && /^"?Tahoma/.test(chosen), fonts.length + ' ' + chosen);
    // the company's money accounts: added in the settings, picked in a payment, renamed with their money, removed from the choices without touching what was recorded
    if (can('accounting', 2)) {
      const shut = () => document.querySelectorAll('.backdrop').forEach(b => b.remove());
      const openModal = async (fn, sel) => { shut(); fn(); return await wait(() => document.querySelector('.modal ' + sel) && document.querySelector('.modal')); };
      const saveSettings = async edit => { const m = await openModal(settingsDialog, '.row.end'); edit(m); [...m.querySelectorAll('button')].find(b => b.textContent === 'ذخیره').click(); await wait(() => !document.querySelector('.modal')); };
      const name = 'حساب آزمون ' + mobile.slice(-4), renamed = name + ' تازه';
      await saveSettings(m => { [...m.querySelectorAll('button')].find(b => b.textContent === '+ حساب').click(); set([...m.querySelectorAll('input[name=account_name]')].pop(), name); });
      ok('an account added in the settings is offered', (S.cfg.accounts || []).includes(name), (S.cfg.accounts || []).join(' / '));
      let m = await openModal(() => paymentDialog({ direction: 'in', expense: true }), 'select[name=account]'); const box = m.querySelector('select[name=account]');
      ok('the payment form picks the account from the list, not typed', box.options.length === S.cfg.accounts.length + 1 && !m.querySelector('input[name=account]'));
      box.value = name; set(m.querySelector('input[name=amount]'), '4321'); [...m.querySelectorAll('button')].find(b => b.textContent === 'ثبت').click(); await wait(() => !document.querySelector('.modal'));
      const paid = async a => (await GET('staff/payments' + qs({ account: a }))).items;
      ok('the payment is saved under the picked account', (await paid(name)).length === 1);
      await saveSettings(x => set([...x.querySelectorAll('input[name=account_name]')].find(i => i.value === name), renamed));
      ok('renaming an account takes its payments with it', (await paid(renamed)).length === 1 && (await paid(name)).length === 0 && S.cfg.accounts.includes(renamed));
      await saveSettings(x => [...x.querySelectorAll('input[name=account_name]')].find(i => i.value === renamed).parentElement.querySelector('button').click());
      const kept = (await paid(renamed))[0];
      ok('a removed account is no longer offered and its payment keeps the name', !S.cfg.accounts.includes(renamed) && !!kept);
      if (kept) { m = await openModal(() => paymentDialog({ payment: kept }), 'select[name=account]'); ok('editing that payment keeps its account chosen', m.querySelector('select[name=account]').value === renamed); }
      shut();
    }
    await bridge.logout(); const s = await bridge.session(); ok('sign-out clears the token', s.data && s.data.signedIn === false);
    r = await bridge.api('GET', 'staff/me'); ok('after sign-out the site refuses', r.status === 401);
  } catch (e) { bad++; log.push('FAIL exception ' + e.message + '\n' + (e.stack || '')); }
  return (bad ? bad + ' FAILED\n' : 'ALL PASSED\n') + log.join('\n');
};

// ExecuteScriptAsync does not wait for a promise: the report is posted back when the run ends.
window.deskSelfTestRun = (server, user, pass) => { window.deskSelfTest(server, user, pass).then(r => window.chrome.webview.postMessage(JSON.stringify({ op: 'selftest-done', result: r }))); return 'started'; };
