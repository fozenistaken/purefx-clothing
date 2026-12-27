'use strict';
const RES = typeof parent.GetParentResourceName === 'function' ? parent.GetParentResourceName() : 'purefx_wardrobe';
const post = (name, data) => window.PFX_POST ? window.PFX_POST(name, data || {}) : fetch(`https://${RES}/${name}`, { method: 'POST', headers: { 'Content-Type': 'application/json; charset=UTF-8' }, body: JSON.stringify(data || {}) }).then(r => r.json()).catch(() => ({}));
const $ = (q, r = document) => r.querySelector(q), $$ = (q, r = document) => [...r.querySelectorAll(q)], st = $('#st');
const el = (t, c, h) => { const e = document.createElement(t); if (c) e.className = c; if (h != null) e.innerHTML = h; return e; };
const txt = (e, s) => { if (e.textContent !== s) e.textContent = s; return e; };
const ico = id => `<svg><use href="#${id}"/></svg>`, clamp = (a, v, b) => Math.max(a, Math.min(b, v)), pad3 = n => String(n).padStart(3, '0');
const rem = () => parseFloat(getComputedStyle(document.documentElement).fontSize), EASE = 'cubic-bezier(.23,1,.32,1)';
const ZONE = { face: 'head', torso: 'body', hands: 'hands', legs: 'legs', feet: 'feet' }, CAM = { head: 'face', body: 'torso', hands: 'hands', legs: 'legs', feet: 'feet' }, ZONES = ['head', 'body', 'hands', 'legs', 'feet'];
const CLASH = { gloves: 'decals', decals: 'gloves' }, HUES = { white: '#e8e8e8', grey: '#8d9096', black: '#1c1d20', blue: '#2f5fb3', red: '#b93848', green: '#5c6b3c', brown: '#b07a3a' };
const G = { W: 120, H: 67.5, e: 2.5, ph: 57, pt: 5, px: 60 };
let S = null, lang = 'en', stage = null, live = [], grids = [], PICS = null, EXTRA = null;

const T = (k, ...a) => { let i = 0; return String(S.texts['shop_' + k] ?? S.texts['ui_' + k] ?? S.texts[k] ?? k).replace(/%s/g, () => String(a[i++])); };
const money = n => '$' + Math.round(n).toLocaleString(lang);
const sync = () => { if (S) for (const f of live) f(); };
const pieceOf = v => S.P.get(v.slice(0, v.lastIndexOf(':'))), texOf = v => +v.slice(v.lastIndexOf(':') + 1), valOf = p => `${p.id}:${S.colour[p.id] || 0}`;
const catOf = k => S.cats.find(c => c.key === k), KEYS = () => S.cats.map(c => c.key);
const keyOf = p => `${S.g}|${p.coll.toLowerCase()}|${catOf(p.cat).prefix}|${p.li}`, catKey = c => `cat|${S.g}|${c}`;
const less = (price, cat) => Math.floor(price * (100 - Math.max(S.sale.all || 0, S.sale[cat] || 0)) / 100 + .5);
function priceOf(p, tex) { const k = keyOf(p), t = tex ?? (S.colour[p.id] || 0); return less(S.prices[k + '|' + t] ?? S.prices[k] ?? S.list[k + '|' + t] ?? S.list[k] ?? S.prices[catKey(p.cat)] ?? S.def, p.cat); }
function picUrl(p, tex) {
  if (!PICS || !S.pictures) return null;
  const f = `${S.g}/${p.coll === '' ? 'base' : p.coll}/${catOf(p.cat).prefix}_${pad3(p.li)}_`.toLowerCase(), f1 = PICS.get(f + String.fromCharCode(97 + tex) + '.webp') || PICS.get(f + 'a.webp');
  return f1 ? '../pics/' + f1 : null;
}
function hueOf(hex) { const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16)), mx = Math.max(r, g, b), mn = Math.min(r, g, b); if (mx - mn < 26) return mx > 165 ? 'white' : mx > 70 ? 'grey' : 'black'; if (mx < 45) return 'black'; if (b === mx) return 'blue'; if (r === mx) return g > b * 1.25 && g > r * .55 ? (g > r * .88 ? 'green' : 'brown') : 'red'; return 'green'; }

const tipBox = $('.tip');
function tip(e, name, key) {
  e.setAttribute('aria-label', name);
  e.addEventListener('mouseenter', () => {
    txt($('span', tipBox), name);
    const k = $('kbd', tipBox);
    k.hidden = !key;
    if (key) txt(k, key);
    const r = e.getBoundingClientRect(), w = tipBox.getBoundingClientRect();
    tipBox.style.left = clamp(8, r.left + r.width / 2 - w.width / 2, innerWidth - w.width - 8) + 'px';
    tipBox.style.top = (r.top - w.height - 8 > 0 ? r.top - w.height - 8 : r.bottom + 8) + 'px';
    tipBox.classList.add('on');
  });
  e.addEventListener('mouseleave', () => tipBox.classList.remove('on'));
}
// the pill behind the chosen item; it follows that item, also when its row was hidden when it was chosen or the
// item changes size (a count arriving)
function glider(box) {
  const g = el('div', 'glide');
  box.prepend(g);
  let shown = false, want = null;
  const place = () => {
    if (!want || !box.offsetWidth) { shown = false; g.style.opacity = 0; return; }
    const still = !shown;
    if (still) g.classList.add('still');
    g.style.width = want.offsetWidth + 'px';
    g.style.height = want.offsetHeight + 'px';
    g.style.transform = `translate(${want.offsetLeft}px, ${want.offsetTop}px)`;
    if (still) { void g.offsetWidth; g.classList.remove('still'); }
    g.style.opacity = 1;
    shown = true;
  };
  const watch = new ResizeObserver(place);
  watch.observe(box);
  return on => {
    if (on !== want) { if (want) watch.unobserve(want); if (on) watch.observe(on); want = on || null; }
    place();
  };
}
function pills(items, get, pick, cls) {
  const box = el('div', 'pills ' + (cls || '')), to = glider(box), b = {};
  for (const [v, label, name] of items) { b[v] = el('button', '', label); b[v].onclick = () => pick(v); if (name) tip(b[v], name); box.appendChild(b[v]); }
  live.push(() => { const v = get(); for (const k in b) b[k].classList.toggle('on', k === v); to(b[v]); });
  return { box, b };
}
function picBox(cls, icon) {
  const e = el('span', cls, icon ? ico(icon) : ''), made = new Map();
  let cur = null;
  return { e, set(url) {
    if (cur === url) return;
    if (cur && made.has(cur)) made.get(cur).classList.remove('on');
    cur = url;
    e.classList.toggle('has', !!url);
    if (!url) return;
    let m = made.get(url);
    if (!m) {
      if (made.size > 6) { const old = made.keys().next().value; made.get(old).remove(); made.delete(old); }
      m = new Image();
      m.alt = '';
      m.draggable = false;
      m.decoding = 'async';
      m.onerror = () => { if (cur === url) e.classList.remove('has'); };
      m.src = url;
      made.set(url, m);
      e.appendChild(m);
    }
    m.classList.add('on');
  } };
}
const pictureOf = v => v ? picUrl(pieceOf(v), texOf(v)) : null;
function tween(e) { let now = 0, raf, goal; return to => { if (to === goal) return; goal = to; cancelAnimationFrame(raf); const a = now, t0 = performance.now(), f = t => { const k = clamp(0, (t - t0) / 320, 1); now = a + (to - a) * (1 - (1 - k) ** 3); txt(e, money(now)); if (k < 1) raf = requestAnimationFrame(f); }; raf = requestAnimationFrame(f); }; }
let dt;
function done(t, bad) { const d = $('.done'); txt(d, t); d.classList.toggle('bad', !!bad); d.classList.add('on'); clearTimeout(dt); dt = setTimeout(() => d.classList.remove('on'), 2200); }

function want() {
  if (S.before) return S.own;
  const w = { ...S.look };
  if (S.peek) { const c = pieceOf(S.peek).cat; w[c] = S.peek; if (CLASH[c]) delete w[CLASH[c]]; }
  return w;
}
let dressing = false;
function take(r) { if (r && r.state) S.state = r.state; if (r && r.match) S.m = r.match; }
async function dress() {
  if (dressing) return;
  dressing = true;
  const mine = S;
  while (S === mine) {
    const w = want(), off = S.cats.filter(c => (w[c.key] || '') !== (S.on[c.key] || '')), c = off.find(x => !w[x.key]) || off[0];
    if (!c) break;
    const v = w[c.key], p = v && pieceOf(v);
    S.on[c.key] = v;
    if (v && CLASH[c.key]) delete S.on[CLASH[c.key]];
    const r = await post('wear', v ? { cat: c.key, coll: p.coll, li: p.li, tex: texOf(v) } : { cat: c.key, none: true });
    if (S !== mine) break;
    if (p && r.texCount != null) { p.tc = r.texCount; p.skip = r.skip || []; }
    take(r);
    sync();
  }
  dressing = false;
}
const snap = () => JSON.stringify({ look: S.look, colour: S.colour, state: S.state });
function change(fn) { const was = snap(); fn(); if (snap() !== was) { S.hist.push(was); if (S.hist.length > 40) S.hist.shift(); } sync(); dress(); }
async function pick(name, body) { const own = S, was = snap(), r = await post(name, body); if (S !== own) return; take(r); if (snap() !== was) S.hist.push(was); sync(); }
async function undo() {
  const h = S.hist.pop();
  if (!h) return;
  const o = JSON.parse(h), mineS = S, now = S.state, steps = [];
  S.look = o.look;
  S.colour = o.colour;
  sync();
  if (o.state.shirt !== now.shirt && o.state.shirt !== 'manual') steps.push(['shirt', { mode: o.state.shirt }]);
  if (o.state.shirtTex !== now.shirtTex) steps.push(['shirt', { tex: o.state.shirtTex }]);
  if (o.state.arm !== now.arm) steps.push(['arm', { mode: o.state.arm }]);
  await dress();
  for (const [name, body] of steps) {
    if (S !== mineS) return;
    const r = await post(name, body);
    if (S === mineS) take(r);
  }
  if (S === mineS) stage.focus(S.cat);
}
const mine = p => S.own[p.cat] === valOf(p), inB = p => S.basket.find(b => pieceOf(b.v) === p);
function setLook(cat, v) { if (v) { S.look[cat] = v; if (CLASH[cat]) delete S.look[CLASH[cat]]; } else delete S.look[cat]; }
function back(cat) { setLook(cat, S.own[cat]); }
function wear(p) {
  change(() => {
    S.peek = null;
    const v = valOf(p);
    if (S.look[p.cat] !== v) setLook(p.cat, v);
    else if (S.own[p.cat] && S.own[p.cat] !== v) back(p.cat);
    else if (!catOf(p.cat).keep) setLook(p.cat, null);
  });
  if (stage) stage.focus(p.cat);
}
function list(cat) {
  const q = S.q.trim().toLowerCase();
  const l = S.BY[cat].filter(p => (!q || p.name.toLowerCase().includes(q) || String(p.n) === q || p.from.toLowerCase().includes(q)) && (!S.hue || p.hues.includes(S.hue)) && (!S.pack || p.pack === S.pack) && (!S.favOnly || S.fav.has(p.id)));
  if (!S.sort) return l;
  if (S.sort === 'new') return l.sort((a, b) => (b.pack === 'c') - (a.pack === 'c') || b.n - a.n);
  const d = S.sort === 'low' ? 1 : -1;
  return l.sort((a, b) => d * (priceOf(a, 0) - priceOf(b, 0)) || a.n - b.n);
}
function step(d) {
  const l = list(S.cat);
  if (!l.length) return;
  const i = l.findIndex(p => S.look[S.cat] && pieceOf(S.look[S.cat]) === p), p = l[((i < 0 ? (d > 0 ? -1 : 0) : i) + d + l.length) % l.length];
  change(() => { S.peek = null; setLook(S.cat, valOf(p)); });
  if (stage) stage.focus(S.cat, true);
}
function colourOf(p) {
  const t = S.colour[p.id] || 0, skip = p.skip || [], n = p.tc || p.hex.length;
  return n ? `${t + 1 - skip.filter(x => x < t).length} / ${Math.max(1, n - skip.length)}` : '1 / 1';
}
function tint(p, d, at) {
  const n = p.tc || p.hex.length || 1, skip = p.skip || [];
  let t = at ?? (S.colour[p.id] || 0);
  if (at == null) for (let i = 0; i < n; i++) { t = ((t + d) % n + n) % n; if (!skip.includes(t)) break; }
  if (skip.includes(t)) return;
  change(() => { S.colour[p.id] = t; setLook(p.cat, valOf(p)); const b = inB(p); if (b) b.v = valOf(p); });
}
const pcs = () => S.basket.reduce((n, b) => n + b.qty, 0);
function add(p, from) {
  if (pcs() >= S.max) return done(T('basket_limit', S.max), true);
  const b = inB(p);
  if (b) b.qty++; else S.basket.push({ v: valOf(p), qty: 1, ...shirtOf(p) });
  fly(p, from);
  sync();
}
const shirtOf = p => p.cat === 'tops' ? { shirt: S.state.shirt === 'manual' ? 'auto' : S.state.shirt, shirtTex: S.state.shirtTex } : {};
function fly(p, from) {
  const to = $('.bgoal'), url = picUrl(p, S.colour[p.id] || 0);
  if (!to || !from || !url) return;
  const a = from.getBoundingClientRect(), b = to.getBoundingClientRect(), m = new Image();
  m.className = 'fly';
  m.src = url;
  m.style.width = m.style.height = a.width + 'px';
  document.body.appendChild(m);
  m.animate([{ transform: `translate(${a.left}px, ${a.top}px)`, opacity: 1 }, { transform: `translate(${(a.left + b.left) / 2}px, ${Math.min(a.top, b.top) - 60}px) scale(.8)`, opacity: 1, offset: .5 }, { transform: `translate(${b.left + b.width / 2 - a.width / 2}px, ${b.top + b.height / 2 - a.height / 2}px) scale(.25)`, opacity: .2 }], { duration: 520, easing: 'cubic-bezier(.4,0,.2,1)' }).onfinish = () => { m.remove(); to.animate([{ transform: 'scale(1.14)' }, { transform: 'none' }], { duration: 300, easing: EASE }); };
}
function random() {
  change(() => {
    for (const c of ['tops', 'legs', 'shoes', 'hats', 'glasses']) {
      const l = S.BY[c];
      if (!l || !l.length) continue;
      if (['hats', 'glasses'].includes(c) && Math.random() < .4) { setLook(c, null); continue; }
      const p = l[Math.floor(Math.random() * l.length)];
      setLook(c, valOf(p));
    }
  });
  if (stage) stage.focus(S.cat);
}
function reset() { change(() => { S.look = { ...S.own }; }); if (stage) stage.focus(S.cat); }
function hold(on) { if (S.before === on) return; S.before = on; sync(); dress(); }

async function pay(lines, wearNow) {
  if (S.busy || !lines.length) return false;
  const mineS = S, basket = [];
  S.busy = true;
  sync();
  for (const b of lines) { const p = pieceOf(b.v); for (let i = 0; i < b.qty; i++) basket.push({ cat: p.cat, coll: p.coll, li: p.li, tex: texOf(b.v), shirt: b.shirt, shirtTex: b.shirtTex }); }
  const r = await post('buy', { basket, pay: S.pay, wearNow });
  if (S !== mineS) return false;
  S.busy = false;
  if (r && r.ok) { S.basket.length = 0; done(S.gift ? T('given') : r.total > 0 ? T('paid', money(r.total)) : T('taken')); post('close'); return true; }
  done(T({ money: 'no_money', full: 'no_space', far: 'far', busy: 'wait', cancelled: 'not_allowed' }[r && r.why] || 'not_bought'), true);
  sync();
  return false;
}
const fresh = () => KEYS().filter(c => S.look[c] && S.look[c] !== S.own[c]);
const lookTotal = () => fresh().reduce((n, c) => n + priceOf(pieceOf(S.look[c]), texOf(S.look[c])), 0);
const buyLook = () => pay(fresh().map(c => ({ v: S.look[c], qty: 1, ...shirtOf(pieceOf(S.look[c])) })), true);
const basketTotal = () => S.basket.reduce((n, b) => n + priceOf(pieceOf(b.v), texOf(b.v)) * b.qty, 0);

function tileOf(p) {
  const c = catOf(p.cat), b = el('div', 'tile num'), q = el('div', 'in', `<button class="ht">${ico('pf-favourite')}</button><span class="qt"></span><span class="nm"></span><span class="pr"></span><span class="ds">${p.hex.length > 1 ? p.hex.slice(0, 5).map(x => `<i style="background:${x}"></i>`).join('') : ''}</span>`), pic = picBox('pic', 'pf-' + p.cat), pr = $('.pr', q), qt = $('.qt', q);
  q.prepend(pic.e);
  b.appendChild(q);
  txt($('.nm', q), p.name);
  let wait;
  b.onclick = e => {
    clearTimeout(wait);
    if (e.target.closest('.ht')) { if (S.fav.has(p.id)) S.fav.delete(p.id); else S.fav.add(p.id); keepFav(); $('.ht', b).animate([{ transform: 'scale(1.4)' }, { transform: 'none' }], { duration: 260 }); if (S.favOnly) refilter(); sync(); return; }
    wear(p);
  };
  b.onmouseenter = () => { b.classList.add('lens'); clearTimeout(wait); wait = setTimeout(() => { S.peek = valOf(p); dress(); }, 130); };
  b.onmouseleave = () => { b.classList.remove('lens'); clearTimeout(wait); if (S.peek && pieceOf(S.peek) === p) { S.peek = null; dress(); } };
  return { b, p, sync() {
    const k = inB(p);
    pic.set(picUrl(p, S.colour[p.id] || 0));
    txt(pr, S.gift ? '' : mine(p) ? T('yours') : money(priceOf(p)));
    b.classList.toggle('fav', S.fav.has(p.id));
    b.classList.toggle('inb', !!k);
    if (k) txt(qt, String(k.qty));
    b.classList.toggle('on', !!S.look[p.cat] && pieceOf(S.look[p.cat]) === p);
  } };
}
function grid(cat) {
  const page = el('div', 'page'), body = el('div', 'vg'), gl = el('div', 'glide still'), none = txt(el('div', 'none'), T('nothing'));
  body.appendChild(gl);
  page.append(body, none);
  let l = [], at = new Map(), n = 4, cw = 0, ch = 0, gap = 0, seen = false;
  const tiles = new Map();
  const xy = i => [i % n * (cw + gap), Math.floor(i / n) * (ch + gap)];
  function place() {
    if (!cw) return;
    const lo = Math.max(0, Math.floor((page.scrollTop - ch) / (ch + gap)) * n), hi = Math.min(l.length, Math.ceil((page.scrollTop + page.clientHeight + ch) / (ch + gap)) * n), keep = new Set();
    for (let i = lo; i < hi; i++) {
      const p = l[i];
      keep.add(p.id);
      let t = tiles.get(p.id);
      const [x, y] = xy(i), to = `translate(${x.toFixed(2)}px, ${y.toFixed(2)}px)`;
      if (!t) { t = tileOf(p); tiles.set(p.id, t); t.b.style.transform = to; t.sync(); body.appendChild(t.b); }
      if (t.to !== to) { t.b.style.transform = to; t.to = to; }
      if (t.w !== cw) { t.b.style.width = cw + 'px'; t.b.style.height = ch + 'px'; t.w = cw; }
    }
    for (const [id, t] of tiles) if (!keep.has(id)) { if (t.b.classList.contains('lens')) t.b.onmouseleave(); t.b.remove(); tiles.delete(id); }
  }
  function mark() {
    const v = S.look[cat], i = v ? at.get(pieceOf(v).id) : undefined;
    if (i === undefined || !cw) { gl.style.opacity = 0; seen = false; return; }
    const [x, y] = xy(i);
    if (!seen) gl.classList.add('still');
    gl.style.width = cw + 'px';
    gl.style.height = ch + 'px';
    gl.style.transform = `translate(${x}px, ${y}px)`;
    if (!seen) { void gl.offsetWidth; gl.classList.remove('still'); }
    gl.style.opacity = 1;
    seen = true;
  }
  let mv;
  const g = { page, cat, arrange(flip) {
    l = list(cat);
    at = new Map(l.map((p, i) => [p.id, i]));
    const r = rem(), w = body.clientWidth;
    n = g.n || 4;
    gap = .625 * r;
    cw = w > 0 ? (w - gap * (n - 1)) / n : 0;
    ch = cw * 1.22;
    body.style.height = Math.max(0, Math.ceil(l.length / n) * (ch + gap) - gap) + 'px';
    none.hidden = l.length > 0;
    if (flip) { body.classList.add('mv'); clearTimeout(mv); mv = setTimeout(() => body.classList.remove('mv'), 360); }
    place();
    mark();
  }, f() { if (!page.classList.contains('on')) return; for (const t of tiles.values()) t.sync(); mark(); }, follow() {
    const v = S.look[cat], i = v ? at.get(pieceOf(v).id) : undefined;
    if (i === undefined || !cw) return;
    const y = xy(i)[1];
    if (y < page.scrollTop) page.scrollTop = y - gap; else if (y + ch > page.scrollTop + page.clientHeight) page.scrollTop = y + ch - page.clientHeight + gap * 2;
  } };
  let q = false;
  page.addEventListener('scroll', () => { if (q) return; q = true; requestAnimationFrame(() => { q = false; place(); }); }, { passive: true });
  live.push(() => g.f());
  grids.push(g);
  return g;
}
function refilter() { for (const g of grids) if (g.page.classList.contains('on')) g.arrange(true); }
function pages() {
  const box = el('div', 'pages'), g = {};
  let cur = null;
  for (const c of KEYS()) { g[c] = grid(c); box.appendChild(g[c].page); }
  return { box, cols(n) { for (const c in g) g[c].n = n; }, set(c, follow) {
    if (cur !== c) { for (const k in g) g[k].page.style.setProperty('--from', (KEYS().indexOf(k) > KEYS().indexOf(c) ? 1.5 : -1.5) + 'rem'); cur = c; }
    for (const k in g) g[k].page.classList.toggle('on', k === c);
    g[c].arrange();
    g[c].f();
    if (follow) g[c].follow();
  } };
}
function drop(items, get, pick, icon) {
  const box = el('div', 'dd'), b = el('button', '', ico(icon) + '<span></span>'), m = el('div'), o = {};
  for (const [v, t] of items) { o[v] = txt(el('button'), t); o[v].onclick = () => { box.classList.remove('open'); pick(v); }; m.appendChild(o[v]); }
  b.onclick = e => { e.stopPropagation(); box.classList.toggle('open'); };
  box.append(b, m);
  box.shut = e => { if (!box.contains(e.target)) box.classList.remove('open'); };
  live.push(() => { txt($('span', b), items.find(i => i[0] === get())[1]); for (const k in o) o[k].classList.toggle('on', k === get()); });
  return box;
}
document.addEventListener('pointerdown', e => { for (const d of $$('.dd.open')) d.shut(e); });
function filters() {
  const box = el('div', 'flt'), a = el('div'), c = el('div'), f = el('label', 'fld', ico('pf-search') + '<input spellcheck="false" maxlength="40">'), i = $('input', f), h = el('button', 'ib s', ico('pf-favourite'));
  const apply = () => { refilter(); sync(); };
  i.placeholder = T('search');
  i.oninput = () => { S.q = i.value; apply(); };
  h.onclick = () => { S.favOnly = !S.favOnly; apply(); };
  tip(h, T('favourites'));
  live.push(() => { h.classList.toggle('on', S.favOnly); if (document.activeElement !== i && i.value !== S.q) i.value = S.q; });
  a.append(f, drop([['', T('sort_none')], ['new', T('sort_new')], ['low', T('sort_low')], ['high', T('sort_high')]], () => S.sort, v => { S.sort = v; apply(); }, 'pf-sort'), h);
  if (S.anyHue) {
    const hues = el('div', 'hues'), to = glider(hues), hb = {};
    for (const k of ['', ...Object.keys(HUES)]) { const b = el('button', k ? '' : 'all', k ? '' : ico('pf-close')); if (k) b.style.background = HUES[k]; b.onclick = () => { S.hue = k; apply(); }; tip(b, T(k ? 'hue_' + k : 'hue_any')); hues.appendChild(b); hb[k] = b; }
    live.push(() => to(hb[S.hue]));
    c.append(hues, el('span', 'grow'));
  }
  c.append(pills([['', T('all')], ['r', T('rockstar')], ['c', S.labels.custom]], () => S.pack, v => { S.pack = v; apply(); }, 'small').box);
  box.append(a, c);
  return box;
}
function stepper(get, dec, inc) { const s = el('div', 'step num'), a = el('button', 'ib s', ico('pf-left')), t = el('span'), b = el('button', 'ib s', ico('pf-right')); a.onclick = dec; b.onclick = inc; s.append(a, t, b); live.push(() => txt(t, get())); return s; }
function detail() {
  const root = el('div', 'det'), top = el('div', 'top'), ph = picBox('ph'), tt = el('div', 'tt', '<b></b><span class="num"></span>'), opt = el('div', 'opt'), b = el('button', 'btn pri num');
  const cur = () => S.look[S.cat] ? pieceOf(S.look[S.cat]) : null;
  top.append(ph.e, tt);
  root.append(top, opt, b);
  const row = (label, ...e) => { const l = txt(el('b'), label), d = el('div'); d.append(...e); opt.append(l, d); return [l, d]; };
  row(T('model'), stepper(() => { const l = list(S.cat), p = cur(); return `${p ? l.indexOf(p) + 1 : 0} / ${l.length}`; }, () => step(-1), () => step(1)));
  const dots = el('div', 'dots'), to = glider(dots), cs = stepper(() => { const p = cur(); return p ? colourOf(p) : '0 / 0'; }, () => { const p = cur(); if (p) tint(p, -1); }, () => { const p = cur(); if (p) tint(p, 1); }), colRow = row(T('colour'), dots, cs);
  const db = [];
  let dotsOf = null;
  const sh = pills([['auto', T('auto')], ['tee', T('tee')], ['bu', T('shirt')], ['crop', T('crop')], ['none', T('none')]], () => S.m.gear || S.state.shirt === 'manual' ? '' : shirtShown(), v => pick('shirt', { mode: v }), 'small'), tone = el('div', 'tone'), tt2 = glider(tone);
  const tb = ['#f2f2ee', '#1c1d21'].map((c, i) => { const x = el('button'); x.style.background = c; x.onclick = () => pick('shirt', { tex: i }); tip(x, T(i ? 'black' : 'white')); tone.appendChild(x); return x; }), shRow = row(T('undershirt'), sh.box, tone);
  const ar = pills([['auto', T('arms_auto')], ['manual', T('arms_own')]], () => S.state.arm, v => pick('arm', { mode: v }), 'small'), arRow = row(T('arms'), ar.box);
  b.onclick = () => { const p = cur(); if (p) add(p, ph.e); };
  live.push(() => {
    const p = cur();
    root.style.visibility = p ? '' : 'hidden';
    if (!p) return;
    ph.set(picUrl(p, S.colour[p.id] || 0));
    txt($('b', tt), p.name);
    txt($('span', tt), S.gift ? p.from : mine(p) ? T('owned') : money(priceOf(p)));
    const hexes = p.hex.length > 1 && p.hex.length <= 8;
    dots.classList.toggle('on', hexes);
    cs.hidden = hexes;
    if (hexes && dotsOf !== p) {
      dotsOf = p;
      while (db.length < p.hex.length) { const i = db.length, x = el('button'); x.onclick = () => tint(dotsOf, 0, i); dots.appendChild(x); db.push(x); }
      db.forEach((x, i) => { x.hidden = i >= p.hex.length; x.style.background = p.hex[i] || ''; });
    }
    if (hexes) to(db[S.colour[p.id] || 0]);
    for (const e of colRow) e.hidden = (p.tc || p.hex.length || 1) - (p.skip || []).length < 2;
    const t = p.cat === 'tops', m = S.m;
    for (const r of [shRow, arRow]) for (const e of r) e.hidden = !t;
    for (const k of ['auto', 'none']) sh.b[k].disabled = !!m.gear;
    for (const k of ['tee', 'bu', 'crop']) sh.b[k].disabled = !!m.gear || !hasShirt(k);
    sh.b.crop.hidden = !m.hasCrop;
    const s = shirtShown();
    tone.classList.toggle('no', !(['tee', 'bu', 'crop'].includes(s) || (s === 'auto' && m.hasShirt && !m.optional)));
    if (tone.offsetWidth) tt2(tb[S.state.shirtTex === 1 ? 1 : 0]);
    const k = inB(p);
    txt(b, S.gift ? T(k ? 'one_more' : 'add') : T(k ? 'one_more_price' : 'add_price', money(priceOf(p))));
  });
  return root;
}
const hasShirt = v => v === 'tee' ? S.m.hasTee ?? S.m.hasShirt : v === 'bu' ? S.m.hasBu ?? S.m.hasShirt : v === 'crop' ? S.m.hasCrop : true;
const shirtShown = () => hasShirt(S.state.shirt) ? S.state.shirt : 'none';
function payRow() { const p = pills(S.payWith.map(v => [v, T(v)]), () => S.pay, v => { S.pay = v; sync(); }, 'full small').box; p.hidden = S.gift || S.payWith.length < 2; return p; }
function check() { const b = el('button', 'chk', '<i></i>'); b.append(txt(el('span'), T('wear_now'))); b.onclick = () => { S.wearNow = !S.wearNow; sync(); }; live.push(() => b.classList.toggle('on', S.wearNow)); return b; }
const totalRow = () => { const s = el('div', 'sum num', '<span></span><span></span>'); txt(s.firstChild, T('total')); s.hidden = S.gift; return [s, tween(s.lastChild)]; };
function basket() {
  const root = el('div', 'bsk'), rows = {}, emp = txt(el('div', 'emp'), T('basket_empty')), [sum, tw] = totalRow(), buy = el('button', 'btn pri');
  root.appendChild(emp);
  buy.onclick = () => pay(S.basket.slice(), S.wearNow);
  live.push(() => {
    const keepIds = new Set(S.basket.map(b => pieceOf(b.v).id));
    for (const k in rows) if (!keepIds.has(k)) { rows[k].r.remove(); delete rows[k]; }
    emp.hidden = S.basket.length > 0;
    for (const b of S.basket) {
      const p = pieceOf(b.v);
      if (!rows[p.id]) {
        const r = el('div', 'bl num'), ph = picBox('ph', 'pf-' + p.cat), nm = el('b'), sub = el('span'), q = el('div', 'qty', `<button>${ico('pf-minus')}</button><b></b><button>${ico('pf-plus')}</button>`), x = el('button', 'ib s', ico('pf-close')), item = () => inB(p);
        nm.append(p.name, sub);
        q.children[0].onclick = () => { const i = item(); if (i.qty > 1) i.qty--; else S.basket.splice(S.basket.indexOf(i), 1); sync(); };
        q.children[2].onclick = () => { if (pcs() >= S.max) return done(T('basket_limit', S.max), true); item().qty++; sync(); };
        x.onclick = () => { S.basket.splice(S.basket.indexOf(item()), 1); sync(); };
        r.append(ph.e, nm, q, x);
        rows[p.id] = { r, ph, sub, n: q.children[1] };
        root.appendChild(r);
        r.animate([{ transform: 'translateX(1rem)', opacity: 0 }, { transform: 'none', opacity: 1 }], { duration: 260, easing: EASE });
      }
      const o = rows[p.id];
      o.ph.set(pictureOf(b.v));
      txt(o.n, String(b.qty));
      txt(o.sub, S.gift ? '' : money(priceOf(p, texOf(b.v)) * b.qty));
    }
    tw(basketTotal());
    txt(buy, T(S.busy ? 'wait' : S.gift ? 'give' : 'buy'));
    buy.disabled = S.busy || !S.basket.length;
  });
  return { list: root, sum, buy };
}
function wallet() {
  const w = el('div', 'wal num'), parts = [['cash', 'pf-cash'], ['bank', 'pf-bank']].filter(x => S[x[0]] != null && S.payWith.includes(x[0]));
  w.hidden = S.gift || !parts.length;
  for (const [k, icon] of parts) { const s = el('span', '', ico(icon) + '<i></i>'), t = tween($('i', s)); w.appendChild(s); live.push(() => t(S[k])); }
  return w;
}
let zone = 'full';
function tools() {
  const t = el('div', 'tools'), c = pills([['head', ico('pf-face'), T('cam_face')], ['body', ico('pf-tops'), T('cam_torso')], ['legs', ico('pf-legs'), T('cam_legs')], ['feet', ico('pf-shoes'), T('cam_feet')], ['full', ico('pf-body'), T('cam_full')]], () => zone, v => cam(v), 'dark ic');
  t.appendChild(c.box);
  const btn = (icon, name, key, fn) => { const b = el('button', 'ib dark', ico(icon)); if (fn) b.onclick = fn; tip(b, name, key); t.appendChild(b); return b; };
  for (const [icon, k, name, key] of [['pf-turn-left', 1, 'turn_left', 'Q'], ['pf-turn-right', -1, 'turn_right', 'E']]) { const b = btn(icon, T(name), key); b.onpointerdown = () => { turning = k; }; }
  const cp = btn('pf-view', T('own_hold'), 'C');
  cp.onpointerdown = e => { hold(true); try { cp.setPointerCapture(e.pointerId); } catch (x) { hold(true); } };
  cp.onpointerup = cp.onpointercancel = () => hold(false);
  btn('pf-random', T('random'), 'R', random);
  const u = btn('pf-undo', T('undo'), 'Z', undo), r = btn('pf-reset', T('reset'), 'X', reset);
  if (S.admin) { const a = btn('pf-tag', T('prices'), '', () => { S.pricing = !S.pricing; sync(); }); live.push(() => a.classList.toggle('on', S.pricing)); }
  live.push(() => { cp.classList.toggle('on', S.before); u.disabled = !S.hist.length; r.disabled = JSON.stringify(S.look) === JSON.stringify(S.own); });
  return t;
}
function leaveBtn() { const x = el('button', 'ib dark x', ico('pf-close')); tip(x, T('leave'), 'Esc'); x.onclick = leave; return x; }
let sure = 0;
function leave() {
  if (S.basket.length && performance.now() - sure > 2500) { sure = performance.now(); done(T('leave_sure'), true); return; }
  post('close');
}

function priceBox(m) {
  if (!S.admin) return;
  const box = el('section', 'panel pb pricing'), hd = el('div', 'hd'), x = el('button', 'ib s', ico('pf-close')), rows = [];
  hd.append(txt(el('h3'), T('prices')), x);
  x.onclick = () => { S.pricing = false; sync(); };
  box.appendChild(hd);
  const cur = () => S.look[S.cat] ? pieceOf(S.look[S.cat]) : null;
  const row = (label, keys, shown, has) => {
    const r = el('div', 'prow num', '<span><b></b><em></em></span>'), i = el('input'), set = txt(el('button', 'btn'), T('save')), no = txt(el('button', 'btn'), T('reset_price'));
    i.placeholder = '$';
    i.inputMode = 'numeric';
    i.maxLength = 8;
    const go = async price => {
      const k = keys(), own = S, q = await post('setPrices', { keys: k, price });
      if (S !== own) return;
      if (!q || !q.ok) return done(T('not_saved'), true);
      for (const key of k) { if (price == null) delete S.prices[key]; else S.prices[key] = price; }
      done(price == null ? T('price_removed') : T('price_set', money(price)));
      i.value = '';
      refilter();
      sync();
    };
    set.onclick = () => { const v = parseInt(i.value, 10); if (v >= 0) go(v); else i.focus(); };
    i.onkeydown = e => { e.stopPropagation(); if (e.key === 'Enter') set.click(); if (e.key === 'Escape') i.blur(); };
    no.onclick = () => go(null);
    r.append(i, set, no);
    box.appendChild(r);
    rows.push(() => { r.hidden = !has(); if (r.hidden) return; txt($('b', r), label()); txt($('em', r), shown()); });
  };
  row(() => catOf(S.cat).label, () => [catKey(S.cat)], () => money(S.prices[catKey(S.cat)] ?? S.def), () => true);
  row(() => cur().name, () => [keyOf(cur())], () => { const k = keyOf(cur()); return money(S.prices[k] ?? S.list[k] ?? S.prices[catKey(S.cat)] ?? S.def); }, () => !!cur());
  row(() => T('this_colour', (S.colour[cur().id] || 0) + 1), () => [`${keyOf(cur())}|${S.colour[cur().id] || 0}`], () => money(priceOf(cur())), () => !!cur());
  row(() => T('listed', list(S.cat).length), () => list(S.cat).map(keyOf), () => S.pack === 'r' ? T('rockstar') : S.pack === 'c' ? S.labels.custom : T('all'), () => list(S.cat).length > 0);
  live.push(() => { box.classList.toggle('open', S.pricing); if (S.pricing) for (const f of rows) f(); });
  m.appendChild(box);
}

function measure() { const r = rem(); G.W = st.clientWidth / r; G.H = innerHeight / r; G.e = G.W < 100 ? 1.25 : 2.5; G.ph = clamp(38, G.H - (G.W < 100 ? 15 : 10.5), 62); G.pt = Math.max(4.5, (G.H - 4 - G.ph) / 2); st.style.setProperty('--e', G.e + 'rem'); }
function stand(x) { G.px = x; const t = $('.tools'), first = !t.style.transform; if (first) t.style.transition = 'none'; t.style.transform = `translateX(calc(${x}rem - 50%))`; if (first) { void t.offsetWidth; t.style.transition = ''; } place(true); }
function place(now) {
  const r = rem(), left = st.getBoundingClientRect().left, x = (left + G.px * r) / innerWidth;
  st.classList.toggle('full', zone === 'full');
  post('cam', zone === 'full' ? { stand: { x, y: (G.pt + G.ph / 2) * r / innerHeight, h: G.ph * r / innerHeight, now } } : { preset: CAM[zone], tx: x });
}
function cam(z) { zone = z; place(false); sync(); }
const cols = (pg, width) => pg.cols(Math.max(2, Math.floor((width + .6) / 8.4)));
const panel = (cls, ...e) => { const p = el('section', 'panel ' + cls); p.append(...e); return p; };
const zoneOf = c => catOf(c).zone, zoneCats = z => KEYS().filter(c => zoneOf(c) === z), zonesUsed = () => ZONES.filter(z => zoneCats(z).length), firstOf = z => zoneCats(z).find(c => S.BY[c].length) || zoneCats(z)[0];
function root(cls) { const m = el('div', 'menu on ' + (cls || '')); st.appendChild(m); return m; }
function subNav(go) {
  const row = el('div', 'subs'), subs = {};
  for (const z of zonesUsed()) { subs[z] = pills(zoneCats(z).map(c => [c, `<span></span><em class="num">${S.BY[c].length}</em>`]), () => S.cat, go, 'small'); for (const c of zoneCats(z)) txt($('span', subs[z].b[c]), catOf(c).label); row.appendChild(subs[z].box); }
  live.push(() => { for (const z in subs) subs[z].box.hidden = z !== zoneOf(S.cat); row.hidden = zoneCats(zoneOf(S.cat)).length < 2; });
  return row;
}
function base(m, pg, lay, o = {}) {
  priceBox(m);
  return { m, focus(c, follow) { S.cat = c; if (o.focus) o.focus(c); sync(); pg.set(c, follow); }, go(c) { S.cat = c; S.peek = null; zone = o.full ? 'full' : zoneOf(c); if (o.focus) o.focus(c); sync(); pg.set(c, true); place(false); dress(); }, show(first) { measure(); lay(); pg.set(S.cat); if (first) { zone = o.full ? 'full' : zoneOf(S.cat); place(true); } if (o.focus) o.focus(S.cat); sync(); }, ...(o.more || {}) };
}
const zonePills = (go, cls) => pills(zonesUsed().map(z => [z, T('zone_' + z)]), () => zoneOf(S.cat), z => go(firstOf(z)), cls).box;
function bag(m, bk, cls) {
  const b = panel('pb ' + (cls || ''), txt(el('h3', 'bgoal'), T('basket')), bk.list, bk.sum, payRow(), check(), bk.buy), t = el('button', 'ib dark bagb', ico('pf-basket') + '<i class="num"></i>');
  $('.bgoal', b).classList.remove('bgoal');
  t.classList.add('bgoal');
  tip(t, T('basket'), 'B');
  let open = false, was = 0;
  t.onclick = () => { open = !open; sync(); };
  live.push(() => {
    const n = pcs();
    if (n && !was && G.W - 2 * G.e - (b.room || 0) > 30) open = true;
    if (!n && was) open = false;
    was = n;
    if (b.classList.contains('open') !== open) { b.classList.toggle('open', open); if (b.lay) b.lay(); }
    t.classList.toggle('on', open);
    const i = $('i', t);
    i.hidden = !n;
    txt(i, String(n));
  });
  m.append(b, t);
  return { b, toggle: () => t.onclick() };
}
function side(cls) { const bk = basket(), foot = el('div', 'foot sidefoot'), hd = el('div', 'hd'); hd.append(txt(el('h3', 'bgoal'), T('basket')), check()); foot.append(hd, bk.list, bk.sum, payRow(), bk.buy); return panel(cls, wallet(), detail(), foot); }
function catNav(go) {
  const nav = el('div', 'nav'), to = glider(nav), b = {};
  for (const c of KEYS()) { b[c] = el('button', 'num', `${ico('pf-' + c)}<span></span><em>${S.BY[c].length}</em>`); txt($('span', b[c]), catOf(c).label); b[c].onclick = () => go(c); tip(b[c], catOf(c).label); nav.appendChild(b[c]); }
  live.push(() => { for (const c in b) b[c].classList.toggle('on', c === S.cat); to(b[S.cat]); });
  return nav;
}
const MAIN = { head: 'hats', body: 'tops', hands: 'watches', legs: 'legs', feet: 'shoes' };
function pinSet(m, go, cls, AT) {
  const pins = {};
  for (const z of zonesUsed()) {
    const c0 = catOf(MAIN[z]) ? MAIN[z] : firstOf(z), q = el('button', 'pin ' + AT[z][0] + ' ' + (cls || '')), l = el('div', 'lead show'), pic = picBox('pt', 'pf-' + c0);
    q.append(pic.e, txt(el('span'), T('zone_' + z)));
    q.onclick = () => go(firstOf(z), z);
    m.append(l, q);
    pins[z] = { q, l };
    live.push(() => pic.set(pictureOf(S.look[c0])));
  }
  return { pins, place(tiny, most) {
    for (const z in pins) {
      const [s, dx, y, bx] = AT[z], { q, l } = pins[z], k = G.ph, sg = s === 'r' ? 1 : -1, x = G.px + sg * (tiny ? Math.min(dx * k, most) : dx * k), yy = G.pt + y * k, b = G.px + sg * bx * k;
      q.style.left = x + 'rem';
      q.style.top = yy + 'rem';
      l.style.cssText = `top:${yy}rem;left:${Math.min(x, b)}rem;width:${Math.abs(x - b)}rem`;
    }
    m.classList.toggle('tiny', tiny);
  } };
}
const vars = (m, o) => { for (const k in o) m.style.setProperty('--' + k, o[k] + 'rem'); };

const SHOPS = {
  catalogue() {
    const m = root(), pg = pages(), bk = basket(), go = c => stage.go(c), p = panel('pnl cat'), hd = el('div', 'hd'), foot = el('div', 'foot');
    foot.appendChild(detail());
    hd.append(zonePills(go), wallet());
    p.append(hd, subNav(go), filters(), pg.box, foot);
    m.append(p, tools(), leaveBtn());
    const b = bag(m, bk);
    const lay = () => { const L = clamp(38, G.W * .45, 54), all = G.W - L - 2 * G.e, over = b.b.classList.contains('open') && all > 52, gap = all - (over ? 25 : 0); p.classList.toggle('slim', L < 50); cols(pg, L - 3); b.b.room = L; b.b.classList.toggle('up', !over); vars(m, { L, gap }); stand(G.e + L + gap / 2); };
    b.b.lay = lay;
    return base(m, pg, lay, { more: { bag: b.toggle } });
  },
  look() {
    const m = root(), pg = pages(), rows = el('div', 'nav rows'), to = glider(rows), row = {}, [sum, tw] = totalRow(), buy = txt(el('button', 'btn pri'), T('buy_look')), title = el('h2');
    for (const c of KEYS()) {
      const r = el('button', 'lr num'), pic = picBox('ph', 'pf-' + c), em = el('em'), u = el('u', '', ico('pf-close'));
      r.append(pic.e, txt(el('span'), catOf(c).one), em, u);
      r.onclick = e => { if (e.target.closest('u')) change(() => back(c)); else stage.go(c); };
      rows.appendChild(r);
      row[c] = { r, pic, em };
    }
    buy.onclick = buyLook;
    live.push(() => {
      for (const c in row) { const v = S.look[c], { r, pic, em } = row[c]; pic.set(pictureOf(v)); r.classList.toggle('has', !!v); r.classList.toggle('new', !!v && v !== S.own[c]); r.classList.toggle('on', c === S.cat); if (v && !S.gift) txt(em, money(priceOf(pieceOf(v), texOf(v)))); }
      to(row[S.cat].r);
      tw(lookTotal());
      buy.disabled = S.busy || !fresh().length;
      txt(title, catOf(S.cat).label);
    });
    const foot = el('div', 'foot'), d = detail(), hd = el('div', 'hd');
    d.classList.add('noadd');
    foot.appendChild(d);
    hd.append(title, wallet());
    const p = panel('pnr', hd, filters(), pg.box, foot);
    m.append(panel('pnl', txt(el('h2'), T('your_look')), rows, sum, payRow(), buy), p, tools(), leaveBtn());
    return base(m, pg, () => { const L = clamp(17, G.W * .19, 22), R = clamp(32, G.W * .36, 46), gap = G.W - L - R - 2 * G.e; vars(m, { L, R, gap }); p.classList.toggle('slim', R < 34); cols(pg, R - 3); stand(G.e + L + gap / 2); });
  },
  boutique() {
    const m = root(), pg = pages(), nav = catNav(c => stage.go(c)), r = el('div', 'colm'), p = panel('pnl row', nav, r), s = side('pnr');
    r.append(filters(), pg.box);
    m.append(p, s, tools(), leaveBtn());
    return base(m, pg, () => { const L = clamp(32, G.W * .41, 52), R = clamp(22, G.W * .22, 27), gap = G.W - L - R - 2 * G.e, thin = L < 44; vars(m, { L, R, gap }); nav.classList.toggle('thin', thin); s.classList.toggle('slim', R < 26); cols(pg, L - 4.5 - (thin ? 3.25 : 12.5)); p.classList.toggle('slimf', L < 40); stand(G.e + L + gap / 2); });
  },
  body() {
    const m = root(), pg = pages(), title = el('h2'), hd = el('div', 'hd'), go = c => stage.go(c), pins = pinSet(m, go, '', PINS);
    hd.append(title);
    live.push(() => { txt(title, T('zone_' + zoneOf(S.cat))); for (const z in pins.pins) pins.pins[z].q.classList.toggle('on', zoneOf(S.cat) === z); });
    const p = panel('pnl', hd, subNav(go), filters(), pg.box), s = side('pnr');
    m.append(p, s, tools(), leaveBtn());
    return base(m, pg, () => { const L = clamp(28, G.W * .3, 38), R = clamp(22, G.W * .22, 27), gap = G.W - L - R - 2 * G.e; vars(m, { L, R, gap }); s.classList.toggle('slim', R < 26); p.classList.toggle('slimf', L < 32); cols(pg, L - 3); stand(G.e + L + gap / 2); pins.place(gap < G.ph * .27 * 2 + 21, gap / 2 - 4.5); }, { full: true });
  },
  mirror() {
    const m = root('dui'), pg = pages(), go = c => stage.go(c), hd = el('div', 'hd'), p = panel('glass gl', hd, subNav(go), filters(), pg.box), s = side('glass gr');
    hd.append(zonePills(go));
    m.append(p, s, tools(), leaveBtn());
    return base(m, pg, () => { const L = clamp(31, G.W * .37, 47), R = clamp(22, G.W * .22, 27), gap = G.W - L - R - 2 * G.e - 6.5; vars(m, { L, R, gap }); s.classList.toggle('slim', R < 27); p.classList.toggle('slimf', L < 38); cols(pg, L - 3); stand(G.e + 3.25 + L + gap / 2); });
  },
  boards() {
    const m = root('dui'), pg = pages(), foot = el('div', 'foot'), title = el('h2'), hd = el('div', 'hd'), x = el('button', 'ib s', ico('pf-close')), bk = basket();
    let open = zoneOf(S.cat);
    const shut = () => { if (!open) return false; open = null; sync(); return true; };
    const pins = pinSet(m, (c, z) => { if (open === z) shut(); else stage.go(c); }, 'tilt', PINS);
    foot.appendChild(detail());
    hd.append(title, x);
    x.onclick = shut;
    tip(x, T('close'));
    const b = panel('glass board', hd, subNav(c => stage.go(c)), filters(), pg.box, foot);
    m.append(b, tools(), leaveBtn());
    const bg = bag(m, bk, 'glassb');
    live.push(() => { txt(title, T('zone_' + zoneOf(S.cat))); for (const z in pins.pins) pins.pins[z].q.classList.toggle('on', open === z); b.classList.toggle('open', !!open); const right = !!open && PINS[open][0] === 'r'; b.classList.toggle('gr', right); b.classList.toggle('gl', !right); bg.b.classList.toggle('left', right); });
    const o = base(m, pg, () => { const L = clamp(24, G.W * .28, 34); vars(m, { L, R: L, gap: clamp(17, G.W - 2 * L - 2 * G.e - 6, 40) }); b.classList.toggle('slim', L < 31); b.classList.toggle('slimf', L < 31); cols(pg, L - 3); bg.b.room = L; stand(G.W / 2); pins.place(G.W / 2 - L - G.e - 2 < G.ph * .27 + 10, G.W / 2 - L - G.e - 2.5 - 5.5); }, { full: true, focus: c => { if (open) open = zoneOf(c); }, more: { bag: bg.toggle, shut } });
    const g = o.go;
    o.go = c => { open = zoneOf(c); g(c); };
    return o;
  },
  prices() {
    const m = root('dui'), pg = pages(), nav = catNav(c => stage.go(c)), r = el('div', 'colm'), p = panel('glass gl row', nav, r), [sum, tw] = totalRow(), buy = txt(el('button', 'btn pri'), T('buy_look')), d = detail(), s = panel('glass gr low', wallet(), d, sum, payRow(), buy), tags = {};
    d.classList.add('noadd');
    r.append(filters(), pg.box);
    m.append(p, s);
    for (const c of KEYS()) {
      const t = el('div', 'ptag ' + (TAGS[c] || TAGS.tops)[0] + ' num'), l = el('div', 'lead'), pic = picBox('ph', 'pf-' + c), tx = el('span', 'tx', '<b></b><em></em>'), x = el('button', 'ib s', ico('pf-close'));
      x.onclick = e => { e.stopPropagation(); change(() => back(c)); };
      t.append(pic.e, tx, x);
      t.onclick = () => stage.go(c);
      m.append(l, t);
      tags[c] = { t, l, pic };
    }
    buy.onclick = buyLook;
    function put() {
      for (const sd of ['l', 'r']) {
        let last = -99;
        for (const c of fresh().filter(k => (TAGS[k] || TAGS.tops)[0] === sd).sort((a, b) => TAGS[a][1] - TAGS[b][1])) {
          const [, y, bx] = TAGS[c], { t, l } = tags[c], sg = sd === 'r' ? 1 : -1, x = G.px + sg * (G.mini ? .19 : G.tiny ? .21 : .25) * G.ph, by = G.pt + y * G.ph, yy = Math.max(by, last + 4.75, 7.5), b = G.px + sg * bx * G.ph;
          last = yy;
          t.style.left = x + 'rem';
          t.style.top = yy + 'rem';
          l.style.cssText = `left:${b}rem;top:${by}rem;width:${Math.hypot(x - b, yy - by)}rem;transform:rotate(${Math.atan2(yy - by, x - b)}rad)`;
        }
      }
    }
    live.push(() => {
      const f = fresh();
      tw(lookTotal());
      buy.disabled = S.busy || !f.length;
      for (const c in tags) { const { t, l, pic } = tags[c], v = S.look[c], on = f.includes(c); t.classList.toggle('show', on); l.classList.toggle('show', on); if (on) { pic.set(pictureOf(v)); txt($('b', t), pieceOf(v).name); txt($('em', t), S.gift ? '' : money(priceOf(pieceOf(v), texOf(v)))); } }
      put();
    });
    m.append(tools(), leaveBtn());
    return base(m, pg, () => { const L = clamp(24, G.W * .3, 42), R = clamp(20, G.W * .21, 26), gap = G.W - L - R - 2 * G.e - 6.5, thin = L < 46; vars(m, { L, R, gap }); s.classList.toggle('slim', R < 27); nav.classList.toggle('thin', thin); p.classList.toggle('slimf', L < 40); cols(pg, L - 4.5 - (thin ? 3.25 : 12.5)); G.mini = gap < G.ph * .42 + 24; G.tiny = gap < G.ph * .5 + 34; m.classList.toggle('tiny', G.tiny); m.classList.toggle('mini', G.mini); stand(G.e + 3.25 + L + gap / 2); put(); }, { full: true });
  },
};
const PINS = { head: ['r', .22, .075, .08], body: ['l', .26, .27, .13], hands: ['r', .27, .5, .2], legs: ['l', .24, .7, .07], feet: ['r', .22, .93, .1] };
const TAGS = { hats: ['l', .02, .05], glasses: ['r', .075, .04], masks: ['l', .11, .04], ears: ['r', .15, .05], chains: ['l', .19, .05], tops: ['l', .3, .13], vests: ['r', .26, .13], bags: ['r', .36, .13], decals: ['l', .4, .1], gloves: ['l', .52, .19], watches: ['r', .5, .19], bracelets: ['r', .58, .19], legs: ['l', .7, .07], shoes: ['r', .92, .1] };

let turning = 0, moving = null, camQ = null;
const camSend = () => { if (camQ) { post('cam', camQ); camQ = null; } };
const empty = t => t === st || t === document.body || t === document.documentElement || (t.classList && t.classList.contains('menu'));
addEventListener('pointerdown', e => { if (S && e.button === 0 && empty(e.target)) moving = { x: e.clientX, y: e.clientY }; });
addEventListener('pointermove', e => { if (!moving) return; const dx = e.clientX - moving.x, dy = e.clientY - moving.y; moving = { x: e.clientX, y: e.clientY }; camQ = { dx: (camQ ? camQ.dx : 0) + dx, dy: (camQ ? camQ.dy : 0) + dy }; requestAnimationFrame(camSend); });
addEventListener('pointerup', () => { turning = 0; moving = null; });
addEventListener('wheel', e => { if (S && empty(e.target)) post('cam', { zoom: e.deltaY > 0 ? .15 : -.15 }); }, { passive: true });
const held = new Set();
setInterval(() => { if (!S) return; const t = turning + (held.has('q') || held.has('a') ? 1 : 0) - (held.has('e') || held.has('d') ? 1 : 0); if (t) post('cam', { turn: t * 4 }); }, 33);
addEventListener('keydown', e => {
  if (!S) return;
  if (e.target.tagName === 'INPUT') { if (e.key === 'Escape') e.target.blur(); return; }
  const k = e.key.toLowerCase(), p = S.look[S.cat] && pieceOf(S.look[S.cat]);
  if ('qead'.includes(k) && k.length === 1) held.add(k);
  else if (k === 'arrowright' || k === 'arrowleft') { e.preventDefault(); step(k === 'arrowright' ? 1 : -1); }
  else if (k === 'arrowup' || k === 'arrowdown') { e.preventDefault(); if (p) tint(p, k === 'arrowup' ? 1 : -1); }
  else if (k === 'c') hold(true);
  else if (e.repeat) return;
  else if (k === 'r') random();
  else if (k === 'z') undo();
  else if (k === 'x') reset();
  else if (k === 'b') { if (stage.bag) stage.bag(); }
  else if (k === 'escape') { if (S.pricing) { S.pricing = false; sync(); } else if (!(stage.shut && stage.shut())) leave(); }
  else if (k === 'f') { const i = $('.fld input'); if (i) { i.focus(); e.preventDefault(); } }
  else if (k === 'enter' && p && !$('.noadd')) add(p, $('.det .ph'));
});
addEventListener('keyup', e => { const k = e.key.toLowerCase(); held.delete(k); if (S && k === 'c') hold(false); });
addEventListener('resize', () => { if (S) { stage.show(false); } });

const FAV = () => 'purefx-fav-' + S.g;
function keepFav() { try { localStorage.setItem(FAV(), JSON.stringify([...S.fav])); } catch (e) { return; } }
function loadFav() { try { return new Set(JSON.parse(localStorage.getItem(FAV()) || '[]')); } catch (e) { return new Set(); } }
async function json(url) { try { return await (await fetch(url)).json(); } catch (e) { return null; } }
const nameOfColl = n => { if (n === '') return T('rockstar'); const own = S.labels.packs[n.toLowerCase()]; if (own) return own; return n.replace(/^(mp_[mf]_freemode_01_|mp_[mf]_|male_freemode_|female_freemode_|male_|female_)/i, '').replace(/_/g, ' ').trim().replace(/\b\w/g, c => c.toUpperCase()); };
const isRockstar = n => n === '' || /^(mp_[mf]_|male_|female_)/i.test(n);
function piece(c, coll, li, n) {
  const key = `${S.g}:${coll === '' ? 'base' : coll.toLowerCase()}:${c.part}:${li}`, x = EXTRA[key] || {}, hex = [];
  for (const t in x.colours || {}) if (x.colours[t] && /^#[0-9a-f]{6}$/i.test(x.colours[t].main || '') && !x.colours[t].hidden && !x.colours[t].removed) hex[+t] = x.colours[t].main;
  const full = hex.length > 0 && !hex.includes(undefined) && Object.keys(hex).length === hex.length ? hex : [];
  return { id: `${c.key}|${coll.toLowerCase()}|${li}`, cat: c.key, coll, li, n, name: S.names[key] || (x.item && x.item.label) || x.label || `${c.one} ${n}`, from: nameOfColl(coll), pack: isRockstar(coll) ? 'r' : 'c', hex: full, hues: full.map(hueOf), tc: 0, skip: [] };
}
async function load(c) {
  const mineS = S, r = await post('items', { cat: c.key }), l = [];
  if (S !== mineS) return;
  const push = (coll, li, tex) => { const p = piece(c, coll, li, l.length + 1); if (!S.P.has(p.id)) { S.P.set(p.id, p); l.push(p); if (tex) S.colour[p.id] = tex; } };
  if (r.items) { for (const x of r.items) if (!x.none) push(x.coll, x.li); }
  else for (const col of r.collections || []) { const hid = new Set(col.hidden || []), first = new Map((col.first || []).map(x => [x.li, x.tex])); for (let li = 0; li < col.count; li++) if (!hid.has(li)) push(col.name, li, first.get(li)); }
  S.BY[c.key] = l;
  const cur = r.current;
  if (cur && cur.li >= 0) {
    const id = `${c.key}|${(cur.coll || '').toLowerCase()}|${cur.li}`;
    if (!S.P.has(id)) S.P.set(id, piece(c, cur.coll || '', cur.li, 0));
    const p = S.P.get(id);
    if (!p.n) p.name = c.one;
    p.tc = cur.texCount || 0;
    S.colour[id] = cur.tex || 0;
    S.own[c.key] = `${id}:${cur.tex || 0}`;
  }
}
async function open(d) {
  shut();
  const b = d.store, mineS = { g: d.gender, texts: d.texts || {}, labels: d.labels || { custom: '', packs: {} }, pictures: !!d.pictures, prices: b.prices || {}, list: b.list || {}, sale: b.sale || {}, names: b.names || {}, def: b.default ?? 100, admin: !!b.admin && !b.gift, gift: !!b.gift, payWith: b.pay || ['cash'], max: b.max || 30, cash: b.cash, bank: b.bank, state: d.state || { shirt: 'auto', shirtTex: 0, arm: 'auto' }, m: {}, P: new Map(), BY: {}, own: {}, look: {}, on: {}, colour: {}, basket: [], hist: [], q: '', sort: '', hue: '', pack: '', favOnly: false, before: false, peek: null, pricing: false, wearNow: true, busy: false };
  S = mineS;
  S.pay = S.payWith[0];
  S.cats = d.cats.map(c => ({ ...c, zone: ZONE[c.cam] || 'body', one: c.one || c.label }));
  lang = d.lang || 'en';
  document.documentElement.lang = lang;
  if (!PICS && S.pictures) { const l = await json('../pics/index.json'); PICS = new Map((l || []).map(f => [f.toLowerCase(), f])); }
  if (!EXTRA) { EXTRA = {}; const d2 = ((await json('../../data/script_data.json')) || {}).pieces || {}; for (const k in d2) EXTRA[k.toLowerCase()] = d2[k]; }
  if (S !== mineS) return;
  S.fav = loadFav();
  await Promise.all(S.cats.map(load));
  const first = await post('match');
  if (S !== mineS) return;
  take(first);
  for (const p of S.P.values()) if (p.hex.length) S.anyHue = true;
  S.look = { ...S.own };
  S.on = { ...S.own };
  S.cat = S.BY.tops && S.BY.tops.length ? 'tops' : S.cats[0].key;
  stage = (SHOPS[d.shop] || SHOPS.catalogue)();
  st.hidden = false;
  stage.show(true);
  stage.m.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 180, easing: 'ease-out' });
  document.fonts.ready.then(() => { if (S === mineS) stage.show(false); });
}
function shut() {
  S = null;
  stage = null;
  live = [];
  grids = [];
  held.clear();
  turning = 0;
  st.hidden = true;
  tipBox.classList.remove('on');
  for (const m of $$('.menu', st)) m.remove();
}
addEventListener('message', e => { const d = e.data || {}; if (e.source !== parent || !d.pfxStore) return; if (d.pfxStore === 'open') open(d.data); else shut(); });
parent.postMessage({ pfxStoreReady: 1 }, '*');
