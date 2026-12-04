(() => {
  const here = document.currentScript.src, base = here.replace(/[^/]*$/, ''), RES = 'qb-inventory', HOT = 5;
  const OWN_ORIGIN = new URL(here).origin;
  const early = [], HIDDEN = { display: true, description: true, uid: true, stamp: true, coll: true, li: true, tex: true, g: true, slot: true, image: true, shirt: true, shirtTex: true, weight: true };
  let api = null, me = null, other = null, open = false, opened = '';

  const hide = document.createElement('style');
  hide.textContent = 'html.pfx-on .inventory-container{display:none!important}';
  document.head.appendChild(hide);

  const post = (name, data) => window.PFXPost(RES, name, data);
  const bySlot = v => { const out = {}; for (const x of Object.values(v || {})) if (x && x.slot) out[x.slot] = x; return out; };
  const nice = k => { const t = k.replace(/_/g, ' '); return t.charAt(0).toUpperCase() + t.slice(1); };
  const kind = () => other.name.startsWith('shop-') ? 'shop' : other.name.startsWith('drop-') ? 'ground' : 'store';
  function facts(x) {
    const i = x.info && typeof x.info === 'object' ? x.info : {}, out = [];
    if (i.display === false) return out;
    for (const [k, v] of Object.entries(i)) {
      if (HIDDEN[k] || v === null || v === '') continue;
      if (typeof v === 'object') { if (Object.keys(v).length) out.push([nice(k), Object.keys(v).length]); } else out.push([nice(k), v]);
    }
    return out;
  }
  function cell(x, mine) {
    const i = x.info && typeof x.info === 'object' ? x.info : {}, shop = !mine && kind() === 'shop';
    return { n: x.name, l: i.label || x.label, c: x.amount, w: (x.weight || 0) * x.amount, img: x.image ? new URL('images/' + x.image, location.href).href : null, k: '', m: i.coll !== undefined ? window.PFXKey(i) : undefined, s: !x.unique, u: !!x.useable || x.type === 'weapon', desc: i.description || x.description, p: shop ? x.price : undefined, d: typeof i.quality === 'number' ? i.quality : undefined, t: facts(x), x: mine && x.type === 'weapon' ? [...(i.serie ? [['copy', '@copy']] : []), ['parts', '@parts']] : [], lock: shop && x.amount < 1 };
  }
  const cellsOf = (v, mine) => { const out = {}; for (const s in v) out[s] = cell(v[s], mine); return out; };
  function state() {
    const m = { me: { id: 'me', slots: me.slots, hot: HOT, max: me.max, items: cellsOf(me.items, true) }, others: [], unit: 'kg' };
    if (other) m.others.push({ id: 'right', kind: kind(), slots: other.slots, max: kind() === 'shop' ? 0 : other.max, label: kind() === 'ground' ? '@ground' : other.label, items: cellsOf(other.items, false) });
    return m;
  }
  const push = () => { if (api && me) api.state(state()); };

  const ACTIONS = {
    open(d) {
      me = { items: bySlot(d.inventory), slots: d.slots, max: d.maxweight };
      const o = d.other;
      other = o ? { items: bySlot(o.inventory), name: String(o.name), label: o.label, max: o.maxweight || 1000000, slots: o.slots || 100 } : null;
      open = true;
      opened = other ? other.name : '';
      api.open(state());
    },
    update(d) {
      if (!me) return;
      me.items = bySlot(d.inventory);
      if (d.otherItems && other) other.items = bySlot(d.otherItems);
      push();
    },
    close() { open = false; api.close(); },
  };

  const grams = v => Object.values(v).reduce((n, x) => n + (x.weight || 0) * x.amount, 0);
  const side = a => a.i === 'me' ? me : other;
  const nameOf = a => a.i === 'me' ? 'player' : other.name;
  const freeIn = v => { for (let s = 1; s <= v.slots; s++) if (!v.items[s]) return s; return 0; };
  const relay = document.createElement('iframe');
  relay.src = base + 'relay.html';
  relay.style.display = 'none';
  let relayReady = false, asked = 0;
  const waiting = new Map();
  addEventListener('message', e => {
    const m = e.data;
    if (e.source !== relay.contentWindow || e.origin !== OWN_ORIGIN || !m || m.pfx !== 1) return;
    if (m.t === 'relay') relayReady = true;
    else if (m.t === 'items' && waiting.has(m.id)) { waiting.get(m.id)(m.items); waiting.delete(m.id); }
  });
  const addRelay = () => document.body.appendChild(relay);
  if (document.body) addRelay(); else addEventListener('DOMContentLoaded', addRelay);
  function itemsNow() {
    if (!relayReady) return Promise.resolve(null);
    const id = ++asked;
    relay.contentWindow.postMessage({ pfx: 1, t: 'items', id }, OWN_ORIGIN);
    return new Promise(res => { waiting.set(id, res); setTimeout(() => { if (waiting.delete(id)) res(null); }, 3000); });
  }
  async function sync() {
    const items = await itemsNow();
    if (items && me && open) { me.items = bySlot(items); push(); }
  }
  const later = () => setTimeout(sync, 350);
  function move(a) {
    const A = side(a.from), B = side(a.to), x = A.items[a.from.s], t = B.items[a.to.s];
    if (!x || (a.to.i !== 'me' && kind() === 'shop')) return { ok: false };
    const n = t && t.name !== x.name ? x.amount : Math.min(a.n, x.amount);
    if (n < 1 || (t && t.name === x.name && x.unique)) return { ok: false };
    if (A !== B) {
      const back = t && t.name !== x.name ? (t.weight || 0) * t.amount : 0, go = (x.weight || 0) * n;
      if (grams(B.items) + go - back > B.max || (back > go && grams(A.items) + back - go > A.max)) return { ok: false };
    }
    const was = x.amount;
    if (t && t.name === x.name) { t.amount += n; x.amount -= n; if (x.amount < 1) delete A.items[a.from.s]; }
    else if (t) { A.items[a.from.s] = { ...t, slot: a.from.s }; B.items[a.to.s] = { ...x, slot: a.to.s }; }
    else { B.items[a.to.s] = { ...x, amount: n, slot: a.to.s }; x.amount -= n; if (x.amount < 1) delete A.items[a.from.s]; }
    return post('SetInventoryData', { fromInventory: nameOf(a.from), toInventory: nameOf(a.to), fromSlot: a.from.s, toSlot: a.to.s, fromAmount: was, toAmount: n }).then(() => ({ ok: true }));
  }
  let parts = null;
  const DO = {
    move,
    async drop(a) {
      const x = me.items[a.s];
      if (!x) return { ok: false };
      const n = Math.min(a.n, x.amount), item = { ...x, amount: n, slot: 1, inventory: 'other' }, name = await post('DropItem', { ...item, fromSlot: a.s });
      if (!name) return { ok: false };
      x.amount -= n;
      if (x.amount < 1) delete me.items[a.s];
      other = { items: { 1: { ...item, fromSlot: undefined } }, name: String(name), label: String(name), max: 1000000, slots: 100 };
      push();
      return { ok: true };
    },
    async buy(a) {
      const x = other.items[a.from.s];
      if (!x || !freeIn(me)) return { ok: false };
      const n = Math.min(a.n, x.amount);
      if (n < 1 || grams(me.items) + (x.weight || 0) * n > me.max || !(await post('AttemptPurchase', { item: x, amount: n, shop: other.name }))) { post('PlayDropFail'); return { ok: false }; }
      x.amount -= n;
      if (x.amount < 1) delete other.items[a.from.s];
      push();
      later();
      return { ok: true };
    },
    async use(a) {
      const x = me.items[a.s];
      if (!x || (x.useable === false && x.type !== 'weapon')) return { ok: false };
      await post('UseItem', { inventory: 'player', item: x });
      if (x.shouldClose) DO.close(); else later();
      return { ok: true };
    },
    async extra(a) {
      const x = me.items[a.at.s];
      if (!x) return { ok: false };
      if (a.id === 'copy') { const t = document.createElement('textarea'); t.value = x.info.serie; document.body.appendChild(t); t.select(); document.execCommand('copy'); t.remove(); return { ok: true }; }
      if (a.id === 'parts') {
        const r = await post('GetWeaponData', { weapon: x.name, ItemData: x });
        parts = { weapon: x, list: r.AttachmentData || [] };
        return { ok: true, rows: parts.list.map((p, i) => ({ id: 'part:' + i, label: p.label })) };
      }
      const i = +a.id.split(':')[1];
      if (!parts || !parts.list[i]) return { ok: false };
      await post('RemoveAttachment', { AttachmentData: parts.list[i], WeaponData: parts.weapon });
      later();
      return { ok: true };
    },
    sync() { later(); return { ok: true }; },
    close() {
      open = false;
      api.close();
      window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
      if (other && other.name !== opened) post('CloseInventory', { name: other.name });
      return { ok: true };
    },
  };

  addEventListener('message', e => {
    const m = e.data;
    if (!m || !ACTIONS[m.action]) return;
    if (!api) { early.push(m); return; }
    ACTIONS[m.action](m);
  });
  const s = document.createElement('script');
  s.src = base + 'connect.js';
  s.onload = () => {
    api = window.PFXConnect(base, (act, args) => DO[act] ? DO[act](args) : { ok: true });
    for (const m of early) ACTIONS[m.action](m);
  };
  document.head.appendChild(s);
})();
