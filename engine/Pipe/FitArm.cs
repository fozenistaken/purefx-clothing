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
            var arm = Studio.LoadYdd(armPath, null); var top = cloth == null ? Studio.LoadYdd(topPath, null) : new List<Geo> { AsGeo(cloth, false) };
            var need = Needs(arm, top, clear, poses, keepEdges, coveredEdgesMove);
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

        /// <summary>The same fit on a torso mesh (bind pose, skeleton bone indices) against a cloth mesh; the skin moves in
        /// along the mesh's own outward normals; where free is below 1 (seen skin) the move is held to 4 mm (null = all).</summary>
        public static MeshBin Push(MeshBin arm, MeshBin cloth, double clear, IReadOnlyList<Pose> poses, double[] free, out int moved, out float most)
        {
            var ag = AsGeo(arm, true); var need = Needs(new List<Geo> { ag }, new List<Geo> { AsGeo(cloth, false) }, clear, poses, true, true);
            var outP = (double[])arm.P.Clone(); moved = 0; most = 0;
            for (int v = 0; v < arm.VC; v++)
            {
                if (!need.TryGetValue(RK(ag.P[v * 3], ag.P[v * 3 + 1], ag.P[v * 3 + 2]), out var down)) continue;
                // skin seen through an opening moves at most 4 mm: enough to stay inside a cuff that clips the arm when running,
                // too little to open a gap inside the hem
                if (free != null) down = (float)(free[v] * down + (1 - free[v]) * Math.Min(down, 0.004));
                if (down <= 1e-5f) continue;
                down = Math.Min(down, 0.03f); for (int k = 0; k < 3; k++) outP[v * 3 + k] -= ag.N[v * 3 + k] * down; moved++; most = Math.Max(most, down);
            }
            return new MeshBin { VC = arm.VC, P = outP, I = arm.I, W = arm.W, T = arm.T };
        }

        /// <summary>A thin arm for a top: ThinArm in the bind pose, then Push over the poses. Skin seen through the top's
        /// openings in idle keeps its size (Free). Thinning can open a gap inside a loose hem and show skin the cuff hid on
        /// the full arm, so the seen skin is looked for again on the thin arm and kept too, up to three rounds.</summary>
        public static MeshBin Thin(MeshBin arm, MeshBin top, IReadOnlyList<Pose> poses, out string info, double margin = 0.006)
        {
            var idle = poses.First(p => p.Name == "idle"); var free = Free(arm, top, idle);
            for (int round = 1; ; round++)
            {
                var thin = ThinArm.Make(arm, top, out info, margin, free: free);
                var o = Push(thin, top, 0.004, poses, free, out var moved, out var most);
                var now = Free(o, top, idle); int kept = 0;
                for (int v = 0; v < free.Length; v++) if (now[v] < free[v] - 0.05) { free[v] = now[v]; kept++; }
                info += $"; {moved} vertices pushed in for the poses (at most {most * 1000:F1} mm)";
                if (kept == 0 || round == 3) { info += $"; skin seen through openings kept in {round} round{(round > 1 ? "s" : "")}"; return o; }
            }
        }

        /// <summary>Per vertex, how far (0..1) the skin may move: 0 where it is seen in the pose through an opening of the
        /// cloth (looked at level and from 40 degrees above, as people stand around), rising to 1 at 1.5 cm from such skin,
        /// so no gap opens inside a sleeve's hem. Skin lying outside the cloth (a poke) does not count as seen.</summary>
        public static double[] Free(MeshBin arm, MeshBin cloth, Pose pose)
        {
            var ag = AsGeo(arm, true); var cg = AsGeo(cloth, false); Studio.Pose(new[] { ag }, pose); Studio.Pose(new[] { cg }, pose);
            var rm = new RayMesh(new MeshBin { VC = cloth.VC, P = cg.PP.Select(x => (double)x).ToArray(), I = cloth.I, W = cloth.W, T = cloth.T });
            var dirs = new List<V3>();
            foreach (var up in new[] { 0.0, 40.0 })
                for (int a = 0; a < 360; a += 45)
                { double r = a * Math.PI / 180, e = up * Math.PI / 180; dirs.Add(new V3(Math.Cos(r) * Math.Cos(e), Math.Sin(r) * Math.Cos(e), Math.Sin(e))); }
            var used = new bool[arm.VC]; foreach (var v in arm.T) used[v] = true;
            var seen = new bool[arm.VC];
            Nd.ParallelFor(arm.VC, v =>
            {
                if (!used[v]) return;
                var p = new V3(ag.PP[v * 3], ag.PP[v * 3 + 1], ag.PP[v * 3 + 2]); var n = new V3(ag.PN[v * 3], ag.PN[v * 3 + 1], ag.PN[v * 3 + 2]);
                if (!double.IsInfinity(rm.Hit(p, -n, 0.03))) return;
                foreach (var d in dirs) if (d.Dot(n) > 0.1 && double.IsInfinity(rm.Hit(p + n * 0.001, d, 2))) { seen[v] = true; return; }
            });
            var at = Enumerable.Range(0, arm.VC).Where(v => seen[v]).Select(v => new V3(arm.P[v * 3], arm.P[v * 3 + 1], arm.P[v * 3 + 2])).ToArray();
            var free = new double[arm.VC];
            Nd.ParallelFor(arm.VC, v =>
            {
                var p = new V3(arm.P[v * 3], arm.P[v * 3 + 1], arm.P[v * 3 + 2]); double near = double.MaxValue;
                foreach (var q in at) { var d = q - p; near = Math.Min(near, d.Dot(d)); }
                free[v] = Math.Clamp(Math.Sqrt(near) / 0.015, 0, 1);
            });
            return free;
        }

        static Geo AsGeo(MeshBin m, bool normals)
        {
            var g = new Geo { P = m.P.Select(x => (float)x).ToArray(), N = new float[m.VC * 3], BI = m.I, BW = m.W, T = m.T };
            if (!normals) return g;
            var P = Nd.Pts(m.P); var N = Nd.VertexNormals(P, m.T);
            V3 mean = default; foreach (var p in P) mean += p; mean = mean * (1.0 / P.Length);
            double sgn = 0; for (int v = 0; v < P.Length; v++) sgn += N[v].Dot(P[v] - mean);
            for (int v = 0; v < P.Length; v++) { var n = sgn < 0 ? -N[v] : N[v]; g.N[v * 3] = (float)n.X; g.N[v * 3 + 1] = (float)n.Y; g.N[v * 3 + 2] = (float)n.Z; }
            return g;
        }

        static (int, int, int) RK(float x, float y, float z) => ((int)MathF.Round(x * 5000), (int)MathF.Round(y * 5000), (int)MathF.Round(z * 5000));

        /// <summary>Rest position -> how far in that skin must move.</summary>
        static Dictionary<(int, int, int), float> Needs(List<Geo> arm, List<Geo> top, double clear, IReadOnlyList<Pose> poses, bool keepEdges, bool coveredEdgesMove)
        {
            var need = new Dictionary<(int, int, int), float>();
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
            return need;
        }
    }
}
