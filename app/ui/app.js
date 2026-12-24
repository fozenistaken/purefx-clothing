'use strict';
// PureFX Clothing System app interface. Talks to the Rust shell through window.ipc (requests with an id, replies and events come back
// through window.armfit.onReply / onEvent). Each step writes the engine's job file into the output folder and runs the
// engine; its output lines go to the log and its progress lines ("progress: <phase> 42%, about 00:01:10 left") to the
// run bar. Settings are kept per project in %APPDATA%\PureFX\projects. The window has no Windows title bar: the top bar
// moves it, and its buttons and the edge zones talk to the window through the "win" command.

// ================================================================= bridge
const pending = new Map(); let nextId = 1;
const hasShell = !!(window.ipc && window.ipc.postMessage);
function call(cmd, args = {}) {
  if (!hasShell) return mock(cmd, args);
  return new Promise((res, rej) => { const id = nextId++; pending.set(id, { res, rej }); window.ipc.postMessage(JSON.stringify({ id, cmd, args })); });
}
function win(what, dir) { if (hasShell) window.ipc.postMessage(JSON.stringify({ id: 0, cmd: 'win', args: { do: what, dir } })); }
window.armfit = {
  onReply(m) { const p = pending.get(m.id); if (!p) return; pending.delete(m.id); m.ok ? p.res(m.data) : p.rej(new Error(String(m.data))); },
  onEvent(m) {
    if (m.kind === 'line') onLine(m.data);
    else if (m.kind === 'done') onDone(m.data);
    else if (m.kind === 'drag') LIB.onDrag(!!m.data.on);
    else if (m.kind === 'drop') LIB.onDrop(m.data.paths || []);
    else if (m.kind === 'update') { UPD.pct = m.data.percent || 0; drawUpdate(); }
  },
};
window.pfxWin = max => {
  document.documentElement.classList.toggle('max', max);
  const b = $('btnMax'); b.innerHTML = ic(max ? 'windows' : 'window'); b.setAttribute('aria-label', max ? 'Restore' : 'Maximise');
};
// in a plain browser (design work) the shell is missing: answer with sample values
function mock(cmd, a) {
  const env = { version: '0.1.0', dataDir: 'AppData\\Roaming\\PureFX', engine: 'Program Files\\PureFX\\engine\\purefx-engine.exe', cores: 12,
    data: { posesM: 'data\\poses_m_calm.json', posesF: 'data\\poses_f.json', wardrobe: 'data\\purefx_wardrobe', ymtTemplate: 'data\\template.ymt', glovesM: 'data\\gloves_m.json', pipeline: 'data\\pipeline.json' } };
  const r = { getEnv: env, loadSettings: null, exists: (a.paths || []).map(() => false), readText: null, listDir: [], listProjects: [] }[cmd];
  return Promise.resolve(r === undefined ? null : r);
}

// ================================================================= helpers
const $ = id => document.getElementById(id);
const el = (tag, cls, html) => { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; };
const txt = (e, t) => { e.textContent = t; return e; };
const esc = s => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
// one separator between the parts; a network path keeps the two it starts with
const join = (...p) => { const t = p.filter(Boolean).join('\\'); return (/^[\\/]{2}[^\\/]/.test(t) ? '\\' : '') + t.replace(/[\\/]+/g, '\\'); };
const fileUrl = p => location.origin + '/file/' + encodeURIComponent(p);
const remPx = () => parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
const rem = px => (px / remPx()) + 'rem';
const reduceMotion = matchMedia('(prefers-reduced-motion: reduce)').matches;
const ic = (k, c = 'ic') => `<svg class="${c}"><use href="#pf-${k}"/></svg>`;
const PAGE_ICON = { project: 'folder', items: 'item', flags: 'flag', library: 'grid' };
const LINK = { discord: ['https://discord.purefx.dev', 'Discord', 'discord.purefx.dev'], web: ['https://purefx.dev', 'Website', 'purefx.dev'], codewalker: ['https://github.com/dexyfex/CodeWalker', 'CodeWalker', 'github.com/dexyfex/CodeWalker'] };
const openLink = k => call('openUrl', { url: LINK[k][0] }).catch(e => toast('Could not open the link: ' + e.message, true));
function linkBtn(k, label = LINK[k][1], cls = '') { const b = btn(label, k, () => openLink(k), cls); b.title = LINK[k][2]; return b; }
// updates come from the GitHub releases through the installer's updater; only the installed app can update itself
const UPD = { installed: null, latest: null, busy: false, pct: 0, msg: '' };
function drawUpdate() {
  const b = $('btnUpdate'); if (!b) return;
  b.hidden = !UPD.latest;
  txt(b.lastChild, UPD.busy ? (UPD.pct >= 100 ? 'Restarting' : `Downloading ${UPD.pct}%`) : `Update to ${UPD.latest || ''}`);
  b.disabled = UPD.busy;
  const s = $('updMsg'); if (s) txt(s, UPD.msg);
}
async function checkUpdates(byHand) {
  try {
    const r = await call('updateCheck');
    UPD.installed = r.installed; UPD.latest = r.latest;
    UPD.msg = !r.installed ? 'Updates work in the installed app, not in this copy.' : r.latest ? `PureFX ${r.latest} is out. You have ${r.current}.` : `You have the newest version, ${r.current}.`;
  } catch (e) {
    UPD.msg = 'Could not reach GitHub: ' + e.message;
    if (byHand) toast(UPD.msg, true);
  }
  drawUpdate();
}
async function installUpdate() {
  if (UPD.busy || !UPD.latest) return;
  const wait = 'Wait for the running step to finish, then update.';
  if (RUN.going) { toast(wait, true); return; }
  UPD.busy = true; UPD.pct = 0; drawUpdate();
  try {
    const r = await call('updateDownload');
    if (!r.version) { UPD.busy = false; UPD.latest = null; drawUpdate(); return; }
    if (RUN.going) { UPD.busy = false; drawUpdate(); toast(wait, true); return; }
    UPD.pct = 100; drawUpdate();
    await call('updateApply');
  } catch (e) {
    UPD.busy = false; drawUpdate();
    toast('The update did not install: ' + e.message, true);
  }
}
// shown after the first finished export until the user follows a link or hides it
function communityHint() {
  const r = el('div', 'hint'); r.appendChild(txt(el('span'), 'Your server folder is ready. Help and updates are on the Discord.'));
  const done = () => { S.communityHint = true; save(); r.remove(); };
  for (const k of ['discord', 'web']) { const b = linkBtn(k); b.onclick = () => { openLink(k); done(); }; r.appendChild(b); }
  const x = el('button', 'btn icon', ic('close')); x.title = 'Hide'; x.setAttribute('aria-label', 'Hide'); x.onclick = done; r.appendChild(x);
  return r;
}
// a failed step's reason, with the way to get help
function errorRow(err) {
  const r = el('div', 'checks'); r.appendChild(el('div', 'bad', `<i></i><span>${esc(err)}</span>`));
  const h = el('button', 'link', 'Get help on Discord'); h.onclick = () => openLink('discord'); r.appendChild(h);
  return r;
}

let toastT = 0;
// a short message under the top bar; with an undo function it carries an Undo button
function toast(msg, bad, undoFn) {
  const box = $('toastBox'); box.innerHTML = '';
  const t = el('div', 'toast' + (bad ? ' bad' : ''), '<span></span>'); txt(t.firstChild, msg);
  if (undoFn) { const u = el('button', 'btn small', ic('undo') + '<span>Undo</span>'); u.onclick = () => { box.innerHTML = ''; undoFn(); }; t.appendChild(u); }
  box.appendChild(t);
  clearTimeout(toastT); toastT = setTimeout(() => { box.innerHTML = ''; }, bad ? 6000 : undoFn ? 5000 : 3000);
}

// ================================================================= settings
const BUILDS = [[0, 'The installed game, as it is'], [1604, 'Arena War'], [2060, 'Los Santos Summer Special'], [2189, 'Cayo Perico Heist'], [2372, 'Los Santos Tuners'],
  [2545, 'The Contract'], [2612, 'Expanded and Enhanced patch'], [2699, 'The Criminal Enterprises'], [2802, 'Los Santos Drug Wars'], [2944, 'San Andreas Mercenaries'],
  [3095, 'The Chop Shop'], [3258, 'Bottom Dollar Bounties'], [3407, 'Agents of Sabotage'], [3570, 'Money Fronts'], [3751, 'A Safehouse in the Hills'], [3889, 'The Kortz Center Heist']];
const NEWEST_BUILD = BUILDS[BUILDS.length - 1][0];
const enhancedTarget = () => S.export.target === 'enhanced' || S.export.target === 'both';
const FRAMEWORKS = [['qbox', 'Qbox', 'ox_core style, ox_inventory'], ['qbcore', 'QBCore', ''], ['esx', 'ESX', ''], ['ox', 'ox_core', ''], ['whip', 'WHIP', ''], ['standalone', 'Standalone', 'no framework']];
const INVENTORIES = [['ox_inventory', 'ox_inventory', 'Qbox, ox_core, ESX'], ['qb-inventory', 'qb-inventory', 'QBCore'], ['ps-inventory', 'ps-inventory', 'QBCore'], ['qs-inventory', 'qs-inventory', 'Quasar'], ['esx', 'ESX database items', 'items table'], ['whip', 'WHIP', 'the script adds the item'], ['none', 'No items', 'pictures only']];
const CREATORS = [['illenium', 'illenium-appearance', ''], ['whip', 'WHIP', ''], ['none', 'None', 'the wardrobe only']];
function frameworkPicked(v) {
  if (v === 'qbcore' && S.items.inventory === 'ox_inventory') set('items.inventory', 'qb-inventory');
  if (v === 'esx' && S.items.inventory === 'qb-inventory') set('items.inventory', 'ox_inventory');
  if (v === 'ox' && !['ox_inventory', 'none'].includes(S.items.inventory)) set('items.inventory', 'ox_inventory');
  if (v === 'whip') { set('items.inventory', 'whip'); set('export.creator', 'whip'); }
  else if (S.items.inventory === 'whip') set('items.inventory', 'ox_inventory');
  render();
}
const KINDS = [['jbib', 'Tops'], ['lowr', 'Pants'], ['feet', 'Shoes'], ['accs', 'Undershirts'], ['teef', 'Chains and ties'], ['berd', 'Masks'], ['hair', 'Hair'], ['hand', 'Bags'],
  ['task', 'Vests'], ['decl', 'Decals'], ['p_head', 'Hats'], ['p_eyes', 'Glasses'], ['p_ears', 'Earrings'], ['p_lwrist', 'Watches'], ['p_rwrist', 'Bracelets'], ['uppr', 'Arms']];

const DEFAULTS = () => ({
  engine: '', gta: '', packs: [], output: '', gameBuild: 3570, genders: { m: true, f: true }, load: 0.7, setupDone: false,
  analyse: { maxCollections: 10 },
  merge: { on: false, add: [], appendTo: '' },
  add: { same: 'ask', colours: 'ask' },
  updates: { check: true },
  run: { autoPause: true, answerSure: true, secs: {} },
  optimise: { on: true, fixWeights: true, combine: true, partGB: 5, outName: 'purefx_clothes', maxPerCollection: 255, maxTexture: 2048, compression: 'balanced', flagTextureAbove: 2048, fixParts: true, fixMipmaps: true },
  fit: { on: false, pipeline: '', custom: false, onlyNew: true, openChest: 10000, optionalChest: 6000, skipTorsos: '', chunks: true, chunkSize: 50 },
  gloves: { on: true, list: '', template: '', shirts: '', arms: [] },
  pictures: { on: true, size: 512, quality: 82, ssaa: 2, colours: 'first', vanilla: true, kinds: [], posesM: '', posesF: '' },
  items: { framework: 'qbox', inventory: 'ox_inventory', perColour: false, prefix: 'af', weight: 250 },
  export: { target: 'legacy', folder: '[purefx]', wardrobe: '', thumbSize: 256, thumbQuality: 75, creator: 'illenium', link: false, menus: { inventory: 'belt', clothing: 'mirror', store: 'catalogue', admin: 'window' } },
  shape: { brush: 3, strength: 50, mirror: true, pokes: true },
  status: {},
});
let S = DEFAULTS(), ENV = null, page = 'library', NAME = 'Default';

function merge(a, b) { for (const k in b) { if (b[k] && typeof b[k] === 'object' && !Array.isArray(b[k]) && a[k] && typeof a[k] === 'object') merge(a[k], b[k]); else a[k] = b[k]; } return a; }
let saveT = 0;
function save() { clearTimeout(saveT); saveT = setTimeout(saveNow, 300); }
function saveNow() { clearTimeout(saveT); saveT = 0; return call('saveSettings', { name: NAME, settings: S }).catch(e => toast('Could not save the settings: ' + e.message, true)); }
function set(path, v) { const ks = path.split('.'); let o = S; for (let i = 0; i < ks.length - 1; i++) o = o[ks[i]]; o[ks[ks.length - 1]] = v; save(); }
function get(path) { return path.split('.').reduce((o, k) => (o == null ? o : o[k]), S); }

// ================================================================= the sliding selection (a spring, interruptible)
function springCurve(response, damping) {
  if (reduceMotion) { response = 0.18; damping = 1; }
  const w = 2 * Math.PI / response, dt = 1 / 60, xs = [];
  const x = t => {
    if (damping >= 1) return 1 - Math.exp(-w * t) * (1 + w * t);
    const wd = w * Math.sqrt(1 - damping * damping);
    return 1 - Math.exp(-damping * w * t) * (Math.cos(wd * t) + (damping * w / wd) * Math.sin(wd * t));
  };
  let last = 0;
  for (let t = 0; t <= 1.4; t += dt) { const v = x(t); xs.push(v); if (Math.abs(1 - v) > 0.002) last = xs.length; }
  const p = xs.slice(0, Math.max(2, last + 1)); p[p.length - 1] = 1;
  return { p, ms: (p.length - 1) * dt * 1000 };
}
// moves box's .glide onto target; animated, it travels from wherever it is right now
function glide(box, target, animate) {
  const g = box && box.querySelector(':scope > .glide');
  if (!g) return;
  if (!target || !target.offsetParent) { g.style.opacity = '0'; g._s = null; return; }
  g.style.opacity = '';
  const rp = remPx();
  const n = { x: target.offsetLeft / rp, y: target.offsetTop / rp, w: target.offsetWidth / rp, h: target.offsetHeight / rp };
  const prev = g._s; let cur = prev;
  const running = g.getAnimations();
  if (running.length && prev) { const m = new DOMMatrixReadOnly(getComputedStyle(g).transform); cur = { x: m.e / rp, y: m.f / rp, w: prev.w * m.a, h: prev.h * m.d }; }
  running.forEach(a => a.cancel());
  g.style.width = n.w + 'rem'; g.style.height = n.h + 'rem'; g.style.transform = `translate(${n.x}rem, ${n.y}rem)`; g._s = n;
  if (!animate || !cur) return;
  const { p, ms } = springCurve(0.38, 0.86), L = (a, b, t) => a + (b - a) * t;
  g.animate(p.map((t, i) => ({ offset: i / (p.length - 1), transform: `translate(${L(cur.x, n.x, t)}rem, ${L(cur.y, n.y, t)}rem) scale(${L(cur.w, n.w, t) / n.w}, ${L(cur.h, n.h, t) / n.h})` })), { duration: ms, easing: 'linear' });
}
function glideAll(root = document) {
  for (const b of root.querySelectorAll('.seg, .slots, .gs, .rail-items')) glide(b, b.querySelector(':scope > .is-active, :scope > div > .is-active'), false);
}

// ================================================================= controls
function pathBox(v, empty) {
  const p = el('div', 'path' + (v ? '' : ' empty'));
  if (!v) { p.appendChild(txt(el('b'), empty || 'Not set')); return p; }
  const i = Math.max(v.lastIndexOf('\\'), v.lastIndexOf('/'));
  p.appendChild(txt(el('b'), i >= 0 ? v.slice(i + 1) : v));
  if (i > 0) p.appendChild(txt(el('span'), v.slice(0, i)));
  return p;
}
function pathField(label, key, opts = {}) {
  const f = el('div', 'field'); f.appendChild(txt(el('span', 'label'), label));
  const r = el('div', 'row'); const v = get(key) || '';
  const b = el('button', 'btn', `<span>${v ? 'Change' : opts.file ? 'Choose file' : 'Choose folder'}</span>`);
  if (opts.held) b.disabled = !!job;
  b.onclick = async () => {
    if (opts.held && held()) return;
    const start = (get(key) || '').replace(/[\\/][^\\/]*$/, '');
    const r2 = opts.file ? await call('pickFile', { title: label, start, ext: opts.ext, extName: opts.extName }) : await call('pickFolder', { title: label, start: get(key) || '' });
    if (r2) { set(key, r2); (opts.onPick || render)(); }
  };
  r.append(pathBox(v, opts.placeholder), b);
  if (v && !opts.file) { const o = el('button', 'btn icon', ic('open')); o.title = 'Open in Explorer'; o.setAttribute('aria-label', 'Open in Explorer'); o.onclick = () => call('openPath', { path: v }); r.appendChild(o); }
  f.appendChild(r);
  if (opts.hint) f.appendChild(txt(el('span', 'hint'), opts.hint));
  return f;
}
// a segmented choice; key is a settings path, or a function (value) => void with cur given
function seg(options, key, onChange, full, cur) {
  const s = el('div', 'seg' + (full ? ' full' : '')); s.appendChild(el('i', 'glide'));
  const now = cur !== undefined ? cur : get(key);
  for (const [v, l] of options) {
    const b = el('button', String(v) === String(now) ? 'is-active' : '', l);
    b.onclick = () => {
      if (b.classList.contains('is-active')) return;
      if (typeof key === 'string') set(key, v);
      s.querySelectorAll(':scope > button').forEach(x => x.classList.toggle('is-active', x === b));
      glide(s, b, true);
      if (onChange) onChange(v);
    };
    s.appendChild(b);
  }
  requestAnimationFrame(() => glide(s, s.querySelector(':scope > .is-active'), false));
  return s;
}
function toggle(title, sub, key, onChange) {
  const on = typeof key === 'string' ? !!get(key) : !!key.on;
  const b = el('button', 'tog' + (on ? ' on' : ''), `<span class="txt"><b>${esc(title)}</b>${sub ? `<span>${esc(sub)}</span>` : ''}</span><span class="sw"></span>`);
  b.setAttribute('role', 'switch'); b.setAttribute('aria-checked', on);
  b.onclick = () => { const v = !b.classList.contains('on'); if (typeof key === 'string') set(key, v); b.classList.toggle('on', v); b.setAttribute('aria-checked', v); if (onChange) onChange(v); };
  return b;
}
let openDd = null;
// the shared menu: items [{label, sub, sel, danger, kc, onPick}] or {sep:true} or {label:true, text} or {chips:[...]}
function showMenu(items, anchor, at) {
  closeMenu(); const m = $('menu'); m.innerHTML = '';
  for (const it of items) {
    if (it.sep) { m.appendChild(el('div', 'sep')); continue; }
    if (it.heading) { m.appendChild(txt(el('div', 'label'), it.heading)); continue; }
    if (it.chips) { const c = el('div', 'chips'); for (const ch of it.chips) { const b = el('button', ch.sel ? 'is-sel' : '', esc(ch.label)); b.onclick = () => { closeMenu(); ch.onPick(); }; c.appendChild(b); } m.appendChild(c); continue; }
    const b = el('button', (it.sel ? 'is-sel' : '') + (it.danger ? ' danger' : ''), `<span><span>${esc(it.label)}</span>${it.sub ? `<small>${esc(it.sub)}</small>` : ''}</span>${it.kc ? `<span class="kc">${esc(it.kc)}</span>` : ''}`);
    b.onclick = e => { e.stopPropagation(); if (!it.keep) closeMenu(); it.onPick(); };
    m.appendChild(b);
  }
  m.hidden = false;
  const r = anchor ? anchor.getBoundingClientRect() : { left: at.x, right: at.x, top: at.y, bottom: at.y, width: 0 };
  const w = Math.max(m.offsetWidth, r.width), h = m.offsetHeight;
  const left = Math.max(8, Math.min(r.left, innerWidth - w - 8));
  const top = r.bottom + 4 + h > innerHeight - 8 ? Math.max(8, r.top - 4 - h) : r.bottom + 4;
  m.style.left = rem(left); m.style.top = rem(top); m.style.minWidth = rem(r.width);
  const sel = m.querySelector('.is-sel'); if (sel) sel.scrollIntoView({ block: 'nearest' });
  return m;
}
function dropdown(options, key, onChange, cur) {
  const d = el('div', 'dd'); const b = el('button', 'dd-btn');
  const value = () => cur !== undefined ? cur : key ? get(key) : '';
  const label = () => { const o = options.find(o => String(o[0]) === String(value())); return o ? o[1] : 'Choose'; };
  b.innerHTML = `<span></span>${ic('down')}`; txt(b.firstChild, label());
  b.onclick = e => {
    e.stopPropagation();
    if (openDd === d) { closeMenu(); return; }
    showMenu(options.map(([v, l, sub]) => ({ label: l, sub, sel: String(v) === String(value()), onPick: () => {
      if (typeof key === 'string') set(key, v); else cur = v;
      txt(b.firstChild, label()); if (onChange) onChange(v);
    } })), b);
    d.classList.add('open'); openDd = d;
  };
  d.appendChild(b); return d;
}
function closeMenu() { $('menu').hidden = true; if (openDd) openDd.classList.remove('open'); openDd = null; }
function slider(key, min, max, step, fmt) {
  const w = el('div', 'slider'); const i = el('input'); i.type = 'range'; i.min = min; i.max = max; i.step = step; i.value = get(key);
  const out = el('b', 'num'); const show = () => { txt(out, fmt(+i.value)); i.style.setProperty('--p', ((i.value - min) / (max - min) * 100) + '%'); };
  i.oninput = () => { show(); }; i.onchange = () => set(key, +i.value); show(); w.append(i, out); return w;
}
function input(key, type = 'text', ph = '') { const i = el('input', 'input'); i.type = type; i.value = get(key) ?? ''; i.placeholder = ph; i.onchange = () => set(key, type === 'number' ? +i.value : i.value.trim()); return i; }
function field(label, ctl, hint) { const f = el('div', 'field'); f.appendChild(txt(el('span', 'label'), label)); f.appendChild(ctl); if (hint) f.appendChild(txt(el('span', 'hint'), hint)); return f; }
function card(title, right) { const c = el('div', 'card'); const h = el('div', 'card-head'); h.appendChild(txt(el('h2'), title)); if (right) h.appendChild(right); c.appendChild(h); return c; }
function note(t) { return txt(el('p', 'note'), t); }
// the menus players see in game, written to the wardrobe's data/options.json; pictures in ui/picks/<menu>_<choice>.webp
const MENUS = [
  ['inventory', 'Inventory', [['belt', 'Belt'], ['rail', 'Rail'], ['stack', 'Stack'], ['wings', 'Wings'], ['mat', 'Mat'], ['screen', 'Screen']]],
  ['clothing', 'Own clothes', [['mirror', 'Mirror'], ['tags', 'Tags']]],
  ['store', 'Store', [['catalogue', 'Catalogue'], ['look', 'Look'], ['boutique', 'Boutique'], ['body', 'Body'], ['mirror', 'Mirror'], ['boards', 'Boards'], ['prices', 'Prices']]],
  ['admin', 'Admin panel', [['window', 'Window'], ['sides', 'Two sides']]],
];
const menuOptions = () => Object.fromEntries(MENUS.map(([k, , o]) => [k, o.some(x => x[0] === S.export.menus[k]) ? S.export.menus[k] : o[0][0]]));
function menuPick(k, opts) {
  const box = el('div', 'picks');
  for (const [v, l] of opts) {
    const b = el('button', 'pick' + (S.export.menus[k] === v ? ' on' : ''), `<img src="picks/${k}_${v}.webp" alt="" loading="lazy"><span></span>`);
    txt(b.lastChild, l); b.setAttribute('aria-pressed', S.export.menus[k] === v);
    b.onclick = () => { set('export.menus.' + k, v); box.querySelectorAll('.pick').forEach(x => { x.classList.toggle('on', x === b); x.setAttribute('aria-pressed', x === b); }); };
    box.appendChild(b);
  }
  return box;
}
function btn(label, icon, onClick, cls = '') { const b = el('button', 'btn ' + cls, (icon ? ic(icon) : '') + `<span>${esc(label)}</span>`); b.onclick = onClick; return b; }
const moreOpen = {};
// "More options": closed by default, remembered per page while the app runs
function more(id, fill, label = 'More options') {
  const wrap = el('div', 'field');
  const b = el('button', 'more' + (moreOpen[id] ? ' open' : ''), `${esc(label)} ${ic('down')}`);
  const body = el('div', 'more-body'); body.hidden = !moreOpen[id]; fill(body);
  b.onclick = () => { moreOpen[id] = !moreOpen[id]; b.classList.toggle('open', moreOpen[id]); body.hidden = !moreOpen[id]; glideAll(body); };
  wrap.append(b, body); return wrap;
}
function popover(anchor, title, text) {
  closePop();
  const p = el('div', 'pop'); p.id = 'pop'; p.appendChild(txt(el('b'), title)); p.appendChild(txt(el('span'), text));
  document.body.appendChild(p);
  const r = anchor.getBoundingClientRect();
  p.style.left = rem(Math.max(8, Math.min(r.left, innerWidth - p.offsetWidth - 16))); p.style.top = rem(r.bottom + 6);
}
function closePop() { const p = $('pop'); if (p) p.remove(); }
function systemBanner(problems) {
  const b = el('div', 'banner'); b.appendChild(txt(el('b'), 'This PC may not run PureFX'));
  for (const p of problems) b.appendChild(txt(el('p'), p));
  if (problems.some(p => /DirectX 11/.test(p))) b.appendChild(txt(el('p', 'faint'), 'Install the newest driver for your graphics card. If this message stays, PureFX cannot render clothing on this PC.'));
  return b;
}
function statusPill(step) {
  const st = (S.status || {})[step], running = job && stepBase(job.step) === step;
  if (!running && step === 'export' && exportCheck && exportCheck.needsYes && !exportCheck.confirmed) return txt(el('span', 'status'), 'Waiting for you');
  const s = el('span', 'status' + (running ? ' run' : st ? (st.ok ? ' ok' : ' bad') : ''));
  return txt(s, running ? 'Running' : st ? (st.ok ? 'Done ' + when(st.at) : 'Failed ' + when(st.at)) : 'Not run');
}
function when(t) { if (!t) return ''; const d = new Date(t); return d.toLocaleDateString() + ' ' + d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }); }
function runBtn(step, label, cls = 'primary') { const b = el('button', 'btn ' + cls, ic('play') + `<span>${esc(label)}</span>`); b.disabled = !!job; b.onclick = () => runSteps([step]); return b; }

// ================================================================= paths of each step's output
const OUT = {
  jobs: () => join(S.output, '_jobs'),
  analyse: () => join(S.output, 'analyse'),
  merge: () => join(S.output, 'merge'),
  optimised: () => join(S.output, 'optimised'),
  // the optimised packs as Optimise listed them (resources.txt: combined, split, or one copy per pack); before that
  // the folders they would have
  optPacksGuess: () => S.optimise.combine ? [join(S.output, 'optimised', S.optimise.outName || 'purefx_clothes')] : S.packs.map(p => join(S.output, 'optimised', p.split(/[\\/]/).pop())),
  flags: () => join(S.output, 'optimised', 'flags.json'),
  pictures: () => join(S.output, 'pictures'),
  gloves: (g = 'm') => g === 'f' ? join(S.output, 'gloves', 'f') : join(S.output, 'gloves'),
  // the shirt resource again, with arm copies without hands in its arm slot (handlesspack)
  handless: (g = 'm') => g === 'f' ? join(S.output, 'gloves', 'f', 'handless') : join(S.output, 'gloves', 'handless'),
  // the shirt resource Export ships, once the Gloves step has made one
  gloveRes: g => existing([OUT.handless(g), OUT.gloves(g)].map(d => join(d, g === 'f' ? 'purefx_shirts_f' : 'purefx_shirts', 'fxmanifest.lua'))).then(r => r.length ? r[0].replace(/[\\/][^\\/]+$/, '') : ''),
  gamedata: () => join(S.output, 'gamedata'),
  fit: g => join(S.output, 'fit', 'out_' + g),
  fitWork: g => join(S.output, 'fit', 'work_' + g),
  shaped: () => join(S.output, 'shaped'),
  reports: () => join(S.output, 'reports'),
  items: () => join(S.output, 'items'),
  server: () => join(S.output, 'server'),
  serverEnhanced: () => join(S.output, 'server-enhanced'),
  added: () => join(S.output, 'added'),
  waiting: () => join(S.output, 'added_waiting'),
  views: () => join(S.output, '_views'),
  library: () => join(S.output, 'library.json'),
  // where every piece went in the last export that went live; every later export keeps those numbers
  layout: () => join(S.output, 'layout.json'),
  applied: () => join(S.output, 'applied'),
  check: () => join(S.output, '_jobs', 'layoutcheck'),
  migrations: () => join(S.output, 'migrations'),
};

// ================================================================= checks before a run
async function checks() {
  const list = [];
  const ok = (good, text) => list.push({ s: good ? 'ok' : 'bad', text });
  ok(!!S.gta, S.gta ? 'GTA V folder: ' + S.gta : 'Pick your GTA V folder (the one with GTA5.exe)');
  if (S.gta) { const [exe] = await call('exists', { paths: [join(S.gta, 'GTA5.exe')] }); if (!exe) list.push({ s: 'warn', text: 'GTA5.exe is not in that folder: is it the game folder?' }); }
  ok(S.packs.length > 0, S.packs.length ? `${S.packs.length} clothing pack${S.packs.length > 1 ? 's' : ''}, in server order` : 'Add the clothing packs (resource folders) in the order the server starts them');
  ok(!!S.output, S.output ? 'Output folder: ' + S.output : 'Pick an output folder (everything the app makes goes there)');
  const [eng] = await call('exists', { paths: [S.engine] });
  ok(eng, eng ? 'Engine found' : 'The engine (purefx-engine.exe) is missing: set it under Settings');
  for (const m of ENV.missing || []) ok(false, m);
  return list;
}

// ================================================================= screens and the left list
// [key, name, group]; steps are numbered because their order matters
const PAGES = [
  ['library', 'Library', 'top'], ['problems', 'Problems', 'top'],
  ['project', 'Project', 'step'], ['merge', 'Add packs', 'step'], ['analyse', 'Analyse', 'step'], ['optimise', 'Optimise packs', 'step'],
  ['fit', 'Shirts and arms', 'step'], ['gloves', 'Gloves', 'step'], ['pictures', 'Item pictures', 'step'], ['items', 'Items', 'step'], ['export', 'Export', 'step'],
  ['settings', 'Settings', 'end'], ['about', 'About', 'end'],
];
const pageName = k => (PAGES.find(x => x[0] === k) || [k, k])[1];
function stepState(k) {
  const st = (S.status || {})[k === 'merge' ? 'mergeapply' : k];
  return job && (stepBase(job.step) === k || (k === 'merge' && /^merge/.test(job.step))) ? 'run' : st ? (st.ok ? 'ok' : 'bad') : '';
}
function rail() {
  const box = $('railItems'); box.innerHTML = '';
  box.appendChild(el('i', 'glide'));
  const groups = { top: el('div', 'rg'), step: el('div', 'rg'), end: el('div', 'rg end') };
  const social = el('div', 'rl');
  for (const k of ['discord', 'web']) { const b = el('button', 'btn icon', ic(k)); b.title = `${LINK[k][1]}: ${LINK[k][2]}`; b.setAttribute('aria-label', LINK[k][1]); b.onclick = () => openLink(k); social.appendChild(b); }
  groups.end.appendChild(social);
  let n = 0;
  for (const [k, l, g] of PAGES) {
    const lead = g === 'step' ? `<span class="no num">${++n}</span>` : ic(PAGE_ICON[k] || k);
    const end = k === 'problems' ? `<span class="bd num" id="badge"></span>` : g === 'step' ? `<i class="st ${stepState(k)}"></i>` : '';
    const b = el('button', 'ri' + (k === page ? ' is-active' : ''), `${lead}<span>${esc(l)}</span>${end}`);
    b.dataset.page = k;
    b.onclick = () => go(k);
    groups[g].appendChild(b);
  }
  box.append(groups.top, groups.step, groups.end);
  updateBadge();
  requestAnimationFrame(() => glide(box, box.querySelector('.is-active'), false));
}
function railStates() { for (const b of document.querySelectorAll('.ri')) { const st = b.querySelector('.st'); if (st) st.className = 'st ' + stepState(b.dataset.page); } }
function updateBadge() { const b = $('badge'); if (b) b.textContent = LIB.openCount() || ''; }
function go(k) {
  closeMenu(); closePop();
  if (k === page) return;
  page = k;
  const box = $('railItems');
  box.querySelectorAll('.ri').forEach(b => b.classList.toggle('is-active', b.dataset.page === k));
  glide(box, box.querySelector('.is-active'), true);
  render();
}

// ---- every step page: one line, the last run, the options (the rest under More options), the run button in one spot
// def: { lead, how, status, last(card), options(card), more(body), foot: [buttons] }
async function stepPage(p, def) {
  const body = el('div', 'page-body');
  const lead = el('p', 'lead'); lead.appendChild(document.createTextNode(def.lead + ' '));
  if (def.how) { const h = el('button', 'link', 'How it works'); h.onclick = e => { e.stopPropagation(); popover(h, pageName(page), def.how); }; lead.appendChild(h); }
  body.appendChild(lead);
  if (def.top) for (const n of def.top) body.appendChild(n);
  const cards = el('div', 'cards'); body.appendChild(cards);
  if (def.status) { const c = card('Last run', statusPill(def.status)); cards.appendChild(c); if (def.last) await def.last(c); else { const st = (S.status || {})[def.status]; c.appendChild(st && !st.ok && st.err ? errorRow(st.err) : note(st ? 'Finished.' : 'Not run yet.')); } }
  if (def.options || def.more) {
    const c = card('Options'); cards.appendChild(c);
    if (def.options) await def.options(c);
    if (def.more) c.appendChild(more(page, def.more));
  }
  if (def.cards) for (const c of def.cards) cards.appendChild(c);
  p.appendChild(body);
  if (def.after) await def.after(body);
  if (def.foot) { const f = el('div', 'page-foot'); for (const b of def.foot) f.appendChild(b); p.appendChild(f); }
}
function packRows(list, onChange, opts = {}) {
  const l = el('div', 'list');
  if (!list.length) l.appendChild(txt(el('div', 'empty-box'), opts.empty || 'No packs yet. Add each clothing resource folder (with its stream folder inside).'));
  let from = null;
  list.forEach((x, i) => {
    const r = el('div', 'li', `${opts.order ? `<span class="grip">${ic('grip')}</span><span class="n num">${i + 1}</span>` : ''}<span class="p"></span><span class="acts"></span>`);
    r.querySelector('.p').replaceWith(Object.assign(pathBox(x), { className: 'p' }));
    const a = r.querySelector('.acts');
    const mk = (k, t, fn, dis) => { const b = el('button', 'btn icon small', ic(k)); b.title = t; b.setAttribute('aria-label', t); b.disabled = dis; b.onclick = () => { fn(); onChange(); }; a.appendChild(b); };
    if (opts.order) {
      mk('up', 'Earlier in the server order', () => { [list[i - 1], list[i]] = [list[i], list[i - 1]]; }, i === 0);
      mk('down', 'Later in the server order', () => { [list[i + 1], list[i]] = [list[i], list[i + 1]]; }, i === list.length - 1);
      r.draggable = true;
      r.ondragstart = e => { from = i; r.classList.add('dragging'); e.dataTransfer.effectAllowed = 'move'; };
      r.ondragend = () => r.classList.remove('dragging');
      r.ondragover = e => { e.preventDefault(); };
      r.ondrop = e => { e.preventDefault(); if (from == null || from === i) return; const [m] = list.splice(from, 1); list.splice(i, 0, m); from = null; onChange(); };
    }
    mk('close', 'Remove from the list', () => { list.splice(i, 1); });
    l.appendChild(r);
  });
  return l;
}

const STEP_TEXT = {
  merge: ['Add new packs to yours. Every item number you have stays the same.',
    'For packs that hold items your server already has: a newer kit, the same clothes from another seller. Your server packs (the list under Project) keep every item number, so saved outfits, the wardrobe and items stay right. Each item of the new packs is compared with yours: the same model with every colour the same is left out; the same model with colours yours lacks gets those colours added after its last one; anything else is added at the end of your last pack. Compare first, look through the list under Review, then add.'],
  analyse: ['Checks every pack for problems that crash players or break clothing in game. Your files are not changed.',
    'Reads every pack and checks: how many collections each body streams, alternate variations over 512 per pack, files over 16 MiB, Gen9 files the server build cannot load, texture names the game would lose, compressed textures whose sides are not multiples of 4, parts the game draws only partly, models over their vertex budget, missing models and colours. Takes minutes, not hours.'],
  optimise: ['Writes optimised copies of your packs. Every item keeps its number.',
    'Writes optimised copies of your packs to the output folder: neighbouring collections merged (FiveM limits how many a server can stream), parts over 65535 indices split, missing mip levels added, textures sized and compressed as you set. Anything it cannot fix cleanly goes to Problems, under Notes. Presets: keep everything = Any size + Off. 4K but compressed = 4096 + Balanced. 1K = 1024 + Small. Normal maps keep their format. A huge resource can run past the server start limit (one 17 GB resource did): resources bigger than the part size go into parts (name, name_part2, ...), streamed by name, so every item keeps its number. Ensure the parts in order.'],
  fit: ['Finds the arms each top needs and makes its undershirt.',
    'Finds the arm (torso) each top needs, makes the undershirt (T-shirt and button-up) shaped for each top that needs one, and picks the torso again with the shirt on. This is the heaviest step: hours on a full server, at the load set under Settings. Everything comes from your own game and packs: the first run reads the game\'s arms, tops, undershirts and skeleton into the output folder (a few minutes, and again only when the game folder, packs or build change). Male tops for now; female follows.'],
  gloves: ['Turns every glove into one item that fits over any arm.',
    'Every glove becomes one item of its own (in the decals slot), worn over whatever arm the top has. One per design, not one per arm style. Gloves sit flush on the hand and use the game\'s decal drawing, so the skin under them does not show through. Costume hands with fewer fingers than a hand are left out and noted under Problems.'],
  pictures: ['A studio picture of every item, for the wardrobe and the items.',
    'A studio picture of every item on a grey mannequin, cut to the category (tops: neck to knees; pants: with feet; shoes: below the knee; hats: the head), WebP with a clear background. Items whose picture fails are noted under Problems. The wardrobe menu and the items use them.'],
  items: ['Writes one inventory item per clothing item, with its picture.',
    'Writes the items for your server\'s base, one per clothing item (or per colour), each with its picture. Paste the items into your inventory and copy the pictures into its image folder; the Export step puts both into the server folder with a short how-to.'],
  export: ['Puts everything your server needs into one folder.',
    'Puts everything a server needs into one folder: the optimised clothing, the shirts, arms and gloves, the wardrobe menu with its pictures, and the items. Pieces removed in the Library are left out. Copy the resources folder into your server and add the ensure lines it writes.'],
};
const step = k => ({ lead: STEP_TEXT[k][0], how: STEP_TEXT[k][1] });

const RENDER = {
  library: p => LIB.render(p),
  problems: p => LIB.renderProblems(p),

  async project(p) {
    const body = el('div', 'page-body'); p.appendChild(body);
    if (SYSINFO.ok === false) body.appendChild(systemBanner(SYSINFO.problems || []));
    const lead = el('p', 'lead', 'Where your game, your packs and the results are. '); const g = el('button', 'link', 'Open the setup guide'); g.onclick = () => openGuide(); lead.appendChild(g); body.appendChild(lead);
    const cards = el('div', 'cards'); body.appendChild(cards);

    const c = card('Folders');
    c.appendChild(pathField('GTA V folder', 'gta', { hint: 'Read only. Clothing models and pictures are made from your own game files; nothing of Rockstar ships with the app.' }));
    c.appendChild(pathField('Output folder', 'output', { held: true, onPick: () => freshProject().then(render), hint: 'Every step writes here. Your packs are only read.' }));
    cards.appendChild(c);

    const gm = card('Game');
    gm.appendChild(field('Game build the server enforces', dropdown(BUILDS.map(([n, t]) => [n, n ? `${n} · ${t}` : t]), 'gameBuild'),
      'sv_enforceGameBuild in server.cfg. It decides which Rockstar DLC clothing exists and so the drawable numbers.'));
    gm.appendChild(field('Clothing for', seg([['both', 'Male and female'], ['m', 'Male'], ['f', 'Female']], '_genders', v => { S.genders = { m: v !== 'f', f: v !== 'm' }; save(); }, true)));
    cards.appendChild(gm);

    const add = btn('Add packs', 'plus', async () => { const r = await call('pickFolder', { title: 'Clothing pack folders', many: true, start: S.packs[S.packs.length - 1] || '' }); for (const x of r || []) if (!S.packs.includes(x)) S.packs.push(x); save(); render(); }, 'small');
    const pk = card('Clothing packs, in server order', add); pk.classList.add('wide');
    pk.appendChild(packRows(S.packs, () => { save(); render(); }, { order: true }));
    pk.appendChild(note('Drag to change the order: it decides the item numbers players see. Only packs that start one right after another on the server can be combined (a clothing resource between them would shift numbers).'));
    cards.appendChild(pk);

    const pj = card('Project');
    pj.appendChild(note('One project per server: its folders, settings and results. Switch any time; nothing is lost.'));
    const names = (await call('listProjects')) || [];
    if (!names.includes(NAME)) names.push(NAME);
    const taken = n => names.some(x => x.toLowerCase() === n.toLowerCase()), isThis = n => n.toLowerCase() === NAME.toLowerCase();
    const row = el('div', 'row');
    const dd = dropdown(names.sort().map(n => [n, n]), null, async n => {
      if (n === NAME) return;
      if (!held()) try { await openProject(n); save(); } catch (e) { toast(`Could not open ${n}: ${e.message}`, true); }
      render();
    }, NAME); dd.style.flex = '1'; dd.firstChild.disabled = !!job;
    const nb = btn('New project', 'plus', async () => {
      if (held()) return;
      let i = names.length + 1, n; do n = 'Project ' + i++; while (taken(n));
      if (saveT) await saveNow();
      S = DEFAULTS(); NAME = n; fillDefaults(); save(); await freshProject(); openGuide(); render();
    });
    nb.disabled = !!job;
    row.append(dd, nb); pj.appendChild(field('Open project', row));
    const ni = el('input', 'input'); ni.value = NAME; ni.disabled = !!job;
    ni.onchange = async () => {
      const n = ni.value.trim().replace(/[\\/:*?"<>|]/g, '_'), old = NAME, sameFile = isThis(n);
      if (!n || n === NAME || (taken(n) && !sameFile) || held()) { ni.value = NAME; return; }
      NAME = n;
      await call('saveSettings', { name: NAME, settings: S });
      if (!sameFile) await call('deleteProject', { name: old });
      render();
    };
    pj.appendChild(field('Project name', ni));
    cards.appendChild(pj);

    const ck = card('Ready to run?'); const box = el('div', 'checks'); ck.appendChild(box); cards.appendChild(ck);
    for (const x of await checks()) box.appendChild(el('div', x.s, `<i></i><span>${esc(x.text)}</span>`));
  },

  async merge(p) {
    const tab = mergeTab;
    const top = seg([['packs', 'Packs'], ['review', 'Review']], () => { }, v => { mergeTab = v; render(); }, false, tab);
    await stepPage(p, Object.assign(step('merge'), {
      top: [top],
      status: tab === 'packs' ? 'mergeapply' : null,
      options: tab === 'packs' ? c => {
        const add = S.merge.add || (S.merge.add = []);
        c.appendChild(field('Packs to add', packRows(add, () => { save(); render(); }, { empty: 'No packs to add yet.' })));
        c.appendChild(btn('Add packs', 'plus', async () => { const r = await call('pickFolder', { title: 'Packs to add', many: true, start: add[add.length - 1] || '' }); for (const x of r || []) if (!add.includes(x) && !S.packs.includes(x)) add.push(x); save(); render(); }));
        if (S.packs.length) {
          if (!S.merge.appendTo) S.merge.appendTo = S.packs[S.packs.length - 1];
          c.appendChild(field('New items go to the end of', dropdown(S.packs.map(x => [x, x.split(/[\\/]/).pop()]), 'merge.appendTo'),
            'Your last clothing pack. Only its end grows, so no item number of yours changes. A kind of item that a later pack also has goes into a new collection at the very end instead.'));
        }
        c.appendChild(toggle('Use the merged packs in the next steps', 'Analyse, Optimise and the rest work on your packs with the added items', 'merge.on'));
      } : null,
      after: tab === 'review' ? b => mergeReview(b) : null,
      foot: [runBtn('mergeplan', 'Compare', ''), runBtn('mergeapply', 'Add to my packs'), btn('Open output', 'open', () => call('openPath', { path: OUT.merge() }))],
    }));
  },

  async analyse(p) {
    await stepPage(p, Object.assign(step('analyse'), {
      status: 'analyse',
      async last(r) {
        const t = S.output ? await call('readText', { path: join(OUT.analyse(), 'analyse.json') }) : null;
        if (!t) { const err = (S.status.analyse || {}).err; r.appendChild(err ? errorRow(err) : note('No analysis yet.')); return; }
        let a = {}; try { a = JSON.parse(t); } catch { }
        const box = el('div', 'checks');
        const bodies = a.collectionsPerBody || {};
        for (const [ped, n] of Object.entries(bodies)) box.appendChild(el('div', n > (a.maxCollections || 10) ? 'bad' : n > 8 ? 'warn' : 'ok', `<i></i><span>${esc(ped.startsWith('mp_f') ? 'Female' : 'Male')}: ${n} add-on collections (limit ${a.maxCollections || 10})</span>`));
        for (const res of a.resources || []) if (res.parts > 1) box.appendChild(el('div', 'warn', `<i></i><span>${esc(res.Name)}: ${(res.bytes / 1073741824).toFixed(1)} GB in one resource, starts slowly. ${partGB() > 0 ? `Optimise parcels it into ${res.parts} resources.` : `Recommended: turn on Split big resources into parts (${res.parts} parts).`}</span>`));
        for (const res of a.resources || []) if (res.alternates) box.appendChild(el('div', res.alternates > 512 ? 'bad' : 'ok', `<i></i><span>${esc(res.Name)}: ${res.alternates} alternate variations (game limit 512 per pack)</span>`));
        box.appendChild(el('div', '', `<i></i><span>${(a.files || 0).toLocaleString()} clothing files, ${((a.bytes || 0) / 1073741824).toFixed(1)} GB</span>`));
        r.appendChild(box);
        const names = Object.fromEntries(KINDS); const items = a.items || {};
        for (const g of ['m', 'f']) {
          const m = items[g] || {}; const keys = Object.keys(m).sort((x, y) => m[y] - m[x]); if (!keys.length) continue;
          const row = el('div', 'row');
          row.appendChild(txt(el('span', 'label'), g === 'm' ? 'Male items' : 'Female items'));
          for (const k of keys) row.appendChild(txt(el('span', 'chip sm'), `${names[k] || k} ${m[k]}`));
          r.appendChild(row);
        }
        const o = el('button', 'link', `${a.flags || 0} notes and ${LIB.openCount()} pieces that need your answer: open Problems`); o.onclick = () => go('problems'); r.appendChild(o);
      },
      options: c => c.appendChild(field('Most add-on collections per body', Object.assign(input('analyse.maxCollections', 'number'), { className: 'input short' }), 'Too many add-on collections on one body crash players while they load in. Keep it at 10 or lower.')),
      foot: [runBtn('analyse', 'Analyse packs')],
    }));
  },

  async optimise(p) {
    const pb = btn('Parcel again', 'play', () => runSteps(['parcel'])); pb.disabled = !!job; pb.title = 'Split the optimised resources with the part size under More options, without optimising again';
    await stepPage(p, Object.assign(step('optimise'), {
      status: 'optimise',
      options: c => {
        c.appendChild(toggle('Combine packs', 'Merge neighbouring collections into as few as possible. Off: every pack keeps its name and numbers, only compressed and fixed', 'optimise.combine', () => render()));
        const g = el('div', 'grid2');
        g.appendChild(field('Largest texture', dropdown([[0, 'Any size', 'keep every texture as big as it is'], [4096, '4096 px'], [2048, '2048 px'], [1024, '1024 px'], [512, '512 px']], 'optimise.maxTexture')));
        g.appendChild(field('Compression', dropdown([['off', 'Off', 'formats kept'], ['light', 'Light', 'uncompressed textures to BC7, no visible change'], ['balanced', 'Balanced', 'light + DXT5 without alpha to DXT1'], ['small', 'Small', 'everything DXT1 (DXT5 where alpha is used)']], 'optimise.compression')));
        c.appendChild(g);
      },
      more: m => {
        if (S.optimise.combine) m.appendChild(field('Name of the combined resource', input('optimise.outName', 'text', 'purefx_clothes')));
        m.appendChild(field('Split big resources into parts', dropdown([[5, '5 GB parts', 'recommended'], [2, '2 GB parts'], [1, '1 GB parts'], [0, 'Off', 'big packs start slowly']], 'optimise.partGB')));
        m.appendChild(toggle('Split big model parts', 'Parts over 65535 indices draw only partly in game', 'optimise.fixParts'));
        m.appendChild(toggle('Fix cloth stuck to the arm', 'Pieces (badges, zip pulls, hems) weighted to an arm bone spike out when the arm moves; they take the weights of the cloth around them', 'optimise.fixWeights'));
        m.appendChild(toggle('Add missing mip levels', 'Textures without mips flicker and cost streaming', 'optimise.fixMipmaps'));
        m.appendChild(field('Most drawables per collection', Object.assign(input('optimise.maxPerCollection', 'number'), { className: 'input short' })));
      },
      foot: [btn('Open output', 'open', () => call('openPath', { path: OUT.optimised() })), pb, runBtn('optimise', 'Optimise packs')],
    }));
  },

  async fit(p) {
    await stepPage(p, Object.assign(step('fit'), {
      status: 'fit',
      options: c => {
        c.appendChild(toggle('Include in Run everything', 'Off by default: run it when tops changed', 'fit.on'));
        c.appendChild(toggle('Only tops that are new or changed', 'Off: every top is made again', 'fit.onlyNew'));
        c.appendChild(toggle('Export along the way', `A working server after the GTA tops and after every ${+S.fit.chunkSize === 1 ? 'top' : (+S.fit.chunkSize || 50) + ' tops'}`, 'fit.chunks'));
      },
      more: m => {
        const g2 = el('div', 'grid2');
        g2.appendChild(field('Open chest from (pixels)', input('fit.openChest', 'number'), 'A top gets an undershirt when this much of the shirt\'s chest shows. Lower = more tops get one.'));
        g2.appendChild(field('Optional T-shirt from (pixels)', input('fit.optionalChest', 'number'), 'Tops with a small V at the neck get an optional T-shirt.'));
        m.appendChild(g2);
        m.appendChild(field('Tops per export', Object.assign(input('fit.chunkSize', 'number'), { className: 'input short' })));
        m.appendChild(field('Only these tops', input('fit.only', 'text', 'm:base:4, m:purefx_clothes_m1:5'), 'Leave empty for every top. Keys as in Problems, Notes (gender:collection:number).'));
        m.appendChild(field('Skip these torsos (older fitted arms already in your packs)', input('fit.skipTorsos', 'text', 'my_pack_f1:0-240'), 'Collection and number range, comma between several. Leave empty to skip none.'));
        m.appendChild(toggle('Use my own engine job file', 'Advanced: run a job file you wrote instead', 'fit.custom', () => render()));
        if (S.fit.custom) m.appendChild(pathField('Engine job file', 'fit.pipeline', { file: true, ext: ['json'], extName: 'Job file' }));
      },
      foot: [runBtn('fit', 'Make shirts and arms')],
    }));
  },

  async gloves(p) {
    await stepPage(p, Object.assign(step('gloves'), {
      status: 'gloves',
      options: c => {
        c.appendChild(field('Extra arm folders to export', packRows(S.gloves.arms || (S.gloves.arms = []), () => { save(); render(); }, { empty: 'None. Gloves are always fitted to Rockstar\'s arm shapes; folders added here are only copied into the server folder.' })));
        c.appendChild(btn('Add arm folders', 'plus', async () => { const r = await call('pickFolder', { title: 'Arm stream folders', many: true }); for (const x of r || []) if (!S.gloves.arms.includes(x)) S.gloves.arms.push(x); save(); render(); }));
      },
      more: m => {
        m.appendChild(pathField('Glove list from the engine', 'gloves.list', { file: true, ext: ['json'], extName: 'Glove list' }));
        m.appendChild(pathField('Collection template (.ymt)', 'gloves.template', { file: true, ext: ['ymt'], extName: 'YMT' }));
        m.appendChild(pathField('Shirt resource to add the gloves to', 'gloves.shirts', { hint: 'purefx_shirts from the shirts and arms step. The gloves go into its collections.' }));
      },
      foot: [runBtn('gloves', 'Make glove layers')],
    }));
  },

  async pictures(p) {
    await stepPage(p, Object.assign(step('pictures'), {
      status: 'pictures',
      async last(r) {
        const grid = el('div', 'pics'); let shown = 0;
        for (const g2 of ['m', 'f']) {
          const t = S.output ? await call('readText', { path: join(OUT.pictures(), `pictures_${g2}.json`) }) : null; if (!t) continue;
          let rows = []; try { rows = JSON.parse(t); } catch { }
          for (const x of rows.slice(-12)) { const d = el('div', 'pic'); d.style.backgroundImage = `url("${fileUrl(join(OUT.pictures(), x.file))}")`; d.appendChild(txt(el('span'), `${x.gender} ${x.component} #${x.global ?? x.drawable}`)); grid.appendChild(d); shown++; }
        }
        const perr = (S.status.pictures || {}).err;
        r.appendChild(shown ? grid : perr ? errorRow(perr) : note('No pictures yet. They show here after the first run.'));
      },
      options: c => {
        const g = el('div', 'grid2');
        g.appendChild(field('Colours', seg([['first', 'First colour'], ['all', 'Every colour']], 'pictures.colours', null, true)));
        g.appendChild(field('Size', seg([[256, '256'], [512, '512'], [1024, '1024']], 'pictures.size', null, true)));
        c.appendChild(g);
      },
      more: m => {
        m.appendChild(field('Quality', slider('pictures.quality', 50, 100, 1, v => v === 100 ? 'Lossless' : v)));
        m.appendChild(toggle('Redo every picture', 'Off: pictures already made are kept, so a stopped run carries on where it was', 'pictures.redo'));
        m.appendChild(toggle('Rockstar\'s own clothing too', 'Pictures for the game items, not only your packs', 'pictures.vanilla'));
        const kf = el('div', 'field'); kf.appendChild(txt(el('span', 'label'), 'Categories (none picked = all)'));
        const kr = el('div', 'row');
        for (const [k, l] of KINDS) { const on = (S.pictures.kinds || []).includes(k); const ch = el('button', 'chip sm' + (on ? ' on' : ''), esc(l)); ch.onclick = () => { const ks = S.pictures.kinds || (S.pictures.kinds = []); const i = ks.indexOf(k); if (i >= 0) ks.splice(i, 1); else ks.push(k); save(); ch.classList.toggle('on'); }; kr.appendChild(ch); }
        kf.appendChild(kr); m.appendChild(kf);
      },
      foot: [btn('Open pictures', 'open', () => call('openPath', { path: OUT.pictures() })), runBtn('pictures', 'Take pictures')],
    }));
  },

  async items(p) {
    await stepPage(p, Object.assign(step('items'), {
      status: 'items',
      options: c => {
        const g = el('div', 'grid2');
        g.appendChild(field('Framework', dropdown(FRAMEWORKS, 'items.framework', frameworkPicked)));
        g.appendChild(field('Inventory', dropdown(INVENTORIES, 'items.inventory')));
        c.appendChild(g);
      },
      more: m => {
        const g = el('div', 'grid2');
        g.appendChild(field('Item name prefix', input('items.prefix', 'text', 'af'), 'Names look like af_m_jbib_1234 (gender, category, drawable number).'));
        g.appendChild(field('Weight (grams)', input('items.weight', 'number')));
        m.appendChild(g);
        m.appendChild(toggle('One item per colour', 'Off: one item per model, colours chosen in the wardrobe', 'items.perColour'));
      },
      foot: [runBtn('items', 'Write items')],
    }));
  },

  async export(p) {
    await stepPage(p, Object.assign(step('export'), {
      status: 'export',
      last: exportResult,
      options: c => {
        c.appendChild(field('GTA V version of the server', seg([['legacy', 'Legacy'], ['enhanced', 'Enhanced'], ['both', 'Both']], 'export.target', () => render()),
          'Enhanced is not tested: no one has run a PureFX export on a GTA V Enhanced server yet.'));
        if (enhancedTarget() && +S.gameBuild && +S.gameBuild !== NEWEST_BUILD) c.appendChild(note(`Enhanced servers run only the newest game build (${NEWEST_BUILD}). Set the game build on the Project page to ${NEWEST_BUILD}, or piece numbers can differ on Enhanced.`));
        c.appendChild(field('Folder name in resources', input('export.folder', 'text', '[purefx]')));
        c.appendChild(field('Character creator', dropdown(CREATORS, 'export.creator')));
        for (const [k, label, opts] of MENUS) c.appendChild(field(label, menuPick(k, opts)));
        c.appendChild(toggle('Save disk space: link unchanged files', 'A linked file is the same file as the one in your pack; other programs that change it change your pack too.', 'export.link'));
        c.appendChild(note('Keep this project\'s output folder, work folders included. The next export needs them to keep every piece, shirt and torso at its number.'));
      },
      more: m => {
        const tg = el('div', 'grid2');
        tg.appendChild(field('Menu picture size', seg([[192, '192'], [256, '256'], [384, '384'], [512, '512']], 'export.thumbSize', null, true), 'Every player downloads the menu pictures; 256 is about a fifth of the full size.'));
        tg.appendChild(field('Menu picture quality', slider('export.thumbQuality', 40, 95, 1, v => v)));
        m.appendChild(tg);
        m.appendChild(pathField('Wardrobe menu resource', 'export.wardrobe', { hint: 'purefx_wardrobe: our clothing menu that puts on the matching arm and shirt by itself.' }));
      },
      foot: [...(S.export.target !== 'enhanced' ? [btn('Open server folder', 'open', () => call('openPath', { path: OUT.server() }))] : []),
        ...(enhancedTarget() ? [btn('Open Enhanced folder', 'open', () => call('openPath', { path: OUT.serverEnhanced() }))] : []), runBtn('export', 'Build server folder')],
    }));
  },

  settings(p) {
    const body = el('div', 'page-body'); p.appendChild(body);
    const cards = el('div', 'cards'); body.appendChild(cards);
    const l = card('How hard the computer works');
    l.appendChild(slider('load', 0.1, 1, 0.05, v => Math.round(v * 100) + '%'));
    l.appendChild(txt(el('span', 'hint'), `The share of your processor the engine may use in total, its helpers included. ${ENV ? ENV.cores : '?'} processor threads on this computer; 70% leaves room for other programs.`));
    cards.appendChild(l);
    const ad = card('Adding clothing');
    ad.appendChild(field('Same piece again', seg([['ask', 'Ask me'], ['skip', 'Skip'], ['add', 'Add anyway']], 'add.same')));
    ad.appendChild(field('Same model, other colours', seg([['ask', 'Ask me'], ['merge', 'Merge'], ['separate', 'Keep separate']], 'add.colours')));
    cards.appendChild(ad);
    const up = card('Updates');
    up.appendChild(toggle('Check for updates when PureFX starts', 'Asks GitHub for the newest version number. Nothing about you or your packs is sent.', 'updates.check'));
    const ur = el('div', 'row'); ur.appendChild(btn('Check now', null, () => checkUpdates(true)));
    const um = txt(el('span', 'hint'), UPD.msg); um.id = 'updMsg'; ur.appendChild(um); up.appendChild(ur);
    cards.appendChild(up);
    const rn = card('While a step runs');
    rn.appendChild(toggle('Pause while GTA V or FiveM runs', 'Also while another program fills the screen. The step continues when it closes.', 'run.autoPause'));
    rn.appendChild(toggle('Run all answers what Analyse is sure of', 'Wrong slots, duplicates, empty pieces, shorts without legs and job clothing get Analyse\'s suggestion; Problems shows the rest, and Undo there takes an answer back.', 'run.answerSure'));
    cards.appendChild(rn);
    const a = card('Advanced'); a.classList.add('wide');
    a.appendChild(more('settings', m => {
      m.appendChild(pathField('Engine', 'engine', { file: true, ext: ['exe'], extName: 'Program', hint: 'The program that does the work (purefx-engine.exe). It ships next to the app in the engine folder.' }));
      m.appendChild(pathField('Mannequin poses, male', 'pictures.posesM', { file: true, ext: ['json'], extName: 'Poses' }));
      m.appendChild(pathField('Mannequin poses, female', 'pictures.posesF', { file: true, ext: ['json'], extName: 'Poses' }));
      m.appendChild(note(`Settings are kept in ${ENV ? ENV.dataDir : ''}.`));
    }));
    cards.appendChild(a);
  },

  about(p) {
    const body = el('div', 'page-body'); p.appendChild(body);
    const top = el('div', 'about-top'); top.appendChild(document.querySelector('.brand .wordmark').cloneNode(true)); top.appendChild(txt(el('span', 'muted'), `Version ${ENV ? ENV.version : ''}`)); body.appendChild(top);
    const cards = el('div', 'cards'); body.appendChild(cards);
    const links = card('Links'), list = el('div', 'links'); links.appendChild(list);
    for (const k of ['discord', 'web']) { const b = el('button', '', `${ic(k)}<span>${esc(LINK[k][1])}</span><span>${esc(LINK[k][2])}</span>${ic('open')}`); b.onclick = () => openLink(k); list.appendChild(b); }
    links.appendChild(note('Help, updates and new releases are on the Discord.'));
    cards.appendChild(links);
    const lic = card('License');
    lic.appendChild(note('GPL-3.0. Free on any server. You may change and share it, as long as the source code stays public under GPL-3.0.'));
    lic.appendChild(note('The PureFX name and logo are not covered by the license.'));
    cards.appendChild(lic);
    const cr = card('Credits'); cr.classList.add('wide');
    const cw = el('div', 'links'), cwb = el('button', '', `${ic('web')}<span>CodeWalker</span><span>by dexyfex, reads and writes GTA V files. Included with the author's permission.</span>${ic('open')}`);
    cwb.onclick = () => openLink('codewalker'); cw.appendChild(cwb); cr.appendChild(cw);
    cr.appendChild(el('div', 'credits', [['SharpCompress', 'Adam Hathcock · MIT · opens zip, rar and 7z'], ['ox_inventory', 'Overextended · GPL-3.0'], ['illenium-appearance', 'iLLeniumStudios · MIT'], ['DirectXTex texconv', 'Microsoft · MIT'], ['tao and wry', 'Tauri · MIT or Apache-2.0']]
      .map(([a2, b]) => `<div><b>${esc(a2)}</b><span>${esc(b)}</span></div>`).join('')));
    cards.appendChild(cr);
    body.appendChild(note('Not affiliated with or endorsed by Rockstar Games, Take-Two Interactive or Cfx.re. GTA V and FiveM are their trademarks.'));
  },
};
let mergeTab = 'packs';

// ---- the Export page's last run: the check before export (what moves, what players would lose), then what it did
const count = (n, one, many = one + 's') => `${n.toLocaleString()} ${n === 1 ? one : many}`;
const pieceOf = id => { const k = id.split('#')[1].replace(/>.*$/, ''); const n = LIB.nameOfKey(k); return n ? `${n} (${k})` : k; };
async function exportResult(c) {
  const st = (S.status || {}).export, waiting = !!(exportCheck && exportCheck.needsYes && !exportCheck.confirmed);
  if (st && !st.ok && st.err && !waiting) c.appendChild(errorRow(st.err));
  if (st && st.ok && !S.communityHint) c.appendChild(communityHint());
  const ck = exportCheck || lastExport || (st && st.ok ? { diff: await readJson(join(OUT.check(), 'layout_diff.json')), skipped: ((await readJson(join(OUT.applied(), 'apply_report.json'))) || {}).skipped || [] } : null);
  if (!ck || !ck.diff) { if (!st) c.appendChild(note('Not run yet.')); return; }
  const d = ck.diff, rows = el('div', 'checks'); c.appendChild(rows);
  const row = (cls, text) => rows.appendChild(el('div', cls, `<i></i><span>${esc(text)}</span>`));
  if (waiting) row('warn', 'Nothing was exported yet. Look through the changes below, then export or cancel.');
  const one = (n, a, b) => n === 1 ? a : b;
  const emptied = owned(d.emptied), missing = owned(d.missing), unused = [...d.emptied, ...d.missing].filter(isPicked);
  if (emptied.length) row('bad', `${count(emptied.length, 'piece')} that players own would show nothing: the files are gone from your packs.`);
  if (missing.length) row('bad', `${count(missing.length, 'piece')} ${one(missing.length, 'loses its', 'lose their')} place: the collection or number no longer exists.`);
  if (unused.length) row('ok', `${count(unused.length, 'arm or undershirt', 'arms and undershirts')} PureFX made ${one(unused.length, 'is', 'are')} no longer worn with any top. The wardrobe picks the new ones.`);
  if (d.first) row('ok', 'First export: every piece gets its number now, and later exports keep it.');
  else if (moving(d)) row('warn', `${count(moving(d), 'piece')} ${one(moving(d), 'moves', 'move')} to a new number. Players' items, worn clothes and saved outfits move with ${one(moving(d), 'it', 'them')} once, the next time the server starts with no players online.`);
  else row('ok', '0 pieces move.');
  if (!d.first && d.added) row('ok', `${count(d.added, 'new piece')}, added at the end.`);
  if (!d.first && !S.optimise.combine) row('warn', 'PureFX can\'t prevent moves here, only report them.');
  if (d.shifted) row('warn', `${count(d.shifted, 'piece')} ${one(d.shifted, 'keeps its', 'keep their')} number in PureFX, but ${one(d.shifted, 'its', 'their')} number in the whole game changes. Outfits saved by other scripts may show other clothes.`);
  if (d.gameBuildChanged) row('warn', 'The game build changed since the last export.');
  if (ck.moved) row('ok', `${count(ck.moved, 'piece')} got new files from ${one(ck.moved, 'its', 'their')} creator. Your Library changes moved to the new version.`);
  if (ck.skipped.length) row('warn', `${count(ck.skipped.length, 'Library change')} could not be made.`);
  const list = (title, items) => { if (!items.length) return; c.appendChild(txt(el('span', 'label'), title)); const l = el('div', 'checks scrollbox'); for (const t of items) l.appendChild(txt(el('div'), t)); c.appendChild(l); };
  list('Would show nothing', emptied.map(pieceOf));
  list('Lose their place', missing.map(pieceOf));
  list('No longer worn', unused.map(pieceOf));
  const who = m => m.g === 'f' ? 'female' : 'male';
  list('Move', [...d.moves.map(m => `${LIB.slotName(m.slot)}, ${who(m)}: ${m.from[0]} ${m.from[1]} → ${m.to[0]} ${m.to[1]}`),
    ...(d.slotMoves || []).map(m => `${LIB.slotName(m.slot)} → ${LIB.slotName(m.toSlot)}, ${who(m)}: ${m.from[0]} ${m.from[1]} → ${m.to[0]} ${m.to[1]}`)]);
  list('Not made', ck.skipped.map(s => `${LIB.nameOfKey(s.key) || s.key}: ${s.reason}`));
  const en = !waiting && enhancedTarget() && st && st.ok ? await readJson(join(OUT.serverEnhanced(), 'enhanced_report.json')) : null;
  if (en) {
    row('warn', `Enhanced copy: ${count(en.converted, 'file')} converted. Not tested: no one has run it on a GTA V Enhanced server yet.`);
    if (en.problems.length) row('bad', `${count(en.problems.length, 'file')} left out of the Enhanced copy: ${one(en.problems.length, 'it shows', 'they show')} nothing there.`);
    list('Left out of the Enhanced copy', en.problems.map(p => `${p.file}: ${p.reason}`));
    list('Changed for Enhanced', [...en.fixed.map(f => `${f.file}: ${f.done}`), ...en.notes.map(n => `${n.file}: ${n.reason}`)]);
  }
  if (waiting) {
    const r = el('div', 'row');
    r.appendChild(btn('Export anyway', 'play', exportAnyway, 'primary'));
    r.appendChild(btn('Cancel', null, () => { exportCheck = null; dock('', 'Export cancelled', 'Nothing was exported', 0, ''); render(); }));
    c.appendChild(r);
  }
}

// the export of the check on screen, after the yes: with the rest of its run when that waits at the export
async function exportAnyway() {
  if (RUN.going || !exportCheck) return;
  exportCheck.confirmed = true;
  const next = nextStep();
  await (next && stepBase(next) === 'export' ? continueRun() : runSteps(['export']));
  if (exportCheck) exportCheck.confirmed = false;
}

// ---- merge review: one row per item of the added packs, its colours next to the matching item of yours
const MERGE_ACT = { skip: ['Leave out', 'not added'], colours: ['Add colours to my item', 'after its last colour, same number'], newonly: ['New item, new colours only', 'at the end of your last pack'], new: ['New item, every colour', 'at the end of your last pack'] };
const MERGE_KIND = { duplicate: 'Same as yours', colours: 'New colours', similar: 'Similar model', new: 'New', broken: 'No model' };
let mergeFilter = 'look', mergeQ = '', mergeSaveT = 0;
function itemName(key) {
  if (!key) return '';
  const [ped, coll, pre, idx] = key.split('|'); const names = Object.fromEntries(KINDS);
  return `${ped.startsWith('mp_f') ? 'F' : 'M'} ${coll} ${names[pre] || pre} #${idx}`;
}
async function mergeReview(p) {
  const t = S.output ? await call('readText', { path: join(OUT.merge(), 'merge_plan.json') }) : null;
  const r = card('What happens to each item'); p.appendChild(r);
  if (!t) { r.appendChild(txt(el('div', 'empty-box'), 'Compare the packs to see the list.')); return; }
  let plan = null; try { plan = JSON.parse(t); } catch { }
  if (!plan) { r.appendChild(txt(el('div', 'empty-box'), 'The comparison file could not be read.')); return; }
  const items = plan.Items || [];
  const savePlan = () => { clearTimeout(mergeSaveT); mergeSaveT = setTimeout(() => call('writeText', { path: join(OUT.merge(), 'merge_plan.json'), text: JSON.stringify(plan, null, 2) }).catch(e => toast('Could not save the list: ' + e.message, true)), 300); };
  const sum = el('div', 'row'); r.appendChild(sum);
  const drawSum = () => {
    sum.innerHTML = '';
    const by = f => items.reduce((m, i) => (m[f(i)] = (m[f(i)] || 0) + 1, m), {});
    const k = by(i => i.Kind), a = by(i => i.Action);
    for (const [x, n] of Object.entries(k)) sum.appendChild(txt(el('span', 'chip sm'), `${MERGE_KIND[x] || x} ${n}`));
    sum.appendChild(txt(el('span', 'muted'), 'then'));
    for (const [x, n] of Object.entries(a)) sum.appendChild(txt(el('span', 'chip sm'), `${MERGE_ACT[x] ? MERGE_ACT[x][0] : x} ${n}`));
  };
  drawSum();
  const tools = el('div', 'tools'); r.appendChild(tools);
  const sr = el('label', 'search', ic('search')); const q = el('input', 'input'); q.placeholder = 'Search items'; q.value = mergeQ; sr.appendChild(q); tools.appendChild(sr);
  const chips = el('div', 'row'); tools.appendChild(chips);
  const F = [['look', 'Need a look'], ['colours', 'New colours'], ['similar', 'Similar'], ['new', 'New'], ['duplicate', 'Same as yours'], ['all', 'All']];
  const count = el('span', 'muted num'); tools.appendChild(count);
  const bulk = el('div', 'row'); r.appendChild(bulk);
  const box = el('div', 'mlist'); r.appendChild(box);
  const pic = f => f ? `url("${fileUrl(join(OUT.merge(), 'merge_pics', f))}")` : '';
  const shown = () => { const s = q.value.trim().toLowerCase(); return items.filter(i => (mergeFilter === 'all' || (mergeFilter === 'look' ? (i.Kind === 'colours' || i.Kind === 'similar') : i.Kind === mergeFilter)) && (!s || (itemName(i.Key) + ' ' + itemName(i.Match) + ' ' + (i.Note || '')).toLowerCase().includes(s))); };
  const optsFor = i => (i.Kind === 'colours' ? ['colours', 'newonly', 'new', 'skip'] : i.Kind === 'duplicate' ? ['skip', 'new'] : ['new', 'skip']).map(k => [k, MERGE_ACT[k][0], MERGE_ACT[k][1]]);
  const draw = () => {
    chips.innerHTML = ''; for (const [k, l] of F) { const ch = el('button', 'chip' + (mergeFilter === k ? ' on' : ''), l); ch.onclick = () => { mergeFilter = k; draw(); }; chips.appendChild(ch); }
    mergeQ = q.value; const list = shown(); txt(count, `${list.length} of ${items.length}`);
    bulk.innerHTML = '';
    if (list.length) {
      bulk.appendChild(txt(el('span', 'label'), 'Every item shown:'));
      const acts = [...new Set(list.flatMap(i => optsFor(i).map(o => o[0])))];
      for (const a of acts) { const b = el('button', 'btn small', esc(MERGE_ACT[a][0])); b.onclick = () => { for (const i of list) if (optsFor(i).some(o => o[0] === a)) i.Action = a; savePlan(); drawSum(); draw(); }; bulk.appendChild(b); }
    }
    box.innerHTML = '';
    for (const i of list.slice(0, 250)) {
      const row = el('div', 'mi');
      const mine = el('div', 'sws'); for (const c of i.Colours || []) { const s = el('div', 'sw' + (c.Match ? ' have' : ' fresh')); s.style.backgroundImage = pic(c.Pic); s.appendChild(txt(el('b'), c.Match ? `${c.L}=${c.Match}` : c.L)); s.title = c.Match ? `colour ${c.L} is your colour ${c.Match}` : `colour ${c.L} is new`; mine.appendChild(s); }
      const theirs = el('div', 'sws'); (i.MatchPics || []).forEach((f, n) => { const s = el('div', 'sw'); s.style.backgroundImage = pic(f); s.appendChild(txt(el('b'), String.fromCharCode(97 + n))); theirs.appendChild(s); });
      const tx = el('div', 'mt'); tx.appendChild(txt(el('div', 'k'), itemName(i.Key)));
      tx.appendChild(txt(el('div', 'r'), `${MERGE_KIND[i.Kind] || i.Kind}${i.Match ? ' · yours: ' + itemName(i.Match) + ` (${i.MatchColours} colours)` : ''}${i.Note ? ' · ' + i.Note : ''}`));
      row.append(tx, mine, theirs.childNodes.length ? theirs : el('div', 'sws none'), dropdown(optsFor(i), null, v => { i.Action = v; savePlan(); drawSum(); }, i.Action));
      box.appendChild(row);
    }
    if (list.length > 250) box.appendChild(txt(el('div', 'empty-box'), `${list.length - 250} more: search to narrow the list.`));
    if (!list.length) box.appendChild(txt(el('div', 'empty-box'), 'Nothing here.'));
  };
  q.oninput = draw; draw();
}

async function loadFlags() {
  const out = [];
  const add = (src, rows, picBase) => { for (const f of rows || []) { let pic = null; const m = /^([mf]):([^:]*):([a-z_]+):(\d+)$/.exec(f.key || ''); if (m && picBase) pic = join(picBase, m[1], m[2] || 'base', `${m[3]}_${String(m[4]).padStart(3, '0')}_a.webp`); out.push({ src, key: f.key || '', reason: f.reason || '', result: f.result, pic }); } };
  const parse = t => { try { const j = JSON.parse(t); return Array.isArray(j) ? j : (j.flags || j.items || []); } catch { return []; } };
  if (!S.output) return out;
  const t0 = await call('readText', { path: join(OUT.analyse(), 'flags.json') }); if (t0) add('analyse', parse(t0), null);
  const tm = await call('readText', { path: join(OUT.merge(), 'flags.json') }); if (tm) add('merge', parse(tm), null);
  const ti = await call('readText', { path: join(OUT.added(), 'import_report.json') }); if (ti) add('import', LIB.importNotes(ti), null);
  const t1 = await call('readText', { path: OUT.flags() }); if (t1) add('optimise', parse(t1), OUT.pictures());
  for (const g of ['m', 'f']) { const t2 = await call('readText', { path: join(OUT.pictures(), `picture_flags_${g}.json`) }); if (t2) add('pictures', parse(t2), OUT.pictures()); }
  for (const g of ['m', 'f']) { const t2 = await call('readText', { path: join(OUT.pictures(), `glove_picture_flags_${g}.json`) }); if (t2) add('pictures', parse(t2), OUT.pictures()); }
  for (const g of ['m', 'f']) { const t3 = await call('readText', { path: join(OUT.gloves(g), 'flags.json') }); if (t3) add('gloves', parse(t3), null); }
  for (const g of ['m', 'f']) { const t4 = await call('readText', { path: join(OUT.fit(g), 'flags.json') }); if (t4) add('shirts', parse(t4), OUT.pictures()); }
  return out;
}

let renderSeq = 0;
async function render() {
  closeMenu(); closePop();
  const seq = ++renderSeq;
  txt($('title'), pageName(page));
  const p = $('page'); p.innerHTML = ''; p.scrollTop = 0; p.classList.remove('page-in'); void p.offsetWidth; p.classList.add('page-in');
  if (page !== 'library') LIB.closePanel(true);
  const box = el('div'); box.style.display = 'contents'; p.appendChild(box);
  try { await RENDER[page](box); } catch (e) { box.appendChild(errorRow(e.message)); }
  if (seq !== renderSeq) return;
  glideAll(p);
}

// ================================================================= search (Ctrl+K): pieces, screens, settings
const SETTINGS_INDEX = [['GTA V folder', 'project'], ['Output folder', 'project'], ['Game build', 'project'], ['Clothing packs', 'project'], ['Project name', 'project'],
  ['Combine packs', 'optimise'], ['Compression', 'optimise'], ['Largest texture', 'optimise'], ['Framework', 'items'], ['Inventory', 'items'], ['Character creator', 'export'],
  ['How hard the computer works', 'settings'], ['Engine', 'settings'], ['Mannequin poses', 'settings']];
let palHot = 0, palItems = [];
function openPalette() {
  if ($('palq')) return;
  const back = el('div', 'pal-back'); back.id = 'palBack'; back.onclick = closePalette;
  const pal = el('div', 'pal'); pal.id = 'pal';
  const q = el('input', 'input'); q.id = 'palq'; q.placeholder = 'Find a piece, a screen or a setting'; q.autocomplete = 'off';
  const list = el('div', 'pal-list'); list.id = 'palList';
  pal.append(q, list); $('app').append(back, pal);
  q.oninput = () => { palHot = 0; palRender(); };
  q.focus(); palRender();
}
function closePalette() { for (const id of ['pal', 'palBack']) { const n = $(id); if (n) n.remove(); } }
function palRender() {
  const q = $('palq').value.trim().toLowerCase();
  const pieces = q ? LIB.search(q).slice(0, 8).map(x => Object.assign({ t: 'Pieces' }, x)) : [];
  const screens = PAGES.filter(([, l]) => !q || l.toLowerCase().includes(q)).map(([k, l, g]) => ({ t: 'Screens', label: l, sub: g === 'step' ? 'Step' : '', go: () => go(k) }));
  const sets = q ? SETTINGS_INDEX.filter(([l]) => l.toLowerCase().includes(q)).map(([l, k]) => ({ t: 'Settings', label: l, sub: pageName(k), go: () => go(k) })) : [];
  palItems = [...pieces, ...screens, ...sets];
  palHot = Math.min(palHot, Math.max(0, palItems.length - 1));
  const box = $('palList'); box.innerHTML = '';
  let last = '';
  palItems.forEach((it, i) => {
    if (it.t !== last) { box.appendChild(txt(el('div', 'label'), it.t)); last = it.t; }
    const b = el('button', i === palHot ? 'hot' : '', `${it.pic ? `<i>${it.pic}</i>` : ''}<span><span></span>${it.sub ? '<small></small>' : ''}</span>`);
    txt(b.querySelector('span span'), it.label); if (it.sub) txt(b.querySelector('small'), it.sub);
    b.onclick = () => palPick(i);
    box.appendChild(b);
  });
  if (!palItems.length) box.appendChild(txt(el('div', 'pal-empty'), 'Nothing found.'));
  const hot = box.querySelector('.hot'); if (hot) hot.scrollIntoView({ block: 'nearest' });
}
function palPick(i) { const it = palItems[i]; if (!it) return; closePalette(); it.go(); }

// ================================================================= first-run guide
const GSTEPS = ['GTA V folder', 'Clothing packs', 'Output folder', 'Game build', 'Your server'];
let gstep = 0;
function openGuide() {
  closeGuide(); gstep = 0;
  const g = el('div', 'guide'); g.id = 'guide';
  const gd = el('div', 'gd'); g.appendChild(gd);
  const gs = el('nav', 'gs'); gs.appendChild(el('i', 'glide'));
  GSTEPS.forEach((l, i) => { const b = el('button', '', `<span class="no num">${i + 1}</span><span>${esc(l)}</span>`); b.onclick = () => guideTo(i); gs.appendChild(b); });
  const gm = el('div', 'gm'); gm.id = 'gm';
  gd.append(gs, gm);
  $('app').appendChild(g);
  txt($('title'), 'Setup guide');
  guideTo(0);
}
function closeGuide() { const g = $('guide'); if (g) { g.remove(); txt($('title'), pageName(page)); } }
async function guideTo(i) {
  const first = !$('gm').childNodes.length;
  gstep = Math.max(0, Math.min(GSTEPS.length - 1, i));
  const gs = document.querySelector('.gs');
  gs.querySelectorAll(':scope > button').forEach((b, j) => { b.classList.toggle('is-active', j === gstep); b.classList.toggle('done', j < gstep); });
  requestAnimationFrame(() => glide(gs, gs.querySelector(':scope > .is-active'), !first));
  const gm = $('gm'); gm.innerHTML = '';
  const body = el('div', 'gm-body'); gm.appendChild(body);
  const again = () => guideTo(gstep);
  const h = t => body.appendChild(txt(el('h2'), t));
  if (gstep === 0) {
    h('Where is GTA V?');
    body.appendChild(pathField('GTA V folder', 'gta', { onPick: again, hint: 'Only read, never changed. Pictures and arms are made from your own game files; nothing from the game ships with the app.' }));
    if (S.gta) { const [exe] = await call('exists', { paths: [join(S.gta, 'GTA5.exe')] }); body.appendChild(el('div', 'checks', `<div class="${exe ? 'ok' : 'warn'}"><i></i><span>${exe ? 'GTA5.exe found' : 'GTA5.exe is not in that folder: is it the game folder?'}</span></div>`)); }
  } else if (gstep === 1) {
    h('Add your clothing packs in server order');
    body.appendChild(packRows(S.packs, () => { save(); again(); }, { order: true }));
    body.appendChild(btn('Add packs', 'plus', async () => { const r = await call('pickFolder', { title: 'Clothing pack folders', many: true, start: S.packs[S.packs.length - 1] || '' }); for (const x of r || []) if (!S.packs.includes(x)) S.packs.push(x); save(); again(); }));
    body.appendChild(note('The order decides the item numbers players see. Only add packs you have the right to use.'));
  } else if (gstep === 2) {
    h('Where should the results go?');
    body.appendChild(pathField('Output folder', 'output', { held: true, onPick: () => freshProject().then(again), hint: 'Every step writes here. Your packs are only read.' }));
  } else if (gstep === 3) {
    h('Which game build does your server enforce?');
    body.appendChild(field('Game build', dropdown(BUILDS.map(([n, t]) => [n, n ? `${n} · ${t}` : t]), 'gameBuild'), 'sv_enforceGameBuild in server.cfg'));
  } else {
    h('Your server');
    const g = el('div', 'grid2');
    g.appendChild(field('Framework', dropdown(FRAMEWORKS, 'items.framework', frameworkPicked)));
    g.appendChild(field('Inventory', dropdown(INVENTORIES, 'items.inventory')));
    g.appendChild(field('Character creator', dropdown(CREATORS, 'export.creator')));
    body.appendChild(g);
  }
  const foot = el('div', 'gm-foot'); gm.appendChild(foot);
  foot.appendChild(btn('Set up by hand', null, () => { set('setupDone', true); closeGuide(); go('project'); }));
  const right = el('div', 'row'); foot.appendChild(right);
  if (gstep) right.appendChild(btn('Back', null, () => guideTo(gstep - 1)));
  if (gstep < GSTEPS.length - 1) right.appendChild(btn('Next', null, () => guideTo(gstep + 1), 'primary'));
  else { const r = btn('Run everything', 'play', () => { set('setupDone', true); closeGuide(); go('library'); runAll(); }, 'primary'); r.disabled = !!job; right.appendChild(r); }
  glideAll(gm);
}

// ================================================================= jobs
let job = null; const logLines = [];
function log(t, cls) { logLines.push(t); if (logLines.length > 4000) logLines.splice(0, logLines.length - 4000); if (!$('log').hidden) { const pre = $('logText'); pre.textContent = logLines.join('\n'); pre.scrollTop = pre.scrollHeight; } txt($('logInfo'), `${logLines.length} lines`); }
function dock(state, name, phase, p, eta) {
  const live = state === 'run' || state === 'pause';
  $('dot').className = 'dot ' + (state || ''); txt($('jobName'), name); txt($('jobPhase'), phase || '');
  $('barFill').style.setProperty('--p', p == null ? 0 : Math.max(0, Math.min(1, p))); txt($('jobEta'), eta || ''); $('btnCancel').hidden = !live;
  $('btnPause').hidden = !live; txt($('btnPause'), RUN.paused ? 'Continue' : 'Pause');
  $('btnResume').hidden = !(RUN.steps && (state === 'bad' || !state));
  $('btnReport').hidden = state !== 'bad'; $('bar').style.visibility = state === 'bad' ? 'hidden' : '';
  $('btnRunAll').disabled = live;
}
function onLine(d) {
  log(d.text);
  if (job && job.onText) job.onText(d.text);
  if (d.text === 'paused' || d.text === 'resumed') { if (job && d.text === 'paused' && RUN.paused) RUN.paused = 'on'; if (job) dockJob(); return; }
  const m = /progress:\s*(.+?)\s+(\d+)%(?:,\s*about\s+(\S+)\s+left)?/.exec(d.text);
  if (m && job) { job.p = +m[2] / 100; job.eta = m[3]; job.phase = `${job.sub || ''}${m[1]} ${m[2]}%`; dockJob(); }
  else if (job && d.text && !/^throttle:/.test(d.text) && d.text.length < 160) { job.phase = (job.sub || '') + d.text.replace(/^[a-z][a-z ]*:\s+/, ''); if (!RUN.paused) txt($('jobPhase'), job.phase); }
}

// ================================================================= the open run: Continue, Pause, keep-awake
// run.json lists the steps of the last run and the ones done; the engine keeps each step's own finished items. going:
// from the click that starts a run to its end, the moments between two steps included
const RUN = { going: false, steps: null, done: [], paused: '', auto: '', let: '', stopped: false, at: null };
const runFile = () => join(OUT.jobs(), 'run.json'), pauseFile = () => join(OUT.jobs(), 'pause');
const stepBase = s => s.split('@')[0], stepAt = s => s.includes('@') ? +s.split('@')[1] : null;
const nextStep = () => RUN.steps && RUN.steps.find(s => !RUN.done.includes(s));
// a run reads the open project until it ends, so the project and its output folder can't change under it
const held = () => { if (RUN.going) toast('Wait for the running step to finish, or stop it.', true); return RUN.going; };
const secsKey = s => stepAt(s) ? stepBase(s) + '@' : s;
// the chunk plan of the last run that exports along the way: chunks[0] the GTA tops and tops fitted before, then the
// other tops in groups; tops of the chunks after `fitted` stay hidden in every export until their chunk is fitted
let CHUNKS = null;
const chunkFile = () => join(OUT.jobs(), 'chunks.json');
const saveRun = () => call('writeText', { path: runFile(), text: JSON.stringify({ steps: RUN.steps, done: RUN.done }) });
const awake = on => call('keepAwake', { on }).catch(() => { });
function dockJob() {
  const i = RUN.steps ? Math.max(0, RUN.steps.indexOf(job.step)) : 0, n = RUN.steps ? RUN.steps.length : 1;
  const phase = RUN.paused === 'asked' ? 'Pausing…' : RUN.paused ? (RUN.auto ? `Paused while ${RUN.auto} runs` : 'Paused') : job.phase || '';
  dock(RUN.paused === 'on' ? 'pause' : 'run', job.label, phase, (i + (job.base + job.p) / job.parts) / n, RUN.paused ? '' : runLeft());
}
function runLeft() {
  if (!job.eta || job.p <= 0 || job.eta === '00:00:00') return '';
  const later = RUN.steps ? RUN.steps.slice(RUN.steps.indexOf(job.step) + 1) : [];
  if (later.some(s => !S.run.secs[secsKey(s)])) return job.eta + ' left in this step';
  const [h, m, s] = job.eta.split(':').map(Number), t = Math.round(h * 3600 + m * 60 + s + later.reduce((a, x) => a + S.run.secs[secsKey(x)], 0));
  return [Math.floor(t / 3600), Math.floor(t / 60) % 60, t % 60].map(x => String(x).padStart(2, '0')).join(':') + ' left';
}
async function setPause(on, auto) {
  if (!job || !S.output) return;
  RUN.paused = on ? 'asked' : ''; RUN.auto = on ? auto || '' : ''; if (on) job.paused = true;
  dockJob(); awake(!on);
  if (on) await call('writeText', { path: pauseFile(), text: '' }); else await call('removeFile', { path: pauseFile() }).catch(() => { });
}
function pauseButton() { if (!RUN.paused) setPause(true); else { RUN.let = RUN.auto; setPause(false); } }
async function watchBusy() {
  if (!job || S.run.autoPause === false || (RUN.paused && !RUN.auto)) return;
  const b = await call('busyCheck').catch(() => null); if (!b || !job) return;
  const why = b.game ? (/^fivem/i.test(b.game) ? 'FiveM' : 'GTA V') : b.fullScreen ? 'a full-screen program' : '';
  if (why && !RUN.paused && RUN.let !== why) setPause(true, why);
  else if (!why) { RUN.let = ''; if (RUN.auto) setPause(false); }
}
async function loadRun() {
  RUN.steps = null; RUN.done = []; CHUNKS = null;
  if (S.output) await readRun();
  if (!RUN.going) dock('', RUN.steps ? `Stopped at ${stepLabel(nextStep())}` : 'Ready', setUp() ? '' : 'Pick your folders under Project, then run the steps.', 0, '');
}
async function readRun() {
  try {
    const r = JSON.parse(await call('readText', { path: runFile() }) || 'null');
    if (r && Array.isArray(r.steps) && Array.isArray(r.done) && r.steps.some(s => !r.done.includes(s) && STEPS[stepBase(s)])) { RUN.steps = r.steps.filter(s => STEPS[stepBase(s)]); RUN.done = r.done; }
  } catch (e) { }
  let c = null; try { c = JSON.parse(await call('readText', { path: chunkFile() }) || 'null'); } catch (e) { }
  if (c && Array.isArray(c.chunks) && c.chunks.every(Array.isArray) && Number.isInteger(c.fitted)) CHUNKS = c;
}
const continueRun = () => runSteps(RUN.steps.filter(s => !RUN.done.includes(s)), true);
let doneResolve = null, lastRun = { job: '', code: null }, lastStep = '', lastErr = '', SYSINFO = {};
function onDone(d) { lastRun.code = d.code; log(`-- ${d.name} ended with code ${d.code}`); if (doneResolve) { const r = doneResolve; doneResolve = null; r(d.code); } }
async function copyText(t) {
  try { await navigator.clipboard.writeText(t); return true; } catch (e) { }
  const a = document.createElement('textarea'); a.value = t; a.style.position = 'fixed'; a.style.opacity = '0'; document.body.appendChild(a); a.select();
  let ok = false; try { ok = document.execCommand('copy'); } catch (e) { ok = false; }
  a.remove(); return ok;
}
async function copyReport(step, error) {
  const allowed = [S.gta, S.output, ...(S.packs || [])].filter(Boolean);
  const r = await call('makeReport', { step: step || '', job: lastRun.job, error: error || '', allowed, sys: Object.assign({}, SYSINFO, { gameBuild: S.gameBuild || '', code: lastRun.code }) });
  if (!r) return;
  const ok = await copyText(r.text);
  toast(ok ? 'Report copied. Paste it into your message.' : 'Could not copy the report: it is in the log.', !ok);
  if (!ok) log(r.text);
}
function engine(name, args, cfg, env) {
  if (job && RUN.stopped) return Promise.resolve(-1);
  return new Promise(async (res, rej) => {
    doneResolve = res; lastRun = { job: name, code: null };
    env = Object.assign({}, env || {});
    if (S.output && gameDataReady) { const d = OUT.gamedata(); env.ARMFIT_ROCK = env.ARMFIT_ROCK || join(d, 'rock'); env.ARMFIT_PARTS = env.ARMFIT_PARTS || join(d, 'parts'); env.ARMFIT_BUNDLE = env.ARMFIT_BUNDLE || join(d, 'bundle'); env.ARMFIT_FORCED = env.ARMFIT_FORCED || join(d, 'forced_game.txt'); }
    if (S.output) env.ARMFIT_PAUSE = pauseFile();
    log(`-- ${name}: ${S.engine} ${args.join(' ')}`);
    const logFile = S.output ? join(OUT.jobs(), 'log.txt') : '';
    try { await call('runEngine', { name, exe: S.engine, args, env: env || {}, cwd: S.output, config: cfg, logFile }); }
    catch (e) { doneResolve = null; rej(e); }
  });
}
const genders = () => ['m', 'f'].filter(g => S.genders[g]);
// the packs later steps work on: the server packs with the added packs merged in (when that is on and done), else the
// server packs as they are
async function packsIn() {
  if (S.merge && S.merge.on && S.status.mergeapply && S.status.mergeapply.ok && S.output) {
    const t = await call('readText', { path: join(OUT.merge(), 'merged', 'packs.txt') });
    const list = (t || '').split(String.fromCharCode(10)).map(x => x.trim()).filter(Boolean);
    if (list.length) return list;
  }
  return S.packs;
}
// one gender's gloves: the glove layers into a copy of its shirt resource, then the arms without hands (worn under a
// glove) into the arm slot of a copy of that; the engine lists the arms itself from the fit's picks, the gloves and the
// Library
async function glovesFor(g, o, env) {
  const gd = OUT.gloves(g), outRes = join(gd, o.res), sex = g === 'f' ? ['--gender', 'f'] : [];
  // designs the engine left out (costume hands with fewer fingers, no glove cloth) go to Problems, under Notes
  const flags = [];
  job.onText = t => { const m = /^design skipped:\s*([^:]+:\d+):\s*(.+)$/.exec(t); if (m) flags.push({ key: m[1], reason: m[2], result: 'left out' }); };
  const code = await engine('gloves ' + g, ['glovelayer', S.gta, o.list, o.template, o.shirts, outRes, join(gd, 'map.json'), '--layout', OUT.layout(), ...sex], null, env);
  job.onText = null;
  await call('writeText', { path: join(gd, 'flags.json'), text: JSON.stringify(flags, null, 1) });
  if (code !== 0) return code;
  const [match] = await existing([join(S.output, 'fit', `match_${g}.json`)]);
  if (!match) { log('-- gloves: no arms without hands yet: run Shirts and arms first'); return 0; }
  const arms = [join(OUT.fit(g), o.torsos), ...(await packsIn())].flatMap(p => ['--arms', p]);
  await ensureLibrary();
  return engine('arms without hands ' + g, ['handlesspack', S.gta, '-', o.template, join(OUT.handless(g), o.res), '--match', match, '--gloves', join(gd, 'map.json'),
    '--library', OUT.library(), ...arms, '--into', outRes, '--layout', OUT.layout(), ...sex], null, env);
}
// the women's glove list (which game arm models are gloves), made from the extracted game arms; made again when they change
async function womenGloveList() {
  const rock = join(OUT.gamedata(), 'rock', 'female'), rows = [];
  for (const d of await call('listDir', { path: rock }))
    if (d.dir) for (const f of await call('listDir', { path: join(rock, d.name) })) if (/^uppr_\d+_.*\.ydd$/i.test(f.name)) rows.push(`"female","${d.name}","uppr","${f.name}",0,0`);
  if (!rows.length) { log('-- gloves: no extracted women\'s arms yet: run Shirts and arms first'); return null; }
  const manifest = join(OUT.gamedata(), 'gloves_f_manifest.csv'), out = join(OUT.gamedata(), 'gloves_f.json'), text = rows.sort().join('\n') + '\n';
  if (await call('readText', { path: manifest }) === text && (await existing([out])).length) return out;
  await call('writeText', { path: manifest, text });
  return await engine('women\'s glove list', ['gloves', 'f', manifest, out]) === 0 ? out : null;
}
// the packs pictures are taken from: the optimised ones once they are all made, else the packs as they are
async function picturePacks() {
  const opt = await optPacks();
  return (await noResources(opt)).length ? await packsIn() : opt;
}
async function optPacks() {
  const t = S.output ? await call('readText', { path: join(OUT.optimised(), 'resources.txt') }) : null;
  const list = (t || '').split(String.fromCharCode(10)).map(x => x.trim()).filter(Boolean);
  return list.length ? list : OUT.optPacksGuess();
}

// ---- game data: read once from the user's GTA folder and packs (PureFX engine extract), again when they change
let gameDataReady = false;
// raise GAME_DATA when extract writes new or different files
const GAME_DATA = 3;
const gameStamp = packs => JSON.stringify({ data: GAME_DATA, gta: S.gta, packs, build: +S.gameBuild || 0, genders: genders().join('') });
async function checkGameData() {
  gameDataReady = false;
  const t = S.output ? await call('readText', { path: join(OUT.gamedata(), 'stamp.json') }) : null;
  gameDataReady = !!t && t === gameStamp(await packsIn());
  return gameDataReady;
}
async function ensureGameData() {
  if (await checkGameData()) return 0;
  const d = OUT.gamedata(), path = join(OUT.jobs(), 'extract.json');
  const packs = await packsIn();
  const cfg = { gta: S.gta, packs, gameBuild: +S.gameBuild || 0, genders: genders().join(''), out: d, forced: ENV.data.forced || '', load: S.load };
  const prevSub = job ? job.sub : ''; if (job) job.sub = 'Reading the game: ';
  const code = await engine('extract', ['extract', path], { path, text: JSON.stringify(cfg, null, 2) });
  if (job) job.sub = prevSub;
  if (code !== 0) throw new Error('reading the game files failed (see the log)');
  await call('writeText', { path: join(d, 'stamp.json'), text: gameStamp(packs) });
  gameDataReady = true;
  return 0;
}

// part size for big resources (0 = off); 5 GB unless the user chose otherwise
const partGB = () => S.optimise.partGB == null || S.optimise.partGB === '' ? 5 : +S.optimise.partGB;
// parcels the optimised resources again, for another part size
async function parcelRun() {
  const list = join(OUT.optimised(), 'resources.txt');
  const [have] = await call('exists', { paths: [list] });
  if (!have) throw new Error('Optimise the packs first.');
  return engine('parcel', ['parcel', list, String(partGB())]);
}
const mergeCfg = () => ({ base: S.packs, add: S.merge.add || [], out: OUT.merge(), appendTo: (S.merge.appendTo || '').split(/[\\/]/).pop(),
  maxCollections: +S.analyse.maxCollections || 10, load: S.load });
const STEPS = {
  parcel: () => parcelRun(),
  async mergeplan() {
    if (!(S.merge.add || []).length) throw new Error('Add the packs to compare first.');
    const path = join(OUT.jobs(), 'merge.json');
    return engine('compare packs', ['merge', 'plan', path], { path, text: JSON.stringify(mergeCfg(), null, 2) });
  },
  async mergeapply() {
    const [plan] = await call('exists', { paths: [join(OUT.merge(), 'merge_plan.json')] });
    if (!plan) throw new Error('Compare the packs first (and look through the list).');
    const path = join(OUT.jobs(), 'merge.json');
    const code = await engine('add packs', ['merge', 'apply', path], { path, text: JSON.stringify(mergeCfg(), null, 2) });
    gameDataReady = false;
    return code;
  },
  async analyse() {
    const cfg = { packs: await packsIn(), out: OUT.analyse(), analyse: true, checkFiles: true, combine: !!S.optimise.combine, maxCollections: +S.analyse.maxCollections || 10, partGB: partGB(), load: S.load };
    const path = join(OUT.jobs(), 'analyse.json');
    const code = await engine('analyse', ['optimise', path], { path, text: JSON.stringify(cfg, null, 2) });
    if (code !== 0) return code;
    const listed = await LIB.classify(); if (listed !== 0) return listed;
    // in Run all the export comes next, with nobody to answer Problems: take Analyse's sure answers
    if (S.run.answerSure !== false && RUN.steps && RUN.steps.some(s => stepBase(s) === 'export')) {
      const { done, left } = await LIB.answerSure(SURE);
      const list = Object.entries(done).map(([k, n]) => `${n} ${FIND_LOG[k] || k}`);
      if (list.length) log('-- answered with Analyse\'s suggestion: ' + list.join(', ') + ' (Problems shows them; Undo takes one back)');
      if (left) log(`-- ${left} piece${left === 1 ? '' : 's'} still wait for your answer in Problems`);
    }
    return 0;
  },
  async optimise() {
    const cfg = { packs: await packsIn(), out: OUT.optimised(), outName: S.optimise.outName || 'purefx_clothes', combine: !!S.optimise.combine, maxPerCollection: +S.optimise.maxPerCollection || 255,
      maxTexture: +S.optimise.maxTexture || 0, textureCompression: S.optimise.compression, flagTextureAbove: +S.optimise.flagTextureAbove || 2048, checkFiles: true,
      fixParts: !!S.optimise.fixParts, fixMipmaps: !!S.optimise.fixMipmaps, maxCollections: +S.analyse.maxCollections || 10,
      fixWeights: S.optimise.fixWeights !== false, gta: S.gta, partGB: partGB(), load: S.load, layout: OUT.layout(), gameBuild: +S.gameBuild || 0 };
    const path = join(OUT.jobs(), 'optimise.json');
    return engine('optimise', ['optimise', path], { path, text: JSON.stringify(cfg, null, 2) });
  },
  // one top again from the Library (key gender:collection:number), forced, then the usual fit for it
  async refit() { fitOnce = { only: LIB.refitKey(), force: true }; try { return await STEPS.fit(); } finally { fitOnce = null; await LIB.reloadMatch(); } },
  async fit() {
    if (S.fit.custom && S.fit.pipeline && !fitOnce) return engine('fit', ['run', S.fit.pipeline]);
    await ensureGameData();
    const d = OUT.gamedata(), data = ENV.data || {};
    const chunk = !fitOnce && RUN.at != null && CHUNKS ? CHUNKS.chunks[RUN.at] : null;
    const typed = String(S.fit.only || '').split(/[\s,]+/).filter(Boolean), asked = fitOnce ? [fitOnce.only] : chunk || (typed.length ? typed : null);
    const keysOf = g => (asked || []).filter(k => k.toLowerCase().startsWith(g + ':')), gs = genders().filter(g => !asked || keysOf(g).length);
    if (asked === typed && !gs.length) throw new Error('None of "Only these tops" is a top of the clothing this project makes. A key looks like m:base:4 or f:my_pack_f1:5.');
    let code = 0;
    for (let i = 0; i < gs.length; i++) {
      const g = gs[i]; job.base = i; job.parts = gs.length; job.sub = '';
      const cfg = { gender: g, data: d, poses: data['poses' + g.toUpperCase() + 'All'] || data['poses' + g.toUpperCase()], posesCalm: data['poses' + g.toUpperCase()],
        work: OUT.fitWork(g), out: OUT.fit(g), textures: join(d, 'tex_' + g), ymtTemplate: join(d, 'tex_' + g, 'template.ymt'), load: S.load,
        openChest: +S.fit.openChest || 10000, optionalChest: +S.fit.optionalChest || 6000, armCheck: 'all', layout: OUT.layout(), shaped: OUT.shaped(),
        repair: LIB.repairs(g), skipTorsos: String(S.fit.skipTorsos || '').split(/[\s,]+/).filter(Boolean) };
      const path = join(OUT.jobs(), `fit_${g}.json`);
      const args = ['run', path]; if (S.fit.onlyNew === false || (fitOnce && fitOnce.force)) args.push('--force');
      for (const part of onlyParts(keysOf(g))) {
        code = await engine('fit ' + g, part.length ? [...args, '--only', part.join(',')] : args, { path, text: JSON.stringify(cfg, null, 2) });
        if (code !== 0) break;
      }
      if (code !== 0) break;
    }
    if (!fitOnce) await LIB.reloadMatch();
    return code;
  },
  async gloves() {
    await ensureGameData();
    // each glove's whole hand, worn with arms without hands (GLOVE_V2), cleared against
    // Rockstar's own arm styles only (generated arms carry cloth cuffs that push gloves out)
    const env = g => ({ GLOVE_V2: '1', GLOVE_ARMS: 'rockstar', ARMFIT_POSES_CALM: (g === 'm' ? S.pictures.posesM : S.pictures.posesF) || '' });
    if (S.genders.m) {
      const [madeShirts] = await call('exists', { paths: [join(OUT.fit('m'), 'purefx_shirts', 'fxmanifest.lua')] });
      if (madeShirts && !S.gloves.ownShirts) S.gloves.shirts = join(OUT.fit('m'), 'purefx_shirts');
      const need = [['gloves.list', 'the glove list'], ['gloves.template', 'the collection template'], ['gloves.shirts', 'the shirt resource']].filter(([k]) => !get(k));
      if (need.length) throw new Error('Gloves need ' + need.map(x => x[1]).join(', ') + '.');
      const code = await glovesFor('m', { list: S.gloves.list, template: S.gloves.template, shirts: S.gloves.shirts, res: 'purefx_shirts', torsos: 'purefx_torsos' }, env('m'));
      if (code !== 0) return code;
    }
    if (!S.genders.f) return 0;
    const [shirtsF] = await existing([join(OUT.fit('f'), 'purefx_shirts_f')]);
    if (!shirtsF && !S.genders.m && RUN.at == null) throw new Error('Gloves need the women\'s shirts. Run Shirts and arms first.');
    if (!shirtsF) { log('-- gloves: women\'s gloves wait for the women\'s Shirts and arms'); return 0; }
    const list = await womenGloveList();
    if (!list) return 1;
    return glovesFor('f', { list, template: join(OUT.gamedata(), 'tex_f', 'template.ymt'), shirts: shirtsF, res: 'purefx_shirts_f', torsos: 'purefx_torsos_f' }, env('f'));
  },
  async pictures() {
    await ensureGameData();
    const packs = await picturePacks();
    const only = RUN.at != null ? await picturesBut(waitingTops(), packs) : null;
    let code = 0;
    const gs = genders();
    for (let i = 0; i < gs.length; i++) {
      const g = gs[i]; job.base = i; job.parts = gs.length; job.sub = (g === 'm' ? 'Male: ' : 'Female: ');
      const cfg = { gender: g, gta: S.gta, packs, vanilla: !!S.pictures.vanilla, gameBuild: +S.gameBuild || 0, poses: g === 'm' ? S.pictures.posesM : S.pictures.posesF,
        out: OUT.pictures(), size: +S.pictures.size, ssaa: +S.pictures.ssaa || 2, quality: +S.pictures.quality, colours: S.pictures.colours,
        kinds: (S.pictures.kinds || []).length ? S.pictures.kinds : null, only, load: S.load };
      const path = join(OUT.jobs(), `pictures_${g}.json`);
      code = await engine('pictures ' + g, ['pictures', path].concat(S.pictures.redo ? ['--force'] : []), { path, text: JSON.stringify(cfg, null, 2) });
      if (code !== 0) break;
      // the engine writes pictures.json / picture_flags.json when a run ends: keep one per gender
      for (const [a, b] of [['pictures.json', `pictures_${g}.json`], ['picture_flags.json', `picture_flags_${g}.json`]]) {
        const t = await call('readText', { path: join(OUT.pictures(), a) }); if (t) await call('writeText', { path: join(OUT.pictures(), b), text: t });
      }
      // the gloves are layers in the shirt resource, not pieces of a pack
      const gloves = cfg.kinds && !cfg.kinds.includes('decl') ? '' : await OUT.gloveRes(g);
      if (gloves) {
        const gpath = join(OUT.jobs(), `glove_pictures_${g}.json`);
        code = await engine('glove pictures ' + g, ['pictures', gpath].concat(S.pictures.redo ? ['--force'] : []), { path: gpath, text: JSON.stringify(Object.assign({}, cfg, { packs: [gloves], vanilla: false, gloves: true, kinds: null, only: null }), null, 2) });
        if (code !== 0) break;
      }
    }
    if (code === 0) await LIB.loadPictures(OUT.pictures());
    return code;
  },
  async items() { await writeItems(); return 0; },
  // first the check (Library edits applied, new layout compared with the live one); a change that moves or empties
  // pieces players own waits for "Export anyway" on the Export page
  async export() {
    if (!exportCheck || !exportCheck.confirmed) {
      const code = await checkExport(); if (code !== 0) return code;
      if (exportCheck.needsYes) return WAIT;
    }
    // the check is used up here: an export that fails is checked again
    const check = lastExport = exportCheck; exportCheck = null;
    // items after apply, so a moved piece gets one item, at its new place; on WHIP the script adds its item itself
    if (!['none', 'whip'].includes(S.items.inventory)) {
      const list = await existing(genders().map(g => join(OUT.applied(), `items_${g}.json`)));
      if (list.length) await writeItems(); else log('-- export: no item pictures yet, so no items were written (run Item pictures first)');
    }
    await exportServer(check);
    return enhancedTarget() ? exportEnhanced() : 0;
  },
  import: () => LIB.runImport(),
};

const STEP_LABEL = { parcel: 'Parcel', mergeplan: 'Compare packs', mergeapply: 'Add packs', import: 'Add clothing', refit: 'Refit top' };
let fitOnce = null;
async function runSteps(steps, continued) {
  if (RUN.going) return;
  RUN.going = true;
  try { return await runEach(steps, continued); } finally { RUN.going = false; }
}
async function runEach(steps, continued) {
  await LIB.stopPictures();
  if (LIB.busy()) { toast('A view of a piece is still being made: try again in a moment.'); return; }
  const pre = (await checks()).filter(x => x.s === 'bad');
  const light = steps.length === 1 && ((steps[0] === 'items' && S.output) || (steps[0] === 'import' && (S.output || LIB.isSample())));
  if (pre.length && !light) { go('project'); toast(pre[0].text, true); return; }
  RUN.steps = steps; RUN.done = []; RUN.paused = ''; RUN.auto = ''; RUN.let = ''; RUN.stopped = false;
  if (S.output) { await unpause(); await saveRun(); }
  awake(true);
  for (let si = 0; si < steps.length; si++) {
    const step = steps[si], base = stepBase(step);
    if (step === 'fit@0' && !steps.some(s => stepAt(s) > 0)) await planRun(steps);
    const label = stepLabel(step);
    RUN.at = stepAt(step);
    job = { step, label, base: 0, parts: 1, p: 0, sub: '', phase: 'Starting', t0: Date.now(), paused: !!RUN.paused }; railStates(); dockJob();
    if (page === base) render();
    let ok = false, err = '', code;
    try { code = await STEPS[base](); ok = code === 0; if (!ok) err = `the engine ended with code ${code}`; }
    catch (e) { err = e.message; log('!! ' + err); }
    RUN.at = null;
    if (RUN.stopped) { ok = false; err = 'stopped'; }
    const whole = !job.paused && !(continued && step === steps[0]);
    if (code === WAIT || !ok) await unpause();
    if (code === WAIT) { job = null; awake(false); railStates(); dock('', label + ': check the changes', 'Nothing was exported yet', 0, ''); if (page === base) render(); else go(base); return false; }
    S.status[base] = { ok, at: Date.now(), err }; lastStep = base; lastErr = ok ? '' : err;
    if (ok && whole) S.run.secs[secsKey(step)] = Math.round((Date.now() - job.t0) / 1000);
    save();
    job = null; railStates();
    if (!ok) { awake(false); dock(RUN.stopped ? '' : 'bad', label + ' stopped', RUN.stopped ? '' : err, 0, ''); render(); return false; }
    if (S.output) await chunkDone(step);
    RUN.done.push(step); if (S.output) await saveRun();
    if (!RUN.paused) dock('ok', label + ' done', 'Finished ' + new Date().toLocaleTimeString(), (steps.indexOf(step) + 1) / steps.length, '');
    render();
  }
  await unpause(); RUN.steps = null; awake(false);
  if (S.output) await call('removeFile', { path: runFile() }).catch(() => { });
  return true;
}
// ---- export along the way
// fit key (gender:collection:number, collection "base" for the game's own) of a classify key (gender:collection:11:number)
const fitKey = k => { const p = k.trim().split(':'); return (p.length === 4 && p[2] === '11' ? `${p[0]}:${p[1] || 'base'}:${p[3]}` : k.trim()).toLowerCase(); };
const waitingTops = () => CHUNKS ? CHUNKS.chunks.slice(CHUNKS.fitted + 1).flat() : [];
const tellChunks = () => CHUNKS ? call('writeText', { path: chunkFile(), text: JSON.stringify(CHUNKS) }) : call('removeFile', { path: chunkFile() }).catch(() => { });
// the tops Analyse found, in its order and men's first: the GTA tops and the tops fitted before go first in one
// block, the rest in chunks of fit.chunkSize; with "Only these tops" filled in, only those
async function planChunks() {
  const only = new Set(String(S.fit.only || '').split(/[\s,]+/).filter(Boolean).map(fitKey));
  const block = [], rest = [];
  for (const g of genders()) {
    const found = await readJson(join(OUT.analyse(), `classify_${g}.json`));
    const st = (await readJson(join(OUT.fitWork(g), 'state.json'))) || {};
    const fitted = new Set([...Object.keys(st.Picks || {}), ...Object.keys(st.Arms || {}), ...(st.Empty || [])].map(k => k.toLowerCase()));
    for (const p of (found && found.pieces) || []) {
      if (!/^[mf]:[^:]*:11:\d+$/.test(p.key || '') || (only.size && !only.has(fitKey(p.key)))) continue;
      (p.pack === 'game' || fitted.has(fitKey(p.key)) ? block : rest).push(p.key);
    }
  }
  const size = Math.max(1, Math.round(+S.fit.chunkSize) || 50), chunks = [block];
  for (let i = 0; i < rest.length; i += size) chunks.push(rest.slice(i, i + size));
  return { chunks, fitted: 0 };
}
// at fit@0: the plan, and the steps of every chunk after the first export
async function planRun(steps) {
  const plan = await planChunks();
  CHUNKS = plan.chunks.length > 1 ? plan : null;
  await tellChunks();
  if (!CHUNKS) return;
  const kinds = steps.filter(s => stepAt(s) === 0).map(stepBase);
  for (let i = 1; i < CHUNKS.chunks.length; i++) steps.push(...kinds.map(k => `${k}@${i}`));
  log(`-- export along the way: ${CHUNKS.chunks[0].length} GTA and fitted tops first, then ${waitingTops().length} tops in ${CHUNKS.chunks.length - 1} chunks`);
  await saveRun();
}
// a finished chunk's fit shows its tops from the next export on; the last export ends the plan; a fit of every top
// leaves no top waiting
async function chunkDone(step) {
  const base = stepBase(step), at = stepAt(step);
  if (base === 'fit' && at == null && !String(S.fit.only || '').trim()) CHUNKS = null;
  else if (!CHUNKS || at == null) return;
  else if (base === 'fit') CHUNKS.fitted = Math.max(CHUNKS.fitted, at);
  else if (base === 'export' && at === CHUNKS.chunks.length - 1) CHUNKS = null;
  else return;
  await tellChunks();
}
// --only lists kept under the command line's length (Windows allows 32,767 characters)
function onlyParts(keys) {
  const parts = [[]]; let n = 0;
  for (const k of keys) { if (n + k.length > 20000 && parts[parts.length - 1].length) { parts.push([]); n = 0; } parts[parts.length - 1].push(k); n += k.length + 1; }
  return parts;
}
// the pictures job's `only`: every item except the given tops, by their picture key (the optimised collection and
// number when the pictures come from the optimised packs)
async function picturesBut(keys, packs) {
  if (!keys.length) return null;
  const opt = await optPacks(), fromOpt = packs.length === opt.length && packs.every((p, i) => p === opt[i]);
  const lay = fromOpt ? await readJson(join(OUT.optimised(), 'layout.json')) : null, at = new Map();
  for (const [id, p] of Object.entries((lay && lay.pieces) || {})) if (!id.includes('>')) at.set(id.slice(id.indexOf('#') + 1).toLowerCase(), p);
  const re = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const names = keys.map(k => { const [g, coll, , n] = k.split(':'), p = at.get(k.toLowerCase()); return p ? `${g}:${p.collection}:jbib:${p.index}` : `${g}:${coll}:jbib:${n}`; });
  return `^(?!(?:${names.map(re).join('|')})$)`;
}
function stepLabel(s) {
  const base = stepBase(s), at = stepAt(s), name = STEP_LABEL[base] || pageName(base);
  if (!at || !CHUNKS || !CHUNKS.chunks[at]) return at === 0 && base === 'fit' && CHUNKS ? name + ': GTA tops' : name;
  const from = CHUNKS.chunks.slice(1, at).reduce((a, c) => a + c.length, 0), all = CHUNKS.chunks.slice(1).reduce((a, c) => a + c.length, 0);
  return `${name}: tops ${from + 1}-${from + CHUNKS.chunks[at].length} of ${all}`;
}
async function unpause() {
  RUN.paused = ''; RUN.auto = '';
  if (S.output) await call('removeFile', { path: pauseFile() }).catch(() => { });
}
function stopRun() {
  if (RUN.going) RUN.stopped = true;
  call('cancelJob').then(() => log('-- cancelled'));
}
// findings Run all answers by itself: wrong slots by shape, duplicates, empty pieces, legless shorts and job words are
// 0.8 to 1.0; a vest in the undershirt slot (0.6) is often there on purpose, so it stays a question
const SURE = 0.8;
const FIND_LOG = { wrongSlot: 'moved to their slot', duplicate: 'copies hidden', empty: 'empty pieces hidden', legless: 'shorts given legs', job: 'marked job clothing', stiff: 'repaired' };
async function runAll() {
  const steps = [];
  if (S.merge.on && (S.merge.add || []).length) steps.push('mergeapply');
  steps.push('analyse');
  if (S.optimise.on) steps.push('optimise');
  // exporting along the way: fit, gloves, pictures and export once for the GTA tops (@0), then once per chunk of the
  // other tops (planRun adds those when fit@0 starts)
  const at = S.fit.on && S.fit.chunks !== false ? s => s + '@0' : s => s;
  if (S.fit.on) steps.push(at('fit'));
  // the fit makes the shirt resource the gloves go into, so a new project has none yet when Run all starts
  const shirts = S.genders.m ? S.gloves.shirts : (await existing([join(OUT.fit('f'), 'purefx_shirts_f')])).length;
  if (S.gloves.on && (S.gloves.list || !S.genders.m) && (shirts || S.fit.on)) steps.push(at('gloves'));
  if (S.pictures.on) steps.push(at('pictures'));
  steps.push(at('export'));
  if (await runSteps(steps)) {
    const open = LIB.openCount();
    toast('Everything is done. The server folder is in ' + OUT.server() + (open ? `. ${open} piece${open === 1 ? '' : 's'} still wait for your answer in Problems.` : ''));
  }
}

// ================================================================= items
const CAT = { jbib: ['Top', 11], lowr: ['Pants', 4], feet: ['Shoes', 6], accs: ['Undershirt', 8], teef: ['Accessory', 7], berd: ['Mask', 1], hair: ['Hair', 2], hand: ['Bag', 5],
  task: ['Vest', 9], decl: ['Decal', 10], p_head: ['Hat', 0], p_eyes: ['Glasses', 1], p_ears: ['Earrings', 2], p_lwrist: ['Watch', 6], p_rwrist: ['Bracelet', 7], uppr: ['Arms', 3] };
async function writeItems() {
  // the export's final piece list (apply's items_<g>.json): items are named after each piece's id, which stays the same
  // while the layout is locked; the game-wide number changes when a pack grows
  const rows = [];
  for (const g of genders()) { const j = await readJson(join(OUT.applied(), `items_${g}.json`)); if (j) rows.push(...(j.pieces || [])); }
  if (!rows.length) throw new Error('Items come from the export\'s final list of pieces: run Export (it writes the items too).');
  const inv = S.items.inventory, pre = (S.items.prefix || 'af').replace(/[^a-z0-9_]/gi, '').toLowerCase(), w = +S.items.weight || 250;
  const byId = new Map(rows.filter(r => !r.aliasOf).map(r => [r.id, r]));
  const items = [];
  // hidden pieces and old places of moved pieces (aliasOf) keep their item, so items players own keep working; they
  // are flagged, and the wardrobe leaves them out of the store
  for (const r of rows) {
    const to = r.aliasOf ? byId.get(r.aliasOf) : null, cat = (CAT[r.component] || [r.component])[0];
    const label = (to || r).label || `${cat} ${(to || r).global ?? (to || r).index}`;
    const colours = (r.colours && r.colours.length ? r.colours : (to && to.colours) || []);
    const one = (name, texture, c, lb) => items.push({ name, label: lb, gender: r.g, component: r.component, prop: r.component.startsWith('p_'), slot: r.slot,
      key: r.aliasKey || r.key, collection: r.collection, local: r.index, drawable: r.global, texture, file: c && c.picture,
      hidden: !!(r.hidden || (c && c.hidden)), aliasOf: r.aliasOf });
    if (S.items.perColour) for (const c of colours) one(`${pre}_${r.id}_${c.texture}`, c.texture, c, `${label} (${String.fromCharCode(97 + c.texture)})`);
    else one(`${pre}_${r.id}`, 0, colours[0], label);
  }
  const base = join(OUT.items(), inv);
  const imgDir = join(base, 'images');
  const lua = s => '"' + String(s).replace(/\\/g, '\\\\').replace(/"/g, '\\"') + '"';
  let text = '', how = '';
  if (inv === 'ox_inventory') {
    text = '-- PureFX clothing items for ox_inventory. Paste inside the table returned by ox_inventory/data/items.lua.\n' + items.map(i =>
      `\t[${lua(i.name)}] = { label = ${lua(i.label)}, weight = ${w}, stack = false, close = true, description = ${lua((i.gender === 'm' ? 'Male' : 'Female') + ' clothing')}, client = { image = ${lua(i.name + '.webp')}, export = 'purefx_wardrobe.useItem' } },`).join('\n') + '\n';
    how = 'Paste items.lua into ox_inventory/data/items.lua and copy the images into ox_inventory/web/images.';
  } else if (inv === 'qb-inventory' || inv === 'ps-inventory' || inv === 'qs-inventory') {
    text = '-- PureFX clothing items for qb-core/shared/items.lua (QBShared.Items)\n' + items.map(i =>
      `\t[${lua(i.name)}] = { name = ${lua(i.name)}, label = ${lua(i.label)}, weight = ${w}, type = 'item', image = ${lua(i.name + '.webp')}, unique = true, useable = true, shouldClose = true, description = ${lua((i.gender === 'm' ? 'Male' : 'Female') + ' clothing')} },`).join('\n') + '\n';
    how = `Paste items.lua into qb-core/shared/items.lua and copy the images into ${inv}/html/images. The wardrobe registers the items as usable.`;
  } else if (inv === 'esx') {
    text = '-- PureFX clothing items for the ESX items table\n' + items.map(i => `INSERT IGNORE INTO items (name, label, weight) VALUES ('${i.name}', '${i.label.replace(/'/g, "''")}', ${w});`).join('\n') + '\n';
    how = 'Run items.sql on your database. The wardrobe registers the items as usable.';
  }
  if (text) await call('writeText', { path: join(base, inv === 'esx' ? 'items.sql' : 'items.lua'), text });
  await call('writeText', { path: join(base, 'items.json'), text: JSON.stringify(items) });
  await call('writeText', { path: join(base, 'HOW-TO.txt'), text: `PureFX items for ${inv} (${items.length} items)\n\n${how}\nitems.json lists every item with its piece (collection and number), colour and gender: the wardrobe reads it to put the item on. Items marked hidden or aliasOf are kept so that items players already own keep working; they are not for sale.\n` });
  let n = 0;
  if (inv !== 'none') for (const i of items) { if (!i.file) continue; try { await call('copy', { from: join(OUT.pictures(), i.file), to: join(imgDir, i.name + '.webp') }); n++; } catch { } }
  log(`-- items: ${items.length} items for ${inv}, ${n} pictures copied to ${imgDir}`);
}

// ================================================================= export
const WAIT = 'wait';
// the last export check: { diff (layout_diff.json), skipped (apply's report), order (clothing resources in load
// order), needsYes, confirmed }
let exportCheck = null, lastExport = null;
const readJson = async path => { const t = await call('readText', { path }); try { return t ? JSON.parse(t) : null; } catch { return null; } };
const existing = async paths => { if (!paths.length) return []; const ok = await call('exists', { paths }); return paths.filter((_, i) => ok[i]); };
// the folders without a manifest of their own (fxmanifest.lua, or the older __resource.lua that servers start too)
const noResources = async dirs => { const ok = await call('exists', { paths: dirs.flatMap(d => [join(d, 'fxmanifest.lua'), join(d, '__resource.lua')]) }); return dirs.filter((_, i) => !ok[2 * i] && !ok[2 * i + 1]); };
const baseName = p => p.replace(/[\\/]+$/, '').split(/[\\/]/).pop();
// pieces that move: to another number in the same slot, or to another slot
const moving = d => d.moves.length + (d.slotMoves || []).length;
// arms, undershirts and arms without hands that the wardrobe picks for a top: players never own them
const isPicked = id => /^(handless|torso|shirt)\//.test(id), owned = ids => ids.filter(id => !isPicked(id));
// the engine reads library.json; a project without Library changes gets an empty one
const ensureLibrary = async () => { if (!(await existing([OUT.library()])).length) await call('writeText', { path: OUT.library(), text: JSON.stringify({ version: 1, pieces: {} }) }); };
const stamp = () => { const d = new Date(), z = n => String(n).padStart(2, '0'); return `${d.getFullYear()}${z(d.getMonth() + 1)}${z(d.getDate())}-${z(d.getHours())}${z(d.getMinutes())}${z(d.getSeconds())}`; };

// compares a new layout with the live one; writes into a check folder, so a cancelled export leaves no migration behind
async function layoutDiff(name, newFile, out) {
  const path = join(OUT.jobs(), name + '.json');
  const code = await engine('check', ['layoutdiff', path], { path, text: JSON.stringify({ old: OUT.layout(), new: newFile, out, id: stamp(), migrations: OUT.migrations() }, null, 2) });
  if (code !== 0) return { code };
  const diff = await readJson(join(out, 'layout_diff.json'));
  if (!diff) throw new Error('The check before export wrote no result.');
  return { code, diff };
}

// 1. the optimised packs against the live layout: pieces their creator changed keep their place under a new
//    fingerprint, so their Library edits move to it; 2. apply: the Library's edits into a copy of the packs (applied\),
//    with the fit's and the gloves' layouts; 3. apply's layout against the live one: the check the user confirms
async function checkExport() {
  exportCheck = null;
  const opt = await optPacks(), src = await packsIn();
  const optDone = opt.length > 0 && !(await noResources(opt)).length;
  const packs = optDone ? opt : src, none = optDone ? [] : await noResources(src);
  if (none.length) throw new Error(`No fxmanifest.lua in ${none.map(baseName).join(', ')}. Every pack must be one resource: for a folder that holds several, add each of them under Project.`);
  await ensureLibrary();
  const [base] = optDone ? await existing([join(OUT.optimised(), 'layout.json')]) : [];
  let moved = 0;
  if (base && (await existing([OUT.layout()])).length) {
    const pre = await layoutDiff('layoutdiff_pre', base, join(OUT.check(), 'pre'));
    if (pre.code !== 0) return pre.code;
    moved = await LIB.moveEdits(pre.diff.replaced || []);
    if (moved) log(`-- export: ${moved} pieces were changed by their creator; their Library changes moved with them`);
  }
  const [gloves] = await existing([join(OUT.gloves(), 'map.json')]), [glovesF] = await existing([join(OUT.gloves('f'), 'map.json')]);
  const [handless] = await existing([join(OUT.handless(), 'list.json')]), [handlessF] = await existing([join(OUT.handless('f'), 'list.json')]);
  const maps = optDone ? await existing([OUT.optimised(), ...opt].map(d => join(d, 'combine_map.json'))) : [];
  const layouts = await existing([join(OUT.fit('m'), 'layout.json'), join(OUT.fit('f'), 'layout.json'), join(OUT.gloves(), 'layout.json'), join(OUT.handless(), 'layout.json'),
    join(OUT.gloves('f'), 'layout.json'), join(OUT.handless('f'), 'layout.json')]);
  const match = await existing(['m', 'f'].map(g => join(S.output, 'fit', `match_${g}.json`)));
  const pictures = await existing(['m', 'f'].map(g => join(OUT.pictures(), `pictures_${g}.json`)));
  const cfg = { library: OUT.library(), packs, sources: optDone ? src : null, maps, classify: OUT.analyse(), gloves: gloves || null, handless: handless || null, glovesF: glovesF || null, handlessF: handlessF || null,
    layout: OUT.layout(), base: base || null, layouts, match, pictures, waiting: waitingTops(),
    gta: S.gta, gameBuild: +S.gameBuild || 0, link: !!S.export.link, out: OUT.applied(), load: S.load };
  const path = join(OUT.jobs(), 'apply.json');
  const code = await engine('apply', ['apply', path], { path, text: JSON.stringify(cfg, null, 2) });
  if (code !== 0) return code;
  const fin = await layoutDiff('layoutdiff', join(OUT.applied(), 'layout.json'), OUT.check());
  if (fin.code !== 0) return fin.code;
  const diff = fin.diff, rep = await readJson(join(OUT.applied(), 'apply_report.json')) || {};
  // clothing loads in the locked order: the packs the live layout knows first, as they were, new packs last
  const live = ((await readJson(OUT.layout())) || {}).resources || [], names = packs.map(baseName);
  const order = [...live.filter(n => names.includes(n)), ...names.filter(n => !live.includes(n))];
  exportCheck = { diff, moved, skipped: rep.skipped || [], order, needsYes: moving(diff) + owned(diff.emptied).length + owned(diff.missing).length > 0, confirmed: false };
  return 0;
}

async function exportServer(check) {
  const folder = S.export.folder || '[purefx]', res = join(OUT.server(), 'resources', folder), whip = S.items.framework === 'whip';
  const ensure = [];
  // the models and textures of the export before go first: one that left the resource or went to another part would
  // still be streamed
  const copyRes = async (from, name) => {
    if ((await noResources([from])).length) return false;
    txt($('jobPhase'), 'Copying ' + name);
    if (name !== 'purefx_wardrobe' && !(await call('clearStream', { server: OUT.server(), folder, name, from }))) log(`-- export: ${name} is not inside the output folder, so its old files stay`);
    const n = await call('copy', { from, to: join(res, name) }); log(`-- export: ${name} (${n} files)`); ensure.push(name); return true;
  };
  for (const n of await call('clearParts', { server: OUT.server(), folder, names: check.order })) log(`-- export: ${n} is not part of this export any more: removed`);
  // clothing: the packs with the Library's edits, in the locked order
  for (const n of check.order) if (!(await copyRes(join(OUT.applied(), n), n))) throw new Error(`${n} is missing in ${OUT.applied()}.`);
  const clothing = ensure.length;
  // shirts with gloves (or the shirts as made), then the arms the shirts step made
  // the shirts with the arms without hands, else with gloves, else as the fit made them
  if (!(await copyRes(join(OUT.handless(), 'purefx_shirts'), 'purefx_shirts')) && !(await copyRes(join(OUT.gloves(), 'purefx_shirts'), 'purefx_shirts'))) { if (!(await copyRes(join(OUT.fit('m'), 'purefx_shirts'), 'purefx_shirts')) && S.gloves.shirts) await copyRes(S.gloves.shirts, 'purefx_shirts'); }
  await copyRes(join(OUT.fit('m'), 'purefx_torsos'), 'purefx_torsos');
  // the female shirts and torsos under their own names, or they would replace the male ones
  // women's shirts (with their gloves and arms without hands, when made) and torsos
  for (const from of [OUT.handless('f'), OUT.gloves('f'), OUT.fit('f')]) if (await copyRes(join(from, 'purefx_shirts_f'), 'purefx_shirts_f')) break;
  await copyRes(join(OUT.fit('f'), 'purefx_torsos_f'), 'purefx_torsos_f');
  for (const a of S.gloves.arms || []) { const dir = a.replace(/[\\/]stream[\\/]?$/i, ''); await copyRes(dir, dir.split(/[\\/]/).pop()); }
  // the wardrobe menu, with this run's pictures and glove list
  const wd = S.export.wardrobe;
  if (wd && await copyRes(wd, 'purefx_wardrobe')) {
    const picsTo = join(res, 'purefx_wardrobe', 'html', 'pics');
    const list = [];
    for (const f of ['pictures_m', 'pictures_f', 'glove_pictures_m', 'glove_pictures_f']) { const t = await call('readText', { path: join(OUT.pictures(), f + '.json') }); if (!t) continue; let rows = []; try { rows = JSON.parse(t); } catch { } for (const r of rows) list.push(r.file); }
    // the menu gets small pictures (every player downloads them); the inventory keeps the full ones
    if (list.length) {
      txt($('jobPhase'), 'Making menu pictures');
      for (const g of ['m', 'f']) {
        const [has] = await call('exists', { paths: [join(OUT.pictures(), g)] }); if (!has) continue;
        const code = await engine('menu pictures ' + g, ['thumbs', join(OUT.pictures(), g), join(picsTo, g), String(+S.export.thumbSize || 256), String(+S.export.thumbQuality || 75)]);
        if (code !== 0) throw new Error(`the menu pictures were not made: the engine ended with code ${code}`);
      }
    }
    const old = await call('readText', { path: join(picsTo, 'index.json') }); let idx = []; try { idx = JSON.parse(old || '[]'); } catch { }
    const have = new Set(idx.map(x => x.toLowerCase())); for (const f of list) if (!have.has(f.toLowerCase())) { idx.push(f); have.add(f.toLowerCase()); }
    await call('writeText', { path: join(picsTo, 'index.json'), text: JSON.stringify(idx) });
    // apply's files for the script (gloves, match and the rest, with the exported numbers); the wardrobe resource may
    // bring its own copies with the numbers of another setup, so those are removed first
    const scriptFiles = ['script_data.json', 'tattoos.json', ...['match', 'gear', 'gloves', 'handless', 'items'].flatMap(n => ['m', 'f'].map(g => `${n}_${g}.json`))];
    for (const f of scriptFiles) await call('removeFile', { path: join(res, 'purefx_wardrobe', 'data', f) });
    for (const f of await existing(scriptFiles.map(f => join(OUT.applied(), f)))) await call('copy', { from: f, to: join(res, 'purefx_wardrobe', 'data', baseName(f)) });
    await call('writeText', { path: join(res, 'purefx_wardrobe', 'data', 'options.json'), text: JSON.stringify(menuOptions(), null, 2) });
    if (whip) {
      const dir = join(res, 'purefx_wardrobe');
      await call('removeFile', { path: join(dir, 'fxmanifest.lua') });
      await call('copy', { from: join(dir, 'fxmanifest.whip.lua'), to: join(dir, 'fxmanifest.lua') });
      log('-- export: purefx_wardrobe uses its WHIP manifest');
    }
  }
  const mig = check.diff.migration;
  if (mig) await call('copy', { from: mig, to: join(OUT.migrations(), baseName(mig)) });
  if (check.diff.index) await call('copy', { from: check.diff.index, to: join(OUT.migrations(), 'index.json') });
  if (ensure.includes('purefx_wardrobe') && (await existing([OUT.migrations()])).length) await call('copy', { from: OUT.migrations(), to: join(res, 'purefx_wardrobe', 'data', 'migrations') });
  else if (mig) log('-- export: pieces moved, but the wardrobe resource is not exported, so nothing moves players\' saved clothing');
  // items: the inventory's files next to the resources, and the item list into the wardrobe (it puts items on)
  const inv = S.items.inventory;
  if (!['none', 'whip'].includes(inv)) {
    const [ok] = await call('exists', { paths: [join(OUT.items(), inv)] });
    if (ok) {
      await call('copy', { from: join(OUT.items(), inv), to: join(OUT.server(), 'items', inv) });
      if (ensure.includes('purefx_wardrobe')) await call('copy', { from: join(OUT.items(), inv, 'items.json'), to: join(res, 'purefx_wardrobe', 'data', 'items.json') }).catch(() => 0);
    }
  }
  const cfg = `# PureFX: add these lines to server.cfg, after your framework and inventory, in this order\n# (the clothing order decides the drawable numbers players see; keep it, and add new packs only at the end)\n` + ensure.map(n => `ensure ${n}`).join('\n') + '\n'
    + (whip && ensure.includes('purefx_wardrobe') ? '# WHIP shows the PureFX inventory screen\nsetr whip_inventory_renderer purefx_wardrobe\n' : '');
  await call('writeText', { path: join(OUT.server(), 'server.cfg.txt'), text: cfg });
  await call('writeText', { path: join(OUT.server(), 'README.txt'), text: `PureFX Clothing System server folder (${new Date().toLocaleString()})\n\n1. Copy resources\\${S.export.folder || '[purefx]'} into your server's resources folder, on the same drive as the server's cache folder.\n2. Add the lines in server.cfg.txt to server.cfg.\n3. Items: ${whip ? 'the script adds its clothing item to WHIP itself.' : 'see items\\<inventory>\\HOW-TO.txt.'}\n4. Restart the server. Players open the wardrobe with /wardrobe (F3).\n\nKeep the clothing lines in server.cfg in the order written, with new packs at the end. The order decides the numbers every piece of clothing has in the game: change it and players' saved clothes and outfits (in PureFX and in other scripts) point at different clothes.\n` });
  // the export is live now: the next one keeps every piece where this one put it
  await call('copy', { from: join(OUT.applied(), 'layout.json'), to: OUT.layout() });
  log(`-- export: ${ensure.length} resources in ${res} (${clothing} clothing, in the locked order)`);
}

// the server folder again for GTA V Enhanced: models and textures converted into stream_enhanced, everything else as it
// is. Not tested on an Enhanced server.
async function exportEnhanced() {
  const out = OUT.serverEnhanced(), path = join(OUT.jobs(), 'gen9.json');
  const code = await engine('enhanced copy', ['gen9', path], { path, text: JSON.stringify({ from: OUT.server(), out, load: S.load }, null, 2) });
  if (code !== 0) return code;
  const rep = (await readJson(join(out, 'enhanced_report.json'))) || { ymt: 0, problems: [] };
  const ensure = (await call('readText', { path: join(OUT.server(), 'server.cfg.txt') })) || '';
  await call('writeText', { path: join(out, 'server.cfg.txt'), text: '# PureFX for GTA V Enhanced. NOT TESTED: no one has run it on an Enhanced server yet.\n' +
    `# Cfx.re asks for one MetaDataStore slot per clothing .ymt file. This export has ${rep.ymt}.\nincrease_pool_size "MetaDataStore" ${rep.ymt}\n\n` + ensure });
  await call('writeText', { path: join(out, 'README.txt'), text: `PureFX Clothing System, GTA V Enhanced copy (${new Date().toLocaleString()})\n\n` +
    'NOT TESTED. No one has run a PureFX export on a GTA V Enhanced server yet. Try it on a test server first, never on a live one.\n\n' +
    `1. The server must run Cfx Server (cfx-server), its newest build. Enhanced runs only the newest game build (${NEWEST_BUILD}).\n` +
    `2. Copy resources\\${S.export.folder || '[purefx]'} into the server's resources folder, on the same drive as the server's cache folder.\n` +
    '3. Add the lines in server.cfg.txt to server.cfg, in the order written.\n' +
    '4. Cfx.re said in November 2026 that clothing on Enhanced needs a license key with a subscription; fewer player slots do not help.\n' +
    '5. Never put this copy and the Legacy copy on one server: their resources have the same names.\n\n' +
    'enhanced_report.json lists every file that was converted, changed or left out. A file left out shows nothing in game.\n' });
  log(`-- export: Enhanced copy in ${out} (${rep.converted || 0} files converted, ${rep.problems.length} left out; not tested in game)`);
  return 0;
}

// ================================================================= start
function fillDefaults() {
  S.status = S.status || {};
  const d = (ENV && ENV.data) || {};
  if (!S.engine || !/purefx-engine\.exe$/i.test(S.engine)) S.engine = ENV.engine;
  if (!S.pictures.posesM) S.pictures.posesM = d.posesM;
  if (!S.pictures.posesF) S.pictures.posesF = d.posesF;
  if (!S.export.wardrobe) S.export.wardrobe = d.wardrobe;
  if (!S.gloves.template) S.gloves.template = d.ymtTemplate;
  if (!S.gloves.list) S.gloves.list = d.glovesM;
  if (!S.fit.pipeline) S.fit.pipeline = d.pipeline;
  S._genders = S.genders.m && S.genders.f ? 'both' : S.genders.m ? 'm' : 'f';
}
async function openProject(name) {
  if (saveT) await saveNow();
  const r = await call('loadSettings', name ? { name } : {});
  S = DEFAULTS(); NAME = (r && r.name) || 'Default';
  if (r && r.settings) merge(S, r.settings);
  fillDefaults(); await freshProject();
  if (r && r.bad) { const t = `The settings of ${NAME} could not be read`; dock('bad', t, `The file is kept as ${r.bad}`, 0, ''); toast(t + `. The file is kept as ${r.bad}.`, true); log(`!! ${t}: kept as ${r.bad}`); }
}
// everything the app holds of the open project's output folder, read again when the project or the folder changes
async function freshProject() {
  exportCheck = lastExport = null;
  await unpause();
  await checkGameData().catch(e => log('!! ' + e.message));
  await LIB.reload();
  await loadRun();
  railStates();
}
const setUp = () => !!(S.gta && S.output && S.packs.length);

// ---- the window: the top bar moves it, double-click maximises; the edge zones resize it
function wireWindow() {
  document.addEventListener('mousedown', e => {
    if (e.button !== 0) return;
    const rz = e.target.closest('[data-rz]'); if (rz) { e.preventDefault(); win('resize', rz.dataset.rz); return; }
    const d = e.target.closest('[data-drag]');
    if (!d || e.target.closest('button, input, .dd')) return;
    e.preventDefault(); win(e.detail === 2 ? 'max' : 'drag');
  });
  for (const b of document.querySelectorAll('[data-win]')) b.onclick = () => win(b.dataset.win);
}

async function start() {
  ENV = await call('getEnv');
  await openProject();
  if (S.setupDone || setUp()) page = 'library'; else page = 'project';
  wireWindow();
  call('sysCheck', { exe: S.engine }).catch(e => ({ ok: false, problems: [`PureFX could not check this PC: ${e.message}`] })).then(r => { SYSINFO = r || {}; if (page === 'project' && !job) render(); });
  $('btnRunAll').onclick = runAll;
  $('btnUpdate').onclick = installUpdate;
  if (S.updates.check !== false) checkUpdates(false);
  $('btnFind').onclick = openPalette;
  $('btnCancel').onclick = stopRun;
  $('btnPause').onclick = pauseButton;
  $('btnResume').onclick = continueRun;
  setInterval(watchBusy, 5000);
  $('btnLog').onclick = () => { $('log').hidden = !$('log').hidden; if (!$('log').hidden) { const pre = $('logText'); pre.textContent = logLines.join('\n'); pre.scrollTop = pre.scrollHeight; } };
  $('btnLogClose').onclick = () => { $('log').hidden = true; };
  $('btnLogClear').onclick = () => { logLines.length = 0; $('logText').textContent = ''; txt($('logInfo'), ''); };
  $('btnReport').onclick = () => copyReport(lastStep, lastErr);
  $('btnLogReport').onclick = () => copyReport(lastStep, lastErr);
  document.addEventListener('click', e => { if (!$('menu').contains(e.target)) closeMenu(); if (!e.target.closest('.pop, .link')) closePop(); });
  window.addEventListener('resize', () => { closeMenu(); closePop(); glideAll(); });
  document.addEventListener('keydown', e => {
    const typing = /INPUT|TEXTAREA/.test(document.activeElement.tagName);
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); openPalette(); return; }
    if ($('pal')) {
      if (e.key === 'Escape') closePalette();
      else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); palHot = Math.max(0, Math.min(palItems.length - 1, palHot + (e.key === 'ArrowDown' ? 1 : -1))); palRender(); }
      else if (e.key === 'Enter') palPick(palHot);
      return;
    }
    if (e.key === 'Escape') {
      if (!$('menu').hidden) { closeMenu(); return; }
      if ($('pop')) { closePop(); return; }
      if (!$('log').hidden) { $('log').hidden = true; return; }
    }
    if (!typing || e.key === 'Escape') LIB.key(e);
  });
  save(); rail(); await render();
  if (!S.setupDone && !setUp()) openGuide();
}
start().catch(e => toast('PureFX could not start: ' + e.message, true));
