const PLAY = (() => {
  const W = WORLD, $ = id => document.getElementById(id);
  const MENUS = {
    inventory: ['Inventory', [['belt', 'Belt'], ['rail', 'Rail'], ['stack', 'Stack'], ['wings', 'Wings'], ['mat', 'Mat'], ['screen', 'Screen']]],
    clothing: ['Own clothes', [['mirror', 'Mirror'], ['tags', 'Tags']]],
    store: ['Store', [['catalogue', 'Catalogue'], ['look', 'Look'], ['boutique', 'Boutique'], ['body', 'Body'], ['mirror', 'Mirror'], ['boards', 'Boards'], ['prices', 'Prices']]],
    creator: ['Character creator', [['new', 'New character'], ['barber', 'Barber'], ['surgeon', 'Plastic surgeon'], ['tattoo', 'Tattoo parlour']]],
    admin: ['Admin panel', [['window', 'Window'], ['sides', 'Two sides']]],
    app: ['App', []],
  };
  const PAGE = { inventory: 'ox.html', app: 'app/index.html' };
  const stage = $('stage'), again = $('again');
  let kind = 'inventory', layout = 'belt', frame = null, trying = {}, state = null;
  const tell = m => frame.contentWindow.postMessage(W.copy(m), location.origin);

  function pills(box, list, on, pick) {
    box.replaceChildren(...list.map(([v, text]) => {
      const b = document.createElement('button');
      b.textContent = text;
      b.className = v === on ? 'on' : '';
      b.setAttribute('aria-pressed', v === on);
      b.onclick = () => pick(v);
      return b;
    }));
    box.hidden = !list.length;
  }
  function bar() {
    const [name, layouts] = MENUS[kind];
    pills($('layouts'), layouts, layout, v => { location.hash = `${kind}/${v}`; });
    pills($('modes'), kind === 'inventory' ? PACK.modes : [], PACK.mode(), v => { again.hidden = true; PACK.open(v); bar(); });
    $('flat').hidden = kind === 'app';
    document.title = `${name} · PureFX demo`;
  }
  function route() {
    const [k, l] = location.hash.slice(1).split('/');
    kind = Object.prototype.hasOwnProperty.call(MENUS, k) ? k : 'inventory';
    const list = MENUS[kind][1];
    layout = (list.find(x => x[0] === l) || list[0] || [''])[0];
    bar();
    again.hidden = true;
    if (frame) frame.remove();
    const f = frame = document.createElement('iframe');
    f.title = MENUS[kind][0];
    f.setAttribute('allowtransparency', 'true');
    f.src = PAGE[kind] || 'game/html/index.html';
    f.onload = () => { if (f === frame) open(); };
    FIGURE.show(kind !== 'app' && kind !== 'creator');
    W.dress();
    if (kind === 'inventory') PACK.attach(f);
    stage.insertBefore(f, again);
  }

  const OPEN = {
    inventory() {
      const f = frame;
      let left = 100;
      PACK.start();
      (function retry() {
        if (f !== frame || !left--) return;
        if (f.contentDocument.documentElement.classList.contains('pfx-on')) return;
        PACK.open();
        setTimeout(retry, 100);
      })();
    },
    clothing() {
      FIGURE.camera({ stand: { x: layout === 'mirror' ? 0.7 : 0.5, y: 0.5, h: 0.86, now: true } });
      tell({ action: 'screen', view: layout, slots: W.slotDefs(), data: W.wardrobe(), texts: W.texts, lang: 'en' });
      anchors();
    },
    store() {
      trying = {};
      state = { shirt: 'auto', shirtTex: 0, arm: 'auto' };
      for (const s in W.worn) { const p = W.byKey(W.worn[s].key); trying[p.cat] = [p, W.worn[s].tex]; }
      FIGURE.camera({ preset: 'full' });
      const names = {};
      for (const k in W.changes) if (W.changes[k].label) names[k] = W.changes[k].label;
      tell({
        action: 'open', shop: layout, gender: 'm', state, pictures: true, texts: W.texts, lang: 'en', labels: { custom: W.texts.ui_custom, packs: {} },
        cats: W.CATS.filter(c => W.list('m', c.key).length).map(c => ({ key: c.key, label: W.texts['cat_' + c.key], one: W.texts['slot_' + c.slot], cam: c.cam, prefix: c.prefix, prop: c.prop != null, part: c.part, keep: c.keep })),
        store: { prices: W.prices, list: {}, default: W.settings.defaultPrice, sale: W.sale(), names, admin: false, pay: W.settings.payWith, max: W.settings.maxBasket, required: [], cash: W.cash, bank: W.bank },
      });
    },
    creator() {
      FIGURE.camera({ preset: 'face', tx: 0.71 });
      tell(HEAD.open(layout, W.texts));
    },
    admin() {
      FIGURE.camera({ stand: { x: 0.5, y: 0.5, h: 0.86, now: true } });
      tell({ action: 'admin', texts: W.texts, lang: 'en', pictures: true, layout, status: ADMIN.status(), g: 'm' });
    },
    app() {},
  };
  function open() {
    again.hidden = true;
    OPEN[kind]();
    frame.contentWindow.focus();
  }
  function closed() {
    W.dress();
    again.textContent = `Open the ${MENUS[kind][0].toLowerCase()}`;
    again.hidden = false;
  }
  again.onclick = open;

  function anchors() {
    const at = {};
    for (const [zone, up] of [['head', 0.68], ['body', 0.32], ['hands', -0.04], ['legs', -0.45], ['feet', -0.9]]) at[zone] = [FIGURE.x(), FIGURE.point(up)];
    tell({ action: 'screenAt', at, metre: FIGURE.metre() });
  }
  const tryOn = () => FIGURE.wear(W.drawn(Object.values(trying), state));
  const matched = () => W.matchOf(trying.tops && trying.tops[0]);
  const worn = ok => ({ ok, data: W.wardrobe() });
  // personal outfits (server/outfits.lua): what was worn when saved, worn again from the pockets
  const fits = [];
  let fitId = 1, hairHidden = false;
  const fitList = () => fits.map(o => ({ id: o.id, name: o.name }));
  function outfits(d) {
    const o = fits.find(x => x.id === d.id);
    if (d.act === 'save') {
      const name = String(d.name || '').trim().slice(0, 30), same = fits.find(x => x.name.toLowerCase() === name.toLowerCase());
      if (!name) return { ok: false, why: 'room_name' };
      if (same && !d.overwrite) return { ok: false, why: 'room_exists' };
      const pieces = Object.values(W.worn).map(x => ({ key: x.key, tex: x.tex, slot: x.slot }));
      if (same) same.pieces = pieces; else fits.push({ id: fitId, name, pieces, code: 'PFX' + (4100 + fitId++ * 37) });
      return { ok: true, outfits: fitList() };
    }
    if (d.act === 'wear' && o) {
      const missing = [];
      for (const s of Object.keys(W.worn)) if (!o.pieces.some(p => p.slot === s)) W.off(s);
      for (const p of o.pieces) {
        if (W.worn[p.slot] && W.worn[p.slot].key === p.key) continue;
        const at = W.pockets().find(x => x.piece.key === p.key);
        if (at) W.wearFrom(at.slot); else missing.push(p.slot);
      }
      W.dress();
      return { ok: true, missing, outfits: fitList(), wardrobe: W.wardrobe() };
    }
    if (d.act === 'code' && o) return { ok: true, code: o.code, outfits: fitList() };
    if (d.act === 'import') {
      const from = fits.find(x => x.code === String(d.code || '').trim().toUpperCase());
      if (!from) return { ok: false, why: 'outfit_code' };
      fits.push({ ...from, id: fitId++, name: from.name + ' 2', pieces: W.copy(from.pieces) });
      return { ok: true, outfits: fitList() };
    }
    if (d.act === 'delete') { const i = fits.indexOf(o); if (i >= 0) fits.splice(i, 1); return { ok: true, outfits: fitList() }; }
    return { ok: true, outfits: fitList() };
  }
  function creatorDone() { tell({ action: 'creatorClose' }); closed(); return {}; }
  const CALLS = {
    ...PACK.CALLS, ...ADMIN.CALLS,
    ready: () => ({}),
    screenWear: d => worn(W.wearFrom(d.slot)),
    screenTakeOff: d => worn(W.takeOff(d.key)),
    screenStrip: () => worn(W.strip()),
    screenCam(d) { FIGURE.camera(d); anchors(); return {}; },
    screenClose() { tell({ action: 'screenClose' }); closed(); return {}; },
    screenOutfits: outfits,
    hairHide(d) { hairHidden = !!(d && d.on); return { on: hairHidden }; },
    creatorLook: () => ({}),
    creatorDraft: () => ({}),
    creatorPed: () => ({}),
    creatorSave(d) { HEAD.save(d); setTimeout(creatorDone); return { ok: true }; },
    creatorExit() { setTimeout(creatorDone); return {}; },
    items(d) {
      const now = trying[d.cat];
      return { items: W.list('m', d.cat).filter(W.sold).map(p => ({ coll: p.coll, li: p.li })), current: now ? { coll: now[0].coll, li: now[0].li, tex: now[1], texCount: now[0].colours.length } : { coll: '', li: -1, tex: 0, texCount: 0 } };
    },
    wear(d) {
      const p = d.none ? null : W.find('m', d.cat, d.coll, d.li);
      if (p) trying[d.cat] = [p, p.colours[d.tex] ? d.tex : 0]; else delete trying[d.cat];
      tryOn();
      return { texCount: p ? p.colours.length : 0, skip: [], match: matched(), state };
    },
    shirt(d) { if (d.mode) state.shirt = d.mode; if (d.tex != null) state.shirtTex = d.tex; tryOn(); return { match: matched(), state }; },
    arm(d) { state.arm = d.mode; return { match: matched(), state }; },
    match: () => ({ match: matched(), state }),
    cam(d) { FIGURE.camera(d); return {}; },
    setPrices: () => ({ ok: false }),
    buy(d) {
      const list = (d.basket || []).map(b => [W.find('m', b.cat, b.coll, b.li), b.tex]);
      if (!list.length || list.length > W.settings.maxBasket || list.some(([p]) => !p || !W.sold(p))) return { ok: false };
      const total = list.reduce((n, [p, tex]) => n + W.price(p, tex), 0), from = d.pay === 'bank' ? 'bank' : 'cash';
      if (W[from] < total) return { ok: false, why: 'money' };
      if (W.room() < list.length) return { ok: false, why: 'full' };
      W[from] -= total;
      const put = new Set();
      for (const [p, tex] of list) {
        const x = W.make(p, p.colours[tex] ? tex : 0);
        if (d.wearNow && !put.has(x.slot)) { put.add(x.slot); W.on(x); } else W.pocket(x);
      }
      return { ok: true, total };
    },
    close() { tell({ action: 'close' }); closed(); return {}; },
  };
  const has = (o, k) => Object.prototype.hasOwnProperty.call(o, k);
  window.DEMO = {
    kept: new Map(),
    answer(res, name, data) {
      const list = res === 'ox_inventory' ? PACK.OX : CALLS;
      return has(list, name) ? list[name](data) : {};
    },
  };
  W.load().then(() => {
    ADMIN.seed();
    PACK.seed();
    addEventListener('hashchange', route);
    addEventListener('resize', () => { if (kind === 'clothing' && frame && again.hidden) anchors(); });
    route();
  });
  return { tell, closed, layout: () => layout };
})();
