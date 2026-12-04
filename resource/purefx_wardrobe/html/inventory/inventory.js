'use strict';
const BASE = window.PFX_BASE || location.href, RES = new URL(BASE).hostname.replace(/^cfx-nui-/, '') || 'purefx_wardrobe';
const $ = (q, r = document) => r.querySelector(q), $$ = (q, r = document) => [...r.querySelectorAll(q)];
const clamp = (v, a, b) => Math.max(a, Math.min(b, v)), GAP = .4375, EASE = 'cubic-bezier(.23,1,.32,1)';
const st = $('#st');
const S = { open: false, ped: false, hair: false, me: null, others: [], at: null, worn: {}, list: {}, slots: [], layout: 'belt', sel: null, amt: 1, all: false, q: '', got: {}, people: [], texts: {}, gives: true, menus: false, name: '', cash: null, bank: null };
const ON = { hats: [.43, .03], masks: [.47, .088], chains: [.46, .15], decals: [.4, .2], tops: [.27, .24], gear: [.36, .36], bracelets: [.08, .465], legs: [.38, .64], glasses: [.54, .068], ears: [.58, .072], bags: [.68, .19], vests: [.62, .26], watches: [.92, .465], gloves: [.91, .52], shoes: [.76, .95] };

const el = (t, c, h) => { const e = document.createElement(t); if (c) e.className = c; if (h) e.innerHTML = h; return e; };
const txt = (e, s) => { if (e.textContent !== s) e.textContent = s; return e; };
const use = id => `<svg><use href="#${id}"/></svg>`;
const T = k => S.texts['inv_' + k] || k;
const rem = () => parseFloat(getComputedStyle(document.documentElement).fontSize);
const word2 = t => typeof t === 'string' && t[0] === '@' ? T(t.slice(1)) : t;
const money = n => '$' + Number(n).toLocaleString('en-US');
const same = (a, b) => !!a && !!b && a.i === b.i && a.s === b.s;

async function lua(name, data) {
  if (window.PFX_LUA) return window.PFX_LUA(name, data || {});
  try { const r = await fetch(`https://${RES}/${name}`, { method: 'POST', headers: { 'Content-Type': 'application/json; charset=UTF-8' }, body: JSON.stringify(data || {}) }); return await r.json(); } catch (e) { return {}; }
}

let asked = 0, line = Promise.resolve();
const answers = new Map();
const post = m => parent.postMessage({ pfx: 1, ...m }, '*');
function send(act, args) {
  const id = ++asked;
  return new Promise(done => {
    const stop = setTimeout(() => { answers.delete(id); done({ ok: false }); }, 10000);
    answers.set(id, r => { clearTimeout(stop); done(r || {}); });
    post({ t: 'do', id, act, args });
  });
}
function ask(act, args) {
  const run = () => send(act, args), p = line.then(run, run);
  line = p;
  return p;
}

const inv = id => id === 'me' ? S.me : S.others.find(o => o.id === id);
const other = () => S.others.find(o => o.id === S.at) || S.others[0] || null;
const key = a => a.i + ':' + a.s;
const cloth = a => S.list[key(a)] || null;
const itemAt = a => { if (a.i === 'w') { const p = S.worn[a.s]; return p ? { n: '#worn', l: p.label, desc: p.desc, img: p.img, c: 1, w: 0, p: 1 } : null; } const v = inv(a.i); return v && v.items[a.s] || null; };
const setAt = (a, v) => { const o = inv(a.i); if (!o) return; if (v) o.items[a.s] = v; else delete o.items[a.s]; };
// A clothing piece outside the pockets list (another container, the ground, a slot the list has not caught up with):
// its picture and name come from its own data, asked of Lua once per piece and kept.
const pics = new Map(), wantPics = new Set();
let askingPics = false;
function picOf(v) {
  const text = v && (v.m || v.k);
  if (typeof text !== 'string' || !text.includes('"coll"')) return null;
  if (pics.has(text)) return pics.get(text);
  wantPics.add(text);
  if (!askingPics) queueMicrotask(askPics);
  return null;
}
async function askPics() {
  if (askingPics || !wantPics.size) return;
  askingPics = true;
  const list = [...wantPics].slice(0, 60);
  for (const t of list) wantPics.delete(t);
  const r = await lua('packPics', { list });
  const got = Array.isArray(r.pics) ? r.pics : [];
  list.forEach((t, i) => pics.set(t, got[i] && typeof got[i] === 'object' ? got[i] : null));
  askingPics = false;
  if (S.open && S.me) draw();
  if (wantPics.size) askPics();
}
const nameOf = (a, v) => { const p = cloth(a); if (p) return p.label; const q = picOf(v); return q && q.label || v.l; };
const stacks = (a, b) => a.s && b.s && a.n === b.n && a.k === b.k;
const wantOf = (n, half) => half ? Math.max(1, Math.floor(n / 2)) : S.all ? n : Math.min(n, Math.max(1, S.amt));
const amount = (v, half) => half || (!S.all && S.amt > 1) ? wantOf(v.c, half) : v.c;
function freeSlot(o, from) { for (let s = from || 1; s <= o.slots; s++) if (!o.items[s]) return s; return 0; }
function room(o, v) {
  if (v.s) for (const s in o.items) if (stacks(o.items[s], v)) return +s;
  return o.id === 'me' ? freeSlot(o, o.hot + 1) || freeSlot(o) : freeSlot(o);
}
const part = (v, n) => ({ ...v, c: n, w: v.c ? v.w * n / v.c : 0 });

const cells = new Map(), pins = {}, sides = [[], []], glides = new Map();
function glide(box, on) {
  let g = glides.get(box);
  if (!g) { g = { e: el('i', 'selg'), hid: true }; glides.set(box, g); }
  if (g.e.parentNode !== box) { box.prepend(g.e); g.hid = true; }
  if (!on) { g.hid = true; g.e.style.opacity = 0; return; }
  if (g.hid) g.e.classList.add('still');
  const tilt = S.layout === 'mat' ? on.style.getPropertyValue('--tilt') || (on.style.getPropertyValue('--bow') ? `translateX(${on.style.getPropertyValue('--bow')})` : '') : '';
  g.e.style.width = on.offsetWidth + 'px';
  g.e.style.height = on.offsetHeight + 'px';
  g.e.style.transform = `translate(${on.offsetLeft}px, ${on.offsetTop}px) ${tilt}`;
  if (g.hid) { void g.e.offsetWidth; g.e.classList.remove('still'); g.hid = false; }
  g.e.style.opacity = 1;
}

function makeCell(i, s, box) {
  const c = el('div', 'cell'), k = i + ':' + s;
  c.dataset.i = i;
  c.dataset.s = s;
  cells.set(k, c);
  box.appendChild(c);
  return c;
}
function gridFor(box, id, from, to) {
  const want = [];
  for (let s = from; s <= to; s++) want.push(id + ':' + s);
  if (box.dataset.sig === want.join()) return;
  box.dataset.sig = want.join();
  for (const c of $$(':scope > .cell', box)) { cells.delete(c.dataset.i + ':' + c.dataset.s); c.remove(); }
  for (let s = from; s <= to; s++) makeCell(id, s, box);
}
const gridsOf = new Map();
let gridKey = '';
function build() {
  const want = [S.me.slots, S.me.hot, S.at, ...S.others.map(o => `${o.id}/${o.slots}`)].join('|');
  if (want === gridKey) return;
  gridKey = want;
  gridFor($('[data-g=hot]'), 'me', 1, S.me.hot);
  gridFor($('[data-g=pk]'), 'me', S.me.hot + 1, S.me.slots);
  const holder = $('.ot .grids');
  for (const [id, g] of gridsOf) if (!inv(id)) { for (const c of $$('.cell', g)) cells.delete(c.dataset.i + ':' + c.dataset.s); glides.delete(g); g.remove(); gridsOf.delete(id); }
  for (const o of S.others) {
    let g = gridsOf.get(o.id);
    if (!g) { g = el('div', 'grid'); g.dataset.o = o.id; gridsOf.set(o.id, g); holder.appendChild(g); }
    gridFor(g, o.id, 1, o.slots);
  }
}
function buildWorn() {
  if (!S.slots.length || cells.has('w:' + S.slots[0].key)) return;
  const at = s => ON[s.icon], low = s => at(s) ? at(s)[1] : 1;
  for (const s of S.slots.filter(at)) sides[at(s)[0] < .5 ? 0 : 1].push(s);
  for (const s of S.slots.filter(s => !at(s))) sides[sides[0].length > sides[1].length ? 1 : 0].push(s);
  sides.forEach((list, n) => {
    for (const s of list.sort((a, b) => low(a) - low(b))) {
      makeCell('w', s.key, $(n ? '[data-g=wr]' : '[data-g=wl]')).dataset.icon = s.icon;
      if (!at(s)) continue;
      const g = pins[s.key] = document.createElementNS('http://www.w3.org/2000/svg', 'g');
      for (const t of ['path', 'circle']) g.appendChild(document.createElementNS(g.namespaceURI, t));
      $('.pins').appendChild(g);
    }
  });
  const off = el('button', 'off', use('pf-hanger'));
  off.append(T('all_off'));
  off.onclick = allOff;
  const hair = el('button', 'off hair', use('pf-hide-hair'));
  hair.append(T('hide_hair'));
  hair.onclick = hideHair;
  const size = [sides[0].length, sides[1].length];
  for (const b of [off, hair]) { const n = size[0] < size[1] ? 0 : 1; $(n ? '[data-g=wr]' : '[data-g=wl]').append(b); size[n]++; }
}
const column = s => [...sides[s].map(x => cells.get('w:' + x.key)), ...$$(`[data-g=${s ? 'wr' : 'wl'}] > .off`)].filter(Boolean);
function paintHair() {
  const b = $('.off.hair');
  if (!b) return;
  b.classList.toggle('is-on', S.hair);
  b.setAttribute('aria-pressed', String(S.hair));
}
async function hideHair() {
  S.hair = !S.hair;
  paintHair();
  const r = await lua('hairHide', { on: S.hair });
  if (typeof r.on === 'boolean' && r.on !== S.hair) { S.hair = r.on; paintHair(); }
}

function art(c, url, icon) {
  const sig = (url || '') + '|' + (icon || '');
  if (c.dataset.art === sig) return;
  c.dataset.art = sig;
  for (const e of $$('.art', c)) e.remove();
  if (icon) c.insertAdjacentHTML('afterbegin', `<svg class="art"><use href="#${icon}"/></svg>`);
  if (!url) return;
  const m = new Image();
  m.className = 'art';
  m.alt = '';
  m.decoding = 'sync';
  m.draggable = false;
  m.onload = () => { const g = $('svg.art', c); if (g && m.parentNode === c) g.remove(); };
  m.onerror = () => m.remove();
  m.src = url;
  c.prepend(m);
}
function word(c, cls, text) {
  let t = $('.' + cls, c);
  if (!text) { if (t) t.remove(); return; }
  if (!t) { t = el('span', cls); c.appendChild(t); }
  txt(t, text);
}
function drawCell(c, a) {
  const v = itemAt(a), p = cloth(a), w = a.i === 'w', hot = a.i === 'me' && a.s <= S.me.hot;
  const q = !w && !p && v ? picOf(v) : null, own = !!(q && q.img);
  const pic = w ? v && v.img : p ? p.img : own ? q.img : v && v.img;
  const had = c.dataset.n;
  art(c, v ? pic : null, v ? (pic ? (w || p || own ? null : 'pf-item') : w ? 'pf-' + c.dataset.icon : 'pf-item') : w ? 'pf-' + c.dataset.icon : null);
  c.dataset.n = v ? v.n + (p ? p.id : '') : '';
  if (v && had !== undefined && had !== c.dataset.n) { const e = $('.art', c); if (e) e.animate([{ transform: 'translate(-50%,-50%) scale(.82)' }, { transform: 'translate(-50%,-50%)' }], { duration: 260, easing: EASE }); }
  word(c, 'nm', v && !w ? nameOf(a, v) : '');
  word(c, 'q', v && v.p != null && !w ? money(v.p) : v && v.c > 1 ? String(v.c) : '');
  word(c, 'k', hot ? String(a.s) : '');
  let d = $('.du', c);
  if (v && v.d != null) { if (!d) { d = el('span', 'du', '<i></i>'); c.appendChild(d); } d.firstChild.style.transform = `scaleX(${clamp(v.d, 0, 100) / 100})`; d.classList.toggle('low', v.d < 25); } else if (d) d.remove();
  c.classList.toggle('it', !!v);
  c.classList.toggle('pic', !!v && !!pic && (w || !!p || own));
  c.classList.toggle('sel', !!v && same(S.sel, a));
  c.classList.toggle('dim', !w && !!S.q && (!v || !nameOf(a, v).toLowerCase().includes(S.q)));
  c.classList.toggle('no', !!v && !!v.lock);
}

const addr = c => ({ i: c.dataset.i, s: c.dataset.i === 'w' ? c.dataset.s : +c.dataset.s });
const kilo = g => (g / 1000).toFixed(1);
const weigh = o => Object.values(o.items).reduce((n, v) => n + (v.w || 0), 0);
function weight(box, o, keep) {
  const off = !o || !o.max;
  box.hidden = off && !keep;
  box.style.visibility = off ? 'hidden' : '';
  if (off) return;
  const now = weigh(o);
  txt($('span', box), `${kilo(now)} / ${kilo(o.max)} ${S.unit || 'kg'}`);
  $('u i', box).style.transform = `scaleX(${Math.min(1, now / o.max)})`;
  box.classList.toggle('full', now > o.max * .9);
}
function tabs() {
  const o = other(), head = $('.ot .top'), pills = $('.tabs', head), many = S.others.length > 1;
  $('.ot').hidden = !o;
  if (!o) return;
  $('h2', head).hidden = many;
  txt($('h2', head), word2(o.label));
  pills.hidden = !many;
  const have = $$('button', pills);
  if (many && (have.length !== S.others.length || have.some((b, n) => b.dataset.o !== S.others[n].id))) {
    for (const b of have) b.remove();
    for (const x of S.others) { const b = el('button'); b.dataset.o = x.id; b.onclick = e => { if (e.detail) b.blur(); if (S.at === x.id) return; S.at = x.id; S.sel = null; draw(); }; pills.appendChild(b); }
  }
  let on = null;
  for (const b of $$('button', pills)) { txt(b, word2(inv(b.dataset.o).label)); b.classList.toggle('on', b.dataset.o === o.id); if (b.dataset.o === o.id) on = b; }
  weight($('.ot .wt'), o, many);
  if (many) glide(pills, on);
  for (const [id, g] of gridsOf) g.hidden = id !== o.id;
}
function draw() {
  if (!S.me) return;
  S.at = other() ? other().id : null;
  build();
  buildWorn();
  txt($('.pk h2'), S.name);
  for (const k of ['cash', 'bank']) { const e = $('.' + k); e.hidden = S[k] == null; if (S[k] != null) txt($('b', e), money(S[k])); }
  tabs();
  for (const c of cells.values()) drawCell(c, addr(c));
  for (const box of [$('[data-g=pk]'), $('[data-g=hot]'), $('[data-g=wl]'), $('[data-g=wr]'), ...gridsOf.values()]) if (!box.hidden) glide(box, $(':scope > .cell.sel', box));
  weight($('.pk .wt'), S.me);
  if ($('.off:not(.hair)')) $('.off:not(.hair)').disabled = !Object.keys(S.worn).length;
  people();
  actions();
}
const callOf = p => p.name || 'ID ' + p.id;
function people() {
  const box = $('.ppl'), have = new Map($$('.who', box).map(b => [b.dataset.p, b]));
  $('.gv').hidden = !S.gives;
  for (const [id, b] of have) if (!S.people.some(p => String(p.id) === id)) b.remove();
  for (const p of S.people) {
    let b = have.get(String(p.id));
    if (!b) { b = el('button', 'who', use('pf-body') + '<b></b><span class="got"></span><em class="num"></em>'); b.dataset.p = p.id; b.onclick = () => { if (S.sel && S.sel.i === 'me') give(S.sel, p); }; box.appendChild(b); }
    txt($('b', b), callOf(p));
    txt($('em', b), p.name ? 'ID ' + p.id : '');
    txt($('.got', b), S.got[p.id] || '');
  }
  $('.gv .none').hidden = S.people.length > 0;
}
function actions() {
  const v = S.sel && itemAt(S.sel), o = S.sel && inv(S.sel.i), mine = !!v && (S.sel.i === 'me' || S.sel.i === 'w');
  const u = $('[data-a=use]'), kind = o && o.kind;
  txt(u, kind === 'shop' ? T('buy') : kind === 'craft' ? T('craft') : v && S.sel.i !== 'me' && S.sel.i !== 'w' ? T('take') : S.sel && S.sel.i === 'w' ? T('take_off') : v && cloth(S.sel) ? T('wear') : T('use'));
  u.disabled = !v || (S.sel.i === 'me' && !cloth(S.sel) && v.u === false);
  $('[data-a=give]').disabled = !mine || S.sel.i === 'w' || (S.gives && !S.people.length);
  $('[data-a=drop]').disabled = !mine || S.sel.i === 'w';
  const f = $('.qty input');
  if (document.activeElement !== f) f.value = S.amt;
  $('.all').classList.toggle('on', S.all);
}
function say(text) {
  const t = $('#say');
  if (!text) return;
  txt(t, text);
  t.getAnimations().forEach(a => a.cancel());
  t.animate([{ opacity: 0, transform: 'translate(-50%, .5rem)' }, { opacity: 1, transform: 'translate(-50%, 0)', offset: .08 }, { opacity: 1, transform: 'translate(-50%, 0)', offset: .9 }, { opacity: 0, transform: 'translate(-50%, 0)' }], { duration: 2600, easing: 'linear' });
}

function takeData(d) {
  if (!d) return;
  if (d.worn) { S.worn = {}; for (const k in d.worn) if (S.slots.some(s => s.key === k)) S.worn[k] = d.worn[k]; }
  if (d.list) { S.list = {}; for (const p of d.list) S.list[typeof p.slot === 'number' ? 'me:' + p.slot : p.slot.replace(/^player:/, 'me:')] = p; }
  for (const k of ['name', 'cash', 'bank']) if (d[k] !== undefined) S[k] = d[k];
}
const keep = (...as) => { const was = as.map(a => [a, itemAt(a), cloth(a)]), worn = { ...S.worn }; return () => { for (const [a, v, p] of was) { if (a.i !== 'w') { setAt(a, v); if (p) S.list[key(a)] = p; else delete S.list[key(a)]; } } S.worn = worn; draw(); }; };
function done(r, undo) {
  if (r.ok === false) { undo(); say(r.why); }
  return r.ok !== false;
}
async function wear(a) {
  const p = cloth(a), v = itemAt(a);
  if (!p || !v) return;
  const undo = keep(a), old = S.worn[p.key];
  if (!p.other) {
    S.worn[p.key] = { label: p.label, desc: p.desc, img: p.img, id: p.id };
    setAt(a, old ? { ...v, l: old.label, c: 1 } : null);
    if (old) S.list[key(a)] = { ...p, label: old.label, desc: old.desc, img: old.img, id: old.id }; else delete S.list[key(a)];
    S.sel = { i: 'w', s: p.key };
    draw();
  }
  const r = await queueLua('packWear', { slot: p.slot });
  takeData(r.data);
  if (r.ok) draw(); else { S.sel = null; undo(); }
  ask('sync');
}
const queueLua = (name, data) => { const run = () => lua(name, data), p = line.then(run, run); line = p; return p; };
async function takeOff(k, to) {
  const p = S.worn[k];
  if (!p) return;
  const s = to || freeSlot(S.me, S.me.hot + 1) || freeSlot(S.me), undo = keep({ i: 'me', s });
  if (!s) return;
  delete S.worn[k];
  setAt({ i: 'me', s }, { n: '#' + k, l: p.label, desc: p.desc, img: p.img, c: 1, w: 0 });
  S.list['me:' + s] = { id: p.id, slot: s, key: k, label: p.label, desc: p.desc, img: p.img };
  S.sel = { i: 'me', s };
  draw();
  const r = await queueLua('packTakeOff', { key: k, slot: to });
  if (!r.ok) undo();
  takeData(r.data);
  draw();
  ask('sync');
}
async function allOff() {
  const was = S.worn;
  S.worn = {};
  S.sel = null;
  draw();
  const r = await queueLua('packStrip');
  if (!r.ok) S.worn = was;
  takeData(r.data);
  draw();
  ask('sync');
}
function pulse(a) { const c = cells.get(key(a)); if (c) c.animate([{ transform: 'scale(.92)' }, { transform: 'none' }], { duration: 220, easing: EASE }); }
function act(a, half) {
  const v = itemAt(a), o = inv(a.i);
  if (!v) return;
  if (a.i === 'w') return takeOff(a.s);
  if (a.i !== 'me') return take(a, half);
  if (cloth(a)) return wear(a);
  pulse(a);
  ask('use', { s: a.s }).then(r => { if (r.ok === false) say(r.why); });
}
function take(a, half) {
  const v = itemAt(a), o = inv(a.i);
  const s = v && room(S.me, v);
  if (s) move(a, { i: 'me', s }, half);
}
function put(a, half) {
  const v = itemAt(a), o = other();
  if (!v || !o || o.kind === 'shop' || o.kind === 'craft' || o.ro) return drop(a, half);
  const s = room(o, v);
  if (s) move(a, { i: o.id, s }, half);
}
function move(a, b, half) {
  const v = itemAt(a), t = itemAt(b), A = inv(a.i), B = inv(b.i);
  if (!v || same(a, b)) return;
  if (a.i === 'w') { if (b.i !== 'me') return; const q = cloth(b); if (q && q.key === a.s) wear(b); else if (!t) takeOff(a.s, b.s); return; }
  if (b.i === 'w') { const p = cloth(a); if (p && p.key === b.s) wear(a); return; }
  if (A.kind === 'shop' || A.kind === 'craft') { if (b.i === 'me' && !v.lock) deal(A.kind === 'shop' ? 'buy' : 'craft', a, b, half); return; }
  if (B.kind === 'shop' || B.kind === 'craft' || A.ro || B.ro) return;
  let n = amount(v, half);
  const undo = keep(a, b), pa = cloth(a), pb = cloth(b);
  if (t && stacks(v, t)) { setAt(b, { ...t, c: t.c + n, w: t.w + part(v, n).w }); setAt(a, n < v.c ? part(v, v.c - n) : null); }
  else if (t) { n = v.c; setAt(a, t); setAt(b, v); delete S.list[key(a)]; delete S.list[key(b)]; if (pb) S.list[key(a)] = pb; if (pa) S.list[key(b)] = pa; }
  else { setAt(b, part(v, n)); setAt(a, n < v.c ? part(v, v.c - n) : null); if (n === v.c) delete S.list[key(a)]; if (pa && b.i === 'me') S.list[key(b)] = { ...pa, slot: typeof pa.slot === 'number' ? b.s : pa.slot.replace(/\d+$/, b.s) }; }
  S.sel = { ...b };
  draw();
  ask('move', { from: a, to: b, n, has: v.c }).then(r => { if (!done(r, undo)) S.sel = null; draw(); });
}
function deal(what, a, b, half) {
  const v = itemAt(a), n = half ? 1 : Math.max(1, S.amt);
  pulse(a);
  ask(what, { from: a, to: b, n: v.c > 0 ? Math.min(n, v.c) : n }).then(r => { if (r.ok === false) say(r.why); });
}
const timers = {};
async function give(a, p, half, n) {
  const v = itemAt(a);
  if (!v || a.i !== 'me') return;
  n = n || wantOf(v.c, half);
  const label = nameOf(a, v), r = await queueLua('packGive', { id: p.id, slot: a.s, n });
  if (!r.ok) return;
  S.got[p.id] = `${label} ×${n}`;
  clearTimeout(timers[p.id]);
  timers[p.id] = setTimeout(() => { delete S.got[p.id]; draw(); }, 2200);
  draw();
  ask('sync');
}
function drop(a, half) {
  const v = itemAt(a);
  if (!v || a.i !== 'me') return;
  const g = S.others.find(o => o.kind === 'ground');
  if (g) { const s = room(g, v); if (s) { S.at = g.id; move(a, { i: g.id, s }, half); } return; }
  const n = wantOf(v.c, half), undo = keep(a);
  setAt(a, n < v.c ? part(v, v.c - n) : null);
  S.sel = null;
  draw();
  ask('drop', { s: a.s, n }).then(r => { done(r, undo); draw(); });
}
function split(a) {
  const v = itemAt(a), o = inv(a.i), s = v && (a.i === 'me' ? freeSlot(o, o.hot + 1) || freeSlot(o) : freeSlot(o));
  if (!s || v.c < 2) return;
  const n = Math.floor(v.c / 2), b = { i: a.i, s }, undo = keep(a, b);
  setAt(b, part(v, n));
  setAt(a, part(v, v.c - n));
  draw();
  ask('move', { from: a, to: b, n, has: v.c }).then(r => { done(r, undo); draw(); });
}

const tip = $('#tip');
let menu = null, hov = '';
function pin(key) { for (const k in pins) pins[k].classList.toggle('on', k === key); }
function hover(a) {
  pin(a && a.i === 'w' ? a.s : null);
  const v = a && itemAt(a), c = a && cells.get(key(a));
  for (const h of $$('.hint')) h.classList.remove('hint');
  const p = v && cloth(a);
  if (p && !p.other && cells.get('w:' + p.key)) cells.get('w:' + p.key).classList.add('hint');
  const slot = a && a.i === 'w' && S.slots.find(s => s.key === a.s);
  tip.hidden = !c || !!menu || !(v || slot);
  if (tip.hidden) return;
  tip.replaceChildren();
  const head = el('div', 'th');
  head.append(txt(el('b'), v ? nameOf(a, v) : slot.label));
  if (v && v.w) head.append(txt(el('em'), `${kilo(v.w)} ${S.unit || 'kg'}`));
  tip.append(head);
  const about = v && (p ? p.desc : v.desc);
  if (about) tip.append(txt(el('p'), about));
  for (const [k, t] of v && v.t || []) { const r = el('div', 'tr'); r.append(txt(el('span'), k), txt(el('b'), String(t))); tip.append(r); }
  const r = c.getBoundingClientRect(), b = tip.getBoundingClientRect(), up = r.top - b.height - 6;
  tip.style.left = clamp(r.left + r.width / 2 - b.width / 2, 8, Math.max(8, innerWidth - b.width - 8)) + 'px';
  tip.style.top = (up < 8 ? Math.min(r.bottom + 6, innerHeight - b.height - 8) : up) + 'px';
}
const posOf = t => { const c = t && t.closest && t.closest('.cell'); return c ? addr(c) : null; };
st.addEventListener('pointerover', e => { if (D) return; const a = posOf(e.target), k = a ? key(a) : ''; if (k !== hov) { hov = k; hover(a); } });
st.addEventListener('pointerleave', () => { hov = ''; hover(null); });

let D = null;
st.addEventListener('pointerdown', e => {
  closeMenu();
  if (e.button) return;
  const a = posOf(e.target);
  if (!a) return;
  if (!itemAt(a)) { S.sel = null; draw(); return; }
  D = { a, x: e.clientX, y: e.clientY, on: false };
  e.preventDefault();
  if (document.activeElement) document.activeElement.blur();
});
function clearMarks() { pin(null); st.classList.remove('drag', 'mine'); for (const o of $$('.over,.src,.fit')) o.classList.remove('over', 'src', 'fit'); }
addEventListener('pointermove', e => {
  if (!D) return;
  const v = itemAt(D.a);
  if (!v) return cancelDrag();
  const p = cloth(D.a), wearable = p && !p.other && D.a.i === 'me';
  if (!D.on) {
    if (Math.hypot(e.clientX - D.x, e.clientY - D.y) < 5) return;
    D.on = true;
    D.sz = 4.25 * rem();
    hover(null);
    st.classList.add('drag');
    st.classList.toggle('mine', D.a.i === 'me');
    const from = cells.get(key(D.a)), a = $('.art', from);
    D.el = el('div', 'ghost');
    if (a) { const c = a.cloneNode(true); c.removeAttribute('class'); D.el.append(c); }
    D.el.append(el('i', 'num'));
    D.el.style.width = D.el.style.height = D.sz + 'px';
    document.body.appendChild(D.el);
    from.classList.add('src');
    if (wearable && cells.get('w:' + p.key)) cells.get('w:' + p.key).classList.add('fit');
  }
  D.el.style.transform = `translate(${e.clientX - D.sz / 2}px, ${e.clientY - D.sz / 2}px)`;
  for (const o of $$('.over')) o.classList.remove('over');
  const t = document.elementFromPoint(e.clientX, e.clientY);
  D.who = D.a.i === 'me' && t && t.closest('.who');
  D.fig = t && t.closest('.fig');
  D.at = posOf(t);
  D.ot = t && t.closest('.ot');
  D.pk = t && t.closest('.pk,.hot');
  const n = D.a.i === 'w' ? 1 : D.who ? wantOf(v.c, e.shiftKey) : amount(v, e.shiftKey), b = $('.num', D.el);
  b.hidden = n < 2;
  b.textContent = n;
  pin(wearable && !D.who && (D.fig || (D.at && D.at.i === 'w' && D.at.s === p.key)) ? p.key : null);
  if (D.who) D.who.classList.add('over');
  else if (D.fig && wearable) D.fig.classList.add('over');
  else if (D.at && !same(D.at, D.a) && (D.at.i !== 'w' || (wearable && D.at.s === p.key))) cells.get(key(D.at)).classList.add('over');
});
addEventListener('pointerup', e => {
  if (!D) return;
  const d = D;
  D = null;
  const v = itemAt(d.a);
  if (!d.on) {
    if (!v) return;
    if (e.shiftKey && d.a.i !== 'w') { if (d.a.i === 'me') put(d.a); else take(d.a); S.sel = null; draw(); return; }
    const now = Date.now(), again = same(S.sel, d.a) && now - (S.t || 0) < 320;
    S.t = now;
    S.sel = d.a;
    draw();
    if (again) { S.t = 0; act(d.a); }
    return;
  }
  const p = cloth(d.a), wearable = p && !p.other && d.a.i === 'me';
  const land = d.who || (d.fig && wearable ? d.fig : null) || (d.at && cells.get(key(d.at))) || null, g = d.el, r = land && land.getBoundingClientRect();
  const to = r ? `translate(${r.left + r.width / 2 - d.sz / 2}px, ${r.top + r.height / 2 - d.sz / 2}px) scale(.35)` : g.style.transform;
  g.animate([{ transform: g.style.transform, opacity: 1 }, { transform: to, opacity: 0 }], { duration: 200, easing: EASE }).onfinish = () => g.remove();
  clearMarks();
  hov = d.at ? key(d.at) : '';
  if (d.at && d.at.i === 'w') pin(d.at.s);
  if (!v) return draw();
  const who = d.who && S.people.find(x => String(x.id) === d.who.dataset.p);
  if (who) {
    if (S.layout === 'rail' && v.c > 1 && !e.shiftKey) { const h = Math.floor(v.c / 2); S.sel = d.a; openMenu(e.clientX, e.clientY, [[T('one'), () => give(d.a, who, false, 1), '1'], ...(h > 1 ? [[T('half'), () => give(d.a, who, false, h), String(h)]] : []), [T('all'), () => give(d.a, who, false, v.c), String(v.c)]]); }
    else give(d.a, who, e.shiftKey);
  } else if (d.fig && wearable) wear(d.a);
  else if (d.at) move(d.a, d.at, e.shiftKey);
  else if (d.ot && d.a.i === 'me') put(d.a, e.shiftKey);
  else if (d.pk && d.a.i === 'w') takeOff(d.a.s);
  else if (d.pk && d.a.i !== 'me') take(d.a, e.shiftKey);
  draw();
});
function cancelDrag() { if (!D) return; if (D.el) D.el.remove(); D = null; clearMarks(); }
addEventListener('pointercancel', cancelDrag);

function closeMenu() { if (menu) { menu.remove(); menu = null; } }
function openMenu(x, y, rows) {
  closeMenu();
  if (!rows.length) return;
  tip.hidden = true;
  menu = el('div', 'menu');
  for (const [label, fn, note] of rows) { const b = el('button'); b.append(label); if (note) b.append(txt(el('em', 'num'), note)); b.onclick = () => { closeMenu(); fn(); }; menu.appendChild(b); }
  document.body.appendChild(menu);
  const r = menu.getBoundingClientRect();
  menu.style.left = clamp(x, 8, Math.max(8, innerWidth - r.width - 8)) + 'px';
  menu.style.top = clamp(y, 8, Math.max(8, innerHeight - r.height - 8)) + 'px';
}
const peopleRows = a => S.people.map(p => [callOf(p), () => give(a, p), p.name ? 'ID ' + p.id : '']);
function rowsFor(a, x, y) {
  const v = itemAt(a), o = inv(a.i), rows = [];
  if (a.i === 'w') return [[T('take_off'), () => takeOff(a.s)]];
  if (o.kind === 'shop' || o.kind === 'craft') return v.lock ? [] : [[T(o.kind === 'shop' ? 'buy' : 'craft'), () => take(a)]];
  if (a.i !== 'me') rows.push([T('take'), () => take(a)]);
  else {
    if (cloth(a)) rows.push([T('wear'), () => wear(a)]); else if (v.u !== false) rows.push([T('use'), () => act(a)]);
    if (S.gives && S.people.length) rows.push([T('give'), () => openMenu(x, y, peopleRows(a)), '›']);
    if (!S.gives) rows.push([T('give'), () => ask('give', { s: a.s, n: wantOf(v.c) })]);
  }
  if (v.c > 1 && v.s && !o.ro) rows.push([T('split'), () => split(a), String(Math.floor(v.c / 2))]);
  for (const [id, label] of v.x || []) rows.push([word2(label), () => ask('extra', { at: a, id }).then(r => r.rows && openMenu(x, y, r.rows.map(m => [m.label, () => ask('extra', { at: a, id: m.id })])))]);
  if (a.i === 'me') rows.push([T('drop'), () => drop(a)]);
  return rows;
}
st.addEventListener('contextmenu', async e => {
  e.preventDefault();
  const a = posOf(e.target), v = a && itemAt(a);
  if (!v) return;
  S.sel = a;
  draw();
  const x = e.clientX, y = e.clientY;
  if (!S.menus || a.i === 'w') return openMenu(x, y, rowsFor(a, x, y));
  const r = await send('menu', { at: a }), rows = [];
  if (cloth(a)) rows.push([T('wear'), () => wear(a)]);
  for (const m of r.rows || []) rows.push([m.label, () => ask('run', { at: a, id: m.id, n: m.amount ? wantOf(v.c) : undefined }).then(q => { if (q.ok === false) say(q.why); })]);
  openMenu(x, y, rows);
});
document.addEventListener('pointerdown', e => { if (menu && !menu.contains(e.target)) closeMenu(); }, true);
st.addEventListener('click', e => {
  const b = e.target.closest('[data-a]');
  if (!b) return;
  const a = b.dataset.a;
  if (a === 'use' && S.sel) act(S.sel);
  if (a === 'drop' && S.sel) drop(S.sel);
  if (a === 'give' && S.sel) { if (!S.gives) { const v = itemAt(S.sel); ask('give', { s: S.sel.s, n: wantOf(v.c) }); } else { const r = b.getBoundingClientRect(); openMenu(r.left, r.top - 11 * rem(), peopleRows(S.sel)); } }
  if (a === 'less') { S.all = false; S.amt = Math.max(1, S.amt - 1); draw(); }
  if (a === 'more') { S.all = false; S.amt = Math.min(9999, S.amt + 1); draw(); }
  if (a === 'all') { S.all = !S.all; draw(); }
});
$('.qty input').oninput = e => { const n = parseInt(e.target.value.replace(/\D/g, ''), 10); S.all = false; S.amt = n > 0 ? Math.min(9999, n) : 1; draw(); };
$('.qty input').onblur = draw;
$('.find input').oninput = e => { S.q = e.target.value.trim().toLowerCase(); draw(); };
addEventListener('keydown', e => {
  if (!S.open) return;
  if (e.key === 'Escape') { e.preventDefault(); if (menu) closeMenu(); else post({ t: 'do', id: 0, act: 'close' }); return; }
  if (e.key === 'Tab') { e.preventDefault(); if (!e.repeat) post({ t: 'do', id: 0, act: 'close' }); return; }
  if (e.target.tagName === 'INPUT') return;
  const n = +e.key;
  if (n >= 1 && n <= S.me.hot && S.me.items[n]) { S.sel = { i: 'me', s: n }; draw(); act(S.sel); }
});

function place(q, o) { const e = $(q), y = e.style; for (const k of ['left', 'top', 'width', 'height', 'maxHeight']) y[k] = o[k] === undefined ? '' : o[k] + 'rem'; return e; }
function slim(q, on) { $(q).classList.toggle('slim', on); }
function cols(box, width, want, min) { box.style.setProperty('--n', Math.max(min, Math.round((width - 2.25 + GAP) / (want + GAP)))); }
const hotH = w => (w - 2.25 - 4 * GAP) / 5 + 2.25;
const FIT = {
  belt({ w, h, m, g, T, side }) { const mid = w - 2 * m - 2 * side - 2 * g, hw = Math.min(mid, 34.5), hh = hotH(hw), bw = Math.min(mid, 43); slim('.gv', side < 32); return { gv: { left: m, width: side, end: h - m }, pk: gh => ({ left: m, top: T, width: side, height: h - T - m - (gh ? g + gh : 0) }), ot: { left: w - m - side, top: T, width: side, maxHeight: h - T - m }, hot: { left: (w - hw) / 2, top: h - m - hh, width: hw }, bd: { left: (w - bw) / 2, top: T, width: bw, height: h - T - m - hh - g }, c: 5.625 }; },
  rail({ w, h, m, g, T }) { const hw = Math.min(8, w * .07 + 1.6), side = clamp((w - 2 * m - 3 * g - hw - 27) / 2, 21, 34), mid = w - 2 * m - 2 * side - hw - 3 * g, gh = S.gives ? clamp(h * .32, 17, 21.75) : 0, bw = Math.min(mid, 37); return { gv: { left: w - m - side, top: h - m - gh, width: side, height: gh }, pk: () => ({ left: m + hw + g, top: T, width: side, height: h - T - m }), ot: { left: w - m - side, top: T, width: side, height: h - T - m - (gh ? g + gh : 0) }, hot: { left: m, top: T, width: hw }, bd: { left: m + hw + 2 * g + side + (mid - bw) / 2, top: T, width: bw, height: h - T - m }, c: 6.5 }; },
  stack({ w, h, m, g, T }) { const bw = clamp(w * .4, 29, 49), x = m + bw + g, rw = w - x - m, hh = (rw - 2.25 - 4 * GAP) / 5 / 2.1 + 2.25, rest = h - T - m - hh - 2 * g, ph = rest * .54, gw = Math.min(34, bw - 1); slim('.gv', gw < 32); return { gv: { left: m + (bw - gw) / 2, width: gw, end: h - m - .5 }, pk: () => ({ left: x, top: T, width: rw, height: ph }), hot: { left: x, top: T + ph + g, width: rw }, ot: { left: x, top: T + ph + hh + 2 * g, width: rw, height: rest - ph }, bd: { left: m, top: T, width: bw, height: h - T - m }, c: 6.25, n: 6 }; },
  wings({ w, h, m, g, T, side }) { const mid = w - 2 * m - 2 * side - 2 * g, hh = hotH(side), bw = Math.min(mid - 1.5, 46), T2 = T + .5, b = m + .5; slim('.gv', side < 32); return { gv: { left: w - m - side, width: side, end: h - b }, hot: { left: m, top: h - b - hh, width: side }, pk: () => ({ left: m, top: T2, width: side, height: h - T2 - b - hh - g }), ot: gh => ({ left: w - m - side, top: T2, width: side, height: h - T2 - b - (gh ? gh + g : 0) }), bd: { left: (w - bw) / 2, top: T, width: bw, height: h - T - m }, c: 5.5 }; },
  mat({ w, h, m, g, T, side }) { const mid = w - 2 * m - 2 * side - 2 * g, hw = Math.min(mid - 2, 28), hh = (hw - 4 * GAP) / 5, bw = Math.min(mid - 1.5, 44), T2 = T + .5, b = m + .5, mh = clamp(h * .46, 22, 34); slim('.gv', side < 32); return { gv: { left: m, top: T2, width: side }, pk: () => ({ left: w - m - side, top: T2, width: side, height: h - T2 - b }), ot: { left: m + .5, top: h - b - mh, width: side - 3.5, height: mh }, hot: { left: (w - hw) / 2, top: h - b - hh, width: hw }, bd: { left: (w - bw) / 2, top: T, width: bw, height: h - T - m - hh - g - .5 }, c: 5.25 }; },
  screen({ w, h, m, g, T }) { const leaf = clamp((w - 2 * m - 2 * g - 29) / 2, 21.5, 38), bw = Math.min(w - 2 * m - 2 * leaf - 2 * g, 46), x = w - m - 2 * leaf + .75, hh = hotH(leaf), T2 = T + .5, b = m + .5; slim('.gv', leaf < 32); return { gv: { left: w - m - leaf, width: leaf, end: h - b }, hot: { left: x, top: h - b - hh, width: leaf }, pk: () => ({ left: x, top: T2, width: leaf, height: h - T2 - b - hh - g }), ot: gh => ({ left: w - m - leaf, top: T2, width: leaf, height: h - T2 - b - (gh ? gh + g : 0) }), bd: { left: m + Math.max(0, (x - m - g - bw) / 2), top: T, width: bw, height: h - T - m }, c: 6 }; },
};
function fit(now) {
  if (!S.me) return;
  const R = rem(), l = S.layout, w = Math.min(innerWidth / R, 150), h = Math.min(innerHeight / R, 84), m = clamp(w * .02, 1, 2.5), g = .875, T = Math.max(1.5, m);
  st.style.width = w + 'rem';
  st.style.height = h + 'rem';
  st.dataset.l = l;
  st.classList.toggle('dui', ['wings', 'mat', 'screen'].includes(l));
  slim('.gv', false);
  $('[data-g=hot]').style.setProperty('--n', l === 'rail' ? 1 : S.me.hot);
  const f = FIT[l]({ w, h, m, g, T, side: clamp((w - 2 * m - 2 * g - 30) / 2, 21.5, 36) }), val = (v, a) => typeof v === 'function' ? v(a) : v, gv = place('.gv', f.gv), gh = l === 'stack' ? 0 : gv.offsetHeight / R;
  if (f.gv.end) gv.style.top = f.gv.end - gv.offsetHeight / R + 'rem';
  const pk = val(f.pk, gh), ot = val(f.ot, gh);
  slim('.pk', pk.width < 31);
  cols($('[data-g=pk]'), pk.width, 5.5, f.n || 4);
  for (const b of gridsOf.values()) cols(b, ot.width, 5.5, f.n || 4);
  place('.pk', pk);
  place('.ot', ot);
  place('.hot', f.hot);
  const most = Math.max(column(0).length, column(1).length, 1);
  const bd = place('.bd', f.bd), c = Math.min(f.c, (f.bd.height - (most - 1) * GAP) / most, f.bd.width * .19), bow = l === 'mat' ? Math.min(2.5, f.bd.width * .05) : 0, fw = f.bd.width - 2 * c;
  bd.style.setProperty('--c', c + 'rem');
  const ly = Math.min(f.bd.height, fw / .3616);
  bd.style.setProperty('--ly', ly + 'rem');
  sides.forEach((list, s) => {
    const all = column(s), n = all.length, y0 = (f.bd.height - n * c - (n - 1) * GAP) / 2;
    all.forEach((e, i) => {
      const o = bow * (1 - Math.sin(Math.PI * i / Math.max(1, n - 1))) * (s ? -1 : 1);
      e.style.setProperty('--bow', o.toFixed(3) + 'rem');
      const k = e.dataset.s;
      if (!pins[k]) return;
      const a = ON[e.dataset.icon], dir = s ? -1 : 1, x = s ? f.bd.width - c + o : c + o, y = y0 + i * (c + GAP) + c / 2, lx = (f.bd.width - ly * .3616) / 2 + a[0] * ly * .3616, yy = (f.bd.height - ly) / 2 + a[1] * ly;
      const [line, dot] = pins[k].children, wide = (lx - x) * dir;
      line.setAttribute('d', `M${x * R} ${y * R}H${(x + dir * Math.max(Math.min(1, wide / 2), wide - Math.abs(yy - y))) * R}L${lx * R} ${yy * R}`);
      dot.setAttribute('cx', lx * R);
      dot.setAttribute('cy', yy * R);
    });
  });
  const hot = $$('[data-g=hot] > .cell');
  if (hot[0]) $('.hot').classList.toggle('tiny', hot[0].offsetWidth < 4.7 * R);
  hot.forEach((e, i) => { const d = i - (hot.length - 1) / 2; e.style.setProperty('--tilt', `translateY(${(Math.abs(d) ** 1.7 * -.28).toFixed(2)}rem) rotateY(${d * -13}deg)`); });
  const b = $('.ly').getBoundingClientRect();
  lua('packFrame', { x: (b.left + b.width / 2) / innerWidth, y: (b.top + b.height / 2) / innerHeight, h: b.height / innerHeight, now: !!now });
}
function refit(now) { for (const g of glides.values()) g.hid = true; fit(now); for (const g of glides.values()) g.hid = true; draw(); }
addEventListener('resize', () => { if (S.open) refit(true); });

function words() {
  for (const e of $$('[data-t]')) { const t = T(e.dataset.t); if (e.tagName === 'INPUT') e.placeholder = t; else txt(e, t); }
  for (const e of $$('[data-tip]')) e.setAttribute('aria-label', T(e.dataset.tip));
}
let opening = 0, poll = 0;
async function waitWorn(mine) {
  while (S.open && opening === mine) {
    const r = await lua('packWait');
    if (!S.open || opening !== mine) return;
    if (r.closed) { post({ t: 'do', id: 0, act: 'close' }); return; }
    if (r.data) { takeData(r.data); draw(); ask('sync'); } else if (!('data' in r)) await new Promise(x => setTimeout(x, 250));
  }
}
async function nearby() {
  const r = await lua('packPeople');
  if (!S.open || !r.people) return;
  const sig = JSON.stringify(r.people);
  if (sig === JSON.stringify(S.people)) return;
  const n = S.people.length;
  S.people = r.people;
  draw();
  if (n !== S.people.length && S.layout !== 'stack') refit(false);
}
function load(m) {
  S.me = m.me;
  S.others = m.others || [];
  if (!S.others.some(o => o.id === S.at)) S.at = m.at || (S.others[0] || {}).id || null;
  S.gives = m.gives !== false;
  S.menus = !!m.menus;
  S.unit = m.unit;
}
async function alone(r) {
  if (!S.texts.inv_use) { try { r.texts = await (await fetch(new URL('../../locales/en.json', BASE))).json(); } catch (e) { r.texts = {}; } }
  Object.assign(r, { ped: false, slots: S.slots, layout: S.layout, data: {} });
}
async function open(m) {
  const mine = ++opening, fresh = !S.open;
  if (fresh) S.at = null;
  load(m);
  if (!fresh) { draw(); fit(false); return; }
  S.open = true;
  S.sel = null;
  S.q = '';
  S.people = [];
  $('.find input').value = '';
  const ready = S.slots.length > 0;
  if (ready) reveal();
  const r = await lua('packOpen');
  if (opening !== mine || !S.open) return;
  if (!r.ok && !m.must) { hide(); post({ t: 'fail' }); return; }
  if (!r.ok) await alone(r);
  S.ped = !!r.ped;
  S.hair = r.hair === true;
  S.texts = r.texts || S.texts;
  S.slots = r.slots;
  S.layout = FIT[r.layout] ? r.layout : 'belt';
  document.documentElement.lang = r.lang || 'en';
  if (m.name && !r.data.name) r.data.name = m.name;
  takeData(r.data);
  words();
  st.classList.toggle('noped', !S.ped);
  if (!ready) reveal();
  paintHair();
  refit(true);
  waitWorn(mine);
  clearInterval(poll);
  if (S.gives) { nearby(); poll = setInterval(nearby, 1500); }
}
function reveal() {
  draw();
  st.hidden = false;
  refit(true);
  st.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 160, easing: 'ease-out' });
}
function hide() {
  if (!S.open) return;
  S.open = false;
  opening++;
  clearInterval(poll);
  cancelDrag();
  closeMenu();
  hov = '';
  hover(null);
  st.hidden = true;
  lua('packClose');
}
addEventListener('message', e => {
  const m = e.data;
  if (!m || m.pfx !== 1 || e.source !== parent) return;
  if (m.t === 'open') open(m);
  else if (m.t === 'close') hide();
  else if (m.t === 'reply') { const f = answers.get(m.id); if (f) { answers.delete(m.id); f(m); } }
  else if (!S.me) return;
  else if (m.t === 'state') { load(m); draw(); if (gridsOf.size) fit(false); }
  else if (m.t === 'set') { for (const [i, s, v] of m.slots) setAt({ i, s }, v); draw(); }
  else if (m.t === 'say') say(m.text);
});
document.fonts.ready.then(() => { if (S.open) refit(false); });
post({ t: 'ready' });
