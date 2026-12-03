window.PFXConnect = (base, doing) => {
  const frame = document.createElement('iframe');
  frame.src = base + 'index.html';
  frame.setAttribute('allowtransparency', 'true');
  frame.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;border:0;background:transparent;z-index:2147483000;visibility:hidden;pointer-events:none';
  let ready = false, shown = false, later = 0;
  const post = m => frame.contentWindow.postMessage({ pfx: 1, ...m }, '*');
  function show(on, atOnce) {
    shown = on;
    frame.style.visibility = on ? 'visible' : 'hidden';
    frame.style.pointerEvents = on ? 'auto' : 'none';
    clearTimeout(later);
    const root = document.documentElement.classList;
    if (on) { root.add('pfx-on'); frame.contentWindow.focus(); } else if (atOnce) root.remove('pfx-on'); else later = setTimeout(() => root.remove('pfx-on'), 600);
  }
  addEventListener('message', async e => {
    const m = e.data;
    if (e.source !== frame.contentWindow || !m || m.pfx !== 1) return;
    if (m.t === 'ready') ready = true;
    else if (m.t === 'fail') show(false, true);
    else if (m.t === 'do') {
      let r;
      try { r = await doing(m.act, m.args || {}); } catch (err) { console.error('[purefx]', err); r = { ok: false }; }
      if (m.id) post({ t: 'reply', id: m.id, ...(r || { ok: true }) });
    }
  });
  const add = () => document.body.appendChild(frame);
  if (document.body) add(); else addEventListener('DOMContentLoaded', add);
  return {
    open(m) { if (!ready) return false; show(true); post({ t: 'open', ...m }); return true; },
    state(m) { if (shown) post({ t: 'state', ...m }); },
    set(slots) { if (shown) post({ t: 'set', slots }); },
    say(text) { if (shown) post({ t: 'say', text }); },
    close() { if (!shown) return; show(false); post({ t: 'close' }); },
    shown: () => shown,
  };
};
window.PFXPost = (res, name, data) => fetch(`https://${res}/${name}`, { method: 'POST', headers: { 'Content-Type': 'application/json; charset=UTF-8' }, body: JSON.stringify(data === undefined ? {} : data) }).then(r => r.json());
window.PFXKey = v => {
  if (v === null || typeof v !== 'object') return JSON.stringify(v);
  if (Array.isArray(v)) return '[' + v.map(window.PFXKey).join() + ']';
  return '{' + Object.keys(v).sort().map(k => JSON.stringify(k) + ':' + window.PFXKey(v[k])).join() + '}';
};
