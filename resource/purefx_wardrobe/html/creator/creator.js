'use strict';
const RES = typeof parent.GetParentResourceName === 'function' ? parent.GetParentResourceName() : 'purefx_wardrobe';
const post = (name, data) => fetch(`https://${RES}/${name}`, { method: 'POST', headers: { 'Content-Type': 'application/json; charset=UTF-8' }, body: JSON.stringify(data || {}) })
  .then(r => r.json()).catch(() => ({}));
const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
const icon = n => `<svg><use href="#pf-${n}"/></svg>`;
const esc = t => String(t).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
const pad3 = n => String(n).padStart(3, '0');

const MEN = ['Benjamin', 'Daniel', 'Joshua', 'Noah', 'Andrew', 'Juan', 'Alex', 'Isaac', 'Evan', 'Ethan', 'Vincent', 'Angel', 'Diego', 'Adrian', 'Gabriel', 'Michael', 'Santiago', 'Kevin', 'Louis', 'Samuel', 'Anthony', 'Claude', 'Niko', 'John'];
const WOMEN = ['Hannah', 'Audrey', 'Jasmine', 'Giselle', 'Amelia', 'Isabella', 'Zoe', 'Ava', 'Camila', 'Violet', 'Sophia', 'Evelyn', 'Nicole', 'Ashley', 'Grace', 'Brianna', 'Natalie', 'Olivia', 'Elizabeth', 'Charlotte', 'Emma', 'Misty'];
const DADS = [...Array(21).keys(), 42, 43, 44], MOMS = [...Array(21).keys()].map(i => i + 21).concat(45), EVERYONE = [...Array(46).keys()];
const parentName = id => id <= 20 ? MEN[id] : id <= 41 ? WOMEN[id - 21] : id <= 44 ? MEN[21 + id - 42] : WOMEN[21];
const portraitName = id => id <= 20 ? 'male_' + id : id <= 41 ? 'female_' + (id - 21) : id <= 44 ? 'special_male_' + (id - 42) : 'special_female_0';
const FEATURES = [
  ['nose', ['noseWidth', 'nosePeakHigh', 'nosePeakSize', 'noseBoneHigh', 'nosePeakLowering', 'noseBoneTwist']],
  ['eyebrows', ['eyeBrownHigh', 'eyeBrownForward']],
  ['cheeks', ['cheeksBoneHigh', 'cheeksBoneWidth', 'cheeksWidth']],
  ['eyes_mouth', ['eyesOpening', 'lipsThickness']],
  ['jaw', ['jawBoneWidth', 'jawBoneBackSize']],
  ['chin', ['chinBoneLowering', 'chinBoneLenght', 'chinBoneSize', 'chinHole']],
  ['neck', ['neckThickness']],
];
const FKEYS = FEATURES.flatMap(([, f]) => f);
const OVERLAYS = ['eyebrows', 'beard', 'chestHair', 'makeUp', 'blush', 'lipstick', 'blemishes', 'ageing', 'complexion', 'sunDamage', 'moleAndFreckles', 'bodyBlemishes'];
const PALETTE = { eyebrows: 'hair', beard: 'hair', chestHair: 'hair', makeUp: 'makeup', blush: 'makeup', lipstick: 'makeup' };
const OVERLAY_GROUPS = [['hair', ['eyebrows', 'beard', 'chestHair']], ['makeup', ['makeUp', 'blush', 'lipstick']], ['skin', ['blemishes', 'ageing', 'complexion', 'sunDamage', 'moleAndFreckles', 'bodyBlemishes']]];
const BODY_OVERLAYS = ['chestHair', 'bodyBlemishes'];
const EYE_MAX = 31;
const STEPS = ['parents', 'face', 'hair', 'details', 'identity'];
const SHOP_STEPS = { barber: ['hair', 'details'], surgeon: ['face'], tattoo: ['tattoos'] };
const ZONES = ['ZONE_TORSO', 'ZONE_HEAD', 'ZONE_LEFT_ARM', 'ZONE_RIGHT_ARM', 'ZONE_LEFT_LEG', 'ZONE_RIGHT_LEG'];
const ZONE_CAM = { ZONE_HEAD: 'face', ZONE_TORSO: 'torso', ZONE_LEFT_ARM: 'torso', ZONE_RIGHT_ARM: 'torso', ZONE_LEFT_LEG: 'legs', ZONE_RIGHT_LEG: 'legs' };
const PADS = {
  nose: ['noseWidth', 'narrow', 'wide', 'nosePeakHigh', 'up', 'down'],
  eyebrows: ['eyeBrownForward', 'in', 'out', 'eyeBrownHigh', 'up', 'down'],
  cheeks: ['cheeksBoneWidth', 'in', 'out', 'cheeksBoneHigh', 'up', 'down'],
  jaw: ['jawBoneWidth', 'narrow', 'wide', 'jawBoneBackSize', 'round', 'square'],
  chin: ['chinBoneSize', 'pointed', 'square', 'chinBoneLowering', 'up', 'down'],
};
const tkey = (c, n) => (c + '|' + n).toLowerCase();

let S = null, D = null, pics = null;
let payWith = null, zone = 'ZONE_TORSO', inkBy = new Map();
let pedNow = '', pedQ = '';
let step = 'parents', pair = 'shape', edit = 'mother', group = 'nose', overlay = 'eyebrows', palOpen = '', hairTab = 'color', modal = null, cam = 'face', saving = false, problem = '';
const hist = [], fut = [];
const T = (k, ...a) => { let t = (D && D.texts && D.texts['creator_' + k]) || k; a.forEach(v => { t = t.replace('%s', v); }); return t; };
const snap = () => JSON.stringify(S);
let last = '';

let sending = false, queued = false;
function send() {
  if (sending) { queued = true; return; }
  sending = true; queued = false;
  post('creatorLook', { head: S }).finally(() => { sending = false; if (queued) send(); });
}
let draftTimer = 0;
function keep() {
  if (!D.drafts) return;
  clearTimeout(draftTimer);
  draftTimer = setTimeout(() => post('creatorDraft', { head: S, step }), 800);
}
function commit() { const now = snap(); if (now !== last) { hist.push(last); fut.length = 0; last = now; send(); keep(); } render(); }
function restore(json) { S = JSON.parse(json); last = json; send(); keep(); render(); }
const undo = () => { if (hist.length) { fut.push(last); restore(hist.pop()); } };
const redo = () => { if (fut.length) { hist.push(last); restore(fut.pop()); } };

const portrait = id => D.portraits ? `<img src="https://nui-img/char_creator_portraits/${portraitName(id)}" alt="">` : `<span class="num">${id}</span>`;
function hairPic(h) {
  if (!pics) return '';
  const f = `${D.gender}/${h.coll}/hair_${pad3(h.li)}_`.toLowerCase(), hit = pics.get(f + 'a.webp');
  return hit ? `<img src="../pics/${hit}" alt="">` : '';
}
const rgbOf = (pal, i) => (pal === 'makeup' ? D.choices.makeupRgb : D.choices.hairRgb)[i] || '#000';

const head = () => D.shop ? `<div class="head"><h1>${esc(T('shop_' + D.shop.kind))}</h1></div>`
  : `<div class="head"><h1>${esc(D.peds ? T('appearance_title') : D.exit ? T('edit_title') : T('title'))}</h1><button class="chip" data-act="data">${icon('file')}XML · JSON</button></div>`;
const track = (k, v, mid) => `<div class="track${mid ? ' mid' : ''}" data-k="${k}" data-v="${mid ? (v + 1) / 2 : v}"><i></i><em></em></div>`;
const slider = (name, k, v, mid) => `<div class="slider"><b>${esc(name)}</b>${track(k, v, mid)}</div>`;
const tone = (k, pal, on) => `<div class="tone"><i class="glide"></i>${(pal === 'makeup' ? D.choices.makeupRgb : D.choices.hairRgb).map((c, i) => `<button class="${i === on ? 'on' : ''}" style="background:${c}" data-act="${k}" data-i="${i}" aria-label="${i}"></button>`).join('')}</div>`;
const scrub = (k, v, min, max, fmt) => `<div class="scrub"><button class="ib" data-act="${k}" data-i="${v - 1 < min ? max : v - 1}" aria-label="-">${icon('left')}</button><span class="num">${fmt ? `<b>${esc(fmt(v))}</b>` : `<b>${v}</b> / ${max}`}</span><button class="ib" data-act="${k}" data-i="${v + 1 > max ? min : v + 1}" aria-label="+">${icon('right')}</button></div>`;
const pills = (act, list, on, cls = '') => `<div class="pills ${cls}"><i class="glide"></i>${list.map(([v, t]) => `<button class="${v === on ? 'on' : ''}" data-act="${act}" data-i="${v}">${t}</button>`).join('')}</div>`;
const card = (pic, name, on, act, i, cls = '') => `<button class="card${on ? ' on' : ''} ${cls}" data-act="${act}" data-i="${i}"><div class="pic">${pic}</div><div class="nm">${esc(name)}</div></button>`;

function stepThumb(n) {
  const hb = S.headBlend;
  if (n === 'parents' && D.portraits) return `<span class="thumbs">${portrait(hb.shapeFirst)}${portrait(hb.shapeSecond)}</span>`;
  if (n === 'hair') return `<span class="thumbs"><i class="dotc" style="background:${rgbOf('hair', S.hair.color)}"></i></span>`;
  if (n === 'details') return `<span class="thumbs"><i class="dotc" style="background:${rgbOf('hair', S.headOverlays.eyebrows.color)}"></i></span>`;
  return '';
}
const stepList = () => D.shop ? SHOP_STEPS[D.shop.kind] : D.exit ? (D.peds ? ['ped', ...STEPS.slice(0, 4)] : STEPS.slice(0, 4)) : D.steps ? STEPS.filter(s => s === 'identity' || D.steps.includes(s)) : STEPS;
const overlayList = () => D.shop ? D.shop.services.flatMap(s => s.overlays || []) : OVERLAYS;
const overlaySame = (a, b) => (!a.opacity && !b.opacity) || (a.style === b.style && a.opacity === b.opacity && a.color === b.color && a.secondColor === b.secondColor);
function serviceChanged(s, a, b) {
  for (const k of s.hair || []) if (k === 'style' ? (a.hair.coll || 'base') !== (b.hair.coll || 'base') || a.hair.li !== b.hair.li : a.hair[k] !== b.hair[k]) return true;
  for (const k of s.overlays || []) if (!overlaySame(a.headOverlays[k], b.headOverlays[k])) return true;
  for (const k of s.features || []) if (a.faceFeatures[k] !== b.faceFeatures[k]) return true;
  if (s.fade && (a.fade ? tkey(a.fade.collection, a.fade.name) : '') !== (b.fade ? tkey(b.fade.collection, b.fade.name) : '')) return true;
  return !!s.eyes && a.eyeColor !== b.eyeColor;
}
const ticket = () => D.shop.services.filter(s => serviceChanged(s, D.shop.from, S));
const worn = () => S.tattoos || [];
const inkOf = t => inkBy.get(tkey(t.collection, t.name));
function inkLines() {
  const had = new Set((D.shop.from.tattoos || []).map(t => tkey(t.collection, t.name))), now = new Set(worn().map(t => tkey(t.collection, t.name)));
  return [...worn().filter(t => !had.has(tkey(t.collection, t.name))).map(t => { const c = inkOf(t); return { label: c ? c.l : t.name, price: c ? c.p : 0 }; }),
    ...(D.shop.from.tattoos || []).filter(t => !now.has(tkey(t.collection, t.name))).map(t => { const c = inkOf(t); return { label: T('removal', c ? c.l : t.name), price: D.shop.remove }; })];
}
const shopLines = () => D.shop.kind === 'tattoo' ? inkLines() : ticket().map(s => ({ label: T(`svc_${D.shop.kind}_${s.key}`), price: s.price }));
const steps = () => stepList().length < 2 ? '' : `<div class="pills full steps"><i class="glide"></i>${stepList().map((n, i) => {
  const done = !D.exit && i < stepList().indexOf(step);
  return `<button class="${n === step ? 'on' : ''}" data-act="step" data-i="${n}"${pedNow && n !== 'ped' ? ' disabled' : ''}>${done ? stepThumb(n) : ''}${esc(T(n))}</button>`;
}).join('')}</div>`;
const nav = () => {
  if (D.exit) return exitFoot();
  const list = stepList(), i = list.indexOf(step), prev = list[i - 1], next = list[i + 1];
  return `<div class="foot">${problem ? `<span class="why">${esc(problem)}</span>` : '<div class="grow"></div>'}${prev ? `<button class="btn" data-act="step" data-i="${prev}">${icon('back')}${esc(T(prev))}</button>` : ''}${next ? `<button class="btn pri" data-act="step" data-i="${next}">${esc(T(next))}${icon('next')}</button>` : ''}</div>`;
};
// one row per overlay: style, how strong (0 = off) and, for hair and make-up, the colour, whose palette opens under it
function overlayRow(k) {
  const o = S.headOverlays[k], max = Math.max(0, (D.choices.overlays[k] || 1) - 1), pal = PALETTE[k], open = pal && palOpen === k && o.opacity > 0;
  return `<div class="ovl${o.opacity > 0 ? '' : ' off'}" data-o="${k}">
    <b>${esc(T('o_' + k))}</b>${scrub('ostyle', o.style, 0, max)}${track('opacity', o.opacity)}
    ${pal ? `<button class="ib sw${open ? ' on' : ''}" data-act="opal" aria-label="${esc(T('colour'))}"${o.opacity > 0 ? '' : ' disabled'}><i style="background:${rgbOf(pal, o.color)}"></i></button>` : '<span></span>'}
    ${open ? `<div class="pal">${tone('ocolor', pal, o.color)}</div>` : ''}</div>`;
}

const fadeList = () => D.choices.fades || [];
const fadeIndex = () => S.fade ? fadeList().findIndex(f => tkey(f.c, f.n) === tkey(S.fade.collection, S.fade.name)) + 1 : 0;
const PAD_IN = .1, padTo = (v, size) => (PAD_IN + (v + 1) / 2 * (1 - 2 * PAD_IN)) * size, padFrom = (px, size) => Math.round((clamp((px / size - PAD_IN) / (1 - 2 * PAD_IN), 0, 1) * 2 - 1) * 100) / 100;
const padHtml = ([x, l, r, y, t, b]) => `<div class="pad" data-x="${x}" data-y="${y}"><em></em><span class="t">${esc(T('ax_' + t))}</span><span class="b">${esc(T('ax_' + b))}</span><span class="l">${esc(T('ax_' + l))}</span><span class="r">${esc(T('ax_' + r))}</span></div>`;
const pedPic = n => `<img src="https://docs.fivem.net/peds/${esc(n)}.webp" loading="lazy" alt="" onerror="this.remove()">`;
const SCREEN = {
  ped() {
    const q = pedQ.trim().toLowerCase(), list = D.peds.filter(n => !q || n.includes(q));
    return `${head()}${steps()}
    <div class="find">${icon('search')}<input data-in="pedq" value="${esc(pedQ)}" placeholder="${esc(T('ped_search'))}" spellcheck="false"></div>
    ${pedNow ? `<span class="why soft">${esc(T('ped_on'))}</span>` : ''}
    <div class="fill"><div class="grid scroll" style="--n:5"><i class="glide"></i>${card(icon('character'), T('my_character'), !pedNow, 'ped', '', 'fit')}${list.map(n => card(pedPic(n), n, n === pedNow, 'ped', n, 'fit')).join('')}</div></div>
    ${nav()}`;
  },
  tattoos() {
    const on = new Set(worn().map(t => tkey(t.collection, t.name))), zoneOf = t => t.zone || (inkOf(t) || {}).z;
    return `${head()}${steps()}
    <div class="chips"><i class="glide"></i>${ZONES.map(z => `<button class="${z === zone ? 'on' : ''}" data-act="zone" data-i="${z}">${esc(T('z_' + z))}${z !== zone && worn().some(t => zoneOf(t) === z) ? '<i class="dot"></i>' : ''}</button>`).join('')}</div>
    <div class="fill"><div class="label"><b>${esc(T('tattoos'))}</b><span class="num">${worn().length} / ${D.shop.max}</span></div>
      <div class="rows scroll">${D.shop.catalogue.filter(t => t.z === zone).map(t => `<button class="row${on.has(tkey(t.c, t.n)) ? ' on' : ''}" data-act="tat" data-i="${esc(tkey(t.c, t.n))}"><b>${esc(t.l)}</b><span>${esc(T('price', t.p))}</span></button>`).join('')}</div></div>
    ${nav()}`;
  },
  parents() {
    const hb = S.headBlend, a = pair === 'shape' ? 'shapeFirst' : 'skinFirst', b = pair === 'shape' ? 'shapeSecond' : 'skinSecond', mix = pair === 'shape' ? 'shapeMix' : 'skinMix';
    const c = pair === 'shape' ? 'shapeThird' : 'skinThird';
    const ids = edit === 'mother' ? MOMS : edit === 'father' ? DADS : EVERYONE, on = hb[edit === 'mother' ? a : edit === 'father' ? b : c];
    return `${head()}${steps()}
    ${D.split ? pills('pair', [['shape', esc(T('face_pair'))], ['skin', esc(T('skin_pair'))]], pair) : ''}
    <div class="band">
      <button class="parent${edit === 'mother' ? ' on' : ''}" data-act="edit" data-i="mother"><div class="ph">${portrait(hb[a])}</div><div class="who"><span>${esc(T('mother'))}</span><b>${esc(parentName(hb[a]))}</b></div></button>
      <div class="between">${slider(T('looks_like'), 'shapeMix', hb.shapeMix)}${slider(T('skin_tone'), 'skinMix', hb.skinMix)}</div>
      <button class="parent${edit === 'father' ? ' on' : ''}" data-act="edit" data-i="father"><div class="ph">${portrait(hb[b])}</div><div class="who"><span>${esc(T('father'))}</span><b>${esc(parentName(hb[b]))}</b></div></button>
    </div>
    <div class="band third">
      <button class="parent row${edit === 'third' ? ' on' : ''}" data-act="edit" data-i="third"><div class="ph">${portrait(hb[c])}</div><div class="who"><span>${esc(T('third'))}</span><b>${esc(parentName(hb[c]))}</b></div></button>
      ${slider(T('third_share'), 'thirdMix', hb.thirdMix)}
    </div>
    <div class="fill"><div class="label"><b>${esc(T('choose_' + edit))}</b></div>
      <div class="grid scroll" style="--n:8"><i class="glide"></i>${ids.map(id => card(portrait(id), parentName(id), id === on, 'parent', id, 'portrait')).join('')}</div></div>
    ${nav()}`;
  },
  face() {
    const keys = FEATURES.find(([g]) => g === group)[1];
    return `${head()}${steps()}
    <div class="chips"><i class="glide"></i>${FEATURES.map(([g, f]) => `<button class="${g === group ? 'on' : ''}" data-act="group" data-i="${g}">${esc(T('g_' + g))}${g !== group && f.some(k => Math.abs(S.faceFeatures[k]) > .005) ? '<i class="dot"></i>' : ''}</button>`).join('')}</div>
    <div class="fill">${PADS[group] ? padHtml(PADS[group]) : ''}<div class="sliders">${keys.map(k => slider(T('f_' + k), k, S.faceFeatures[k], true)).join('')}
      ${group === 'eyes_mouth' ? `<div class="slider"><b>${esc(T('eye_colour'))}</b>${scrub('eye', S.eyeColor, 0, EYE_MAX)}</div>` : ''}</div></div>
    ${nav()}`;
  },
  hair() {
    const h = S.hair, list = D.choices.hair, cur = list.find(x => x.coll === (h.coll || 'base') && x.li === h.li);
    return `${head()}${steps()}
    <div class="fill"><div class="grid scroll" style="--n:6"><i class="glide"></i>${list.map((x, i) => { const pic = hairPic(x), mark = `#${x.li}`; return card(pic || `<span class="num">${x.li}</span>`, x.coll === 'base' ? (pic ? mark : '') : (pic ? `${x.coll} ${mark}` : x.coll), x === cur, 'hair', i, 'fit'); }).join('')}</div></div>
    <div class="band cols">
      <div><div class="label"><b>${esc(T('texture'))}</b></div>${scrub('htex', h.texture, 0, Math.max(0, (cur ? cur.textures : 1) - 1))}</div>
      <div><div class="label"><b>${esc(T('fade'))}</b></div>${scrub('fade', fadeIndex(), 0, fadeList().length, v => v ? `${v} / ${fadeList().length}` : T('none'))}</div>
      <div class="wide">${pills('htab', [['color', esc(T('colour'))], ['highlight', esc(T('highlight'))]], hairTab, 'small')}${tone(hairTab === 'color' ? 'hcolor' : 'hhigh', 'hair', h[hairTab])}</div>
    </div>
    ${nav()}`;
  },
  details() {
    const have = new Set(overlayList()), groups = OVERLAY_GROUPS.map(([g, ks]) => [g, ks.filter(k => have.has(k))]).filter(([, ks]) => ks.length);
    return `${head()}${steps()}
    <div class="fill"><div class="ovls scroll">${groups.map(([g, ks]) => `${groups.length > 1 ? `<div class="label"><b>${esc(T('og_' + g))}</b></div>` : ''}${ks.map(overlayRow).join('')}`).join('')}</div></div>
    ${nav()}`;
  },
  identity() {
    const hb = S.headBlend, ff = FKEYS.filter(k => Math.abs(S.faceFeatures[k]) > .005).length, dets = OVERLAYS.filter(k => S.headOverlays[k].opacity > 0).map(k => T('o_' + k));
    const list = stepList(), back = list[list.length - 2], on = n => list.includes(n), row = (n, pic, text) => `<div class="check"><span class="thumbs">${pic}</span><div><b>${esc(T(n))}</b><span>${esc(text)}</span></div><button class="btn sm" data-act="step" data-i="${n}">${icon('edit')}${esc(T('change'))}</button></div>`;
    return `${head()}${steps()}
    ${D.name ? `<div class="who-am"><span>${esc(T('name'))}</span><b>${esc(D.name)}</b></div>` : ''}
    <div class="fill"><div class="label"><b>${esc(T('check'))}</b><span>${esc(T('for_good'))}</span></div>
      <div class="checks">
        ${on('parents') ? row('parents', D.portraits ? portrait(hb.shapeFirst) + portrait(hb.shapeSecond) : '', T('parents_line', parentName(hb.shapeFirst), parentName(hb.shapeSecond), Math.round(hb.shapeMix * 100))) : ''}
        ${on('face') ? row('face', '', `${ff ? T('features_changed', ff) : T('as_born')}, ${T('eye_colour').toLowerCase()} ${S.eyeColor}`) : ''}
        ${on('hair') ? row('hair', hairPic(D.choices.hair.find(x => x.coll === (S.hair.coll || 'base') && x.li === S.hair.li) || { coll: '', li: -1 }) || `<i class="dotc" style="background:${rgbOf('hair', S.hair.color)}"></i>`, T('hair_line', S.hair.li, S.hair.color, S.hair.highlight)) : ''}
        ${on('details') ? row('details', '', dets.length ? dets.join(', ') : T('none')) : ''}
      </div></div>
    <div class="foot">${problem ? `<span class="why">${esc(problem)}</span>` : '<div class="grow"></div>'}${back ? `<button class="btn" data-act="step" data-i="${back}">${icon('back')}${esc(T(back))}</button>` : ''}
      <button class="btn pri hold${saving ? ' off' : ''}" data-act="save"><i></i>${icon('check')}<span>${esc(T('hold'))}</span></button></div>`;
  },
};
function shopFoot() {
  const list = shopLines(), total = list.reduce((n, s) => n + s.price, 0), pay = D.shop.pay;
  const label = !list.length ? T('nothing') : total > 0 ? T('hold_pay', total) : T('hold_save');
  return `${list.length ? `<div class="chg">${list.map(s => `<div><b>${esc(s.label)}</b><span>${esc(T('price', s.price))}</span></div>`).join('')}</div>` : ''}
    ${list.length && total > 0 && pay.length > 1 ? pills('pay', pay.map(a => [a, esc(T(a))]), payWith, 'small') : ''}
    <div class="foot">${problem ? `<span class="why">${esc(problem)}</span>` : '<div class="grow"></div>'}<button class="btn" data-act="exit">${icon('close')}${esc(T('cancel'))}</button><button class="btn pri hold${saving || !list.length ? ' off' : ''}" data-act="save"><i></i>${icon('check')}<span>${esc(label)}</span></button></div>`;
}
const exitFoot = () => D.shop ? shopFoot() : `<div class="foot">${problem ? `<span class="why">${esc(problem)}</span>` : '<div class="grow"></div>'}<button class="btn" data-act="exit">${icon('close')}${esc(T('cancel'))}</button><button class="btn pri hold${saving ? ' off' : ''}" data-act="save"><i></i>${icon('check')}<span>${esc(T('hold_save'))}</span></button></div>`;

const tools = () => `<div class="tools"><button class="ib dark" data-act="undo"${hist.length ? '' : ' disabled'} aria-label="Undo">${icon('undo')}</button><button class="ib dark" data-act="redo"${fut.length ? '' : ' disabled'} aria-label="Redo">${icon('redo')}</button>${D.exit ? '' : `<button class="ib dark" data-act="random" aria-label="Random">${icon('random')}</button>`}${pills('cam', [['face', icon('face')], ['full', icon('body')]], cam, 'dark ic')}<span class="turnhint">${icon('drag')}${esc(T('drag'))}</span></div>`;

const ui = $('#ui');
function render() {
  if (!S) return;
  NuiInstant.morph(ui, `<div class="side">${SCREEN[step]()}</div><div class="world">${tools()}</div>${modal ? modalHtml() : ''}`);
  paintTracks(); paintPads(); glides();
}
function paintPads() {
  for (const p of $$('.pad')) {
    const x = S.faceFeatures[p.dataset.x] || 0, y = S.faceFeatures[p.dataset.y] || 0;
    p.querySelector('em').style.transform = `translate(${padTo(x, p.clientWidth)}px, ${padTo(y, p.clientHeight)}px)`;
  }
}
const shownGlides = new WeakSet();
function glides() {
  for (const g of $$('.glide')) {
    const on = g.parentElement.querySelector(':scope > .on');
    if (!on) { g.style.opacity = 0; shownGlides.delete(g); continue; }
    const first = !shownGlides.has(g);
    if (first) g.classList.add('still');
    g.style.width = on.offsetWidth + 'px'; g.style.height = on.offsetHeight + 'px'; g.style.transform = `translate(${on.offsetLeft}px, ${on.offsetTop}px)`;
    if (first) { void g.offsetWidth; g.classList.remove('still'); }
    g.style.opacity = 1; shownGlides.add(g);
  }
}
function paintTracks() {
  for (const t of $$('.track')) {
    const v = +t.dataset.v, w = t.clientWidth, i = t.querySelector('i');
    t.querySelector('em').style.transform = `translateX(${v * w}px)`;
    i.style.transform = t.classList.contains('mid') ? `translateX(${Math.min(v, .5) * w}px) scaleX(${Math.abs(v - .5)})` : `scaleX(${v})`;
  }
}
function setTrack(k, v) {
  if (k === 'shapeMix' || k === 'skinMix' || k === 'thirdMix') S.headBlend[k] = Math.round(v * 100) / 100;
  else if (k === 'opacity') S.headOverlays[overlay].opacity = Math.round(v * 100) / 100;
  else S.faceFeatures[k] = Math.round((v * 2 - 1) * 100) / 100;
  send();
}

ui.addEventListener('click', e => {
  const b = e.target.closest('[data-act]'); if (!b || b.disabled) return;
  const a = b.dataset.act, i = b.dataset.i, n = +i, hb = S.headBlend;
  problem = '';
  const row = b.closest('[data-o]'); if (row) aimAt(row.dataset.o);
  switch (a) {
    case 'step': turn(i); break;
    case 'ped': pedNow = i; post('creatorPed', { model: i, head: S }); render(); break;
    case 'pair': pair = i; render(); break;
    case 'edit': edit = i; render(); break;
    case 'parent': {
      const key = edit === 'mother' ? 'First' : edit === 'father' ? 'Second' : 'Third';
      if (D.split) hb[pair + key] = n;
      else { hb['shape' + key] = n; hb['skin' + key] = n; }
      commit(); break;
    }
    case 'group': group = i; render(); break;
    case 'eye': S.eyeColor = n; commit(); break;
    case 'hair': { const x = D.choices.hair[n]; if (x) { S.hair.coll = x.coll; S.hair.li = x.li; S.hair.texture = 0; commit(); } break; }
    case 'htex': S.hair.texture = n; commit(); break;
    case 'fade': { const f = fadeList()[n - 1]; S.fade = f ? { collection: f.c, name: f.n } : false; commit(); break; }
    case 'htab': hairTab = i; render(); break;
    case 'hcolor': S.hair.color = n; commit(); break;
    case 'hhigh': S.hair.highlight = n; commit(); break;
    case 'opal': palOpen = palOpen === overlay ? '' : overlay; render(); break;
    case 'ostyle': S.headOverlays[overlay].style = n; if (!S.headOverlays[overlay].opacity) S.headOverlays[overlay].opacity = .8; commit(); break;
    case 'ocolor': S.headOverlays[overlay].color = n; commit(); break;
    case 'undo': undo(); break;
    case 'redo': redo(); break;
    case 'random': random(); break;
    case 'pay': payWith = i; render(); break;
    case 'zone': zone = i; post('cam', { preset: ZONE_CAM[zone], tx: .71 }); render(); break;
    case 'tat': {
      const c = inkBy.get(i), list = worn(), at = list.findIndex(t => tkey(t.collection, t.name) === i);
      if (at >= 0) list.splice(at, 1);
      else if (list.length >= D.shop.max) { problem = T('tattoo_max'); render(); break; }
      else if (c) list.push({ collection: c.c, name: c.n, zone: c.z });
      S.tattoos = list; commit(); break;
    }
    case 'cam': cam = i; post('cam', { preset: i, tx: .71 }); render(); break;
    case 'exit': post('creatorExit'); break;
    case 'data': modal = { mode: 'export', fmt: 'json', text: '', found: null }; render(); break;
    case 'close': modal = null; render(); break;
    case 'dmode': modal.mode = i; render(); break;
    case 'fmt': modal.fmt = i; render(); break;
    case 'copy': { const t = $('.code.out'); const r = document.createRange(); r.selectNodeContents(t); const s = getSelection(); s.removeAllRanges(); s.addRange(r); document.execCommand('copy'); b.querySelector('span').textContent = T('copied'); break; }
    case 'apply': if (modal.found && modal.found.v) { Object.assign(S, modal.found.v); modal = null; commit(); } break;
  }
});
function turn(to) {
  const list = stepList(), dir = list.indexOf(to) < list.indexOf(step) ? -1 : 1;
  step = to; camFor(); keep(); render();
  const side = $('.side');
  side.style.setProperty('--dir', dir + 'rem');
  side.classList.remove('turn'); void side.offsetWidth; side.classList.add('turn');
}
// the overlay a row control acts on; chest hair and body blemishes are shown on the torso
function aimAt(k) {
  overlay = k;
  const want = BODY_OVERLAYS.includes(k) ? 'torso' : 'face';
  if (want !== cam) { cam = want; post('cam', { preset: cam, tx: .71 }); }
}
function camFor() {
  const want = step === 'parents' || step === 'identity' ? cam : 'face';
  if (want !== cam) { cam = want; }
  post('cam', { preset: cam, tx: .71 });
}
function random() {
  const r = n => Math.floor(Math.random() * n), hb = S.headBlend;
  if (step === 'parents') { const m = MOMS[r(MOMS.length)], d = DADS[r(DADS.length)]; Object.assign(hb, { shapeFirst: m, shapeSecond: d, skinFirst: D.split ? MOMS[r(MOMS.length)] : m, skinSecond: D.split ? DADS[r(DADS.length)] : d, shapeMix: Math.round(Math.random() * 100) / 100, skinMix: Math.round(Math.random() * 100) / 100 }); }
  if (step === 'face') for (const k of FKEYS) S.faceFeatures[k] = Math.round((Math.random() * 1.2 - .6) * 100) / 100;
  if (step === 'hair') { const x = D.choices.hair[r(D.choices.hair.length)]; Object.assign(S.hair, { coll: x.coll, li: x.li, texture: r(Math.max(1, x.textures)), color: r(64), highlight: r(64) }); }
  if (step === 'details') for (const k of OVERLAYS) S.headOverlays[k] = { style: r(Math.max(1, D.choices.overlays[k] || 1)), opacity: Math.random() < .5 ? 0 : Math.round((.4 + Math.random() * .6) * 100) / 100, color: r(64), secondColor: 0 };
  commit();
}

ui.addEventListener('pointerdown', e => {
  const t = e.target.closest('.track'), hold = e.target.closest('.hold'), pad = e.target.closest('.pad');
  if (pad) {
    pad.setPointerCapture(e.pointerId);
    const set = ev => {
      const r = pad.getBoundingClientRect(), f = S.faceFeatures;
      f[pad.dataset.x] = padFrom(ev.clientX - r.left, r.width);
      f[pad.dataset.y] = padFrom(ev.clientY - r.top, r.height);
      for (const k of [pad.dataset.x, pad.dataset.y]) { const tr = $(`.track[data-k="${k}"]`); if (tr) tr.dataset.v = (f[k] + 1) / 2; }
      paintPads(); paintTracks(); send();
    };
    pad.classList.add('drag'); set(e); pad.onpointermove = set;
    pad.onpointerup = () => { pad.onpointermove = null; pad.classList.remove('drag'); commit(); };
  }
  if (t) {
    const row = t.closest('[data-o]'); if (row) aimAt(row.dataset.o);
    t.setPointerCapture(e.pointerId);
    const set = ev => { const r = t.getBoundingClientRect(), v = clamp((ev.clientX - r.left) / r.width, 0, 1); t.dataset.v = v; paintTracks(); setTrack(t.dataset.k, v); paintPads(); };
    set(e); t.onpointermove = set; t.onpointerup = () => { t.onpointermove = null; commit(); };
  }
  if (hold && !hold.classList.contains('off')) {
    const bar = hold.querySelector('i'), t0 = performance.now(); let raf, fired = false;
    const tick = () => { const k = Math.min(1, (performance.now() - t0) / 1200); bar.style.transform = `scaleX(${k})`; if (k < 1) raf = requestAnimationFrame(tick); else { fired = true; save(); } };
    raf = requestAnimationFrame(tick);
    const stop = () => { cancelAnimationFrame(raf); if (!fired) bar.style.transform = 'scaleX(0)'; removeEventListener('pointerup', stop); };
    addEventListener('pointerup', stop);
  }
});
async function save() {
  clearTimeout(draftTimer);
  saving = true; render();
  const r = await post('creatorSave', { head: S, pay: payWith });
  saving = false;
  if (!r.ok) { problem = T(r.why === 'done' ? 'not_now' : ['money', 'far', 'tattoo_max'].includes(r.why) ? r.why : 'failed'); render(); }
}

let drag = null;
const onEmpty = el => !el.closest('.side, .tools, .modal');
document.addEventListener('mousedown', e => { if (S && e.button === 0 && onEmpty(e.target)) drag = { x: e.clientX, y: e.clientY }; });
document.addEventListener('mouseup', () => { drag = null; });
let camQ = null;
document.addEventListener('mousemove', e => {
  if (!drag) return;
  const dx = e.clientX - drag.x, dy = e.clientY - drag.y; drag = { x: e.clientX, y: e.clientY };
  if (!camQ) requestAnimationFrame(() => { post('cam', camQ); camQ = null; });
  camQ = { dx: (camQ ? camQ.dx : 0) + dx, dy: (camQ ? camQ.dy : 0) + dy };
});
document.addEventListener('wheel', e => { if (S && onEmpty(e.target)) post('cam', { zoom: e.deltaY > 0 ? .15 : -.15 }); }, { passive: true });
document.addEventListener('keydown', e => {
  if (!S || (e.target.closest && e.target.closest('input, textarea'))) return;
  if (e.key === 'Escape' && modal) { modal = null; render(); }
  if (e.ctrlKey && e.key === 'z') { e.preventDefault(); undo(); }
  if (e.ctrlKey && e.key === 'y') { e.preventDefault(); redo(); }
});
addEventListener('resize', () => { paintTracks(); paintPads(); glides(); });

// import and export: illenium-appearance JSON and the Menyoo / GTA Online OutfitPedData XML
const XML_OVERLAYS = ['blemishes', 'beard', 'eyebrows', 'ageing', 'makeUp', 'blush', 'complexion', 'sunDamage', 'lipstick', 'moleAndFreckles', 'chestHair', 'bodyBlemishes'];
const XML_FEATURES = ['noseWidth', 'nosePeakHigh', 'nosePeakSize', 'noseBoneHigh', 'nosePeakLowering', 'noseBoneTwist', 'eyeBrownHigh', 'eyeBrownForward', 'cheeksBoneHigh', 'cheeksBoneWidth', 'cheeksWidth', 'eyesOpening', 'lipsThickness', 'jawBoneWidth', 'jawBoneBackSize', 'chinBoneLowering', 'chinBoneLenght', 'chinBoneSize', 'chinHole', 'neckThickness'];
const MODEL_HASH = { m: '0x705e61f2', f: '0x9c9effd8' };
const n2 = v => Number.isFinite(+v) ? +v : 0;
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
function exportText(fmt = modal.fmt) {
  const look = { model: D.gender === 'f' ? 'mp_f_freemode_01' : 'mp_m_freemode_01', headBlend: S.headBlend, faceFeatures: S.faceFeatures, headOverlays: S.headOverlays,
    hair: { style: S.hair.style, texture: S.hair.texture, color: S.hair.color, highlight: S.hair.highlight }, eyeColor: S.eyeColor };
  if (fmt === 'json') return JSON.stringify(look, null, 2);
  const hb = S.headBlend;
  return `<?xml version="1.0" encoding="ISO-8859-1"?>
<OutfitPedData>
\t<ModelHash>${MODEL_HASH[D.gender]}</ModelHash>
\t<PedProperties>
\t\t<HeadFeatures WasInArray="true">
\t\t\t<ShapeAndSkinTone>
\t\t\t\t<ShapeFatherId>${hb.shapeFirst}</ShapeFatherId>
\t\t\t\t<ShapeMotherId>${hb.shapeSecond}</ShapeMotherId>
\t\t\t\t<ShapeOverrideId>${hb.shapeThird}</ShapeOverrideId>
\t\t\t\t<ToneFatherId>${hb.skinFirst}</ToneFatherId>
\t\t\t\t<ToneMotherId>${hb.skinSecond}</ToneMotherId>
\t\t\t\t<ToneOverrideId>${hb.skinThird}</ToneOverrideId>
\t\t\t\t<ShapeVal>${hb.shapeMix}</ShapeVal>
\t\t\t\t<ToneVal>${hb.skinMix}</ToneVal>
\t\t\t\t<OverrideVal>${hb.thirdMix}</OverrideVal>
\t\t\t</ShapeAndSkinTone>
\t\t\t<HairColour>${S.hair.color}</HairColour>
\t\t\t<HairColourStreaks>${S.hair.highlight}</HairColourStreaks>
\t\t\t<EyeColour>${S.eyeColor}</EyeColour>
\t\t\t<FacialFeatures>
${XML_FEATURES.map((k, i) => `\t\t\t\t<_${i}>${S.faceFeatures[k]}</_${i}>`).join('\n')}
\t\t\t</FacialFeatures>
\t\t\t<Overlays>
${XML_OVERLAYS.map((k, i) => { const o = S.headOverlays[k]; return `\t\t\t\t<_${i} index="${o.style}" colour="${o.color}" colourSecondary="${o.secondColor}" opacity="${o.opacity}" />`; }).join('\n')}
\t\t\t</Overlays>
\t\t</HeadFeatures>
\t</PedProperties>
</OutfitPedData>`;
}
function readFile(text) {
  text = text.trim(); if (!text) return null;
  const unit = v => clamp(n2(v), -1, 1), int = (v, max) => clamp(Math.round(n2(v)), 0, max);
  const ov = (k, o) => ({ style: int(o.style, Math.max(0, (D.choices.overlays[k] || 1) - 1)), opacity: clamp(n2(o.opacity), 0, 1), color: int(o.color, 63), secondColor: int(o.secondColor, 63) });
  try {
    const v = JSON.parse(JSON.stringify({ headBlend: S.headBlend, faceFeatures: S.faceFeatures, headOverlays: S.headOverlays, hair: S.hair, eyeColor: S.eyeColor }));
    let fmt;
    if (text[0] === '{') {
      const d = JSON.parse(text); fmt = 'illenium-appearance JSON';
      if (!d.headBlend || !d.faceFeatures) return { bad: T('bad_json') };
      for (const k of Object.keys(v.headBlend)) if (d.headBlend[k] !== undefined) v.headBlend[k] = n2(d.headBlend[k]);
      for (const k of XML_FEATURES) if (d.faceFeatures[k] !== undefined) v.faceFeatures[k] = unit(d.faceFeatures[k]);
      for (const k of XML_OVERLAYS) if (d.headOverlays && d.headOverlays[k]) v.headOverlays[k] = ov(k, d.headOverlays[k]);
      if (d.hair) Object.assign(v.hair, { color: int(d.hair.color, 63), highlight: int(d.hair.highlight, 63) });
      if (d.eyeColor !== undefined) v.eyeColor = int(d.eyeColor, EYE_MAX);
    } else if (text[0] === '<') {
      const x = new DOMParser().parseFromString(text, 'text/xml'); if (x.querySelector('parsererror')) return { bad: T('bad_xml') };
      const hash = ((x.querySelector('ModelHash') || {}).textContent || '').trim().toLowerCase();
      if (hash !== MODEL_HASH[D.gender]) return { bad: T('bad_model') };
      const g = x.querySelector('ShapeAndSkinTone'), f = x.querySelector('FacialFeatures'), o = x.querySelector('Overlays'), t = sel => x.querySelector(sel);
      if (!g || !f) return { bad: T('bad_xml') };
      const r = tag => n2((g.querySelector(tag) || {}).textContent);
      Object.assign(v.headBlend, { shapeFirst: r('ShapeFatherId'), shapeSecond: r('ShapeMotherId'), shapeThird: r('ShapeOverrideId'), skinFirst: r('ToneFatherId'), skinSecond: r('ToneMotherId'), skinThird: r('ToneOverrideId'), shapeMix: r('ShapeVal'), skinMix: r('ToneVal'), thirdMix: r('OverrideVal') });
      XML_FEATURES.forEach((k, i) => { v.faceFeatures[k] = unit((f.querySelector('_' + i) || {}).textContent); });
      if (o) XML_OVERLAYS.forEach((k, i) => { const nd = o.querySelector('_' + i); if (nd) v.headOverlays[k] = ov(k, { style: nd.getAttribute('index'), opacity: nd.getAttribute('opacity'), color: nd.getAttribute('colour'), secondColor: nd.getAttribute('colourSecondary') }); });
      if (t('HairColour')) v.hair.color = int(t('HairColour').textContent, 63);
      if (t('HairColourStreaks')) v.hair.highlight = int(t('HairColourStreaks').textContent, 63);
      if (t('EyeColour')) v.eyeColor = int(t('EyeColour').textContent, EYE_MAX);
      fmt = 'Menyoo / GTA Online XML';
    } else return { bad: T('bad_text') };
    for (const k of ['shapeFirst', 'shapeSecond', 'shapeThird', 'skinFirst', 'skinSecond', 'skinThird']) v.headBlend[k] = int(v.headBlend[k], 45);
    for (const k of ['shapeMix', 'skinMix', 'thirdMix']) v.headBlend[k] = clamp(v.headBlend[k], 0, 1);
    const nf = XML_FEATURES.filter(k => v.faceFeatures[k] !== S.faceFeatures[k]).length, no = XML_OVERLAYS.filter(k => !same(v.headOverlays[k], S.headOverlays[k])).length;
    const rows = [[T('parents'), `${parentName(v.headBlend.shapeFirst)}, ${parentName(v.headBlend.shapeSecond)}`, !same(v.headBlend, S.headBlend)],
      [T('face'), nf ? T('features_changed', nf) : T('no_change'), nf > 0],
      [T('details'), no ? T('overlays_changed', no) : T('no_change'), no > 0],
      [T('hair'), T('colour_line', v.hair.color, v.hair.highlight), v.hair.color !== S.hair.color || v.hair.highlight !== S.hair.highlight],
      [T('eye_colour'), String(v.eyeColor), v.eyeColor !== S.eyeColor]];
    return { fmt, v, rows };
  } catch (err) { return { bad: T('bad_text') }; }
}
function resultHtml() {
  const f = modal.found;
  return `<div class="found">${f ? f.bad ? `<i class="bad"></i>${esc(f.bad)}` : `<i></i>${esc(f.fmt)}` : ''}</div>
    <div class="chg">${f && f.rows ? f.rows.map(([n, t, c]) => `<div class="${c ? '' : 'keep'}"><b>${esc(n)}</b><span>${esc(t)}</span></div>`).join('') : ''}</div>
    <div class="row"><button class="btn" data-act="close">${esc(T('cancel'))}</button><button class="btn pri${f && f.v ? '' : ' off'}" data-act="apply">${esc(T('apply'))}</button></div>`;
}
function modalHtml() {
  const exp = modal.mode === 'export';
  return `<div class="shade" data-act="close"></div><div class="modal">
    <div class="head"><h1>${esc(T('file'))}</h1><button class="ib" data-act="close" aria-label="Close">${icon('close')}</button></div>
    <div class="row">${pills('dmode', [['export', esc(T('export'))], ['import', esc(T('import'))]], modal.mode)}${exp ? pills('fmt', [['json', 'JSON'], ['xml', 'XML']], modal.fmt) : ''}</div>
    ${exp ? `<pre class="code out">${esc(exportText())}</pre><div class="row"><button class="btn pri" data-act="copy">${icon('copy')}<span>${esc(T('copy'))}</span></button></div>`
      : `<textarea class="code in" data-paste placeholder="${esc(T('paste_hint'))}" spellcheck="false">${esc(modal.text)}</textarea><div class="result">${resultHtml()}</div>`}
  </div>`;
}
ui.addEventListener('input', e => {
  if (e.target.dataset.in === 'pedq') { pedQ = e.target.value; render(); return; }
  if (e.target.dataset.paste === undefined) return;
  modal.text = e.target.value; modal.found = readFile(modal.text);
  NuiInstant.morph($('.result'), resultHtml());
});

async function loadPics() {
  if (pics || !D.pictures) return;
  try { const list = await fetch('../pics/index.json').then(r => r.json()); pics = new Map(list.map(f => [f.toLowerCase(), f])); } catch (err) { pics = new Map(); }
}
window.addEventListener('message', async e => {
  const d = e.data || {};
  if (d.pfxCreator === 'open') {
    D = d.data; S = JSON.parse(JSON.stringify(D.head)); S.hair.coll = S.hair.coll || 'base';
    last = snap(); hist.length = 0; fut.length = 0;
    const list = stepList();
    pedNow = D.ped || ''; pedQ = '';
    step = list.includes(D.step) ? D.step : D.peds && pedNow ? 'ped' : D.exit ? list[D.shop ? 0 : 1] : list[0];
    payWith = D.shop ? D.shop.pay[0] : null;
    zone = 'ZONE_TORSO';
    inkBy = new Map(((D.shop && D.shop.catalogue) || []).map(t => [tkey(t.c, t.n), t])); pair = 'shape'; edit = 'mother'; group = 'nose'; overlay = 'eyebrows'; hairTab = 'color'; modal = null; cam = 'face'; problem = ''; saving = false;
    document.documentElement.lang = D.lang || 'en';
    await loadPics();
    render();
    void ui.offsetWidth;
    document.body.classList.add('on');
    render();
  } else if (d.pfxCreator === 'close') {
    clearTimeout(draftTimer);
    S = null; D = null; document.body.classList.remove('on');
    setTimeout(() => { if (!document.body.classList.contains('on')) ui.replaceChildren(); }, 220);
  }
});
