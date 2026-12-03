// Shirt passes.
namespace ArmFit.Pipe
{
    public static class WeightXfer
    {
        /// <summary>Each shirt vertex takes the Gaussian-weighted (sigma 1.5 cm, all top surface samples
        /// within 4 cm) average of the top's skin weights, blended with its own weights by distance (1.5 cm -> all top,
        /// 5 cm -> own). Positions and triangles stay.</summary>
        public static MeshBin Run(MeshBin top, MeshBin shirt, double near = 0.015, double far = 0.05, double sig = 0.015)
        {
            var bones = new SortedSet<int>();
            for (int i = 0; i < top.I.Length; i++) if (top.W[i] > 0) bones.Add(top.I[i]);
            for (int i = 0; i < shirt.I.Length; i++) if (shirt.W[i] > 0) bones.Add(shirt.I[i]);
            var bl = bones.ToArray(); var bix = new int[256]; for (int i = 0; i < bl.Length; i++) bix[bl[i]] = i; int NB = bl.Length;
            double[] DenseW(byte[] I, byte[] W, int v)
            {
                var m = new double[NB]; double s = 0;
                for (int k = 0; k < 4; k++) { m[bix[I[v * 4 + k]]] += W[v * 4 + k]; }
                foreach (var x in m) s += x; s += 1e-12;
                for (int k = 0; k < NB; k++) m[k] /= s;
                return m;
            }
            var tP = Nd.Pts(top.P); var tM = new double[top.VC][]; for (int v = 0; v < top.VC; v++) tM[v] = DenseW(top.I, top.W, v);
            var S = new List<V3>(); var SM = new List<double[]>();
            for (int v = 0; v < top.VC; v++) { S.Add(new V3((float)tP[v].X, (float)tP[v].Y, (float)tP[v].Z)); SM.Add(tM[v]); }
            foreach (var (u, vv) in new[] { (1 / 3.0, 1 / 3.0), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2) })
            {
                double w = 1 - u - vv;
                for (int t = 0; t < top.TC; t++)
                {
                    int a = top.T[t * 3], b = top.T[t * 3 + 1], c = top.T[t * 3 + 2];
                    // numpy works in float32 here (P is float32)
                    S.Add(new V3((float)((float)tP[a].X * (float)u + (float)tP[b].X * (float)vv + (float)tP[c].X * (float)w),
                                 (float)((float)tP[a].Y * (float)u + (float)tP[b].Y * (float)vv + (float)tP[c].Y * (float)w),
                                 (float)((float)tP[a].Z * (float)u + (float)tP[b].Z * (float)vv + (float)tP[c].Z * (float)w)));
                    var m = new double[NB]; for (int k = 0; k < NB; k++) m[k] = tM[a][k] * u + tM[b][k] * vv + tM[c][k] * w;
                    SM.Add(m);
                }
            }
            // one sample per 5 mm cube (first in order)
            var seen = new HashSet<(long, long, long)>(); var S2 = new List<V3>(); var SM2 = new List<double[]>();
            for (int i = 0; i < S.Count; i++)
            {
                var k = ((long)Math.Floor(S[i].X / 0.005), (long)Math.Floor(S[i].Y / 0.005), (long)Math.Floor(S[i].Z / 0.005));
                if (seen.Add(k)) { S2.Add(S[i]); SM2.Add(SM[i]); }
            }
            var tree = new KdTree(S2.ToArray()); var P = Nd.Pts(shirt.P);
            var outI = new byte[shirt.VC * 4]; var outW = new byte[shirt.VC * 4];
            const double R = 0.04;
            Nd.ParallelFor(shirt.VC, v =>
            {
                var oM = DenseW(shirt.I, shirt.W, v); var q = P[v];
                var (_, dmin) = tree.Nearest(q);
                var lst = new List<int>(); tree.Radius(q, R, lst);
                var tw = new double[NB]; double gs = 0;
                foreach (int s in lst)
                {
                    var d = S2[s] - q; double d2 = d.Dot(d); double g = Math.Exp(-d2 / (2 * sig * sig)); gs += g;
                    var m = SM2[s]; for (int k = 0; k < NB; k++) tw[k] += g * m[k];
                }
                double a = gs > 1e-9 ? Nd.Clip((far - dmin) / (far - near), 0, 1) : 0;
                var o = new double[NB];
                for (int k = 0; k < NB; k++) o[k] = (1 - a) * oM[k] + a * (tw[k] / Math.Max(gs, 1e-12));
                Top4(o, bl, outI, outW, v);
            });
            return new MeshBin { VC = shirt.VC, P = shirt.P, I = outI, W = outW, T = shirt.T };
        }

        /// <summary>Four heaviest bones, renormalised, as uint8 weights summing to 255 (numpy rounding).</summary>
        public static void Top4(double[] o, int[] bl, byte[] outI, byte[] outW, int v)
        {
            var order = Enumerable.Range(0, o.Length).OrderByDescending(k => o[k]).ThenBy(k => k).Take(4).ToArray();
            double s = 0; foreach (var k in order) s += o[k]; s += 1e-12;
            var w8 = new int[4]; int sum = 0;
            for (int j = 0; j < order.Length; j++) { w8[j] = (int)Math.Round(o[order[j]] / s * 255, MidpointRounding.ToEven); sum += w8[j]; }
            w8[0] += 255 - sum;
            for (int j = 0; j < 4; j++)
            {
                int bone = j < order.Length ? bl[order[j]] : 0;
                outI[v * 4 + j] = (byte)(w8[j] <= 0 ? 0 : bone);
                outW[v * 4 + j] = (byte)Math.Clamp(w8[j], 0, 255);
            }
        }
    }

    public static class Subdiv
    {
        /// <summary>Midpoint subdivision `levels` times. New vertices: average position, merged bone weights of
        /// the edge's two ends. Returns the mesh and each vertex's two parents (originals: itself twice).</summary>
        public static (MeshBin mesh, int[][] parents) Run(MeshBin m, int levels)
        {
            var P = new List<V3>(Nd.Pts(m.P).Select(p => new V3((float)p.X, (float)p.Y, (float)p.Z)));
            var I = new List<byte[]>(); var W = new List<byte[]>();
            for (int v = 0; v < m.VC; v++) { I.Add(m.I.Skip(v * 4).Take(4).ToArray()); W.Add(m.W.Skip(v * 4).Take(4).ToArray()); }
            var parents = new List<int[]>(); for (int v = 0; v < m.VC; v++) parents.Add(new[] { v, v });
            var T = m.T.ToList();
            (byte[], byte[]) MergeW(int a, int b)
            {
                var d = new Dictionary<int, int>(); var order = new List<int>();
                foreach (var x in new[] { a, b })
                    for (int k = 0; k < 4; k++) { int i = I[x][k], w = W[x][k]; if (!d.ContainsKey(i)) { d[i] = 0; order.Add(i); } d[i] += w; }
                // python: sorted(d.items(), key=-w) is stable over insertion order
                var top = order.Select(i => (i, w: d[i])).OrderByDescending(t => t.w).Take(4).ToList();
                int s = top.Sum(t => t.w); if (s == 0) s = 1;
                var ii = new byte[4]; var ww = new int[4];
                for (int k = 0; k < top.Count; k++) { ii[k] = (byte)top[k].i; ww[k] = (int)Math.Round(255.0 * top[k].w / s, MidpointRounding.ToEven); }
                ww[0] += 255 - ww.Sum();
                return (ii, ww.Select(x => (byte)x).ToArray());
            }
            for (int lv = 0; lv < levels; lv++)
            {
                var mid = new Dictionary<(int, int), int>(); var nt = new List<int>(T.Count * 4);
                int Mid(int a, int b)
                {
                    var k = (Math.Min(a, b), Math.Max(a, b));
                    if (!mid.TryGetValue(k, out int r))
                    {
                        r = P.Count; mid[k] = r;
                        var pa = P[a]; var pb = P[b];
                        P.Add(new V3((float)(((float)pa.X + (float)pb.X) / 2f), (float)(((float)pa.Y + (float)pb.Y) / 2f), (float)(((float)pa.Z + (float)pb.Z) / 2f)));
                        var (i, w) = MergeW(a, b); I.Add(i); W.Add(w); parents.Add(new[] { k.Item1, k.Item2 });
                    }
                    return r;
                }
                for (int t = 0; t < T.Count / 3; t++)
                {
                    int a = T[t * 3], b = T[t * 3 + 1], c = T[t * 3 + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }
                T = nt;
            }
            var r = new MeshBin { VC = P.Count, P = Nd.Flat(P.ToArray()), I = I.SelectMany(x => x).ToArray(), W = W.SelectMany(x => x).ToArray(), T = T.ToArray() };
            return (r, parents.ToArray());
        }
    }

    public static class Collar
    {
        /// <summary>The template's collar ring (panelclamp PANEL_COLLAR=1): vertices above the torso's top - 6 cm and within
        /// the neck radius + 6 cm of the neck axis (axis and radius from the torso's top 2 cm).</summary>
        public static int[] Ids(MeshBin template, MeshBin torso)
        {
            float ztop = float.MinValue; for (int u = 0; u < torso.VC; u++) ztop = Math.Max(ztop, (float)torso.P[u * 3 + 2]);
            float ncx = 0, ncy = 0; int ncn = 0;
            for (int u = 0; u < torso.VC; u++) if ((float)torso.P[u * 3 + 2] > ztop - 0.02f) { ncx += (float)torso.P[u * 3]; ncy += (float)torso.P[u * 3 + 1]; ncn++; }
            ncx /= Math.Max(1, ncn); ncy /= Math.Max(1, ncn); float nr = 0;
            for (int u = 0; u < torso.VC; u++) if ((float)torso.P[u * 3 + 2] > ztop - 0.02f) nr += MathF.Sqrt(((float)torso.P[u * 3] - ncx) * ((float)torso.P[u * 3] - ncx) + ((float)torso.P[u * 3 + 1] - ncy) * ((float)torso.P[u * 3 + 1] - ncy));
            nr /= Math.Max(1, ncn);
            var ids = new List<int>();
            for (int v = 0; v < template.VC; v++)
            {
                float x = (float)template.P[v * 3] - ncx, y = (float)template.P[v * 3 + 1] - ncy, z = (float)template.P[v * 3 + 2];
                if (z > ztop - 0.06f && MathF.Sqrt(x * x + y * y) < nr + 0.06f) ids.Add(v);
            }
            return ids.ToArray();
        }
    }

    public static class NeckArm
    {
        /// <summary>The neck and upper-chest zone of arm 15 the button-up torsos may add skin in: triangle centroids within
        /// 20 cm below the top of the neck and 13 cm of the middle.</summary>
        public static bool[] Zone(MeshBin arm15)
        {
            var P = Nd.Pts(arm15.P); double ztop = P.Max(p => p.Z); var z = new bool[arm15.TC];
            for (int t = 0; t < arm15.TC; t++)
            {
                var c = (P[arm15.T[t * 3]] + P[arm15.T[t * 3 + 1]] + P[arm15.T[t * 3 + 2]]) * (1 / 3.0);
                z[t] = c.Z > ztop - 0.20 && Math.Abs(c.X) < 0.13;
            }
            return z;
        }

        /// <summary>The chest skin a fitted button-up shows in its V: arm-15 triangles on the front of the neck and chest
        /// (down to `depth` below the top of the neck) that a viewer sees, i.e. a line from the skin towards the viewer
        /// (straight in front, from above, from the sides) passes neither the fitted shirt nor the top. That skin must be in
        /// the button-up torso. One line straight out along the skin's normal would find almost nothing open: in the V the
        /// shirt's collar edges and the lapels lean over the skin at an angle.</summary>
        public static bool[] Open(MeshBin arm15, MeshBin shirt, MeshBin top, double depth = 0.34, double reach = 0.4)
        {
            var P = Nd.Pts(arm15.P); int tc = arm15.TC; var T15 = arm15.T; var zone = FrontZone(arm15, depth);
            // cloth in front of the zone only
            double x0 = double.MaxValue, x1 = double.MinValue, z0 = x0, z1 = x1, y1 = x1;
            for (int t = 0; t < tc; t++) if (zone[t]) for (int k = 0; k < 3; k++)
                    { var p = P[T15[t * 3 + k]]; x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); z0 = Math.Min(z0, p.Z); z1 = Math.Max(z1, p.Z); y1 = Math.Max(y1, p.Y); }
            var A = new List<V3>(); var E1 = new List<V3>(); var E2 = new List<V3>();
            foreach (var m in new[] { shirt, top })
            {
                if (m == null) continue;
                var S = Nd.Pts(m.P);
                for (int t = 0; t < m.TC; t++)
                {
                    V3 a = S[m.T[t * 3]], b = S[m.T[t * 3 + 1]], c = S[m.T[t * 3 + 2]];
                    double mx = Math.Max(a.X, Math.Max(b.X, c.X)), nx = Math.Min(a.X, Math.Min(b.X, c.X)), mz = Math.Max(a.Z, Math.Max(b.Z, c.Z)), nz = Math.Min(a.Z, Math.Min(b.Z, c.Z));
                    double ny = Math.Min(a.Y, Math.Min(b.Y, c.Y));
                    if (mx < x0 - 0.25 || nx > x1 + 0.25 || mz < z0 - 0.1 || nz > z1 + 0.25 || ny > y1 + 0.01) continue;
                    A.Add(a); E1.Add(b - a); E2.Add(c - a);
                }
            }
            int n = A.Count;
            bool Hit(V3 o, V3 d)
            {
                for (int t = 0; t < n; t++)
                {
                    var p = d.Cross(E2[t]); double det = E1[t].Dot(p); if (Math.Abs(det) <= 1e-12) continue;
                    double inv = 1 / det; var t0 = o - A[t]; double u = t0.Dot(p) * inv; if (u < 0 || u > 1) continue;
                    var q = t0.Cross(E1[t]); double v = q.Dot(d) * inv; if (v < 0 || u + v > 1) continue;
                    double tt = E2[t].Dot(q) * inv; if (tt > 0.002 && tt < reach) return true;
                }
                return false;
            }
            // towards the viewer: the ped faces -Y; straight on, from 20 and 35 degrees above, 30 degrees to each side
            V3 Dir(double yaw, double pitch) { double cy = Math.Cos(pitch); return new V3(Math.Sin(yaw) * cy, -Math.Cos(yaw) * cy, Math.Sin(pitch)); }
            var dirs = new[] { Dir(0, 0), Dir(0, 0.35), Dir(0, 0.6), Dir(0.52, 0.2), Dir(-0.52, 0.2) };
            var open = new bool[tc];
            Nd.ParallelFor(tc, i =>
            {
                if (!zone[i]) return;
                V3 a = P[T15[i * 3]], b = P[T15[i * 3 + 1]], c = P[T15[i * 3 + 2]]; var ce = (a + b + c) * (1 / 3.0);
                var pts = new[] { ce, (ce + a) * 0.5, (ce + b) * 0.5, (ce + c) * 0.5 };
                int seen = 0;
                foreach (var o in pts) foreach (var d in dirs) if (!Hit(o + d * 0.001, d)) { seen++; break; }
                open[i] = seen >= 2;   // at least half of the triangle is seen
            });
            return open;
        }

        /// <summary>The front of the neck and chest of arm 15 down to `depth` below the top of the neck, within 15 cm of the
        /// middle; front = in front of the neck's axis (the ped faces -Y).</summary>
        public static bool[] FrontZone(MeshBin arm15, double depth)
        {
            var P = Nd.Pts(arm15.P); double ztop = P.Max(p => p.Z);
            double ay = 0; int an = 0; foreach (var p in P) if (p.Z > ztop - 0.03) { ay += p.Y; an++; }
            ay /= Math.Max(1, an);
            var z = new bool[arm15.TC];
            for (int t = 0; t < arm15.TC; t++)
            {
                var c = (P[arm15.T[t * 3]] + P[arm15.T[t * 3 + 1]] + P[arm15.T[t * 3 + 2]]) * (1 / 3.0);
                z[t] = c.Z > ztop - depth && Math.Abs(c.X) < 0.15 && c.Y < ay;
            }
            return z;
        }

        /// <summary>A partial arm plus the arm-15 skin of the neck and upper chest that the shirt template
        /// leaves uncovered (rays straight out reach no shirt within 6 cm), plus all neck skin above ztop - 7 cm within 11 cm
        /// of the neck axis, grown by `rings` triangle rings inside the zone.</summary>
        public static MeshBin Run(MeshBin arm15, MeshBin partial, MeshBin template, int rings = 2, double neckZ = 0.07, bool[] extra = null)
        {
            var P = Nd.Pts(arm15.P); int tc = arm15.TC; var T15 = arm15.T;
            var N = new V3[P.Length];
            for (int t = 0; t < tc; t++) { var fn = Nd.FaceNormalRaw(P, T15, t); for (int k = 0; k < 3; k++) N[T15[t * 3 + k]] += fn; }
            for (int i = 0; i < N.Length; i++) N[i] = N[i] * (1.0 / (N[i].Len + 1e-12));
            var S = Nd.Pts(template.P); var ST = template.T; int stc = template.TC;
            var A = new V3[stc]; var E1 = new V3[stc]; var E2 = new V3[stc];
            for (int t = 0; t < stc; t++) { A[t] = S[ST[t * 3]]; E1[t] = S[ST[t * 3 + 1]] - A[t]; E2[t] = S[ST[t * 3 + 2]] - A[t]; }
            bool Hit(V3 o, V3 d, double maxt = 0.06)
            {
                for (int t = 0; t < stc; t++)
                {
                    var p = d.Cross(E2[t]); double det = E1[t].Dot(p); if (Math.Abs(det) <= 1e-12) continue;
                    double inv = 1 / det; var t0 = o - A[t]; double u = t0.Dot(p) * inv; if (u < 0) continue;
                    var q = t0.Cross(E1[t]); double v = q.Dot(d) * inv; if (v < 0 || u + v > 1) continue;
                    double tt = E2[t].Dot(q) * inv; if (tt > -0.01 && tt < maxt) return true;
                }
                return false;
            }
            double ztop = P.Max(p => p.Z);
            var cen = new V3[tc]; for (int t = 0; t < tc; t++) cen[t] = (P[T15[t * 3]] + P[T15[t * 3 + 1]] + P[T15[t * 3 + 2]]) * (1 / 3.0);
            var zone = new bool[tc]; for (int t = 0; t < tc; t++) zone[t] = cen[t].Z > ztop - 0.20 && Math.Abs(cen[t].X) < 0.13;
            var keep = new bool[tc];
            Nd.ParallelFor(tc, i =>
            {
                if (!zone[i]) return;
                V3 a = P[T15[i * 3]], b = P[T15[i * 3 + 1]], c = P[T15[i * 3 + 2]];
                var n = (N[T15[i * 3]] + N[T15[i * 3 + 1]] + N[T15[i * 3 + 2]]) * (1 / 3.0); n = n * (1.0 / (n.Len + 1e-12)); var ce = cen[i];
                foreach (var o in new[] { ce, (ce + a) * 0.5, (ce + b) * 0.5, (ce + c) * 0.5, (a + b) * 0.5, (b + c) * 0.5, (c + a) * 0.5 })
                    if (!Hit(o, n)) { keep[i] = true; break; }
            });
            double axx = 0, axy = 0; int an = 0; foreach (var p in P) if (p.Z > ztop - 0.02) { axx += p.X; axy += p.Y; an++; }
            axx /= an; axy /= an;
            for (int t = 0; t < tc; t++) if (cen[t].Z > ztop - neckZ && Math.Sqrt((cen[t].X - axx) * (cen[t].X - axx) + (cen[t].Y - axy) * (cen[t].Y - axy)) < 0.11) keep[t] = true;
            if (extra != null)
            {
                // the open V reaches below the 20 cm zone on deep collars: it and its rings may grow in the deeper front zone
                var front = FrontZone(arm15, 0.34);
                for (int t = 0; t < tc; t++) { if (extra[t]) keep[t] = true; if (front[t]) zone[t] = true; }
            }
            for (int r = 0; r < rings; r++)
            {
                var vm = new bool[P.Length]; for (int t = 0; t < tc; t++) if (keep[t]) { vm[T15[t * 3]] = vm[T15[t * 3 + 1]] = vm[T15[t * 3 + 2]] = true; }
                for (int t = 0; t < tc; t++) if (zone[t] && (vm[T15[t * 3]] || vm[T15[t * 3 + 1]] || vm[T15[t * 3 + 2]])) keep[t] = true;
            }
            // union of the partial arm's triangles and the kept ones, sorted as numpy unique(axis=0)
            var set = new SortedSet<(int, int, int)>();
            for (int t = 0; t < partial.TC; t++) set.Add((partial.T[t * 3], partial.T[t * 3 + 1], partial.T[t * 3 + 2]));
            for (int t = 0; t < tc; t++) if (keep[t]) set.Add((T15[t * 3], T15[t * 3 + 1], T15[t * 3 + 2]));
            return arm15.WithTris(set.SelectMany(x => new[] { x.Item1, x.Item2, x.Item3 }).ToArray());
        }

        /// <summary>Triangles of another arm drawable (e.g. Rockstar arm 8, an exact piece of arm 15) as arm 15's own
        /// triangles: each corner is matched to the arm-15 vertices at its position (within 1 micrometre, seam copies
        /// included), then the arm-15 triangle on those vertices is taken.</summary>
        public static MeshBin SubsetOf(MeshBin arm15, MeshBin other, double tol = 1e-6)
        {
            var P15 = Nd.Pts(arm15.P); var tree = new KdTree(P15); var op = Nd.Pts(other.P);
            var cands = new HashSet<int>[other.VC]; var lst = new List<int>();
            for (int v = 0; v < other.VC; v++) { tree.Radius(op[v], tol, lst); cands[v] = new HashSet<int>(lst); }
            var triOf = new List<int>[arm15.VC]; for (int v = 0; v < arm15.VC; v++) triOf[v] = new();
            for (int t = 0; t < arm15.TC; t++) for (int k = 0; k < 3; k++) triOf[arm15.T[t * 3 + k]].Add(t);
            var used = new bool[arm15.TC]; var tris = new List<int>();
            for (int t = 0; t < other.TC; t++)
            {
                var c0 = cands[other.T[t * 3]]; var c1 = cands[other.T[t * 3 + 1]]; var c2 = cands[other.T[t * 3 + 2]];
                int found = -1;
                foreach (int a in c0)
                {
                    foreach (int s in triOf[a])
                    {
                        if (used[s]) continue;
                        int x = arm15.T[s * 3], y = arm15.T[s * 3 + 1], z = arm15.T[s * 3 + 2];
                        bool ok = (c0.Contains(x) && c1.Contains(y) && c2.Contains(z)) || (c0.Contains(y) && c1.Contains(z) && c2.Contains(x)) || (c0.Contains(z) && c1.Contains(x) && c2.Contains(y));
                        if (ok) { found = s; break; }
                    }
                    if (found >= 0) break;
                }
                if (found < 0) continue;
                used[found] = true; tris.AddRange(new[] { arm15.T[found * 3], arm15.T[found * 3 + 1], arm15.T[found * 3 + 2] });
            }
            return arm15.WithTris(tris.ToArray());
        }
    }
}
