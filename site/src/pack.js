const PACK = (() => {
  const W = WORLD;
  const draw = body => 'data:image/svg+xml,' + encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" fill="none" stroke="#e6e8eb" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">${body}</svg>`);
  const DEF = {
    water: ['Water', '<path d="M27 8h10v7l5 8v29a4 4 0 0 1-4 4H26a4 4 0 0 1-4-4V23l5-8zM22 30h20M22 44h20"/>'],
    burger: ['Burger', '<path d="M10 28c0-11 10-16 22-16s22 5 22 16zM10 36h44M12 43h40v3a7 7 0 0 1-7 7H19a7 7 0 0 1-7-7zM24 20h.1M33 18h.1M41 22h.1"/>'],
    coffee: ['Coffee', '<path d="M16 22h30l-3 32H19zM14 15h34v7H14zM18 34h26"/>'],
    keys: ['Car key', '<path d="M40 24a11 11 0 1 0-6 10l4 4h5v5h5v5h8v-8L41 30a11 11 0 0 0-1-6zM24 20h.1"/>'],
    id: ['ID card', '<path d="M8 16h48v32H8zM22 28a4 4 0 1 0 .1 0M14 42c1-8 15-8 16 0M38 26h12M38 33h12M38 40h8"/>'],
    ammo: ['9mm ammo', '<path d="M14 52V24l4-9 4 9v28zM28 52V24l4-9 4 9v28zM42 52V24l4-9 4 9v28zM14 45h8M28 45h8M42 45h8"/>'],
    lockpick: ['Lockpick', '<path d="M8 50l34-34c3-3 8-4 12-1M18 54l36-26M8 50l4 4M18 54l-3-4"/>'],
    flashlight: ['Flashlight', '<path d="M36 12l16 16-7 5-14-14zM31 19l14 14-21 21a5 5 0 0 1-7 0l-7-7a5 5 0 0 1 0-7zM24 36l4 4"/>'],
    camera: ['Camera', '<path d="M8 20h12l4-6h16l4 6h12v30H8zM32 25a9 9 0 1 0 .1 0M48 26h.1"/>'],
    repair: ['Repair kit', '<path d="M8 24h48v28H8zM24 24v-8h16v8M8 36h18M38 36h18M26 32h12v8H26z"/>'],
    phone: ['Phone', '<path d="M20 8h24a3 3 0 0 1 3 3v42a3 3 0 0 1-3 3H20a3 3 0 0 1-3-3V11a3 3 0 0 1 3-3zM29 50h6"/>'],
    radio: ['Radio', '<path d="M22 22h22v34H22zM27 22V6M27 28h12v8H27zM27 43h.1M33 43h.1M39 43h.1M27 49h.1M33 49h.1M39 49h.1M38 22v-5h5v5"/>'],
    medkit: ['Medkit', '<path d="M8 20h48v34H8zM24 20v-8h16v8M32 29v16M24 37h16"/>'],
    bandage: ['Bandage', '<path d="M12 40l28-28a6 6 0 0 1 9 0l3 3a6 6 0 0 1 0 9L24 52a6 6 0 0 1-9 0l-3-3a6 6 0 0 1 0-9zM24 28l12 12M32 20l12 12M32 32h.1"/>'],
    pistol: ['Pistol', '<path d="M8 18h46v10H34l-3 8H22l-4 16H8l5-24H8zM31 28v8"/>'],
    clothing: ['Clothing', '<path d="M24 12l-14 8 5 12 7-3v25h20V29l7 3 5-12-14-8c-3 6-13 6-16 0z"/>'],
  };
  const ITEMS = {};
  for (const k in DEF) ITEMS[k] = { name: k, label: DEF[k][0], image: draw(DEF[k][1]), stack: !['pistol', 'clothing', 'phone', 'id'].includes(k), usable: true, count: 0, weight: 100, ammoName: k === 'pistol' ? 'ammo' : undefined };
  const SLOTS = 50, MAX = 30000, FIRST = 6;
  const PLAYER = {}, GROUND = {}, STASH = {};
  const put = (inv, slot, name, count, metadata) => { inv[slot] = { slot, name, count, weight: 100 * count, metadata: metadata || {} }; };
  const free = () => { for (let s = FIRST; s <= SLOTS; s++) if (!PLAYER[s]) return s; return 0; };
  let frame = null, mode = 'ground', waiting = [];
  const send = (action, data) => { if (frame) frame.contentWindow.postMessage({ action, data: W.copy(data) }, location.origin); };
  const invOf = type => type === 'player' ? PLAYER : type === 'stash' ? STASH : GROUND;
  const refresh = (...cells) => send('refreshSlots', { items: cells.map(([type, slot]) => ({ item: invOf(type)[slot] || { slot }, inventory: type === 'player' ? 'player' : 'other' })) });

  W.pockets = () => Object.values(PLAYER).filter(x => x.metadata.piece).map(x => ({ slot: x.slot, piece: x.metadata.piece }));
  W.pocket = (piece, slot) => {
    const at = slot && !PLAYER[slot] ? slot : free(), p = W.byKey(piece.key);
    if (!at) return false;
    put(PLAYER, at, 'clothing', 1, { uid: piece.uid, label: W.label(p), imageurl: W.pic(p, piece.tex), piece });
    refresh(['player', at]);
    return true;
  };
  W.unpocket = slot => { delete PLAYER[slot]; refresh(['player', slot]); };
  W.room = () => { let n = 0; for (let s = FIRST; s <= SLOTS; s++) if (!PLAYER[s]) n++; return n; };

  const clothes = (cat, coll, li, tex, g) => W.make(W.find(g || 'm', cat, coll, li), tex);
  function seed() {
    for (const x of [clothes('tops', '', 14, 0), clothes('legs', '', 0, 0), clothes('shoes', '', 1, 0), clothes('hats', '', 2, 0), clothes('glasses', '', 5, 0), clothes('watches', '', 0, 0)]) W.worn[x.slot] = x;
    [['phone', 1], ['radio', 1], ['medkit', 2], ['bandage', 8]].forEach(([n, c], i) => put(PLAYER, i + 1, n, c));
    for (const x of [clothes('tops', '', 6, 0), clothes('tops', 'mp_m_2023_02', 12, 0), clothes('legs', '', 9, 1), clothes('shoes', '', 4, 0), clothes('hats', '', 12, 0), clothes('vests', 'male_apt01', 1, 1), clothes('masks', 'mp_m_christmas2017', 1, 0), clothes('chains', 'male_apt01', 3, 0), clothes('bracelets', 'mp_m_2023_01', 0, 0), clothes('tops', '', 1, 0, 'f')]) W.pocket(x);
    [['water', 6], ['burger', 3], ['coffee', 2], ['keys', 1], ['id', 1], ['ammo', 120], ['lockpick', 4], ['flashlight', 1], ['camera', 1], ['repair', 1]].forEach(([n, c]) => put(PLAYER, free(), n, c));
    put(PLAYER, free(), 'pistol', 1, { durability: 18, ammo: 12, serial: 'DEMO12', components: ['flashlight'] });
    put(STASH, 1, 'water', 2);
    put(STASH, 2, 'bandage', 5);
    put(GROUND, 1, 'coffee', 1);
  }

  const SHOP = { 1: ['water', 5], 2: ['burger', 9], 3: ['coffee', 4], 4: ['bandage', 25] };
  const CRAFT = { 1: ['lockpick', { keys: 1, ammo: 20 }], 2: ['medkit', { bandage: 4 }] };
  const other = () => {
    if (mode === 'locker') return { id: 'locker', type: 'stash', label: 'Locker 12', slots: 30, maxWeight: 100000, items: STASH };
    if (mode === 'shop') return { id: 'shop', type: 'shop', label: 'Corner shop', slots: 4, items: Object.fromEntries(Object.entries(SHOP).map(([s, [name, price]]) => [s, { slot: +s, name, price, weight: 100, metadata: {} }])) };
    if (mode === 'bench') return { id: 'bench', type: 'crafting', label: 'Workbench', slots: 2, items: Object.fromEntries(Object.entries(CRAFT).map(([s, [name, ingredients]]) => [s, { slot: +s, name, weight: 100, ingredients, duration: 1000, metadata: {} }])) };
    return { type: 'newdrop', slots: 30, weight: 0, maxWeight: 30000, items: GROUND };
  };
  const count = name => Object.values(PLAYER).reduce((n, x) => n + (x.name === name ? x.count : 0), 0);
  function spend(name, n) {
    for (const s in PLAYER) {
      if (PLAYER[s].name !== name || n < 1) continue;
      const take = Math.min(n, PLAYER[s].count);
      n -= take;
      less('player', +s, take);
    }
  }
  function less(type, slot, n) {
    const inv = invOf(type), x = inv[slot];
    if (!x) return;
    x.count -= n;
    x.weight = x.count * 100;
    if (x.count < 1) delete inv[slot];
    refresh([type, slot]);
  }
  const whole = (n, most) => Number.isInteger(n) && n > 0 && n <= most;
  function gain(slot, name, n) {
    const x = PLAYER[slot];
    if (x && (x.name !== name || !ITEMS[name].stack)) return false;
    put(PLAYER, slot, name, (x ? x.count : 0) + n);
    refresh(['player', slot]);
    return true;
  }
  const OX = {
    swapItems(d) {
      const A = invOf(d.fromType), B = invOf(d.toType), x = A[d.fromSlot], t = B[d.toSlot];
      if (!x || !whole(d.count, x.count)) return false;
      if (t && t.name === x.name && ITEMS[x.name].stack && JSON.stringify(t.metadata) === JSON.stringify(x.metadata)) {
        t.count += d.count;
        t.weight = t.count * 100;
        x.count -= d.count;
      } else if (t) {
        A[d.fromSlot] = { ...t, slot: d.fromSlot };
        B[d.toSlot] = { ...x, slot: d.toSlot };
        refresh([d.fromType, d.fromSlot], [d.toType, d.toSlot]);
        return true;
      } else {
        B[d.toSlot] = { ...x, slot: d.toSlot, count: d.count, weight: d.count * 100 };
        x.count -= d.count;
      }
      x.weight = x.count * 100;
      if (x.count < 1) delete A[d.fromSlot];
      refresh([d.fromType, d.fromSlot], [d.toType, d.toSlot]);
      return true;
    },
    buyItem(d) {
      const x = SHOP[d.fromSlot];
      if (!x || !whole(d.count, 100) || W.cash < x[1] * d.count || !gain(d.toSlot, x[0], d.count)) return false;
      W.cash -= x[1] * d.count;
      changed();
      return true;
    },
    craftItem(d) {
      const x = CRAFT[d.fromSlot];
      if (!x || !whole(d.count, 10) || Object.entries(x[1]).some(([n, c]) => count(n) < c * d.count) || !gain(d.toSlot, x[0], d.count)) return false;
      for (const [n, c] of Object.entries(x[1])) spend(n, c * d.count);
      return true;
    },
    useItem(slot) {
      const x = PLAYER[slot];
      if (x && x.metadata.piece) { W.wearFrom(slot); changed(); } else if (x && ITEMS[x.name].stack) less('player', slot, 1);
      return 1;
    },
    removeAmmo(slot) { if (PLAYER[slot]) { PLAYER[slot].metadata = { ...PLAYER[slot].metadata, ammo: 0 }; refresh(['player', slot]); } return 1; },
    removeComponent(d) { const x = PLAYER[d.slot]; if (x) { x.metadata = { ...x.metadata, components: (x.metadata.components || []).filter(c => c !== d.component) }; refresh(['player', d.slot]); } return 1; },
    useButton: () => 1,
    getItemData: name => ITEMS[name],
    exit() { send('closeInventory'); PLAY.closed(); return 1; },
  };
  const data = () => ({ name: 'Jordan Reyes', cash: W.cash, bank: W.bank, ...W.wardrobe() });
  function changed() { const list = waiting; waiting = []; for (const done of list) done({ data: data() }); }
  const answer = ok => ({ ok, data: data() });
  const CALLS = {
    packOpen: () => ({ ok: true, ped: true, layout: PLAY.layout(), slots: W.slotDefs(), texts: W.texts, lang: 'en', data: data() }),
    packClose: () => ({}),
    packFrame(d) { FIGURE.camera({ stand: d }); return {}; },
    packWait: () => new Promise(done => { waiting.push(done); }),
    packPeople: () => ({ people: W.people }),
    packItems: () => ({ items: null }),
    packGive(d) { const x = PLAYER[d.slot]; if (!x || !whole(d.n, x.count)) return { ok: false }; less('player', d.slot, d.n); return { ok: true }; },
    packWear: d => answer(W.wearFrom(d.slot)),
    packTakeOff: d => answer(W.takeOff(d.key, d.slot)),
    packStrip: () => answer(W.strip()),
  };
  return {
    seed, CALLS, OX,
    modes: [['ground', 'Ground'], ['locker', 'Locker'], ['shop', 'Shop'], ['bench', 'Workbench']],
    mode: () => mode,
    attach(f) { frame = f; waiting = []; },
    start() {
      send('init', { locale: { ui_durability: 'Durability', ui_ammo: 'Ammo', ui_serial: 'Serial number', ui_components: 'Components', ui_remove_ammo: 'Remove ammo', ui_copy: 'Copy serial number', ui_removeattachments: 'Remove', ammo_type: 'Ammo type' }, items: ITEMS, leftInventory: { id: 1, slots: SLOTS, items: PLAYER, maxWeight: MAX }, imagepath: '' });
    },
    open(m) {
      if (m) mode = m;
      send('setupInventory', { leftInventory: { id: 1, label: 'Jordan', type: 'player', slots: SLOTS, maxWeight: MAX, items: PLAYER }, rightInventory: other() });
    },
  };
})();
