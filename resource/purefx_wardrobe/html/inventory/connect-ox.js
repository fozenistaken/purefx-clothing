(() => {
  const base = document.currentScript.src.replace(/[^/]*$/, ''), RES = 'ox_inventory', HOT = 5;
  const early = [];
  let api = null, items = {}, words = {}, images = '', extra = [], left = null, right = null, asked = {};

  const hide = document.createElement('style');
  hide.textContent = 'html.pfx-on .inventory-wrapper{display:none!important}';
  document.head.appendChild(hide);

  const post = (name, data) => window.PFXPost(RES, name, data);
  const list = v => Object.values(v || {}).filter(x => x && x.name);
  const label = n => (items[n] && items[n].label) || n;
  const kindOf = inv => inv.type === 'newdrop' || inv.type === 'drop' ? 'ground' : inv.type === 'shop' ? 'shop' : inv.type === 'crafting' ? 'craft' : 'store';
  const image = x => { const m = x.metadata || {}, d = items[x.name]; return m.imageurl || (m.image ? `${images}/${m.image}.png` : d && d.image) || `${images}/${x.name}.png`; };
  const count = n => list(left && left.items).reduce((s, x) => s + (x.name === n ? x.count : 0), 0);
  function durability(m) {
    if (!m || m.durability === undefined) return undefined;
    let d = m.durability;
    if (d > 100 && m.degrade) d = ((d - Date.now() / 1000) / (60 * m.degrade)) * 100;
    return Math.max(0, d);
  }
  function locked(x, inv) {
    if (x.count === 0 && inv.type === 'shop') return true;
    if (inv.type === 'shop' && x.grade !== undefined && inv.groups) {
      const mine = (left && left.groups) || {};
      return !Object.keys(inv.groups).some(g => mine[g] !== undefined && (Array.isArray(x.grade) ? x.grade.includes(mine[g]) : mine[g] >= x.grade));
    }
    if (inv.type === 'crafting' && x.ingredients) return Object.entries(x.ingredients).some(([n, c]) => c >= 1 ? count(n) < c : !list(left && left.items).some(y => y.name === n && (c === 0 || (durability(y.metadata) || 0) >= c * 100)));
    return false;
  }
  function facts(x, inv) {
    const m = x.metadata || {}, d = items[x.name] || {}, out = [];
    if (inv.type === 'crafting') {
      for (const [n, c] of Object.entries(x.ingredients || {})) out.push([label(n), c >= 1 ? `${count(n)} / ${c}` : c > 0 ? `${c * 100}%` : '1']);
      return out;
    }
    if (m.type) out.push(['', m.type]);
    const dur = durability(m);
    if (dur !== undefined) out.push([words.ui_durability || 'Durability', Math.trunc(dur) + '%']);
    if (m.ammo !== undefined) out.push([words.ui_ammo || 'Ammo', m.ammo]);
    if (d.ammoName) out.push([words.ammo_type || 'Ammo type', label(d.ammoName)]);
    if (m.serial) out.push([words.ui_serial || 'Serial number', m.serial]);
    if (m.components && m.components[0]) out.push([words.ui_components || 'Components', m.components.map(label).join(', ')]);
    if (m.weapontint) out.push([words.ui_tint || 'Tint', m.weapontint]);
    for (const e of extra) if (m[e.metadata]) out.push([e.value, m[e.metadata]]);
    return out;
  }
  function more(x, inv) {
    if (inv !== left) return [];
    const m = x.metadata || {}, d = items[x.name] || {}, out = [];
    if (m.ammo > 0) out.push(['ammo', words.ui_remove_ammo || 'Remove ammo']);
    if (m.serial) out.push(['copy', words.ui_copy || 'Copy serial number']);
    for (const c of m.components || []) out.push(['part:' + c, `${words.ui_removeattachments || 'Remove'}: ${label(c)}`]);
    (d.buttons || []).forEach((b, i) => out.push(['button:' + (i + 1), typeof b === 'string' ? b : b.label]));
    return out;
  }
  function cell(x, inv) {
    if (!x || !x.name) return null;
    const m = x.metadata || {}, d = items[x.name], n = x.count === undefined ? (kindOf(inv) === 'store' || inv === left ? 1 : 0) : x.count;
    if (!d && !asked[x.name]) { asked[x.name] = true; post('getItemData', x.name).then(r => { if (r && r.name) { items[r.name] = r; push(); } }).catch(() => {}); }
    return { n: x.name, l: m.label || label(x.name), c: n, w: x.weight || 0, img: image(x), k: window.PFXKey(m), s: !!(d && d.stack), u: !!d, desc: m.description || (d && d.description), p: x.price, d: durability(m), t: facts(x, inv), x: more(x, inv), lock: locked(x, inv) };
  }
  const cellsOf = inv => { const out = {}; for (const x of list(inv.items)) out[x.slot] = cell(x, inv); return out; };
  function state() {
    const m = { me: { id: 'me', slots: left.slots, hot: HOT, max: left.maxWeight, items: cellsOf(left) }, others: [], name: left.label, unit: 'kg' };
    if (right) m.others.push({ id: 'right', kind: kindOf(right), ro: right.type === 'inspect', slots: right.slots, max: right.maxWeight, label: kindOf(right) === 'ground' ? '@ground' : right.label || right.id || right.type, items: cellsOf(right) });
    return m;
  }
  const push = () => { if (api && left) api.state(state()); };

  const ACTIONS = {
    setupInventory(d) {
      if (d.leftInventory) left = { ...d.leftInventory };
      if (d.rightInventory) right = { ...d.rightInventory };
      if (!left) return;
      if (api.shown()) push(); else api.open(state());
    },
    refreshSlots(d) {
      if (!left) return;
      const sets = [];
      for (const r of Object.values(Array.isArray(d.items) || !d.items || !d.items.item ? d.items || {} : [d.items])) {
        if (!r || !r.item) continue;
        const mine = !r.inventory || r.inventory === 'player', inv = mine ? left : right;
        if (!inv) continue;
        const rest = list(inv.items).filter(x => x.slot !== r.item.slot);
        inv.items = r.item.name ? [...rest, r.item] : rest;
        sets.push([mine ? 'me' : 'right', r.item.slot, r.item.name ? cell(r.item, inv) : null]);
      }
      const w = d.weightData, s = d.slotsData;
      for (const inv of [left, right]) {
        if (!inv) continue;
        if (w && inv.id === w.inventoryId) inv.maxWeight = w.maxWeight;
        if (s && inv.id === s.inventoryId) inv.slots = s.slots;
      }
      if (w || s || (right && right.type === 'crafting')) push(); else if (sets.length) api.set(sets);
    },
    closeInventory() { api.close(); },
    displayMetadata(d) { for (const e of Array.isArray(d) ? d : []) { extra = extra.filter(x => x.metadata !== e.metadata); extra.push(e); } push(); },
    init(d) {
      items = d.items || {};
      words = d.locale || {};
      images = d.imagepath || '';
      left = { ...d.leftInventory };
    },
  };

  const typeOf = a => a.i === 'me' ? 'player' : right.type;
  const answer = r => ({ ok: r !== false && r !== null });
  const trade = (name, a) => post(name, { fromSlot: a.from.s, fromType: right.type, toSlot: a.to.s, toType: 'player', count: a.n }).then(answer);
  const DO = {
    move: a => post('swapItems', { fromSlot: a.from.s, fromType: typeOf(a.from), toSlot: a.to.s, toType: typeOf(a.to), count: a.n }).then(answer),
    drop: a => post('swapItems', { fromSlot: a.s, fromType: 'player', toSlot: 1, toType: 'newdrop', count: a.n }).then(answer),
    buy: a => trade('buyItem', a),
    craft: a => trade('craftItem', a),
    use: a => post('useItem', a.s).then(() => ({ ok: true })),
    close: () => post('exit'),
    async extra(a) {
      const x = list(left.items).find(y => y.slot === a.at.s), [what, v] = a.id.split(/:(.*)/);
      if (!x) return { ok: false };
      if (what === 'ammo') await post('removeAmmo', x.slot);
      if (what === 'part') await post('removeComponent', { component: v, slot: x.slot });
      if (what === 'button') await post('useButton', { id: +v, slot: x.slot });
      if (what === 'copy') { const t = document.createElement('textarea'); t.value = x.metadata.serial; document.body.appendChild(t); t.select(); document.execCommand('copy'); t.remove(); }
      return { ok: true };
    },
  };

  addEventListener('message', e => {
    const m = e.data;
    if (!m || !ACTIONS[m.action]) return;
    if (!api) { early.push(m); return; }
    ACTIONS[m.action](m.data || {});
  });
  const s = document.createElement('script');
  s.src = base + 'connect.js';
  s.onload = () => {
    api = window.PFXConnect(base, (act, args) => DO[act] ? DO[act](args) : { ok: true });
    for (const m of early) ACTIONS[m.action](m.data || {});
  };
  document.head.appendChild(s);
})();
