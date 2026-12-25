// The way to the phone's own side (MainActivity.java, `Native`): it holds the sign-in token, talks to the site and opens the camera; the page never sees the token.
// In an ordinary browser with ?dev=<site> (testing only) the same calls go straight to that site with fetch, and a scan is a typed code.
(function () {
  const nat = window.Native, dev = new URLSearchParams(location.search).get('dev'); let n = 0; const waiting = new Map();
  window.nativeReply = (id, answer) => { const w = waiting.get(id); if (w) { waiting.delete(id); w(answer); } };
  const send = f => new Promise(res => { const id = ++n; waiting.set(id, res); f(id); });
  async function devCall(method, path, body, op) {
    try {
      const r = await fetch(dev.replace(/\/$/, '') + '/wp-json/mazesta/v1/' + path, { method, body: method === 'POST' ? body : undefined,
        headers: Object.assign({ 'X-MZC-Token': sessionStorage.getItem('mzt') || '' }, method === 'POST' ? { 'Content-Type': 'application/json' } : {}, op ? { 'X-MZC-Op': op } : {}) });
      const data = await r.json().catch(() => null); if (r.status === 401) sessionStorage.removeItem('mzt'); return { status: r.status, data };
    } catch (e) { return { status: 0, data: null }; }
  }
  window.bridge = {
    api: (method, path, body, op) => { const b = body == null ? '' : JSON.stringify(body); return nat ? send(id => nat.api(id, method, path, b, op || '')) : devCall(method, path, b || '{}', op); },
    login: async (username, password) => {
      if (nat) return send(id => nat.login(id, username, password));
      const r = await devCall('POST', 'staff/login', JSON.stringify({ username, password, device: 'browser' })); if (r.status === 200 && r.data.token) { sessionStorage.setItem('mzt', r.data.token); delete r.data.token; } return r;
    },
    logout: async () => nat ? send(id => nat.logout(id)) : (await devCall('POST', 'staff/logout', '{}'), sessionStorage.removeItem('mzt')),
    session: () => nat ? JSON.parse(nat.session()) : { server: dev || '', signedIn: !!sessionStorage.getItem('mzt') },
    /** Forms not saved yet, kept on this phone: {key: text}. draft(key, '') removes one. */
    drafts: () => nat ? JSON.parse(nat.drafts()) : Object.fromEntries(Object.entries(localStorage)),
    draft: (key, text) => nat ? nat.draft(key, text) : text ? localStorage.setItem(key, text) : localStorage.removeItem(key),
    setServer: s => nat ? nat.setServer(s) : true,
    /** The text of the QR or barcode the person points at; '' when they turned back. */
    scan: async what => nat ? send(id => nat.scan(id, what)) : (prompt(what) || ''),
    /** What the person said, in the phone's few readings of it (the likeliest first); [] when nothing was said, null when the phone has no speech recognition. */
    listen: async ask => nat ? (nat.listen ? send(id => nat.listen(id, ask || '')) : null) : [prompt('فرمان')].filter(Boolean),
  };
})();
