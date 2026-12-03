// Torso shaping: pure edits on the mesh file written by the engine's `shape mesh` (no DOM, no three.js)
(function (root) {
  const FADE = 0.02, MIRROR = 0.003, LAMBDA = 0.5, MU = -0.53, CUT_ROUNDS = 6;

  const smoothstep = u => u <= 0 ? 0 : u >= 1 ? 1 : u * u * (3 - 2 * u);
  const fadeAt = d => smoothstep(d / FADE);
  const FALL = { smooth: u => 1 - smoothstep(u), linear: u => 1 - u, sharp: u => (1 - u) * (1 - u) };

  function load(m) {
    const M = {
      meta: { version: m.version, gender: m.gender, from: m.from, ydd: m.ydd, bones: m.bones.slice() },
      p: m.p.slice(), n: m.n.slice(), uv: m.uv.slice(), j: m.j.slice(), w: m.w.slice(),
      src: m.src.slice(), weld: m.weld.slice(), t: m.t.slice(), tp: [], from: m.src.map((_, v) => v),
      seam: m.seam.slice(), unlockSeams: false, topo: 0,
    };
    for (const [first, count, part] of m.groups) for (let k = 0; k < count; k++) M.tp[first + k] = part;
    M.P = M.weld.reduce((a, b) => Math.max(a, b), -1) + 1;
    derive(M);
    return M;
  }

  function derive(M) {
    const pv = Array.from({ length: M.P }, () => []);
    for (let v = 0; v < M.weld.length; v++) pv[M.weld[v]].push(v);
    const nb = Array.from({ length: M.P }, () => new Set());
    for (let k = 0; k < M.t.length; k += 3)
      for (let s = 0; s < 3; s++) { const a = M.weld[M.t[k + s]], b = M.weld[M.t[k + (s + 1) % 3]]; if (a !== b) { nb[a].add(b); nb[b].add(a); } }
    M.pv = pv; M.nbr = nb.map(s => [...s]);
    M.locked = new Uint8Array(M.P); for (const q of M.seam) if (q < M.P) M.locked[q] = 1;
    const seamPos = M.seam.filter(q => q < M.P && pv[q].length).map(q => pos(M, q));
    M.fade = new Float64Array(M.P);
    for (let q = 0; q < M.P; q++) {
      if (!pv[q].length || M.locked[q]) continue;
      const a = pos(M, q); let d = Infinity;
      for (const b of seamPos) d = Math.min(d, dist(a, b));
      M.fade[q] = fadeAt(d);
    }
    M.mirror = mirrorOf(M);
  }

  function mirrorOf(M) {
    const cell = MIRROR, grid = new Map(), key = (x, y, z) => `${Math.floor(x / cell)},${Math.floor(y / cell)},${Math.floor(z / cell)}`;
    for (let q = 0; q < M.P; q++) { if (!M.pv[q].length) continue; const [x, y, z] = pos(M, q), k = key(x, y, z); (grid.get(k) || grid.set(k, []).get(k)).push(q); }
    const out = new Int32Array(M.P).fill(-1);
    for (let q = 0; q < M.P; q++) {
      if (!M.pv[q].length) continue;
      const [x, y, z] = pos(M, q), want = [-x, y, z]; let best = -1, bd = MIRROR;
      const cx = Math.floor(-x / cell), cy = Math.floor(y / cell), cz = Math.floor(z / cell);
      for (let i = -1; i <= 1; i++) for (let jj = -1; jj <= 1; jj++) for (let k = -1; k <= 1; k++)
        for (const o of grid.get(`${cx + i},${cy + jj},${cz + k}`) || []) { const d = dist(pos(M, o), want); if (d <= bd) { bd = d; best = o; } }
      out[q] = best;
    }
    return out;
  }

  const dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]);
  function pos(M, q) { const v = M.pv[q][0]; return [M.p[v * 3], M.p[v * 3 + 1], M.p[v * 3 + 2]]; }
  function shift(M, q, d) { for (const v of M.pv[q]) { M.p[v * 3] += d[0]; M.p[v * 3 + 1] += d[1]; M.p[v * 3 + 2] += d[2]; } }
  function normalOf(M, q) {
    let x = 0, y = 0, z = 0; for (const v of M.pv[q]) { x += M.n[v * 3]; y += M.n[v * 3 + 1]; z += M.n[v * 3 + 2]; }
    const l = Math.hypot(x, y, z) || 1; return [x / l, y / l, z / l];
  }
  const room = (M, q) => M.unlockSeams ? 1 : M.fade[q];
  const live = M => { const out = []; for (let q = 0; q < M.P; q++) if (M.pv[q].length) out.push(q); return out; };

  function apply(M, moves) {
    const touched = [];
    for (const [q, d] of moves) { const f = room(M, q); if (f > 0) { shift(M, q, [d[0] * f, d[1] * f, d[2] * f]); touched.push(q); } }
    normals(M, touched);
    return touched;
  }

  function add(moves, q, d, k) { const o = moves.get(q) || [0, 0, 0]; o[0] += d[0] * k; o[1] += d[1] * k; o[2] += d[2] * k; moves.set(q, o); }

  function move(M, pts, delta, radius, falloff, sym) {
    const strokes = [[pts, delta]];
    if (sym) { const mp = pts.map(q => M.mirror[q]).filter((m, i) => m >= 0 && m !== pts[i]); if (mp.length) strokes.push([mp, [-delta[0], delta[1], delta[2]]]); }
    const fall = FALL[falloff] || FALL.smooth, moves = new Map();
    for (const [centres, d] of strokes) {
      if (!(radius > 0)) { for (const q of centres) add(moves, q, d, 1); continue; }
      const cp = centres.map(q => pos(M, q));
      for (const q of live(M)) {
        const a = pos(M, q); let u = Infinity; for (const c of cp) u = Math.min(u, dist(a, c) / radius);
        if (u < 1) add(moves, q, d, fall(u));
      }
    }
    return apply(M, moves);
  }

  function push(M, centre, radius, amount, sym) {
    const centres = [centre];
    if (sym && Math.abs(centre[0]) > MIRROR) centres.push([-centre[0], centre[1], centre[2]]);
    const moves = new Map();
    for (const c of centres)
      for (const q of live(M)) {
        const u = dist(pos(M, q), c) / radius; if (u >= 1) continue;
        add(moves, q, normalOf(M, q), amount * FALL.smooth(u));
      }
    return apply(M, moves);
  }

  function smooth(M, pts, strength, sym) {
    const set = new Set(pts); if (sym) for (const q of pts) if (M.mirror[q] >= 0) set.add(M.mirror[q]);
    const ids = [...set].filter(q => M.pv[q].length && M.nbr[q].length);
    for (const k of [LAMBDA, MU]) {
      const moves = new Map();
      for (const q of ids) {
        const a = pos(M, q), avg = [0, 0, 0];
        for (const o of M.nbr[q]) { const b = pos(M, o); avg[0] += b[0]; avg[1] += b[1]; avg[2] += b[2]; }
        const nn = M.nbr[q].length;
        moves.set(q, [(avg[0] / nn - a[0]) * k * strength, (avg[1] / nn - a[1]) * k * strength, (avg[2] / nn - a[2]) * k * strength]);
      }
      apply(M, moves);
    }
    return ids;
  }

  function normals(M, pts) {
    const want = pts ? new Set(pts) : null;
    if (want) for (const q of pts) for (const o of M.nbr[q] || []) want.add(o);
    const acc = new Map();
    for (let k = 0; k < M.t.length; k += 3) {
      const qs = [M.weld[M.t[k]], M.weld[M.t[k + 1]], M.weld[M.t[k + 2]]];
      if (want && !qs.some(q => want.has(q))) continue;
      const a = pos(M, qs[0]), b = pos(M, qs[1]), c = pos(M, qs[2]);
      const u = [b[0] - a[0], b[1] - a[1], b[2] - a[2]], v = [c[0] - a[0], c[1] - a[1], c[2] - a[2]];
      const f = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]];
      for (const q of qs) if (!want || want.has(q)) add(acc, q, f, 1);
    }
    for (const [q, f] of acc) {
      const l = Math.hypot(f[0], f[1], f[2]); if (!l) continue;
      for (const v of M.pv[q]) { M.n[v * 3] = f[0] / l; M.n[v * 3 + 1] = f[1] / l; M.n[v * 3 + 2] = f[2] / l; }
    }
  }

  function copyVertex(M, v) {
    const nv = M.p.length / 3;
    for (let k = 0; k < 3; k++) { M.p.push(M.p[v * 3 + k]); M.n.push(M.n[v * 3 + k]); }
    M.uv.push(M.uv[v * 2], M.uv[v * 2 + 1]);
    for (let k = 0; k < 4; k++) { M.j.push(M.j[v * 4 + k]); M.w.push(M.w[v * 4 + k]); }
    M.src.push(-1); M.from.push(v); M.weld.push(-1);
    return nv;
  }

  function extrude(M, tris, distance) {
    const sel = new Set(tris), nv = new Map(), np = new Map();
    const edges = new Map();
    for (const f of sel)
      for (let s = 0; s < 3; s++) {
        const a = M.t[f * 3 + s], b = M.t[f * 3 + (s + 1) % 3], qa = M.weld[a], qb = M.weld[b];
        const k = qa < qb ? `${qa},${qb}` : `${qb},${qa}`, e = edges.get(k);
        if (e) e.count++; else edges.set(k, { count: 1, a, b, f });
      }
    for (const f of sel)
      for (let s = 0; s < 3; s++) {
        const v = M.t[f * 3 + s]; if (nv.has(v)) continue;
        const q = M.weld[v]; if (!np.has(q)) np.set(q, { id: M.P++, n: normalOf(M, q) });
        const c = copyVertex(M, v), { id, n } = np.get(q);
        M.weld[c] = id; for (let k = 0; k < 3; k++) M.p[c * 3 + k] += n[k] * distance;
        nv.set(v, c);
      }
    for (const { count, a, b, f } of edges.values()) {
      if (count !== 1) continue;
      M.t.push(a, b, nv.get(b), a, nv.get(b), nv.get(a)); M.tp.push(M.tp[f], M.tp[f]);
    }
    for (const f of sel) for (let s = 0; s < 3; s++) M.t[f * 3 + s] = nv.get(M.t[f * 3 + s]);
    M.topo++; derive(M); normals(M);
    return [...np.values()].map(x => x.id);
  }

  function boundary(M) {
    const count = new Map();
    for (let k = 0; k < M.t.length; k += 3)
      for (let s = 0; s < 3; s++) {
        const a = M.weld[M.t[k + s]], b = M.weld[M.t[k + (s + 1) % 3]], key = a < b ? `${a},${b}` : `${b},${a}`;
        count.set(key, (count.get(key) || 0) + 1);
      }
    return new Set([...count].filter(([, c]) => c === 1).map(([k]) => k));
  }

  function loops(edgeKeys) {
    const adj = new Map();
    for (const k of edgeKeys) { const [a, b] = k.split(',').map(Number); (adj.get(a) || adj.set(a, []).get(a)).push(b); (adj.get(b) || adj.set(b, []).get(b)).push(a); }
    const seen = new Set(), out = [];
    for (const start of adj.keys()) {
      if (seen.has(start)) continue;
      const loop = [start]; seen.add(start); let prev = -1, cur = start;
      for (;;) {
        const next = (adj.get(cur) || []).find(x => x !== prev && !seen.has(x));
        if (next === undefined) break;
        loop.push(next); seen.add(next); prev = cur; cur = next;
      }
      out.push({ loop, closed: (adj.get(cur) || []).includes(start) && loop.length > 2 });
    }
    return out;
  }

  function cut(M, tris) {
    const sel = new Set(tris), before = boundary(M), near = new Set();
    for (const f of sel) for (let s = 0; s < 3; s++) near.add(M.weld[M.t[f * 3 + s]]);
    const t = [], tp = [];
    for (let f = 0; f < M.t.length / 3; f++) if (!sel.has(f)) { t.push(M.t[f * 3], M.t[f * 3 + 1], M.t[f * 3 + 2]); tp.push(M.tp[f]); }
    M.t = t; M.tp = tp; M.topo++; derive(M);
    const fresh = [...boundary(M)].filter(k => !before.has(k) && k.split(',').map(Number).every(q => near.has(q)));
    const rings = loops(fresh);
    for (let round = 0; round < CUT_ROUNDS; round++)
      for (const k of [LAMBDA, MU])
        for (const { loop, closed } of rings) {
          const moves = new Map();
          for (let i = 0; i < loop.length; i++) {
            if (!closed && (i === 0 || i === loop.length - 1)) continue;
            const q = loop[i], a = pos(M, loop[(i + loop.length - 1) % loop.length]), b = pos(M, loop[(i + 1) % loop.length]), c = pos(M, q), n = normalOf(M, q);
            const d = [((a[0] + b[0]) / 2 - c[0]) * k, ((a[1] + b[1]) / 2 - c[1]) * k, ((a[2] + b[2]) / 2 - c[2]) * k];
            const dn = d[0] * n[0] + d[1] * n[1] + d[2] * n[2];
            moves.set(q, [d[0] - dn * n[0], d[1] - dn * n[1], d[2] - dn * n[2]]);
          }
          apply(M, moves);
        }
    normals(M);
    return { removed: sel.size, edge: rings.length ? rings[0].loop : [] };
  }

  function usedPoints(M) { const s = new Set(); for (const v of M.t) s.add(M.weld[v]); return s; }

  const KEYS = ['p', 'n', 'uv', 'j', 'w', 'src', 'weld', 'from', 't', 'tp'];
  function snapshot(M) { const s = { P: M.P, topo: M.topo }; for (const k of KEYS) s[k] = M[k].slice(); return s; }
  function restore(M, s) {
    const rebuild = s.topo !== M.topo || s.P !== M.P;
    for (const k of KEYS) M[k] = s[k].slice();
    M.P = s.P; M.topo = s.topo;
    if (rebuild) derive(M);
  }

  function toJson(M) {
    const used = [...new Set(M.t)].sort((a, b) => a - b), vmap = new Map(used.map((v, i) => [v, i])), pmap = new Map();
    for (const v of used) if (!pmap.has(M.weld[v])) pmap.set(M.weld[v], pmap.size);
    const pick = (arr, size) => used.flatMap(v => arr.slice(v * size, v * size + size));
    const order = Array.from({ length: M.t.length / 3 }, (_, f) => f).sort((a, b) => M.tp[a] - M.tp[b] || a - b);
    const t = [], groups = [];
    for (const f of order) {
      const part = M.tp[f], g = groups[groups.length - 1];
      if (g && g[2] === part) g[1]++; else groups.push([t.length / 3, 1, part]);
      t.push(vmap.get(M.t[f * 3]), vmap.get(M.t[f * 3 + 1]), vmap.get(M.t[f * 3 + 2]));
    }
    return {
      version: M.meta.version, gender: M.meta.gender, from: M.meta.from, ydd: M.meta.ydd, bones: M.meta.bones,
      p: pick(M.p, 3), n: pick(M.n, 3), uv: pick(M.uv, 2), j: pick(M.j, 4), w: pick(M.w, 4),
      src: used.map(v => M.src[v] >= 0 ? M.src[v] : M.src[sourceOf(M, v)]),
      fresh: used.map(v => M.src[v] < 0 ? 1 : 0),
      weld: used.map(v => pmap.get(M.weld[v])), t,
      seam: M.seam.filter(q => pmap.has(q)).map(q => pmap.get(q)), groups,
    };
  }
  function sourceOf(M, v) { while (M.src[v] < 0 && M.from[v] !== v) v = M.from[v]; return v; }

  root.SHAPE = { load, move, push, smooth, extrude, cut, normals, snapshot, restore, toJson, usedPoints, fadeAt, pos };
})(typeof window !== 'undefined' ? window : globalThis);
