const W = { open: false, view: null, menu: null, slots: [], worn: {}, list: [], pieces: new Map(), order: new Map(), at: {}, metre: 0.3, queue: [], running: false };
const WGAP = 230;
const CLASHES = { gloves: 'decal', decal: 'gloves' };
const ZONES = ['head', 'body', 'hands', 'legs', 'feet'];
const HITS = { head: [0.34, 0.36, 0], body: [0.62, 0.56, 0], hands: [0.95, 0.24, 0], legs: [0.5, 0.66, 0], feet: [0.56, 0.24, 0] };
const SIDES = { head: ['r', 0.3], body: ['l', 0.5], hands: ['r', 0.48], legs: ['l', 0.4], feet: ['r', 0.4] };

const wSlotsOf = zone => W.slots.filter(s => s.zone === zone);
const wPiecesOf = key => [...W.pieces.values()].filter(p => p.key === key).sort((a, b) => !!a.other - !!b.other || W.order.get(a.id) - W.order.get(b.id));
const wZones = () => ZONES.filter(z => wSlotsOf(z).length).map(z => [z, T('zone_' + z)]);

function wGlide(box) {
  const g = el('div', 'glide');
  box.prepend(g);
  let shown = false;
  return on => {
    if (!on) { shown = false; g.style.opacity = 0; return; }
    const still = !shown;
    if (still) g.classList.add('still');
    g.style.width = on.offsetWidth + 'px';
    g.style.height = on.offsetHeight + 'px';
    g.style.transform = `translate(${on.offsetLeft}px, ${on.offsetTop}px)`;
    if (still) { void g.offsetWidth; g.classList.remove('still'); }
    g.style.opacity = 1;
    shown = true;
  };
}

function wPills(items, value, pick) {
  const box = el('div', 'wpills'), to = wGlide(box), b = {};
  for (const [v, label] of items) {
    b[v] = txt(el('button'), label);
    b[v].onclick = () => pick(v);
    box.appendChild(b[v]);
  }
  const set = v => {
    value = v;
    for (const k in b) b[k].classList.toggle('is-on', k === v);
    if (box.offsetWidth) to(b[v]);
  };
  return { box, set, fix: () => set(value), only: keys => { for (const k in b) b[k].hidden = !keys.includes(k); box.hidden = keys.length < 2; } };
}

function wPic(src, icon) {
  const p = el('span', 'wp', use('pf-' + icon));
  if (!src) return p;
  const img = new Image();
  img.alt = '';
  img.decoding = 'sync';
  img.draggable = false;
  img.onload = () => p.classList.add('has-pic');
  img.src = src;
  p.appendChild(img);
  return p;
}

function wGrid(slot) {
  const box = el('div', 'wgrid'), to = wGlide(box), made = new Map();
  function tile(p) {
    const b = el('button', 'wtile');
    b.append(wPic(p.img, slot.icon), txt(el('span', 'wn'), p.label || ''));
    b.onclick = () => wTap(p.id);
    b.onmouseenter = () => p.desc && wSay(p.desc, true);
    b.onmouseleave = () => wSay();
    return b;
  }
  return {
    box,
    sync() {
      const list = wPiecesOf(slot.key), keep = new Set(list.map(p => p.id));
      for (const [id, b] of made) if (!keep.has(id)) { b.remove(); made.delete(id); }
      let on = null, before = box.firstChild;
      for (const p of list) {
        let b = made.get(p.id);
        if (!b) { b = tile(p); made.set(p.id, b); }
        if (before.nextSibling !== b) before.after(b);
        before = b;
        b.classList.toggle('is-on', p.on);
        b.classList.toggle('is-other', !!p.other);
        if (p.on) on = b;
      }
      if (box.offsetWidth) to(on);
      return list.length;
    },
  };
}

function wAllOff(cls) {
  const b = el('button', cls, use('pf-hanger'));
  b.appendChild(txt(el('span'), T('screen_all_off')));
  b.onclick = wStripAll;
  return { b, sync: () => { b.disabled = !Object.keys(W.worn).length; } };
}

function wHair(cls) {
  const b = el('button', cls, use('pf-hide-hair'));
  b.appendChild(txt(el('span'), T('screen_hide_hair')));
  const sync = () => { b.classList.toggle('is-on', W.hair); b.setAttribute('aria-pressed', String(W.hair)); };
  b.onclick = async () => {
    W.hair = !W.hair;
    sync();
    const r = await post('hairHide', { on: W.hair });
    if (r && typeof r.on === 'boolean' && r.on !== W.hair) { W.hair = r.on; sync(); }
  };
  return { b, sync };
}

function wFitsBtn(cls) {
  const b = el('button', cls, use('pf-folder'));
  b.appendChild(txt(el('span'), T('screen_outfits')));
  b.onclick = () => wFits(true);
  return b;
}

function wFitsCall(data) {
  return post('screenOutfits', data).then(r => {
    if (r && r.wardrobe) { wSet(r.wardrobe); W.known = Array.isArray(r.wardrobe.list) ? r.wardrobe.list : W.known; W.menu.sync(); }
    if (r && r.outfits) { W.fits = r.outfits; wFitsDraw(); }
    if (r && r.why) wSay(T(r.why, r.extra));
    return r || {};
  });
}

function wFitsDraw() {
  const box = $('wFitsList');
  if (!box) return;
  const rows = (W.fits || []).map(o => {
    const r = el('div', 'wfrow' + (o.other ? ' is-other' : ''));
    r.appendChild(txt(el('b'), o.name));
    const wear = el('button', 'wfbtn', use('pf-hanger'));
    wear.setAttribute('aria-label', T('screen_outfit_wear'));
    wear.disabled = !!o.other;
    wear.onclick = async () => {
      const res = await wFitsCall({ act: 'wear', id: o.id });
      if (res.missing && res.missing.length) wSay(T('screen_outfit_missing', res.missing.map(k => (W.slots.find(s => s.key === k) || {}).label || k).join(', ')), true);
    };
    const share = el('button', 'wfbtn', use('pf-copy'));
    share.setAttribute('aria-label', T('screen_outfit_code'));
    share.onclick = async () => {
      const res = await wFitsCall({ act: 'code', id: o.id });
      if (res.code) { navigator.clipboard && navigator.clipboard.writeText(res.code).catch(() => {}); wSay(T('screen_outfit_code_is', res.code), true); }
    };
    const del = el('button', 'wfbtn bad', use('pf-delete'));
    del.setAttribute('aria-label', T('screen_outfit_delete'));
    del.onclick = () => {
      if (!del.classList.contains('is-sure')) { del.classList.add('is-sure'); wSay(T('screen_outfit_sure')); setTimeout(() => del.classList.remove('is-sure'), 3000); return; }
      W.fits = W.fits.filter(x => x.id !== o.id);
      wFitsDraw();
      wFitsCall({ act: 'delete', id: o.id });
    };
    r.append(wear, share, del);
    return r;
  });
  box.replaceChildren(...rows);
  if (!rows.length) box.appendChild(txt(el('p', 'wfempty'), T('screen_outfits_none')));
}

function wFitsField(hint, label, act) {
  const row = el('form', 'wfform'), input = el('input');
  input.placeholder = hint;
  input.maxLength = 30;
  const go = txt(el('button', 'wfgo'), label);
  row.append(input, go);
  let again = false;
  row.onsubmit = async e => {
    e.preventDefault();
    const v = input.value.trim();
    if (!v) return;
    const res = await act(v, again);
    again = res.why === 'room_exists';
    if (res.ok !== false && !res.why) input.value = '';
  };
  return row;
}

function wFits(on) {
  let p = $('wFits');
  if (!on) { if (p) p.classList.remove('is-open'); return; }
  if (!p) {
    p = el('div', 'wfits');
    p.id = 'wFits';
    const head = el('div', 'wfhead');
    const x = el('button', 'wfbtn', use('pf-close'));
    x.setAttribute('aria-label', T('screen_close'));
    x.onclick = () => wFits(false);
    head.append(txt(el('h3'), T('screen_outfits')), x);
    const list = el('div', 'wflist');
    list.id = 'wFitsList';
    p.append(head,
      wFitsField(T('screen_outfit_name'), T('screen_outfit_save'), (name, again) => wFitsCall({ act: 'save', name, overwrite: again })),
      list,
      wFitsField(T('screen_outfit_code_hint'), T('screen_outfit_add'), code => wFitsCall({ act: 'import', code })));
    $('ws').appendChild(p);
  }
  p.classList.add('is-open');
  wFitsDraw();
  wFitsCall({ act: 'list' });
}

function wPlace(e, zone, dx) {
  const p = W.at[zone];
  e.hidden = !p;
  if (p) e.style.setProperty('--x', `calc(${p[0] * 100}vw + ${(dx || 0) * W.metre * 100}vh)`);
  if (p) e.style.setProperty('--y', p[1] * 100 + 'vh');
}

function wBody(click, hover) {
  const box = el('div', 'whits'), hit = {};
  for (const [z] of wZones()) {
    const b = hit[z] = el('div', 'whit');
    b.dataset.z = z;
    b.onclick = () => { if (!W.dragged) click(z); };
    b.onmouseenter = () => hover && hover(z);
    b.onmouseleave = () => hover && hover(null);
    box.appendChild(b);
  }
  return { box, place() {
    for (const z in hit) {
      wPlace(hit[z], z);
      hit[z].style.width = HITS[z][0] * W.metre * 100 + 'vh';
      hit[z].style.height = HITS[z][1] * W.metre * 100 + 'vh';
    }
  } };
}

function wMirror() {
  const root = el('div', 'wmirror'), glass = el('div', 'wglass'), head = el('div', 'whead'), pages = el('div', 'wpages'), page = {}, parts = {}, empty = {};
  const zones = wZones(), off = wAllOff('woff'), hair = wHair('woff'), acts = el('div', 'wacts');
  let zone = zones.some(z => z[0] === 'body') ? 'body' : zones[0][0];
  const pills = wPills(zones, zone, open), body = wBody(open);
  acts.append(wFitsBtn('woff'), hair.b, off.b);
  head.append(txt(el('h2'), T('screen_title')), acts);
  for (const [z] of zones) {
    page[z] = el('div', 'wpage');
    parts[z] = wSlotsOf(z).map(s => {
      const title = txt(el('div', 'wsub'), s.label), g = wGrid(s);
      page[z].append(title, g.box);
      return { title, g };
    });
    empty[z] = txt(el('div', 'wempty'), T('ui_nothing'));
    page[z].appendChild(empty[z]);
    pages.appendChild(page[z]);
  }
  glass.append(head, pills.box, pages);
  root.append(body.box, glass);
  function open(z) {
    zone = z;
    pills.set(z);
    for (const k in page) page[k].classList.toggle('is-on', k === z);
    sync();
  }
  function sync() {
    off.sync();
    for (const z in parts) {
      const n = parts[z].map(x => x.g.sync()), used = n.filter(Boolean).length;
      parts[z].forEach((x, i) => { x.title.hidden = !n[i] || used < 2; x.g.box.hidden = !n[i]; });
      empty[z].hidden = used > 0;
    }
  }
  return { root, sync, place: body.place, fix() { pills.fix(); open(zone); } };
}

function wTags() {
  const root = el('div', 'wtags'), tags = {}, off = wAllOff('wface wall'), hair = wHair('wface wall');
  let open = null;
  const body = wBody(set, z => { for (const k in tags) tags[k].box.classList.toggle('is-hint', k === z); });
  root.appendChild(body.box);
  for (const [z] of wZones()) {
    const [side] = SIDES[z], box = el('div', 'wtag ' + side), face = el('button', 'wface'), board = el('div', 'wboard ' + (z === 'head' || z === 'body' ? 'up' : z === 'hands' ? 'mid' : 'low'));
    const slots = wSlotsOf(z), page = {}, grid = {}, cells = [], pages = el('div', 'wpages'), empty = txt(el('div', 'wempty'), T('ui_nothing'));
    let slot = slots[0].key;
    for (const s of slots) {
      const i = el('i', '', use('pf-' + s.icon)), pics = new Map();
      face.appendChild(i);
      cells.push(() => {
        const on = W.worn[s.key], list = wPiecesOf(s.key);
        i.hidden = !list.length && (s !== slots[0] || slots.some(x => wPiecesOf(x.key).length));
        i.classList.toggle('is-worn', !!on);
        if (on && !pics.has(on.id)) { const p = wPic(on.img, s.icon); pics.set(on.id, p); i.appendChild(p); }
        for (const [id, p] of pics) {
          if (!W.pieces.has(id)) { p.remove(); pics.delete(id); } else p.classList.toggle('is-on', !!on && on.id === id);
        }
      });
      grid[s.key] = wGrid(s);
      page[s.key] = el('div', 'wpage');
      page[s.key].appendChild(grid[s.key].box);
      pages.appendChild(page[s.key]);
    }
    const pills = wPills(slots.map(s => [s.key, s.label]), slot, turn);
    board.append(pills.box, pages, empty);
    face.onclick = () => set(z);
    box.append(el('div', 'wline'), face, board);
    root.appendChild(box);
    function turn(key) {
      slot = key;
      pills.set(key);
      for (const k in page) page[k].classList.toggle('is-on', k === key);
      grid[key].sync();
    }
    tags[z] = { box, board, fix: () => turn(slot), sync() {
      cells.forEach(f => f());
      const used = slots.filter(s => grid[s.key].sync()).map(s => s.key);
      pills.only(used);
      empty.hidden = used.length > 0;
      if (used.length && !used.includes(slot)) slot = used[0];
      turn(slot);
    } };
  }
  const last = el('div', 'wtag l');
  const stack = el('div', 'wstack');
  stack.append(wFitsBtn('wface wall'), hair.b, off.b);
  last.append(el('div', 'wline'), stack);
  root.appendChild(last);
  function fit() {
    if (!open) return;
    const b = tags[open].board, gap = 12;
    b.classList.add('still');
    b.classList.remove('under');
    b.style.setProperty('--sx', '0px');
    b.style.setProperty('--sy', '0px');
    b.style.setProperty('--room', '100rem');
    let r = b.getBoundingClientRect();
    if (r.left < gap || r.right > innerWidth - gap) {
      b.classList.add('under');
      r = b.getBoundingClientRect();
    }
    const page = b.querySelector('.wpage.is-on'), rest = r.height - page.offsetHeight, under = b.classList.contains('under'), low = b.classList.contains('low');
    const room = !under ? innerHeight - gap * 2 : low ? r.bottom - gap : innerHeight - gap - r.top;
    b.style.setProperty('--room', Math.max(0, room - rest) + 'px');
    r = b.getBoundingClientRect();
    const sx = r.left < gap ? gap - r.left : r.right > innerWidth - gap ? innerWidth - gap - r.right : 0;
    const sy = r.top < gap ? gap - r.top : r.bottom > innerHeight - gap ? innerHeight - gap - r.bottom : 0;
    b.style.setProperty('--sx', sx + 'px');
    b.style.setProperty('--sy', sy + 'px');
    void b.offsetWidth;
    b.classList.remove('still');
  }
  function set(z) {
    open = open === z ? null : z;
    for (const k in tags) tags[k].box.classList.toggle('is-open', k === open);
    if (open) { tags[open].fix(); fit(); }
  }
  return {
    root,
    sync() { off.sync(); hair.sync(); for (const z in tags) tags[z].sync(); },
    place() {
      body.place();
      for (const z in tags) wPlace(tags[z].box, z, SIDES[z][0] === 'r' ? SIDES[z][1] : -SIDES[z][1]);
      wPlace(last, 'feet', -0.4);
      root.style.setProperty('--line', 0.2 * W.metre * 100 + 'vh');
      fit();
    },
    fix() { for (const z in tags) tags[z].fix(); fit(); },
    shut() { if (!open) return false; set(open); return true; },
  };
}

function wBuild() {
  const box = $('ws');
  W.menu = W.view === 'tags' ? wTags() : wMirror();
  const close = el('button', 'wclose', use('pf-close'));
  close.setAttribute('aria-label', T('screen_close'));
  close.onclick = () => post('screenClose', {});
  const say = el('div', 'wsay');
  say.id = 'wSay';
  box.replaceChildren(W.menu.root, close, say);
}

function wSay(text, stay) {
  const s = $('wSay');
  if (!s) return;
  clearTimeout(wSay.h);
  s.classList.toggle('is-on', !!text);
  if (!text) return;
  txt(s, text);
  if (!stay) wSay.h = setTimeout(() => s.classList.remove('is-on'), 1800);
}

function wSet(data) {
  if (!data) return;
  W.worn = data.worn && !Array.isArray(data.worn) ? data.worn : {};
  W.list = Array.isArray(data.list) ? data.list : [];
  wIndex();
}

function wIndex() {
  W.pieces = new Map();
  for (const key in W.worn) W.pieces.set(W.worn[key].id, { ...W.worn[key], key, on: true });
  for (const x of W.list) W.pieces.set(x.id, { ...x, on: false });
  for (const id of [...W.pieces.keys()].sort((a, b) => a - b)) if (!W.order.has(id)) W.order.set(id, W.order.size);
}

function wSend(name, data) {
  W.queue.push([name, data]);
  if (!W.running) wRun();
}

async function wRun() {
  W.running = true;
  while (W.queue.length) {
    const [name, data] = W.queue.shift(), started = performance.now();
    let body = data;
    if (name === 'screenWear') {
      const found = (W.known || []).find(x => x.id === data.id);
      body = found ? { slot: found.slot } : null;
    }
    const r = body ? await post(name, body) : null;
    if (r && r.data) W.known = Array.isArray(r.data.list) ? r.data.list : [];
    if (!W.queue.length && W.open) { if (r && r.data) wSet(r.data); W.menu.sync(); }
    const rest = WGAP - (performance.now() - started);
    if (rest > 0) await new Promise(done => setTimeout(done, rest));
  }
  W.running = false;
}

function wOff(key) {
  const on = W.worn[key];
  if (!on) return;
  delete W.worn[key];
  W.list.push({ id: on.id, key, label: on.label, desc: on.desc, img: on.img });
}

function wTap(id) {
  const p = W.pieces.get(id);
  if (!p) return;
  if (p.other) return wSay(T('wear_other_model'));
  wOff(p.key);
  if (p.on) {
    wSend('screenTakeOff', { key: p.key });
  } else {
    if (CLASHES[p.key]) wOff(CLASHES[p.key]);
    W.list = W.list.filter(x => x.id !== id);
    W.worn[p.key] = { id, label: p.label, desc: p.desc, img: p.img };
    wSend('screenWear', { id });
  }
  wIndex();
  W.menu.sync();
}

function wStripAll() {
  Object.keys(W.worn).forEach(wOff);
  wIndex();
  W.menu.sync();
  wSend('screenStrip', {});
}

function wShow(on) {
  W.open = on;
  W.queue = [];
  $('ws').classList.toggle('is-open', on);
}

let wDrag = null;
const wEmpty = e => W.open && e.target.closest && !e.target.closest('.wglass, .wface, .wboard, .wclose');
$('ws').addEventListener('pointerdown', e => {
  W.dragged = false;
  wDrag = wEmpty(e) ? { x: e.clientX, y: e.clientY, top: e.clientY, dy: 0 } : null;
});
window.addEventListener('pointermove', e => {
  if (!wDrag) return;
  const first = !wDrag.dy, dy = e.clientY - wDrag.y;
  wDrag.dy += dy;
  wDrag.y = e.clientY;
  if (Math.hypot(e.clientX - wDrag.x, e.clientY - wDrag.top) > 4) W.dragged = true;
  if (first && dy) requestAnimationFrame(() => {
    if (!wDrag) return;
    post('screenCam', { dy: wDrag.dy });
    wDrag.dy = 0;
  });
});
window.addEventListener('pointerup', () => { wDrag = null; });
$('ws').addEventListener('wheel', e => { if (wEmpty(e)) post('screenCam', { zoom: e.deltaY > 0 ? 0.15 : -0.15 }); }, { passive: true });
window.addEventListener('resize', () => { if (W.open) { W.menu.place(); W.menu.fix(); } });
document.addEventListener('keydown', e => {
  if (!W.open || e.key !== 'Escape') return;
  if (!(W.menu.shut && W.menu.shut())) post('screenClose', {});
});

window.addEventListener('message', e => {
  if (e.source !== parent) return;
  const d = e.data || {};
  if (d.action === 'screen') {
    S.texts = d.texts || {};
    S.lang = d.lang || 'en';
    document.documentElement.lang = S.lang;
    W.view = d.view;
    W.hair = d.hair === true;
    W.slots = d.slots || [];
    W.order = new Map();
    W.known = (d.data && Array.isArray(d.data.list) && d.data.list) || [];
    wSet(d.data);
    wBuild();
    W.menu.sync();
    W.menu.place();
    wShow(true);
    W.menu.fix();
    if (!W.pieces.size) wSay(T('screen_empty'));
  } else if (d.action === 'screenAt') {
    W.at = d.at && !Array.isArray(d.at) ? d.at : {};
    W.metre = d.metre || 0.3;
    if (W.menu) W.menu.place();
  } else if (d.action === 'screenOutfits') wFits(true);
  else if (d.action === 'screenClose') { wFits(false); wShow(false); }
});
