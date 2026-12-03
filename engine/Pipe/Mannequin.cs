using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>The game's head as a grey mannequin head. The face stays as it is; only the small separate pieces inside
    /// the mouth (teeth, tongue, inner lips: dark in game) are left out. Drawn plain grey they stick out between the lips
    /// as a pale band, which looked wrong. The skin's lips are closed by themselves.</summary>
    public static class Mannequin
    {
        public static List<Geo> Head(List<Geo> head)
        {
            var o = new List<Geo>();
            foreach (var g in head)
            {
                // pieces = connected parts of the geometry (vertices welded by position: seams split them in the file)
                int n = g.VC; var weld = new int[n]; var map = new Dictionary<(int, int, int), int>();
                for (int v = 0; v < n; v++)
                {
                    var key = ((int)MathF.Round(g.PP[v * 3] * 1e4f), (int)MathF.Round(g.PP[v * 3 + 1] * 1e4f), (int)MathF.Round(g.PP[v * 3 + 2] * 1e4f));
                    weld[v] = map.TryGetValue(key, out var w) ? w : map[key] = v;
                }
                var parent = Enumerable.Range(0, n).ToArray();
                int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
                for (int k = 0; k < g.T.Length; k += 3)
                {
                    int a = Find(weld[g.T[k]]), b = Find(weld[g.T[k + 1]]), c = Find(weld[g.T[k + 2]]);
                    parent[a] = b; parent[Find(b)] = Find(c);
                }
                var tris = new Dictionary<int, List<int>>();
                for (int k = 0; k < g.T.Length; k += 3) { int r = Find(weld[g.T[k]]); if (!tris.TryGetValue(r, out var l)) tris[r] = l = new(); l.Add(k); }
                if (tris.Count < 2) { o.Add(g); continue; }
                int main = tris.OrderByDescending(x => x.Value.Count).First().Key;
                float Cz(List<int> l) => l.Average(k => g.PP[g.T[k] * 3 + 2]);
                var small = tris.Where(x => x.Key != main && x.Value.Count < tris[main].Count / 10).ToList();
                // the eyes are the highest small pieces; anything clearly lower (4 cm) sits in the mouth
                float eyes = small.Count > 0 ? small.Max(x => Cz(x.Value)) : 9;
                var drop = small.Where(x => Cz(x.Value) < eyes - 0.04f).Select(x => x.Key).ToHashSet();
                var T = new List<int>();
                foreach (var (r, l) in tris) if (!drop.Contains(r)) foreach (var k in l) { T.Add(g.T[k]); T.Add(g.T[k + 1]); T.Add(g.T[k + 2]); }
                g.T = T.ToArray(); g.ArmTri = new bool[T.Count / 3];
                o.Add(g);
            }
            return o;
        }

        /// <summary>Smooth vertex normals for a posed body part (area-weighted over the welded surface): the game's legs
        /// carry split normals along seams, which showed as light stripes on the grey skin.</summary>
        public static void SmoothNormals(Geo g)
        {
            int n = g.VC; var weld = new int[n]; var map = new Dictionary<(int, int, int), int>(); int m = 0;
            for (int v = 0; v < n; v++)
            {
                var key = ((int)MathF.Round(g.PP[v * 3] * 500f), (int)MathF.Round(g.PP[v * 3 + 1] * 500f), (int)MathF.Round(g.PP[v * 3 + 2] * 500f));
                weld[v] = map.TryGetValue(key, out var w) ? w : map[key] = m++;
            }
            var N = new Vector3[m];
            for (int t = 0; t < g.T.Length; t += 3)
            {
                int a = g.T[t], b = g.T[t + 1], c = g.T[t + 2];
                var pa = new Vector3(g.PP[a * 3], g.PP[a * 3 + 1], g.PP[a * 3 + 2]);
                var fn = Vector3.Cross(new Vector3(g.PP[b * 3], g.PP[b * 3 + 1], g.PP[b * 3 + 2]) - pa, new Vector3(g.PP[c * 3], g.PP[c * 3 + 1], g.PP[c * 3 + 2]) - pa);
                if (Vector3.Dot(fn, new Vector3(g.PN[a * 3], g.PN[a * 3 + 1], g.PN[a * 3 + 2])) < 0) fn = -fn;
                N[weld[a]] += fn; N[weld[b]] += fn; N[weld[c]] += fn;
            }
            for (int v = 0; v < n; v++)
            {
                var nn = N[weld[v]]; if (nn.LengthSquared() < 1e-14f) continue; nn.Normalize();
                g.PN[v * 3] = nn.X; g.PN[v * 3 + 1] = nn.Y; g.PN[v * 3 + 2] = nn.Z;
            }
        }

        /// <summary>Smooths small skin detail (nipples, ribs, sharp collarbones) on a posed body part, as on a shop
        /// mannequin. Taubin smoothing (lambda / mu) removes small bumps but keeps broad shapes and the size, so clothes
        /// still fit. Arms and hands, open edges (where the part meets the head or legs) and their next ring stay put.</summary>
        public static void SmoothSkin(Geo g, int rounds = 25)
        {
            int n = g.VC; var weld = new int[n]; var map = new Dictionary<(int, int, int), int>(); var reps = new List<int>();
            for (int v = 0; v < n; v++)
            {
                var key = ((int)MathF.Round(g.PP[v * 3] * 1e4f), (int)MathF.Round(g.PP[v * 3 + 1] * 1e4f), (int)MathF.Round(g.PP[v * 3 + 2] * 1e4f));
                if (!map.TryGetValue(key, out var w)) { w = map[key] = reps.Count; reps.Add(v); }
                weld[v] = w;
            }
            int m = reps.Count;
            var nb = Enumerable.Range(0, m).Select(_ => new HashSet<int>()).ToArray();
            var edges = new Dictionary<(int, int), int>();
            var keep = new bool[m];
            for (int t = 0; t < g.T.Length / 3; t++)
            {
                for (int e = 0; e < 3; e++)
                {
                    int a = weld[g.T[t * 3 + e]], b = weld[g.T[t * 3 + (e + 1) % 3]];
                    nb[a].Add(b); nb[b].Add(a); var k = a < b ? (a, b) : (b, a); edges[k] = edges.GetValueOrDefault(k) + 1;
                }
                if (g.ArmTri != null && g.ArmTri[t]) for (int e = 0; e < 3; e++) keep[weld[g.T[t * 3 + e]]] = true;
            }
            foreach (var (k, c) in edges) if (c == 1) { keep[k.Item1] = keep[k.Item2] = true; }
            var ring = Enumerable.Range(0, m).Where(v => keep[v]).ToList();
            foreach (var v in ring) foreach (var u in nb[v]) keep[u] = true;
            var P = reps.Select(v => new Vector3(g.PP[v * 3], g.PP[v * 3 + 1], g.PP[v * 3 + 2])).ToArray(); var Q = new Vector3[m];
            for (int it = 0; it < rounds * 2; it++)
            {
                float lam = it % 2 == 0 ? 0.5f : -0.53f;
                for (int v = 0; v < m; v++)
                {
                    if (keep[v] || nb[v].Count == 0) { Q[v] = P[v]; continue; }
                    var c = Vector3.Zero; foreach (var u in nb[v]) c += P[u]; c /= nb[v].Count;
                    Q[v] = P[v] + lam * (c - P[v]);
                }
                (P, Q) = (Q, P);
            }
            // new normals where the surface moved (face normals oriented like the old vertex normals)
            var N = new Vector3[m];
            for (int t = 0; t < g.T.Length; t += 3)
            {
                int a = weld[g.T[t]], b = weld[g.T[t + 1]], c = weld[g.T[t + 2]];
                var fn = Vector3.Cross(P[b] - P[a], P[c] - P[a]);
                var old = new Vector3(g.PN[g.T[t] * 3], g.PN[g.T[t] * 3 + 1], g.PN[g.T[t] * 3 + 2]);
                if (Vector3.Dot(fn, old) < 0) fn = -fn;
                N[a] += fn; N[b] += fn; N[c] += fn;
            }
            for (int v = 0; v < n; v++)
            {
                int w = weld[v]; if (keep[w]) continue;
                g.PP[v * 3] = P[w].X; g.PP[v * 3 + 1] = P[w].Y; g.PP[v * 3 + 2] = P[w].Z;
                var nn = N[w]; if (nn.LengthSquared() > 1e-12f) { nn.Normalize(); g.PN[v * 3] = nn.X; g.PN[v * 3 + 1] = nn.Y; g.PN[v * 3 + 2] = nn.Z; }
            }
        }
    }
}
