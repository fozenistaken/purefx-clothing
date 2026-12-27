const RES = typeof GetParentResourceName === 'function' ? GetParentResourceName() : 'purefx_wardrobe';
const post = (name, data) => fetch(`https://${RES}/${name}`, { method: 'POST', headers: { 'Content-Type': 'application/json; charset=UTF-8' }, body: JSON.stringify(data || {}) })
  .then(r => r.json()).catch(() => ({}));
const $ = id => document.getElementById(id);
const pad3 = n => String(n).padStart(3, '0');
const use = (id, cls) => `<svg${cls ? ` class="${cls}"` : ''}><use href="#${id}"/></svg>`;
const el = (tag, cls, html) => { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; };
const txt = (e, t) => { e.textContent = t; return e; };
const T = (key, ...args) => { let i = 0; return String(S.texts[key] ?? key).replace(/%s/g, () => String(args[i++])); };

const S = {
  open: false, g: 'm', cats: [], data: {}, cur: 'tops', src: '*', q: '', lastCat: 'tops',
  state: { shirt: 'auto', shirtTex: 0, arm: 'auto' }, match: {}, pics: null, picsOn: false,
  pillPos: {}, scroll: {}, shown: {}, vm: {}, texts: {}, labels: { custom: '', packs: {} }, lang: 'en',
};

const collName = n => {
  if (n === '') return T('ui_rockstar');
  const own = S.labels.packs[n.toLowerCase()]; if (own) return own;
  const t = n.replace(/^(mp_[mf]_freemode_01_|mp_[mf]_|male_freemode_|female_freemode_|male_|female_)/i, '').replace(/_/g, ' ').trim();
  return t.replace(/\b\w/g, c => c.toUpperCase());
};
const isRockstar = n => n === '' || /^(mp_[mf]_|male_|female_)/i.test(n);
const catOf = key => S.cats.find(c => c.key === key);

const realItems = d => d.list.filter(x => !x.none);
const NUMS = new WeakMap();
function numOf(items, x) { let m = NUMS.get(items); if (!m) { m = new Map(items.map((y, i) => [y, i])); NUMS.set(items, m); } return m.get(x) ?? -1; }
const posOf = d => d.list.findIndex(x => x.none ? d.sel.li < 0 : (x.coll === d.sel.coll && x.li === d.sel.li));
function modelNo(key) { const d = S.data[key]; if (!d) return '-'; const p = posOf(d); if (p < 0) return '-'; return d.list[p].none ? T('ui_none') : String(realItems(d).indexOf(d.list[p])); }

async function loadCat(c) {
  const r = await post('items', { cat: c.key });
  const list = [];
  if (r.items) for (const x of r.items) list.push(x.none ? { none: true } : { coll: x.coll, li: x.li, group: x.group });
  else {
    if (!c.keep) list.push({ none: true });
    for (const col of (r.collections || [])) { const hid = new Set(col.hidden || []), first = new Map((col.first || []).map(x => [x.li, x.tex])); for (let li = 0; li < col.count; li++) if (!hid.has(li)) list.push({ coll: col.name, li, tex: first.get(li) || 0 }); }
  }
  const cur = r.current || {};
  S.data[c.key] = { list, grouped: !!r.items, sel: { coll: cur.coll || '', li: cur.li ?? -1, tex: cur.tex || 0, texCount: cur.texCount || 0 } };
}
function pick(key) {
  S.cur = key; S.q = ''; S.src = '*';
  if (catOf(key)) S.lastCat = key;
  const c = catOf(key); if (c) { post('cam', { preset: c.cam }); S.cam = c.cam; }
  render();
}
async function wear(key, coll, li, tex) {
  const d = S.data[key]; if (!d) return;
  const same = d.sel.coll === coll && d.sel.li === li;
  d.sel = { coll, li, tex, texCount: same ? d.sel.texCount : 0, skip: same ? d.sel.skip : [] }; outfitSet(key); render();
  const r = await post('wear', { cat: key, coll, li, tex });
  d.sel.texCount = r.texCount || 0; d.sel.skip = r.skip || []; take(r); outfitSet(key);
  if (key === 'tops') { const g = catOf('gloves'); if (g) await loadCat(g); }
  render();
}
async function wearNone(key) {
  const d = S.data[key]; if (!d) return;
  d.sel = { coll: '', li: -1, tex: 0, texCount: 0 }; outfitSet(key); render();
  take(await post('wear', { cat: key, none: true })); render();
}
function step(key, dd) {
  const d = S.data[key]; if (!d || !d.list.length) return;
  const n = d.list.length; let i = posOf(d); i = ((i < 0 ? 0 : i + dd) + n) % n;
  const x = d.list[i]; if (x.none) wearNone(key); else wear(key, x.coll, x.li, x.tex || 0);
  S.scrollToSel = true;
}
function texStep(key, dd) {
  const d = S.data[key]; if (!d || d.sel.texCount < 2) return;
  const skip = d.sel.skip || [], n = d.sel.texCount;
  for (let i = 1; i < n; i++) {
    const t = ((d.sel.tex + dd * i) % n + n) % n;
    if (!skip.includes(t)) { wear(key, d.sel.coll, d.sel.li, t); return; }
  }
}
function take(r) { if (r && r.state) S.state = r.state; if (r && r.match) S.match = r.match; }
async function shirtMode(mode) { take(await post('shirt', { mode })); outfitSet('tops'); render(); }
async function shirtTone(tex) { take(await post('shirt', { tex })); outfitSet('tops'); render(); }
async function armMode(mode) { take(await post('arm', { mode })); render(); }
function toast(text, bad) { $('toastText').textContent = text; const t = $('toast'); t.classList.toggle('is-bad', !!bad); t.classList.add('is-on'); clearTimeout(toast.h); toast.h = setTimeout(() => t.classList.remove('is-on'), 1800); }
function leave() { if (ST.starter) return; if (ST.locker) { post('close', {}); return; } if (ST.basket.length) openModal(true); else post('close', {}); }
function openModal(on, id = 'leaveModal') {
  const m = $(id);
  clearTimeout(m._hide);
  if (on) { m.hidden = false; requestAnimationFrame(() => requestAnimationFrame(() => m.classList.add('is-open'))); }
  else { m.classList.remove('is-open'); m._hide = setTimeout(() => { m.hidden = true; }, 220); }
}
$('mStay').onclick = () => openModal(false);
$('mDrop').onclick = () => { openModal(false); ST.basket = []; post('close', {}); };
$('sBack').onclick = () => openModal(false, 'starterModal');
$('sYes').onclick = () => { openModal(false, 'starterModal'); finishStarter(); };

const PILLQ = [];
function flushPills() { while (PILLQ.length) PILLQ.shift()(); }
function choose(box, value, id) {
  let on = null;
  box.querySelectorAll(':scope > button').forEach(b => { const a = b.dataset.v === String(value); b.classList.toggle('is-active', a); if (a) on = b; });
  const pill = box.querySelector(':scope > .pill'); if (!pill) return;
  if (!PILLQ.length) requestAnimationFrame(flushPills);
  PILLQ.push(() => {
    if (!box.isConnected) return;
    if (!on) { pill.style.opacity = '0'; if (id) delete S.pillPos[id]; return; }
    const to = { x: on.offsetLeft, y: on.offsetTop, w: on.offsetWidth, h: on.offsetHeight }, from = id && S.pillPos[id];
    pill.classList.add('no-anim');
    const p0 = from || to;
    pill.style.width = to.w + 'px'; pill.style.height = to.h + 'px';
    pill.style.transform = `translate3d(${p0.x}px, ${p0.y}px, 0)`; pill.style.opacity = '1';
    void pill.offsetWidth; pill.classList.remove('no-anim');
    pill.style.transform = `translate3d(${to.x}px, ${to.y}px, 0)`;
    if (id) S.pillPos[id] = to;
  });
}
const SEEN = new Set();
function showPic(img, box) {
  const done = () => { img.classList.add('ok'); if (box) box.classList.add('has-pic'); SEEN.add(img.src); };
  if (SEEN.has(img.src)) done(); else img.onload = done;
}
const PICPOOL = new Map();
function picImg(c, coll, li) {
  if (!c || !S.picsOn || !S.pics || li < 0) return null;
  const f = `${S.g}/${coll === '' ? 'base' : coll}/${c.prefix}_${pad3(li)}_a.webp`.toLowerCase();
  if (!S.pics.has(f)) return null;
  const src = 'pics/' + S.pics.get(f), reuse = PICPOOL.get(src);
  if (reuse && reuse.length) { const img = reuse.pop(); img.onload = null; return img; }
  const img = new Image(); img.decoding = 'async'; img.alt = ''; img.src = src;
  return img;
}
function pooled(c, coll, li) {
  if (!c || !S.picsOn || !S.pics || li < 0) return false;
  const f = `${S.g}/${coll === '' ? 'base' : coll}/${c.prefix}_${pad3(li)}_a.webp`.toLowerCase();
  if (!S.pics.has(f)) return false;
  const r = PICPOOL.get('pics/' + S.pics.get(f)); return !!(r && r.length);
}
function inputRow(label, range, value, onStep, onEnter) {
  const w = el('div', 'inp', `<span><b></b><em class="num"></em></span><div><button data-d="-1">${use('pf-left')}</button><input class="num" inputmode="numeric" spellcheck="false"><button data-d="1">${use('pf-right')}</button></div>`);
  txt(w.querySelector('b'), label); txt(w.querySelector('em'), range);
  const inp = w.querySelector('input'); inp.value = value;
  w.querySelectorAll('button').forEach(b => b.onclick = () => onStep(Number(b.dataset.d)));
  inp.onkeydown = e => { e.stopPropagation(); if (e.key === 'Enter') { onEnter(parseInt(inp.value, 10)); inp.blur(); } };
  inp.onfocus = () => inp.select();
  return w;
}
function steppers(key = S.cur, labels = true) {
  const d = S.data[key], box = el('div', 'inputs'); if (!d) return box;
  const n = realItems(d).length;
  box.appendChild(inputRow(labels ? T('ui_model') : '', `0 - ${Math.max(0, n - 1)}`, modelNo(key), dd => { S.cur = key; step(key, dd); }, v => { const it = realItems(d)[v]; if (it) wear(key, it.coll, it.li, it.tex || 0); }));
  box.appendChild(inputRow(labels ? T('ui_colour') : '', `0 - ${Math.max(0, (d.sel.texCount || 1) - 1)}`, d.sel.li < 0 ? '-' : String(d.sel.tex || 0), dd => { S.cur = key; texStep(key, dd); },
    v => { if (v >= 0 && v < d.sel.texCount && !(d.sel.skip || []).includes(v)) wear(key, d.sel.coll, d.sel.li, v); }));
  return box;
}
const hasShirt = (m, v) => v === 'tee' ? m.hasTee ?? m.hasShirt : v === 'bu' ? m.hasBu ?? m.hasShirt : v === 'crop' ? m.hasCrop : true;
function shirtShown(m, st) { return hasShirt(m, st.shirt) ? st.shirt : 'none'; }

function shirtPart(key = S.cur) {
  if (key !== 'tops') return null;
  const m = S.match || {}, st = S.state;
  const box = el('div', 'shirt');
  const a = el('div', '', `<div class="h"><b>${T('ui_undershirt')}</b><em></em></div><div class="row2"><div class="seg"><i class="pill"></i><button data-v="auto">${T('ui_auto')}</button><button data-v="tee">${T('ui_tee')}</button><button data-v="bu">${T('ui_shirt')}</button><button data-v="crop">${T('ui_crop')}</button><button data-v="none">${T('ui_none')}</button></div><div class="tone"><button class="tw" data-v="0" title="${T('ui_white')}"></button><button class="tb" data-v="1" title="${T('ui_black')}"></button></div></div>`);
  txt(a.querySelector('em'), T(m.gear ? 'ui_gear_on' : st.shirt === 'manual' ? 'ui_own_pick' : m.unfitted ? 'ui_not_fitted' : m.optional ? 'ui_optional' : m.hasShirt ? 'ui_for_top' : 'ui_not_for_top'));
  const seg = a.querySelector('.seg');
  seg.querySelectorAll('button').forEach(b => { b.hidden = b.dataset.v === 'crop' && !m.hasCrop; b.disabled = !!m.gear || !hasShirt(m, b.dataset.v); b.onclick = () => shirtMode(b.dataset.v); });
  choose(seg, st.shirt === 'manual' || m.gear ? '' : shirtShown(m, st), 'shirt');
  const tone = a.querySelector('.tone');
  tone.classList.toggle('is-off', !(['tee', 'bu', 'crop'].includes(shirtShown(m, st)) || (st.shirt === 'auto' && m.hasShirt && !m.optional)));
  tone.querySelectorAll('button').forEach(b => { b.classList.toggle('is-active', Number(b.dataset.v) === st.shirtTex); b.onclick = () => shirtTone(Number(b.dataset.v)); });
  const b = el('div', '', `<div class="h"><b>${T('ui_arms')}</b><em></em></div><div class="seg"><i class="pill"></i><button data-v="auto">${T('ui_arms_auto')}</button><button data-v="manual">${T('ui_arms_own')}</button></div>`);
  txt(b.querySelector('em'), m.unfitted && st.arm === 'auto' ? T('ui_bare_arms') : '');
  const seg2 = b.querySelector('.seg'); seg2.querySelectorAll('button').forEach(x => x.onclick = () => armMode(x.dataset.v));
  choose(seg2, st.arm, 'arm');
  box.append(a, b);
  return box;
}
function srcSeg() {
  const seg = el('div', 'seg', '<i class="pill"></i><button data-v="*"></button><button data-v="r"></button><button data-v="s"></button>');
  txt(seg.children[1], T('ui_all')); txt(seg.children[2], T('ui_rockstar')); txt(seg.children[3], S.labels.custom);
  seg.querySelectorAll('button').forEach(b => b.onclick = () => { S.src = b.dataset.v; render(); });
  choose(seg, S.src, 'src');
  return seg;
}
const groupName = gr => T(gr === 'job' ? 'ui_group_job' : gr === 'civ' ? 'ui_group_civ' : 'ui_group_gloves');
function viewOf(key) {
  const d = S.data[key]; if (!d) return [];
  const q = S.q.trim().toLowerCase(), num = /^\d+$/.test(q) ? Number(q) : null, items = realItems(d);
  const v = []; let last;
  for (const x of d.list) {
    if (x.none) { if (S.src === '*' && !q) v.push(x); continue; }
    if (S.src !== '*' && isRockstar(x.coll) !== (S.src === 'r')) continue;
    if (q && (num === null ? !collName(x.coll).toLowerCase().includes(q) && !x.coll.toLowerCase().includes(q) : numOf(items, x) !== num)) continue;
    const head = d.grouped ? groupName(x.group) : collName(x.coll);
    if (head !== last) { last = head; v.push({ head }); }
    v.push(x);
  }
  return v;
}
const TILEPROTO = new Map();
function tileFor(key, x, items, lazy) {
  const c = catOf(key), d = S.data[key];
  if (x.head) return txt(el('div', 'grp label'), x.head);
  if (x.none) {
    const t = el('button', 'tile none' + (d.sel.li < 0 ? ' is-active' : ''), use('pf-none', 'glyph') + `<span class="n">${T('ui_none')}</span>`);
    t.onclick = () => { S.cur = key; wearNone(key); }; return t;
  }
  let proto = TILEPROTO.get(key); if (!proto) TILEPROTO.set(key, proto = el('button', 'tile', use('pf-' + key, 'glyph') + '<span class="pr num"></span><span class="n num"></span>'));
  const t = proto.cloneNode(true); if (d.sel.coll === x.coll && d.sel.li === x.li) t.classList.add('is-active');
  t.dataset.k = x.coll + ':' + x.li; t.lastChild.textContent = numOf(items, x);
  if (!ST.starter && !ST.gift && !ST.locker) t.querySelector('.pr').textContent = money(priceOf(key, x.coll, x.li, x.tex || 0));
  const put = () => { const img = picImg(c, x.coll, x.li); if (img) { showPic(img, t); t.prepend(img); } };
  if (lazy && !pooled(c, x.coll, x.li)) t._pic = put; else put();
  t.onclick = () => {
    S.cur = key; const s = S.data[key].sel;
    if (!c.keep && s.coll === x.coll && s.li === x.li) wearNone(key); else wear(key, x.coll, x.li, x.tex || 0);
  };
  return t;
}
function vlist(id, view, cols, make, rowH, sticky, selIndex) {
  const wrap = el('div', 'scroll vscroll'); wrap.dataset.keep = id;
  const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16, gap = cols > 1 ? 0.4375 * rem : 0;
  const rows = []; let cur = null, group = '';
  for (const x of view) {
    if (x.head) { group = x.head; if (!(sticky && !rows.length)) rows.push({ head: x, group }); cur = null; continue; }
    if (!cur || cur.items.length === cols) { cur = { items: [], group }; rows.push(cur); }
    cur.items.push(x);
  }
  const stick = sticky ? txt(el('div', 'vpin label'), rows[0] ? rows[0].group : '') : null;
  const body = el('div', 'vbody'); wrap.appendChild(body);
  const m = S.vm[id] || (S.vm[id] = { w: 0, hh: 2.25 * rem });
  let ys = [], total = 0, drawn = new Map(), lastW = -1;
  const lay = w => {
    const ih = rowH(w); ys = new Array(rows.length); total = 0;
    for (let r = 0; r < rows.length; r++) { ys[r] = total; total += (rows[r].head ? m.hh : ih) + (r < rows.length - 1 ? gap : 0); }
    body.style.height = total + 'px'; lastW = w;
  };
  lay(m.w || 20 * rem);
  const rowEl = r => {
    const row = rows[r];
    if (row.head) { const h = make(row.head); h.classList.add('vrow', 'vhead'); return h; }
    const e = el('div', cols > 1 ? 'grid vrow' : 'vrow'); if (cols > 1) e.style.setProperty('--cols', cols);
    for (const x of row.items) e.appendChild(make(x));
    return e;
  };
  const draw = () => {
    if (!wrap.isConnected) return;
    const w = body.clientWidth;
    if (w > 0 && Math.abs(w - m.w) > 0.5) m.w = w;
    if (rows.some(r => r.head) && w > 0 && !m.hhMeasured) {
      const probe = make(rows.find(r => r.head).head); probe.classList.add('vrow', 'vhead'); body.appendChild(probe);
      const h = probe.getBoundingClientRect().height; probe.remove(); if (h > 0) { m.hh = h; m.hhMeasured = true; lastW = -1; }
    }
    if (m.w > 0 && Math.abs(m.w - lastW) > 0.5) {
      lay(m.w); for (const [r, e] of drawn) e.style.transform = `translateY(${ys[r]}px)`;
    }
    if (wrap._want != null) { wrap.scrollTop = wrap._want; wrap._want = null; }
    const top = wrap.scrollTop, lo = top - 400, hi = wrap.scrollTop + wrap.clientHeight + 400;
    let a = 0, b = rows.length - 1;
    while (a < b) { const c = (a + b + 1) >> 1; if (ys[c] <= lo) a = c; else b = c - 1; }
    const want = new Set();
    for (let r = a; r < rows.length && ys[r] < hi; r++) want.add(r);
    for (const [r, e] of drawn) if (!want.has(r)) { e.remove(); drawn.delete(r); }
    for (const r of want) if (!drawn.has(r)) { const e = rowEl(r); e.style.transform = `translateY(${ys[r]}px)`; body.appendChild(e); drawn.set(r, e); }
    if (stick) {
      let r = a; while (r + 1 < rows.length && ys[r + 1] <= wrap.scrollTop) r++;
      const g = rows[r] ? rows[r].group : ''; if (stick.textContent !== g) stick.textContent = g;
    }
  };
  wrap._draw = draw;
  wrap._toSel = () => {
    if (selIndex < 0) return;
    let k = 0; for (let r = 0; r < rows.length; r++) {
      if (rows[r].head) continue; const n = rows[r].items.length;
      if (selIndex < k + n) { wrap.scrollTop = ys[r] - wrap.clientHeight / 2 + rowH(m.w) / 2; return; }
      k += n;
    }
  };
  let queued = false;
  wrap.addEventListener('scroll', () => { if (queued) return; queued = true; requestAnimationFrame(() => { queued = false; draw(); }); }, { passive: true });
  if (!stick) return wrap;
  const box = el('div', 'vbox'); box.append(stick, wrap);
  return box;
}
function grid(key, cols, id) {
  const view = viewOf(key), items = realItems(S.data[key] || { list: [] }), d = S.data[key];
  if (!view.length) { const wrap = el('div', 'scroll'); wrap.dataset.keep = id; const g = el('div', 'grid'); g.appendChild(txt(el('div', 'empty'), T('ui_nothing'))); wrap.append(g); return wrap; }
  const sel = d ? view.filter(x => !x.head).findIndex(x => x.none ? d.sel.li < 0 : x.coll === d.sel.coll && x.li === d.sel.li) : -1;
  const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16, gap = 0.4375 * rem;
  return vlist(id, view, cols, x => tileFor(key, x, items), w => (w - gap * (cols - 1)) / cols, true, sel);
}
function tools() {
  const box = el('div', 'tools');
  {
    const cams = el('div', 'tools', '<i class="pill"></i>');
    for (const [v, ic] of [['face', 'pf-face'], ['torso', 'pf-tops'], ['legs', 'pf-legs'], ['feet', 'pf-shoes'], ['full', 'pf-body']]) {
      const b = el('button', '', use(ic)); b.dataset.v = v; b.title = T('ui_cam_' + v); b.onclick = () => { S.cam = v; post('cam', { preset: v }); choose(cams, v, 'cam'); };
      cams.appendChild(b);
    }
    choose(cams, S.cam || 'full', 'cam');
    box.appendChild(cams);
  }
  {
    box.appendChild(el('span', 'sep'));
    for (const [ic, dd, tip] of [['pf-turn-left', 1, T('ui_turn_left')], ['pf-turn-right', -1, T('ui_turn_right')]]) {
      const b = el('button', '', use(ic)); b.title = tip; b.onmousedown = () => { turnHeld = dd; }; box.appendChild(b);
    }
  }
  if (!ST.starter) {
    box.appendChild(el('span', 'sep'));
    const x = el('button', 'exit', use('pf-close')); x.title = T('ui_exit'); x.dataset.label = T('ui_exit'); x.onclick = leave;
    box.append(x);
  }
  return box;
}
const h2 = t => txt(el('h2'), t);
const curLabel = () => S.cur === 'outfits' ? T('ui_outfits') : S.cur === 'prices' ? T('ui_prices') : (catOf(S.cur) || {}).label || '';

const ST = { basket: [], prices: {}, list: {}, back: false, def: 100, admin: false, starter: false, gift: false, locker: null, required: [], pay: ['cash'], payWith: 'cash', wearNow: true, busy: false, max: 30 };
const PAY_LABEL = { cash: 'ui_cash', bank: 'ui_bank' };
const money = n => '$' + Number(n).toLocaleString(S.lang);
const pieceKey = (cat, coll, li) => `${S.g}|${(coll || '').toLowerCase()}|${catOf(cat).prefix}|${li}`;
const catKey = cat => `cat|${S.g}|${cat}`;
function priceOf(cat, coll, li, tex) {
  const k = pieceKey(cat, coll, li);
  return ST.prices[k + '|' + tex] ?? ST.prices[k] ?? ST.list[k + '|' + tex] ?? ST.list[k] ?? ST.prices[catKey(cat)] ?? ST.def;
}
const inBasket = (it) => ST.basket.findIndex(b => b.cat === it.cat && b.coll === it.coll && b.li === it.li && b.tex === it.tex);
const basketTotal = () => ST.basket.reduce((n, b) => n + priceOf(b.cat, b.coll, b.li, b.tex) * b.qty, 0);
const basketCount = () => ST.basket.reduce((n, b) => n + b.qty, 0);
function currentPiece() {
  const d = S.data[S.cur]; if (!d || d.sel.li < 0) return null;
  const it = { cat: S.cur, coll: d.sel.coll, li: d.sel.li, tex: d.sel.tex || 0, qty: 1 };
  if (S.cur === 'tops') { it.shirt = S.state.shirt === 'manual' ? 'auto' : S.state.shirt; it.shirtTex = S.state.shirtTex; }
  return it;
}
const CLASH = { gloves: 'decals', decals: 'gloves' };
function outfitSet(key) {
  if (!ST.starter || !catOf(key)) return;
  const d = S.data[key], at = ST.basket.findIndex(b => b.cat === key);
  if (at >= 0) ST.basket.splice(at, 1);
  if (!d || d.sel.li < 0) return;
  const was = S.cur; S.cur = key; const it = currentPiece(); S.cur = was;
  if (CLASH[key]) { const c = ST.basket.findIndex(b => b.cat === CLASH[key]); if (c >= 0) ST.basket.splice(c, 1); }
  ST.basket.push(it);
}
const missing = () => ST.required.filter(k => !ST.basket.some(b => b.cat === k)).map(k => (catOf(k) || {}).label || k);
async function finishStarter() {
  if (ST.busy || missing().length) return;
  ST.busy = true; render();
  const r = await post('starter', { pieces: ST.basket });
  ST.busy = false;
  if (r && r.ok) { ST.basket = []; toast(T('ui_ready')); return; }
  const why = { missing: 'ui_starter_missing', done: 'ui_starter_done', busy: 'busy' };
  toast(T(why[r && r.why] || 'ui_not_saved'), true); render();
}
function askStarter() { if (!ST.busy && !missing().length) openModal(true, 'starterModal'); }
function finishButton() {
  const m = missing(), row = el('div', 'srow');
  const back = txt(el('button', 'btn back'), T('ui_back')); back.disabled = ST.busy; back.title = T('ui_back_title');
  back.onclick = () => { if (!ST.busy) post('starterBack', { pieces: ST.basket }); };
  const b = el('button', 'btn btn-primary add');
  txt(b, ST.busy ? T('ui_wait') : m.length ? T('ui_missing', m.join(', ')) : T('ui_wear_outfit'));
  b.disabled = ST.busy || m.length > 0; b.onclick = askStarter;
  if (ST.back) row.append(back);
  row.append(b);
  return row;
}
function addCurrent() {
  if (ST.locker) return;
  if (ST.starter) { askStarter(); return; }
  const it = currentPiece(); if (!it) return;
  if (basketCount() >= ST.max) { toast(T('ui_basket_limit', ST.max), true); return; }
  const at = inBasket(it);
  if (at >= 0) ST.basket[at].qty += 1; else ST.basket.push(it);
  render();
}
async function buy() {
  if (ST.busy || !ST.basket.length) return;
  ST.busy = true; render();
  const r = await post('buy', { basket: ST.basket.flatMap(b => Array(b.qty).fill(b)), pay: ST.payWith, wearNow: ST.wearNow });
  ST.busy = false;
  if (r && r.ok) { ST.basket = []; toast(ST.gift ? T('ui_given') : r.total > 0 ? T('ui_paid', money(r.total)) : T('ui_taken')); post('close', {}); return; }
  const why = { money: 'ui_no_money', full: 'ui_no_space', far: 'ui_far', busy: 'busy', cancelled: 'not_allowed' };
  toast(T(why[r && r.why] || 'ui_not_bought'), true); render();
}
function addButton() {
  const it = currentPiece();
  const b = el('button', 'btn btn-primary btn-wide add');
  txt(b, !it ? T('ui_pick_piece') : ST.gift ? T('ui_add') : T('ui_add_price', money(priceOf(it.cat, it.coll, it.li, it.tex))));
  b.disabled = !it || ST.busy; b.onclick = addCurrent;
  return b;
}
function qtyStep(i, dd) {
  const b = ST.basket[i];
  if (dd > 0 && basketCount() >= ST.max) { toast(T('ui_basket_limit', ST.max), true); return; }
  b.qty = Math.max(1, b.qty + dd); render();
}
function cartRow(b, i) {
  const c = catOf(b.cat);
  const r = el('div', 'bitem', '<span class="th"></span><span class="bt"><b></b><span></span></span><b class="num pr"></b>');
  const th = r.querySelector('.th');
  th.innerHTML = use('pf-' + b.cat, 'glyph');
  const img = picImg(c, b.coll, b.li); if (img) { th.appendChild(img); showPic(img, th); }
  txt(r.querySelector('.bt b'), c.label); txt(r.querySelector('.bt span'), T('piece_desc', collName(b.coll), b.li, b.tex + 1));
  if (!ST.starter) {
    const q = el('div', 'qty', `<button>${use('pf-minus')}</button><b class="num"></b><button>${use('pf-plus')}</button>`);
    txt(q.children[1], String(b.qty));
    q.children[0].disabled = ST.busy || b.qty < 2; q.children[2].disabled = ST.busy;
    q.children[0].onclick = () => qtyStep(i, -1); q.children[2].onclick = () => qtyStep(i, 1);
    r.insertBefore(q, r.querySelector('.pr'));
    if (!ST.gift) txt(r.querySelector('.pr'), money(priceOf(b.cat, b.coll, b.li, b.tex) * b.qty));
  }
  const x = el('button', 'icon-btn', use('pf-close')); x.disabled = ST.busy;
  x.onclick = () => { if (ST.starter) wearNone(b.cat); else { ST.basket.splice(i, 1); render(); } };
  r.appendChild(x);
  return r;
}
function cartPart() {
  if (ST.locker || (!ST.starter && !ST.basket.length)) return null;
  const box = el('div', 'cart');
  box.appendChild(txt(el('h2'), T(ST.starter ? 'ui_outfit' : 'ui_basket')));
  if (ST.starter) box.appendChild(txt(el('div', 'note'), T('ui_starter_note')));
  const list = el('div', 'blist scroll'); list.dataset.keep = 'basket';
  ST.basket.forEach((b, i) => list.appendChild(cartRow(b, i)));
  if (ST.basket.length) box.appendChild(list);
  const foot = el('div', 'bfoot');
  if (ST.starter) { foot.appendChild(finishButton()); box.appendChild(foot); return box; }
  const wear = el('label', 'check', `<input type="checkbox"><i></i><span>${T('ui_wear_now')}</span>`);
  const cb = wear.querySelector('input'); cb.checked = ST.wearNow; cb.onchange = () => { ST.wearNow = cb.checked; };
  foot.appendChild(wear);
  if (!ST.gift && ST.pay.length > 1) {
    const seg = el('div', 'seg', '<i class="pill"></i>');
    for (const v of ST.pay) { const b = el('button'); b.dataset.v = v; txt(b, PAY_LABEL[v] ? T(PAY_LABEL[v]) : v); b.onclick = () => { ST.payWith = v; render(); }; seg.appendChild(b); }
    choose(seg, ST.payWith, 'pay'); foot.appendChild(seg);
  }
  const go = el('button', 'btn btn-primary btn-wide');
  txt(go, ST.busy ? T('ui_wait') : ST.gift ? T('ui_give') : T('ui_pay', money(basketTotal())));
  go.disabled = ST.busy; go.onclick = buy;
  foot.appendChild(go);
  box.appendChild(foot);
  return box;
}
async function setPrices(keys, price) {
  const r = await post('setPrices', { keys, price });
  if (!r || !r.ok) { toast(T('ui_not_saved'), true); return; }
  for (const k of keys) { if (price == null) delete ST.prices[k]; else ST.prices[k] = price; }
  toast(price == null ? T('ui_price_removed') : T('ui_price_set', money(price))); render();
}
function priceRow(label, keys, shown) {
  const r = el('div', 'prow', `<span class="pl"><b></b><em class="num"></em></span><label class="field"><input class="num" inputmode="numeric" spellcheck="false" autocomplete="off"></label><button class="btn btn-sm">${T('ui_save')}</button><button class="btn btn-sm">${T('ui_reset')}</button>`);
  txt(r.querySelector('b'), label); txt(r.querySelector('em'), shown);
  const inp = r.querySelector('input'); inp.placeholder = '$';
  inp.onkeydown = e => { e.stopPropagation(); if (e.key === 'Enter') r.children[2].click(); };
  r.children[2].onclick = () => { const v = parseInt(inp.value, 10); if (!(v >= 0)) { inp.focus(); return; } setPrices(keys, v); };
  r.children[3].onclick = () => setPrices(keys, null);
  return r;
}
function pricesPart() {
  const box = el('div', 'prices');
  const cat = S.lastCat, c = catOf(cat), d = S.data[cat];
  box.appendChild(txt(el('div', 'note'), T('ui_price_note', c.label, money(ST.def))));
  box.appendChild(priceRow(T('ui_category'), [catKey(cat)], money(ST.prices[catKey(cat)] ?? ST.def)));
  if (d && d.sel.li >= 0) {
    const k = pieceKey(cat, d.sel.coll, d.sel.li);
    box.appendChild(priceRow(T('ui_piece', `${collName(d.sel.coll)} ${d.sel.li}`), [k], money(ST.prices[k] ?? ST.list[k] ?? ST.prices[catKey(cat)] ?? ST.def)));
    box.appendChild(priceRow(T('ui_this_colour', (d.sel.tex || 0) + 1), [k + '|' + (d.sel.tex || 0)], money(priceOf(cat, d.sel.coll, d.sel.li, d.sel.tex || 0))));
  }
  const shown = viewOf(cat).filter(x => !x.head && !x.none);
  box.appendChild(priceRow(T('ui_listed', shown.length), shown.map(x => pieceKey(cat, x.coll, x.li)), S.src === '*' ? T('ui_all') : S.src === 'r' ? T('ui_rockstar') : S.labels.custom));
  return box;
}

function ask(title, text, yes, input) {
  return new Promise(done => {
    const f = $('askField'), i = $('askInput');
    $('askTitle').textContent = title; $('askText').textContent = text || ''; $('askText').hidden = !text;
    $('askYes').textContent = yes; f.hidden = input == null; if (input != null) i.value = input;
    const end = v => { $('askYes').onclick = $('askNo').onclick = null; i.onkeydown = null; openModal(false, 'askModal'); done(v); };
    $('askYes').onclick = () => end(input == null ? true : i.value.trim() || null);
    $('askNo').onclick = () => end(null);
    i.onkeydown = e => { e.stopPropagation(); if (e.key === 'Enter') $('askYes').click(); else if (e.key === 'Escape') $('askNo').click(); };
    openModal(true, 'askModal');
    if (input != null) setTimeout(() => { i.focus(); i.select(); }, 60);
  });
}
async function lockerAct(data, okText) {
  if (ST.busy) return null;
  ST.busy = true; render();
  const r = await post('locker', data);
  ST.busy = false;
  if (r && r.locker) ST.locker = r.locker;
  if (r && r.ok) { if (okText) toast(okText); } else toast((r && r.message) || T('ui_try_again'), true);
  if (data.act === 'wear' || data.act === 'preset' || data.act === 'civil') await Promise.all(S.cats.map(loadCat));
  render();
  return r;
}
async function lockerSave() {
  const L = ST.locker, name = await ask(T('ui_save_worn'), '', T('ui_save'), '');
  if (!name) return;
  const same = L.outfits.find(o => o.name.toLowerCase() === name.toLowerCase());
  if (same && !(await ask(T('ui_overwrite'), T('ui_overwrite_text', same.name), T('ui_replace')))) return;
  if (!same && L.outfits.length >= L.max) { toast(T('ui_limit', L.max), true); return; }
  await lockerAct({ act: 'save', name, overwrite: !!same }, T(same ? 'ui_updated' : 'ui_saved'));
}
async function lockerRename(o) {
  const name = await ask(T('ui_rename'), '', T('ui_save'), o.name);
  if (name && name !== o.name) await lockerAct({ act: 'rename', id: o.id, name }, T('ui_renamed'));
}
async function lockerDelete(o) {
  if (await ask(T('ui_delete_title'), T('ui_delete_text', o.name), T('ui_delete'))) await lockerAct({ act: 'delete', id: o.id }, T('ui_deleted'));
}
function lockerRow(name, onWear, other) {
  const r = el('div', 'bitem lrow', `<span class="th">${use('pf-hanger', 'glyph')}</span><span class="bt"><b></b></span>`);
  txt(r.querySelector('.bt b'), name);
  const w = txt(el('button', 'btn btn-sm'), T('ui_wear')); w.disabled = ST.busy || !!other; w.onclick = onWear;
  if (other) w.title = T('ui_other_model');
  r.appendChild(w);
  return r;
}
function lockerPart() {
  const L = ST.locker, box = el('div', 'basket locker');
  const save = txt(el('button', 'btn btn-primary btn-wide'), T('ui_save_worn_count', L.outfits.length, L.max));
  save.disabled = ST.busy; save.onclick = lockerSave;
  box.appendChild(save);
  const list = el('div', 'blist scroll'); list.dataset.keep = 'locker';
  if (!L.outfits.length) list.appendChild(txt(el('div', 'empty'), T('ui_no_outfits')));
  for (const o of L.outfits) {
    const r = lockerRow(o.name, () => lockerAct({ act: 'wear', id: o.id }), o.other);
    const ren = el('button', 'icon-btn', use('pf-edit')); ren.title = T('ui_rename'); ren.disabled = ST.busy; ren.onclick = () => lockerRename(o);
    const del = el('button', 'icon-btn', use('pf-close')); del.title = T('ui_delete'); del.disabled = ST.busy; del.onclick = () => lockerDelete(o);
    r.append(ren, del); list.appendChild(r);
  }
  if (L.presets && L.presets.length) {
    list.appendChild(txt(el('div', 'grp'), T('ui_presets')));
    L.presets.forEach((p, i) => list.appendChild(lockerRow(p.name, () => lockerAct({ act: 'preset', index: i + 1 }), p.other)));
  }
  box.appendChild(list);
  const foot = el('div', 'bfoot');
  const civ = txt(el('button', 'btn btn-wide'), T('ui_civil')); civ.disabled = ST.busy; civ.onclick = () => lockerAct({ act: 'civil' });
  foot.appendChild(civ); box.appendChild(foot);
  return box;
}

function storeLayout(stage) {
  stage.appendChild(el('div', 'shade'));
  const p = el('div', 'L4');
  const rail = el('nav', 'rail', '<i class="pill"></i>');
  const extra = ST.locker ? [{ key: 'outfits', label: T('ui_outfits'), icon: 'pf-hanger' }] : [];
  if (ST.admin && !ST.locker) extra.push({ key: 'prices', label: T('ui_prices'), icon: 'pf-tag' });
  for (const c of [...S.cats.map(c => ({ key: c.key, label: c.label, icon: 'pf-' + c.key })), ...extra]) {
    const b = el('button', 'rb', use(c.icon)); b.dataset.v = c.key; b.title = c.label; b.onclick = () => pick(c.key);
    rail.appendChild(b);
  }
  choose(rail, S.cur, 'rail4');
  const main = el('div', 'main'); main.appendChild(h2(curLabel()));
  if (S.cur === 'outfits') main.appendChild(lockerPart());
  else if (S.cur === 'prices') main.appendChild(pricesPart());
  else {
    main.appendChild(steppers()); const sh = shirtPart(); if (sh) main.appendChild(sh);
    if (!ST.locker && !ST.starter) main.appendChild(addButton());
    main.appendChild(srcSeg()); main.appendChild(grid(S.cur, 4, 'grid4-' + S.cur));
  }
  p.append(rail, main); stage.appendChild(p);
  const side = el('div', 'side');
  side.appendChild(tools()); stage.appendChild(side);
  const cart = cartPart(); if (cart) stage.appendChild(cart);
}

function render() {
  if (!S.open) return;
  const stage = $('stage');
  stage.querySelectorAll('[data-keep]').forEach(e => { S.scroll[e.dataset.keep] = e.scrollTop; });
  const focusSearch = S.keepFocus; S.keepFocus = false;
  PICPOOL.clear();
  stage.querySelectorAll('img').forEach(i => { const k = i.getAttribute('src'); if (!PICPOOL.has(k)) PICPOOL.set(k, []); PICPOOL.get(k).push(i); });
  stage.innerHTML = '';
  storeLayout(stage);
  stage.querySelectorAll('[data-keep]').forEach(e => {
    const v = S.scroll[e.dataset.keep] != null && !(S.scrollToSel && e.dataset.keep !== 'col') ? S.scroll[e.dataset.keep] : null;
    if (e._draw) { e._want = v; e._draw(); if (S.scrollToSel && e._toSel) { e._toSel(); e._draw(); } }
    else if (v != null) e.scrollTop = v;
  });
  flushPills();
  if (focusSearch) { const i = stage.querySelector('.field input'); if (i) { i.focus(); i.setSelectionRange(i.value.length, i.value.length); } }
  requestAnimationFrame(() => { S.scrollToSel = false; });
  stage.classList.add('still');
  S.justOpened = null;
}

let turnHeld = 0, drag = null, camQ = null;
document.addEventListener('mouseup', () => { turnHeld = 0; drag = null; });
const onEmpty = t => t === document.body || t === document.documentElement || t.id === 'wd' || t.id === 'stage';
function camSend() { if (camQ) { post('cam', camQ); camQ = null; } }
document.addEventListener('mousedown', e => { if (e.button === 0 && onEmpty(e.target)) drag = { x: e.clientX, y: e.clientY }; });
document.addEventListener('mousemove', e => {
  if (!drag) return;
  const dx = e.clientX - drag.x, dy = e.clientY - drag.y; drag = { x: e.clientX, y: e.clientY };
  camQ = { dx: (camQ?.dx || 0) + dx, dy: (camQ?.dy || 0) + dy }; requestAnimationFrame(camSend);
});
document.addEventListener('wheel', e => { if (onEmpty(e.target)) post('cam', { zoom: e.deltaY > 0 ? 0.15 : -0.15 }); }, { passive: true });
const held = new Set();
document.addEventListener('keydown', e => {
  if (!S.open) return;
  if (e.key === 'Escape') { if (e.target.tagName === 'INPUT') { e.target.blur(); return; } if (!$('leaveModal').hidden) { openModal(false); return; } if (!$('starterModal').hidden) { openModal(false, 'starterModal'); return; } if (!$('askModal').hidden) { $('askNo').click(); return; } leave(); return; }
  if (e.target.tagName === 'INPUT') return;
  if (!catOf(S.cur)) return;
  if (e.key === 'Enter') { e.preventDefault(); addCurrent(); return; }
  if (e.key === 'ArrowRight') { e.preventDefault(); step(S.cur, 1); }
  else if (e.key === 'ArrowLeft') { e.preventDefault(); step(S.cur, -1); }
  else if (e.key === 'ArrowUp' || e.key === 'PageUp') { e.preventDefault(); texStep(S.cur, 1); }
  else if (e.key === 'ArrowDown' || e.key === 'PageDown') { e.preventDefault(); texStep(S.cur, -1); }
  else if ('aAdD'.includes(e.key) && e.key.length === 1) held.add(e.key.toLowerCase());
});
document.addEventListener('keyup', e => held.delete(e.key.toLowerCase()));
setInterval(() => {
  if (!S.open) return;
  const t = (held.has('a') ? 4 : 0) - (held.has('d') ? 4 : 0) + turnHeld * 4;
  if (t) post('cam', { turn: t });
}, 33);

async function loadPics() {
  if (S.pics !== null) return;
  try { const list = await fetch('pics/index.json').then(r => r.json()); S.pics = new Map(list.map(f => [f.toLowerCase(), f])); }
  catch { S.pics = new Map(); }
}
function shop(on, data) {
  const f = $('shop');
  f.classList.toggle('is-on', on);
  f.contentWindow.postMessage({ pfxStore: on ? 'open' : 'close', data }, '*');
  if (on) f.contentWindow.focus();
}
function creator(on, data) {
  const f = $('creator');
  f.classList.toggle('is-on', on);
  f.contentWindow.postMessage({ pfxCreator: on ? 'open' : 'close', data }, '*');
  if (on) f.contentWindow.focus();
}
window.addEventListener('message', async e => {
  if (e.source !== parent) return;
  const d = e.data || {};
  if (d.action === 'creator') creator(true, d);
  else if (d.action === 'creatorClose') creator(false);
  else if (d.action === 'open' && d.shop) shop(true, d);
  else if (d.action === 'open') {
    S.g = d.gender || 'm'; S.cats = d.cats || []; S.state = d.state || S.state; S.picsOn = !!d.pictures; S.data = {};
    S.cur = S.cats[0] ? S.cats[0].key : 'tops'; S.lastCat = S.cur; S.cam = 'full'; S.pillPos = {}; S.q = ''; S.src = '*';
    S.texts = d.texts || {}; S.labels = d.labels || S.labels; S.lang = d.lang || 'en'; TILEPROTO.clear();
    document.documentElement.lang = S.lang;
    document.querySelectorAll('[data-t]').forEach(e => { e.textContent = T(e.dataset.t); });
    const st = d.store || {};
    Object.assign(ST, { basket: [], prices: st.prices || {}, list: st.list || {}, back: !!st.back, def: st.default ?? 100, admin: !!st.admin, starter: !!st.starter, gift: !!st.gift, locker: st.locker || null, required: st.required || [], pay: st.pay && st.pay.length ? st.pay : ['cash'], max: st.max || 30, busy: false });
    ST.payWith = ST.pay[0];
    if (ST.starter && Array.isArray(st.keep)) ST.basket = st.keep;
    if (ST.locker) { S.cur = 'outfits'; S.lastCat = S.cats[0] ? S.cats[0].key : 'tops'; }
    if (S.picsOn) await loadPics();
    await Promise.all(S.cats.map(loadCat));
    take(await post('match', {}));
    S.open = true; $('wd').classList.add('is-open'); $('stage').classList.remove('still');
    render();
  } else if (d.action === 'close') {
    if ($('shop').classList.contains('is-on')) shop(false);
    S.open = false; held.clear(); $('wd').classList.remove('is-open'); $('stage').innerHTML = '';
  }
});
post('ready', {});
