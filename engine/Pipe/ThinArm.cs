namespace ArmFit.Pipe
{
    /// <summary>A thinner arm for tops with slim sleeves. Rockstar's full arm pokes through a slim sleeve, and cutting the poking skin away left the upper arm missing
    /// under the sleeve. Here nothing is cut: each arm is made thinner around its own centre line, slice by slice along
    /// the arm, just enough to sit a margin inside the sleeve, and the thinning fades out smoothly below the sleeve's hem
    /// so the arm shows no step. Round stays round (one scale per slice), so the arm still looks like an arm.
    /// Bind pose; the vertex order and skin weights are kept, so the result exports over arm 15 like the other torsos.</summary>
    public static class ThinArm
    {
        /// <summary>Changes whenever thin arms come out different, so fitted ones are made again.</summary>
        public const string Version = "6";
        // skeleton bone indices (male and female freemode share them): upper arm, arm roll, elbow; forearm, forearm roll
        static readonly int[][] Upper = { new[] { 40, 66, 67 }, new[] { 69, 95, 96 } };
        static readonly int[][] Fore = { new[] { 41, 65 }, new[] { 70, 94 } };
        const double Bin = 0.01;

        /// <param name="arm">the arm mesh to thin (arm 15's vertices with the torso's triangles)</param>
        /// <param name="top">the top, bind pose</param>
        /// <param name="margin">gap kept between the skin and the inside of the sleeve (m)</param>
        /// <param name="minScale">the most an arm slice is thinned (0.6 = to 60 % of its radius)</param>
        /// <param name="free">per vertex, the share of its move it may make (FitArm.Free: none for skin seen through an
        /// opening of the top); null = all</param>
        public static MeshBin Make(MeshBin arm, MeshBin top, out string info, double margin = 0.006, double minScale = 0.6, int smooth = 3, double[] free = null)
        {
            var P = Nd.Pts(arm.P); var TP = Nd.Pts(top.P); var outP = (V3[])P.Clone();
            // top triangles with their bounding boxes, for the ray tests
            int TC = top.TC; var lo = new V3[TC]; var hi = new V3[TC];
            for (int t = 0; t < TC; t++)
            {
                V3 a = TP[top.T[t * 3]], b = TP[top.T[t * 3 + 1]], c = TP[top.T[t * 3 + 2]];
                lo[t] = new V3(Math.Min(a.X, Math.Min(b.X, c.X)), Math.Min(a.Y, Math.Min(b.Y, c.Y)), Math.Min(a.Z, Math.Min(b.Z, c.Z)));
                hi[t] = new V3(Math.Max(a.X, Math.Max(b.X, c.X)), Math.Max(a.Y, Math.Max(b.Y, c.Y)), Math.Max(a.Z, Math.Max(b.Z, c.Z)));
            }
            double Hit(V3 o, V3 d, double max)
            {
                V3 e = o + d * max; var blo = new V3(Math.Min(o.X, e.X), Math.Min(o.Y, e.Y), Math.Min(o.Z, e.Z)); var bhi = new V3(Math.Max(o.X, e.X), Math.Max(o.Y, e.Y), Math.Max(o.Z, e.Z));
                double best = double.PositiveInfinity;
                for (int t = 0; t < TC; t++)
                {
                    if (hi[t].X < blo.X || lo[t].X > bhi.X || hi[t].Y < blo.Y || lo[t].Y > bhi.Y || hi[t].Z < blo.Z || lo[t].Z > bhi.Z) continue;
                    V3 a = TP[top.T[t * 3]], e1 = TP[top.T[t * 3 + 1]] - a, e2 = TP[top.T[t * 3 + 2]] - a, pp = d.Cross(e2); double det = e1.Dot(pp);
                    if (Math.Abs(det) <= 1e-12) continue; double inv = 1 / det; var t0 = o - a; double u = t0.Dot(pp) * inv; if (u < 0 || u > 1) continue;
                    var q = t0.Cross(e1); double v = q.Dot(d) * inv; if (v < 0 || u + v > 1) continue;
                    // only cloth facing outwards along the ray is the sleeve: a rolled cuff's inner fold faces the arm and
                    // lies inside it
                    if (e1.Cross(e2).Dot(d) <= 0) continue;
                    double tt = e2.Dot(q) * inv; if (tt > 1e-4 && tt < best) best = tt;
                }
                return best;
            }
            double W(int v, int[] bones) { double s = 0; for (int k = 0; k < 4; k++) if (Array.IndexOf(bones, (int)arm.I[v * 4 + k]) >= 0) s += arm.W[v * 4 + k] / 255.0; return s; }
            var used = new bool[arm.VC]; foreach (var v in arm.T) used[v] = true;
            var parts = new List<string>(); int moved = 0; double maxMove = 0;
            // vertices sharing a position (texture seams) move as one; neighbours over the triangles, with edge lengths
            var grp = new int[arm.VC]; var byPos = new Dictionary<(long, long, long), int>();
            for (int v = 0; v < arm.VC; v++) { var k = ((long)Math.Round(P[v].X * 5000), (long)Math.Round(P[v].Y * 5000), (long)Math.Round(P[v].Z * 5000)); if (!byPos.TryGetValue(k, out var gi)) byPos[k] = gi = byPos.Count; grp[v] = gi; }
            int G = byPos.Count; var gp = new V3[G]; for (int v = 0; v < arm.VC; v++) gp[grp[v]] = P[v];
            var nbrSet = Enumerable.Range(0, G).Select(_ => new HashSet<int>()).ToArray();
            for (int t = 0; t < arm.TC; t++) for (int k = 0; k < 3; k++) { int a = grp[arm.T[t * 3 + k]], b = grp[arm.T[t * 3 + (k + 1) % 3]]; if (a != b) { nbrSet[a].Add(b); nbrSet[b].Add(a); } }
            var nbr = Enumerable.Range(0, G).Select(g => nbrSet[g].Select(n => (n, (gp[n] - gp[g]).Len)).ToArray()).ToArray();
            for (int side = 0; side < 2; side++)
            {
                var bones = Upper[side].Concat(Fore[side]).ToArray();
                var aw = new double[arm.VC]; for (int v = 0; v < arm.VC; v++) aw[v] = used[v] ? W(v, bones) : 0;
                var core = Enumerable.Range(0, arm.VC).Where(v => aw[v] > 0.95).ToArray();
                if (core.Length < 50) { parts.Add($"side {side}: no arm"); continue; }
                // the arm's direction: the main axis of its points (the arm is nearly straight in the bind pose)
                V3 c = default; foreach (var v in core) c += P[v]; c = c * (1.0 / core.Length);
                var d = MainAxis(core.Select(v => P[v] - c).ToArray());
                if (d.Dot(new V3(0, 0, -1)) < 0) d = -d;   // from the shoulder down to the hand
                double tMin = core.Min(v => (P[v] - c).Dot(d)) - 0.05, tMax = core.Max(v => (P[v] - c).Dot(d)) + 0.01;
                int NBn = (int)Math.Ceiling((tMax - tMin) / Bin) + 1;
                int B(V3 p) => Math.Clamp((int)(((p - c).Dot(d) - tMin) / Bin), 0, NBn - 1);
                // centre line: the mean of the core points per slice, smoothed, gaps filled from the neighbours
                var sum = new V3[NBn]; var cnt = new int[NBn];
                foreach (var v in core) { int b = B(P[v]); sum[b] += P[v]; cnt[b]++; }
                var cen = new V3?[NBn]; for (int b = 0; b < NBn; b++) if (cnt[b] > 3) cen[b] = sum[b] * (1.0 / cnt[b]);
                var cl = new V3[NBn];
                for (int b = 0; b < NBn; b++)
                {
                    V3 s = default; int n = 0;
                    for (int j = b - 2; j <= b + 2; j++) if (j >= 0 && j < NBn && cen[j] is V3 q) { s += q - d * ((q - c).Dot(d)); n++; }
                    if (n == 0) { int j = Enumerable.Range(0, NBn).Where(x => cen[x] != null).OrderBy(x => Math.Abs(x - b)).First(); var q = cen[j].Value; s = q - d * ((q - c).Dot(d)); n = 1; }
                    cl[b] = s * (1.0 / n) + d * (tMin + (b + 0.5) * Bin);   // point on the centre line at the slice's middle
                }
                V3 Axis(V3 p)
                {
                    double f = ((p - c).Dot(d) - tMin) / Bin - 0.5; int b0 = Math.Clamp((int)Math.Floor(f), 0, NBn - 1), b1 = Math.Min(b0 + 1, NBn - 1); double w = Math.Clamp(f - b0, 0, 1);
                    var q = cl[b0] * (1 - w) + cl[b1] * w; return q + d * ((p - q).Dot(d));   // the centre-line point level with p
                }
                // per slice: the scale that keeps every arm point of the slice a margin inside the cloth around it
                var need = Enumerable.Repeat(1.0, NBn).ToArray(); var cand = Enumerable.Range(0, arm.VC).Where(v => aw[v] > 0.3).ToArray();
                var q2 = new double[arm.VC]; Array.Fill(q2, 1.0); var hitV = new bool[arm.VC];
                Nd.ParallelFor(cand.Length, i =>
                {
                    int v = cand[i]; var a = Axis(P[v]); var r = P[v] - a; double rl = r.Len; if (rl < 0.01) return;
                    var u = r * (1 / rl); double h = Hit(a, u, rl + 0.05);
                    hitV[v] = !double.IsInfinity(h);
                    if (h - margin < rl) q2[v] = Math.Max(0, (h - margin) / rl);
                });
                // a slice's need is its lower quarter, not its single tightest point, so one stray ray does not thin the whole
                // ring and leave the sleeve opening empty around it; points still too close are pushed in one by one below
                foreach (var g in cand.Where(v => aw[v] > 0.7).GroupBy(v => B(P[v])))
                {
                    var q = g.Select(v => q2[v]).OrderBy(x => x).ToArray(); need[g.Key] = q[(q.Length - 1) / 4];
                }
                // slices the cloth covers all round (inside a sleeve); the rest of the arm is seen and keeps its own size
                //
                var hc = new int[NBn]; var tc = new int[NBn];
                foreach (var v in cand) { if (aw[v] <= 0.7) continue; int b = B(P[v]); tc[b]++; if (hitV[v]) hc[b]++; }
                var covered = Enumerable.Range(0, NBn).Select(b => tc[b] > 0 && hc[b] >= 0.8 * tc[b]).ToArray();
                // a slice with no arm vertex of its own is inside the sleeve when both neighbours are, so the arm does not
                // bulge back to full size between two thinned slices
                for (int b = 0; b < NBn; b++)
                {
                    if (tc[b] > 0) continue;
                    int lo2 = b - 1, hi2 = b + 1; while (lo2 >= 0 && tc[lo2] == 0) lo2--; while (hi2 < NBn && tc[hi2] == 0) hi2++;
                    covered[b] = lo2 >= 0 && hi2 < NBn && covered[lo2] && covered[hi2];
                }
                for (int b = 0; b < NBn; b++) need[b] = Math.Max(need[b], minScale);
                // erode then average over the same window: smooth, and never thicker than any slice needs
                var ero = new double[NBn]; var s2 = new double[NBn];
                for (int b = 0; b < NBn; b++) { double m = 1; for (int j = b - smooth; j <= b + smooth; j++) if (j >= 0 && j < NBn) m = Math.Min(m, need[j]); ero[b] = m; }
                for (int b = 0; b < NBn; b++) { double s = 0; int n = 0; for (int j = b - smooth; j <= b + smooth; j++) if (j >= 0 && j < NBn) { s += ero[j]; n++; } s2[b] = s / n; }
                for (int b = 0; b < NBn; b++) if (!covered[b]) s2[b] = 1;
                double Scale(V3 p) { double f = ((p - c).Dot(d) - tMin) / Bin - 0.5; int b0 = Math.Clamp((int)Math.Floor(f), 0, NBn - 1), b1 = Math.Min(b0 + 1, NBn - 1); double w = Math.Clamp(f - b0, 0, 1); return s2[b0] * (1 - w) + s2[b1] * w; }
                int mv = 0;
                for (int v = 0; v < arm.VC; v++)
                {
                    if (aw[v] <= 0) continue;
                    double s = Scale(P[v]); if (s >= 0.9999) continue;
                    double se = 1 - Math.Min(1, aw[v]) * (1 - s);   // shoulder skin shared with the body thins less
                    var a = Axis(P[v]); outP[v] = a + (P[v] - a) * se; mv++; maxMove = Math.Max(maxMove, (outP[v] - P[v]).Len);
                }
                // what still pokes (shoulder skin that also follows the collarbone thins less than its slice): pushed in
                // locally along the same ray, the push fading over the neighbouring skin so no dent shows
                var ext = new double[G]; var near = Enumerable.Range(0, arm.VC).Where(v => aw[v] > 0.02).ToArray();
                var e0 = new double[arm.VC];
                Nd.ParallelFor(near.Length, i =>
                {
                    int v = near[i]; var a = Axis(outP[v]); var r = outP[v] - a; double rl = r.Len; if (rl < 0.01) return;
                    double h = Hit(a, r * (1 / rl), rl + 0.03); if (h - margin < rl) e0[v] = Math.Min(rl * 0.45, rl - (h - margin));
                });
                foreach (var v in near) ext[grp[v]] = Math.Max(ext[grp[v]], e0[v]);
                for (int it = 0; it < 40; it++)
                    for (int g = 0; g < G; g++) foreach (var (n, dl) in nbr[g]) { double x = ext[n] - 0.35 * dl; if (x > ext[g]) ext[g] = x; }
                int lp = 0;
                foreach (var v in near)
                {
                    double e = ext[grp[v]] * Math.Min(1, aw[v] / 0.3); if (e <= 1e-5) continue;
                    var a = Axis(outP[v]); var r = outP[v] - a; double rl = r.Len; if (rl < 0.01) continue;
                    outP[v] = a + r * ((rl - Math.Min(e, rl * 0.45)) / rl); lp++; maxMove = Math.Max(maxMove, (outP[v] - P[v]).Len);
                }
                if (lp > 0) parts.Add($"side {side}: {lp} vertices pushed in locally");
                moved += mv;
                var thin = Enumerable.Range(0, NBn).Where(b => s2[b] < 0.999).ToArray();
                parts.Add(thin.Length == 0 ? $"side {side}: not thinned" : $"side {side}: thinned over {thin.Length} cm, to {s2.Min() * 100:F0} % at the most");
            }
            if (free != null) for (int v = 0; v < arm.VC; v++) outP[v] = P[v] + (outP[v] - P[v]) * free[v];
            info = $"{moved} vertices moved (at most {maxMove * 100:F1} cm); " + string.Join("; ", parts);
            return new MeshBin { VC = arm.VC, P = Nd.Flat(outP), I = arm.I, W = arm.W, T = arm.T };
        }

        /// <summary>Unit main axis of centred points (power iteration on the covariance).</summary>
        static V3 MainAxis(V3[] q)
        {
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p in q) { xx += p.X * p.X; xy += p.X * p.Y; xz += p.X * p.Z; yy += p.Y * p.Y; yz += p.Y * p.Z; zz += p.Z * p.Z; }
            var v = new V3(0.3, 0.1, -1).Norm();
            for (int i = 0; i < 60; i++) v = new V3(xx * v.X + xy * v.Y + xz * v.Z, xy * v.X + yy * v.Y + yz * v.Z, xz * v.X + yz * v.Y + zz * v.Z).Norm();
            return v;
        }
    }
}

namespace ArmFit.Pipe
{
    /// <summary>Ray queries against one mesh: the triangles in a tree of bounding boxes, halved along the longest side.</summary>
    public sealed class RayMesh
    {
        const int Leaf = 4;
        readonly V3[] P; readonly int[] T, order; readonly V3[] lo, hi; readonly List<(V3 lo, V3 hi, int from, int to, int left, int right)> nodes = new();

        public RayMesh(MeshBin m)
        {
            P = Nd.Pts(m.P); T = m.T; int tc = m.TC; lo = new V3[tc]; hi = new V3[tc]; order = Enumerable.Range(0, tc).ToArray();
            for (int t = 0; t < tc; t++)
            {
                V3 a = P[T[t * 3]], b = P[T[t * 3 + 1]], c = P[T[t * 3 + 2]];
                lo[t] = Min(a, Min(b, c)); hi[t] = Max(a, Max(b, c));
            }
            if (tc > 0) Split(0, tc);
        }

        static V3 Min(V3 a, V3 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
        static V3 Max(V3 a, V3 b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

        int Split(int from, int to)
        {
            V3 l = lo[order[from]], h = hi[order[from]]; for (int i = from + 1; i < to; i++) { l = Min(l, lo[order[i]]); h = Max(h, hi[order[i]]); }
            int me = nodes.Count; nodes.Add((l, h, from, to, -1, -1)); if (to - from <= Leaf) return me;
            var s = h - l; int axis = s.X >= s.Y && s.X >= s.Z ? 0 : s.Y >= s.Z ? 1 : 2;
            var keys = order.Skip(from).Take(to - from).Select(t => { var c = lo[t] + hi[t]; return axis == 0 ? c.X : axis == 1 ? c.Y : c.Z; }).ToArray();
            var part = order.AsSpan(from, to - from); keys.AsSpan().Sort(part);
            int mid = (from + to) / 2; int left = Split(from, mid), right = Split(mid, to);
            nodes[me] = (l, h, from, to, left, right); return me;
        }

        /// <summary>Distance to the first triangle along the ray (unit d) within max, or +infinity.</summary>
        public double Hit(V3 o, V3 d, double max) => Hit(o, d, max, out _);

        public double Hit(V3 o, V3 d, double max, out bool along)
        {
            along = false; double best = double.PositiveInfinity; int first = -1; if (nodes.Count == 0) return best;
            V3 e = o + d * max, blo = Min(o, e), bhi = Max(o, e);
            Span<int> stack = stackalloc int[64]; int n = 0; stack[n++] = 0;
            while (n > 0)
            {
                var b = nodes[stack[--n]]; if (Apart(b.lo, b.hi, blo, bhi) || !Crosses(b.lo, b.hi, o, d, best)) continue;
                if (b.left >= 0) { stack[n++] = b.right; stack[n++] = b.left; continue; }
                for (int i = b.from; i < b.to; i++)
                {
                    int t = order[i];
                    if (Apart(lo[t], hi[t], blo, bhi)) continue;
                    V3 a = P[T[t * 3]], e1 = P[T[t * 3 + 1]] - a, e2 = P[T[t * 3 + 2]] - a, pp = d.Cross(e2); double det = e1.Dot(pp);
                    if (Math.Abs(det) <= 1e-12) continue; double inv = 1 / det; var t0 = o - a; double u = t0.Dot(pp) * inv; if (u < 0 || u > 1) continue;
                    var q = t0.Cross(e1); double v = q.Dot(d) * inv; if (v < 0 || u + v > 1) continue;
                    double tt = e2.Dot(q) * inv; if (tt > 1e-4 && (tt < best || tt == best && t < first)) { best = tt; first = t; along = e1.Cross(e2).Dot(d) > 0; }
                }
            }
            return best;
        }

        static bool Apart(V3 lo, V3 hi, V3 lo2, V3 hi2) => hi.X < lo2.X || lo.X > hi2.X || hi.Y < lo2.Y || lo.Y > hi2.Y || hi.Z < lo2.Z || lo.Z > hi2.Z;

        /// <summary>Whether the ray from o along d meets the box within reach (a millimetre of room for rounding).</summary>
        static bool Crosses(V3 lo, V3 hi, V3 o, V3 d, double reach)
        {
            double near = -1e-3, far = reach + 1e-3;
            return Side(lo.X, hi.X, o.X, d.X, ref near, ref far) && Side(lo.Y, hi.Y, o.Y, d.Y, ref near, ref far) && Side(lo.Z, hi.Z, o.Z, d.Z, ref near, ref far);
        }

        static bool Side(double lo, double hi, double o, double d, ref double near, ref double far)
        {
            if (Math.Abs(d) < 1e-12) return o >= lo - 1e-6 && o <= hi + 1e-6;
            double a = (lo - 1e-6 - o) / d, b = (hi + 1e-6 - o) / d; if (a > b) (a, b) = (b, a);
            near = Math.Max(near, a); far = Math.Min(far, b); return near <= far;
        }
    }

    public static class ChestCover
    {
        /// <summary>A woman's top worn over something: it hangs away from the chest, leaves part of it bare and covers the
        /// shoulders. Jackets, open shirts and vests do all three; bras, crop tops, camisoles and dresses do not.</summary>
        public static bool Layered(MeshBin arm15, MeshBin top, out string why)
        {
            double gap = Gap(arm15, top), open = Open(arm15, top), shoulders = Shoulders(arm15, top), snug = Snug(arm15, top);
            why = $"hangs {(double.IsInfinity(gap) ? 0 : gap * 1000):F0} mm away, {open * 100:F0}% of the chest bare, {shoulders * 100:F0}% of the shoulders covered{(snug < 0.012 ? $", closed and only {snug * 1000:F0} mm in front of the chest" : "")}";
            return !double.IsInfinity(gap) && gap >= 0.017 && open >= 0.18 && shoulders >= 0.58 && snug >= 0.012;
        }

        static double Snug(MeshBin arm15, MeshBin top)
        {
            var P = Nd.Pts(arm15.P); double zt = P.Max(p => p.Z); var rm = new RayMesh(top); var skinMesh = new RayMesh(arm15); var gaps = new List<double>(); int all = 0;
            double Front(RayMesh m, double x, double z)
            {
                double at = 0, last = double.PositiveInfinity;
                for (int i = 0; i < 24; i++) { double h = m.Hit(new V3(x, 0.02 - at, z), new V3(0, -1, 0), 0.4); if (double.IsInfinity(h)) break; at += h + 0.0005; last = at; }
                return last;
            }
            for (double x = -0.13; x <= 0.1301; x += 0.013)
                for (double z = zt - 0.36; z <= zt - 0.12; z += 0.012)
                {
                    double skin = Front(skinMesh, x, z); if (double.IsInfinity(skin)) continue;
                    all++; double cloth = Front(rm, x, z); if (!double.IsInfinity(cloth)) gaps.Add(cloth - skin);
                }
            if (gaps.Count < 0.9 * all) return 1;
            gaps.Sort(); return gaps[gaps.Count / 2];
        }

        static double Shoulders(MeshBin arm15, MeshBin top)
        {
            var P = Nd.Pts(arm15.P); var N = Nd.VertexNormals(P, arm15.T); double zt = P.Max(p => p.Z);
            V3 mean = default; foreach (var p in P) mean += p; mean = mean * (1.0 / P.Length);
            double sgn = 0; for (int v = 0; v < P.Length; v++) sgn += N[v].Dot(P[v] - mean); if (sgn < 0) for (int v = 0; v < P.Length; v++) N[v] = -N[v];
            var pts = Enumerable.Range(0, P.Length).Where(v => Math.Abs(P[v].X) > 0.085 && Math.Abs(P[v].X) < 0.15 && P[v].Z > zt - 0.17 && N[v].Z > 0.5).ToArray();
            var rm = new RayMesh(top); var up = new V3(0, 0, 1);
            return pts.Length == 0 ? 0 : pts.Count(v => !double.IsInfinity(rm.Hit(P[v] - up * 0.03, up, 0.2))) / (double)pts.Length;
        }

        /// <summary>How far the top's front opening runs down the middle below the neck (m): walking down the centre front
        /// in 5 mm steps from 6 cm under the top of arm 15, a ray from inside the body towards the viewer (straight and
        /// 20 degrees from above) meets the top's cloth or not; the depth is the bare run from the start. Crew necks and
        /// pullovers: 0-5 cm; half-zips, zip jackets, puffers, open collars: 6.5-19 cm (795 closed tops of the first run).
        /// The chest-pixel measure missed those small V's.</summary>
        public static double OpeningDepth(MeshBin arm15, MeshBin top)
        {
            var P = Nd.Pts(arm15.P); double zt = P.Max(p => p.Z); var rm = new RayMesh(top); double depth = 0;
            for (double z = zt - 0.06; z > zt - 0.55; z -= 0.005)
            {
                var band = P.Where(p => Math.Abs(p.Z - z) < 0.01).ToArray(); double yc = band.Length > 0 ? band.Average(p => p.Y) : 0;
                var o = new V3(0, yc, z); bool cov = true;
                foreach (var pitch in new[] { 0.0, 0.35 })
                    if (double.IsInfinity(rm.Hit(o, new V3(0, -Math.Cos(pitch), Math.Sin(pitch)), 0.35))) { cov = false; break; }
                if (cov) break;
                depth = zt - 0.06 - z + 0.005;
            }
            return depth;
        }

        /// <summary>How tight the top sits: the median gap (m) between arm 15's chest, belly and side skin and the top's cloth,
        /// along the skin's normal (negative: the skin is outside the cloth). Slim and skinny T-shirts sit inside the skin
        /// (-8 to -24 mm, measured on 262 tops); jackets, hoodies and shirts are above -3.5 mm. An undershirt
        /// under a top that tight can only come through it.</summary>
        public static double Gap(MeshBin arm15, MeshBin top)
        {
            var P = Nd.Pts(arm15.P); var N = Nd.VertexNormals(P, arm15.T); double zt = P.Max(p => p.Z);
            V3 mean = default; foreach (var p in P) mean += p; mean = mean * (1.0 / P.Length);
            double sgn = 0; for (int v = 0; v < P.Length; v++) sgn += N[v].Dot(P[v] - mean); if (sgn < 0) for (int v = 0; v < P.Length; v++) N[v] = -N[v];
            var sel = Enumerable.Range(0, P.Length).Where(v => Math.Abs(P[v].X) < 0.13 && P[v].Z < zt - 0.14 && P[v].Z > zt - 0.42 && Math.Abs(N[v].Z) < 0.5).ToArray();
            int step = Math.Max(1, sel.Length / 160); var rm = new RayMesh(top); var g = new List<double>();
            for (int i = 0; i < sel.Length; i += step)
            {
                int v = sel[i]; double h = rm.Hit(P[v] - N[v] * 0.03, N[v], 0.2);
                if (!double.IsInfinity(h)) g.Add(h - 0.03);
            }
            if (g.Count == 0) return double.PositiveInfinity;
            g.Sort(); return g[g.Count / 2];
        }

        /// <summary>How much of the front of the chest the top leaves bare, seen straight from the front and from 20 and
        /// 35 degrees above: the share (0..1) of arm 15's forward-facing chest points, from 10 cm under the top of the body
        /// (below the neck's base) down 26 cm, within 9 cm of the middle, whose ray towards the viewer meets no cloth. A
        /// T-shirt or a pullover covers it all (about 0); an open jacket leaves a band down the middle bare.</summary>
        public static double Open(MeshBin arm15, MeshBin top)
        {
            var P = Nd.Pts(arm15.P); var N = Nd.VertexNormals(P, arm15.T); double zt = P.Max(p => p.Z);
            V3 mean = default; foreach (var p in P) mean += p; mean = mean * (1.0 / P.Length);
            double sgn = 0; for (int v = 0; v < P.Length; v++) sgn += N[v].Dot(P[v] - mean); if (sgn < 0) for (int v = 0; v < P.Length; v++) N[v] = -N[v];
            var pts = Enumerable.Range(0, P.Length).Where(v => Math.Abs(P[v].X) < 0.09 && P[v].Z < zt - 0.10 && P[v].Z > zt - 0.36 && N[v].Y < -0.3).ToArray();
            var rm = new RayMesh(top); int bare = 0;
            foreach (var v in pts)
            {
                bool covered = true;
                foreach (var pitch in new[] { 0.0, 0.35, 0.6 })
                    if (double.IsInfinity(rm.Hit(P[v] - new V3(0, -Math.Cos(pitch), Math.Sin(pitch)) * 0.03, new V3(0, -Math.Cos(pitch), Math.Sin(pitch)), 0.28))) { covered = false; break; }
                if (!covered) bare++;
            }
            return pts.Length == 0 ? 0 : bare / (double)pts.Length;
        }
    }
}
