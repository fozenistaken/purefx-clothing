namespace ArmFit.Pipe
{
    /// <summary>The parts of a men's shirt that keep the template's own shape instead of the fitted one: the collar of a
    /// button-up, points included, and the sleeves under a top without sleeves. Fitted, the collar's back crumples into the
    /// neck, and a sleeve tears at the armpit because its inner side follows the top.</summary>
    public static class CollarKeep
    {
        /// <summary>collar: null leaves the neck as it was fitted. sleeves: the sleeves keep the template's shape too (tops
        /// without sleeves).</summary>
        public static MeshBin Run(MeshBin template, int[] collar, MeshBin top, MeshBin body, MeshBin shirt, bool sleeves)
        {
            const double full = 0.08, fade = 0.16, clear = 0.002, deep = 0.04;
            int vc = template.VC; var S = Nd.Pts(template.P); var P = Nd.Pts(shirt.P); var wl = new Welded(S, template.T);
            var want = new double[vc]; var own = new double[vc]; var ownWeight = new double[vc];
            if (collar != null)
            {
                var ring = new KdTree(collar.Select(i => S[i]).ToArray()); var flap = Flap(template, collar);
                var stay = new KdTree(Enumerable.Range(0, vc).Where(v => flap[v] > 0.5).Concat(collar).Select(v => S[v]).ToArray());
                Nd.ParallelFor(vc, v =>
                {
                    want[v] = Nd.Smooth(Nd.Clip((fade - ring.Nearest(S[v]).d) / (fade - full), 0, 1)); own[v] = Nd.Smooth(Nd.Clip(1 - stay.Nearest(S[v]).d / 0.02, 0, 1));
                    want[v] *= 1 - (1 - own[v]) * (1 - Nd.Smooth(Nd.Clip((0.13 - Math.Abs(S[v].X)) / 0.04, 0, 1)));
                });
            }
            if (sleeves)
            {
                var arm = SleeveWeight(template, wl); const double s0 = 0.05, s1 = 0.3, s2 = 0.6;
                for (int v = 0; v < vc; v++) { ownWeight[v] = Nd.Smooth(Nd.Clip((arm[v] - s0) / (s1 - s0), 0, 1)); want[v] = Math.Max(want[v], ownWeight[v]); own[v] = Math.Max(own[v], Nd.Smooth(Nd.Clip((arm[v] - s1) / (s2 - s1), 0, 1))); }
            }
            var near = Enumerable.Range(0, vc).Where(v => want[v] > 0).ToArray(); var cloth = new RayMesh(top); var through = new double[vc]; var dir = Outward(S, v => want[v] > 0, body);
            Nd.ParallelFor(near.Length, i => { int v = near[i]; if (own[v] < 1 && double.IsFinite(cloth.Hit(S[v] + dir[v] * clear, -dir[v], deep))) through[v] = 1; });
            var fitted = V(wl, wl.SpreadAvg(wl.SpreadMax(through, 3), 6)); var w = new double[vc];
            foreach (int v in near)
            {
                w[v] = want[v] * (1 - Nd.Clip(fitted[v], 0, 1) * (1 - own[v]));
                P[v] = S[v] * w[v] + P[v] * (1 - w[v]);
            }
            wl.WeldPositions(P);
            var moved = WeightXfer.Run(top, new MeshBin { VC = vc, P = Nd.Flat(P), I = template.I, W = template.W, T = template.T });
            var o = shirt.Copy(); o.P = Nd.Flat(P);
            for (int v = 0; v < vc; v++)
                if (w[v] > 0) Mix(o, v, moved, template, ownWeight[v]);
            return o;
        }

        /// <summary>Weights of vertex v: a share of the template's own, the rest from `other`. Sleeves follow the arm as in the
        /// template: weights taken from the top's armhole would hold their inner side to the chest.</summary>
        static void Mix(MeshBin o, int v, MeshBin other, MeshBin own, double share)
        {
            var sum = new Dictionary<int, double>();
            for (int k = v * 4; k < v * 4 + 4; k++) { sum[other.I[k]] = sum.GetValueOrDefault(other.I[k]) + other.W[k] * (1 - share); sum[own.I[k]] = sum.GetValueOrDefault(own.I[k]) + own.W[k] * share; }
            var top4 = sum.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(4).ToArray(); double total = top4.Sum(x => x.Value); int left = 255;
            for (int k = 3; k >= 0; k--) { int b = k < top4.Length ? (int)Math.Round(top4[k].Value / total * 255) : 0; if (k == 0) b = left; left -= b; o.I[v * 4 + k] = (byte)(k < top4.Length ? top4[k].Key : 0); o.W[v * 4 + k] = (byte)b; }
        }

        /// <summary>How much each vertex of the template follows the arm.</summary>
        public static double[] SleeveWeight(MeshBin template, Welded wl)
        {
            var bones = new HashSet<int> { 40, 41, 42, 65, 66, 69, 70, 71, 94, 95 }; var a = new double[template.VC];
            for (int v = 0; v < a.Length; v++) for (int k = 0; k < 4; k++) if (bones.Contains(template.I[v * 4 + k])) a[v] += template.W[v * 4 + k] / 255.0;
            return V(wl, wl.MaxToW(a, 0));
        }

        /// <summary>1 on the vertices of the turned-down collar, its points included: the outer face from the collar's top
        /// edge down to the next sharp edge, with the cloth's thickness.</summary>
        public static double[] Flap(MeshBin template, int[] collar)
        {
            var P = Nd.Pts(template.P); var T = template.T; int tc = template.TC; var wl = new Welded(P, T); V3 mean = default; foreach (var p in P) mean += p; mean = mean * (1.0 / P.Length);
            V3 At(int t) => (P[T[t * 3]] + P[T[t * 3 + 1]] + P[T[t * 3 + 2]]) * (1 / 3.0);
            var n = Enumerable.Range(0, tc).Select(t => Nd.FaceNormalRaw(P, T, t).Norm()).ToArray(); if (Enumerable.Range(0, tc).Sum(t => n[t].Dot(At(t) - mean)) < 0) for (int t = 0; t < tc; t++) n[t] = -n[t];
            double x = collar.Average(i => P[i].X), y = (collar.Min(i => P[i].Y) + collar.Max(i => P[i].Y)) / 2, rim = collar.Max(i => P[i].Z) - 0.012, smooth = Math.Cos(25 * Math.PI / 180);
            var edges = new Dictionary<(int, int), List<int>>(); (int, int) Edge(int t, int k) { int a = wl.Inv[T[t * 3 + k]], b = wl.Inv[T[t * 3 + (k + 1) % 3]]; return a < b ? (a, b) : (b, a); }
            for (int t = 0; t < tc; t++) for (int k = 0; k < 3; k++) { if (!edges.TryGetValue(Edge(t, k), out var l)) edges[Edge(t, k)] = l = new(2); l.Add(t); }
            var on = new bool[tc]; var todo = new Stack<int>();
            for (int t = 0; t < tc; t++) { var c = At(t); if (c.Z > rim && n[t].Dot(new V3(c.X - x, c.Y - y, 0).Norm()) > 0.3) { on[t] = true; todo.Push(t); } }
            while (todo.TryPop(out int t)) for (int k = 0; k < 3; k++) foreach (int o in edges[Edge(t, k)]) if (!on[o] && n[o].Dot(n[t]) > smooth) { on[o] = true; todo.Push(o); }
            var face = new KdTree(Enumerable.Range(0, tc).Where(t => on[t]).SelectMany(t => new[] { P[T[t * 3]], P[T[t * 3 + 1]], P[T[t * 3 + 2]], At(t) }).ToArray());
            return P.Select(p => face.Nearest(p, 0.003).i >= 0 ? 1.0 : 0).ToArray();
        }

        /// <summary>For each vertex near the collar, the way out from the body: the skin's normal averaged over 3 cm.</summary>
        public static V3[] Outward(V3[] S, Func<int, bool> wanted, MeshBin body)
        {
            var B = Nd.Pts(body.P); var BN = Nd.VertexNormals(B, body.T); V3 mean = default; foreach (var p in B) mean += p; mean = mean * (1.0 / B.Length);
            if (Enumerable.Range(0, B.Length).Sum(v => BN[v].Dot(B[v] - mean)) < 0) for (int v = 0; v < BN.Length; v++) BN[v] = -BN[v];
            var skin = new KdTree(B); var dir = new V3[S.Length];
            Nd.ParallelFor(S.Length, v =>
            {
                if (!wanted(v)) return;
                var l = new List<int>(); skin.Radius(S[v], skin.Nearest(S[v]).d + 0.03, l); V3 n = default; foreach (int j in l) n += BN[j]; dir[v] = n.Norm();
            });
            return dir;
        }

        /// <summary>Where the back of the collar crosses the top's own collar it moves straight in towards the neck, by an
        /// even amount that changes slowly around the neck, until all of it lies inside.</summary>
        public static MeshBin TuckIn(MeshBin template, int[] collar, MeshBin shirt, MeshBin top)
        {
            const int N = 72; const double clear = 0.003, most = 0.02, reach = 100 * Math.PI / 180;
            var S = Nd.Pts(template.P); var P = Nd.Pts(shirt.P); var leaf = Flap(template, collar); var cloth = new RayMesh(top);
            double x = collar.Average(i => P[i].X), y = (collar.Min(i => P[i].Y) + collar.Max(i => P[i].Y)) / 2;
            V3 Out(V3 p) => new V3(p.X - x, p.Y - y, 0).Norm(); int Bin(V3 p) => (int)((Math.Atan2(p.X - x, p.Y - y) + Math.PI) / (2 * Math.PI) * N) % N;
            var at = Enumerable.Range(0, P.Length).Where(v => leaf[v] > 0.5).ToArray(); var over = new double[at.Length];
            Nd.ParallelFor(at.Length, i => { var p = P[at[i]]; var u = Out(p); over[i] = cloth.Hit(p + u * 0.04, -u, 0.07) - 0.04; if (!double.IsFinite(over[i])) over[i] = double.NaN; });
            var need = new double[N];
            for (int b = 0; b < N; b++)
            {
                double angle = Math.Abs((b + 0.5) / N * 2 * Math.PI - Math.PI); if (angle > reach) continue;
                var d = Enumerable.Range(0, at.Length).Where(i => !double.IsNaN(over[i]) && Bin(P[at[i]]) == b).Select(i => over[i]).ToArray();
                if (d.Length > 0) need[b] = Nd.Clip(d.Where(o => o <= most).DefaultIfEmpty(-1).Max() + clear, 0, most);
            }
            if (need.All(n => n == 0)) return shirt;
            var wide = Enumerable.Range(0, N).Select(b => Enumerable.Range(-3, 7).Max(o => need[(b + o + N) % N])).ToArray();
            for (int it = 0; it < 6; it++) wide = Enumerable.Range(0, N).Select(b => (wide[(b + N - 1) % N] + 2 * wide[b] + wide[(b + 1) % N]) / 4).ToArray();
            var stay = new KdTree(at.Concat(collar).Select(v => S[v]).ToArray()); var o = shirt.Copy();
            for (int v = 0; v < P.Length; v++)
            {
                double w = Nd.Smooth(Nd.Clip(1 - stay.Nearest(S[v]).d / 0.03, 0, 1)); if (w <= 0) continue;
                double f = (Math.Atan2(P[v].X - x, P[v].Y - y) + Math.PI) / (2 * Math.PI) * N - 0.5; int b = (int)Math.Floor(f); double s = f - b;
                P[v] -= Out(P[v]) * (w * (wide[(b + N) % N] * (1 - s) + wide[(b + 1) % N] * s));
            }
            o.P = Nd.Flat(P);
            return o;
        }

        /// <summary>What the cut does with each triangle of the collar: Lie = part of a side that lies over the top, Whole =
        /// stays uncut, Gone = goes; Tips = where a loose point was removed.</summary>
        public sealed record Plan(bool[] Lie, bool[] Whole, bool[] Gone, V3[] Tips);

        /// <summary>The collar's points lie over the top where they are seen. A side whose points are mostly under the top (a
        /// denim jacket's own collar) is cut like the rest of the shirt.</summary>
        public static Plan Points(MeshBin template, int[] collar, V3[] P, V3[] normals, int[] T, int[] inv, int NW, MeshBin top, MeshBin body)
        {
            int vc = P.Length, tc = T.Length / 3; var S = Nd.Pts(template.P); var ring = new KdTree(collar.Select(i => S[i]).ToArray()); var far = S.Select(p => ring.Nearest(p).d).ToArray();
            var leaf = Flap(template, collar).Select(x => x > 0.5).ToArray(); var outward = Outward(S, v => far[v] < 0.2, body); var cloth = new RayMesh(top);
            var points = Enumerable.Range(0, vc).Where(v => leaf[v] && far[v] > 0.01).ToArray(); var under = new bool[vc];
            Nd.ParallelFor(points.Length, i => { int v = points[i]; under[v] = double.IsFinite(cloth.Hit(P[v] + outward[v] * 0.001, outward[v], 0.04)); });
            bool Over(bool left) { var side = points.Where(v => P[v].X > 0 == left).ToArray(); return side.Count(v => under[v]) < side.Length * 0.5; }
            bool overL = Over(true), overR = Over(false); bool All(int t) => leaf[T[t * 3]] && leaf[T[t * 3 + 1]] && leaf[T[t * 3 + 2]];
            var lie = new bool[tc]; for (int t = 0; t < tc; t++) lie[t] = All(t) && (P[T[t * 3]].X > 0 ? overL : overR);
            // the strip that joins the points' underside to the chest lies on the top's cloth there: it goes
            var flap = new KdTree(Enumerable.Range(0, vc).Where(v => leaf[v]).Select(v => S[v]).ToArray()); var strip = new bool[vc];
            Nd.ParallelFor(vc, v => strip[v] = far[v] > 0 && !leaf[v] && Math.Abs(P[v].X) > 0.08 && flap.Nearest(S[v], 0.015).i >= 0 && double.IsFinite(cloth.Hit(P[v] + outward[v] * 0.0005, -outward[v], 0.03)));
            var gone = new bool[tc]; for (int t = 0; t < tc; t++) gone[t] = strip[T[t * 3]] || strip[T[t * 3 + 1]] || strip[T[t * 3 + 2]];
            var whole = (bool[])lie.Clone(); var tips = new List<V3>();
            foreach (int t in Loose(P, normals, T, inv, NW, Enumerable.Range(0, tc).Where(All).ToArray(), under, cloth)) { whole[t] = false; gone[t] = true; tips.Add(P[T[t * 3]]); }
            return new(lie, whole, gone, tips.ToArray());
        }

        /// <summary>The triangles of points that come out from under the top's own collar cut off from the rest of the shirt's
        /// collar, as someone in front sees them: seen parts that do not reach the collar's top edge.</summary>
        static IEnumerable<int> Loose(V3[] P, V3[] normals, int[] T, int[] inv, int NW, int[] leaf, bool[] under, RayMesh cloth)
        {
            double rim = leaf.Max(t => P[T[t * 3]].Z) - 0.012; var mid = leaf.Select(t => (P[T[t * 3]] + P[T[t * 3 + 1]] + P[T[t * 3 + 2]]) * (1 / 3.0)).ToArray();
            int[] apart = null, joined = null;
            // once one point is loose, a joint thinner than `thin` does not hold the other one either
            foreach (double thin in new[] { 0, 0.006 })
            {
                if (thin > 0 && !apart.Any(n => n >= 2)) break;
                apart = new int[leaf.Length]; joined = new int[leaf.Length];
                foreach (double yaw in new[] { -20.0, 0, 20 })
                {
                    var look = new V3(Math.Sin(yaw * Math.PI / 180), -Math.Cos(yaw * Math.PI / 180), 0); var seen = new bool[leaf.Length]; var shut = new bool[leaf.Length];
                    Nd.ParallelFor(leaf.Length, i =>
                    {
                        int t = leaf[i]; var n = Nd.FaceNormalRaw(P, T, t); if (n.Dot(normals[T[t * 3]] + normals[T[t * 3 + 1]] + normals[T[t * 3 + 2]]) < 0) n = -n;
                        shut[i] = double.IsFinite(cloth.Hit(mid[i] + look * 0.0005, look, 0.3)); seen[i] = n.Dot(look) > 0 && !shut[i];
                    });
                    if (thin > 0 && shut.Any(x => x)) { var lid = new KdTree(mid.Where((_, i) => shut[i]).ToArray()); for (int i = 0; i < leaf.Length; i++) seen[i] &= lid.Nearest(mid[i], thin).i < 0; }
                    var open = Enumerable.Range(0, leaf.Length).Where(i => seen[i]).ToArray(); var part = Parts(T, inv, NW, open.Select(i => leaf[i]));
                    foreach (var g in open.GroupBy(i => part[inv[T[leaf[i] * 3]]])) { var votes = g.Any(i => P[T[leaf[i] * 3]].Z > rim) ? joined : apart; foreach (int i in g) votes[i]++; }
                }
            }
            var gone = new bool[NW]; var kept = new bool[NW];
            for (int i = 0; i < leaf.Length; i++) for (int k = 0; k < 3; k++) { int w = inv[T[leaf[i] * 3 + k]]; if (apart[i] >= 2) gone[w] = true; if (joined[i] >= 2) kept[w] = true; }
            bool Touches(int t) => gone[inv[T[t * 3]]] || gone[inv[T[t * 3 + 1]]] || gone[inv[T[t * 3 + 2]]];
            // out to the top's edge: the thin rim around the point, and what it shares with the covered part; never round to the back
            for (int it = 0; it < 8; it++)
                foreach (int w in leaf.Where(Touches).SelectMany(t => new[] { T[t * 3], T[t * 3 + 1], T[t * 3 + 2] }).Where(v => !under[v] && !kept[inv[v]] && normals[v].Y < 0.3).Select(v => inv[v]).ToList()) gone[w] = true;
            return leaf.Where(Touches).ToArray();
        }

        /// <summary>For each welded vertex the connected part it is in, over the given triangles.</summary>
        public static int[] Parts(int[] T, int[] inv, int NW, IEnumerable<int> tris)
        {
            var root = Enumerable.Range(0, NW).ToArray(); int Top(int x) { while (root[x] != x) x = root[x] = root[root[x]]; return x; }
            foreach (int t in tris) { int a = Top(inv[T[t * 3]]); root[Top(inv[T[t * 3 + 1]])] = a; root[Top(inv[T[t * 3 + 2]])] = a; }
            return Enumerable.Range(0, NW).Select(Top).ToArray();
        }

        /// <summary>Kept shirt that lies on the top's cloth at the shoulders, or beside a removed point: it goes. On the chest
        /// such a rule eats holes in good shirts.</summary>
        public static void OffTop(V3[] P, int[] T, bool[] keep, Plan plan, MeshBin top, MeshBin body)
        {
            var cloth = new RayMesh(top); var outward = Outward(P, _ => true, body); var tips = plan.Tips.Length > 0 ? new KdTree(plan.Tips) : null;
            Nd.ParallelFor(keep.Length, t =>
            {
                if (!keep[t] || plan.Whole[t]) return;
                int a = T[t * 3], b = T[t * 3 + 1], c = T[t * 3 + 2]; var p = (P[a] + P[b] + P[c]) * (1 / 3.0); if (!(Math.Abs(p.X) > 0.12 && p.Z > 0.35) && !(tips?.Nearest(p, 0.03).i >= 0)) return;
                var u = (outward[a] + outward[b] + outward[c]).Norm();
                if (double.IsFinite(cloth.Hit(p + u * 0.0005, -u, 0.03)) && !double.IsFinite(cloth.Hit(p + u * 0.0005, u, 0.04))) keep[t] = false;
            });
        }

        static double[] V(Welded wl, double[] perW) => wl.Inv.Select(i => perW[i]).ToArray();

        /// <summary>The flat pieces that close the template inside the neck: they meet in one point on the neck's axis and lie
        /// under the head, where a seam between head and chest can show them.</summary>
        public static bool[] Cap(MeshBin template, int[] collar)
        {
            var P = Nd.Pts(template.P); var T = template.T; int tc = template.TC; var wl = new Welded(P, T); var cap = new bool[tc];
            double x = collar.Average(i => P[i].X), y = (collar.Min(i => P[i].Y) + collar.Max(i => P[i].Y)) / 2, z = collar.Min(i => P[i].Z);
            var of = new List<int>[wl.NW]; for (int i = 0; i < of.Length; i++) of[i] = new(); for (int t = 0; t < tc; t++) for (int k = 0; k < 3; k++) of[wl.Inv[T[t * 3 + k]]].Add(t);
            var apex = Enumerable.Range(0, template.VC).Where(v => P[v].Z > z - 0.02 && Math.Abs(P[v].X - x) < 0.02 && Math.Abs(P[v].Y - y) < 0.04).OrderByDescending(v => of[wl.Inv[v]].Count).ThenBy(v => Math.Abs(P[v].X - x)).FirstOrDefault(-1);
            if (apex < 0 || of[wl.Inv[apex]].Count < 8) return cap;
            foreach (int first in of[wl.Inv[apex]])
            {
                var n = Nd.FaceNormalRaw(P, T, first).Norm(); var todo = new Stack<int>(); todo.Push(first); cap[first] = true;
                while (todo.TryPop(out int t))
                    for (int k = 0; k < 3; k++) foreach (int o in of[wl.Inv[T[t * 3 + k]]]) if (!cap[o] && Nd.FaceNormalRaw(P, T, o).Norm().Dot(n) > 0.99999) { cap[o] = true; todo.Push(o); }
            }
            return cap;
        }
    }
}
