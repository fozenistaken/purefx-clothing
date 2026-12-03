'use strict';
const CMP = { rows: [], answers: {}, at: 0, open: null };
const CMP_KIND = {
  same: { title: 'Same piece again', into: 'You already have', main: ['skip', 'Skip'], other: ['add', 'Add anyway'] },
  variant: { title: 'Same model, other colours', into: 'Goes into', main: ['merge', 'Merge'], other: ['separate', 'Keep separate'] },
};

async function loadWaiting() {
  CMP.rows = []; CMP.answers = {}; CMP.at = 0;
  if (!S.output) return;
  const t = await call('readText', { path: join(OUT.waiting(), 'waiting.json') });
  try { CMP.rows = t ? JSON.parse(t) : []; } catch { }
}

function waitingBar() {
  const r = el('div', 'hint'), n = CMP.rows.length;
  r.appendChild(txt(el('span'), `${n} piece${n === 1 ? ' matches one' : 's match ones'} you have.`));
  r.appendChild(btn('Compare', null, openCompare, 'small'));
  return r;
}

function closeCompare() {
  const o = CMP.open; if (!o) return;
  CMP.open = null;
  document.removeEventListener('keydown', o.keys, true);
  for (const s of o.sides) s.stop();
  o.ov.remove();
  for (const f of o.made) call('removeFile', { path: f }).catch(() => 0);
}

function compareSide(o, caption, name, key, g, textures, colours, waiting) {
  const card = el('div', 'cmp-side'), head = el('div', 'cmp-name'), stage = el('div', 'stagebox'), sws = el('div', 'sws');
  head.append(txt(el('span', 'muted'), caption), txt(el('b'), name));
  card.append(head, stage, sws);
  const note = txt(el('span', 'stage-note'), ''), box = el('div', 'cmp-view');
  stage.append(box, note);
  const side = { card, want: 0, shown: -1, alive: true, view: null };
  const paint = () => sws.querySelectorAll('.swt').forEach((b, i) => b.classList.toggle('is-active', i === side.want));
  for (let i = 0; i < textures; i++) {
    const c = (colours || []).find(x => x.texture === i), letter = String.fromCharCode(97 + i);
    const b = el('button', 'swt', c ? '' : letter);
    if (c) { b.style.background = c.main; b.title = c.name; }
    b.setAttribute('aria-label', `Colour ${letter}${c ? ', ' + c.name : ''}`);
    b.onclick = () => { side.want = i; paint(); o.turn(); };
    sws.appendChild(b);
  }
  paint();
  side.draw = async () => {
    const tex = side.want;
    txt(note, S.gta ? 'Making the 3D view' : 'Pick the GTA V folder in Project to see this in 3D.');
    if (!S.gta) { side.shown = tex; return; }
    const file = join(S.output, '_scene', `${waiting ? 'wait_' + o.stamp + '_' : 'alone_'}${key.replace(/[:|]/g, '_')}_t${tex}.glb`);
    if (waiting) o.made.add(file);
    const url = await compareScene(key, g, tex, file);
    if (!side.alive) return;
    side.shown = tex;
    if (!url) { txt(note, 'No 3D view. The log says why.'); return; }
    if (!side.view) { side.view = window.PFX3D.open(box); for (const s of o.sides) if (s !== side && s.view) { side.view.follow(s.view); s.view.follow(side.view); } }
    txt(note, await side.view.show(url) ? '' : 'No 3D view. The log says why.');
  };
  side.stop = () => { side.alive = false; if (side.view) side.view.stop(); };
  return side;
}

async function compareScene(key, g, tex, out) {
  const [have] = await call('exists', { paths: [out] });
  if (have) return fileUrl(out);
  while (job || L.viewBusy) { if (!CMP.open) return null; await new Promise(r => setTimeout(r, 150)); }
  return makeScene(g, async () => [...await scenePacks(), OUT.waiting()], [{ key, texture: tex }], out);
}

function openCompare() {
  if (CMP.open || !CMP.rows.length) return;
  const ov = el('div', 'compare'), o = { ov, sides: [], made: new Set(), stamp: Date.now(), busy: false, keys: null };
  o.turn = async () => {
    if (o.busy) return;
    o.busy = true;
    try { for (let s; CMP.open === o && (s = o.sides.find(x => x.want !== x.shown));) await s.draw(); } finally { o.busy = false; }
  };
  o.keys = e => { if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); closeCompare(); } };
  document.addEventListener('keydown', o.keys, true);
  CMP.open = o;
  document.querySelector('.main').appendChild(ov);
  drawCompare();
}

function keyName(key) { const k = key.split(':'); return `${(SLOT[k[2]] || [0, 0, 'Piece'])[2]} ${k[3]}`; }

function drawCompare() {
  const o = CMP.open, row = CMP.rows[CMP.at], k = CMP_KIND[row.kind];
  for (const s of o.sides) s.stop();
  o.ov.innerHTML = '';
  const g = row.key[0], mine = L.pieces.find(p => p.key === row.into);
  const left = compareSide(o, 'New', row.from.split(/[\\/]/).slice(-2).join(' / ').replace(/\.ydd(\.xml)?$/i, ''), row.key, g, row.textures, row.colours, true);
  const right = compareSide(o, k.into, mine ? nameOf(mine) : keyName(row.into), row.into, g, row.intoTextures || (mine ? mine.textures : 1), row.intoColours && row.intoColours.length ? row.intoColours : mine ? mine.colours : [], false);
  o.sides = [left, right];
  const head = el('div', 'cmp-head'), acts = el('div', 'row');
  const title = el('div', 'row'); title.append(txt(el('h2'), k.title), txt(el('span', 'muted num'), `${CMP.at + 1} of ${CMP.rows.length}`));
  acts.appendChild(btn('Later', null, closeCompare));
  head.append(title, acts);
  const pair = el('div', 'cmp-pair'); pair.append(left.card, right.card);
  const foot = el('div', 'cmp-foot'), rest = CMP.rows.slice(CMP.at + 1).filter(r => r.kind === row.kind).length;
  let all = false;
  if (rest) {
    const c = el('button', 'chip', `Do this for the other ${rest} too`);
    c.onclick = () => { all = !all; c.classList.toggle('on', all); };
    foot.appendChild(c);
  }
  const sp = el('span'); sp.style.flex = '1'; foot.appendChild(sp);
  for (const [what, label, cls] of [[...k.other, ''], [...k.main, 'primary']]) foot.appendChild(btn(label, null, () => answerCompare(what, all), cls));
  o.ov.append(head, pair, foot);
  o.turn();
}

function answerCompare(what, all) {
  const kind = CMP.rows[CMP.at].kind;
  for (let i = CMP.at; i < CMP.rows.length; i++) if (i === CMP.at || (all && CMP.rows[i].kind === kind)) CMP.answers[CMP.rows[i].key] = what;
  const next = CMP.rows.findIndex(r => !CMP.answers[r.key]);
  if (next >= 0) { CMP.at = next; drawCompare(); return; }
  const answers = CMP.answers;
  closeCompare();
  addAnswers(answers);
}

async function addAnswers(answers) {
  while (job || L.viewBusy) await new Promise(r => setTimeout(r, 100));
  L.importAnswers = answers;
  if (page !== 'library') go('library');
  runSteps(['import']);
}

async function runAnswers() {
  const answers = L.importAnswers, rows = CMP.rows, into = OUT.added(), path = join(OUT.jobs(), 'import.json');
  L.importAnswers = null;
  const code = await engine('import', ['import', path], { path, text: JSON.stringify({ into, pending: OUT.waiting(), answers }, null, 2) });
  if (code !== 0) throw new Error(`the engine ended with code ${code}`);
  let rep = { added: [], merged: [] };
  try { rep = JSON.parse(await call('readText', { path: join(into, 'import_report.json') })); } catch { }
  await LIB.moveEdits((rep.merged || []).map(m => ({ key: m.key, oldFingerprint: m.oldFingerprint, newFingerprint: m.fingerprint })));
  for (const m of rep.merged || []) {
    const p = L.pieces.find(x => x.key === m.key); if (!p) continue;
    p.print = m.fingerprint;
    for (const r of rows.filter(x => x.into === m.key && answers[x.key] === 'merge')) {
      p.textures = Math.max(p.textures, r.intoTextures);
      p.colours = [...(p.colours.length ? p.colours : r.intoColours), ...r.colours.map(c => ({ ...c, texture: p.textures + c.texture }))];
      p.textures += r.textures;
    }
  }
  for (const a of rep.added || []) if (!L.pieces.some(p => p.key === a.key)) L.pieces.push(fromClassify({ key: a.key, fingerprint: a.fingerprint, slot: a.slot, pack: into.split(/[\\/]/).pop(), finds: [] }));
  indexPieces();
  await loadWaiting();
  const n = what => Object.values(answers).filter(x => x === what).length, said = [['merge', 'merged'], ['separate', 'kept separate'], ['add', 'added again'], ['skip', 'skipped']].filter(([w]) => n(w)).map(([w, l]) => `${n(w)} ${l}`);
  toast(cap(said.join(', ')) + '.');
  return 0;
}
