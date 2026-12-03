using SharpDX;

namespace ArmFit
{
    /// Exact coverage cut. Clothing and body share the skeleton, so which part of the body surface a top covers barely
    /// changes between poses. 1) For every skin vertex and pose: is there cloth just outside the skin (or through it) along
    /// the skin normal? Skin uncovered in any pose is visible skin. 2) Surface distance from visible skin (Dijkstra over the
    /// mesh, seams joined). 3) Cut the mesh exactly at distance = band: triangles crossing the line are split, with new
    /// vertices interpolated (position and skin weights). Skin is never moved.
    static class CoverCut
    {
        public static float[] Coverage(List<Pose> poses, SkinMesh body, SkinMesh top, float outside = 0.06f, float inside = 0.04f)
        {
            int n = body.VertexCount;
            var uncovered = new bool[n];
            var bindN = MeshOps.VertexNormals(body);
            var dom = Enumerable.Range(0, n).Select(v => MeshOps.Dom(body, v)).ToArray();
            foreach (var pose in poses)
            {
                var tv = new Vector3[top.VertexCount];
                for (int v = 0; v < tv.Length; v++) tv[v] = ShrinkWrapAccess.Skin(top, v, pose.Skin);
                var grid = ShrinkWrapAccess.MakeGrid(tv, top.Tri);
                for (int v = 0; v < n; v++)
                {
                    if (uncovered[v]) continue;
                    var p = ShrinkWrapAccess.Skin(body, v, pose.Skin);
                    var nn = Vector3.Normalize(Vector3.TransformNormal(bindN[v], pose.Skin[dom[v]]));
                    if (ShrinkWrapAccess.Hit(grid, p + nn * outside, -nn, outside + inside) < 0) uncovered[v] = true;
                }
            }
            // surface distance from uncovered skin
            var dist = Enumerable.Repeat(float.PositiveInfinity, n).ToArray();
            var adj = Adjacency(body);
            var pq = new PriorityQueue<int, float>();
            for (int v = 0; v < n; v++) if (uncovered[v]) { dist[v] = 0; pq.Enqueue(v, 0); }
            while (pq.TryDequeue(out var v, out var dv))
            {
                if (dv > dist[v]) continue;
                foreach (var (u, w) in adj[v]) { float nd = dv + w; if (nd < dist[u]) { dist[u] = nd; pq.Enqueue(u, nd); } }
            }
            return dist;
        }

        static List<(int, float)>[] Adjacency(SkinMesh m)
        {
            int n = m.VertexCount; var adj = new List<(int, float)>[n];
            for (int i = 0; i < n; i++) adj[i] = new List<(int, float)>(6);
            Vector3 Pt(int v) => new Vector3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
            var byPos = new Dictionary<(int, int, int), int>();
            for (int v = 0; v < n; v++)
            {
                var k = ((int)Math.Round(m.P[v * 3] * 2000), (int)Math.Round(m.P[v * 3 + 1] * 2000), (int)Math.Round(m.P[v * 3 + 2] * 2000));
                if (byPos.TryGetValue(k, out var u)) { adj[v].Add((u, 0)); adj[u].Add((v, 0)); } else byPos[k] = v;
            }
            for (int i = 0; i < m.Tri.Length; i += 3)
                for (int e = 0; e < 3; e++) { int a = m.Tri[i + e], b = m.Tri[i + (e + 1) % 3]; float d = Vector3.Distance(Pt(a), Pt(b)); adj[a].Add((b, d)); adj[b].Add((a, d)); }
            return adj;
        }

        /// Keeps the part of the mesh where field < iso, splitting crossing triangles exactly.
        public static SkinMesh Cut(SkinMesh m, float[] field, float iso, string name)
        {
            var P = new List<float>(m.P); var I = new List<byte>(m.I); var W = new List<byte>(m.W); var T = new List<int>();
            var cache = new Dictionary<long, int>();
            float S(int v) => (float.IsInfinity(field[v]) ? 1e6f : field[v]) - iso;   // negative = keep
            int Cross(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out var v)) return v;
                float sa = S(a), sb = S(b), t = Math.Clamp(sa / (sa - sb), 0f, 1f);
                v = P.Count / 3;
                for (int k = 0; k < 3; k++) P.Add(m.P[a * 3 + k] + (m.P[b * 3 + k] - m.P[a * 3 + k]) * t);
                // weights: blend the two vertices' influences, keep the 4 largest
                var acc = new Dictionary<byte, float>();
                for (int k = 0; k < 4; k++) { acc[m.I[a * 4 + k]] = acc.GetValueOrDefault(m.I[a * 4 + k]) + m.W[a * 4 + k] * (1 - t); acc[m.I[b * 4 + k]] = acc.GetValueOrDefault(m.I[b * 4 + k]) + m.W[b * 4 + k] * t; }
                var top4 = acc.OrderByDescending(x => x.Value).Take(4).ToList(); float sum = Math.Max(1e-3f, top4.Sum(x => x.Value));
                var ws = top4.Select(x => (int)Math.Round(255 * x.Value / sum)).ToList(); if (ws.Count > 0) ws[0] += 255 - ws.Sum();
                for (int k = 0; k < 4; k++) { I.Add(k < top4.Count ? top4[k].Key : (byte)0); W.Add((byte)Math.Clamp(k < ws.Count ? ws[k] : 0, 0, 255)); }
                cache[key] = v; return v;
            }
            for (int i = 0; i < m.Tri.Length; i += 3)
            {
                int[] t = { m.Tri[i], m.Tri[i + 1], m.Tri[i + 2] };
                bool[] k = { S(t[0]) < 0, S(t[1]) < 0, S(t[2]) < 0 };
                int nk = k.Count(x => x);
                if (nk == 3) { T.AddRange(t); continue; }
                if (nk == 0) continue;
                // rotate so the odd vertex is first
                int odd = nk == 1 ? Array.IndexOf(k, true) : Array.IndexOf(k, false);
                int a = t[odd], b = t[(odd + 1) % 3], c = t[(odd + 2) % 3];
                int ab = Cross(a, b), ac = Cross(a, c);
                if (nk == 1) T.AddRange(new[] { a, ab, ac });                    // keep the corner at a
                else T.AddRange(new[] { ab, b, c, ab, c, ac });                  // keep the quad b-c side
            }
            return new SkinMesh { Name = name, P = P.ToArray(), I = I.ToArray(), W = W.ToArray(), Tri = T.ToArray() };
        }
    }

    /// Small public bridge to ShrinkWrap's private helpers.
    static class ShrinkWrapAccess
    {
        public static Vector3 Skin(SkinMesh m, int v, Matrix[] M)
        {
            var p = new Vector3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]); var s = Vector3.Zero; float ws = 0;
            for (int k = 0; k < 4; k++) { float w = m.W[v * 4 + k]; if (w == 0) continue; s += Vector3.TransformCoordinate(p, M[m.I[v * 4 + k]]) * w; ws += w; }
            return ws > 0 ? s / ws : p;
        }
        public static object MakeGrid(Vector3[] v, int[] t) => ShrinkWrap.NewGrid(v, t);
        public static float Hit(object grid, Vector3 o, Vector3 d, float maxT) => ShrinkWrap.GridHit(grid, o, d, maxT);
    }
}
