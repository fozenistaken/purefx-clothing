using System.Text.Json;

namespace ArmFit.Pipe
{
    /// <summary>The top's own surface as the undershirt fit sees it, and the check that a fitted undershirt stays under it.</summary>
    public static class ShirtCheck
    {
        /// <summary>shirtcheck &lt;fit work dir&gt; [key ...]: every exported shirt of a fit (the tops in its state.json, the
        /// T-shirt only for optional and T-shirt-only tops) or the given keys' shirts, checked with `Outside`. Exit 1 when any shirt has a
        /// vertex in front of its top's cloth.</summary>
        public static int Run(string[] args)
        {
            string W = args[1]; static string N(string k) => k.Replace(':', '_');
            var body = MeshBin.Load(Path.Combine(W, "assets", "arm15.bin"));
            var state = JsonDocument.Parse(File.ReadAllText(Path.Combine(W, "state.json"))).RootElement;
            var teeOnly = new[] { "Optional", "TeeOnly" }.SelectMany(n => state.TryGetProperty(n, out var l) ? l.EnumerateArray().Select(x => x.GetString()) : []).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var keys = args.Length > 2 ? args[2..].ToList() : state.GetProperty("Picks").EnumerateObject().Select(x => x.Name).ToList();
            int bad = 0, n = 0;
            foreach (var k in keys)
                foreach (var dir in Directory.GetDirectories(Path.Combine(W, "fit")).Select(Path.GetFileName).Order())
                {
                    var f = Path.Combine(W, "fit", dir, "shirt", N(k) + ".bin");
                    if (!File.Exists(f) || (dir != "t" && teeOnly.Contains(k))) continue;
                    var (c, worst, at) = Outside(MeshBin.Load(Path.Combine(W, "tops", $"top_{N(k)}.bin")), MeshBin.Load(f), body);
                    n++; if (c > 0) bad++;
                    Console.WriteLine(c > 0 ? $"FAIL {k} {dir}: {c} vertices in front of the top's cloth, up to {worst * 1000:F1} mm, at {at}" : $"ok {k} {dir}");
                }
            Console.WriteLine($"{n} shirts checked, {bad} come through their top");
            return bad > 0 ? 1 : 0;
        }

        /// <summary>Which points (with their cloth normals `qn`) count as the top's cloth: cloth at most `tight` under the
        /// reference skin, and cloth down to `deep` under it that is the top's outer layer there: facing out, with none of the
        /// top's cloth in `all` within `outReach` further out along the skin normal. Other cloth under the skin is hidden fill
        /// (lining, the inner side of double-sided cloth, the inside of a collar). A top made on a slimmer chest than the
        /// reference has its outer layer inside the reference skin: a zipped jacket's front lay 5 to 22 mm under it, and taken
        /// for hidden fill the undershirt kept its shape in front of the jacket.</summary>
        public static bool[] Cloth(V3[] q, V3[] qn, KdTree all, V3[] BS, V3[] BSN, KdTree btree, double tight, double deep = 0.03, double outReach = 0.08)
        {
            var keep = new bool[q.Length];
            Nd.ParallelFor(q.Length, i =>
            {
                var (j, _) = btree.Nearest(q[i]); var n = BSN[j]; double h = (q[i] - BS[j]).Dot(n);
                if (h > -tight) { keep[i] = true; return; }
                if (h < -deep || qn[i].Dot(n) < 0.5) return;
                for (double t = 0.008; t <= outReach; t += 0.003) if (all.Nearest(q[i] + n * t, 0.004).i >= 0) return;
                keep[i] = true;
            });
            return keep;
        }

        /// <summary>Shirt vertices (of its triangles) that lie in front of the top: the outside of the top's cloth (as `Cloth`
        /// counts it, facing out) more than `tol` behind the vertex, looking from it in along the skin normal down to `reach`
        /// under the skin, and none of the top's cloth in front of it. Cloth facing in is the inner side of double-sided cloth
        /// or a lining; shirt with cloth in front of it lies between two layers of the top (a vent's underlap, a pocket
        /// bag): both stay hidden. Bind pose, the shape every pose is skinned from. Returns the count, the deepest cloth
        /// behind a vertex and that vertex.</summary>
        public static (int count, double worst, V3 at) Outside(MeshBin top, MeshBin shirt, MeshBin body, double tight = 0.002, double tol = 0.001, double reach = 0.03)
        {
            var BP = Nd.Pts(body.P); var (BS, BSN) = Nd.Dense(BP, body.T, 0.006, Nd.VertexNormals(BP, body.T)); var btree = new KdTree(BS);
            var TV = Nd.Pts(top.P); var TT = top.T; int tc = TT.Length / 3;
            var (TD, _) = Nd.Dense(TV, TT, 0.003); var dtree = new KdTree(TD);
            var cen = new V3[tc]; var fn = new V3[tc];
            for (int t = 0; t < tc; t++) { cen[t] = (TV[TT[t * 3]] + TV[TT[t * 3 + 1]] + TV[TT[t * 3 + 2]]) * (1 / 3.0); fn[t] = Nd.FaceNormalRaw(TV, TT, t).Norm(); }
            var cloth = Cloth(cen, fn, dtree, BS, BSN, btree, tight);
            // triangles by 2 cm cell of their bounding box
            const double cell = 0.02;
            static (int, int, int) Cell(V3 p) => ((int)Math.Floor(p.X / cell), (int)Math.Floor(p.Y / cell), (int)Math.Floor(p.Z / cell));
            var grid = new Dictionary<(int, int, int), List<int>>();
            for (int t = 0; t < tc; t++)
            {
                if (!cloth[t]) continue;
                V3 a = TV[TT[t * 3]], b = TV[TT[t * 3 + 1]], c = TV[TT[t * 3 + 2]];
                var lo = Cell(new V3(Math.Min(a.X, Math.Min(b.X, c.X)), Math.Min(a.Y, Math.Min(b.Y, c.Y)), Math.Min(a.Z, Math.Min(b.Z, c.Z))));
                var hi = Cell(new V3(Math.Max(a.X, Math.Max(b.X, c.X)), Math.Max(a.Y, Math.Max(b.Y, c.Y)), Math.Max(a.Z, Math.Max(b.Z, c.Z))));
                for (int x = lo.Item1; x <= hi.Item1; x++) for (int y = lo.Item2; y <= hi.Item2; y++) for (int z = lo.Item3; z <= hi.Item3; z++)
                    { if (!grid.TryGetValue((x, y, z), out var l)) grid[(x, y, z)] = l = new List<int>(); l.Add(t); }
            }
            bool Hit(V3 o, V3 d, int t, out double tt)
            {
                V3 a = TV[TT[t * 3]], b = TV[TT[t * 3 + 1]], c = TV[TT[t * 3 + 2]];
                var e1 = b - a; var e2 = c - a; var p = d.Cross(e2); double det = e1.Dot(p); tt = 0;
                if (Math.Abs(det) < 1e-12) return false;
                double inv = 1 / det; var s = o - a; double u = s.Dot(p) * inv; if (u < 0 || u > 1) return false;
                var qv = s.Cross(e1); double v = d.Dot(qv) * inv; if (v < 0 || u + v > 1) return false;
                tt = e2.Dot(qv) * inv; return true;
            }
            var SP = Nd.Pts(shirt.P); var used = new bool[shirt.VC]; foreach (var i in shirt.T) used[i] = true;
            var depth = new double[shirt.VC];
            Nd.ParallelFor(shirt.VC, v =>
            {
                if (!used[v]) return;
                var (j, _) = btree.Nearest(SP[v]); var d = -BSN[j]; double len = (SP[v] - BS[j]).Dot(BSN[j]) + reach;
                if (len <= tol) return;
                var seen = new HashSet<int>(); double best = 0;
                for (double s = 0; s <= len + cell; s += cell / 4)
                    if (grid.TryGetValue(Cell(SP[v] + d * Math.Min(s, len)), out var l))
                        foreach (var t in l) if (seen.Add(t) && fn[t].Dot(d) < -0.3 && Hit(SP[v], d, t, out var tt) && tt > tol && tt < len && tt > best) best = tt;
                if (best > 0) for (double s = 0.002; s <= 0.15; s += 0.003) if (dtree.Nearest(SP[v] - d * s, 0.003).i >= 0) return;
                depth[v] = best;
            });
            int count = 0, w = -1;
            for (int v = 0; v < shirt.VC; v++) if (depth[v] > 0) { count++; if (w < 0 || depth[v] > depth[w]) w = v; }
            return (count, w < 0 ? 0 : depth[w], w < 0 ? default : SP[w]);
        }
    }
}
