'use strict';
// Library and Problems. Every clothing piece by slot, edited by hand; edits go to <output>\library.json, keyed by the
// piece's fingerprint, and the export reads them. Problems lists what the Analyse step detected, one yes or no per piece,
// and the notes the steps wrote. All engine data comes through ADAPTER: before the first Analyse the Library shows sample
// pieces, which are never saved.

const SLOTS = [
  ['11', 'Tops', 'Top'], ['8', 'Undershirts', 'Undershirt'], ['4', 'Pants', 'Pants'], ['6', 'Shoes', 'Shoes'], ['1', 'Masks', 'Mask'], ['p0', 'Hats', 'Hat'],
  ['9', 'Vests', 'Vest'], ['5', 'Bags', 'Bag'], ['p1', 'Glasses', 'Glasses'], ['7', 'Chains and ties', 'Chain'], ['p6', 'Watches', 'Watch'], ['p7', 'Bracelets', 'Bracelet'],
  ['p2', 'Earrings', 'Earring'], ['2', 'Hair', 'Hair'], ['10', 'Decals and gloves', 'Decal'], ['3', 'Arms', 'Arms'],
];
const SLOT = Object.fromEntries(SLOTS.map(s => [s[0], s]));
const JOBS = [['', 'None'], ['police', 'Police'], ['fire', 'Fire'], ['ems', 'EMS'], ['other', 'Other']];
const JOBNAME = Object.fromEntries(JOBS);
const FINDS = [['job', 'Job clothing'], ['wrongSlot', 'Wrong slot'], ['legless', 'Shorts without legs'], ['duplicate', 'Duplicates'], ['empty', 'Empty pieces'], ['stiff', 'Doesn\'t move with the body']];
const YAWS = [[0, 'Front'], [180, 'Back'], [90, 'Side'], [45, '3/4']];
// the colour names classify uses, and the swatch each filter button shows
const COLOURS = [['black', '#1b1c20'], ['white', '#e9e9e6'], ['grey', '#8a8f98'], ['red', '#b3322f'], ['orange', '#d06a28'], ['yellow', '#ddb944'],
  ['green', '#4f7a33'], ['blue', '#3e5c82'], ['purple', '#7c5ca6'], ['pink', '#e07aa8'], ['brown', '#6d4f3c'], ['beige', '#cbb99d']];
const COLOUR_NAMES = new Set(COLOURS.map(c => c[0]));
// one-top refit (run --force --only) leaves every other top as it was
const REFIT_SAFE = true;
// the 3D view's animations (scene "anims", the engine's names); a file holds only the clips that ped has
const ANIMS = [['', 'Still'], ['idle', 'Idle'], ['walk', 'Walk'], ['run', 'Run'], ['crouch', 'Crouch'], ['sit', 'Sit'], ['handsup', 'Hands up'], ['aim', 'Aim'], ['jump', 'Jump']];
const SPEEDS = [[0.25, '0.25×'], [0.5, '0.5×'], [1, '1×']];
const PAGE_SIZE = 240;

const L = {
  pieces: [], sample: true, slot: '11', g: 'm', q: '', f: { pack: 'all', check: false, job: false, hidden: false, removed: false, game: false, colour: '', tag: '' },
  open: null, picked: new Set(), last: null, yaw: 0, tex: 0, shown: PAGE_SIZE, ptab: 'needs', cur: null, notesrc: 'all', notesQ: '',
  undo: [], match: { m: {}, f: {} }, shapes: { m: [], f: [] }, dFrom: '', unread: '', viewBusy: false, importSources: [], anim: '', speed: 1, paused: false, clips: { m: null, f: null },
};
let D = { version: 1, pieces: {} };

// ================================================================= the adapter: engine files in, sample pieces when they are missing
const ADAPTER = {
  async load() {
    await this.flush().catch(notSaved);
    L.match = { m: {}, f: {} };
    D = { version: 1, pieces: {} }; L.dFrom = ''; L.unread = '';
    const pieces = [];
    if (S.output) {
      for (const g of ['m', 'f']) {
        const t = await readShown(join(OUT.analyse(), `classify_${g}.json`));
        if (t) { try { for (const c of JSON.parse(t).pieces || []) pieces.push(fromClassify(c)); } catch { } }
      }
      await this.loadMatch();
      await this.loadEdits();
    }
    await loadWaiting();
    L.sample = !pieces.length && !hasShell;
    L.pieces = L.sample ? samplePieces() : pieces;
    indexPieces();
    if (!L.sample) { this.syncShapes(); await attachPictures(OUT.pictures()); }
  },
  // library.json into D; L.dFrom is the folder D is saved to, empty while the file can't be read, so nothing is written
  // over it. A file that is not JSON is kept beside the new one
  async loadEdits() {
    const path = OUT.library(), from = S.output;
    try {
      const t = await call('readText', { path });
      let j = null; try { j = JSON.parse(t); } catch { }
      if (j && j.pieces) D = j;
      else if (t != null) L.unread = `Your Library changes could not be read. The file is kept as ${await call('keepBad', { path })}, and the Library starts without changes.`;
      L.dFrom = from;
    } catch (e) { L.unread = `Your Library changes could not be read, so new ones are not saved. Restart PureFX to try again. (${e.message})`; }
    if (L.unread) { log('!! ' + L.unread); toast(L.unread, true); }
  },
  // the arms and undershirts the fit step picked per top; the stamp changes whenever a fit or refit rewrites them, so
  // the 3D view never shows a cached scene from before
  async loadMatch() {
    L.match = { m: {}, f: {} }; L.matchStamp = '';
    if (!S.output) return;
    for (const g of ['m', 'f']) {
      const m = await readShown(join(S.output, 'fit', `match_${g}.json`));
      if (!m) continue;
      try { L.match[g] = JSON.parse(m).tops || {}; } catch { }
      let h = 0; for (let i = 0; i < m.length; i++) h = (h * 31 + m.charCodeAt(i)) | 0;
      L.matchStamp += g + (h >>> 0).toString(36);
    }
    await this.loadShapes();
    if (L.dFrom === S.output) this.syncShapes();
  },
  // the shaped torsos (shapes_<g>.json)
  async loadShapes() {
    L.shapes = { m: [], f: [] };
    if (!S.output) return;
    for (const g of ['m', 'f']) {
      const t = await readShown(join(OUT.shaped(), `shapes_${g}.json`));
      try { L.shapes[g] = (t && JSON.parse(t).pieces) || []; } catch { }
    }
  },
  // a top's pick follows its shape: the fit may give a shape that was never exported another number
  syncShapes() {
    const moved = L.pieces.filter(p => { const id = dec(p).shape, r = id && (L.shapes[p.g] || []).find(x => x.id === id); return r && r.coll && dec(p).arm !== shapeKey(p.g, r); });
    for (const p of moved) { const r = L.shapes[p.g].find(x => x.id === dec(p).shape); edit([p], x => { x.arm = shapeKey(p.g, r); }, null); }
  },
  // runs after Analyse; an engine without the command (code 2) leaves the sample pieces in place, any other code is an
  // error
  async classify() {
    const path = join(OUT.jobs(), 'classify.json');
    const cfg = { genders: genders(), gta: S.gta, gameBuild: +S.gameBuild || 0, packs: await packsIn(), out: OUT.analyse() };
    const code = await engine('classify', ['classify', path], { path, text: JSON.stringify(cfg, null, 2) });
    if (code !== 0) log(code === 2 ? '-- classify: this engine cannot list pieces yet; the Library shows sample pieces' : `-- classify ended with code ${code}`);
    await this.load();
    return code === 2 ? 0 : code;
  },
  // one piece from one angle; null = show the picture instead
  async view(p, yaw, tex) {
    if (L.sample || !S.output) return null;
    const file = join(OUT.views(), p.key.replace(/:/g, '_'), `t${tex}_y${yaw}.webp`);
    const [have] = await call('exists', { paths: [file] });
    if (have) return fileUrl(file);
    await afterColourPics();
    if (RUN.going || L.viewBusy) return null;
    L.viewBusy = true;
    try {
      const path = join(OUT.jobs(), 'views.json');
      const g = p.g, cfg = { gender: g, gta: S.gta, gameBuild: +S.gameBuild || 0, packs: await packsIn(), poses: g === 'm' ? S.pictures.posesM : S.pictures.posesF,
        key: p.key, texture: tex, yaws: YAWS.map(y => y[0]), size: 768, out: OUT.views() };
      const code = await engine('views', ['views', path], { path, text: JSON.stringify(cfg, null, 2) });
      if (code !== 0) return null;
      const [made] = await call('exists', { paths: [file] });
      return made ? fileUrl(file) : null;
    } catch { return null; } finally { L.viewBusy = false; }
  },
  // the ped wearing the piece (and the torso picked for it) as one GLB; null = keep showing the picture
  // the top, the undershirt picked for it (from match_<g>.json) and the arms that go with that undershirt
  sceneWear(p, tex) {
    const d = dec(p), wear = [{ key: p.key, texture: tex, ...(d.repair ? { repair: true } : {}) }];
    if (!isTop(p)) return wear;
    const mt = matchOf(p) || {}, s = mt.s || {}, st = d.shirt || 'auto';
    const pair = st === 'tee' ? s.t : st === 'bu' ? s.b : st === 'crop' ? s.c : st === 'auto' && !mt.o ? (s.t || s.b) : null;
    if (d.arm && d.arm !== 'auto') wear.push({ key: d.arm, texture: 0 });
    else if (pair) { const arm = pair === s.t ? mt.ta : pair === s.c ? mt.ca : mt.ba; if (arm) wear.push({ key: pairKey(p.g, 3, arm), texture: 0 }); }
    else if (mt.a) wear.push({ key: pairKey(p.g, 3, mt.a), texture: 0 });
    if (pair) wear.push({ key: pairKey(p.g, 8, pair), texture: 0 });
    return wear;
  },
  sceneFile(p, tex, animated) { return S.output ? join(S.output, '_scene', this.sceneWear(p, tex).map(w => `${w.key}_t${w.texture}${w.repair ? '_r' : ''}`).join('+').replace(/[:|]/g, '_') + (isTop(p) && L.matchStamp ? '_' + L.matchStamp : '') + (animated ? '_anim' : '') + '.glb') : ''; },
  // animated: the skinned ped with one clip per ANIMS name, for checking clipping in motion
  async scene(p, tex, animated) {
    if (L.sample || !S.output || RUN.going || L.viewBusy) return null;
    const wear = this.sceneWear(p, tex), out = this.sceneFile(p, tex, animated);
    const [have] = await call('exists', { paths: [out] });
    if (have) return fileUrl(out);
    await afterColourPics();
    if (RUN.going || L.viewBusy) return null;
    return makeScene(p.g, scenePacks, wear, out, animated ? { animated: true, anims: ANIMS.slice(1).map(a => a[0]) } : {});
  },
  async import(sources, unclear) {
    if (L.sample && !S.output) {
      const added = sources.map((s, i) => samplePiece(L.pieces.length + i, s.split(/[\\/]/).pop() || 'added', '11', 'm'));
      L.pieces.push(...added);
      indexPieces();
      return { added: added.length, skipped: [], changed: [], fixable: 0, asNew: [], waiting: 0 };
    }
    const into = OUT.added(), path = join(OUT.jobs(), 'import.json');
    const code = await engine('import', ['import', path], { path, text: JSON.stringify({ sources, into, gender: 'auto', ...(unclear ? { unclear } : {}),
      duplicates: S.add.same, variants: S.add.colours, pending: OUT.waiting(), known: L.sample ? {} : Object.fromEntries(L.pieces.filter(p => p.pack !== 'game').map(p => [p.print, p.key])) }, null, 2) });
    if (code === 2) throw new Error('this engine cannot add clothing yet: update PureFX');
    if (code !== 0) throw new Error(`the engine ended with code ${code}`);
    let rep = { added: [], skipped: [] };
    const t = await call('readText', { path: join(into, 'import_report.json') });
    if (t) { try { rep = JSON.parse(t); } catch { } }
    if (!S.packs.includes(into)) { S.packs.push(into); save(); }
    // a new piece is told apart by its key (its place in the packs); one whose fingerprint is already here is a copy
    if (L.sample && (rep.added || []).length) { L.sample = false; L.pieces = []; }
    let copies = 0;
    for (const a of rep.added || []) {
      if (L.pieces.some(p => p.print === a.fingerprint)) copies++;
      if (!L.pieces.some(p => p.key === a.key)) L.pieces.push(fromClassify({ key: a.key, fingerprint: a.fingerprint, slot: a.slot, pack: into.split(/[\\/]/).pop(), finds: [] }));
    }
    indexPieces();
    for (const s of rep.skipped || []) log(`-- add clothing: skipped ${s.from}: ${s.reason}`);
    return { added: (rep.added || []).length, copies, skipped: rep.skipped || [], changed: rep.changed || [], fixable: rep.fixable || 0, asNew: rep.asNew || [], waiting: rep.waiting || 0 };
  },
  saveSoon() {
    if (L.sample || !L.dFrom) return;
    clearTimeout(this.t);
    this.t = setTimeout(() => this.flush().catch(notSaved), 300);
  },
  // writes a save that is still waiting, at once, into the folder the changes were read from
  async flush() {
    if (!this.t) return;
    clearTimeout(this.t); this.t = 0;
    await call('writeText', { path: join(L.dFrom, 'library.json'), text: JSON.stringify(D, null, 1) });
  },
};

const notSaved = e => toast('Could not save the Library: ' + e.message, true);
// a file the Library only shows: one that can't be read now is noted in the log and counts as missing
const readShown = path => call('readText', { path }).catch(e => { log('!! ' + e.message); return null; });

// a piece whose files its creator changed keeps its place under a new fingerprint (layoutdiff's "replaced" rows): its
// own edits move to the new entry, a copy's edits to the new entry's copies; returns how many pieces had edits to move
function moveReplaced(lib, rows) {
  let n = 0;
  for (const r of rows) {
    const old = lib.pieces[r.oldFingerprint]; if (!old) continue;
    let edits;
    if (old.key === r.key) {
      const { key, copies, ...own } = old; edits = own;
      const rest = Object.keys(copies || {});
      if (!rest.length) delete lib.pieces[r.oldFingerprint];
      else { const { [rest[0]]: next, ...others } = copies; lib.pieces[r.oldFingerprint] = { key: rest[0], ...next, ...(Object.keys(others).length ? { copies: others } : {}) }; }
    } else if (old.copies && old.copies[r.key]) {
      edits = old.copies[r.key]; delete old.copies[r.key];
      if (!Object.keys(old.copies).length) delete old.copies;
    } else continue;
    if (!Object.keys(edits).length) continue;
    const to = lib.pieces[r.newFingerprint];
    if (!to) lib.pieces[r.newFingerprint] = { key: r.key, ...edits };
    else if (to.key === r.key) Object.assign(to, edits);
    else (to.copies || (to.copies = {}))[r.key] = edits;
    n++;
  }
  return n;
}
function fromClassify(c) {
  const [g, coll, comp, draw] = String(c.key || '').split(':');
  const slot = String(comp || '').startsWith('p') ? comp : String(c.slot ?? comp);
  return { uid: c.key, print: c.fingerprint || c.key, key: c.key, g, coll: coll || '', slot, drawable: +draw, global: c.global ?? +draw, pack: c.pack || coll || '',
    textures: c.textures || 1, colours: c.colours || [], tags: c.tags || [], picture: c.picture ? fileUrl(c.picture) : null, finds: c.finds || [], art: null };
}

// ---- sample pieces (shown only while the engine can't list real ones; never saved)
function rnd(a) { return () => { a |= 0; a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
const ART_COL = ['#2c3038', '#6d4f3c', '#a23c3c', '#3e5c82', '#58702f', '#cbb99d', '#d6d6d4', '#202022', '#7c5ca6', '#c46b31', '#2e6f69', '#ddb944'];
const ART_NAME = ['grey', 'brown', 'red', 'blue', 'green', 'beige', 'white', 'black', 'purple', 'orange', 'green', 'yellow'];
const SAMPLE_PACKS = ['street_kit_2', 'urban_drip_m', 'winter_pack', 'gym_basics'];
function samplePiece(i, pack, slot, g, r = rnd(i * 31 + 7)) {
  const drawable = 4 + Math.floor(r() * 60), col = Math.floor(r() * ART_COL.length), textures = 1 + Math.floor(r() * 8);
  const colours = Array.from({ length: textures }, (_, t) => { const c = (col + t * 5) % ART_COL.length; return { texture: t, main: ART_COL[c], name: ART_NAME[c] }; });
  const v = Math.floor(r() * 4), sleeves = ['long sleeves', 'short sleeves', 'sleeveless'][Math.floor(r() * 3)];
  const tags = slot === '11' ? [sleeves, ...[['jacket', 'open front'], ['hood', 'hoodie'], [], ['sweater']][v]] : slot === '8' ? [sleeves] : slot === '4' ? [['jeans', 'joggers', 'cargo'][v % 3]] : [];
  return { uid: 'sample-' + i, print: 'sample-' + i, key: `${g}:${pack}:${slot}:${drawable}`, g, coll: pack, slot, drawable, global: 1000 + i, pack, textures, colours,
    tags, picture: null, finds: [], art: { col, v, kind: slot } };
}
function samplePieces() {
  const out = []; let i = 0;
  for (const [slot, n] of [['11', 28], ['8', 14], ['4', 18], ['6', 12], ['1', 8], ['p0', 10], ['9', 6], ['5', 6], ['p1', 6], ['7', 6], ['p6', 4]]) {
    for (const g of ['m', 'f']) for (let k = 0; k < (g === 'm' ? n : Math.ceil(n / 2)); k++) { const r = rnd(i * 31 + 7); out.push(samplePiece(i++, SAMPLE_PACKS[Math.floor(r() * 4)], slot, g, r)); }
  }
  const tops = out.filter(p => p.slot === '11' && p.g === 'm'), under = out.filter(p => p.slot === '8' && p.g === 'm'), pants = out.filter(p => p.slot === '4' && p.g === 'm');
  const find = (p, kind, reason, suggest, pack) => { if (pack) { p.pack = pack; p.key = `${p.g}:${pack}:${p.slot}:${p.drawable}`; } p.finds.push({ kind, reason, suggest, confidence: 0.8 }); };
  find(tops[3], 'job', 'pack lspd_uniforms, texture sheriff_badge_02', { job: 'police' }, 'lspd_uniforms');
  find(tops[12], 'job', 'texture lspd_patch_shoulder', { job: 'police' }, 'lspd_uniforms');
  find(tops[17], 'job', 'pack fd_station_kit, texture reflective_stripe', { job: 'fire' }, 'fd_station_kit');
  find(tops[24], 'duplicate', `same model and textures as Top ${tops[2].global}`, { sameAs: tops[2].key });
  find(under[4], 'wrongSlot', 'covers hips and legs', { slot: 4 }); under[4].art.kind = '4';
  find(under[9], 'wrongSlot', 'covers hips and legs', { slot: 4 }); under[9].art.kind = '4';
  for (const k of [5, 9, 14]) { find(pants[k], 'legless', 'legs left bare below the shorts', { addLegs: true }); pants[k].art.kind = 'shorts'; }
  find(out.find(p => p.slot === 'p0' && p.g === 'm'), 'empty', 'placeholder model (6 triangles)', { hide: true });
  // the game's own pieces: arms and undershirts the side panel offers, hidden in the grid unless Game clothing is on
  for (const [slot, n] of [['3', 8], ['8', 4], ['11', 4]]) for (let k = 0; k < n; k++) {
    const p = samplePiece(i++, 'game', slot, 'm'); p.key = `m:base:${slot}:${k}`; p.coll = ''; p.drawable = k; p.global = k; out.push(p);
  }
  return out;
}

// ================================================================= one piece: its saved decisions on top of what the engine found
// identical copies share one library.json entry (by fingerprint): its own edits belong to the piece named by its key,
// every other copy keeps its edits in copies[<key>]; when that piece is gone, the only copy left takes the entry over
function indexPieces() {
  L.keys = new Set(L.pieces.map(p => p.key));
  L.prints = new Map(); for (const p of L.pieces) L.prints.set(p.print, (L.prints.get(p.print) || 0) + 1);
}
const owns = (e, p) => e.key === p.key || (!L.keys.has(e.key) && L.prints.get(p.print) === 1);
const dec = p => { const e = D.pieces[p.print]; return !e ? {} : owns(e, p) ? e : (e.copies || {})[p.key] || {}; };
function record(p) {
  const e = D.pieces[p.print] || (D.pieces[p.print] = { key: p.key });
  if (owns(e, p)) { e.key = p.key; return e; }
  const c = e.copies || (e.copies = {});
  return c[p.key] || (c[p.key] = {});
}
function tidy(e) {
  const drop = o => { for (const k of Object.keys(o)) if (o[k] === undefined) delete o[k]; };
  drop(e);
  if (!e.copies) return;
  for (const [k, c] of Object.entries(e.copies)) { drop(c); if (!Object.keys(c).length) delete e.copies[k]; }
  if (!Object.keys(e.copies).length) delete e.copies;
}
const snapshot = ps => [...new Set(ps.map(p => p.print))].map(f => [f, clone(D.pieces[f])]);
const slotOf = p => dec(p).slot != null ? String(dec(p).slot) : p.slot;
const nameOf = p => dec(p).label || `${(SLOT[slotOf(p)] || [0, 0, 'Piece'])[2]} ${p.global ?? p.drawable}`;
const isHidden = p => !!dec(p).hidden, isRemoved = p => !!dec(p).removed;
const openFinds = p => p.finds.filter(f => !(dec(p).answers || {})[f.kind]);
const byUid = uid => L.pieces.find(p => p.uid === uid);

// ---- the undershirt under a top: Auto, the fitted T-shirt, the fitted button-up, or none (library.json "shirt")
const SHIRTS = [['auto', 'Auto'], ['tee', 'T-shirt'], ['bu', 'Button-up'], ['crop', 'Crop top'], ['none', 'None']];
const SHIRT_DONE = { auto: 'undershirt back on Auto', tee: 'T-shirt under it', bu: 'button-up under it', crop: 'crop top under it', none: 'no undershirt' };
const SHIRT_TAG = { tee: 'T-shirt', bu: 'Button-up', crop: 'Crop top', none: 'No undershirt' };
// the crop top is made for women's tops only
const shirtsFor = ps => SHIRTS.filter(([v]) => v !== 'crop' || ps.some(p => p.g === 'f'));
const isTop = p => slotOf(p) === '11';
// the collection as match_<g>.json writes it: the base game's is empty
const matchColl = p => p.coll === 'base' ? '' : p.coll.toLowerCase();
// the top's entry in match_<g>.json (made up for sample tops)
function matchOf(p) {
  if (L.sample) return p.global % 3 ? { a: ['', 14], s: { t: ['', 15], b: ['', 57] }, ta: ['', 14], ba: ['', 14] } : null;
  return (L.match[p.g] || {})[`${matchColl(p)}:${p.drawable}`] || null;
}
function fitted(p) { const s = (matchOf(p) || {}).s || {}; return { tee: !!s.t, bu: !!s.b, crop: !!s.c }; }
const pairKey = (g, slot, pair) => `${g}:${pair[0] || 'base'}:${slot}:${pair[1]}`;
function setShirt(ps, v) {
  const tops = ps.filter(isTop); if (!tops.length) return;
  edit(tops, x => { x.shirt = v === 'auto' ? undefined : v; }, `${tops.length === 1 ? nameOf(tops[0]) : tops.length + ' tops'}: ${SHIRT_DONE[v]}`);
}
// one top fitted again (arms and undershirts)
const canFit = () => REFIT_SAFE;
function fitButton(p, label) {
  const b = btn(label, 'play', () => { L.refit = p.key; runSteps(['refit']); });
  b.disabled = !canFit(p) || L.sample || !!job;
  return field('Fit', b, canFit(p) ? 'Finds the arms and the undershirts for this top again. Every other top stays as it is.' : 'Fitting this top comes with the next engine update.');
}
// ---------------------------------------------------------------- torso shaping
// the torso the top shows now: the Library's pick, else the automatic one
const torsoKey = p => (ADAPTER.sceneWear(p, L.tex).find(w => w.key.split(':')[2] === '3') || {}).key || null;
const shapeKey = (g, r) => r && r.coll ? `${g}:${r.coll}:3:${r.index}` : null;
const shapesOf = p => (L.shapes[p.g] || []).filter(r => r.top === p.key);
function shapeButton(p) {
  const b = btn('Shape this torso', 'fit', () => openShaper(p));
  b.disabled = L.sample || !!job || !torsoKey(p);
  return field('Torso', b, torsoKey(p) ? 'Reshape the arms and body under this top where they poke through or leave gaps.' : 'Run Shirts and arms first: this top has no torso yet.');
}
async function makeScene(g, packs, wear, out, extra) {
  L.viewBusy = true;
  try {
    const path = join(OUT.jobs(), 'scene.json');
    const cfg = { gender: g, gta: S.gta, gameBuild: +S.gameBuild || 0, packs: await packs(), poses: g === 'm' ? S.pictures.posesM : S.pictures.posesF,
      pose: 'idle', wear, fill: 'default', out, ...extra };
    if (await engine('scene', ['scene', path], { path, text: JSON.stringify(cfg, null, 2) }) !== 0) return null;
    const [made] = await call('exists', { paths: [out] });
    return made ? fileUrl(out) : null;
  } catch { return null; } finally { L.viewBusy = false; }
}
async function scenePacks() {
  const fit = ['m', 'f'].flatMap(g => ['purefx_torsos', 'purefx_torsos_f', 'purefx_shirts', 'purefx_shirts_f'].map(r => join(OUT.fit(g), r)));
  return [...await packsIn(), ...await existing(fit)];
}
async function shapeJob(kind, cfg) {
  const path = join(OUT.jobs(), `shape_${kind}.json`);
  return engine('shape', ['shape', kind, path], { path, text: JSON.stringify(cfg, null, 2) });
}
async function openShaper(p) {
  const key = torsoKey(p); if (!key) return;
  const main = document.querySelector('.main'), ov = el('div', 'shaper');
  const head = el('div', 'shaper-head'), side = el('div', 'shaper-side'), stage = el('div', 'shaper-stage');
  head.appendChild(txt(el('h2'), `Torso for ${nameOf(p)}`));
  const acts = el('div', 'row'); head.appendChild(acts);
  const note = txt(el('span', 'stage-note'), 'Getting the torso ready');
  stage.appendChild(note);
  ov.append(head, side, stage); main.appendChild(ov);
  let ed = null, saving = false;
  const esc = e => { if (e.key === 'Escape') { e.preventDefault(); cancel.click(); } };
  const close = () => { document.removeEventListener('keydown', esc); if (ed) ed.done(); ov.remove(); drawPanel(); };
  const cancel = btn('Cancel', null, () => {
    if (ed && ed.changed() && cancel.dataset.sure !== '1') { cancel.dataset.sure = '1'; txt(cancel.lastChild, 'Discard changes'); cancel.classList.add('danger'); setTimeout(() => { cancel.dataset.sure = ''; txt(cancel.lastChild, 'Cancel'); cancel.classList.remove('danger'); }, 3000); return; }
    close();
  });
  const save = btn('Save', 'check', async () => {
    if (!ed || saving) return;
    saving = true; const t = setTimeout(() => save.classList.add('busy'), 300);
    try {
      const file = join(OUT.shaped(), 'edit_now.json');
      await call('writeText', { path: file, text: JSON.stringify(ed.json()) });
      const code = await shapeJob('save', { gta: S.gta, gameBuild: +S.gameBuild || 0, packs: await scenePacks(), edit: file, top: p.key, fit: OUT.fit(p.g),
        layout: OUT.layout(), out: OUT.shaped(), template: join(OUT.gamedata(), 'tex_' + p.g, 'template.ymt') });
      if (code !== 0) { toast('The torso was not saved. The log says why.', true); return; }
      await ADAPTER.loadShapes();
      const row = shapesOf(p).sort((a, b) => b.id.localeCompare(a.id, undefined, { numeric: true }))[0];
      const k = shapeKey(p.g, row);
      edit([p], x => { x.shape = row.id; if (k) x.arm = k; }, k ? `${nameOf(p)}: shaped torso saved` : null);
      if (!k) toast('Saved. It goes in at the next Shirts and arms run.');
      close();
    } finally { clearTimeout(t); save.classList.remove('busy'); saving = false; }
  }, 'primary');
  save.title = 'Ctrl+S';
  acts.append(cancel, save);
  while ((RUN.going || L.viewBusy || PIC.run) && ov.isConnected) await new Promise(r => setTimeout(r, 200));
  if (!ov.isConnected) return;
  const url = await ADAPTER.scene(p, L.tex, true);
  const out = join(OUT.shaped(), `mesh_${key.replace(/[:|]/g, '_')}.json`);
  const got = url && await shapeJob('mesh', { gta: S.gta, gameBuild: +S.gameBuild || 0, packs: await scenePacks(), key, shaped: OUT.shaped(), out }) === 0;
  const mesh = got ? JSON.parse(await call('readText', { path: out }) || 'null') : null;
  if (!ov.isConnected) return;
  if (!mesh || !(await window.PFX3D.show(stage, url, () => ov.isConnected))) { txt(note, 'The torso could not be loaded. The log says why.'); return; }
  ed = window.PFX3D.edit(stage, mesh, { save: () => save.click(), notify: m => toast(m) });
  if (!ed) { txt(note, 'This torso can\'t be shaped in the 3D view.'); return; }
  side.appendChild(ed.bar);
  document.addEventListener('keydown', esc);
}
// ---------------------------------------------------------------- report a problem
// one zip with everything support needs to fix a broken piece: its model and textures (found by the engine the way the
// 3D view finds them), its pack's collection files, its notes, the log of the step that flagged it, the versions and the
// system check. Discord's upload limit without Nitro: their File Attachments FAQ.
const DISCORD_FREE_MB = 20;
const STEP_JOBS = { analyse: /^(analyse|classify)/, optimise: /^optimise/, shirts: /^(fit|refit)/, gloves: /^(gloves|arms without hands|women's glove list)/, pictures: /^(glove )?pictures/, merge: /^add packs/, import: /^import/ };
async function stepLog(src) {
  const t = (await call('readText', { path: join(OUT.jobs(), 'log.txt') }) || logLines.join('\n')).split('\n');
  const starts = t.map((l, i) => [l, i]).filter(([l]) => l.startsWith('-- ')).map(([l, i]) => ({ i, name: l.replace(/^-- \S+ /, '') }));
  const want = STEP_JOBS[src], at = want ? [...starts].reverse().find(s => want.test(s.name)) : null;
  const from = at ? at.i : Math.max(0, t.length - 300), to = at ? ((starts.find(s => s.i > at.i) || {}).i ?? t.length) : t.length;
  return t.slice(Math.max(from, to - 400), to).join('\n');
}
async function reportProblem(key, box) {
  if (!S.output || RUN.going) { toast(RUN.going ? 'Wait until the running step ends.' : 'Pick an output folder first.', true); return; }
  await afterColourPics();
  const d = new Date(), two = n => String(n).padStart(2, '0');
  const stamp = `${d.getFullYear()}${two(d.getMonth() + 1)}${two(d.getDate())}-${two(d.getHours())}${two(d.getMinutes())}${two(d.getSeconds())}`;
  const out = join(OUT.reports(), `${key.replace(/[:|]/g, '_')}-${stamp}.zip`);
  const p = L.pieces.find(x => x.key === key), notes = (await loadFlags()).filter(f => f.key === key);
  const src = (notes[notes.length - 1] || {}).src;
  const texts = {
    'problems.json': JSON.stringify({ library: p ? p.finds : [], notes: notes.map(f => ({ step: f.src, reason: f.reason, result: f.result })) }, null, 1),
    'log.txt': await stepLog(src),
    'versions.json': JSON.stringify({ app: ENV ? ENV.version : '', step: src || null }),
    'system.json': JSON.stringify(typeof SYSINFO !== 'undefined' ? SYSINFO : {}, null, 1),
  };
  const path = join(OUT.jobs(), 'problemzip.json');
  const code = await engine('problem report', ['problemzip', path], { path, text: JSON.stringify({ gta: S.gta, gameBuild: +S.gameBuild || 0, packs: await scenePacks(), key, out, texts }, null, 1) });
  if (code !== 0) { toast('The report was not made. The log says why.', true); return; }
  const f = (await call('listDir', { path: OUT.reports() })).find(x => out.endsWith(x.name));
  const mb = f ? f.size / 1048576 : 0;
  await call('showFile', { path: out }).catch(() => 0);
  const r = el('div', 'hint');
  r.appendChild(txt(el('span'), mb > DISCORD_FREE_MB
    ? `This file is ${mb.toFixed(1)} MB, over Discord's ${DISCORD_FREE_MB} MB limit without Nitro. Ask in the PureFX Discord support channel how to send it.`
    : 'Send this file in the PureFX Discord support channel.'));
  r.appendChild(linkBtn('discord'));
  const x = el('button', 'btn icon', ic('close')); x.title = 'Hide'; x.setAttribute('aria-label', 'Hide'); x.onclick = () => r.remove(); r.appendChild(x);
  box.querySelectorAll(':scope > .hint').forEach(h => h.remove());
  box.prepend(r);
}
const reportButton = (key, box) => { const b = btn('Report a problem', null, () => reportProblem(key, box()), 'small'); b.disabled = L.sample || !!job; return b; };
function shirtMenu(ps, anchor, at) {
  const tops = ps.filter(isTop), one = tops.length === 1, cur = one ? dec(tops[0]).shirt || 'auto' : null;
  const f = one ? fitted(tops[0]) : { tee: true, bu: true, crop: tops.some(t => t.g === 'f') };
  const items = SHIRTS.filter(([v]) => v === 'auto' || v === 'none' || f[v]).map(([v, l]) => ({ label: l, sel: cur === v, onPick: () => setShirt(tops, v) }));
  if (one && !f.tee && !f.bu) items.push({ sep: true }, { label: 'Fit a T-shirt', sub: canFit(tops[0]) ? '' : 'comes with the next engine update', onPick: () => { if (canFit(tops[0]) && !L.sample) { L.refit = tops[0].key; runSteps(['refit']); } } });
  showMenu(items, anchor, at);
}
const clone = o => o ? JSON.parse(JSON.stringify(o)) : undefined;

// every edit: changes show at once, save after, and can be undone (Ctrl+Z or the Undo in the message)
function edit(ps, change, msg) {
  if (!ps.length) return;
  const before = snapshot(ps);
  for (const p of ps) { change(record(p), p); tidy(D.pieces[p.print]); }
  L.undo.push({ before, uids: ps.map(p => p.uid), msg });
  if (L.undo.length > 100) L.undo.shift();
  ADAPTER.saveSoon();
  afterEdit(ps);
  if (msg) toast(msg, false, undoLast);
}
function undoLast() {
  const u = L.undo.pop(); if (!u) return;
  for (const [f, e] of u.before) { if (e) D.pieces[f] = e; else delete D.pieces[f]; }
  ADAPTER.saveSoon();
  afterEdit(u.uids.map(byUid).filter(Boolean));
  toast('Undone: ' + (u.msg || 'last change'));
}
function afterEdit(ps) {
  updateBadge();
  // a piece that left the grid (moved, removed) or came back into it (Undo) redraws the grid; others patch their tile
  const inGrid = p => !!document.querySelector(`.tile[data-uid="${CSS.escape(p.uid)}"]`);
  if (page === 'library') { if (ps.some(p => inGrid(p) !== passes(p))) redrawGrid(); else for (const p of ps) patchTile(p); drawSlots(); }
  if (page === 'problems' && L.ptab === 'needs') drawNeeds();
  if (L.open && ps.some(p => p.uid === L.open)) drawPanel();
}

// ================================================================= placeholder art (sample pieces, and a picture that failed)
const DARK = 'rgba(0,0,0,0.24)', LIGHT = 'rgba(255,255,255,0.55)';
const GLYPH = {
  '11': 'M30 22l12-6q8 7 16 0l12 6 18 18-10 10-8-7v44H30V43l-8 7-10-10z', '8': 'M35 18l9-2q6 7 12 0l9 2 5 12-6 4v52H36V34l-6-4z',
  '4': 'M31 14h38l4 74H56l-6-46-6 46H27z', shorts: 'M29 24h42l4 40H55l-5-22-5 22H25z', '6': 'M14 64q0-16 14-16l14 4q14 6 30 8 16 2 16 12v6H14z',
  '1': 'M30 34q0-22 20-22t20 22v34q0 20-20 20T30 68z', p0: 'M22 60q0-30 28-30t28 30zM70 56l20 5v7H22v-8z', '9': 'M30 16h14l6 12 6-12h14l6 18v52H24V34z',
  '5': 'M24 40h52l4 46H20z', p1: 'M20 52a13 13 0 1 0 26 0a13 13 0 1 0-26 0M54 52a13 13 0 1 0 26 0a13 13 0 1 0-26 0', '7': 'M28 24q22 56 44 0',
  p6: 'M42 12h16v24H42zM42 64h16v24H42zM33 50a17 17 0 1 0 34 0a17 17 0 1 0-34 0',
};
function glyph(p, kindOverride, tex = 0) {
  const a = p.art || { col: 0, v: -1, kind: slotOf(p) };
  const kind = kindOverride || a.kind, c = p.art ? ((p.colours || [])[tex] || {}).main || ART_COL[a.col % ART_COL.length] : 'rgba(255,255,255,0.16)';
  const d = GLYPH[kind] || GLYPH['11'];
  let extra = '';
  if (kind === '11' && a.v === 0) extra = `<path d="M50 20v67" stroke="${DARK}" stroke-width="1.6"/>`;
  if (kind === '11' && a.v === 1) extra = `<path fill="${DARK}" stroke="none" d="M38 66h24v10H38z"/>`;
  if (kind === '11' && a.v === 2) extra = `<path d="M19 33l-6 6M24 38l-6 6M81 33l6 6M76 38l6 6" stroke="${LIGHT}" stroke-width="2.4"/>`;
  const stroked = kind === 'p1' || kind === '7';
  return `<svg viewBox="0 0 100 100" aria-hidden="true"><path d="${d}" ${stroked ? `fill="none" stroke="${c}" stroke-width="5"` : `fill="${c}" stroke="none"`}/>${extra}</svg>`;
}
// one colour version's picture: Item pictures saves <comp>_<nnn>_<a|b|c...>.webp per colour; the first colour's
// picture stands in when that one wasn't made (data-alt, swapped in by the image error handler)
function picHTML(p, tex = 0) {
  if (!p.picture) return glyph(p, null, tex);
  const src = tex && /_a\.webp$/.test(p.picture) ? p.picture.replace(/_a\.webp$/, `_${String.fromCharCode(97 + tex)}.webp`) : p.picture;
  return `<img loading="lazy" alt="" src="${esc(src)}"${src !== p.picture ? ` data-alt="${esc(p.picture)}"` : ''}>` + glyph(p);
}
// the sample panel: the piece on a grey ped, turned by the angle
function figure(p, yaw) {
  const a = p.art || { col: 0, v: -1, kind: slotOf(p) }, c = ART_COL[a.col % ART_COL.length], k = a.kind, back = yaw === 180;
  const sx = { 0: 1, 180: 1, 90: 0.52, 45: 0.8 }[yaw];
  const legsGone = k === 'shorts' && !dec(p).addLegs;
  const body = `<g fill="var(--mannequin)" stroke="none"><circle cx="60" cy="24" r="13"/><path d="M54 35h12v10H54z"/><path d="M38 44h44l4 66H34z"/><path d="M38 46l-12 6-8 66 10 2 8-48z"/><path d="M82 46l12 6 8 66-10 2-8-48z"/>` +
    (legsGone ? `<path d="M35 108h50l-1 44H64l-4-18-4 18H36z"/>` : `<path d="M35 108h50l-2 94H64l-4-70-4 70H37z"/>`) + `</g>` +
    (legsGone ? `<path d="M37 152l1 50h18l4-60 4 60h19l1-50" fill="none" stroke="rgba(255,255,255,0.3)" stroke-width="1.2" stroke-dasharray="3 3"/>` : '');
  const G = {
    '11': `<path fill="${c}" d="M36 42h48l14 12 4 40-12 2-5-24 1 44H34l1-44-5 24-12-2 4-40z"/>` + (!back && a.v === 0 ? `<path d="M60 44v72" stroke="${DARK}" stroke-width="1.2"/>` : ''),
    '8': `<path fill="${c}" d="M42 44h36l3 68H39z"/>`, '4': `<path fill="${c}" d="M34 106h52l-2 98H64l-4-70-4 70H36z"/>`, shorts: `<path fill="${c}" d="M34 106h52l-1 44H63l-3-22-3 22H35z"/>`,
    '6': `<path fill="${c}" d="M36 196h20v10H31q0-8 5-10zM64 196h20q5 2 5 10H64z"/>`, '1': `<path fill="${c}" d="M47 24q0-14 13-14t13 14v10q0 7-13 7t-13-7z"/>`,
    p0: `<path fill="${c}" d="M46 20q0-12 14-12t14 12zM44 18h40v4H44z"/>`, '9': `<path fill="${c}" d="M40 46h40l2 50H38z"/>`, '5': `<path d="M40 46l40 50" stroke="${c}" stroke-width="4"/><rect x="74" y="88" width="20" height="18" rx="3" fill="${c}"/>`,
    p1: `<rect x="50" y="20" width="20" height="6" rx="2" fill="${c}"/>`, '7': `<path d="M50 42q10 16 20 0" fill="none" stroke="${c}" stroke-width="2.4"/>`, p6: `<rect x="17" y="108" width="10" height="8" rx="2" fill="${c}"/>`,
  };
  return `<svg viewBox="0 0 120 212" role="img" aria-label="${esc(nameOf(p))} on the ped"><g stroke="none" transform="translate(60 0) scale(${sx} 1) translate(-60 0)">${body}${G[k] || ''}</g></svg>`;
}

// ================================================================= the Library screen
const colourNames = p => new Set((p.colours || []).map(c => c.name));
// search words for the engine's tags: names rarely say what a piece is, so a word also finds the measured tag
// ("hoodie" finds every top with a hood, "jacket" every open front); "crop" already finds "cropped"
const ALSO = { hoodie: ['hood'], hoody: ['hoodie', 'hood'], jacket: ['open front'], tee: ['t-shirt'], tshirt: ['t-shirt'],
  jumper: ['sweater'], trousers: ['pants'], parka: ['coat'], gilet: ['vest'], sunglasses: ['glasses'], tank: ['tank top', 'sleeveless'] };
const wordsOf = w => { const one = w.length > 3 && w.endsWith('s') ? w.slice(0, -1) : null; return [w, ...(ALSO[w] || []), ...(one ? [one, ...(ALSO[one] || [])] : [])]; };
// the colour version a tile shows: the one the colour filter or a colour word in the search asks for, else the first
function shownTex(p) {
  const want = L.f.colour || L.q.toLowerCase().split(/\s+/).find(w => COLOUR_NAMES.has(w));
  const c = want && (p.colours || []).find(x => x.name === want);
  return c ? c.texture : 0;
}
// every word must match: a colour word ("red") matches a colour of the piece, any other word its name, type, number, key or pack
function matches(p, q) {
  const words = q.trim().toLowerCase().split(/\s+/).filter(Boolean);
  if (!words.length) return true;
  const text = `${nameOf(p)} ${p.tags.join(' | ')} ${p.global} ${p.key} ${p.pack}`.toLowerCase(), cols = colourNames(p);
  return words.every(w => COLOUR_NAMES.has(w) ? cols.has(w) : wordsOf(w).some(x => text.includes(x)));
}
const typeName = t => t[0].toUpperCase() + t.slice(1);
// the types (engine tags) of the pieces in this slot, most common first; a type the slot doesn't have is cleared
function drawTypes() {
  const box = $('libType'); if (!box) return;
  const n = new Map();
  for (const p of L.pieces) if (p.g === L.g && slotOf(p) === L.slot && !isRemoved(p) && (p.pack !== 'game' || L.f.game)) for (const t of p.tags) n.set(t, (n.get(t) || 0) + 1);
  if (L.f.tag && !n.has(L.f.tag)) L.f.tag = '';
  box.replaceChildren();
  box.hidden = !n.size;
  if (!n.size) return;
  const types = [...n].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0])).map(([t]) => [t, typeName(t)]);
  box.appendChild(dropdown([['', 'Any type'], ...types], null, v => { L.f.tag = v; L.shown = PAGE_SIZE; redrawGrid(); }, L.f.tag));
}
function passes(p) {
  const d = dec(p);
  if (p.g !== L.g || slotOf(p) !== L.slot) return false;
  if (p.pack === 'game' && !L.f.game) return false;
  if (L.f.removed ? !d.removed : d.removed) return false;
  if (L.f.pack !== 'all' && p.pack !== L.f.pack) return false;
  if (L.f.check && !openFinds(p).length) return false;
  if (L.f.job && !d.job) return false;
  if (L.f.hidden && !d.hidden) return false;
  if (L.f.colour && !colourNames(p).has(L.f.colour)) return false;
  if (L.f.tag && !p.tags.includes(L.f.tag)) return false;
  return matches(p, L.q);
}
const shownList = () => L.pieces.filter(passes);
function tileHTML(p) {
  const d = dec(p), tags = [d.job ? JOBNAME[d.job] : '', d.hidden ? 'Hidden' : '', d.removed ? 'Removed' : ''].filter(Boolean);
  return `<button class="tile${d.hidden ? ' hid' : ''}${d.removed ? ' gone' : ''}${L.open === p.uid ? ' sel' : ''}${L.picked.has(p.uid) ? ' picked' : ''}" data-uid="${esc(p.uid)}">` +
    `<span class="art">${picHTML(p, shownTex(p))}${isTop(p) ? `<span class="shirt${d.shirt ? ' set' : ''}" data-shirt="${esc(p.uid)}" title="Undershirt">${esc(SHIRT_TAG[d.shirt] || 'Undershirt')}</span>` : ''}</span><span class="tn">${esc(nameOf(p))}</span><span class="tm">${esc(d.label ? `${p.pack} · ${p.global}` : p.pack)}</span>` +
    (tags.length ? `<span class="tags">${tags.map(t => `<span class="tag">${esc(t)}</span>`).join('')}</span>` : '') +
    (openFinds(p).length ? '<i class="fl" title="Needs a check"></i>' : '') + `<i class="pick">${ic('check')}</i></button>`;
}
// the first colour's picture of every piece Item pictures made, so tiles show them without a new Analyse
async function attachPictures(dir) {
  const byKey = new Map(L.pieces.map(p => [p.key, p]));
  for (const g of ['m', 'f']) {
    let rows = [];
    try { rows = JSON.parse(await call('readText', { path: join(dir, `pictures_${g}.json`) }) || '[]'); } catch { }
    for (const r of rows) {
      const cat = CAT[r.component];
      if (!cat || r.texture !== 0) continue;
      const p = byKey.get(`${r.gender}:${r.collection}:${r.component.startsWith('p_') ? 'p' + cat[1] : cat[1]}:${r.drawable}`);
      if (p) p.picture = fileUrl(join(dir, r.file));
    }
  }
}
// ---------------------------------------------------------------- colour pictures made on demand
// with a colour filter (or a colour word) on, tiles show that colour's version; a picture missing for it is made in the
// background for the tiles on screen (and about a row below), a batch at a time, and put into its tile when it lands
const PIC = { want: [], have: new Set(), failed: new Set(), run: null, stopped: false };
const PIC_BATCH = 40;
const reEsc = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
function picFile(p, tex) {
  if (!p.picture || !tex) return null;
  const f = decodeURIComponent(p.picture.split('/file/')[1] || '');
  return /_a\.webp$/.test(f) ? f.replace(/_a\.webp$/, `_${String.fromCharCode(97 + tex)}.webp`) : null;
}
function onScreenTiles() {
  const g = $('libGrid'); if (!g) return [];
  const tiles = [...g.querySelectorAll('.tile')], row = tiles.length ? tiles[0].getBoundingClientRect().height : 0, end = innerHeight + row * 1.2;
  return tiles.filter(t => { const r = t.getBoundingClientRect(); return r.bottom > 0 && r.top < end; });
}
let picT = 0;
function wantColourPics() { clearTimeout(picT); picT = setTimeout(findColourPics, 250); }
async function findColourPics() {
  if (L.sample || !S.output || page !== 'library') { PIC.want = []; return; }
  const list = [];
  for (const t of onScreenTiles()) {
    const p = byUid(t.dataset.uid); if (!p) continue;
    const tex = shownTex(p), file = picFile(p, tex);
    if (file && !PIC.have.has(file) && !PIC.failed.has(file)) list.push({ p, tex, file });
  }
  if (list.length) {
    const ex = await call('exists', { paths: list.map(x => x.file) });
    list.forEach((x, i) => { if (ex[i]) PIC.have.add(x.file); });
  }
  PIC.want = list.filter(x => !PIC.have.has(x.file));
  pumpColourPics();
}
function swapPic(x) {
  const img = document.querySelector(`.tile[data-uid="${CSS.escape(x.p.uid)}"] .art img`); if (!img || shownTex(x.p) !== x.tex) return;
  delete img.dataset.alt; img.classList.remove('gone'); img.src = fileUrl(x.file);
}
async function pumpColourPics() {
  if (PIC.run || RUN.going || L.viewBusy || !PIC.want.length || document.querySelector('.shaper')) return;
  const batch = PIC.want.slice(0, PIC_BATCH), g = batch[0].p.g;
  const parts = batch.filter(x => x.p.g === g).map(x => { const [, coll, comp, n] = x.file.replace(/\\/g, '/').match(/\/([^/]+)\/([a-z_]+)_(\d+)_[a-z]\.webp$/i) || []; return { x, key: `${g}:${coll}:${comp}:${+n}`, comp, letter: String.fromCharCode(97 + x.tex) }; }).filter(k => k.comp);
  PIC.stopped = false;
  // each picture goes into its tile as soon as its file is there, not when the whole batch is done
  const landed = async () => {
    const left = parts.filter(k => !PIC.have.has(k.x.file)); if (!left.length) return;
    const ex = await call('exists', { paths: left.map(k => k.x.file) });
    left.forEach((k, i) => { if (ex[i]) { PIC.have.add(k.x.file); swapPic(k.x); } });
  };
  const watch = setInterval(landed, 1000);
  PIC.run = (async () => {
    const path = join(OUT.jobs(), 'colour_pictures.json');
    const cfg = { gender: g, gta: S.gta, packs: await picturePacks(), vanilla: !!S.pictures.vanilla, gameBuild: +S.gameBuild || 0, poses: g === 'm' ? S.pictures.posesM : S.pictures.posesF,
      out: OUT.pictures(), size: +S.pictures.size, ssaa: +S.pictures.ssaa || 2, quality: +S.pictures.quality, kinds: [...new Set(parts.map(k => k.comp))],
      only: `^(${parts.map(k => reEsc(k.key)).join('|')})$`, pick: parts.map(k => `${k.key}:${k.letter}`), load: S.load };
    const code = await engine('colour pictures', ['pictures', path], { path, text: JSON.stringify(cfg, null, 1) });
    await landed();
    if (code === 0 && !PIC.stopped) for (const k of parts) if (!PIC.have.has(k.x.file)) PIC.failed.add(k.x.file);
  })();
  try { await PIC.run; } catch { } finally { clearInterval(watch); PIC.run = null; }
  PIC.want = PIC.want.filter(x => !PIC.have.has(x.file) && !PIC.failed.has(x.file));
  if (!PIC.stopped) pumpColourPics();
}
document.addEventListener('scroll', () => { if (page === 'library') wantColourPics(); }, true);
// a step run, a side view or a 3D scene goes first: the running batch is stopped (steps) or waited for (views)
async function stopColourPics() { PIC.want = []; if (!PIC.run) return; PIC.stopped = true; await call('cancelJob').catch(() => 0); await PIC.run.catch(() => 0); }
const afterColourPics = () => PIC.run ? PIC.run.catch(() => 0) : null;
function patchTile(p) { const t = document.querySelector(`.tile[data-uid="${CSS.escape(p.uid)}"]`); if (t) { if (passes(p)) t.outerHTML = tileHTML(p); else t.remove(); } }
function redrawGrid() {
  const g = $('libGrid'); if (!g) return;
  const list = shownList();
  g.innerHTML = list.length ? list.slice(0, L.shown).map(tileHTML).join('') : `<div class="empty-box">${L.pieces.some(p => p.g === L.g && slotOf(p) === L.slot) ? 'Nothing matches. Clear the search or a filter.' : 'No pieces in this slot.'}</div>`;
  if (list.length > L.shown) { const m = btn(`Show ${Math.min(PAGE_SIZE, list.length - L.shown)} more of ${list.length - L.shown}`, null, () => { L.shown += PAGE_SIZE; redrawGrid(); }); m.style.gridColumn = '1 / -1'; g.appendChild(m); }
  drawBulk();
  wantColourPics();
}
function drawSlots() {
  const box = $('libSlots'); if (!box) return;
  const count = {}; for (const p of L.pieces) if (p.g === L.g && !isRemoved(p) && (p.pack !== 'game' || L.f.game)) count[slotOf(p)] = (count[slotOf(p)] || 0) + 1;
  if (!count[L.slot]) { const first = SLOTS.find(s => count[s[0]]); if (first && !L.pieces.some(p => p.g === L.g && slotOf(p) === L.slot)) L.slot = first[0]; }
  box.innerHTML = '<i class="glide"></i>';
  for (const [k, l] of SLOTS) {
    if (!count[k] && k !== L.slot) continue;
    const b = el('button', k === L.slot ? 'is-active' : '', `<span>${esc(l)}</span><small class="num">${(count[k] || 0).toLocaleString()}</small>`);
    b.onclick = () => { if (k === L.slot) return; L.slot = k; L.shown = PAGE_SIZE; L.picked.clear(); closePanel(); box.querySelectorAll('button').forEach(x => x.classList.toggle('is-active', x === b)); glide(box, b, true); drawTypes(); redrawGrid(); };
    box.appendChild(b);
  }
  requestAnimationFrame(() => glide(box, box.querySelector('.is-active'), false));
  drawTypes();
}
function sampleBanner(what) { const b = el('div', 'banner info'); b.appendChild(txt(el('b'), 'Sample pieces')); b.appendChild(txt(el('p'), `${what} Your own clothing shows here once Analyse has listed it. Changes to sample pieces are not saved.`)); return b; }

function unreadBanner() { const b = el('div', 'banner'); b.appendChild(txt(el('p'), L.unread)); return b; }

function renderLibrary(p) {
  const body = el('div', 'page-body'); p.appendChild(body);
  if (L.unread) body.appendChild(unreadBanner());
  if (L.sample) body.appendChild(sampleBanner('These are made up, so you can try the Library.'));
  if (!L.sample && !L.pieces.length) {
    const c = card('No clothing yet');
    c.appendChild(note('Pick your GTA V folder and your clothing packs under Project, then run Analyse. Your clothing shows here after that. You can also drop clothing files on this window.'));
    c.appendChild(btn('Go to Project', 'folder', () => go('project'), 'primary'));
    body.appendChild(c);
    return;
  }
  const head = el('div', 'lib-head'); body.appendChild(head);
  const slots = el('div', 'slots'); slots.id = 'libSlots'; head.appendChild(slots);
  const tools = el('div', 'tools'); head.appendChild(tools);
  const sr = el('label', 'search', ic('search')); const q = el('input', 'input'); q.id = 'libQ'; q.placeholder = 'Search, like "red hoodie"'; q.value = L.q; sr.appendChild(q); tools.appendChild(sr);
  q.oninput = () => { L.q = q.value; L.shown = PAGE_SIZE; redrawGrid(); };
  const packs = [...new Set(L.pieces.map(x => x.pack))].filter(x => x !== 'game').sort();
  const pd = dropdown([['all', 'All packs'], ...packs.map(x => [x, x])], null, v => { L.f.pack = v; redrawGrid(); }, L.f.pack); pd.classList.add('packdd'); tools.appendChild(pd);
  const ty = el('div', 'typedd'); ty.id = 'libType'; tools.appendChild(ty);
  for (const [k, l] of [['check', 'Needs a check'], ['job', 'Job clothing'], ['hidden', 'Hidden'], ['removed', 'Removed'], ['game', 'Game clothing']]) {
    const c = el('button', 'chip' + (L.f[k] ? ' on' : ''), l); c.onclick = () => { L.f[k] = !L.f[k]; c.classList.toggle('on', L.f[k]); L.shown = PAGE_SIZE; if (k === 'game') drawSlots(); redrawGrid(); }; tools.appendChild(c);
  }
  tools.appendChild(seg([['m', 'Male'], ['f', 'Female']], () => { }, v => { L.g = v; L.picked.clear(); closePanel(); drawSlots(); redrawGrid(); }, false, L.g));
  const row2 = el('div', 'tools'); head.appendChild(row2);
  const cols = el('div', 'colours'); row2.appendChild(cols);
  for (const [name, hex] of COLOURS) {
    const b = el('button', 'cdot' + (L.f.colour === name ? ' on' : '')); b.style.background = hex; b.title = name; b.setAttribute('aria-label', 'Only ' + name);
    b.onclick = () => { L.f.colour = L.f.colour === name ? '' : name; cols.querySelectorAll('.cdot').forEach(x => x.classList.toggle('on', x === b && !!L.f.colour)); L.shown = PAGE_SIZE; redrawGrid(); };
    cols.appendChild(b);
  }
  row2.appendChild(Object.assign(el('span'), { style: 'flex:1' }));
  row2.appendChild(btn('Select all shown', null, selectAllShown));
  const add = btn('Add clothing', 'plus', e => {
    e.stopPropagation();
    const pick = async (cmd, more) => { const r = await call(cmd, { title: 'Clothing to add', many: true, ...more }); if (r && r.length) addClothing(r); };
    showMenu([{ label: 'Files or archives', onPick: () => pick('pickFile', { ext: CLOTHING_FILES, extName: 'Clothing' }) }, { label: 'Folders', onPick: () => pick('pickFolder') }], add);
  });
  row2.appendChild(add);
  if (CMP.rows.length) body.appendChild(waitingBar());
  if (L.unclear) body.appendChild(unclearBar());
  const grid = el('div', 'grid'); grid.id = 'libGrid'; body.appendChild(grid);
  const bulk = el('div'); bulk.id = 'bulkbox'; p.appendChild(bulk);
  grid.onclick = e => {
    const sh = e.target.closest('[data-shirt]'); if (sh) { e.stopPropagation(); shirtMenu(targets(sh.dataset.shirt), sh); return; }
    const t = e.target.closest('.tile'); if (!t || e.target.closest('.tn-edit')) return;
    const uid = t.dataset.uid;
    if (e.ctrlKey || e.metaKey) { L.picked.has(uid) ? L.picked.delete(uid) : L.picked.add(uid); L.last = uid; patchTile(byUid(uid)); drawBulk(); return; }
    if (e.shiftKey && L.last) {
      const ids = shownList().map(x => x.uid), a = ids.indexOf(L.last), b = ids.indexOf(uid);
      if (a >= 0 && b >= 0) { for (let i = Math.min(a, b); i <= Math.max(a, b); i++) L.picked.add(ids[i]); redrawGrid(); return; }
    }
    if (L.picked.size) { L.picked.clear(); redrawGrid(); }
    L.last = uid; openPanel(uid);
  };
  grid.ondblclick = e => { const t = e.target.closest('.tile .tn'); if (t) renameInline(t.closest('.tile').dataset.uid); };
  grid.oncontextmenu = e => { const t = e.target.closest('.tile'); if (!t) return; e.preventDefault(); pieceMenu(t.dataset.uid, { x: e.clientX, y: e.clientY }); };
  drawSlots(); redrawGrid();
  if (L.open) requestAnimationFrame(() => drawPanel());
}

// select every piece the filters show (a colour or a pack filter first selects by colour or by pack)
function selectAllShown() { for (const p of shownList()) L.picked.add(p.uid); L.shown = Math.max(L.shown, L.picked.size); redrawGrid(); }

// ---- right-click: the same actions as the panel; on a picked piece they apply to every picked piece
function targets(uid) { return L.picked.has(uid) && L.picked.size > 1 ? [...L.picked].map(byUid).filter(Boolean) : [byUid(uid)]; }
function pieceMenu(uid, at) {
  const ps = targets(uid), one = ps.length === 1, p = ps[0], d = dec(p);
  const what = one ? nameOf(p) : `${ps.length} pieces`;
  showMenu([
    ...(one ? [{ label: 'Open', onPick: () => openPanel(uid) }, { label: 'Rename', kc: 'F2', onPick: () => renameInline(uid) }] : []),
    { heading: 'Job clothing' },
    { chips: JOBS.map(([v, l]) => ({ label: l, sel: one && (d.job || '') === v, onPick: () => edit(ps, x => { x.job = v || undefined; }, `${what}: ${v ? l.toLowerCase() : 'no job'}`) })) },
    ...(ps.some(isTop) ? [{ heading: 'Undershirt' }, { chips: shirtsFor(ps).filter(([v]) => !one || v === 'auto' || v === 'none' || fitted(p)[v]).map(([v, l]) => ({ label: l, sel: one && (d.shirt || 'auto') === v, onPick: () => setShirt(ps, v) })) }] : []),
    { sep: true },
    { label: one && d.hidden ? 'Show in the store' : 'Hide from the store', kc: 'H', onPick: () => setHidden(ps, !(one && d.hidden)) },
    { label: 'Move to another slot', keep: true, onPick: () => slotMenu(ps, at) },
    { label: one && d.removed ? 'Bring back' : 'Remove', kc: 'Del', danger: !(one && d.removed), onPick: () => setRemoved(ps, !(one && d.removed)) },
  ], null, at);
}
function slotMenu(ps, at) {
  showMenu(SLOTS.map(([k, l]) => ({ label: l, sel: ps.length === 1 && slotOf(ps[0]) === k, onPick: () => moveTo(ps, k) })), null, at);
}
function moveTo(ps, k) { edit(ps.filter(p => slotOf(p) !== k), (x, p) => { x.slot = k === p.slot ? undefined : (/^\d+$/.test(k) ? +k : k); }, `${ps.length === 1 ? nameOf(ps[0]) : ps.length + ' pieces'} moved to ${SLOT[k][1]}`); if (ps.some(p => p.uid === L.open)) closePanel(); }
function setHidden(ps, on) { edit(ps, x => { x.hidden = on || undefined; }, `${ps.length === 1 ? nameOf(ps[0]) : ps.length + ' pieces'} ${on ? 'hidden' : 'shown'}`); }
function setRemoved(ps, on) {
  edit(ps, x => { x.removed = on || undefined; }, `${ps.length === 1 ? nameOf(ps[0]) : ps.length + ' pieces'} ${on ? 'removed from the export' : 'brought back'}`);
  if (on && ps.some(p => p.uid === L.open)) closePanel();
  for (const p of ps) L.picked.delete(p.uid);
  drawBulk();
}
function renameInline(uid) {
  const t = document.querySelector(`.tile[data-uid="${CSS.escape(uid)}"] .tn`); if (!t) return;
  const p = byUid(uid), i = el('input', 'input tn-edit'); i.value = dec(p).label || ''; i.placeholder = nameOf(Object.assign({}, p, { print: '' }));
  t.replaceWith(i); i.focus(); i.select();
  let done = false;
  const finish = keep => { if (done) return; done = true; const v = i.value.trim(); if (keep && v !== (dec(p).label || '')) edit([p], x => { x.label = v || undefined; }, v ? `Renamed to ${v}` : 'Name reset'); else patchTile(p); };
  i.onkeydown = e => { if (e.key === 'Enter') finish(true); if (e.key === 'Escape') { e.stopPropagation(); finish(false); } };
  i.onblur = () => finish(true);
}

// ---- many pieces picked: one bar with the same edits for all of them
function drawBulk() {
  const box = $('bulkbox'); if (!box) return;
  box.innerHTML = '';
  for (const uid of [...L.picked]) if (!byUid(uid)) L.picked.delete(uid);
  if (!L.picked.size) return;
  const ps = () => [...L.picked].map(byUid).filter(Boolean);
  const b = el('div', 'bulk'); box.appendChild(b);
  b.appendChild(txt(el('b', 'num'), `${L.picked.size} picked`));
  const jd = dropdown(JOBS.map(([v, l]) => [v, l]), null, v => edit(ps(), x => { x.job = v || undefined; }, `${L.picked.size} pieces: ${v ? JOBNAME[v].toLowerCase() : 'no job'}`), '_');
  txt(jd.querySelector('.dd-btn span'), 'Set job'); b.appendChild(jd);
  if (ps().some(isTop)) { const sd = dropdown(shirtsFor(ps()), null, v => setShirt(ps(), v), '_'); txt(sd.querySelector('.dd-btn span'), 'Undershirt'); b.appendChild(sd); }
  b.appendChild(btn('Hide', null, () => setHidden(ps(), true), 'small'));
  b.appendChild(btn('Show', null, () => setHidden(ps(), false), 'small'));
  const m = el('div', 'money', '<span>$</span>'); const pi = el('input', 'input num'); pi.placeholder = 'Price'; pi.inputMode = 'numeric'; m.appendChild(pi); b.appendChild(m);
  pi.oninput = () => { pi.value = pi.value.replace(/[^0-9]/g, ''); };
  pi.onchange = () => { if (pi.value) { const v = +pi.value; edit(ps(), x => { x.price = v; }, `${L.picked.size} pieces priced at $${v.toLocaleString()}`); } };
  const md = dropdown(SLOTS.map(([k, l]) => [k, l]), null, k => moveTo(ps(), k), '_'); txt(md.querySelector('.dd-btn span'), 'Move to'); b.appendChild(md);
  b.appendChild(btn('Remove', 'delete', () => setRemoved(ps(), true), 'small danger'));
  b.appendChild(Object.assign(el('span'), { style: 'flex:1' }));
  b.appendChild(btn('Clear', null, () => { L.picked.clear(); redrawGrid(); }, 'small'));
}

// ---- the side panel: the piece on the ped from four angles, then the edits, most used first
let viewSeq = 0;
// the 3D view's animation controls: which animation, play or pause, where in it, how fast; the list shows the clips
// this gender's files hold, once one has loaded
function animBar(g) {
  const v3 = () => window.PFX3D;
  const box = el('div', 'animbar');
  const picker = () => dropdown(ANIMS.filter(([v]) => !v || !L.clips[g] || L.clips[g].includes(v)), null, v => { L.anim = v; L.paused = false; a.redraw(); }, L.anim);
  let pick = picker();
  const play = el('button', 'btn icon');
  play.onclick = () => { L.paused = !L.paused; v3().pause(L.paused); a.sync(); };
  const sl = el('div', 'slider'), t = el('input');
  t.type = 'range'; t.min = '0'; t.max = '1000'; t.value = '0'; t.setAttribute('aria-label', 'Time'); sl.appendChild(t);
  const fill = () => t.style.setProperty('--p', t.value / 10 + '%');
  fill();
  t.oninput = () => { L.paused = true; v3().pause(true); v3().seek(t.value / 1000); fill(); a.sync(); };
  const sp = seg(SPEEDS, () => { }, v => { L.speed = v; v3().speed(v); }, false, L.speed);
  const row = el('div', 'row'); row.append(play, sl, sp);
  box.append(pick, row);
  const a = {
    box,
    redraw: () => { },
    start() {
      const v = v3(), have = v.anims();
      if (String(L.clips[g]) !== String(have)) { L.clips[g] = have; const np = picker(); pick.replaceWith(np); pick = np; }
      if (!v.play(L.anim)) {
        toast(`No ${ANIMS.find(x => x[0] === L.anim)[1].toLowerCase()} animation for ${g === 'f' ? 'female' : 'male'} clothing yet.`);
        L.anim = have.includes('idle') ? 'idle' : ''; a.redraw(); return;
      }
      v.speed(L.speed); v.pause(L.paused);
      v.onTick((time, dur) => { t.value = String(Math.round(time / dur * 1000)); fill(); });
      a.sync();
    },
    sync() {
      const live = !!L.anim && !!v3() && v3().anims().includes(L.anim);
      pick.querySelector('.dd-btn').disabled = L.sample;
      play.disabled = t.disabled = !live;
      sp.querySelectorAll('button').forEach(b => { b.disabled = !live; });
      play.innerHTML = ic(L.paused ? 'play' : 'pause');
      play.title = L.paused ? 'Play' : 'Pause'; play.setAttribute('aria-label', play.title);
    },
  };
  return a;
}
function openPanel(uid) {
  const pn = $('panel'); if (!pn) return;
  const was = L.open; L.open = uid;
  if (was !== uid) { L.tex = shownTex(byUid(uid)); document.querySelectorAll('.tile.sel').forEach(t => t.classList.remove('sel')); const t = document.querySelector(`.tile[data-uid="${CSS.escape(uid)}"]`); if (t) { t.classList.add('sel'); t.scrollIntoView({ block: 'nearest' }); } }
  drawPanel();
  if (!pn.classList.contains('open')) { pn.classList.add('open'); pn.animate([{ transform: 'translateX(102%)' }, { transform: 'none' }], { duration: 260, easing: 'cubic-bezier(0.2, 0.8, 0.2, 1)' }); }
}
function closePanel(now) {
  const pn = $('panel'); L.open = null;
  if (window.PFX3D) window.PFX3D.stop();
  document.querySelectorAll('.tile.sel').forEach(t => t.classList.remove('sel'));
  if (!pn || !pn.classList.contains('open')) return;
  if (now) { pn.classList.remove('open'); return; }
  const a = pn.animate([{ transform: 'none' }, { transform: 'translateX(102%)' }], { duration: 170, easing: 'cubic-bezier(0.4, 0, 1, 1)' });
  a.onfinish = () => { if (!L.open) pn.classList.remove('open'); };
}
function stepPanel(dir) { const l = shownList(), i = l.findIndex(p => p.uid === L.open); if (i < 0 || !l.length) return; openPanel(l[(i + dir + l.length) % l.length].uid); }
function drawPanel() {
  const pn = $('panel'), p = byUid(L.open); if (!pn || !p) return;
  const d = dec(p), slot = slotOf(p);
  pn.innerHTML = '';
  const head = el('div', 'ph'); pn.appendChild(head);
  const t = el('div', 't'); head.appendChild(t);
  const nm = el('input', 'input nm'); nm.value = d.label || ''; nm.placeholder = `${(SLOT[slot] || [0, 0, 'Piece'])[2]} ${p.global}`; nm.setAttribute('aria-label', 'Name');
  nm.onchange = () => { const v = nm.value.trim(); edit([p], x => { x.label = v || undefined; }, null); };
  nm.oninput = () => { const tn = document.querySelector(`.tile[data-uid="${CSS.escape(p.uid)}"] .tn`); if (tn) txt(tn, nm.value.trim() || nm.placeholder); };
  t.appendChild(nm); t.appendChild(txt(el('span', 'key mono'), p.key + (d.label ? ` · ${p.global}` : '')));
  if (p.tags.length) t.appendChild(txt(el('span', 'key'), p.tags.map(typeName).join(' · ')));
  const nav = el('div', 'pnav'); head.appendChild(nav);
  for (const [k, lb, fn] of [['left', 'Previous piece', () => stepPanel(-1)], ['right', 'Next piece', () => stepPanel(1)], ['close', 'Close', () => closePanel()]]) { const b = el('button', 'btn icon', ic(k)); b.setAttribute('aria-label', lb); b.title = lb; b.onclick = fn; nav.appendChild(b); }
  const body = el('div', 'pb'); pn.appendChild(body);
  const open = openFinds(p);
  for (const f of open) {
    const bar = el('div', 'decbar'); bar.appendChild(txt(el('span', 'why'), cap(f.reason)));
    const r = el('div', 'row'); answers(p, f).forEach(([l, fn], i) => r.appendChild(btn(l, null, fn, 'small' + (i ? '' : ' primary')))); bar.appendChild(r); body.appendChild(bar);
  }
  const stage = el('div', 'stagebox'); body.appendChild(stage);
  // the picture shows at once; the engine's angle view replaces it when it is ready
  // in 3D: the still model first, then (with an animation picked) the moving one replaces it once it has loaded
  const anim = animBar(p.g);
  const sceneUrl = moving => fileUrl(ADAPTER.sceneFile(p, L.tex, moving));
  const draw = async () => {
    const seq = ++viewSeq, v3 = window.PFX3D, wanted = () => seq === viewSeq && L.yaw === '3d';
    anim.box.hidden = L.yaw !== '3d';
    anim.sync();
    if (L.yaw === '3d') {
      if (L.sample || !v3) {
        stage.innerHTML = L.sample ? figure(p, 0) : picHTML(p, L.tex);
        if (L.sample) stage.insertAdjacentHTML('beforeend', '<span class="stage-note">The 3D view shows your own clothing, not sample pieces.</span>');
        return;
      }
      const moving = !!L.anim, still = sceneUrl(false);
      const cur = v3.current(), mine = cur === still || cur === sceneUrl(true);
      if (cur === sceneUrl(moving)) { v3.show(stage, cur); anim.start(); return; }
      if (mine) v3.show(stage, cur); else stage.innerHTML = picHTML(p, L.tex);
      if (cur !== still) {
        const url = await ADAPTER.scene(p, L.tex, false);
        if (!wanted() || !url || !(await v3.show(stage, url, wanted, { keep: mine }))) return;
      }
      if (!moving) return;
      const url = await ADAPTER.scene(p, L.tex, true);
      if (wanted() && url && await v3.show(stage, url, wanted, { keep: true })) anim.start();
      return;
    }
    if (v3) v3.stop();
    stage.innerHTML = L.sample ? figure(p, L.yaw) : picHTML(p, L.tex);
    const url = await ADAPTER.view(p, L.yaw, L.tex);
    if (seq === viewSeq && url) stage.innerHTML = `<img alt="" src="${esc(url)}">` + glyph(p);
  };
  anim.redraw = draw;
  draw();
  body.appendChild(seg([...YAWS, ['3d', '3D']], () => { }, v => { L.yaw = v === '3d' ? v : +v; draw(); }, false, L.yaw));
  body.appendChild(anim.box);
  const g2 = el('div', 'grid2'); body.appendChild(g2);
  const m = el('div', 'money', '<span>$</span>'); const price = el('input', 'input num'); price.inputMode = 'numeric'; price.placeholder = 'Store default'; price.value = d.price ?? ''; m.appendChild(price);
  price.oninput = () => { price.value = price.value.replace(/[^0-9]/g, ''); };
  price.onchange = () => edit([p], x => { x.price = price.value === '' ? undefined : +price.value; }, null);
  g2.appendChild(field('Price', m));
  g2.appendChild(field('Slot', dropdown(SLOTS.map(([k, l]) => [k, l]), null, k => moveTo([p], k), slot)));
  body.appendChild(field('Job clothing', seg(JOBS, () => { }, v => edit([p], x => { x.job = v || undefined; }, null), false, d.job || '')));
  body.appendChild(toggle('Hide from the store and the wardrobe', '', { on: !!d.hidden }, v => edit([p], x => { x.hidden = v || undefined; }, null)));
  if (slot === '11') {
    const mt = matchOf(p), f = fitted(p), cur = d.shirt || 'auto';
    const pick = slotId => L.pieces.filter(x => x.g === p.g && slotOf(x) === slotId && !isHidden(x) && !isRemoved(x)).map(x => [x.key, nameOf(x)]);
    const none = p.g === 'f' ? 'no pick yet' : 'no auto arm yet';
    const autoArm = mt && mt.a ? `Auto · ${pairName(mt.a, '3', p.g)}` : `Auto · ${none}`;
    const shaped = shapesOf(p).filter(r => r.coll).map((r, i) => [shapeKey(p.g, r), `Shaped ${i + 1}`, 'made for this top']);
    body.appendChild(field('Arms', dropdown([['auto', autoArm], ...shaped, ...pick('3')], null, v => edit([p], x => { x.arm = v === 'auto' ? undefined : v; const r = shapesOf(p).find(y => shapeKey(p.g, y) === v); x.shape = r ? r.id : undefined; }, null), d.arm || 'auto')));
    body.appendChild(shapeButton(p));
    body.appendChild(field('Undershirt', seg(SHIRTS.filter(([v]) => v === 'auto' || v === 'none' || f[v] || v === cur), () => { }, v => setShirt([p], v), false, cur)));
    body.appendChild(fitButton(p, !f.tee && !f.bu ? 'Fit a T-shirt' : 'Refit this top'));
  }
  if (d.repair || p.finds.some(f => f.kind === 'stiff')) body.appendChild(toggle('Repair how it moves', 'The piece takes its movement from the body under it', { on: !!d.repair }, v => { edit([p], x => { x.repair = v || undefined; }, null); drawPanel(); }));
  if (slot === '4') body.appendChild(toggle('Add bare legs', 'For shorts that leave the legs empty', { on: !!d.addLegs }, v => edit([p], x => { x.addLegs = v || undefined; }, null)));
  if (p.textures > 1) {
    const sw = el('div', 'sws'), cd = () => (d.colours || {})[L.tex] || {};
    const crow = el('div', 'colour-row');
    const drawRow = () => {
      crow.innerHTML = '';
      const c = (p.colours || []).find(x => x.texture === L.tex), cur = cd();
      crow.appendChild(txt(el('b'), `Colour ${String.fromCharCode(97 + L.tex)}${c ? ' · ' + c.name : ''}`));
      const setC = (change, msg) => edit([p], x => { const cs = x.colours || (x.colours = {}); const one = cs[L.tex] || (cs[L.tex] = {}); change(one); for (const k of Object.keys(one)) if (one[k] === undefined) delete one[k]; if (!Object.keys(one).length) delete cs[L.tex]; if (!Object.keys(cs).length) delete x.colours; }, msg);
      crow.appendChild(btn(cur.hidden ? 'Show colour' : 'Hide colour', null, () => setC(o => { o.hidden = cur.hidden ? undefined : true; }, `Colour ${String.fromCharCode(97 + L.tex)} ${cur.hidden ? 'shown' : 'hidden'}`), 'small'));
      crow.appendChild(btn(cur.removed ? 'Bring colour back' : 'Remove colour', null, () => setC(o => { o.removed = cur.removed ? undefined : true; }, `Colour ${String.fromCharCode(97 + L.tex)} ${cur.removed ? 'brought back' : 'removed'}`), 'small' + (cur.removed ? '' : ' danger')));
      const m = el('div', 'money', '<span>$</span>'); const pi = el('input', 'input num'); pi.inputMode = 'numeric'; pi.placeholder = 'Price'; pi.value = cur.price ?? ''; m.appendChild(pi);
      pi.oninput = () => { pi.value = pi.value.replace(/[^0-9]/g, ''); };
      pi.onchange = () => setC(o => { o.price = pi.value === '' ? undefined : +pi.value; }, null);
      crow.appendChild(m);
    };
    for (let i = 0; i < p.textures; i++) {
      const c = (p.colours || []).find(x => x.texture === i), gone = ((d.colours || {})[i] || {});
      const b = el('button', 'swt' + (i === L.tex ? ' is-active' : ''), c ? '' : String.fromCharCode(97 + i));
      if (c) { b.style.background = c.main; b.title = c.name; }
      if (gone.removed || gone.hidden) b.style.opacity = '0.35';
      b.setAttribute('aria-label', `Colour ${String.fromCharCode(97 + i)}${c ? ', ' + c.name : ''}`);
      b.onclick = () => { L.tex = i; sw.querySelectorAll('.swt').forEach(x => x.classList.toggle('is-active', x === b)); draw(); drawRow(); };
      sw.appendChild(b);
    }
    drawRow();
    body.appendChild(field('Colours', sw));
    body.appendChild(crow);
  }
  const it = d.item || {}, setItem = (k, v) => edit([p], x => { const o = x.item || (x.item = {}); o[k] = v; for (const kk of Object.keys(o)) if (o[kk] === undefined || o[kk] === '') delete o[kk]; if (!Object.keys(o).length) delete x.item; }, null);
  body.appendChild(more('piece-item', m => {
    const nm2 = el('input', 'input'); nm2.placeholder = nameOf(p); nm2.value = it.label || ''; nm2.onchange = () => setItem('label', nm2.value.trim() || undefined);
    m.appendChild(field('Inventory item name', nm2));
    const ds = el('input', 'input'); ds.placeholder = `${p.g === 'm' ? 'Male' : 'Female'} clothing`; ds.value = it.description || ''; ds.onchange = () => setItem('description', ds.value.trim() || undefined);
    m.appendChild(field('Description', ds));
    const wt = el('input', 'input num short'); wt.inputMode = 'numeric'; wt.placeholder = String(S.items.weight || 250); wt.value = it.weight ?? '';
    wt.oninput = () => { wt.value = wt.value.replace(/[^0-9]/g, ''); }; wt.onchange = () => setItem('weight', wt.value === '' ? undefined : +wt.value);
    m.appendChild(field('Weight (grams)', wt));
    m.appendChild(toggle('Each colour is its own item', '', { on: it.perColour ?? !!S.items.perColour }, v => setItem('perColour', v === !!S.items.perColour ? undefined : v)));
  }, 'Inventory item'));
  const acts = el('div', 'row'); body.appendChild(acts);
  acts.appendChild(btn(d.removed ? 'Bring back' : 'Remove', d.removed ? 'undo' : 'delete', () => setRemoved([p], !d.removed), d.removed ? '' : 'danger'));
  acts.appendChild(reportButton(p.key, () => body));
  glideAll(pn);
}
function pairName(pair, slotId, g) {
  if (!Array.isArray(pair)) return 'none';
  const [coll, n] = pair; const x = L.pieces.find(q => q.g === g && matchColl(q) === String(coll).toLowerCase() && q.drawable === +n && slotOf(q) === slotId);
  return x ? nameOf(x) : `${(SLOT[slotId] || [0, 0, ''])[2]} ${coll ? coll + ' ' : ''}${n}`;
}
const cap = s => String(s || '').charAt(0).toUpperCase() + String(s || '').slice(1);

// ================================================================= Add clothing: dropped files or folders, or the button
function onDrag(on) {
  const main = document.querySelector('.main'); let o = $('dropZone');
  if (on && !o) { o = el('div', 'drop', 'Drop clothing to add it to the Library'); o.id = 'dropZone'; main.appendChild(o); }
  if (!on && o) o.remove();
}
const CLOTHING_FILES = ['zip', 'rar', '7z', 'oiv', 'rpf', 'ydd', 'ytd', 'ymt', 'xml'];
const UNCLEAR = 'male or female is not clear';
function unclearBar() {
  const { sources, n } = L.unclear, r = el('div', 'hint');
  r.appendChild(txt(el('span'), `${n} piece${n === 1 ? ' does' : 's do'} not say male or female.`));
  const answer = g => { if (!CMP.rows.length) L.unclear = null; addClothing(sources, g); };
  r.append(btn('Male', null, () => answer('m'), 'small'), btn('Female', null, () => answer('f'), 'small'));
  const x = el('button', 'btn icon', ic('close')); x.title = 'Hide'; x.setAttribute('aria-label', 'Hide'); x.onclick = () => { L.unclear = null; r.remove(); }; r.appendChild(x);
  return r;
}
function importNotes(text) {
  let rep; try { rep = JSON.parse(text); } catch { return []; }
  return [...(rep.skipped || []).map(s => ({ key: s.from, reason: `Not added: ${s.reason}` })), ...(rep.changed || []).map(c => ({ key: c.from, reason: c.done })), ...(rep.asNew || []).map(f => ({ key: f, reason: 'Added as a new piece: the game\'s own piece stays' })), ...(rep.problems || [])];
}
function whySkipped(skipped) {
  const by = new Map();
  for (const s of skipped) { const r = s.reason.replace(/ as .*$/, ''); by.set(r, (by.get(r) || 0) + 1); }
  const top = [...by].sort((a, b) => b[1] - a[1]);
  return ` Skipped ${skipped.length}: ${top.slice(0, 2).map(([r, n]) => `${r} (${n})`).join('; ')}${top.length > 2 ? '; and more' : ''}. Problems lists them under Notes.`;
}
function addClothing(paths, unclear) {
  if (RUN.going) { toast('Wait until the run finishes, then add the clothing.', true); return; }
  if (CMP.rows.length) { toast('Answer the pieces that wait first.', true); if (page !== 'library') go('library'); openCompare(); return; }
  L.importSources = paths; L.importUnclear = unclear;
  if (page !== 'library') go('library');
  runSteps(['import']);
}
async function runImport() {
  if (L.importAnswers) return runAnswers();
  const sources = L.importSources, r = await ADAPTER.import(sources, L.importUnclear);
  const skipped = L.importUnclear ? [] : r.skipped;
  L.importSources = []; L.importUnclear = null;
  const made = r.changed.filter(c => c.done.endsWith('converted')).length;
  const sk = skipped.length, ask = r.skipped.filter(s => s.reason === UNCLEAR).length;
  L.unclear = ask ? { sources, n: ask } : null;
  if (r.waiting) { await loadWaiting(); requestAnimationFrame(openCompare); }
  toast(`Added ${r.added} piece${r.added === 1 ? '' : 's'}.` + (r.copies ? ` ${r.copies} of them ${r.copies === 1 ? 'is the same as a piece' : 'are the same as pieces'} you already have.` : '') + (r.asNew.length ? ' Loose pieces became new pieces: the game\'s own stay.' : '') + (made ? ` Converted ${made} file${made === 1 ? '' : 's'}.` : '') + (r.fixable ? ` Run Optimise to fix ${r.fixable} of their files.` : '') + (r.waiting ? ` ${r.waiting} wait${r.waiting === 1 ? 's' : ''} for your answer.` : '') + (sk ? whySkipped(skipped) : ''), !!sk);
  return 0;
}

// ================================================================= Problems: Needs you (one yes or no per piece) and Notes (from the steps)
function answers(p, f) {
  const what = nameOf(p), mark = (yes, change, msg, other) => () => edit([p], x => { (x.answers || (x.answers = {}))[f.kind] = yes ? 'yes' : other ? 'hide' : 'no'; if (yes) change(x); else if (other) other(x); }, msg);
  const s = f.suggest || {};
  if (f.kind === 'job') { const j = s.job || 'other'; return [[`Mark ${JOBNAME[j].toLowerCase()}`, mark(true, x => { x.job = j; }, `${what} marked ${JOBNAME[j].toLowerCase()}`)], ['Not job clothing', mark(false, null, `${what}: not job clothing`)]]; }
  if (f.kind === 'wrongSlot') { const k = String(s.slot); return [[`Move to ${(SLOT[k] || [0, 'the other slot'])[1]}`, mark(true, x => { x.slot = s.slot; }, `${what} moved to ${(SLOT[k] || [0, 'the other slot'])[1]}`)], ['Keep here', mark(false, null, `${what} kept where it is`)]]; }
  if (f.kind === 'legless') return [['Add legs', mark(true, x => { x.addLegs = true; }, `Legs added to ${what}`)], ['Keep as is', mark(false, null, `${what} kept as is`)]];
  if (f.kind === 'stiff') return [['Repair it', mark(true, x => { x.repair = true; }, `${what} repaired`)], ['Keep it', mark(false, null, `${what} kept`)], ['Hide it', mark(false, null, `${what} hidden`, x => { x.hidden = true; })]];
  if (f.kind === 'empty') return [['Hide it', mark(true, x => { x.hidden = true; }, `${what} hidden`)], ['Keep it', mark(false, null, `${what} kept`)]];
  return [['Hide the copy', mark(true, x => { x.hidden = true; }, `${what} hidden`)], ['Keep both', mark(false, null, `${what}: both kept`)]];
}
// "yes" to a finding: what Analyse suggested goes into the piece's edits
function useSuggestion(d, f) {
  if (!f) return;
  const s = f.suggest || {}, kind = f.kind;
  (d.answers || (d.answers = {}))[kind] = 'yes';
  if (kind === 'job') d.job = s.job || 'other'; if (kind === 'wrongSlot') d.slot = s.slot; if (kind === 'legless') d.addLegs = true;
  if (kind === 'duplicate' || kind === 'empty') d.hidden = true; if (kind === 'stiff') d.repair = true;
}
// Run all answers the findings Analyse is sure of (confidence at least min) with its suggestion, like "Use every
// suggestion" in Problems (Undo there takes each back); the others stay open for the user
async function answerSure(min) {
  if (L.sample) return { done: {}, left: 0 };
  const open = rows().filter(isOpen), sure = open.filter(r => (+r.f.confidence || 0) >= min), done = {};
  for (const r of sure) done[r.f.kind] = (done[r.f.kind] || 0) + 1;
  const byPiece = new Map();
  for (const r of sure) { if (!byPiece.has(r.p)) byPiece.set(r.p, []); byPiece.get(r.p).push(r.f); }
  if (byPiece.size) { edit([...byPiece.keys()], (d, p) => { for (const f of byPiece.get(p)) useSuggestion(d, f); }, null); await ADAPTER.flush(); }
  return { done, left: open.length - sure.length };
}
// the game's own pieces are not asked about (its empty placeholders stay out of the store anyway)
// in the order Problems shows them (by kind of problem), so the highlight and keys 1 and 2 follow the screen
const rows = () => { const r = []; for (const [kind] of FINDS) for (const p of L.pieces) if (p.pack !== 'game') for (const f of p.finds) if (f.kind === kind) r.push({ p, f, id: p.uid + '|' + f.kind }); return r; };
const GROUP_PAGE = 40;
const isOpen = r => !(dec(r.p).answers || {})[r.f.kind];

function renderProblems(p) {
  const body = el('div', 'page-body'); p.appendChild(body);
  if (L.unread) body.appendChild(unreadBanner());
  if (L.sample) body.appendChild(sampleBanner('These made-up problems show how the answers work.'));
  const top = el('div', 'row'); top.style.justifyContent = 'space-between'; body.appendChild(top);
  const open = rows().filter(isOpen).length;
  top.appendChild(seg([['needs', `Needs you <small class="num" id="needsN">${open}</small>`], ['notes', 'Notes']], () => { }, v => { L.ptab = v; drawProblemsBody(); }, false, L.ptab));
  const prog = el('span', 'muted num'); prog.id = 'probProg'; top.appendChild(prog);
  const box = el('div', 'pgroups'); box.id = 'probBody'; box.style.display = 'flex'; box.style.flexDirection = 'column'; box.style.gap = '1.5rem'; body.appendChild(box);
  drawProblemsBody();
}
function drawProblemsBody() { if (L.ptab === 'needs') drawNeeds(); else drawNotes(); }
function drawNeeds() {
  const box = $('probBody'); if (!box) return;
  const all = rows(), open = all.filter(isOpen);
  const n = $('needsN'); if (n) txt(n, open.length);
  const pr = $('probProg'); if (pr) txt(pr, all.length ? `${all.length - open.length} of ${all.length} answered` : '');
  if (!L.cur || !open.some(r => r.id === L.cur)) L.cur = (open[0] || {}).id || null;
  // the highlighted row is always drawn, however far down its group it is
  const curRow = all.find(r => r.id === L.cur);
  if (curRow) { const gs = L.groupShown || (L.groupShown = {}), i = all.filter(r => r.f.kind === curRow.f.kind).indexOf(curRow); if (i >= (gs[curRow.f.kind] || GROUP_PAGE)) gs[curRow.f.kind] = i + GROUP_PAGE; }
  box.innerHTML = '';
  if (!all.length) { box.appendChild(txt(el('div', 'empty-box'), 'Nothing to answer. Analyse lists police clothing, wrong slots, shorts without legs, duplicates and empty pieces here.')); return; }
  for (const [kind, title] of FINDS) {
    const g = all.filter(r => r.f.kind === kind); if (!g.length) continue;
    const sec = el('section', 'pgroup'); box.appendChild(sec);
    const head = el('div', 'pgroup-head'); head.appendChild(txt(el('h2'), title)); sec.appendChild(head);
    const og = g.filter(isOpen);
    if (og.length > 1) {
      const labels = [...new Set(og.map(r => answers(r.p, r.f)[0][0]))];
      head.appendChild(btn(`${labels.length === 1 ? labels[0] : 'Use every suggestion'} · all ${og.length}`, null, () => {
        edit(og.map(r => r.p), (d, p) => useSuggestion(d, p.finds.find(f => f.kind === kind)), `${og.length} answered`);
      }, 'small'));
    }
    const shown = (L.groupShown || (L.groupShown = {}))[kind] || GROUP_PAGE;
    for (const r of g.slice(0, shown)) sec.appendChild(problemRow(r));
    if (g.length > shown) sec.appendChild(btn(`Show ${Math.min(GROUP_PAGE * 5, g.length - shown)} more of ${g.length - shown}`, null, () => { L.groupShown[kind] = shown + GROUP_PAGE * 5; drawNeeds(); }));
  }
  box.appendChild(note('The number keys answer the highlighted piece and go to the next. Ctrl+Z undoes.'));
}
function problemRow(r) {
  const { p, f } = r, done = !isOpen(r), cur = r.id === L.cur;
  const row = el('div', 'pr' + (done ? ' done' : '') + (cur ? ' cur' : '')); row.dataset.id = r.id;
  const th = el('button', 'th', picHTML(p)); th.setAttribute('aria-label', 'Open ' + nameOf(p)); th.onclick = () => showPiece(p);
  const tx = el('div', 'tx'); tx.appendChild(txt(el('b'), nameOf(p)));
  const a = (dec(p).answers || {})[f.kind];
  tx.appendChild(txt(el('span', 'why'), done ? (a === 'yes' ? answers(p, f)[0][0].replace(/^Mark /, 'Marked ').replace(/^Move to /, 'Moved to ').replace(/^Add legs$/, 'Legs added').replace(/^Hide.*/, 'Hidden').replace(/^Repair it$/, 'Repaired') : a === 'hide' ? 'Hidden' : answers(p, f)[1][0]) : cap(f.reason)));
  tx.appendChild(txt(el('span', 'key mono'), p.key));
  const dc = el('div', 'dec');
  dc.appendChild(reportButton(p.key, () => $('probBody')));
  if (done) dc.appendChild(btn('Undo', 'undo', () => edit([p], x => { const an = x.answers || {}; delete an[f.kind]; if (a === 'yes') { const s = f.suggest || {}; if (f.kind === 'job') x.job = undefined; if (f.kind === 'wrongSlot') x.slot = undefined; if (f.kind === 'legless') x.addLegs = undefined; if (f.kind === 'duplicate' || f.kind === 'empty') x.hidden = undefined; if (f.kind === 'stiff') x.repair = undefined; } else if (a === 'hide') x.hidden = undefined; L.cur = r.id; }, null), 'small'));
  else answers(p, f).forEach(([l, fn], i) => { const b = el('button', 'btn small' + (i ? '' : ' primary'), (cur ? `<span class="kc">${i + 1}</span>` : '') + `<span>${esc(l)}</span>`); b.onclick = fn; dc.appendChild(b); });
  row.append(th, tx, dc);
  row.onclick = e => { if (done || e.target.closest('button')) return; L.cur = r.id; drawNeeds(); };
  return row;
}
const NOTE_SRCS = [['all', 'All steps'], ['import', 'Add clothing'], ['merge', 'Add packs'], ['analyse', 'Analyse'], ['optimise', 'Optimise'], ['shirts', 'Shirts and arms'], ['pictures', 'Pictures'], ['gloves', 'Gloves']];
async function drawNotes() {
  const box = $('probBody'); if (!box) return;
  const pr = $('probProg'); if (pr) txt(pr, '');
  box.innerHTML = '';
  const tools = el('div', 'tools'); box.appendChild(tools);
  const sr = el('label', 'search', ic('search')); const q = el('input', 'input'); q.placeholder = 'Search notes'; q.value = L.notesQ; sr.appendChild(q); tools.appendChild(sr);
  const chips = el('div', 'row'); tools.appendChild(chips);
  const count = el('span', 'muted num'); tools.appendChild(count);
  const list = el('div', 'flags'); box.appendChild(list);
  const all = await loadFlags();
  const draw = () => {
    chips.innerHTML = '';
    for (const [k, l] of NOTE_SRCS) { const c = el('button', 'chip' + (L.notesrc === k ? ' on' : ''), l); c.onclick = () => { L.notesrc = k; draw(); }; chips.appendChild(c); }
    list.innerHTML = ''; const s = q.value.trim().toLowerCase(); L.notesQ = q.value;
    const shown = all.filter(f => (L.notesrc === 'all' || f.src === L.notesrc) && (!s || (f.key + ' ' + f.reason).toLowerCase().includes(s)));
    txt(count, `${shown.length} of ${all.length}`);
    if (!all.length) { list.appendChild(txt(el('div', 'empty-box'), 'No notes yet. They appear here after the steps run.')); return; }
    for (const f of shown.slice(0, 400)) {
      const r = el('div', 'flag', `<span class="th">${f.pic ? `<img alt="" src="${esc(fileUrl(f.pic))}">` : ''}${glyph({ art: null, uid: '' }, '11')}</span><div><div class="k mono"></div><div class="r"></div></div><span class="src"></span>`);
      txt(r.querySelector('.k'), f.key); txt(r.querySelector('.r'), f.reason + (f.result ? ` (${f.result})` : '')); txt(r.querySelector('.src'), (NOTE_SRCS.find(x => x[0] === f.src) || [0, f.src])[1]);
      if (/^[mf]:/.test(f.key)) r.appendChild(reportButton(f.key, () => box));
      list.appendChild(r);
    }
    if (shown.length > 400) list.appendChild(txt(el('div', 'empty-box'), `${shown.length - 400} more: narrow the search to see them.`));
  };
  q.oninput = draw; draw();
}
function showPiece(p) {
  L.g = p.g; L.slot = slotOf(p); L.q = ''; L.f = { pack: 'all', check: false, job: false, hidden: false, removed: isRemoved(p) }; L.shown = PAGE_SIZE; L.picked.clear();
  L.open = p.uid; L.tex = 0;
  if (page === 'library') render(); else go('library');
  requestAnimationFrame(() => openPanel(p.uid));
}

// ================================================================= keys (shown once where they apply: the right-click menu, Problems)
function libKey(e) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') { if (page === 'library' || page === 'problems') { e.preventDefault(); undoLast(); } return; }
  if (page === 'library') {
    const uids = L.picked.size ? [...L.picked] : L.open ? [L.open] : [];
    if (e.key === 'Escape') { if (L.open) closePanel(); else if (L.picked.size) { L.picked.clear(); redrawGrid(); } return; }
    if (e.key === '/') { e.preventDefault(); const q = $('libQ'); if (q) q.focus(); return; }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'a') { e.preventDefault(); selectAllShown(); return; }
    if (L.open && (e.key === 'ArrowRight' || e.key === 'ArrowLeft')) { e.preventDefault(); stepPanel(e.key === 'ArrowRight' ? 1 : -1); return; }
    if (!uids.length) return;
    const ps = uids.map(byUid).filter(Boolean);
    if (e.key === 'Delete') { setRemoved(ps, !ps.every(isRemoved)); return; }
    if (e.key.toLowerCase() === 'h') { setHidden(ps, !ps.every(isHidden)); return; }
    if (e.key === 'F2' && uids.length === 1) { e.preventDefault(); renameInline(uids[0]); }
    return;
  }
  if (page === 'problems' && L.ptab === 'needs') {
    const open = rows().filter(isOpen), i = open.findIndex(r => r.id === L.cur);
    if (i >= 0 && answers(open[i].p, open[i].f)[+e.key - 1]) { const r = open[i]; answers(r.p, r.f)[+e.key - 1][1](); L.cur = (open[i + 1] || open[i - 1] || {}).id || null; drawNeeds(); return; }
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); const n = open[Math.max(0, Math.min(open.length - 1, i + (e.key === 'ArrowDown' ? 1 : -1)))]; if (n) { L.cur = n.id; drawNeeds(); const r = document.querySelector(`.pr[data-id="${CSS.escape(n.id)}"]`); if (r) r.scrollIntoView({ block: 'nearest' }); } }
  }
}

// a picture that fails shows the glyph behind it
document.addEventListener('error', e => {
  const img = e.target; if (img.tagName !== 'IMG') return;
  if (img.dataset.alt) { img.src = img.dataset.alt; delete img.dataset.alt; } else img.classList.add('gone');
}, true);

// ================================================================= what app.js uses
const LIB = {
  render: renderLibrary,
  renderProblems,
  async reload() { await ADAPTER.load(); L.open = null; L.picked.clear(); updateBadge(); },
  classify: () => ADAPTER.classify(),
  runImport,
  importNotes,
  closePanel,
  onDrag: on => onDrag(on && !job),
  onDrop: paths => { onDrag(false); if (paths.length) addClothing(paths); },
  openCount: () => L.sample ? 0 : rows().filter(isOpen).length,
  answerSure,
  isSample: () => L.sample,
  refitKey: () => L.refit,
  repairs: g => L.sample ? [] : L.pieces.filter(p => p.g === g && isTop(p) && dec(p).repair).map(p => `${g}:${p.coll || 'base'}:${p.drawable}`),
  // moves the edits of replaced pieces in library.json (and in the open Library); Undo starts over, as its steps
  // point at the old fingerprints
  async moveEdits(rows) {
    if (!rows.length || !S.output) return 0;
    await ADAPTER.flush();
    const t = await call('readText', { path: OUT.library() });
    let lib; try { lib = JSON.parse(t); } catch { throw new Error('library.json could not be read, so the Library changes were not moved.'); }
    if (!lib || !lib.pieces) return 0;
    const n = moveReplaced(lib, rows);
    if (!n) return 0;
    await call('writeText', { path: OUT.library(), text: JSON.stringify(lib, null, 1) });
    if (L.dFrom === S.output) { D = lib; L.undo = []; }
    return n;
  },
  // a piece's name in the Library from its key (null when the Library doesn't have it), and a slot's name
  nameOfKey: k => { const p = L.pieces.find(x => x.key === k); return p ? nameOf(p) : null; },
  slotName: s => (SLOT[String(s)] || [0, 'Slot ' + s])[1],
  reloadMatch: () => ADAPTER.loadMatch(),
  async loadPictures(dir) { await attachPictures(dir); redrawGrid(); },
  busy: () => L.viewBusy,
  stopPictures: stopColourPics,
  key: libKey,
  search: q => L.pieces.filter(p => !isRemoved(p) && (nameOf(p).toLowerCase().includes(q) || String(p.global).includes(q) || p.key.toLowerCase().includes(q)))
    .map(p => ({ label: nameOf(p), sub: `${(SLOT[slotOf(p)] || [0, ''])[1]} · ${p.g === 'm' ? 'male' : 'female'} · ${p.pack}`, pic: picHTML(p), go: () => showPiece(p) })),
};
