const HOT = 5;

export default function createRenderer({ api, mount, close, signal }) {
  const { inv, actions } = api;
  const base = new URL('html/inventory/', import.meta.url).href;
  const frame = document.createElement('iframe');
  frame.setAttribute('allowtransparency', 'true');
  frame.style.cssText = 'position:fixed;inset:0;width:100vw;height:100vh;border:0;background:transparent';
  // whip fixes a picture later (a car key's maker, its missing-picture fallback) only on an img in its page, so each
  // slot keeps one there, and a picture that settles on another address sends the state again
  const pics = document.createElement('div'), shots = new Map(), sent = new WeakMap();
  pics.hidden = true;
  mount.replaceChildren(frame, pics);
  let ready = false, shown = false, seen = new Set(), again = 0;
  const settled = e => {
    if (e.target.src === sent.get(e.target) || again) return;
    again = requestAnimationFrame(() => { again = 0; if (shown) render(); });
  };
  function picture(container, slot, d) {
    const at = container + ':' + slot, sig = d.item + '\n' + (d.amount || 1) + '\n' + JSON.stringify(d.metadata || {});
    let img = shots.get(at);
    if (!img) { img = new Image(); img.addEventListener('load', settled); pics.append(img); shots.set(at, img); }
    if (img.dataset.pfx !== sig) { img.dataset.pfx = sig; api.setItemImage(img, d); }
    seen.add(at);
    sent.set(img, img.src);
    return img.src || null;
  }
  fetch(base + 'index.html').then(r => r.text()).then(page => {
    frame.srcdoc = page.replace('<body>', `<body><script>window.PFX_BASE = ${JSON.stringify(base)}</script>`).replace(/(src|href)="(?!#)([^"]+)"/g, (_, k, path) => `${k}="${new URL(path, base).href}"`);
  }).catch(e => console.error('[purefx] the inventory page did not load', e));
  const post = m => frame.contentWindow.postMessage({ pfx: 1, ...m }, '*');
  const here = a => ({ container: a.i === 'me' ? 'player' : a.i, slot: a.s });

  function cell(container, slot) {
    const d = actions.slotAt(container, slot);
    if (!d || !d.item) return null;
    const def = api.getItemDefs()[d.item] || {}, about = actions.describe({ container, slot }) || {};
    return { n: d.item, l: about.name || def.name || d.item, c: d.amount || 1, w: (actions.stackWeight(d) || 0) * 1000, img: picture(container, slot, d), k: JSON.stringify(d.metadata || {}), s: !!def.stack, u: !!(def.usable || def.defaultAction), desc: about.desc, t: (about.lines || []).map(x => [x.label, x.value]), x: [] };
  }
  function grid(container, slots, more) {
    const items = {};
    for (let s = 1; s <= slots; s++) { const c = cell(container, s); if (c) items[s] = c; }
    const w = actions.weightOf(container);
    return { id: container, kind: 'store', slots, max: w && Number.isFinite(w.max) ? w.max * 1000 : 0, items, ...more };
  }
  function state() {
    seen = new Set();
    const me = { ...grid('player', inv.maxSlots.player || 0, {}), id: 'me', hot: HOT }, others = [];
    if (inv.ignitionOpen) others.push(grid('ignition', 1, { label: '@ignition' }));
    if (inv.containerOpen) others.push(grid('container', (inv.containerDef || {}).slots || 0, { label: (inv.containerDef || {}).name || '' }));
    for (const p of [...inv.panels].reverse()) others.push(grid(p.key, p.slots, { label: p.label, ro: !!p.readOnly }));
    if (inv.playerInvOpen) others.push(grid('targetPlayer', (inv.playerInvMaxSlots || {}).player || inv.playerInvMaxSlots || 0, { label: inv.playerInvCharName || '' }));
    if (actions.groundShowing()) others.push(grid('ground', Math.max(20, Object.keys(inv.groundItems || {}).length + 5), { label: '@ground', kind: 'ground', max: 0 }));
    if (inv.maxSlots.accessory) others.push(grid('accessory', inv.maxSlots.accessory, { label: '@accessory', max: 0 }));
    for (const [at, img] of shots) if (!seen.has(at)) { img.remove(); shots.delete(at); }
    return { me, others, must: true, gives: false, menus: true, name: inv.charName, unit: 'kg' };
  }
  const free = (container, slots) => { for (let s = 1; s <= slots; s++) { const d = actions.slotAt(container, s); if (!d || !d.item) return s; } return 0; };
  function move({ from, to, n, has }) {
    const a = here(from), b = here(to);
    if (n >= has || a.container === 'ground') return actions.move(a, b);
    if (n === 1) return actions.moveOne(a, b);
    const slots = a.container === 'player' ? inv.maxSlots.player : (state().others.find(o => o.id === a.container) || {}).slots || 0, s = free(a.container, slots);
    if (!s) return { ok: false };
    const r = actions.split(a, n);
    return r.ok && !(b.container === a.container && b.slot === s) ? actions.move({ container: a.container, slot: s }, b) : r;
  }
  const DO = {
    move,
    drop: a => move({ from: { i: 'me', s: a.s }, to: { i: 'ground', s: 1 }, n: a.n, has: a.n }),
    use: a => actions.use({ container: 'player', slot: a.s }),
    give: a => actions.give({ container: 'player', slot: a.s }, a.n),
    menu(a) { const m = actions.menuFor(here(a.at)); return { ok: true, rows: m ? m.options.map(o => ({ id: o.action, label: o.label, amount: o.amount })) : [] }; },
    run: a => actions.runOption(here(a.at), a.id, { amount: a.n }),
    close() { close(); return { ok: true }; },
  };
  window.addEventListener('message', e => {
    const m = e.data;
    if (e.source !== frame.contentWindow || !m || m.pfx !== 1) return;
    if (m.t === 'ready') { ready = true; render(); }
    if (m.t === 'do') {
      const r = DO[m.act] ? DO[m.act](m.args || {}) : { ok: true };
      if (m.id) post({ t: 'reply', id: m.id, ok: r.ok !== false, why: r.reason, rows: r.rows });
      if (inv.open) render();
    }
  }, { signal });

  function render() {
    if (!ready) return;
    if (!inv.open) {
      if (shown) { shown = false; post({ t: 'close' }); }
      return;
    }
    if (shown) return post({ t: 'state', ...state() });
    shown = true;
    post({ t: 'open', ...state() });
    frame.contentWindow.focus();
  }
  api.events.on('close', () => { if (shown) { shown = false; post({ t: 'close' }); } });
  return { render, backdrop: false, notify: text => post({ t: 'say', text }), hideOverlay() { if (shown) { shown = false; post({ t: 'close' }); } } };
}
