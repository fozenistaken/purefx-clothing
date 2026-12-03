// Torso shaping in the 3D view: the torso from the engine's `shape mesh` file, skinned on the scene's skeleton, edited with
// window.SHAPE. Every edit is made in the bind pose, so it holds in every animation.
import * as THREE from 'three';

const TOOLS = [['move', 'Move', 'G'], ['push', 'Push', 'P'], ['smooth', 'Smooth', 'S'], ['extend', 'Extend', 'E'], ['select', 'Select', 'B'], ['lasso', 'Lasso', 'L']];
const STEP = 0.0006, EXTEND_PER_PX = 0.0004, UNDO = 50, ACCENT = 0x8fb8ff;
// the scene file stores the game's (x, y, z) as (-x, z, y), with its bone matrices to match
function toScene(src, out) { for (let i = 0; i < src.length; i += 3) { out[i] = -src[i]; out[i + 1] = src[i + 2]; out[i + 2] = src[i + 1]; } return out; }
const fromScene = d => [-d[0], d[2], d[1]];

export function startEdit(view, box, meshJson, { save, close, notify }) {
  const SHAPE = window.SHAPE;
  const torso = [];
  view.scene.traverse(o => { if (o.isSkinnedMesh && o.name.startsWith('3|')) torso.push(o); });
  if (!torso.length) return null;
  const M = SHAPE.load(meshJson);
  const skel = torso[0].skeleton, bindMatrix = torso[0].bindMatrix.clone(), bindInverse = bindMatrix.clone().invert();
  const san = THREE.PropertyBinding.sanitizeNodeName;
  const boneIdx = M.meta.bones.map(n => Math.max(0, skel.bones.findIndex(b => b.name === san(n))));
  const parent = torso[0].parent;
  torso.forEach(o => { o.visible = false; });

  // the poke check: the top (and undershirt) drawn alone into a depth picture each frame; torso in front of it = yellow,
  // the inside of the top in view = red
  const cover = []; view.scene.traverse(o => { if (o.isMesh && /^(11|8)\|/.test(o.name)) cover.push(o); });
  const depth = new THREE.WebGLRenderTarget(2, 2, { depthTexture: new THREE.DepthTexture(2, 2), samples: 0 });
  const poke = { on: { value: get('shape.pokes') === false ? 0 : 1 }, depth: { value: depth.depthTexture }, size: { value: new THREE.Vector2(1, 1) }, mask: { value: 0 },
    near: { value: view.camera.near }, far: { value: view.camera.far } };
  const LAYER = 7;
  const inject = (m, part) => {
    const c = m.clone();
    c.onBeforeCompile = sh => {
      Object.assign(sh.uniforms, { pokeOn: poke.on, pokeDepth: poke.depth, pokeSize: poke.size, pokeMask: poke.mask, pokeNear: poke.near, pokeFar: poke.far });
      sh.fragmentShader = sh.fragmentShader
        .replace('void main() {', 'uniform float pokeOn, pokeMask, pokeNear, pokeFar; uniform sampler2D pokeDepth; uniform vec2 pokeSize;\n#include <packing>\nvoid main() {')
        .replace(/}\s*$/, part + '\n}');
    };
    c.customProgramCacheKey = () => 'poke' + part.length;
    return c;
  };
  const SKIN = `
    float pd = texture2D(pokeDepth, gl_FragCoord.xy / pokeSize).r;
    float ahead = perspectiveDepthToViewZ(gl_FragCoord.z, pokeNear, pokeFar) - perspectiveDepthToViewZ(pd, pokeNear, pokeFar);
    bool pk = pokeOn > 0.5 && pd < 0.99999 && ahead > 0.002 && ahead < 0.03;
    if (pk) gl_FragColor.rgb = mix(gl_FragColor.rgb, vec3(1.0, 0.82, 0.1), 0.85);
    if (pokeMask > 0.5) gl_FragColor = pk ? vec4(1.0, 1.0, 0.0, 1.0) : vec4(0.0, 0.0, 0.0, 1.0);`;
  const CLOTH = `
    bool gap = pokeOn > 0.5 && !gl_FrontFacing;
    if (gap) gl_FragColor.rgb = mix(gl_FragColor.rgb, vec3(1.0, 0.25, 0.25), 0.8);
    if (pokeMask > 0.5) gl_FragColor = gap ? vec4(1.0, 0.0, 0.0, 1.0) : vec4(0.0, 0.0, 0.0, 1.0);`;
  const mats = torso.map(o => inject(o.material, SKIN));
  const clothWas = cover.map(o => o.material);
  cover.forEach(o => { o.material = Array.isArray(o.material) ? o.material.map(m => inject(m, CLOTH)) : inject(o.material, CLOTH); o.layers.enable(LAYER); });
  const depthMat = new THREE.MeshDepthMaterial({ side: THREE.DoubleSide });
  view.beforeRender = () => {
    if (!poke.on.value) return;
    const r = view.renderer, sz = r.getDrawingBufferSize(new THREE.Vector2());
    poke.size.value.copy(sz); poke.near.value = view.camera.near; poke.far.value = view.camera.far;
    if (depth.width !== sz.x || depth.height !== sz.y) depth.setSize(sz.x, sz.y);
    const was = view.camera.layers.mask, bg = view.scene.background;
    view.camera.layers.set(LAYER); view.scene.overrideMaterial = depthMat; view.scene.background = null;
    r.setRenderTarget(depth); r.clear(); r.render(view.scene, view.camera); r.setRenderTarget(null);
    view.camera.layers.mask = was; view.scene.overrideMaterial = null; view.scene.background = bg;
  };
  // pixels in the last view: { yellow: skin through the top, red: inside of the top showing }
  function pokeCount() {
    const r = view.renderer, sz = r.getDrawingBufferSize(new THREE.Vector2()), t = new THREE.WebGLRenderTarget(sz.x, sz.y);
    const hidden = []; view.scene.traverse(o => { if (o.isMesh && o.visible && o !== mesh && !cover.includes(o)) { hidden.push(o); o.visible = false; } });
    const bg = view.scene.background; view.scene.background = new THREE.Color(0, 0, 0);
    const wasOn = poke.on.value; poke.on.value = 1; poke.mask.value = 1;
    view.beforeRender(); r.setRenderTarget(t); r.clear(); r.render(view.scene, view.camera); r.setRenderTarget(null);
    const px = new Uint8Array(sz.x * sz.y * 4); r.readRenderTargetPixels(t, 0, 0, sz.x, sz.y, px);
    poke.mask.value = 0; poke.on.value = wasOn; view.scene.background = bg; hidden.forEach(o => { o.visible = true; }); t.dispose();
    let yellow = 0, red = 0; for (let i = 0; i < px.length; i += 4) { if (px[i] > 128 && px[i + 1] > 128) yellow++; else if (px[i] > 128) red++; }
    return { yellow, red };
  }

  let geo = null, mesh = null, order = [], selMesh = null;
  const sel = new Set(), undo = [], redo = [];
  const state = { tool: 'push', size: () => (+get('shape.brush') || 3) / 100, strength: () => (+get('shape.strength') || 50) / 50, mirror: () => !!get('shape.mirror') };

  function build() {
    order = Array.from({ length: M.t.length / 3 }, (_, f) => f).sort((a, b) => M.tp[a] - M.tp[b] || a - b);
    const idx = new Uint32Array(order.length * 3);
    order.forEach((f, i) => { idx[i * 3] = M.t[f * 3]; idx[i * 3 + 1] = M.t[f * 3 + 1]; idx[i * 3 + 2] = M.t[f * 3 + 2]; });
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(toScene(M.p, new Float32Array(M.p.length)), 3));
    g.setAttribute('normal', new THREE.BufferAttribute(toScene(M.n, new Float32Array(M.n.length)), 3));
    g.setAttribute('uv', new THREE.Float32BufferAttribute(M.uv, 2));
    g.setAttribute('skinIndex', new THREE.Uint16BufferAttribute(M.j.map(b => boneIdx[b] ?? 0), 4));
    g.setAttribute('skinWeight', new THREE.Float32BufferAttribute(M.w.map(x => x / 255), 4));
    g.setIndex(new THREE.BufferAttribute(idx, 1));
    for (let i = 0; i < order.length;) {
      let j = i; while (j < order.length && M.tp[order[j]] === M.tp[order[i]]) j++;
      g.addGroup(i * 3, (j - i) * 3, Math.min(M.tp[order[i]], mats.length - 1)); i = j;
    }
    if (geo) geo.dispose();
    geo = g;
    if (!mesh) {
      mesh = new THREE.SkinnedMesh(geo, mats);
      mesh.frustumCulled = false; mesh.position.copy(torso[0].position); mesh.quaternion.copy(torso[0].quaternion); mesh.scale.copy(torso[0].scale);
      parent.add(mesh); mesh.updateMatrixWorld(true); mesh.bind(skel, bindMatrix);
    } else mesh.geometry = geo;
    drawSelection();
  }
  function refresh() {
    toScene(M.p, geo.attributes.position.array); geo.attributes.position.needsUpdate = true;
    toScene(M.n, geo.attributes.normal.array); geo.attributes.normal.needsUpdate = true;
    if (selMesh) selMesh.geometry.attributes.position.needsUpdate = true;
  }
  function drawSelection() {
    if (selMesh) { parent.remove(selMesh); selMesh.geometry.dispose(); selMesh = null; }
    if (!sel.size) return;
    const idx = []; for (const f of sel) idx.push(M.t[f * 3], M.t[f * 3 + 1], M.t[f * 3 + 2]);
    const g = new THREE.BufferGeometry();
    for (const k of ['position', 'normal', 'skinIndex', 'skinWeight']) g.setAttribute(k, geo.attributes[k]);
    g.setIndex(idx);
    selMesh = new THREE.SkinnedMesh(g, new THREE.MeshBasicMaterial({ color: ACCENT, transparent: true, opacity: 0.45, polygonOffset: true, polygonOffsetFactor: -2, depthWrite: false }));
    selMesh.frustumCulled = false; selMesh.position.copy(mesh.position); selMesh.quaternion.copy(mesh.quaternion); selMesh.scale.copy(mesh.scale);
    parent.add(selMesh); selMesh.updateMatrixWorld(true); selMesh.bind(skel, bindMatrix);
  }
  build();

  const remember = () => { undo.push(SHAPE.snapshot(M)); if (undo.length > UNDO) undo.shift(); redo.length = 0; sync(); };
  const back = (from, to) => { if (!from.length) return; const topoBefore = M.topo; to.push(SHAPE.snapshot(M)); SHAPE.restore(M, from.pop()); if (M.topo !== topoBefore || geo.attributes.position.count !== M.p.length / 3) { sel.clear(); build(); } else refresh(); sync(); };

  // picking: the triangle under the mouse, as bind-pose point and nearest welded point
  const ray = new THREE.Raycaster(), ndc = new THREE.Vector2(), canvas = view.renderer.domElement;
  function hit(e) {
    const r = canvas.getBoundingClientRect();
    ndc.set(((e.clientX - r.left) / r.width) * 2 - 1, -((e.clientY - r.top) / r.height) * 2 + 1);
    ray.setFromCamera(ndc, view.camera);
    mesh.computeBoundingSphere();
    const h = ray.intersectObject(mesh, false)[0]; if (!h) return null;
    const f = order[h.faceIndex], vs = [M.t[f * 3], M.t[f * 3 + 1], M.t[f * 3 + 2]], b = h.barycoord || new THREE.Vector3(1 / 3, 1 / 3, 1 / 3);
    const w = [b.x, b.y, b.z], at = [0, 0, 0];
    vs.forEach((v, k) => { for (let c = 0; c < 3; c++) at[c] += M.p[v * 3 + c] * w[k]; });
    const v = vs[w.indexOf(Math.max(...w))];
    return { f, v, q: M.weld[v], at, world: h.point.clone() };
  }
  // a world-space move as a bind-pose move for vertex v (the inverse of its blended bone matrix)
  function toBind(v, d) {
    const L = new THREE.Matrix4().set(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), m = new THREE.Matrix4();
    for (let k = 0; k < 4; k++) {
      const w = M.w[v * 4 + k] / 255; if (!w) continue;
      const bi = boneIdx[M.j[v * 4 + k]]; m.multiplyMatrices(skel.bones[bi].matrixWorld, skel.boneInverses[bi]);
      for (let i = 0; i < 16; i++) L.elements[i] += m.elements[i] * w;
    }
    const full = new THREE.Matrix4().multiplyMatrices(mesh.matrixWorld, bindInverse).multiply(L).multiply(bindMatrix);
    const lin = new THREE.Matrix3().setFromMatrix4(full).invert();
    return fromScene(d.clone().applyMatrix3(lin).toArray());
  }
  const within = (at, radius) => { const out = []; for (let q = 0; q < M.P; q++) if (M.pv[q].length) { const p = SHAPE.pos(M, q); if (Math.hypot(p[0] - at[0], p[1] - at[1], p[2] - at[2]) < radius) out.push(q); } return out; };
  const trisNear = (at, radius) => { const out = []; for (let f = 0; f < M.t.length / 3; f++) { const c = [0, 1, 2].map(k => (M.p[M.t[f * 3] * 3 + k] + M.p[M.t[f * 3 + 1] * 3 + k] + M.p[M.t[f * 3 + 2] * 3 + k]) / 3); if (Math.hypot(c[0] - at[0], c[1] - at[1], c[2] - at[2]) < radius) out.push(f); } return out; };

  // ring on the surface showing the brush size
  const ring = new THREE.Mesh(new THREE.RingGeometry(0.96, 1, 48), new THREE.MeshBasicMaterial({ color: ACCENT, transparent: true, opacity: 0.85, depthTest: false, side: THREE.DoubleSide }));
  ring.renderOrder = 10; ring.visible = false; view.scene.add(ring);
  function showRing(e) {
    if (!['move', 'push', 'smooth', 'select'].includes(state.tool)) { ring.visible = false; return; }
    const r = canvas.getBoundingClientRect();
    ndc.set(((e.clientX - r.left) / r.width) * 2 - 1, -((e.clientY - r.top) / r.height) * 2 + 1);
    ray.setFromCamera(ndc, view.camera); mesh.computeBoundingSphere();
    const h = ray.intersectObject(mesh, false)[0];
    ring.visible = !!h; if (!h) return;
    ring.position.copy(h.point); ring.lookAt(h.point.clone().add(h.face ? h.face.normal.clone().transformDirection(mesh.matrixWorld) : view.camera.position.clone().sub(h.point)));
    ring.scale.setScalar(state.tool === 'move' && state.size() === 0 ? 0.004 : state.size());
  }

  // lasso drawn in screen space
  const lassoSvg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'); lassoSvg.classList.add('lasso');
  const lassoPath = document.createElementNS('http://www.w3.org/2000/svg', 'polyline'); lassoSvg.appendChild(lassoPath);
  function lassoPick(points) {
    const r = canvas.getBoundingClientRect(), v = new THREE.Vector3(), a = new THREE.Vector3(), b = new THREE.Vector3(), c = new THREE.Vector3();
    const inside = (x, y) => { let k = false; for (let i = 0, j = points.length - 1; i < points.length; j = i++) { const [xi, yi] = points[i], [xj, yj] = points[j]; if ((yi > y) !== (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) k = !k; } return k; };
    const posed = i => mesh.getVertexPosition(i, new THREE.Vector3()).applyMatrix4(mesh.matrixWorld);
    const picked = [];
    for (let f = 0; f < M.t.length / 3; f++) {
      a.copy(posed(M.t[f * 3])); b.copy(posed(M.t[f * 3 + 1])); c.copy(posed(M.t[f * 3 + 2]));
      const mid = v.copy(a).add(b).add(c).divideScalar(3), n = new THREE.Vector3().subVectors(b, a).cross(new THREE.Vector3().subVectors(c, a));
      if (n.dot(new THREE.Vector3().subVectors(view.camera.position, mid)) <= 0) continue;
      const s = mid.clone().project(view.camera), x = (s.x + 1) / 2 * r.width + r.left, y = (1 - s.y) / 2 * r.height + r.top;
      if (inside(x, y)) picked.push(f);
    }
    return picked;
  }

  // strokes
  let stroke = null;
  function down(e) {
    if (e.button !== 0 || e.altKey) return;
    if (state.tool === 'lasso') { stroke = { pts: [[e.clientX, e.clientY]], add: !e.ctrlKey }; box.appendChild(lassoSvg); drawLasso(); capture(e); return; }
    const h = hit(e); if (!h) return;
    if (state.tool === 'extend') {
      if (!sel.size) { notify('Pick the faces to extend first: use Select or Lasso.'); return; }
      remember(); const made = SHAPE.extrude(M, [...sel], 0);
      stroke = { y: e.clientY, made: made.map(q => ({ q, base: SHAPE.pos(M, q), n: normalAt(q) })) };
      build(); capture(e); return;
    }
    if (state.tool !== 'select') remember();
    stroke = { wasPaused: view.paused, last: h, plane: new THREE.Plane().setFromNormalAndCoplanarPoint(view.camera.getWorldDirection(new THREE.Vector3()), h.world), remove: e.ctrlKey };
    view.paused = true;
    apply(e, h); capture(e);
  }
  function normalAt(q) { const v = M.pv[q][0]; return [M.n[v * 3], M.n[v * 3 + 1], M.n[v * 3 + 2]]; }
  function capture(e) { try { canvas.setPointerCapture(e.pointerId); } catch { } view.controls.enabled = false; }
  function apply(e, h) {
    const sym = state.mirror(), size = state.size();
    if (state.tool === 'push') SHAPE.push(M, h.at, size, (e.shiftKey ? 1 : -1) * STEP * state.strength(), sym);
    else if (state.tool === 'smooth') SHAPE.smooth(M, within(h.at, size), Math.min(1, 0.5 * state.strength()), sym);
    else if (state.tool === 'select') { for (const f of trisNear(h.at, size)) stroke.remove ? sel.delete(f) : sel.add(f); drawSelection(); sync(); return; }
    refresh();
  }
  function move(e) {
    showRing(e);
    if (!stroke) return;
    if (state.tool === 'lasso') { stroke.pts.push([e.clientX, e.clientY]); drawLasso(); return; }
    if (state.tool === 'extend') {
      const d = (stroke.y - e.clientY) * EXTEND_PER_PX;
      for (const { q, base, n } of stroke.made) for (const v of M.pv[q]) for (let k = 0; k < 3; k++) M.p[v * 3 + k] = base[k] + n[k] * d;
      SHAPE.normals(M, stroke.made.map(x => x.q)); refresh(); return;
    }
    if (state.tool === 'move') {
      const r = canvas.getBoundingClientRect();
      ndc.set(((e.clientX - r.left) / r.width) * 2 - 1, -((e.clientY - r.top) / r.height) * 2 + 1); ray.setFromCamera(ndc, view.camera);
      const to = ray.ray.intersectPlane(stroke.plane, new THREE.Vector3()); if (!to) return;
      const d = toBind(stroke.last.v, to.clone().sub(stroke.last.world));
      SHAPE.move(M, [stroke.last.q], d, state.size(), 'smooth', state.mirror()); stroke.last.world = to; refresh(); return;
    }
    const h = hit(e); if (h) apply(e, h);
  }
  function up(e) {
    if (!stroke) return;
    if (state.tool === 'lasso') {
      lassoSvg.remove();
      if (stroke.pts.length > 2) { for (const f of lassoPick(stroke.pts)) stroke.add ? sel.add(f) : sel.delete(f); drawSelection(); }
    }
    if (stroke.wasPaused !== undefined) view.paused = stroke.wasPaused;
    stroke = null; view.controls.enabled = true; sync();
    try { if (canvas.hasPointerCapture(e.pointerId)) canvas.releasePointerCapture(e.pointerId); } catch { }
  }
  function drawLasso() { lassoPath.setAttribute('points', stroke.pts.map(([x, y]) => { const r = box.getBoundingClientRect(); return `${x - r.left},${y - r.top}`; }).join(' ')); }
  const onWheel = e => { if (!e.altKey) return; e.preventDefault(); e.stopPropagation(); set('shape.brush', Math.min(15, Math.max(0.5, (+get('shape.brush') || 3) * (e.deltaY < 0 ? 1.1 : 0.9)))); sync(); showRing(e); };
  canvas.addEventListener('pointerdown', down); canvas.addEventListener('pointermove', move); canvas.addEventListener('pointerup', up); canvas.addEventListener('pointerleave', () => { ring.visible = false; });
  canvas.addEventListener('wheel', onWheel, { capture: true, passive: false });
  const oldButtons = { ...view.controls.mouseButtons };
  view.controls.mouseButtons = { LEFT: null, MIDDLE: THREE.MOUSE.ROTATE, RIGHT: THREE.MOUSE.ROTATE };

  function cut() {
    if (!sel.size) { notify('Pick the faces to cut first: use Select or Lasso.'); return; }
    remember(); SHAPE.cut(M, [...sel]); sel.clear(); build(); sync();
  }

  // the tool bar
  const bar = el('div', 'shapebar');
  const tools = seg(TOOLS.map(([v, l, k]) => [v, `${l} <span class="kc">${k}</span>`]), () => { }, v => { state.tool = v; ring.visible = false; }, false, state.tool);
  tools.classList.add('tools');
  const cutBtn = btn('Cut faces', null, cut, 'small'); cutBtn.title = 'X';
  const clearBtn = btn('Clear selection', null, () => { sel.clear(); drawSelection(); sync(); }, 'small');
  const undoBtn = btn('Undo', null, () => back(undo, redo), 'small'); undoBtn.title = 'Ctrl+Z';
  const redoBtn = btn('Redo', null, () => back(redo, undo), 'small'); redoBtn.title = 'Ctrl+Y';
  const seams = toggle('Move seams', 'The open edges at the neck, waist and wrists stay put unless this is on.', { on: false }, v => { M.unlockSeams = v; });
  const info = el('span', 'shape-info muted');
  const mirror = toggle('Mirror', 'Edits on one side also go to the other side.', 'shape.mirror');
  const pokes = toggle('Show problems', 'Yellow: skin pokes through the top. Red: you can see inside the top.', 'shape.pokes', v => { poke.on.value = v ? 1 : 0; });
  bar.append(tools, field('Brush size (cm)', slider('shape.brush', 0.5, 15, 0.5, v => v)), field('Strength', slider('shape.strength', 5, 100, 5, v => v + '%')),
    mirror, seams, pokes, row(cutBtn, clearBtn), row(undoBtn, redoBtn), info);
  function row(...items) { const r = el('div', 'row'); r.append(...items); return r; }
  function sync() {
    undoBtn.disabled = !undo.length; redoBtn.disabled = !redo.length; cutBtn.disabled = !sel.size; clearBtn.disabled = !sel.size;
    txt(info, sel.size ? `${sel.size} faces picked` : '');
  }
  sync();

  const onKey = e => {
    if (e.target.closest && e.target.closest('input, textarea')) return;
    const k = e.key.toLowerCase();
    if (e.ctrlKey && k === 'z') { e.preventDefault(); back(undo, redo); return; }
    if (e.ctrlKey && k === 'y') { e.preventDefault(); back(redo, undo); return; }
    if (e.ctrlKey && k === 's') { e.preventDefault(); doSave(); return; }
    if (e.ctrlKey || e.altKey || e.metaKey) return;
    if (k === 'x') { cut(); return; }
    if (k === 'm') { mirror.click(); return; }
    const t = TOOLS.find(x => x[2].toLowerCase() === k); if (t) { const b = [...tools.querySelectorAll(':scope > button')][TOOLS.indexOf(t)]; if (b) b.click(); }
  };
  document.addEventListener('keydown', onKey);

  function doSave() { return save(SHAPE.toJson(M)); }
  function done() {
    document.removeEventListener('keydown', onKey);
    canvas.removeEventListener('pointerdown', down); canvas.removeEventListener('pointermove', move); canvas.removeEventListener('pointerup', up);
    canvas.removeEventListener('wheel', onWheel, { capture: true });
    view.controls.mouseButtons = oldButtons; view.controls.enabled = true;
    view.scene.remove(ring); ring.geometry.dispose(); ring.material.dispose();
    if (selMesh) { parent.remove(selMesh); selMesh.geometry.dispose(); selMesh.material.dispose(); }
    parent.remove(mesh); geo.dispose();
    torso.forEach(o => { o.visible = true; });
    view.beforeRender = null; depth.dispose(); depthMat.dispose();
    cover.forEach((o, i) => { o.material = clothWas[i]; o.layers.disable(LAYER); });
    bar.remove(); lassoSvg.remove();
  }
  return { M, bar, json: () => SHAPE.toJson(M), done, changed: () => undo.length > 0, select: fs => { fs.forEach(f => sel.add(f)); drawSelection(); sync(); }, mesh: () => mesh, tool: v => { state.tool = v; }, probe: (x, y) => hit({ clientX: x, clientY: y }), pokes: pokeCount, refresh, remember };
}
