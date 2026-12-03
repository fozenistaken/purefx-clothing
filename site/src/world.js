const WORLD = (() => {
  const CATS = [
    ['tops', { comp: 11 }, 'jbib', 'torso', 'top', 1], ['gear', { comp: 8 }, 'accs', 'torso'], ['gloves', { comp: 10 }, 'decl', 'hands', 'gloves'], ['legs', { comp: 4 }, 'lowr', 'legs', 'pants', 1],
    ['shoes', { comp: 6 }, 'feet', 'feet', 'shoes', 1], ['vests', { comp: 9 }, 'task', 'torso', 'vest'], ['bags', { comp: 5 }, 'hand', 'torso', 'bag'], ['chains', { comp: 7 }, 'teef', 'torso', 'chain'],
    ['decals', { comp: 10 }, 'decl', 'torso', 'decal'], ['masks', { comp: 1 }, 'berd', 'face', 'mask'], ['hats', { prop: 0 }, 'p_head', 'face', 'hat'], ['glasses', { prop: 1 }, 'p_eyes', 'face', 'glasses'],
    ['ears', { prop: 2 }, 'p_ears', 'face', 'ears'], ['watches', { prop: 6 }, 'p_lwrist', 'hands', 'watch'], ['bracelets', { prop: 7 }, 'p_rwrist', 'hands', 'bracelet'],
  ].map(([key, on, prefix, cam, slot, keep]) => ({ key, ...on, prefix, cam, slot, keep: !!keep, part: on.prop != null ? 'p' + on.prop : String(on.comp) }));
  const SLOTS = ['hat', 'glasses', 'ears', 'mask', 'chain', 'bag', 'watch', 'bracelet', 'top', 'vest', 'gloves', 'decal', 'pants', 'shoes'];
  const ZONE = { face: 'head', torso: 'body', hands: 'hands', legs: 'legs', feet: 'feet' };
  const CLASH = { gloves: 'decal', decal: 'gloves' };
  const now = () => Math.floor(Date.now() / 1000);
  const copy = v => v === undefined ? undefined : JSON.parse(JSON.stringify(v));
  const W = {
    CATS, SLOTS, now, copy, texts: {}, cash: 1240, bank: 18905, worn: {}, next: 1,
    people: [{ id: 14, name: 'Marcus Hale' }, { id: 27, name: 'Dee Novak' }, { id: 8, name: 'Tasha Cole' }],
    prices: { 'cat|m|tops': 80, 'cat|m|legs': 70, 'cat|m|shoes': 90, 'cat|m|hats': 35, 'cat|m|glasses': 45, 'cat|m|masks': 60, 'm||jbib|6': 250, 'm|mp_m_battle|jbib|14': 180 },
    changes: {}, sales: {}, settings: { defaultPrice: 100 },
  };
  const list = { m: {}, f: {} }, byKey = new Map();
  const cat = key => CATS.find(c => c.key === key);
  const keyOf = (g, c, coll, li) => `${g}:${coll || 'base'}:${cat(c).part}:${li}`;
  W.cat = cat;
  W.keyOf = keyOf;
  W.catOfSlot = slot => CATS.find(c => c.slot === slot);
  W.load = async () => {
    const texts = await fetch('game/locales/en.json').then(r => r.json()), clothes = window.CLOTHES;
    W.texts = texts;
    for (const g of ['m', 'f']) {
      for (const c of CATS) {
        list[g][c.key] = (clothes[g][c.key] || []).map(([coll, li, label, colours]) => ({ key: keyOf(g, c.key, coll, li), g, cat: c.key, coll, li, label, colours }));
        for (const p of list[g][c.key]) byKey.set(p.key, p);
      }
    }
  };
  W.list = (g, c) => list[g][c] || [];
  W.find = (g, c, coll, li) => byKey.get(keyOf(g, c, coll, li));
  W.byKey = key => byKey.get(key);
  W.change = key => W.changes[key] || {};
  W.sold = p => { const x = W.change(p.key); return !x.hidden && !x.notForSale && !x.job; };
  W.label = p => W.change(p.key).label || p.label;
  W.pic = (p, tex) => new URL(`game/html/pics/${p.g}/${p.coll || 'base'}/${cat(p.cat).prefix}_${String(p.li).padStart(3, '0')}_${String.fromCharCode(97 + (p.colours[tex] ? tex : 0))}.webp`, location.href).pathname;
  W.make = (p, tex) => ({ uid: 'u' + W.next, id: W.next++, key: p.key, tex: tex || 0, slot: cat(p.cat).slot });
  W.card = x => { const p = W.byKey(x.key); return { id: x.id, label: W.label(p), desc: `${W.texts['cat_' + p.cat]} ${p.li}`, img: W.pic(p, x.tex), other: p.g !== 'm' || undefined }; };
  W.layer = (p, tex) => `${p.cat}_${p.coll || 'base'}_${String(p.li).padStart(3, '0')}_${String.fromCharCode(97 + (p.colours[tex] ? tex : 0))}`;
  W.drawn = (list, shirt) => {
    const out = {};
    for (const [p, tex] of list) out[p.cat === 'legs' && /shorts/i.test(p.label) ? 'shorts' : p.cat] = W.layer(p, tex);
    const own = out.tops && shirt && { none: '_none', tee: '_tee', bu: '_bu' }[shirt.shirt];
    if (own && FIGURE.has(out.tops + own)) out.tops += own;
    return out;
  };
  W.look = () => W.drawn(Object.values(W.worn).map(x => [W.byKey(x.key), x.tex]));
  W.dress = () => FIGURE.wear(W.look());
  W.off = slot => { const x = W.worn[slot]; if (!x) return; delete W.worn[slot]; W.pocket(x); };
  W.on = x => { W.off(x.slot); if (CLASH[x.slot]) W.off(CLASH[x.slot]); W.worn[x.slot] = x; };
  W.sale = () => { const out = {}; for (const k in W.sales) if (!W.sales[k].ends || W.sales[k].ends > now()) out[k] = W.sales[k].percent; return out; };
  W.price = (p, tex) => {
    const c = cat(p.cat), k = `${p.g}|${p.coll}|${c.prefix}|${p.li}`, s = W.sale(), base = W.prices[`${k}|${tex}`] ?? W.prices[k] ?? W.prices[`cat|${p.g}|${p.cat}`] ?? W.settings.defaultPrice;
    return Math.floor(base * (100 - Math.max(s.all || 0, s[p.cat] || 0)) / 100 + 0.5);
  };
  W.slotDefs = () => SLOTS.map((key, i) => { const c = W.catOfSlot(key); return { key, index: i + 1, label: W.texts['slot_' + key], icon: c.key, zone: ZONE[c.cam] }; });
  W.wardrobe = () => {
    const worn = {};
    for (const s in W.worn) worn[s] = W.card(W.worn[s]);
    return { worn, list: W.pockets().map(({ slot, piece }) => ({ ...W.card(piece), key: piece.slot, slot })) };
  };
  W.wearFrom = slot => {
    const found = W.pockets().find(x => x.slot === slot);
    if (!found || W.byKey(found.piece.key).g !== 'm') return false;
    W.unpocket(slot);
    const old = W.worn[found.piece.slot];
    delete W.worn[found.piece.slot];
    if (old) W.pocket(old, slot);
    W.on(found.piece);
    W.dress();
    return true;
  };
  W.takeOff = (key, slot) => {
    const x = W.worn[key];
    if (!x) return false;
    delete W.worn[key];
    W.pocket(x, slot);
    W.dress();
    return true;
  };
  W.strip = () => { Object.keys(W.worn).forEach(W.off); W.dress(); return true; };
  W.matchOf = p => {
    const id = p && W.layer(p, 0), has = k => !!id && FIGURE.has(id + k), tee = has('_tee') || has('_none');
    return { hasShirt: tee, hasTee: tee, hasBu: has('_bu'), hasCrop: false, optional: has('_tee'), gear: false, shirt: tee };
  };
  return W;
})();
