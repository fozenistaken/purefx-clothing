using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>An arm kept at its own size under a tight top: the skin the top covers is moved in along its normals until
    /// the cloth lies `clear` metres over it, measured in the rest pose and every captured game pose (the worst one
    /// decides). A compression tee's sleeve hugs a normal arm; measured in the rest pose only, the skin still came through
    /// the back of the sleeve with the arms down.</summary>
    public static class FitArm
    {
        public static (int moved, float most) Make(string armPath, string topPath, string outPath, double clear, IReadOnlyList<Pose> poses, bool keepEdges = false, MeshBin cloth = null, bool coveredEdgesMove = false)
        {
            var arm = Studio.LoadYdd(armPath, null); var top = cloth == null ? Studio.LoadYdd(topPath, null) : new List<Geo> { new() { P = cloth.P.Select(x => (float)x).ToArray(), N = new float[cloth.VC * 3], BI = cloth.I, BW = cloth.W, T = cloth.T } };
            (int, int, int) RK(float x, float y, float z) => ((int)MathF.Round(x * 5000), (int)MathF.Round(y * 5000), (int)MathF.Round(z * 5000));
            var need = new Dictionary<(int, int, int), float>();   // rest position -> how far in it must move
            var under = new HashSet<(int, int, int)>(); 
            foreach (var pose in new Pose[] { null }.Concat(poses))
            {
                if (pose != null) { Studio.Pose(arm, pose); Studio.Pose(top, pose); }
                Vector3 V(Geo g, int v, bool nrm = false) { var a = pose == null ? (nrm ? g.N : g.P) : (nrm ? g.PN : g.PP); return new Vector3(a[v * 3], a[v * 3 + 1], a[v * 3 + 2]); }
                var tris = new List<(Vector3 a, Vector3 b, Vector3 c)>();
                foreach (var g in top) for (int k = 0; k + 2 < g.T.Length; k += 3) tris.Add((V(g, g.T[k]), V(g, g.T[k + 1]), V(g, g.T[k + 2])));
                const float Cell = 0.02f;
                (int, int, int) GK(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));
                var grid = new Dictionary<(int, int, int), List<int>>();
                for (int t = 0; t < tris.Count; t++)
                {
                    var (a, b, c) = tris[t]; var lo = GK(Vector3.Min(a, Vector3.Min(b, c))); var hi = GK(Vector3.Max(a, Vector3.Max(b, c)));
                    for (int x = lo.Item1; x <= hi.Item1; x++) for (int y = lo.Item2; y <= hi.Item2; y++) for (int z = lo.Item3; z <= hi.Item3; z++)
                    { if (!grid.TryGetValue((x, y, z), out var l)) grid[(x, y, z)] = l = new(); l.Add(t); }
                }
                foreach (var g in arm)
                    for (int v = 0; v < g.VC; v++)
                    {
                        var p = V(g, v); var n = V(g, v, true); if (n.LengthSquared() < 1e-12f) continue; n.Normalize();
                        // the cloth along this skin's normal: the nearest crossing of the line within 2.5 cm either way
                        float best = float.NaN; var seen = new HashSet<int>(); bool covered = false;
                        foreach (var reach in keepEdges && pose == null ? new[] { 0f, 0.03f, 0.06f } : new[] { 0f })
                        {
                            var (cx, cy, cz) = GK(p + n * reach);
                            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                                if (grid.TryGetValue((cx + i, cy + j, cz + k), out var l))
                                    foreach (var t in l)
                                    {
                                        if (!seen.Add(t)) continue;
                                        var (a, b, c) = tris[t];
                                        var e1 = b - a; var e2 = c - a; var h = Vector3.Cross(n, e2); float det = Vector3.Dot(e1, h); if (MathF.Abs(det) < 1e-12f) continue;
                                        if (keepEdges && Vector3.Dot(Vector3.Cross(e1, e2), n) <= 0) continue;
                                        float f = 1 / det; var sv = p - a; float u = f * Vector3.Dot(sv, h); if (u < 0 || u > 1) continue;
                                        var qv = Vector3.Cross(sv, e1); float w = f * Vector3.Dot(n, qv); if (w < 0 || u + w > 1) continue;
                                        float tt = f * Vector3.Dot(e2, qv); if (tt >= -0.025f && tt <= 0.08f) covered = true;
                                        if (tt < -0.025f || tt > 0.025f) continue;
                                        if (float.IsNaN(best) || MathF.Abs(tt) < MathF.Abs(best)) best = tt;
                                    }
                        }
                        if (pose == null && covered) under.Add(RK(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]));
                        if (float.IsNaN(best)) continue;
                        var key = RK(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]); if (keepEdges && !under.Contains(key)) continue;
                        if (best >= clear) continue;
                        float down = (float)clear - best;
                        if (!need.TryGetValue(key, out var old) || old < down) need[key] = down;
                    }
            }
            if (keepEdges)
            {
                var edges = new Dictionary<((int, int, int), (int, int, int)), int>(); var at = new Dictionary<(int, int, int), Vector3>();
                foreach (var g in arm)
                    for (int k = 0; k + 2 < g.T.Length; k += 3)
                        for (int s = 0; s < 3; s++)
                        {
                            int a = g.T[k + s], b = g.T[k + (s + 1) % 3];
                            var ka = RK(g.P[a * 3], g.P[a * 3 + 1], g.P[a * 3 + 2]); var kb = RK(g.P[b * 3], g.P[b * 3 + 1], g.P[b * 3 + 2]);
                            at[ka] = new Vector3(g.P[a * 3], g.P[a * 3 + 1], g.P[a * 3 + 2]); at[kb] = new Vector3(g.P[b * 3], g.P[b * 3 + 1], g.P[b * 3 + 2]);
                            var key = ka.CompareTo(kb) < 0 ? (ka, kb) : (kb, ka); edges[key] = edges.GetValueOrDefault(key) + 1;
                        }
                var next = edges.Keys.SelectMany(x => new[] { (a: x.Item1, b: x.Item2), (a: x.Item2, b: x.Item1) }).ToLookup(x => x.a, x => x.b);
                for (int round = 0; round < 4; round++)
                {
                    var was = new Dictionary<(int, int, int), float>(need);
                    foreach (var key in under)
                    {
                        float sum = 0; int count = 0; foreach (var o in next[key]) { sum += was.GetValueOrDefault(o); count++; }
                        if (count > 0 && sum / count > was.GetValueOrDefault(key)) need[key] = sum / count;
                    }
                }
                foreach (var g in arm)
                    for (int v = 0; v < g.VC; v++)
                    {
                        int hand = 0; for (int k = 0; k < 4; k++) if (g.BI[v * 4 + k] is >= 42 and <= 64 or >= 71 and <= 93) hand += g.BW[v * 4 + k];
                        var key = RK(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]);
                        if (hand > 0 && need.TryGetValue(key, out var push)) need[key] = push * Math.Clamp(1 - hand / 128f, 0, 1);
                    }
                var open = edges.Where(x => x.Value == 1).SelectMany(x => new[] { x.Key.Item1, x.Key.Item2 }).Distinct().Where(x => !coveredEdgesMove || !under.Contains(x)).Select(x => at[x]).ToArray();
                foreach (var key in need.Keys.ToList())
                {
                    if (!at.TryGetValue(key, out var p)) continue;
                    float near = float.MaxValue; foreach (var o in open) near = Math.Min(near, Vector3.DistanceSquared(p, o));
                    need[key] *= Math.Clamp(MathF.Sqrt(near) / 0.02f, 0, 1);
                }
            }
            // into the arm model, every level of detail, by rest position (copies of one vertex move together)
            var (d, e) = Studio.ReadResource(armPath); var yd = new YddFile(); yd.Load(d, e);
            int moved = 0; float most = 0;
            foreach (var dr in yd.Drawables) foreach (var m in dr.AllModels) foreach (var g in m.Geometries)
            {
                var vd = g.VertexData; if (GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 3) < 0) continue;
                for (int v = 0; v < vd.VertexCount; v++)
                {
                    var p = vd.GetVector3(v, 0); if (!need.TryGetValue(RK(p.X, p.Y, p.Z), out var down)) continue;
                    var n = vd.GetVector3(v, 3); if (n.LengthSquared() < 1e-6f) continue; n.Normalize();
                    down = Math.Min(down, 0.03f); vd.SetVector3(v, 0, p - n * down); moved++; most = Math.Max(most, down);
                }
            }
            SafeFile.WriteAllBytes(outPath, yd.Save());
            return (moved, most);
        }
    }
}
