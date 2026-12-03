using SharpDX;

namespace ArmFit
{
    /// Mesh helpers shared by the methods.
    static class MeshOps
    {
        public static int Dom(SkinMesh m, int v) { int bi = 0; for (int k = 1; k < 4; k++) if (m.W[v * 4 + k] > m.W[v * 4 + bi]) bi = k; return m.I[v * 4 + bi]; }

        public static SkinMesh Subset(SkinMesh m, Func<int, bool> keepTri, string name)
        {
            var t = new List<int>();
            for (int i = 0; i < m.TriCount; i++) if (keepTri(i)) { t.Add(m.Tri[i * 3]); t.Add(m.Tri[i * 3 + 1]); t.Add(m.Tri[i * 3 + 2]); }
            return new SkinMesh { Name = name, P = m.P, I = m.I, W = m.W, Tri = t.ToArray() };
        }

        public static SkinMesh ByBones(SkinMesh m, HashSet<int> bones, bool inside, string name) =>
            Subset(m, i => Enumerable.Range(0, 3).Count(k => bones.Contains(Dom(m, m.Tri[i * 3 + k]))) >= 2 == inside, name);

        public static SkinMesh Merge(string name, params SkinMesh[] parts) => SkinMesh.Merge(name, parts);

        /// Base mesh plus the triangles of `fill` that lie farther than `dist` from every vertex of `baseMesh` (bind pose):
        /// fills skin the base lacks (a pack torso without a belly) without doubling the skin it already has.
        public static SkinMesh Fill(SkinMesh baseMesh, SkinMesh fill, float dist, string name)
        {
            float cell = dist; var grid = new HashSet<(int, int, int)>();
            (int, int, int) C(float x, float y, float z) => ((int)Math.Floor(x / cell), (int)Math.Floor(y / cell), (int)Math.Floor(z / cell));
            for (int v = 0; v < baseMesh.VertexCount; v++) grid.Add(C(baseMesh.P[v * 3], baseMesh.P[v * 3 + 1], baseMesh.P[v * 3 + 2]));
            bool Near(int v)
            {
                var (cx, cy, cz) = C(fill.P[v * 3], fill.P[v * 3 + 1], fill.P[v * 3 + 2]);
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++) if (grid.Contains((cx + dx, cy + dy, cz + dz))) return true;
                return false;
            }
            var near = new bool[fill.VertexCount]; for (int v = 0; v < near.Length; v++) near[v] = Near(v);
            var extra = Subset(fill, i => !near[fill.Tri[i * 3]] && !near[fill.Tri[i * 3 + 1]] && !near[fill.Tri[i * 3 + 2]], "fill");
            return SkinMesh.Merge(name, baseMesh, extra);
        }

        public static Vector3[] VertexNormals(SkinMesh m)
        {
            var n = new Vector3[m.VertexCount];
            Vector3 Pt(int v) => new Vector3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
            for (int i = 0; i < m.Tri.Length; i += 3)
            {
                var f = Vector3.Cross(Pt(m.Tri[i + 1]) - Pt(m.Tri[i]), Pt(m.Tri[i + 2]) - Pt(m.Tri[i]));
                for (int k = 0; k < 3; k++) n[m.Tri[i + k]] += f;
            }
            for (int i = 0; i < n.Length; i++) if (n[i].LengthSquared() > 0) n[i].Normalize();
            return n;
        }

        /// One level of midpoint subdivision (each triangle -> 4). New vertices take the merged skin weights of their edge.
        public static SkinMesh Subdivide(SkinMesh m)
        {
            var P = new List<float>(m.P); var I = new List<byte>(m.I); var W = new List<byte>(m.W);
            var mid = new Dictionary<long, int>(); var T = new List<int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mid.TryGetValue(key, out var v)) return v;
                v = P.Count / 3;
                for (int k = 0; k < 3; k++) P.Add((m.P[a * 3 + k] + m.P[b * 3 + k]) * 0.5f);
                var acc = new Dictionary<byte, int>();
                for (int k = 0; k < 4; k++) { acc[m.I[a * 4 + k]] = acc.GetValueOrDefault(m.I[a * 4 + k]) + m.W[a * 4 + k]; acc[m.I[b * 4 + k]] = acc.GetValueOrDefault(m.I[b * 4 + k]) + m.W[b * 4 + k]; }
                var top = acc.OrderByDescending(x => x.Value).Take(4).ToList(); int sum = Math.Max(1, top.Sum(x => x.Value));
                var ws = top.Select(x => (byte)Math.Round(255.0 * x.Value / sum)).ToList();
                int fix = 255 - ws.Sum(x => x); if (ws.Count > 0) ws[0] = (byte)Math.Clamp(ws[0] + fix, 0, 255);
                for (int k = 0; k < 4; k++) { I.Add(k < top.Count ? top[k].Key : (byte)0); W.Add(k < ws.Count ? ws[k] : (byte)0); }
                mid[key] = v; return v;
            }
            for (int i = 0; i < m.Tri.Length; i += 3)
            {
                int a = m.Tri[i], b = m.Tri[i + 1], c = m.Tri[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                T.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
            }
            return new SkinMesh { Name = m.Name + "_sub", P = P.ToArray(), I = I.ToArray(), W = W.ToArray(), Tri = T.ToArray() };
        }

        /// Inward-offset copy of the top with reversed winding: a lining that faces the body, seen only through openings.
        public static SkinMesh Lining(SkinMesh top, float offset)
        {
            var n = VertexNormals(top); var P = (float[])top.P.Clone();
            for (int v = 0; v < top.VertexCount; v++) { P[v * 3] -= n[v].X * offset; P[v * 3 + 1] -= n[v].Y * offset; P[v * 3 + 2] -= n[v].Z * offset; }
            var T = new int[top.Tri.Length];
            for (int i = 0; i < T.Length; i += 3) { T[i] = top.Tri[i]; T[i + 1] = top.Tri[i + 2]; T[i + 2] = top.Tri[i + 1]; }
            return new SkinMesh { Name = "lining", P = P, I = top.I, W = top.W, Tri = T };
        }
    }

    /// The 20 methods. Each returns candidate arm meshes for one top (Rockstar arms are scored by the caller).
    static class Methods
    {
        public sealed class Ctx
        {
            public Gpu Gpu; public Skel Sk; public List<Pose> Poses; public SkinMesh Body, CtxMesh; public HashSet<int> Fixed, Limbs;
        }

        /// Per-triangle visibility of a mesh with the top on: legit (clean visible) and poke pixel counts.
        static (int[] legit, int[] poke) TriVisibility(Ctx c, SkinMesh m, SkinMesh top, float[] occluder = null)
        {
            var T = c.Gpu.Render(top); var C = c.Gpu.Render(c.CtxMesh);
            var (B, ids) = c.Gpu.RenderWithIds(m);
            var legit = new int[m.TriCount]; var poke = new int[m.TriCount];
            for (int i = 0; i < ids.Length; i++)
            {
                uint id = ids[i]; if (id == 0) continue; int tri = (int)id - 1; if (tri >= legit.Length) continue;
                float b = B[i], t = T[i], o = Math.Min(t, C[i]);
                if (occluder != null) o = Math.Min(o, occluder[i] - 0.003f);
                if (b >= o) continue;
                if (!float.IsInfinity(t) && b > t - 0.02f) poke[tri]++; else legit[tri]++;
            }
            return (legit, poke);
        }

        /// Like TriVisibility, plus 'bare': clean visible pixels with no cloth within 6 cm behind (deleting them opens a gap).
        static (int[] legit, int[] poke, int[] bare) TriVisibility3(Ctx c, SkinMesh m, SkinMesh top)
        {
            var T = c.Gpu.Render(top); var C = c.Gpu.Render(c.CtxMesh);
            var (B, ids) = c.Gpu.RenderWithIds(m);
            var legit = new int[m.TriCount]; var poke = new int[m.TriCount]; var bare = new int[m.TriCount];
            for (int i = 0; i < ids.Length; i++)
            {
                uint id = ids[i]; if (id == 0) continue; int tri = (int)id - 1; if (tri >= legit.Length) continue;
                float b = B[i], t = T[i];
                if (b >= Math.Min(t, C[i])) continue;
                if (!float.IsInfinity(t) && b > t - 0.02f) poke[tri]++;
                else { legit[tri]++; if (float.IsInfinity(t) || t - b > 0.06f) bare[tri]++; }
            }
            return (legit, poke, bare);
        }

        /// Gap-aware delete: drop hidden skin; drop poking skin only if no clean pixel of it is 'bare' (cloth behind it).
        static SkinMesh GapAware(Ctx c, SkinMesh m, SkinMesh top, float pokeShare, string name, out bool[] keptPoking)
        {
            var (l, p, b) = TriVisibility3(c, m, top);
            var keep = new bool[m.TriCount]; keptPoking = new bool[m.TriCount];
            for (int i = 0; i < keep.Length; i++)
            {
                bool seen = l[i] + p[i] > 0, poking = p[i] > 0 && p[i] >= pokeShare * l[i];
                keep[i] = seen && (!poking || b[i] > 0);
                keptPoking[i] = keep[i] && poking;
            }
            var vk = new bool[m.VertexCount];
            for (int i = 0; i < keep.Length; i++) if (keep[i]) for (int k = 0; k < 3; k++) vk[m.Tri[i * 3 + k]] = true;
            var kp = keptPoking;
            return MeshOps.Subset(m, i => keep[i] || p[i] == 0 && (vk[m.Tri[i * 3]] || vk[m.Tri[i * 3 + 1]] || vk[m.Tri[i * 3 + 2]]), name);
        }

        /// Turns a keep/drop decision on a fine (subdivided) mesh into an exact cut of the original mesh: signed surface
        /// distance to the keep boundary on the fine mesh (negative inside kept skin), read at the original vertices (they keep
        /// their indices through subdivision), then the original mesh is cut where that distance is 0.
        /// Hierarchical merge over two subdivision levels. Fine triangle f = ct*16 + m*4 + j: mid triangle ct*4+m, coarse ct.
        /// A coarse triangle with all 16 children kept is emitted whole; else each mid triangle with all 4 children kept is
        /// emitted whole; else the kept fine children. Then every emitted big triangle that has used vertices lying inside
        /// one of its edges (T-junctions) becomes a fan around its centroid through those points, so the mesh has no cracks.
        public static SkinMesh MergeLevels(SkinMesh coarse, SkinMesh fine2, bool[] keepFine, string name, bool useMid = true)
        {
            var mid1 = MeshOps.Subdivide(coarse); // same vertex order as the first pass that made fine2
            int nc = coarse.TriCount;
            var emit = new List<(int a, int b, int c, int level)>();
            for (int ct = 0; ct < nc; ct++)
            {
                bool all = true;
                for (int k = 0; k < 16; k++) all &= keepFine[ct * 16 + k];
                if (all) { emit.Add((coarse.Tri[ct * 3], coarse.Tri[ct * 3 + 1], coarse.Tri[ct * 3 + 2], 0)); continue; }
                for (int m = 0; m < 4; m++)
                {
                    int mt = ct * 4 + m; bool mall = true;
                    for (int j = 0; j < 4; j++) mall &= keepFine[mt * 4 + j];
                    if (mall && useMid) { emit.Add((mid1.Tri[mt * 3], mid1.Tri[mt * 3 + 1], mid1.Tri[mt * 3 + 2], 1)); continue; }
                    for (int j = 0; j < 4; j++) { int f = mt * 4 + j; if (keepFine[f]) emit.Add((fine2.Tri[f * 3], fine2.Tri[f * 3 + 1], fine2.Tri[f * 3 + 2], 2)); }
                }
            }
            (float, float, float) Pt(int v) => (fine2.P[v * 3], fine2.P[v * 3 + 1], fine2.P[v * 3 + 2]);
            static (float, float, float) Mid((float, float, float) a, (float, float, float) b) => ((a.Item1 + b.Item1) * 0.5f, (a.Item2 + b.Item2) * 0.5f, (a.Item3 + b.Item3) * 0.5f);
            var used = new HashSet<(float, float, float)>();
            foreach (var t in emit) { used.Add(Pt(t.a)); used.Add(Pt(t.b)); used.Add(Pt(t.c)); }
            var posIdx = new Dictionary<(float, float, float), int>();
            for (int v = 0; v < fine2.VertexCount; v++) posIdx.TryAdd(Pt(v), v);
            var P = new List<float>(fine2.P); var I = new List<byte>(fine2.I); var W = new List<byte>(fine2.W);
            var tris = new List<int>();
            foreach (var t in emit)
            {
                if (t.level == 2) { tris.Add(t.a); tris.Add(t.b); tris.Add(t.c); continue; }
                var corners = new[] { t.a, t.b, t.c }; var poly = new List<int>(); bool split = false;
                for (int e = 0; e < 3; e++)
                {
                    int va = corners[e], vb = corners[(e + 1) % 3]; poly.Add(va);
                    var pa = Pt(va); var pb = Pt(vb); var m = Mid(pa, pb);
                    var pts = t.level == 0 ? new[] { Mid(pa, m), m, Mid(m, pb) } : new[] { m };
                    foreach (var q in pts)
                        if (used.Contains(q) && posIdx.TryGetValue(q, out var qi)) { poly.Add(qi); split = true; }
                }
                if (!split) { tris.Add(t.a); tris.Add(t.b); tris.Add(t.c); continue; }
                int c = P.Count / 3; var acc = new Dictionary<byte, float>();
                foreach (var v in corners) for (int j = 0; j < 4; j++) acc[fine2.I[v * 4 + j]] = acc.GetValueOrDefault(fine2.I[v * 4 + j]) + fine2.W[v * 4 + j] / 3f;
                for (int j = 0; j < 3; j++) P.Add((fine2.P[t.a * 3 + j] + fine2.P[t.b * 3 + j] + fine2.P[t.c * 3 + j]) / 3f);
                var top4 = acc.OrderByDescending(x => x.Value).Take(4).ToList(); float sum = Math.Max(1e-3f, top4.Sum(x => x.Value));
                var ws = top4.Select(x => (int)Math.Round(255 * x.Value / sum)).ToList(); if (ws.Count > 0) ws[0] += 255 - ws.Sum();
                for (int j = 0; j < 4; j++) { I.Add(j < top4.Count ? top4[j].Key : (byte)0); W.Add((byte)Math.Clamp(j < ws.Count ? ws[j] : 0, 0, 255)); }
                for (int j = 0; j < poly.Count; j++) { tris.Add(c); tris.Add(poly[j]); tris.Add(poly[(j + 1) % poly.Count]); }
            }
            return new SkinMesh { Name = name, P = P.ToArray(), I = I.ToArray(), W = W.ToArray(), Tri = tris.ToArray() };
        }

        /// Two subdivision levels: fine triangle f belongs to coarse triangle f / 16 (Subdivide emits 4 children per parent,
        /// in order). Coarse triangles whose 16 children are all kept, and whose edge-neighbours are also fully kept, go back
        /// to one coarse triangle; everything else keeps its kept children. Fully kept neighbours on all sides mean the coarse
        /// triangle never shares an edge with split triangles, so no T-junction cracks.
        public static SkinMesh MergeBack(SkinMesh coarse, SkinMesh fine2, bool[] keepFine, string name)
        {
            int nc = coarse.TriCount;
            var full = new bool[nc]; var any = new bool[nc];
            for (int ct = 0; ct < nc; ct++)
            {
                bool f = true, a = false;
                for (int k = 0; k < 16; k++) { bool kk = keepFine[ct * 16 + k]; f &= kk; a |= kk; }
                full[ct] = f; any[ct] = a;
            }
            // coarse edge adjacency (by position, so UV seams count as shared edges)
            var key = new int[coarse.VertexCount]; var byPos = new Dictionary<(int, int, int), int>();
            for (int v = 0; v < key.Length; v++) { var k = ((int)Math.Round(coarse.P[v * 3] * 2000), (int)Math.Round(coarse.P[v * 3 + 1] * 2000), (int)Math.Round(coarse.P[v * 3 + 2] * 2000)); if (!byPos.TryGetValue(k, out var g)) byPos[k] = g = byPos.Count; key[v] = g; }
            var edgeTris = new Dictionary<(int, int), List<int>>();
            for (int ct = 0; ct < nc; ct++)
                for (int e = 0; e < 3; e++)
                {
                    int a = key[coarse.Tri[ct * 3 + e]], b = key[coarse.Tri[ct * 3 + (e + 1) % 3]];
                    var ek = a < b ? (a, b) : (b, a);
                    if (!edgeTris.TryGetValue(ek, out var l)) edgeTris[ek] = l = new List<int>(2);
                    l.Add(ct);
                }
            // exact positions of fine vertices, to find the edge points a subdivided neighbour uses
            var P = new List<float>(fine2.P); var I = new List<byte>(fine2.I); var W = new List<byte>(fine2.W);
            var posIdx = new Dictionary<(float, float, float), int>();
            for (int v = 0; v < fine2.VertexCount; v++) posIdx.TryAdd((fine2.P[v * 3], fine2.P[v * 3 + 1], fine2.P[v * 3 + 2]), v);
            (float, float, float) Pt(int v) => (fine2.P[v * 3], fine2.P[v * 3 + 1], fine2.P[v * 3 + 2]);
            (float, float, float) Mid((float, float, float) a, (float, float, float) b) => ((a.Item1 + b.Item1) * 0.5f, (a.Item2 + b.Item2) * 0.5f, (a.Item3 + b.Item3) * 0.5f);
            var tris = new List<int>();
            for (int ct = 0; ct < nc; ct++)
            {
                if (!full[ct])
                {
                    for (int k = 0; k < 16; k++) { int f = ct * 16 + k; if (keepFine[f]) { tris.Add(fine2.Tri[f * 3]); tris.Add(fine2.Tri[f * 3 + 1]); tris.Add(fine2.Tri[f * 3 + 2]); } }
                    continue;
                }
                // polygon: corners plus, on every edge shared with a subdivided neighbour, its quarter points
                var poly = new List<int>(); bool split = false;
                for (int e = 0; e < 3; e++)
                {
                    int va = coarse.Tri[ct * 3 + e], vb = coarse.Tri[ct * 3 + (e + 1) % 3];
                    poly.Add(va);
                    int a = key[va], b = key[vb];
                    bool neighbourSplit = edgeTris[a < b ? (a, b) : (b, a)].Any(o => o != ct && !full[o] && any[o]);
                    if (!neighbourSplit) continue;
                    var pa = Pt(va); var pb = Pt(vb); var m = Mid(pa, pb);
                    foreach (var q in new[] { Mid(pa, m), m, Mid(m, pb) })
                        if (posIdx.TryGetValue(q, out var qi)) { poly.Add(qi); split = true; }
                }
                if (!split) { tris.Add(coarse.Tri[ct * 3]); tris.Add(coarse.Tri[ct * 3 + 1]); tris.Add(coarse.Tri[ct * 3 + 2]); continue; }
                // fan from a new centre vertex (weights merged from the three corners)
                int c = P.Count / 3; var acc = new Dictionary<byte, float>();
                for (int k = 0; k < 3; k++)
                {
                    int v = coarse.Tri[ct * 3 + k];
                    for (int j = 0; j < 3; j++) P.Add(0); // placeholder, filled below
                    for (int j = 0; j < 4; j++) acc[fine2.I[v * 4 + j]] = acc.GetValueOrDefault(fine2.I[v * 4 + j]) + fine2.W[v * 4 + j] / 3f;
                }
                P.RemoveRange(P.Count - 9, 9);
                for (int j = 0; j < 3; j++) P.Add((fine2.P[coarse.Tri[ct * 3] * 3 + j] + fine2.P[coarse.Tri[ct * 3 + 1] * 3 + j] + fine2.P[coarse.Tri[ct * 3 + 2] * 3 + j]) / 3f);
                var top4 = acc.OrderByDescending(x => x.Value).Take(4).ToList(); float sum = Math.Max(1e-3f, top4.Sum(x => x.Value));
                var ws = top4.Select(x => (int)Math.Round(255 * x.Value / sum)).ToList(); if (ws.Count > 0) ws[0] += 255 - ws.Sum();
                for (int j = 0; j < 4; j++) { I.Add(j < top4.Count ? top4[j].Key : (byte)0); W.Add((byte)Math.Clamp(j < ws.Count ? ws[j] : 0, 0, 255)); }
                for (int j = 0; j < poly.Count; j++) { tris.Add(c); tris.Add(poly[j]); tris.Add(poly[(j + 1) % poly.Count]); }
            }
            return new SkinMesh { Name = name, P = P.ToArray(), I = I.ToArray(), W = W.ToArray(), Tri = tris.ToArray() };
        }

        public static SkinMesh TransferCut(SkinMesh coarse, SkinMesh fine, bool[] keepFine, string name, float iso = 0f)
        {
            int n = fine.VertexCount;
            var inKept = new bool[n]; var inDrop = new bool[n];
            for (int i = 0; i < fine.TriCount; i++) for (int k = 0; k < 3; k++) { int v = fine.Tri[i * 3 + k]; if (keepFine[i]) inKept[v] = true; else inDrop[v] = true; }
            var adj = new List<(int, float)>[n]; for (int i = 0; i < n; i++) adj[i] = new List<(int, float)>(6);
            Vector3 Pt(int v) => new Vector3(fine.P[v * 3], fine.P[v * 3 + 1], fine.P[v * 3 + 2]);
            for (int i = 0; i < fine.Tri.Length; i += 3)
                for (int e = 0; e < 3; e++) { int a = fine.Tri[i + e], b = fine.Tri[i + (e + 1) % 3]; float d = Vector3.Distance(Pt(a), Pt(b)); adj[a].Add((b, d)); adj[b].Add((a, d)); }
            var dist = Enumerable.Repeat(float.PositiveInfinity, n).ToArray(); var pq = new PriorityQueue<int, float>();
            for (int v = 0; v < n; v++) if (inKept[v] && inDrop[v]) { dist[v] = 0; pq.Enqueue(v, 0); }
            while (pq.TryDequeue(out var v, out var dv)) { if (dv > dist[v]) continue; foreach (var (u, w) in adj[v]) { float nd = dv + w; if (nd < dist[u]) { dist[u] = nd; pq.Enqueue(u, nd); } } }
            var field = new float[coarse.VertexCount];
            for (int v = 0; v < field.Length; v++)
            {
                float d = float.IsInfinity(dist[v]) ? 1f : dist[v];
                field[v] = inKept[v] && !inDrop[v] ? -d : inDrop[v] && !inKept[v] ? d : 0f;
            }
            return CoverCut.Cut(coarse, field, iso, name);
        }

        /// Method 24's keep decision per fine triangle, including its one-ring growth around kept skin (as KeepSeen does).
        static bool[] Keep24(Ctx c, SkinMesh fine, SkinMesh top)
        {
            var (l, p) = TriVisibility(c, fine, top);
            var keep = new bool[fine.TriCount];
            for (int i = 0; i < keep.Length; i++) keep[i] = l[i] > 0 && p[i] < 0.25f * l[i];
            var vk = new bool[fine.VertexCount];
            for (int i = 0; i < keep.Length; i++) if (keep[i]) for (int k = 0; k < 3; k++) vk[fine.Tri[i * 3 + k]] = true;
            var outp = new bool[keep.Length];
            for (int i = 0; i < keep.Length; i++) outp[i] = keep[i] || p[i] == 0 && (vk[fine.Tri[i * 3]] || vk[fine.Tri[i * 3 + 1]] || vk[fine.Tri[i * 3 + 2]]);
            return outp;
        }

        /// Method 24's decision, then cleaned: kept skin islands smaller than minArea go, and dropped holes smaller than
        /// minArea are filled when none of their triangles pokes. Adjacency is by edge position, so UV seams connect.
        static bool[] KeepClean(Ctx c, SkinMesh fine, SkinMesh top, float minArea)
        {
            var (_, p) = TriVisibility(c, fine, top);
            var keep = Keep24(c, fine, top);
            int n = fine.TriCount;
            var key = new int[fine.VertexCount]; var byPos = new Dictionary<(int, int, int), int>();
            for (int v = 0; v < key.Length; v++) { var k = ((int)Math.Round(fine.P[v * 3] * 20000), (int)Math.Round(fine.P[v * 3 + 1] * 20000), (int)Math.Round(fine.P[v * 3 + 2] * 20000)); if (!byPos.TryGetValue(k, out var gi)) byPos[k] = gi = byPos.Count; key[v] = gi; }
            var edge = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < n; i++)
                for (int e = 0; e < 3; e++)
                {
                    int a = key[fine.Tri[i * 3 + e]], b = key[fine.Tri[i * 3 + (e + 1) % 3]]; var ek = a < b ? (a, b) : (b, a);
                    if (!edge.TryGetValue(ek, out var lst)) edge[ek] = lst = new List<int>(2); lst.Add(i);
                }
            var area = new float[n];
            Vector3 Pt(int v) => new Vector3(fine.P[v * 3], fine.P[v * 3 + 1], fine.P[v * 3 + 2]);
            for (int i = 0; i < n; i++) area[i] = Vector3.Cross(Pt(fine.Tri[i * 3 + 1]) - Pt(fine.Tri[i * 3]), Pt(fine.Tri[i * 3 + 2]) - Pt(fine.Tri[i * 3])).Length() * 0.5f;
            void Pass(bool kept)
            {
                var seen = new bool[n];
                for (int s = 0; s < n; s++)
                {
                    if (seen[s] || keep[s] != kept) continue;
                    var comp = new List<int>(); var q = new Queue<int>(); q.Enqueue(s); seen[s] = true; float A = 0; bool pokes = false;
                    while (q.Count > 0)
                    {
                        int t = q.Dequeue(); comp.Add(t); A += area[t]; pokes |= p[t] > 0;
                        for (int e = 0; e < 3; e++)
                        {
                            int a = key[fine.Tri[t * 3 + e]], b = key[fine.Tri[t * 3 + (e + 1) % 3]];
                            foreach (var o in edge[a < b ? (a, b) : (b, a)]) if (!seen[o] && keep[o] == kept) { seen[o] = true; q.Enqueue(o); }
                        }
                    }
                    if (A >= minArea) continue;
                    if (kept) foreach (var t in comp) keep[t] = false;          // loose skin island
                    else if (!pokes) foreach (var t in comp) keep[t] = true;    // small hole that never pokes
                }
            }
            Pass(true); Pass(false);
            return keep;
        }

        static bool[] StrictKeep(Ctx c, SkinMesh m, SkinMesh top, float pokeShare)
        {
            var (l, p) = TriVisibility(c, m, top);
            return Enumerable.Range(0, m.TriCount).Select(i => l[i] > 0 && p[i] < pokeShare * l[i]).ToArray();
        }

        static SkinMesh KeepSeen(SkinMesh m, int[] legit, int[] poke, bool dropPoke, string name, float pokeShare = 1f)
        {
            var keep = new bool[m.TriCount];
            for (int i = 0; i < keep.Length; i++) keep[i] = dropPoke ? legit[i] > 0 && poke[i] < pokeShare * legit[i] : legit[i] + poke[i] > 0;
            var vk = new bool[m.VertexCount];
            for (int i = 0; i < keep.Length; i++) if (keep[i]) for (int k = 0; k < 3; k++) vk[m.Tri[i * 3 + k]] = true;
            return MeshOps.Subset(m, i => keep[i] || (!dropPoke || poke[i] == 0) && (vk[m.Tri[i * 3]] || vk[m.Tri[i * 3 + 1]] || vk[m.Tri[i * 3 + 2]]), name);
        }

        public static SkinMesh DropHidden(Ctx c, SkinMesh m, SkinMesh top, string name) { var (l, p) = TriVisibility(c, m, top); return KeepSeen(m, l, p, false, name); }
        public static SkinMesh DropHiddenAndPoke(Ctx c, SkinMesh m, SkinMesh top, string name) { var (l, p) = TriVisibility(c, m, top); return KeepSeen(m, l, p, true, name); }

        /// Builds all generated candidates. Keys are method names as in the report.
        public static List<(string name, SkinMesh mesh, SkinMesh topOverride)> Build(Ctx c, SkinMesh top, SkinMesh bestRock)
        {
            var o = new List<(string, SkinMesh, SkinMesh)>();
            var only = Environment.GetEnvironmentVariable("ARMFIT_METHODS")?.Split(',').Select(s => s.Trim()).ToHashSet();
            void Add(string n, Func<SkinMesh> f, SkinMesh topOv = null) { if (only != null && !only.Contains(n[..2])) return; try { var m = f(); if (m != null && m.TriCount > 0) o.Add((n, m, topOv)); } catch (Exception e) { Console.WriteLine($"  {n} failed: {e.Message}"); } }
            var body = c.Body;
            Add("03 full body", () => body);
            Add("04 drop never-visible skin", () => DropHidden(c, body, top, "m04"));
            Add("05 drop hidden + poking triangles", () => DropHiddenAndPoke(c, body, top, "m05"));
            Add("06 fitted push v2", () => GenArm.Make(c.Gpu, body, top, c.CtxMesh).Mesh);
            var radial = ShrinkWrap.Need(c.Sk, c.Poses, body, top, c.Fixed, ShrinkWrap.RayMode.Radial);
            var wrapped = ShrinkWrap.Apply(body, radial, 0, false, 0);
            Add("07 radial wrap + drop hidden", () => DropHidden(c, wrapped, top, "m07"));
            Add("08 radial wrap only", () => wrapped);
            var normal = ShrinkWrap.Need(c.Sk, c.Poses, body, top, c.Fixed, ShrinkWrap.RayMode.Normal);
            Add("09 normal-direction wrap + drop", () => DropHidden(c, ShrinkWrap.Apply(body, normal, 0, false, 0), top, "m09"));
            Add("10 smoothed radial wrap + drop", () => DropHidden(c, ShrinkWrap.Apply(body, radial, 6, false, 0), top, "m10"));
            Add("11 Rockstar arm + body patches", () =>
            {
                var rock = c.Gpu.Render(bestRock);
                var (l, p) = TriVisibility(c, body, top, rock);
                return MeshOps.Merge("m11", bestRock, KeepSeen(body, l, p, true, "patch"));
            });
            var sub = MeshOps.Subdivide(body);
            Add("12 subdivide + drop hidden", () => DropHidden(c, sub, top, "m12"));
            Add("13 subdivide + drop hidden + poking", () => DropHiddenAndPoke(c, sub, top, "m13"));
            Add("14 Rockstar limbs + wrapped torso", () => MeshOps.Merge("m14", MeshOps.ByBones(bestRock, c.Limbs, true, "limbs"),
                MeshOps.ByBones(DropHidden(c, wrapped, top, "w"), c.Limbs, false, "torso")));
            Add("15 uniform torso shrink + drop", () => DropHidden(c, ShrinkWrap.Apply(body, radial, 0, false, 1), top, "m15"));
            Add("16 radial wrap + skin lining", () => MeshOps.Merge("m16", DropHidden(c, wrapped, top, "w"), MeshOps.Lining(top, 0.006f)));
            Add("17 tiny cloth push + radial wrap", () =>
            {
                var top2 = FixTop.Make(c.Gpu, top, body, c.CtxMesh, rounds: 2, maxPush: 0.008f).Mesh;
                var need2 = ShrinkWrap.Need(c.Sk, c.Poses, body, top2, c.Fixed, ShrinkWrap.RayMode.Radial);
                var m = DropHidden(c, ShrinkWrap.Apply(body, need2, 0, false, 0), top2, "m17");
                lastTopOverride = top2; return m;
            });
            if (o.Count > 0 && o[^1].Item1.StartsWith("17")) o[^1] = (o[^1].Item1, o[^1].Item2, lastTopOverride);
            Add("20 vote-weighted radial wrap + drop", () => DropHidden(c, ShrinkWrap.Apply(body, radial, 0, true, 0), top, "m20"));
            // ---- round 2: variants of the winner (13) ----
            Add("21 subdivide x2 + drop hidden + poking", () => DropHiddenAndPoke(c, MeshOps.Subdivide(sub), top, "m21"));
            Add("22 subdivide + strict poke drop (25%)", () => { var (l, p) = TriVisibility(c, sub, top); return KeepSeen(sub, l, p, true, "m22", 0.25f); });
            Add("23 method 13 + tiny push on what still pokes", () =>
            {
                var m13 = DropHiddenAndPoke(c, sub, top, "m13");
                var res = GenArm.Make(c.Gpu, m13, top, c.CtxMesh, rounds: 2, maxPush: 0.008f);
                return res.Mesh;
            });
            // ---- round 3: exact coverage cut ----
            float[] cov = null, covSub = null;
            float[] Cov() => cov ??= CoverCut.Coverage(c.Poses, body, top);
            float[] CovSub() => covSub ??= CoverCut.Coverage(c.Poses, sub, top);
            Add("25 exact coverage cut, 1.5 cm band", () => CoverCut.Cut(body, Cov(), 0.015f, "m25"));
            Add("26 exact coverage cut, 0.8 cm band", () => CoverCut.Cut(body, Cov(), 0.008f, "m26"));
            Add("27 exact coverage cut, 2.5 cm band", () => CoverCut.Cut(body, Cov(), 0.025f, "m27"));
            Add("28 subdivide + exact coverage cut 1.5 cm", () => CoverCut.Cut(sub, CovSub(), 0.015f, "m28"));
            Add("29 coverage cut + drop poking (best of 13 and 25)", () => DropHiddenAndPoke(c, CoverCut.Cut(sub, CovSub(), 0.015f, "c"), top, "m29"));
            // ---- round 3: refinements of 24 ----
            SkinMesh s2 = null; SkinMesh S2() => s2 ??= MeshOps.Subdivide(sub);
            Add("30 subdivide x3 + strict poke drop (25%)", () => { var s3 = MeshOps.Subdivide(S2()); var (l, p) = TriVisibility(c, s3, top); return KeepSeen(s3, l, p, true, "m30", 0.25f); });
            Add("31 subdivide x2 + gap-aware strict drop", () => GapAware(c, S2(), top, 0.25f, "m31", out _));
            Add("32 gap-aware drop + tiny push on kept poking", () =>
            {
                var m31 = GapAware(c, S2(), top, 0.25f, "m31", out _);
                return GenArm.Make(c.Gpu, m31, top, c.CtxMesh, rounds: 2, maxPush: 0.008f).Mesh;
            });
            Add("33 method 24 + re-add gap-critical skin", () =>
            {
                var (l, p, b) = TriVisibility3(c, S2(), top);
                var keep = new bool[S2().TriCount];
                for (int i = 0; i < keep.Length; i++) keep[i] = (l[i] > 0 && p[i] < 0.25f * l[i]) || b[i] > 0;
                return MeshOps.Subset(S2(), i => keep[i], "m33");
            });
            // ---- round 4: light meshes with the fine decisions ----
            Add("34 method 30's decision, exact cut of the light mesh", () => { var s3 = MeshOps.Subdivide(S2()); return TransferCut(body, s3, StrictKeep(c, s3, top, 0.25f), "m34"); });
            Add("35 method 24's decision, exact cut of the light mesh", () => TransferCut(body, S2(), StrictKeep(c, S2(), top, 0.25f), "m35"));
            // ---- round 5 ----
            bool[] k24 = null; bool[] K24() => k24 ??= Keep24(c, S2(), top);
            Add("36 light cut of 24, 4 mm safety band", () => TransferCut(body, S2(), K24(), "m36", 0.004f));
            Add("37 light cut of 24, 8 mm safety band", () => TransferCut(body, S2(), K24(), "m37", 0.008f));
            Add("38 light cut of 24, 15 mm safety band", () => TransferCut(body, S2(), K24(), "m38", 0.015f));
            Add("39 method 24 merged back to coarse inside", () => MergeBack(body, S2(), K24(), "m39"));
            // ---- round 6 ----
            Add("40 method 24, two-level merge, crack-free", () => MergeLevels(body, S2(), K24(), "m40"));
            Add("41 method 40 + islands and pinholes cleaned", () => MergeLevels(body, S2(), KeepClean(c, S2(), top, 6e-4f), "m41"));
            Add("24 subdivide x2 + strict poke drop (25%)", () => { var s2 = MeshOps.Subdivide(sub); var (l, p) = TriVisibility(c, s2, top); return KeepSeen(s2, l, p, true, "m24", 0.25f); });
            return o;
        }
        static SkinMesh lastTopOverride;
    }
}
