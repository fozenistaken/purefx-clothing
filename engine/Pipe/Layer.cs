namespace ArmFit.Pipe
{
    /// <summary>The undershirt as a smooth layer between the body and the top (method "layer" + "tent" + pose
    /// pass). The template keeps its own shape; each vertex's height over the skin is measured along the body normal;
    /// where the top's cloth lies closer than the shirt the shirt comes down to `gap` under it; the lowering is spread
    /// over the welded mesh; at the edges of openings the shirt rises to meet the cloth (tent); with the seen maps of a
    /// first fit (strict calm-pose map, loose all-pose map) hidden shirt that pokes sinks. Nothing is cut.
    /// Output: the template's layout with new positions (weights stay the template's; run WeightXfer afterwards).</summary>
    public static class ShirtLayer
    {
        /// <summary>Changes whenever fitted shirts come out different (layer, weights, trim or cut), so older ones are made again.</summary>
        public const string Version = "2";

        public sealed class Inputs
        {
            public MeshBin Top, Body, Template, Lowr, Head;
            public int[] CollarIds;
            public bool KeepCollar;
            public int[] SeenCalm, SeenAll;   // teefit SEENONLY maps of a first fit (2 ints per triangle) or null
            public double Gap = 0.005, Floor = -0.006;
            // highest tent (shirt raised to meet the cloth at the edges of an opening); null = OFF_TENT_MAX, 6 cm.
            // (tried 1.5 cm for button-ups against the belly bulge under open blazers: the shirt then sank behind the chest
            // skin and the V torso covered it; left at 6 cm unless OFF_TENT_MAX_BU is set)
            public double? TentMax;
            // highest tent below the chest (null = no extra limit). Button-ups: under an open blazer the 6 cm tent stood
            // the shirt 5 to 7 cm off the belly. Only the belly is limited: at the chest the lapels lie close and without the tent the shirt sank behind
            // the skin there. Full tent above BellyZ1, the limit below BellyZ0, smooth in between (template heights).
            public double? BellyTent; public double BellyZ0 = 0.30, BellyZ1 = 0.42;
        }

        static double E(string n, double d) => Nd.Env(n, d);

        public static MeshBin Run(Inputs a, out string info)
        {
            double gap = a.Gap, floor = a.Floor;
            int MAXI = Nd.EnvI("OFF_MAX", 4), AVGI = Nd.EnvI("OFF_AVG", 10);
            var TV = Nd.Pts(a.Top.P); var TT = a.Top.T; var BP = Nd.Pts(a.Body.P); var BT = a.Body.T;
            var SP = Nd.Pts(a.Template.P); var ST = a.Template.T; int vc = a.Template.VC; int stc = a.Template.TC;
            // body: dense samples with normals
            var (BS, BSN) = Nd.Dense(BP, BT, 0.006, Nd.VertexNormals(BP, BT)); var btree = new KdTree(BS);
            // top: dense samples; cloth more than OFF_TIGHT under the skin with more of the top's cloth over it is hidden fill
            var (TPall, TNall) = Nd.Dense(TV, TT, 0.003, Nd.VertexNormals(TV, TT));
            double tight = E("OFF_TIGHT", 0.002);
            var keepT = ShirtCheck.Cloth(TPall, TNall, new KdTree(TPall), BS, BSN, btree, tight);
            var TPo = TPall.Where((p, i) => keepT[i]).ToArray(); var ttree = new KdTree(TPo);
            // welded template
            var wl = new Welded(SP, ST); var inv = wl.Inv; int W = wl.NW;
            var NWn = new V3[W];
            for (int t = 0; t < stc; t++) { var fn = Nd.FaceNormalRaw(SP, ST, t); for (int k = 0; k < 3; k++) NWn[inv[ST[t * 3 + k]]] += fn; }
            var SN = new V3[vc]; for (int v = 0; v < vc; v++) SN[v] = NWn[inv[v]].Norm();
            // per shirt vertex: body point, body normal, height over the skin
            var bse = new V3[vc]; var nrm = new V3[vc]; var h_t = new double[vc];
            Nd.ParallelFor(vc, v => { var (j, _) = btree.Nearest(SP[v]); bse[v] = BS[j]; nrm[v] = BSN[j]; h_t[v] = (SP[v] - BS[j]).Dot(BSN[j]); });

            // from: per point start (in place of t0), deeper than t0
            double[] FirstHit(KdTree tree, V3[] pts, V3[] P0, V3[] Nn, double t0, double t1, double rad, double step = 0.002, double[] from = null)
            {
                var o = new double[P0.Length];
                Nd.ParallelFor(P0.Length, i =>
                {
                    o[i] = double.PositiveInfinity; double a = from?[i] ?? t0; int nsteps = (int)Math.Ceiling((t1 + 1e-9 - a) / step);
                    for (int s = 0; s < nsteps; s++)
                    {
                        double t = a + s * step;
                        var (j, _) = tree.Nearest(P0[i] + Nn[i] * t, rad);
                        if (j >= 0) { o[i] = Nd.Clip((pts[j] - P0[i]).Dot(Nn[i]), a, t1); break; }
                    }
                });
                return o;
            }
            double[] FirstTop(V3[] P0, V3[] Nn, double t0, double t1, double rad, double step = 0.002, double[] from = null) => FirstHit(ttree, TPo, P0, Nn, t0, t1, rad, step, from);
            // cloth is looked for down to OFF_FLOOR_COV under the skin (at least 3 cm under the vertex), as deep as covered
            // shirt may sink
            double fl_cov = E("OFF_FLOOR_COV", -0.03);
            var t_top = FirstTop(SP, SN, -0.03, 0.08, E("OFF_RAD", 0.005), from: h_t.Select(h => Math.Min(-0.03, fl_cov - h)).ToArray());
            var covd = t_top.Select(double.IsFinite).ToArray();
            var h_c = new double[vc]; for (int v = 0; v < vc; v++) h_c[v] = covd[v] ? h_t[v] + t_top[v] : double.PositiveInfinity;
            var torsoT = TV.Where(p => Math.Abs(p.X) < 0.12).ToArray(); double hem_z = torsoT.Length > 0 ? torsoT.Min(p => p.Z) : -1.0;
            // collar
            var cid = new bool[vc]; if (a.CollarIds != null) foreach (var i in a.CollarIds) cid[i] = true;
            bool anyC = cid.Any(x => x);
            double col_h = anyC ? ShirtTrim.Percentile(Enumerable.Range(0, vc).Where(v => cid[v]).Select(v => h_t[v]).ToArray(), 90) : 0.0;
            bool standing = col_h > E("OFF_STAND", 0.012);
            var flo = new double[vc]; for (int v = 0; v < vc; v++) flo[v] = covd[v] ? fl_cov : floor;
            var dcol = Enumerable.Repeat(double.PositiveInfinity, vc).ToArray(); var wn = new double[vc];
            KdTree ctree = null;
            if (anyC)
            {
                ctree = new KdTree(Enumerable.Range(0, vc).Where(v => cid[v]).Select(v => SP[v]).ToArray());
                double neckR = E("OFF_NECK_R", 0.04), neckF = E("OFF_NECK_FLOOR", 0.001);
                for (int v = 0; v < vc; v++)
                {
                    dcol[v] = ctree.Nearest(SP[v]).d;
                    double w = Nd.Smooth(Nd.Clip(1 - dcol[v] / neckR, 0, 1)); wn[v] = w;
                    flo[v] = flo[v] * (1 - w) + Math.Max(flo[v], neckF) * w;
                }
            }
            // second pass maps
            bool[] seenCalm = null;
            if (a.SeenCalm != null && a.SeenCalm.Length == 2 * stc)
            {
                seenCalm = new bool[W];
                for (int t = 0; t < stc; t++) if (a.SeenCalm[2 * t] >= 2) for (int k = 0; k < 3; k++) seenCalm[inv[ST[t * 3 + k]]] = true;
            }
            var src = new double[W]; Array.Fill(src, double.PositiveInfinity);
            for (int v = 0; v < vc; v++) if (!covd[v] && (seenCalm == null || seenCalm[inv[v]])) src[inv[v]] = 0;
            var dgeo = wl.MinPlus(src, e => wl.ELen[e]);
            var dopen = new double[vc]; for (int v = 0; v < vc; v++) dopen[v] = double.IsFinite(dgeo[inv[v]]) ? dgeo[inv[v]] : 1.0;
            double dhc = E("OFF_DEEP_HC", 0.015), deepAt = E("OFF_DEEP_AT", 0.07), deep = E("OFF_DEEP", 0.3), deepMax = E("OFF_DEEP_MAX", 0.015);
            var need = new double[vc];
            for (int v = 0; v < vc; v++)
            {
                double wdeep = double.IsFinite(h_c[v]) ? Nd.Clip((2 * dhc - h_c[v]) / dhc, 0, 1) : 0;
                double gap_v = gap + wdeep * Nd.Clip((dopen[v] - deepAt) * deep, 0, deepMax);
                need[v] = Math.Min(Math.Max(gap_v - t_top[v], 0.0), Math.Max(h_t[v] - flo[v], 0.0));
                if (double.IsNaN(need[v])) need[v] = 0;   // inf - inf never happens (t_top inf -> max(-inf,0) = 0)
            }
            // pose pass
            var nolift = new bool[vc]; var sinkExtra = new double[vc]; string poseInfo = "";
            if (seenCalm != null && a.SeenAll != null && a.SeenAll.Length == 2 * stc)
            {
                int pkPoke = Nd.EnvI("OFF_PK_POKE", 2);
                var pv = new bool[W];
                int nbt = 0;
                for (int t = 0; t < stc; t++)
                {
                    int x = ST[t * 3], y = ST[t * 3 + 1], z = ST[t * 3 + 2];
                    bool bt = a.SeenAll[2 * t + 1] >= pkPoke && a.SeenCalm[2 * t] < 2 && covd[x] && covd[y] && covd[z];
                    if (bt) { nbt++; pv[inv[x]] = pv[inv[y]] = pv[inv[z]] = true; }
                }
                for (int rr = 0; rr < Nd.EnvI("OFF_PK_RINGS", 2); rr++)
                {
                    var g = (bool[])pv.Clone();
                    for (int e = 0; e < wl.E0.Length; e++) if (pv[wl.E1[e]]) g[wl.E0[e]] = true;
                    for (int i = 0; i < W; i++) pv[i] = g[i] && !seenCalm[i];
                }
                double pkDeep = E("OFF_PK_DEEP", 0.02), pkSkin = E("OFF_PK_SKIN", 0.005);
                var exv = new double[vc];
                for (int v = 0; v < vc; v++)
                {
                    bool pk = pv[inv[v]] && covd[v] && wn[v] < 0.5;
                    double room = Math.Max(h_t[v] - flo[v], 0.0);
                    double tgt = Math.Min(Math.Max(gap + pkDeep - t_top[v], h_t[v] + pkSkin), room);
                    exv[v] = pk ? Math.Max(tgt - need[v], 0.0) : 0.0;
                }
                var ex = wl.MaxToW(exv, 0);
                var s0 = new double[W]; for (int i = 0; i < W; i++) s0[i] = seenCalm[i] ? 0 : double.PositiveInfinity;
                var dsn = wl.MinPlus(s0, e => wl.ELen[e]);
                double S0 = E("OFF_PK_S0", 0.005), S1 = E("OFF_PK_S1", 0.025);
                for (int rr = 0; rr < Nd.EnvI("OFF_PK_SPREAD", 2); rr++)
                {
                    var m = (double[])ex.Clone();
                    for (int e = 0; e < wl.E0.Length; e++) if (ex[wl.E1[e]] > m[wl.E0[e]]) m[wl.E0[e]] = ex[wl.E1[e]];
                    ex = m;
                }
                ex = wl.SpreadAvg(ex, 4);
                for (int i = 0; i < W; i++) ex[i] *= Nd.Smooth(Nd.Clip(((double.IsFinite(dsn[i]) ? dsn[i] : 1.0) - S0) / (S1 - S0), 0, 1));
                int nl = 0; double mx = 0;
                for (int v = 0; v < vc; v++) { sinkExtra[v] = covd[v] ? ex[inv[v]] : 0; nolift[v] = sinkExtra[v] > 0.0005; if (nolift[v]) nl++; mx = Math.Max(mx, sinkExtra[v]); }
                poseInfo = $" pose pass: {nbt} poking hidden triangles, {nl} vertices sunk, max {100 * mx:F1} cm;";
            }
            if (standing) for (int v = 0; v < vc; v++) if (cid[v]) need[v] = 0;
            // trousers: height of their surface over the skin under each shirt vertex
            var h_p = Enumerable.Repeat(double.NegativeInfinity, vc).ToArray();
            if (a.Lowr != null)
            {
                var (LPall, _) = Nd.Dense(Nd.Pts(a.Lowr.P), a.Lowr.T, 0.004);
                var LP = LPall.Where(p => p.Z > -0.25).ToArray(); var ltree = new KdTree(LP);
                int n = (int)Math.Ceiling((-0.0101 - 0.08) / -0.004);
                Nd.ParallelFor(vc, v =>
                {
                    for (int s = 0; s < n; s++)
                    {
                        double t = 0.08 - 0.004 * s;
                        var (j, _) = ltree.Nearest(bse[v] + nrm[v] * t, 0.012);
                        if (j >= 0) { h_p[v] = Nd.Clip((LP[j] - bse[v]).Dot(nrm[v]), -0.01, 0.08); break; }
                    }
                });
            }
            var needCloth = (double[])need.Clone();   // what each vertex's own cloth asks for, before the ramp spreads it
            // ramp: next to shirt that had to come down the shirt rises at most OFF_SLOPE per metre along the mesh
            double slope = E("OFF_SLOPE", 0.15);
            var hv = new double[vc]; for (int v = 0; v < vc; v++) hv[v] = need[v] > 0.0005 ? Math.Max(h_t[v] - need[v], floor) : double.PositiveInfinity;
            var hgt = wl.MinPlus(wl.MinToW(hv), e => slope * wl.ELen[e]);
            for (int v = 0; v < vc; v++)
            {
                double ramp = Math.Max(h_t[v] - hgt[inv[v]], 0.0); if (standing && cid[v]) ramp = 0;
                need[v] = Math.Max(need[v], Math.Min(ramp, Math.Max(h_t[v] - flo[v], 0.0)) * (1 - wn[v]));
            }
            var lift = new double[vc]; for (int v = 0; v < vc; v++) lift[v] = Math.Min(Math.Max((h_p[v] + 0.004) - (h_t[v] - need[v]), 0.0), 0.02);
            var rW = wl.SpreadAvg(wl.SpreadMax(need, MAXI), AVGI);
            var r = new double[vc];
            for (int v = 0; v < vc; v++)
            {
                double rv = rW[inv[v]]; rv = Math.Max(need[v] + (rv - need[v]) * (1 - wn[v]), need[v]);
                r[v] = Math.Min(rv + sinkExtra[v], Math.Max(Math.Max(h_t[v] - flo[v], 0.0), rv));
            }
            // the shirt keeps the template's shape wherever the cloth leaves it room: a vertex sinks only as far as its own
            // cloth (and the pose pass) asks, plus OFF_ROOM_SLACK for a smooth surface. Shirt the top leaves open sinks
            // only at the edge of the opening, gone OFF_OPEN_BAND into it. Unlimited, the ramp and the spreading carried
            // the lowering of tight places (sides, shoulders) over the chest and stomach: 1 to 2.5 cm in where the cloth had
            // 2 cm of room, a sunken chest in every open top (owner, 2026-12-06: "stomach-chest push-ins")
            double openBand = E("OFF_OPEN_BAND", 0.04), slack = E("OFF_ROOM_SLACK", 0.004);
            if (openBand > 0)
            {
                var sc = new double[W]; Array.Fill(sc, double.PositiveInfinity);
                for (int v = 0; v < vc; v++) if (covd[v]) sc[inv[v]] = 0;
                var dcov = wl.MinPlus(sc, e => wl.ELen[e]);
                var cap = new double[vc];
                for (int v = 0; v < vc; v++)
                {
                    if (covd[v]) cap[v] = needCloth[v] + sinkExtra[v] + slack;
                    else
                    {
                        double d = double.IsFinite(dcov[inv[v]]) ? dcov[inv[v]] : openBand;
                        cap[v] = r[v] * (1 - Nd.Smooth(Nd.Clip(d / openBand, 0, 1)));
                    }
                }
                // a smooth limit: vertex by vertex it folded the surface (dark blotches where the inside showed)
                var capW = wl.SpreadAvg(wl.MaxToW(cap, 0), Nd.EnvI("OFF_ROOM_AVG", 8));
                for (int v = 0; v < vc; v++)
                {
                    if (wn[v] > 0) continue;   // the collar ring keeps its own rules
                    double keep = Math.Max(capW[inv[v]], covd[v] ? needCloth[v] + sinkExtra[v] : 0);
                    r[v] = Math.Min(r[v], keep);
                }
            }
            // tent
            double tentMax = a.TentMax ?? E("OFF_TENT_MAX", 0.06), tentSl = E("OFF_TENT_SLOPE", 0.35), tentIn = E("OFF_TENT_IN", 0.5), tentSli = E("OFF_TENT_SLOPE_IN", 1.0);
            double tw0 = E("OFF_TENT_W0", 0.02), tw1 = E("OFF_TENT_W1", 0.06);
            var Ft = new double[vc]; var FtRide = new double[vc]; var room_ = new double[vc];
            if (tentMax > 0)
            {
                var Lv = new double[vc];
                for (int v = 0; v < vc; v++)
                {
                    room_[v] = covd[v] ? t_top[v] + r[v] : 0;
                    double wi = Nd.Smooth(Nd.Clip((tw1 - dopen[v]) / (tw1 - tw0), 0, 1));
                    Lv[v] = covd[v] && !nolift[v] ? Nd.Clip(room_[v] - (gap + tentIn * dopen[v]), 0, tentMax) * wi : 0;
                }
                var F = wl.MaxToW(Lv, 0);
                var covw = new bool[W]; for (int v = 0; v < vc; v++) if (covd[v]) covw[inv[v]] = true;
                F = wl.MaxMinus(F, e => (covw[wl.E0[e]] ? tentSli : tentSl) * wl.ELen[e]);
                F = wl.SpreadAvg(F, Nd.EnvI("OFF_TENT_AVG", 16));
                double tn0 = E("OFF_TENT_N0", 0.03), tn1 = E("OFF_TENT_N1", 0.10);
                var dct = dcol;
                if (standing)
                {
                    double zmax = Enumerable.Range(0, vc).Where(v => cid[v]).Max(v => SP[v].Z), band = E("OFF_TENT_BAND", 0.035);
                    var bt = new KdTree(Enumerable.Range(0, vc).Where(v => cid[v] && SP[v].Z > zmax - band).Select(v => SP[v]).ToArray());
                    dct = new double[vc]; for (int v = 0; v < vc; v++) dct[v] = bt.Nearest(SP[v]).d;
                    tn0 = E("OFF_TENT_N0S", 0.04); tn1 = E("OFF_TENT_N1S", 0.14);
                }
                for (int v = 0; v < vc; v++)
                {
                    double wz = Nd.Smooth(Nd.Clip((SP[v].Z - (hem_z + 0.02)) / 0.10, 0, 1));
                    double wnt = Nd.Smooth(Nd.Clip((dct[v] - tn0) / (tn1 - tn0), 0, 1));
                    Ft[v] = nolift[v] ? 0 : F[inv[v]] * wnt * wz;
                }
                if (standing)
                {
                    var nc = Enumerable.Range(0, vc).Where(v => !cid[v]).ToArray(); var nct = new KdTree(nc.Select(v => SP[v]).ToArray());
                    for (int v = 0; v < vc; v++) if (cid[v]) { var (ii, _) = nct.KNearest(SP[v], 4); FtRide[v] = ii.Average(j => Ft[nc[j]]); }
                }
                for (int v = 0; v < vc; v++) if (covd[v]) Ft[v] = Math.Min(Ft[v], Math.Max(room_[v] - 0.004, 0.0));
                if (a.BellyTent is double cap)
                    for (int v = 0; v < vc; v++)
                    {
                        double w = Nd.Smooth(Nd.Clip((SP[v].Z - a.BellyZ0) / (a.BellyZ1 - a.BellyZ0), 0, 1));
                        Ft[v] = Math.Min(Ft[v], cap + (tentMax - cap) * w);
                    }
                if (standing) for (int v = 0; v < vc; v++) if (cid[v]) Ft[v] = 0;
            }
            var lW = wl.SpreadAvg(wl.SpreadMax(lift, 0), 3);
            var l = new double[vc]; for (int v = 0; v < vc; v++) l[v] = Math.Max(lW[inv[v]], lift[v]) + Ft[v];
            // vector smoothing on the welded mesh
            var Dw = new V3[W];
            for (int v = 0; v < vc; v++) Dw[inv[v]] += nrm[v] * (l[v] - r[v]);
            for (int i = 0; i < W; i++) Dw[i] = Dw[i] * (1.0 / wl.Count[i]);
            for (int it = 0; it < Nd.EnvI("OFF_VEC", 6); it++)
            {
                var acc = new V3[W]; for (int e = 0; e < wl.E0.Length; e++) acc[wl.E0[e]] += Dw[wl.E1[e]];
                for (int i = 0; i < W; i++) Dw[i] = (Dw[i] + acc[i]) * (1.0 / wl.Deg[i]);
            }
            var P = new V3[vc];
            for (int v = 0; v < vc; v++)
            {
                var D2 = Dw[inv[v]]; double along = D2.Dot(nrm[v]), lim = -r[v] + l[v];
                if (along > lim && r[v] > l[v]) D2 += nrm[v] * (Math.Min(along, lim) - along);
                P[v] = SP[v] + D2;
            }
            // trousers, hard
            if (h_p.Any(double.IsFinite))
            {
                for (int it = 0; it < 4; it++)
                {
                    var cor = new double[vc];
                    for (int v = 0; v < vc; v++)
                    {
                        double hn = (P[v] - bse[v]).Dot(nrm[v]); double c = Math.Max(h_p[v] + 0.004 - hn, 0.0);
                        cor[v] = Math.Min(c, Math.Max((double.IsFinite(h_c[v]) ? h_c[v] - 0.002 : double.PositiveInfinity) - hn, 0.0));
                    }
                    var cw = wl.MaxToW(cor, 0);
                    if (it < 3)
                        for (int k = 0; k < 2; k++)
                        {
                            var acc = new double[W]; for (int e = 0; e < wl.E0.Length; e++) acc[wl.E0[e]] += cw[wl.E1[e]];
                            for (int i = 0; i < W; i++) cw[i] = Math.Max(cw[i], (cw[i] + acc[i]) / wl.Deg[i]);
                        }
                    for (int v = 0; v < vc; v++) P[v] += nrm[v] * cw[inv[v]];
                }
            }
            // lifted shirt never closer than 2 mm under the cloth
            var li = Enumerable.Range(0, vc).Where(v => Ft[v] > 0.0005).ToArray();
            if (li.Length > 0)
                for (int it = 0; it < 2; it++)
                {
                    var t2 = FirstTop(li.Select(v => P[v]).ToArray(), li.Select(v => SN[v]).ToArray(), -0.012, 0.012, 0.004, 0.001);
                    bool any = false;
                    for (int k = 0; k < li.Length; k++) if (double.IsFinite(t2[k]) && t2[k] < 0.002) { P[li[k]] -= nrm[li[k]] * (0.004 - t2[k]); any = true; }
                    if (!any) break;
                }
            string hug = "";
            if (a.KeepCollar && anyC)
                for (int v = 0; v < vc; v++) { double w = cid[v] ? 1 : Nd.Smooth(Nd.Clip((0.18 - dcol[v]) / 0.16, 0, 1)); P[v] = SP[v] * w + P[v] * (1 - w); }
            else if (standing)
            {
                const int NBIN = 72;
                double ax = 0, ay = 0; int nc = 0; for (int v = 0; v < vc; v++) if (cid[v]) { ax += SP[v].X; ay += SP[v].Y; nc++; }
                ax /= nc; ay /= nc;
                var ang = new double[vc]; var ab = new int[vc];
                for (int v = 0; v < vc; v++) { ang[v] = Math.Atan2(SP[v].Y - ay, SP[v].X - ax); ab[v] = Mod((int)((ang[v] + Math.PI) / (2 * Math.PI) * NBIN), NBIN); }
                var cw_ = new bool[W]; for (int v = 0; v < vc; v++) if (cid[v]) cw_[inv[v]] = true;
                var nbw = new bool[W]; for (int e = 0; e < wl.E0.Length; e++) if (cw_[wl.E1[e]]) nbw[wl.E0[e]] = true;
                var ring = Enumerable.Range(0, vc).Where(v => nbw[inv[v]] && !cw_[inv[v]] && !cid[v]).ToArray();
                var tab = new V3[NBIN]; var cnt = new int[NBIN];
                foreach (var v in ring) { tab[ab[v]] += P[v] - SP[v] - nrm[v] * Ft[v]; cnt[ab[v]]++; }
                var ok = Enumerable.Range(0, NBIN).Where(i => cnt[i] > 0).ToArray();
                for (int i = 0; i < NBIN; i++) if (cnt[i] > 0) tab[i] = tab[i] * (1.0 / cnt[i]);
                var xs = ShirtTrim.PeriodicInterp(tab.Select(q => q.X).ToArray(), ok, NBIN); var ys = ShirtTrim.PeriodicInterp(tab.Select(q => q.Y).ToArray(), ok, NBIN); var zs = ShirtTrim.PeriodicInterp(tab.Select(q => q.Z).ToArray(), ok, NBIN);
                for (int i = 0; i < NBIN; i++) tab[i] = new V3(xs[i], ys[i], zs[i]);
                for (int s = 0; s < 3; s++) { var nt = new V3[NBIN]; for (int i = 0; i < NBIN; i++) nt[i] = (tab[Mod(i - 1, NBIN)] + tab[i] + tab[Mod(i + 1, NBIN)]) * (1 / 3.0); tab = nt; }
                for (int v = 0; v < vc; v++)
                {
                    if (!cid[v]) continue;
                    double f = (ang[v] + Math.PI) / (2 * Math.PI) * NBIN - 0.5; int i0 = (int)Math.Floor(f); double fr = f - i0;
                    P[v] = SP[v] + tab[Mod(i0, NBIN)] * (1 - fr) + tab[Mod(i0 + 1, NBIN)] * fr + nrm[v] * FtRide[v];
                }
                // hug: collar drawn toward the neck axis where it stands in or outside the top's own collar
                var skin = new List<V3>(BS);
                if (a.Head != null)
                {
                    var HV = Nd.Pts(a.Head.P); var (HS, _) = Nd.Dense(HV, a.Head.T, 0.004); double hz = HV.Min(p => p.Z);
                    skin.AddRange(HS.Where(p => p.Z < hz + 0.12));
                }
                var skinP = skin.ToArray(); var stree = new KdTree(skinP);
                var rdir = new V3[vc]; for (int v = 0; v < vc; v++) rdir[v] = new V3(Math.Cos(ang[v]), Math.Sin(ang[v]), 0);
                var ci = Enumerable.Range(0, vc).Where(v => cid[v]).ToArray();
                var tin = FirstTop(ci.Select(v => P[v]).ToArray(), ci.Select(v => -rdir[v]).ToArray(), -0.004, 0.05, 0.005);
                var pkv = new double[vc]; for (int k = 0; k < ci.Length; k++) pkv[ci[k]] = double.IsFinite(tin[k]) ? tin[k] + gap : 0;
                var amtW = wl.SpreadAvg(wl.SpreadMax(pkv, 2), 6);
                var mv = Enumerable.Range(0, vc).Where(v => Math.Max(amtW[inv[v]], pkv[v]) > 0.0003).ToArray();
                if (mv.Length > 0)
                {
                    var room = FirstHit(stree, skinP, mv.Select(v => P[v]).ToArray(), mv.Select(v => -rdir[v]).ToArray(), 0.0, 0.06, 0.004);
                    double hugIn = E("OFF_HUG_IN", 0.025), amax = 0;
                    for (int k = 0; k < mv.Length; k++)
                    {
                        int v = mv[k]; double amt = Math.Max(amtW[inv[v]], pkv[v]);
                        double a_ = Math.Min(amt, Math.Max((double.IsFinite(room[k]) ? room[k] : 0.06) + hugIn, 0.0));
                        P[v] -= rdir[v] * a_; amax = Math.Max(amax, a_);
                    }
                    hug = $" collar hug {mv.Length} verts, max {100 * amax:F1} cm";
                }
            }
            wl.WeldPositions(P);
            info = $"lifted over trousers {l.Count(x => x > 0.0005)}, lowered {r.Count(x => x > 0.0005)} of {vc}, max {100 * r.Max():F1} cm, tent on {Ft.Count(x => x > 0.0005)} max {100 * Ft.Max():F1} cm, top points {TPo.Length}, {(standing ? "standing" : "flat")} collar ({1000 * col_h:F1} mm);{poseInfo}{hug}";
            return new MeshBin { VC = vc, P = Nd.Flat(P), I = a.Template.I, W = a.Template.W, T = a.Template.T };
        }

        static int Mod(int a, int n) => ((a % n) + n) % n;
    }
}
