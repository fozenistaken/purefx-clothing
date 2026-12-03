const ADMIN = (() => {
  const W = WORLD, copy = W.copy, ok = data => ({ ok: true, data }), no = why => ({ ok: false, why });
  const catDefs = () => W.CATS.map(c => ({ key: c.key, [c.prop != null ? 'prop' : 'comp']: c.prop != null ? c.prop : c.comp, prefix: c.prefix, label: W.texts['cat_' + c.key], gear: c.key === 'gear' || undefined, gloves: c.key === 'gloves' || undefined, locker: c.key === 'gear' || undefined, cam: c.cam }));
  const slotDefs = () => W.SLOTS.map((key, i) => { const c = W.catOfSlot(key); return { key, index: i + 1, label: W.texts['slot_' + key], cats: [c.key], [c.prop != null ? 'prop' : 'comp']: c.prop != null ? c.prop : c.comp }; });
  const NORMAL = () => ({
    starterEnabled: true, starterRequired: ['top', 'pants', 'shoes'], defaultPrice: 100, itemWeight: 300, jobGroups: { police: ['police'], fire: ['fire'], ems: ['ambulance'], other: [] }, payWith: ['cash', 'bank'],
    maxBasket: 30, maxOwned: 200, blip: { sprite: 73, colour: 47, scale: 0.7 }, roomPresets: {}, giveShows: 'id', categories: W.CATS.map(c => ({ key: c.key, cam: c.cam })),
  });
  const PLAYERS = [{ src: 1, name: 'Ava Stone', char: 'A1', g: 'm' }, { src: 7, name: 'Marcus Hale', char: 'B2', g: 'm' }, { src: 12, name: 'Lena Ortiz', char: 'C3', g: 'f' }];
  const A = { worn: {}, bag: {}, audit: [], stores: [], rooms: [], here: { x: 120, y: -300, z: 40 } };
  let nextLog = 1, nextPlace = 1;
  const log = (what, detail, who, ago) => A.audit.unshift({ id: nextLog++, at: W.now() - (ago || 0), who: who || 'Ava Stone (A1)', what, detail: JSON.stringify(detail) });
  const held = (key, tex) => { const p = W.byKey(key), x = W.make(p, tex); return { uid: x.uid, g: p.g, slot: x.slot, coll: p.coll, li: p.li, tex: x.tex, label: p.label }; };
  function seed() {
    Object.assign(W.settings, NORMAL(), { roomPresets: { police: [{ name: 'Patrol', model: 'm', pieces: { top: ['', 10, 0], pants: ['', 10, 0], shoes: ['', 10, 0] } }] } });
    W.sales.hats = { percent: 25, ends: W.now() + 7200 };
    A.stores = [['425.9,-801.0,29.5', 425.9, -801, 29.5, 'Binco'], ['75.4,-1398.3,29.4', 75.4, -1398.3, 29.4, 'Discount Store'], ['-168.7,-301.4,39.7', -168.7, -301.4, 39.7, 'Ponsonbys']].map(([id, x, y, z, label]) => ({ id: 'config:' + id, coords: { x, y, z }, radius: 3, label }));
    A.stores.push({ id: 'store:a', coords: { x: 100, y: 100, z: 30 }, radius: 4, label: 'Night market', changed: true });
    A.rooms = [{ id: 'config:454.9,-990.9,30.7', coords: { x: 454.9, y: -990.9, z: 30.7 }, radius: 2, job: 'police', minGrade: 2, onDutyOnly: true, label: 'Station' }];
    A.worn = { 7: { top: held('m:base:11:8', 0), hat: held('m:base:p0:13', 1) }, 12: { top: held('f:base:11:1', 1), pants: held('f:base:4:12', 0) } };
    A.bag = { 7: [{ slot: 8, piece: held('m:base:4:1', 0) }] };
    log('setPrice', { 1: { g: 'm', category: 'tops' }, 2: 80 }, null, 5400);
    log('setPiece', { 1: { key: 'm:base:11:6' }, 2: { price: 250 } }, null, 3600);
    log('setSale', { 1: 'hats', 2: 25, 3: 2 }, null, 1800);
    log('give', { 1: 7, 2: { key: 'm:base:p0:13' }, 3: true, target: { name: 'Marcus Hale', char: 'B2' }, note: { key: 'm:base:p0:13', tex: 1, label: 'Cowboy hat' } }, null, 600);
  }
  const row = p => { const x = W.change(p.key); return { key: p.key, coll: p.coll, li: p.li, label: W.label(p), colours: p.colours.length, job: x.job || undefined, hidden: !!x.hidden, notForSale: !!x.notForSale, removed: false }; };
  const refKey = r => r.key || W.keyOf(r.g, r.cat, r.coll, r.li);
  const priceKey = r => {
    if (r.category) return `cat|${r.g}|${r.category}`;
    const p = W.byKey(refKey(r));
    return p ? `${p.g}|${p.coll}|${W.cat(p.cat).prefix}|${p.li}${r.tex != null ? '|' + r.tex : ''}` : null;
  };
  const places = (list, kind) => ({
    set(id, d) {
      if (!d || !d.coords || (kind === 'room' && !/^[\w-]+$/.test(d.job || ''))) return no('value');
      if (id == null) { id = kind + ':' + nextPlace++; list().push({ ...copy(d), id, changed: true }); return ok(id); }
      const at = list().findIndex(p => p.id === id);
      if (at < 0) return no('id');
      list()[at] = { ...copy(d), id, changed: true };
      return ok(id);
    },
    remove(id) {
      const at = list().findIndex(p => p.id === id);
      if (at < 0) return no('id');
      if (id.startsWith('config:')) list()[at].removed = true; else list().splice(at, 1);
      return ok(true);
    },
    reset(id) { const p = list().find(x => x.id === id); if (!p) return no('id'); delete p.removed; delete p.changed; return ok(true); },
  });
  const stores = places(() => A.stores, 'store'), rooms = places(() => A.rooms, 'room');
  const person = (src, o) => { const p = PLAYERS.find(x => x.src === src); return p && (!o || !o.char || o.char === p.char) ? p : null; };
  const whole = (n, low, high) => Number.isInteger(n) && n >= low && n <= high;
  const API = {
    getStatus: () => ok({ version: 1, open: true, bridges: { framework: 'qbox', inventory: 'ox_inventory', creator: 'illenium-appearance' }, moves: { files: [], done: {} } }),
    getLog(before, most) { const at = before == null ? 0 : A.audit.findIndex(r => r.id === before) + 1; return ok(A.audit.slice(at, at + most)); },
    getSlots: () => ok(slotDefs()), getCategories: () => ok(catDefs()), getSettings: () => ok(W.settings), getPrices: () => ok(W.prices), getSales: () => ok(W.sales), getChanges: () => ok(W.changes),
    getPlayers: () => ok(PLAYERS), getWorn: s => ok(A.worn[s] || []), getClothes: s => ok(A.bag[s] || []),
    getPiece(r) { const p = W.byKey(refKey(r)); return p ? ok({ ...row(p), changes: W.changes[p.key] }) : no('piece'); },
    getStores: all => ok(A.stores.filter(p => all || !p.removed)), getRooms: all => ok(A.rooms.filter(p => all || !p.removed)),
    setSetting(n, v) { if (!(n in W.settings)) return no('value'); W.settings[n] = v; return ok(true); },
    resetSetting(n) { if (!(n in NORMAL())) return no('value'); W.settings[n] = NORMAL()[n]; return ok(true); },
    setPiece: (r, c) => API.setPieces([r], c),
    setPieces(l, c) {
      for (const r of l) {
        const k = refKey(r), x = W.changes[k] = { ...W.change(k) };
        for (const f in c) if (f === 'colours') x.colours = { ...(x.colours || {}), ...c.colours }; else x[f] = c[f];
      }
      return ok(true);
    },
    resetPiece: r => API.resetPieces([r]),
    resetPieces(l) { for (const r of l) delete W.changes[refKey(r)]; return ok(true); },
    setPrice(r, p) { const k = priceKey(r); return k ? API.setPrices([k], p) : no('piece'); },
    setPrices(l, p) {
      if (p != null && !whole(p, 0, 1e7)) return no('value');
      for (const k of l) if (p == null) delete W.prices[k]; else W.prices[k] = p;
      return ok(true);
    },
    setSale(c, p, h) {
      if (p == null) delete W.sales[c];
      else if (!whole(p, 1, 100) || (h != null && !whole(h, 1, 2160))) return no('value');
      else W.sales[c] = { percent: p, ends: h ? W.now() + h * 3600 : undefined };
      return ok(true);
    },
    setStore: stores.set, removeStore: stores.remove, resetStore: stores.reset, setRoom: rooms.set, removeRoom: rooms.remove, resetRoom: rooms.reset,
    give(s, r, wear, o) {
      const p = W.byKey(refKey(r));
      if (!person(s, o)) return no('player');
      if (!p) return no('piece');
      const x = held(p.key, r.tex);
      if (wear) (A.worn[s] = A.worn[s] || {})[x.slot] = x; else (A.bag[s] = A.bag[s] || []).push({ slot: 9, piece: x });
      return ok(x.uid);
    },
    take(s, uid, o) {
      if (!person(s, o)) return no('player');
      const worn = A.worn[s] || {}, bag = A.bag[s] || [], slot = Object.keys(worn).find(k => worn[k].uid === uid), at = bag.findIndex(x => x.piece.uid === uid);
      if (slot) delete worn[slot]; else if (at >= 0) bag.splice(at, 1); else return no('piece');
      return ok({});
    },
    takeOffAll(s, o) {
      if (!person(s, o)) return no('player');
      for (const k in A.worn[s] || {}) (A.bag[s] = A.bag[s] || []).push({ slot: 20, piece: A.worn[s][k] });
      A.worn[s] = {};
      return ok(true);
    },
  };
  function call(d) {
    if (!Object.prototype.hasOwnProperty.call(API, d.call)) return no('value');
    const args = [];
    for (let i = 1; i <= (d.n || 0); i++) args.push(d.args[i]);
    const r = API[d.call](...args);
    if (r.ok && !d.call.startsWith('get')) {
      const who = person(args[0]);
      log(d.call, { ...args.map((a, i) => [i + 1, a]).reduce((o, [k, v]) => ({ ...o, [k]: Array.isArray(v) && d.call !== 'setSetting' ? { count: v.length, first: v.slice(0, 3) } : v }), {}), target: who ? { name: who.name, char: who.char } : undefined });
    }
    return r;
  }
  function look(d) {
    const other = !!d.g && d.g !== 'm', worn = d.bare ? [] : Object.values(W.worn).map(x => [W.byKey(x.key), x.tex]);
    for (const x of d.list || []) {
      const p = W.byKey(x.key);
      if (!p) continue;
      const at = worn.findIndex(w => w[0].cat === p.cat);
      worn.splice(at < 0 ? worn.length : at, at < 0 ? 0 : 1, [p, x.tex]);
    }
    FIGURE.show(!other);
    if (!other) FIGURE.wear(W.drawn(worn));
    const c = d.cam || {};
    FIGURE.camera(c.category ? { preset: (W.cat(c.category) || { cam: 'full' }).cam, tx: c.tx } : c);
    return {};
  }
  return {
    seed, status: () => API.getStatus().data,
    CALLS: {
      adminReady: () => ({}),
      adminClose() { PLAY.tell({ action: 'adminClose' }); FIGURE.show(true); W.dress(); PLAY.closed(); return {}; },
      adminCall: call,
      adminLook: look,
      adminCam(d) { FIGURE.camera({ zoom: d.zoom, dy: d.dy }); return {}; },
      adminPieces: d => W.texts['cat_' + d.cat] ? ok(W.list(d.g, d.cat).map(row)) : no('category'),
      adminHere: () => A.here,
      adminPlaces: d => ({ list: (d.list || []).map(c => ({ street: 'Power Street', metres: Math.hypot(c.x - A.here.x, c.y - A.here.y) })) }),
      adminMark: () => ({}),
    },
  };
})();
