namespace ArmFit.Pipe
{
    /// <summary>Last pass for a fitted undershirt. Sleeves go under tops with sleeves (cut at the template's
    /// 50% arm-weight line); shirt is kept only within `margin` (surface distance, smoothed field) of shirt that is seen
    /// cleanly (clean >= 2 in the strict or loose all-pose map, and clean > poke in the strict map, and not covered shirt
    /// on the back / sides showing in front of the top's cloth); hidden shirt that pokes (strict map) goes with one ring;
    /// small islands go.</summary>
    public static class ShirtCut
    {
        public static MeshBin Run(MeshBin template, int[] collarIds, MeshBin shirt, int[] strict, int[] loose, MeshBin top, bool cutSleeve, out string info, MeshBin arms = null, MeshBin collarSkin = null, bool keepHem = true, MeshBin lowr = null, MeshBin skin = null, bool overTrousers = false, MeshBin openNeck = null, MeshBin head = null)
        {
            if (template.VC != shirt.VC) throw new Exception($"template has {template.VC} vertices, shirt {shirt.VC}");
            int unCrumpled = 0; double unMax = 0;
            if (Nd.EnvI("CUT_UNCRUMPLE", 1) > 0) (shirt, unCrumpled, unMax) = Uncrumple(template, shirt, Nd.Env("CUT_UNCRUMPLE_Z0", 0.25), Nd.Env("CUT_UNCRUMPLE_Z1", 0.35), Nd.EnvI("CUT_UNCRUMPLE_ITER", 150));
            if (openNeck != null) shirt = CollarKeep.TuckIn(template, collarIds, shirt, top);
            bool vest = !cutSleeve && skin == null;   // men's tops without sleeves: the shirt's own sleeves stay whole
            int vc = shirt.VC, tc = shirt.TC; var ST = shirt.T;
            if (strict.Length != 2 * tc || loose.Length != 2 * tc) throw new Exception("seen map has a different triangle count");
            var SP = Nd.Pts(shirt.P).Select(p => new V3((float)p.X, (float)p.Y, (float)p.Z)).ToArray();
            var seen = new bool[tc];
            for (int t = 0; t < tc; t++) seen[t] = strict[2 * t] >= 2 || loose[2 * t] >= 2;
            for (int t = 0; t < tc; t++) if (strict[2 * t + 1] > strict[2 * t]) seen[t] = false;
            double margin = Nd.Env("CUT_MARGIN", 0.07);
            // welded vertices (seam copies share a place)
            var wl = new Welded(SP, ST); var inv = wl.Inv; int NW = wl.NW;
            // covered shirt on the back and sides (below the collar) that shows in front of the top's cloth = deep poke
            var covT = new bool[tc]; KdTree tt = null; CollarKeep.Plan collar = null;
            if (top != null)
            {
                var TP = Nd.Pts(top.P); var pts = new List<V3>(TP);
                for (int t = 0; t < top.TC; t++)
                {
                    V3 A = TP[top.T[t * 3]], B = TP[top.T[t * 3 + 1]], C = TP[top.T[t * 3 + 2]];
                    double L = Math.Max(Math.Max((A - B).Len, (B - C).Len), (C - A).Len); int k = (int)Math.Clamp(Math.Ceiling(L / 0.004), 1, 40);
                    for (int u = 0; u <= k; u++) for (int v = 0; v <= k - u; v++) pts.Add(A * (u / (double)k) + B * (v / (double)k) + C * (1 - (u + v) / (double)k));
                }
                tt = new KdTree(pts.ToArray());
                var VN = new V3[vc]; for (int t = 0; t < tc; t++) { var fn = Nd.FaceNormalRaw(SP, ST, t); for (int k = 0; k < 3; k++) VN[ST[t * 3 + k]] += fn; }
                for (int v = 0; v < vc; v++) VN[v] = VN[v] * (1.0 / (VN[v].Len + 1e-12));
                V3 mean = default; foreach (var p in SP) mean += p; mean = mean * (1.0 / vc);
                double sgn = 0; for (int v = 0; v < vc; v++) sgn += VN[v].Dot(SP[v] - mean);
                if (sgn / vc < 0) for (int v = 0; v < vc; v++) VN[v] = -VN[v];
                var cv = new bool[vc];
                Nd.ParallelFor(vc, v =>
                {
                    for (double t = -0.06; t <= 0.0601; t += 0.003) if (tt.Nearest(SP[v] + VN[v] * t, 0.005).i >= 0) { cv[v] = true; break; }
                });
                var back = new bool[vc]; double ny = Nd.Env("CUT_BACK_NY", -0.2);
                for (int v = 0; v < vc; v++) back[v] = VN[v].Y > ny;
                if (collarIds != null && collarIds.Length > 0)
                {
                    var ct = new KdTree(collarIds.Select(i => SP[i]).ToArray()); double keep = Nd.Env("CUT_COLLAR_KEEP", 0.025);
                    for (int v = 0; v < vc; v++) if (back[v] && ct.Nearest(SP[v]).d <= keep) back[v] = false;
                }
                for (int t = 0; t < tc; t++) { int a = ST[t * 3], b = ST[t * 3 + 1], c = ST[t * 3 + 2]; covT[t] = cv[a] && back[a] && cv[b] && back[b] && cv[c] && back[c]; }
                if (openNeck != null)
                {
                    collar = CollarKeep.Points(template, collarIds, SP, VN, ST, inv, NW, top, openNeck);
                    for (int t = 0; t < tc; t++) if (collar.Lie[t]) { covT[t] = false; seen[t] |= loose[2 * t] >= 2 || loose[2 * t + 1] >= 2 || strict[2 * t + 1] >= 2; }
                }
                for (int t = 0; t < tc; t++) if (covT[t]) seen[t] = false;
            }
            // the part of the shirt hanging below the top's own hem stays. The seen maps call it hidden where it dips into the
            // test trousers, but players wear other trousers. Hem height per 10 degrees around the body, from the top's
            // cloth that does not follow the arms.
            int nHem = 0; double[] h2 = null;
            static int Bin(V3 p) => (int)((Math.Atan2(p.X, p.Y) + Math.PI) / (2 * Math.PI) * 36) % 36;
            if (keepHem && top != null)
            {
                var TP = Nd.Pts(top.P); var hem = Enumerable.Repeat(double.PositiveInfinity, 36).ToArray();
                var ARMB = new bool[256]; foreach (var b in new[] { 40, 41, 42, 65, 66, 69, 70, 71, 94, 95 }) ARMB[b] = true;
                for (int v = 0; v < top.VC; v++)
                {
                    double aw = 0; for (int k = 0; k < 4; k++) if (ARMB[top.I[v * 4 + k]]) aw += top.W[v * 4 + k] / 255.0;
                    if (aw > 0.3 || TP[v].Z > 0.35) continue;
                    int b = Bin(TP[v]); hem[b] = Math.Min(hem[b], TP[v].Z);
                }
                // a bin with no cloth (an opening) takes the higher of its neighbours' hems
                h2 = (double[])hem.Clone();
                for (int b = 0; b < 36; b++) if (double.IsInfinity(hem[b])) h2[b] = Math.Max(Next(b, -1), Next(b, 1));
                double Next(int b, int d) { for (int i = 1; i < 36; i++) { var x = hem[((b + d * i) % 36 + 36) % 36]; if (!double.IsInfinity(x)) return x; } return double.NegativeInfinity; }
                // the shirt's lower part in the top's openings stays whole too, up to `band` above the hem. The seen maps drop those triangles as poking where they dip into the test trousers;
                // other trousers fit differently and the shirt is moved over the trousers below. Open = the line from the
                // triangle straight out from the body's axis meets none of the top's cloth.
                double band = Nd.Env("CUT_HEM_BAND", 0.12);
                double hx = 0, hy = 0; int hn = 0;
                foreach (var p in SP) if (p.Z < 0.30) { hx += p.X; hy += p.Y; hn++; }
                if (hn > 0) { hx /= hn; hy /= hn; }
                for (int t = 0; t < tc; t++)
                {
                    if (seen[t]) continue;
                    var c = (SP[ST[t * 3]] + SP[ST[t * 3 + 1]] + SP[ST[t * 3 + 2]]) * (1 / 3.0);
                    double hz = h2[Bin(c)];
                    if (c.Z < hz - 0.005) { seen[t] = true; nHem++; continue; }
                    if (c.Z >= hz + band || tt == null || hn == 0) continue;
                    double dx = c.X - hx, dy = c.Y - hy, r = Math.Sqrt(dx * dx + dy * dy); if (r < 0.05) continue;
                    var od = new V3(dx / r, dy / r, 0); bool covered = false;
                    for (double s = 0; s <= 0.10 && !covered; s += 0.003) covered = tt.Nearest(c + od * s, 0.004).i >= 0;
                    if (!covered) { seen[t] = true; nHem++; }
                }
            }
            int pokeMin = Nd.EnvI("CUT_POKE", 2);
            var poke = new bool[tc]; for (int t = 0; t < tc; t++) poke[t] = (strict[2 * t + 1] >= pokeMin || (covT[t] && strict[2 * t] >= 2)) && !seen[t];
            // sleeves: template weight on the arm bones
            var ARM = new bool[256]; foreach (var b in new[] { 40, 41, 42, 65, 66, 69, 70, 71, 94, 95 }) ARM[b] = true;
            var swn = new double[NW];
            for (int v = 0; v < vc; v++) { double s = 0; for (int k = 0; k < 4; k++) if (ARM[template.I[v * 4 + k]]) s += template.W[v * 4 + k]; s /= 255.0; if (s > swn[inv[v]]) swn[inv[v]] = s; }
            var sleeve = new bool[tc];
            if (cutSleeve) for (int t = 0; t < tc; t++) sleeve[t] = (swn[inv[ST[t * 3]]] + swn[inv[ST[t * 3 + 1]]] + swn[inv[ST[t * 3 + 2]]]) / 3 > 0.5;
            var keepT = sleeve.Select(x => !x).ToArray();
            // graph over kept triangles' edges, duplicates summed (scipy coo -> csr), shortest paths from seen vertices
            var adj = new Dictionary<(int, int), double>();
            for (int t = 0; t < tc; t++)
            {
                if (!keepT[t]) continue;
                foreach (var (pa, pb) in new[] { (0, 1), (1, 2), (2, 0) })
                {
                    int a = inv[ST[t * 3 + pa]], b = inv[ST[t * 3 + pb]];
                    double len = (SP[ST[t * 3 + pa]] - SP[ST[t * 3 + pb]]).Len;
                    adj[(a, b)] = adj.GetValueOrDefault((a, b)) + len; adj[(b, a)] = adj.GetValueOrDefault((b, a)) + len;
                }
            }
            var nbr = new List<(int, double)>[NW]; for (int i = 0; i < NW; i++) nbr[i] = new();
            foreach (var kv in adj) nbr[kv.Key.Item1].Add((kv.Key.Item2, kv.Value));
            var dist = Enumerable.Repeat(double.PositiveInfinity, NW).ToArray();
            var pq = new PriorityQueue<int, double>();
            for (int t = 0; t < tc; t++) if (seen[t] && keepT[t]) for (int k = 0; k < 3; k++) { int w = inv[ST[t * 3 + k]]; if (dist[w] != 0) { dist[w] = 0; pq.Enqueue(w, 0); } }
            double lim = margin * 1.01;
            while (pq.TryDequeue(out int u, out double du))
            {
                if (du > dist[u]) continue;
                foreach (var (v, wgt) in nbr[u]) { double nd = du + wgt; if (nd <= lim && nd < dist[v]) { dist[v] = nd; pq.Enqueue(v, nd); } }
            }
            // smooth cut line: average the distance field over neighbours (unique adjacency + self) before the threshold
            var deg = new double[NW]; for (int i = 0; i < NW; i++) deg[i] = nbr[i].Count + 1e-9;
            var d = dist.Select(x => Math.Min(x, margin * 2)).ToArray();
            for (int it = 0; it < Nd.EnvI("CUT_SMOOTH", 12); it++)
            {
                var nd = new double[NW];
                for (int i = 0; i < NW; i++) { double s = 0; foreach (var (v, _) in nbr[i]) s += d[v]; nd[i] = 0.5 * d[i] + 0.5 * s / deg[i]; }
                d = nd;
            }
            var near = new bool[tc];
            for (int t = 0; t < tc; t++) near[t] = (d[inv[ST[t * 3]]] <= margin && d[inv[ST[t * 3 + 1]]] <= margin && d[inv[ST[t * 3 + 2]]] <= margin) || seen[t];
            var cand = new bool[tc]; for (int t = 0; t < tc; t++) cand[t] = keepT[t] && !seen[t];
            // triangle neighbours across welded edges (consecutive equal keys after sorting, as numpy)
            var ek = new List<(long key, int tri)>(tc * 3);
            for (int t = 0; t < tc; t++)
                foreach (var (pa, pb) in new[] { (0, 1), (1, 2), (2, 0) })
                {
                    int a = inv[ST[t * 3 + pa]], b = inv[ST[t * 3 + pb]]; if (a > b) (a, b) = (b, a);
                    ek.Add(((long)a * NW + b, t));
                }
            // numpy: concat by edge position then argsort (quicksort); ties order is not stable there, pairs are what matter
            var sorted = ek.Select((x, i) => (x.key, x.tri, i)).OrderBy(x => x.key).ThenBy(x => x.i).ToArray();
            var na = new List<int>(); var nb_ = new List<int>();
            for (int i = 0; i + 1 < sorted.Length; i++) if (sorted[i].key == sorted[i + 1].key) { na.Add(sorted[i].tri); nb_.Add(sorted[i + 1].tri); }
            int[] Count(bool[] k)
            {
                var c = new int[tc];
                for (int i = 0; i < na.Count; i++) { if (k[nb_[i]]) c[na[i]]++; if (k[na[i]]) c[nb_[i]]++; }
                return c;
            }
            for (int it = 0; it < 3; it++)
            {
                var k = new bool[tc]; for (int t = 0; t < tc; t++) k[t] = near[t] && keepT[t];
                var c = Count(k); for (int t = 0; t < tc; t++) near[t] = near[t] || (cand[t] && c[t] >= 2);
            }
            for (int it = 0; it < 3; it++)
            {
                var k = new bool[tc]; for (int t = 0; t < tc; t++) k[t] = near[t] && keepT[t];
                var c = Count(k); for (int t = 0; t < tc; t++) near[t] = near[t] && !(cand[t] && c[t] <= 1);
            }
            for (int t = 0; t < tc; t++) keepT[t] = keepT[t] && near[t];
            var pk = (bool[])poke.Clone();
            for (int r = 0; r < Nd.EnvI("CUT_POKE_RINGS", 1); r++)
            {
                var c = Count(pk); for (int t = 0; t < tc; t++) pk[t] = pk[t] || (c[t] > 0 && !seen[t]);
            }
            for (int t = 0; t < tc; t++) if (pk[t]) keepT[t] = false;
            // button-ups: the chest V of the template stays open. Chest skin the template shows (seen from the front or from above past the template)
            // is the V; fitted shirt in front of it, within 6 cm, is cut away.
            var vCut = (bool[])keepT.Clone();
            int nV = openNeck != null ? OpenV(template, openNeck, head, SP, ST, keepT) : 0;
            for (int t = 0; t < tc; t++) vCut[t] &= !keepT[t];
            // threads left hanging in the V: triangles beside the cut with at most one kept neighbour
            for (int it = 0; nV > 0 && it < 6; it++)
            {
                var beside = Count(vCut); var c = Count(keepT);
                for (int t = 0; t < tc; t++) if (keepT[t] && beside[t] > 0 && c[t] <= 1) { keepT[t] = false; vCut[t] = true; }
            }
            if (openNeck != null) { var cap = CollarKeep.Cap(template, collarIds); for (int t = 0; t < tc; t++) if (cap[t]) keepT[t] = false; }
            if (collar != null)
            {
                for (int t = 0; t < tc; t++) keepT[t] = collar.Whole[t] || keepT[t] && !collar.Gone[t];
                if (cutSleeve) CollarKeep.OffTop(SP, ST, keepT, collar, top, openNeck);
            }
            double Arm(int t) => (swn[inv[ST[t * 3]]] + swn[inv[ST[t * 3 + 1]]] + swn[inv[ST[t * 3 + 2]]]) / 3;
            V3 Mid(int t) => (SP[ST[t * 3]] + SP[ST[t * 3 + 1]] + SP[ST[t * 3 + 2]]) * (1 / 3.0);
            if (vest)
            {
                for (int t = 0; t < tc; t++) if (Arm(t) > 0.5) keepT[t] = true;
                // and the shirt's side within 14 cm of the armhole, or a raised arm shows the cut edge inside it (18 cm comes through the back)
                var armhole = Enumerable.Range(0, tc).Where(t => Arm(t) is > 0.35 and < 0.65).Select(Mid).ToArray();
                foreach (int s in new[] { -1, 1 })
                {
                    var hole = armhole.Where(v => v.X * s > 0).ToArray(); if (hole.Length == 0) continue;
                    double high = hole.Max(v => v.Z);
                    for (int t = 0; t < tc; t++) { var c = Mid(t); if (!keepT[t] && c.X * s > 0 && c.Z <= high && hole.Any(v => (v - c).Len < 0.14)) keepT[t] = true; }
                }
            }
            // islands (components over the kept triangles' first two edges, as numpy)
            var parent = Enumerable.Range(0, NW).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int t = 0; t < tc; t++)
            {
                if (!keepT[t]) continue;
                int a = Find(inv[ST[t * 3]]), b = Find(inv[ST[t * 3 + 1]]), c = Find(inv[ST[t * 3 + 2]]);
                parent[a] = b; parent[Find(c)] = Find(b);
            }
            var cnt = new Dictionary<int, int>(); for (int t = 0; t < tc; t++) if (keepT[t]) { int r = Find(inv[ST[t * 3]]); cnt[r] = cnt.GetValueOrDefault(r) + 1; }
            int island = Nd.EnvI("CUT_ISLAND", 40);
            for (int t = 0; t < tc; t++) if (keepT[t] && cnt[Find(inv[ST[t * 3]])] < island) keepT[t] = false;
            if (vest)
            {
                // a shirt that hangs out below the top on less than half of the way round is only scraps
                if (h2 != null)
                {
                    var below = Enumerable.Range(0, tc).Where(t => keepT[t] && Arm(t) <= 0.3 && Mid(t).Z < h2[Bin(Mid(t))] - 0.005).Select(t => Bin(Mid(t))).Distinct().ToList();
                    if (below.Count < 18 && !below.Any(x => x <= 1 || x >= 34))
                        for (int t = 0; t < tc; t++) if (keepT[t] && Arm(t) <= 0.3 && Mid(t).Z < h2[Bin(Mid(t))] + 0.02) keepT[t] = false;
                }
                // a separate piece of the template (a shoulder strap) goes when a tenth of it is cut away
                var part = CollarKeep.Parts(ST, inv, NW, Enumerable.Range(0, tc));
                foreach (var piece in Enumerable.Range(0, tc).GroupBy(t => part[inv[ST[t * 3]]]))
                    if (piece.Count() < 1500 && piece.Count(t => keepT[t]) < piece.Count() * 0.9) foreach (int t in piece) keepT[t] = false;
            }
            if (skin != null) Tidy(ST, SP, inv, keepT, sleeve, top);
            var tris = new List<int>(); for (int t = 0; t < tc; t++) if (keepT[t]) tris.AddRange(new[] { ST[t * 3], ST[t * 3 + 1], ST[t * 3 + 2] });
            int nSleeve = sleeve.Count(x => x), nHidden = Enumerable.Range(0, tc).Count(t => !near[t] && !sleeve[t]), nPoke = Enumerable.Range(0, tc).Count(t => pk[t] && near[t] && !sleeve[t]);
            var outMesh = shirt.WithTris(tris.ToArray()); outMesh.P = (double[])outMesh.P.Clone();   // own copy: its cut edges move
            int lifted = !cutSleeve && arms != null ? LiftSleeves(outMesh, swn, inv, arms, Nd.Env("CUT_SLEEVE_GAP", vest ? 0 : 0.008)) : 0;
            int moved = SmoothCutEdges(outMesh, inv, NW, ST, keepT, Nd.EnvI("CUT_EDGE_SMOOTH", 30), collar?.Whole);
            int overTr = h2 != null && lowr != null && Nd.EnvI("CUT_TROUSERS", overTrousers ? 1 : 0) > 0 ?   // off: the push made the hem fold over and showed the shirt's inside (renders of hipster:2); without it the hem was clean
                 OverTrousers(outMesh, inv, NW, lowr, p => h2[Bin(p)], Nd.Env("CUT_TROUSERS_ABOVE", 0.15), Nd.Env("CUT_TROUSERS_GAP", 0.006)) : 0;
            var (cl, cmax, cneed, ccap) = collarSkin != null ? LiftOffSkin(outMesh, inv, NW, collarSkin, tt, Nd.Env("CUT_SKIN_GAP", 0.003), Nd.Env("CUT_TOP_CLEAR", 0.0015)) : (0, 0.0, 0, 0);
            var unpulled = skin == null ? null : (double[])outMesh.P.Clone();
            var (pu, pmax) = Nd.Env("CUT_UNDER_TOP", 1) > 0 ? PullUnderTop(outMesh, inv, NW, tt, Nd.Env("CUT_UNDER_CLEAR", 0.002), Nd.Env("CUT_UNDER_REACH", 0.06), Nd.Env("CUT_UNDER_ZMAX", 0.30), Nd.Env("CUT_UNDER_SIDE", 0.04), lowr, Nd.Env("CUT_TROUSERS_GAP", 0.006), vest ? swn : null) : (0, 0.0);
            if (skin != null) { OutOfBody(outMesh, unpulled, skin, 0.004); Buttons(outMesh, template, inv, NW); }
            info = $"triangles {tris.Count / 3} of {tc} kept (sleeve {nSleeve}, hidden {nHidden}, poking {nPoke}), seen {seen.Count(x => x)}, cut edge vertices smoothed {moved}, sleeve vertices lifted off the arm {lifted}"
                + $", below the top's hem kept {nHem}, moved over the trousers {overTr}" + (collarSkin != null ? $", vertices lifted off the collar skin {cl} (max {1000 * cmax:F1} mm; {cneed} under the skin, {ccap} stopped short by the top)" : "")
                + $", pulled under the top {pu} (max {1000 * pmax:F1} mm), uncrumpled {unCrumpled} (max {1000 * unMax:F1} mm), opened in the V {nV}";
            return outMesh;
        }

        /// <summary>The small loose pieces of the template (buttons) get their own shape back, on the cloth they sit on.</summary>
        static void Buttons(MeshBin m, MeshBin template, int[] inv, int NW)
        {
            var TP = Nd.Pts(template.P); var T = template.T; int tc = template.TC; var root = Enumerable.Range(0, NW).ToArray();
            int Find(int x) { while (root[x] != x) { root[x] = root[root[x]]; x = root[x]; } return x; }
            for (int t = 0; t < tc; t++) { root[Find(inv[T[t * 3]])] = Find(inv[T[t * 3 + 1]]); root[Find(inv[T[t * 3 + 2]])] = Find(inv[T[t * 3 + 1]]); }
            var pieces = Enumerable.Range(0, tc).GroupBy(t => Find(inv[T[t * 3]])).Select(g => g.ToArray()).ToList();
            double Area(int t) => Nd.FaceNormalRaw(TP, T, t).Len / 2;
            bool Small(int[] p) => p.Sum(Area) < 0.003;
            V3 At(V3[] P, int t) => (P[T[t * 3]] + P[T[t * 3 + 1]] + P[T[t * 3 + 2]]) * (1 / 3.0);
            V3 Unit(V3 v) => v * (1 / Math.Max(v.Len, 1e-12));
            var cloth = pieces.Where(p => !Small(p)).SelectMany(p => p).ToArray(); if (cloth.Length == 0) return;
            var tree = new KdTree(cloth.Select(t => At(TP, t)).ToArray()); var MP = Nd.Pts(m.P);
            foreach (var p in pieces.Where(Small))
            {
                V3 c = default; foreach (var t in p) c += At(TP, t); c = c * (1.0 / p.Length);
                int on = cloth[tree.Nearest(c).i]; V3 n0 = Unit(Nd.FaceNormalRaw(TP, T, on)), n1 = Unit(Nd.FaceNormalRaw(MP, T, on)), axis = n0.Cross(n1); double cos = n0.Dot(n1), sin = axis.Len; axis = sin > 1e-6 ? axis * (1 / sin) : new V3(0, 0, 1);
                V3 Turn(V3 v) => v * cos + axis.Cross(v) * sin + axis * (axis.Dot(v) * (1 - cos));
                foreach (var v in p.SelectMany(t => new[] { T[t * 3], T[t * 3 + 1], T[t * 3 + 2] }).Distinct())
                {
                    var q = At(MP, on) + Turn(TP[v] - At(TP, on)); m.P[v * 3] = q.X; m.P[v * 3 + 1] = q.Y; m.P[v * 3 + 2] = q.Z;
                }
            }
        }

        /// <summary>Vertices that a pull brought more than `deep` metres inside the body go back to where they were.</summary>
        static void OutOfBody(MeshBin m, double[] before, MeshBin skin, double deep)
        {
            var P = Nd.Pts(skin.P); var N = Nd.VertexNormals(P, skin.T); var tree = new KdTree(P); V3 mean = default; foreach (var p in P) mean += p; mean = mean * (1.0 / P.Length);
            double sign = 0; for (int v = 0; v < P.Length; v++) sign += N[v].Dot(P[v] - mean);
            for (int v = 0; v < m.VC; v++)
            {
                if (m.P[v * 3] == before[v * 3] && m.P[v * 3 + 1] == before[v * 3 + 1] && m.P[v * 3 + 2] == before[v * 3 + 2]) continue;
                var p = new V3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]); var (i, d) = tree.Nearest(p);
                if (d > deep && (p - P[i]).Dot(N[i]) * Math.Sign(sign) < -deep) for (int k = 0; k < 3; k++) m.P[v * 3 + k] = before[v * 3 + k];
            }
        }

        /// <summary>Shirt lying over the top at the shoulders and the back and loose scraps left by the cut go, and small
        /// holes with no cloth of the top in front of them are closed. A piece that is small in the template too (a button)
        /// stays when it is on the middle line and the cloth it sits on stays.</summary>
        static void Tidy(int[] ST, V3[] SP, int[] inv, bool[] keepT, bool[] sleeve, MeshBin top)
        {
            const double Scrap = 0.0030, Hole = 0.0015;
            int tc = keepT.Length; double Area(int t) => Nd.FaceNormalRaw(SP, ST, t).Len / 2;
            var edges = new Dictionary<(int, int), List<int>>();
            for (int t = 0; t < tc; t++)
                for (int s = 0; s < 3; s++)
                {
                    int a = inv[ST[t * 3 + s]], b = inv[ST[t * 3 + (s + 1) % 3]]; var key = a < b ? (a, b) : (b, a);
                    if (!edges.TryGetValue(key, out var l)) edges[key] = l = new(2); l.Add(t);
                }
            List<int> Others(int t, int s) { int a = inv[ST[t * 3 + s]], b = inv[ST[t * 3 + (s + 1) % 3]]; return edges[a < b ? (a, b) : (b, a)]; }
            List<List<int>> Pieces(Func<int, bool> member)
            {
                var seen = new bool[tc]; var all = new List<List<int>>();
                for (int t = 0; t < tc; t++)
                {
                    if (seen[t] || !member(t)) continue;
                    var piece = new List<int>(); var todo = new Stack<int>(); todo.Push(t); seen[t] = true;
                    while (todo.TryPop(out int u)) { piece.Add(u); for (int s = 0; s < 3; s++) foreach (var o in Others(u, s)) if (!seen[o] && member(o)) { seen[o] = true; todo.Push(o); } }
                    all.Add(piece);
                }
                return all;
            }
            var cover = top == null ? null : new RayMesh(top); double axis = SP.Average(p => p.Y);
            double high = SP.Max(p => p.Z) - 0.16;
            bool Over(int t)
            {
                var c = (SP[ST[t * 3]] + SP[ST[t * 3 + 1]] + SP[ST[t * 3 + 2]]) * (1 / 3.0);
                if (cover == null || Math.Abs(c.X) < 0.045) return false;
                var n = new V3(c.X * 0.5, c.Y - axis, 0.1); n = n * (1 / n.Len);
                return !double.IsInfinity(cover.Hit(c, n * -1, 0.03, out bool along)) && !along && double.IsInfinity(cover.Hit(c, n, 0.06));
            }
            Nd.ParallelFor(tc, t => { if (!keepT[t]) return; var c = (SP[ST[t * 3]] + SP[ST[t * 3 + 1]] + SP[ST[t * 3 + 2]]) * (1 / 3.0); if ((c.Z >= high || c.Y > axis + 0.03) && Over(t)) keepT[t] = false; });
            var small = new bool[tc];
            foreach (var p in Pieces(_ => true)) if (p.Sum(Area) < Scrap) foreach (var t in p) small[t] = true;
            foreach (var p in Pieces(t => keepT[t])) if (p.Sum(Area) < Scrap && !p.All(t => small[t])) foreach (var t in p) keepT[t] = false;
            V3 Centre(int t) => (SP[ST[t * 3]] + SP[ST[t * 3 + 1]] + SP[ST[t * 3 + 2]]) * (1 / 3.0);
            var cloth = Enumerable.Range(0, tc).Where(t => !small[t]).ToArray();
            if (cloth.Length > 0)
            {
                var near = new KdTree(cloth.Select(Centre).ToArray());
                foreach (var p in Pieces(t => small[t])) if (Math.Abs(p.Average(t => Centre(t).X)) > 0.03 || p.Count(t => keepT[cloth[near.Nearest(Centre(t)).i]]) < p.Count / 2.0 || p.Any(t => keepT[t] && Over(t))) foreach (var t in p) keepT[t] = false;
            }
            foreach (var p in Pieces(t => !keepT[t]))
            {
                if (p.Sum(Area) >= Hole || p.Any(t => sleeve[t])) continue;
                if (p.Any(t => Enumerable.Range(0, 3).Any(s => Others(t, s).Count < 2))) continue;
                if (cover != null && p.Count(t => { var c = (SP[ST[t * 3]] + SP[ST[t * 3 + 1]] + SP[ST[t * 3 + 2]]) * (1 / 3.0); var n = new V3(c.X, c.Y - axis, 0); return n.Len > 1e-6 && !double.IsInfinity(cover.Hit(c - n * (0.02 / n.Len), n * (1 / n.Len), 0.1)); }) > p.Count / 2) continue;
                foreach (var t in p) keepT[t] = true;
            }
        }

        /// <summary>Tops that keep the shirt's sleeves (vests): the sleeve stays at least `gap` outside the arm skin.
        /// Only vertices that follow the arm (sleeve weight) move, outward along the skin's normal, blended by that weight
        /// so the shoulder stays put.</summary>
        static int LiftSleeves(MeshBin m, double[] swn, int[] inv, MeshBin arms, double gap)
        {
            var AP = Nd.Pts(arms.P); var AT = arms.T;
            var pts = new List<V3>(); var nrm = new List<V3>();
            V3 mean = default; foreach (var p in AP) mean += p; mean = mean * (1.0 / AP.Length);
            double sg = 0; var fns = new V3[AT.Length / 3];
            for (int t = 0; t < fns.Length; t++) { fns[t] = Nd.FaceNormalRaw(AP, AT, t); sg += fns[t].Dot(AP[AT[t * 3]] - mean); }
            double sign = sg < 0 ? -1 : 1;
            var uv = new[] { (1 / 3.0, 1 / 3.0), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2) };
            for (int t = 0; t < fns.Length; t++)
            {
                var n = fns[t] * (sign / (fns[t].Len + 1e-12));
                V3 a = AP[AT[t * 3]], b = AP[AT[t * 3 + 1]], c = AP[AT[t * 3 + 2]];
                foreach (var (u, v) in uv) { pts.Add(a * u + b * v + c * (1 - u - v)); nrm.Add(n); }
            }
            var tree = new KdTree(pts.ToArray()); int moved = 0;
            for (int v = 0; v < m.VC; v++)
            {
                double w = Math.Clamp((swn[inv[v]] - 0.2) / 0.3, 0, 1); if (w <= 0) continue;
                var p = new V3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
                var (i, _) = tree.Nearest(p, 0.08); if (i < 0) continue;
                double off = (p - pts[i]).Dot(nrm[i]);
                if (off >= gap) continue;
                var q = p + nrm[i] * ((gap - off) * w);
                m.P[v * 3] = q.X; m.P[v * 3 + 1] = q.Y; m.P[v * 3 + 2] = q.Z; moved++;
            }
            return moved;
        }

        /// <summary>Button-ups: the shirt stays at least `gap` outside the neck and collar skin the button-up torsos
        /// add. Each shirt vertex near the skin moves out along the skin's normal, but never closer than `clear` to the top's
        /// cloth in front of it (the shirt must not come through the top); the lift fades over two rings of neighbours so the shirt has no step. Seam copies move together.</summary>
        static (int moved, double max, int need, int capped) LiftOffSkin(MeshBin m, int[] inv, int NW, MeshBin skin, KdTree top, double gap, double clear)
        {
            var P = Nd.Pts(skin.P); var T = skin.T; int tc = skin.TC; if (tc == 0) return (0, 0, 0, 0);
            // outward = away from the neck axis (the patch is neck and upper chest only)
            double zt = P.Max(p => p.Z); double ax = 0, ay = 0; int an = 0;
            foreach (var p in P) if (p.Z > zt - 0.05) { ax += p.X; ay += p.Y; an++; }
            ax /= an; ay /= an;
            var pts = new List<V3>(); var nrm = new List<V3>();
            var uv = new[] { (1 / 3.0, 1 / 3.0), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2) };
            for (int t = 0; t < tc; t++)
            {
                V3 a = P[T[t * 3]], b = P[T[t * 3 + 1]], c = P[T[t * 3 + 2]];
                var n = Nd.FaceNormalRaw(P, T, t); n = n * (1.0 / (n.Len + 1e-12)); var ce = (a + b + c) * (1 / 3.0);
                if (n.X * (ce.X - ax) + n.Y * (ce.Y - ay) < 0) n = -n;
                foreach (var (u, v) in uv) { pts.Add(a * u + b * v + c * (1 - u - v)); nrm.Add(n); }
            }
            var tree = new KdTree(pts.ToArray());
            var SP = Nd.Pts(m.P);
            // one representative per welded vertex (the cut keeps all vertices; only those on kept triangles count)
            var rep = Enumerable.Repeat(-1, NW).ToArray();
            for (int i = 0; i < m.T.Length; i++) { int v = m.T[i]; if (rep[inv[v]] < 0) rep[inv[v]] = v; }
            var lift = new double[NW]; var dir = new V3[NW]; var has = new bool[NW]; int nNeed = 0, nCapped = 0;
            Nd.ParallelFor(NW, w =>
            {
                int v = rep[w]; if (v < 0) return;
                var (i, _) = tree.Nearest(SP[v], 0.03); if (i < 0) return;
                dir[w] = nrm[i]; has[w] = true;
                var (j, _) = tree.Nearest(SP[v], 0.015); if (j < 0) return;
                double off = (SP[v] - pts[j]).Dot(nrm[j]); if (off >= gap) return;
                double need = gap - off, l = 0;
                // stop below the top's cloth: walk out in 0.5 mm steps while no cloth is within `clear` ahead
                for (double s = 0.0005; s <= need + 1e-9; s += 0.0005)
                {
                    if (top != null && top.Nearest(SP[v] + nrm[j] * (s + clear), clear).i >= 0) break;
                    l = s;
                }
                lift[w] = l;
                System.Threading.Interlocked.Increment(ref nNeed); if (l < need - 0.001) System.Threading.Interlocked.Increment(ref nCapped);
            });
            // fade into the neighbours (no step at the edge of the lifted area)
            var nb = new List<int>[NW]; for (int i = 0; i < NW; i++) nb[i] = new();
            for (int t = 0; t < m.T.Length / 3; t++)
                for (int k = 0; k < 3; k++) { int a = inv[m.T[t * 3 + k]], b = inv[m.T[t * 3 + (k + 1) % 3]]; nb[a].Add(b); nb[b].Add(a); }
            for (int r = 0; r < 2; r++)
            {
                var nl = (double[])lift.Clone();
                for (int w = 0; w < NW; w++) if (has[w]) foreach (int u in nb[w]) nl[w] = Math.Max(nl[w], 0.5 * lift[u]);
                lift = nl;
            }
            int moved = 0; double max = 0;
            for (int v = 0; v < m.VC; v++)
            {
                int w = inv[v]; if (!has[w] || lift[w] <= 0) continue;
                var q = new V3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]) + dir[w] * lift[w];
                m.P[v * 3] = q.X; m.P[v * 3 + 1] = q.Y; m.P[v * 3 + 2] = q.Z;
                if (rep[w] == v) { moved++; max = Math.Max(max, lift[w]); }
            }
            return (moved, max, nNeed, nCapped);
        }

        /// <summary>The template's open neck stays open: shirt lying where the template shows the chest skin goes. Only inside
        /// the V, from its lowest open point on the middle line up.</summary>
        static int OpenV(MeshBin template, MeshBin skin, MeshBin head, V3[] SP, int[] ST, bool[] keepT)
        {
            var cover = new RayMesh(template); var chest = new RayMesh(skin); var neck = new RayMesh(head); var KP = Nd.Pts(skin.P); double top = skin.T.Max(i => KP[i].Z), back = skin.T.Average(i => KP[i].Y);
            var views = new[] { new V3(0, -1, 0), new V3(0, -Math.Cos(0.35), Math.Sin(0.35)) };
            bool Bare(V3 s) => views.All(d => double.IsInfinity(cover.Hit(s, d, 0.4)));
            V3? Skin(V3 from) { double h = Math.Min(chest.Hit(from, new V3(0, 1, 0), 0.3), neck.Hit(from, new V3(0, 1, 0), 0.3)); return double.IsInfinity(h) ? null : from + new V3(0, h, 0); }
            double low = double.PositiveInfinity; bool started = false;
            for (double z = top - 0.02; z > top - 0.3; z -= 0.002)
            {
                if (Skin(new V3(0, back - 0.25, z)) is not { } s) continue;
                if (Bare(s)) { started = true; low = z; } else if (started) break;
            }
            if (double.IsInfinity(low)) return 0;
            int n = 0;
            Nd.ParallelFor(keepT.Length, t =>
            {
                if (!keepT[t]) return;
                V3 a = SP[ST[t * 3]], b = SP[ST[t * 3 + 1]], d = SP[ST[t * 3 + 2]], c = (a + b + d) * (1 / 3.0);
                if (Math.Abs(c.X) > 0.06 || c.Z < low || c.Z > top + 0.03 || c.Y > back) return;
                bool InV(V3 p) => p.Z >= low && Skin(p - new V3(0, 0.03, 0)) is { } s && s.Z >= low && s.Y - p.Y <= 0.06 && Bare(s);
                if (!InV(c) && new[] { a, b, d }.Count(p => InV(c + (p - c) * 0.7)) < 2) return;
                keepT[t] = false; System.Threading.Interlocked.Increment(ref n);
            });
            return n;
        }

        /// <summary>First pass: the fitting moves the shirt in folds where a top is tight. The move
        /// from the template (the fitted position minus the template's) is smoothed over the welded mesh (many rounds of
        /// averaging) below z0, fading to the fitted shape at z1; the template's own shape is kept. Later passes keep
        /// the shirt under the top and over the trousers. Returns a copy; the input is not changed.</summary>
        static (MeshBin shirt, int moved, double max) Uncrumple(MeshBin template, MeshBin shirt, double z0, double z1, int iters)
        {
            var TP = Nd.Pts(template.P); var wl = new Welded(TP, template.T); var inv = wl.Inv; int NW = wl.NW;
            // per welded vertex: the move, and how much it is smoothed (1 below z0, 0 above z1)
            var d = new V3[NW]; var cnt = new int[NW]; var wz = new double[NW]; var wc = new double[NW];
            // the front of the collar too: within `collar` below the top of the template and 14 cm of the middle, in front of the neck
            double zt = TP.Max(p => p.Z), cy = 0; int cn = 0;
            foreach (var p in TP) if (p.Z > zt - 0.03) { cy += p.Y; cn++; }
            cy /= Math.Max(1, cn);
            double collar = Nd.Env("CUT_UNCRUMPLE_COLLAR", 0);   // off: the necks are right as fitted; only the chest skin behind the V was missing
            for (int v = 0; v < shirt.VC; v++)
            {
                int w = inv[v];
                d[w] += new V3(shirt.P[v * 3] - TP[v].X, shirt.P[v * 3 + 1] - TP[v].Y, shirt.P[v * 3 + 2] - TP[v].Z); cnt[w]++;
                double low = Nd.Smooth(Nd.Clip((z1 - TP[v].Z) / (z1 - z0), 0, 1));
                double col = collar <= 0 || TP[v].Y > cy + 0.01 ? 0 : Nd.Smooth(Nd.Clip((TP[v].Z - (zt - collar)) / 0.03, 0, 1)) * Nd.Smooth(Nd.Clip((0.14 - Math.Abs(TP[v].X)) / 0.03, 0, 1));
                wz[w] = low; wc[w] = Math.Max(wc[w], col);
            }
            for (int w = 0; w < NW; w++) d[w] = d[w] * (1.0 / Math.Max(1, cnt[w]));
            var nb = new HashSet<int>[NW]; for (int i = 0; i < NW; i++) nb[i] = new();
            for (int t = 0; t < template.TC; t++)
                for (int k = 0; k < 3; k++) { int a = inv[template.T[t * 3 + k]], b = inv[template.T[t * 3 + (k + 1) % 3]]; if (a != b) { nb[a].Add(b); nb[b].Add(a); } }
            var s = (V3[])d.Clone();
            void Step(double f)
            {
                var n = new V3[NW];
                for (int w = 0; w < NW; w++)
                {
                    if (nb[w].Count == 0 || wz[w] <= 0) { n[w] = s[w]; continue; }
                    V3 m = default; foreach (int u in nb[w]) m += s[u]; m = m * (1.0 / nb[w].Count);
                    n[w] = s[w] + (m - s[w]) * (f * wz[w]);
                }
                s = n;
            }
            // plain averaging, many rounds: the move below z0 becomes the smooth blend of the fitted move above it (the
            // shirt keeps the template's own shape there; Taubin rounds left the folds of a tight waistband in)
            for (int i = 0; i < iters; i++) Step(0.5);
            // the front of the collar and the V move as one piece: the mean fitted move there, so the template's own collar
            // and open V keep their shape (smoothing still left the collar points folded into the V)
            V3 cm = default; double cwn = 0;
            for (int w = 0; w < NW; w++) if (wc[w] > 0) { cm += d[w] * wc[w]; cwn += wc[w]; }
            if (cwn > 0) { cm = cm * (1.0 / cwn); for (int w = 0; w < NW; w++) if (wc[w] > 0) s[w] = s[w] * (1 - wc[w]) + cm * wc[w]; }
            var o = shirt.Copy(); int moved = 0; double max = 0; var seen = new bool[NW];
            for (int v = 0; v < o.VC; v++)
            {
                int w = inv[v]; var q = TP[v] + s[w];
                o.P[v * 3] = q.X; o.P[v * 3 + 1] = q.Y; o.P[v * 3 + 2] = q.Z;
                if (!seen[w]) { seen[w] = true; double l = (s[w] - d[w]).Len; if (l > 0.001) { moved++; max = Math.Max(max, l); } }
            }
            return (o, moved, max);
        }

        /// <summary>Last pass: shirt that the top's cloth covers stays under it. Kept triangles next to an opening (the strip
        /// of shirt between a jacket's front flaps) and the moves above (over the trousers, the layer's belly lift) can leave
        /// shirt surface in front of the cloth around it. Only below `zmax` (the belly and the hem; the collar has its own pass). Each kept
        /// vertex looks straight in towards the body's vertical axis: where it meets the top's cloth within `reach`, the
        /// shirt is in front of that cloth and moves in to `clear` past the cloth's inner side; where the cloth is just
        /// outside it (closer than `clear`), it moves in to `clear`. Where it meets no cloth (the shirt shows in an
        /// opening) nothing moves. The direction is horizontal and the same for every copy of a vertex (per-vertex normals
        /// flip where the shirt's inside and outside faces share a place, and a move along them makes
        /// spikes). The pull fades over two rings of neighbours.</summary>
        static (int moved, double max) PullUnderTop(MeshBin m, int[] inv, int NW, KdTree top, double clear, double reach, double zmax, double side, MeshBin lowr = null, double trouserGap = 0.01, double[] sleeve = null)
        {
            if (top == null || m.T.Length == 0) return (0, 0);
            var SP = Nd.Pts(m.P); int tc = m.T.Length / 3;
            var rep = Enumerable.Repeat(-1, NW).ToArray();
            for (int i = 0; i < m.T.Length; i++) { int v = m.T[i]; if (rep[inv[v]] < 0) rep[inv[v]] = v; }
            // the body's axis: the middle of the whole shirt below zmax (all its vertices, the cut ones too: the kept part
            // alone is mostly the front where a top is closed, which put the "axis" at the front and the pull sideways)
            double ax = 0, ay = 0; int an = 0;
            for (int v = 0; v < m.VC; v++) if (SP[v].Z < zmax) { ax += SP[v].X; ay += SP[v].Y; an++; }
            if (an == 0) return (0, 0);
            ax /= an; ay /= an;
            bool Hit(V3 q) => top.Nearest(q, 0.003).i >= 0;
            var outer = lowr != null ? TrouserOuter(lowr, ax, ay) : null;
            // per vertex the largest distance from the axis it may have (infinite where no cloth is near), then the shirt is
            // clamped to a smoothed version of that limit: where it is clamped it takes the cloth's own smooth shape. (A pull
            // worked out per vertex jumped between neighbours, one meeting the cloth and the next not, and left the shirt in
            // a jacket's slit in shards.)
            var lim = new double[NW]; var dir = new V3[NW]; var rad = new double[NW]; var floor = new double[NW]; var br = new int[NW];
            for (int w = 0; w < NW; w++) { lim[w] = double.PositiveInfinity; floor[w] = double.NegativeInfinity; }
            Nd.ParallelFor(NW, w =>
            {
                int v = rep[w]; if (v < 0) return; var p = SP[v];
                double dx = p.X - ax, dy = p.Y - ay, r = Math.Sqrt(dx * dx + dy * dy); if (r < 0.05) return;
                var d = new V3(dx / r, dy / r, 0); dir[w] = d; rad[w] = r;
                if (p.Z >= zmax) return;
                // cloth inside the vertex (the shirt is in front of it): `clear` inside the cloth's inner side
                // the outermost cloth within `side` at about the same height (see the opening case below)
                double Outermost()
                {
                    var (js, _) = top.KNearest(p, 160, side); double m = double.NegativeInfinity;
                    for (int k = 0; k < js.Length; k++)
                    {
                        var q = top.Points[js[k]]; if (Math.Abs(q.Z - p.Z) > 0.02) continue;
                        m = Math.Max(m, (q.X - ax) * d.X + (q.Y - ay) * d.Y);
                    }
                    return m;
                }
                double s1 = -1;
                for (double s = 0; s <= reach + 1e-9; s += 0.002) if (Hit(p - d * s)) { s1 = s; break; }
                if (s1 >= 0)
                {
                    double s2 = s1, gap = 0;
                    for (double s = s1 + 0.002; s <= reach + 0.02 && gap < 0.004; s += 0.002) { if (Hit(p - d * s)) { s2 = s; gap = 0; } else gap += 0.002; }
                    // cloth in front of the shirt too: it is already hidden between two layers of the top (a front flap
                    // over its facing), so it needs no pull
                    bool covered = false;
                    for (double s = 0.002; s <= 0.15 && !covered; s += 0.003) covered = Hit(p + d * s);
                    if (covered) { br[w] = 1; return; }
                    lim[w] = r - s2 - clear;
                    // cloth behind the shirt that lies well inside the top's outer surface beside it is an inner facing or
                    // lining seen through an opening, not cloth the shirt shows in front of: the shirt only has to stay
                    // under that outer surface
                    double rq0 = Outermost();
                    if (double.IsFinite(rq0) && r - s2 < rq0 - 0.015) { lim[w] = Math.Max(lim[w], rq0 - clear); br[w] = 2; return; }
                    br[w] = 3; return;
                }
                // not covered: never inside the trousers (the smoothing below must not pull it there either)
                if (outer != null) { double tr0 = outer(p); if (double.IsFinite(tr0)) floor[w] = Math.Min(r, tr0 + trouserGap); }
                // cloth just outside it: `clear` under it
                for (double s = 0.002; s < clear - 1e-9; s += 0.0005) if (Hit(p + d * s)) { lim[w] = r + s - clear; br[w] = 4; return; }
                // in an opening (no cloth in front or behind): not in front of the cloth beside it. The
                // outermost cloth within `side` at about the same height sets the limit (the nearest point alone is often on
                // a facing turned in at the opening's edge); in a wide opening there is none that close.
                var (js, _) = top.KNearest(p, 160, side); double rq = double.NegativeInfinity;
                for (int k = 0; k < js.Length; k++)
                {
                    var q = top.Points[js[k]]; if (Math.Abs(q.Z - p.Z) > 0.02) continue;
                    rq = Math.Max(rq, (q.X - ax) * d.X + (q.Y - ay) * d.Y);
                }
                if (double.IsFinite(rq))
                {
                    // in an opening the shirt stays over the trousers
                    double tr = outer != null ? outer(p) : double.NegativeInfinity;
                    lim[w] = Math.Max(rq - clear, double.IsFinite(tr) ? tr + trouserGap : double.NegativeInfinity); br[w] = 5;
                }
                else br[w] = 6;
            });
            // smooth the limit, only ever lowering it: each vertex takes the mean of its neighbours' limits when that is lower
            var nb = Neighbours(m, inv, NW); var ls = (double[])lim.Clone();
            for (int it = 0; it < Nd.EnvI("CUT_LIMIT_SMOOTH", 10); it++)
            {
                var n = (double[])ls.Clone();
                for (int w = 0; w < NW; w++)
                {
                    if (dir[w].Len == 0) continue; double sum = 0; int c = 0;
                    foreach (int u in nb[w]) if (double.IsFinite(ls[u])) { sum += ls[u]; c++; }
                    if (c > 0) n[w] = Math.Min(lim[w], sum / c);
                }
                ls = n;
            }
            for (int w = 0; w < NW; w++) if (ls[w] < floor[w]) ls[w] = floor[w];
            var pull = new double[NW];
            for (int w = 0; w < NW; w++) if (dir[w].Len > 0 && double.IsFinite(ls[w]) && rad[w] > ls[w]) pull[w] = rad[w] - ls[w];
            // shirt with no limit of its own (above zmax, hidden between layers, or in a wide opening) only follows its
            // neighbours a little: the smoothing carried 4-9 cm pulls into the chest and the opening (battle:13)
            double follow = Nd.Env("CUT_UNDER_FOLLOW", 0.015);
            for (int w = 0; w < NW; w++) if (!double.IsFinite(lim[w]) && pull[w] > follow) pull[w] = follow;
            if (sleeve != null) for (int w = 0; w < NW; w++) pull[w] *= 1 - Math.Clamp((sleeve[w] - 0.2) / 0.4, 0, 1);
            int moved = 0; double max = 0;
            for (int v = 0; v < m.VC; v++)
            {
                int w = inv[v]; if (rep[w] < 0 || pull[w] <= 0 || dir[w].Len == 0) continue;
                m.P[v * 3] -= dir[w].X * pull[w]; m.P[v * 3 + 1] -= dir[w].Y * pull[w];
                if (rep[w] == v) { moved++; max = Math.Max(max, pull[w]); }
            }
            return (moved, max);
        }

        /// <summary>A move per welded vertex made smooth: every vertex keeps at least its own move, and a neighbour moves at
        /// least `decay` times the mean of its neighbours' moves, repeated `iters` times. A move computed vertex by vertex
        /// differs a lot between neighbours (one meets the cloth, the next does not); moved like that, the shirt came out in
        /// teeth and spikes. This spreads each move out over many rings instead.</summary>
        static double[] SpreadUp(double[] need, List<int>[] nb, int iters, double decay)
        {
            var v = (double[])need.Clone();
            for (int it = 0; it < iters; it++)
            {
                var n = new double[v.Length];
                for (int w = 0; w < v.Length; w++)
                {
                    double m = 0; foreach (int u in nb[w]) m += v[u];
                    n[w] = nb[w].Count > 0 ? Math.Max(need[w], decay * m / nb[w].Count) : need[w];
                }
                v = n;
            }
            return v;
        }

        static List<int>[] Neighbours(MeshBin m, int[] inv, int NW)
        {
            var nb = new HashSet<int>[NW]; for (int i = 0; i < NW; i++) nb[i] = new();
            for (int t = 0; t < m.T.Length / 3; t++)
                for (int k = 0; k < 3; k++) { int a = inv[m.T[t * 3 + k]], b = inv[m.T[t * 3 + (k + 1) % 3]]; if (a != b) { nb[a].Add(b); nb[b].Add(a); } }
            return nb.Select(x => x.ToList()).ToArray();
        }

        /// <summary>The shirt hanging below the top's hem goes over the trousers (at least `gap` outside them, sideways from
        /// the body's axis): where it dipped inside them, at the seat, the trousers showed under the jacket instead of the
        /// shirt's tail; a move that faded out at the hem left trousers showing through the shirt in patches. Full move from `above` - 2 cm over the hem down. That reaches up through a top's openings too; under the
        /// top the last pass pulls the shirt back under the cloth. Seam copies move together.</summary>
        static int OverTrousers(MeshBin m, int[] inv, int NW, MeshBin lowr, Func<V3, double> hemAt, double above, double gap)
        {
            var (LP, _) = Nd.Dense(Nd.Pts(lowr.P), lowr.T, 0.004);
            var up = LP.Where(p => p.Z > -0.15).ToArray(); if (up.Length == 0) return 0;
            double ax = up.Average(p => p.X), ay = up.Average(p => p.Y);
            var tree = new KdTree(LP); var SP = Nd.Pts(m.P);
            var rep = Enumerable.Repeat(-1, NW).ToArray();
            for (int i = 0; i < m.T.Length; i++) { int v = m.T[i]; if (rep[inv[v]] < 0) rep[inv[v]] = v; }
            var need = new double[NW]; var dir = new V3[NW]; int n = 0;
            for (int w = 0; w < NW; w++)
            {
                int v = rep[w]; if (v < 0) continue; var p = SP[v];
                double dx = p.X - ax, dy = p.Y - ay, r = Math.Sqrt(dx * dx + dy * dy); if (r < 1e-6) continue;
                dir[w] = new V3(dx / r, dy / r, 0);
                double hz = hemAt(p); if (!double.IsFinite(hz)) continue;
                double wt = Nd.Smooth(Nd.Clip((hz + above - p.Z) / 0.02, 0, 1)); if (wt <= 0) continue;
                // only shirt that is inside the trousers moves, just past their cloth: look outward from the vertex for the
                // trousers (the widest point of the trousers per direction moved far too much: the hem flared and its layers
                // crossed, the shirt's inside showed; renders of hipster:2)
                var dd = new V3(dx / r, dy / r, 0); double last = -1, gapRun = 0;
                for (double t2 = 0; t2 <= 0.05 && gapRun < 0.006; t2 += 0.002)
                {
                    if (tree.Nearest(p + dd * t2, 0.003).i >= 0) { last = t2; gapRun = 0; } else if (last >= 0) gapRun += 0.002;
                }
                if (last < 0) continue;
                double nd = last + gap; if (nd <= 0) continue;
                need[w] = nd * wt; n++;
            }
            // the largest need within 3 rings first: the hem's outer layer and its folded-under inner layer then move the same
            // amount (moved apart by their own needs they crossed and the shirt's inside showed; renders of hipster:2)
            var nbs = Neighbours(m, inv, NW);
            for (int it = 0; it < Nd.EnvI("CUT_TROUSERS_DILATE", 0); it++) { var nn = (double[])need.Clone(); for (int w = 0; w < NW; w++) foreach (int u in nbs[w]) nn[w] = Math.Max(nn[w], need[u]); need = nn; }   // off: it showed more of the shirt's inside (renders)
            var mv = SpreadUp(need, nbs, Nd.EnvI("CUT_SPREAD_ITER", 12), Nd.Env("CUT_SPREAD_DECAY", 0.75));
            for (int v = 0; v < m.VC; v++) { int w = inv[v]; if (rep[w] < 0 || mv[w] <= 0) continue; m.P[v * 3] += dir[w].X * mv[w]; m.P[v * 3 + 1] += dir[w].Y * mv[w]; }
            return n;
        }

        /// <summary>The trousers' outer surface around the axis (ax, ay): the largest distance from it per 2.5 degrees around
        /// and 1 cm of height, looked up over the neighbouring cells; -infinity where there are no trousers.</summary>
        static Func<V3, double> TrouserOuter(MeshBin lowr, double ax, double ay)
        {
            var (LP, _) = Nd.Dense(Nd.Pts(lowr.P), lowr.T, 0.004);
            const int AB = 144; var env = new Dictionary<(int, int), double>();
            int ABin(double x, double y) => (int)((Math.Atan2(y - ay, x - ax) + Math.PI) / (2 * Math.PI) * AB) % AB;
            foreach (var q in LP)
            {
                var k = (ABin(q.X, q.Y), (int)Math.Floor(q.Z / 0.01)); double r = Math.Sqrt((q.X - ax) * (q.X - ax) + (q.Y - ay) * (q.Y - ay));
                if (!env.TryGetValue(k, out var o) || r > o) env[k] = r;
            }
            return p =>
            {
                int a0 = ABin(p.X, p.Y), z0 = (int)Math.Floor(p.Z / 0.01); double best = double.NegativeInfinity;
                for (int da = -1; da <= 1; da++) for (int dz = -1; dz <= 1; dz++)
                    if (env.TryGetValue((((a0 + da) % AB + AB) % AB, z0 + dz), out var o)) best = Math.Max(best, o);
                return best;
            };
        }

        /// <summary>Straightens the cut edges: dropping whole triangles leaves a sawtooth edge the size of the triangles.
        /// Vertices on a cut edge (an edge with a triangle on both sides before the cut and on one side after it) slide along
        /// the edge line: Taubin smoothing of the edge as a curve, so it does not shrink. The shirt's own borders (neck, hem, sleeve ends) stay where they are; so do
        /// vertices where a cut edge meets them or branches. No vertex is added (the export's vertex map stays valid).</summary>
        static int SmoothCutEdges(MeshBin m, int[] inv, int NW, int[] fullT, bool[] keepT, int rounds, bool[] whole)
        {
            if (rounds <= 0) return 0;
            int tc = keepT.Length;
            var full = new Dictionary<(int, int), int>(); var kept = new Dictionary<(int, int), int>();
            for (int t = 0; t < tc; t++)
                foreach (var (pa, pb) in new[] { (0, 1), (1, 2), (2, 0) })
                {
                    int a = inv[fullT[t * 3 + pa]], b = inv[fullT[t * 3 + pb]]; var k = a < b ? (a, b) : (b, a);
                    full[k] = full.GetValueOrDefault(k) + 1; if (keepT[t]) kept[k] = kept.GetValueOrDefault(k) + 1;
                }
            var nb = new Dictionary<int, List<int>>(); var border = new HashSet<int>();
            foreach (var (k, c) in kept)
            {
                if (c != 1) continue;
                if (full[k] >= 2) { if (!nb.ContainsKey(k.Item1)) nb[k.Item1] = new(); if (!nb.ContainsKey(k.Item2)) nb[k.Item2] = new(); nb[k.Item1].Add(k.Item2); nb[k.Item2].Add(k.Item1); }
                else { border.Add(k.Item1); border.Add(k.Item2); }   // the shirt's own border
            }
            for (int t = 0; whole != null && t < tc; t++) if (whole[t]) for (int k = 0; k < 3; k++) border.Add(inv[fullT[t * 3 + k]]);
            var free = nb.Where(kv => kv.Value.Count == 2 && !border.Contains(kv.Key)).Select(kv => kv.Key).ToList();
            if (free.Count == 0) return 0;
            // welded position per vertex group
            var pos = new V3[NW]; var cnt = new int[NW];
            for (int v = 0; v < m.VC; v++) { pos[inv[v]] += new V3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]); cnt[inv[v]]++; }
            for (int w = 0; w < NW; w++) if (cnt[w] > 0) pos[w] = pos[w] * (1.0 / cnt[w]);
            var start = (V3[])pos.Clone();
            for (int it = 0; it < rounds * 2; it++)
            {
                double lam = it % 2 == 0 ? 0.6 : -0.62;
                var next = (V3[])pos.Clone();
                foreach (var w in free) { var l = nb[w]; var mid = (pos[l[0]] + pos[l[1]]) * 0.5; next[w] = pos[w] + (mid - pos[w]) * lam; }
                pos = next;
            }
            foreach (var w in free)
            {
                // never further than 2 cm from where it was (a long thin strip could otherwise slide away)
                var dlt = pos[w] - start[w]; if (dlt.Len > 0.02) pos[w] = start[w] + dlt * (0.02 / dlt.Len);
            }
            var freeSet = free.ToHashSet();
            for (int v = 0; v < m.VC; v++) if (freeSet.Contains(inv[v])) { var p = pos[inv[v]]; m.P[v * 3] = p.X; m.P[v * 3 + 1] = p.Y; m.P[v * 3 + 2] = p.Z; }
            return free.Count;
        }

        public static int[] LoadSeen(string f) { var b = File.ReadAllBytes(f); var r = new int[b.Length / 4]; Buffer.BlockCopy(b, 0, r, 0, b.Length); return r; }
    }
}
