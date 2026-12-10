namespace ArmFit.Pipe
{
    /// <summary>Trims a layer shirt: the hem is cut at the top's
    /// lower edge only where the top is closed all round, front included; the collar is cut at the top's upper edge only
    /// when the top is also closed at the front of the neck (crew neck); T-shirts (neckClearance) stay 2 mm outside a
    /// smoothed envelope of the head's neck; seam copies are welded.</summary>
    public static class ShirtTrim
    {
        public static MeshBin Run(MeshBin top, MeshBin shirt, MeshBin template, MeshBin head, bool neckClearance, double hem = 0.03, double neck = 0.005, bool tuck = false, double? waist = null)
        {
            var TV = Nd.Pts(top.P).Select(p => new V3((float)p.X, (float)p.Y, (float)p.Z)).ToArray(); var TT = top.T;
            var SP = Nd.Pts(shirt.P).Select(p => new V3((float)p.X, (float)p.Y, (float)p.Z)).ToArray(); var ST = shirt.T; int vc = shirt.VC;
            // top samples, one per 6 mm cell
            var uv = new[] { (1 / 3.0, 1 / 3.0), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2), (0.45, 0.45), (0.1, 0.45), (0.45, 0.1) };
            var raw = Nd.Samples(TV, TT, uv).Select(p => new V3((float)p.X, (float)p.Y, (float)p.Z)).ToList();
            var TP = Nd.Dedupe(raw, null, 0.006).pts;
            const int NB = 24; const double cx = 0.0, cy = 0.01;
            int Az(V3 p) { int b = (int)((Math.Atan2(p.Y - cy, p.X - cx) + Math.PI) / (2 * Math.PI) * NB); return ((b % NB) + NB) % NB; }
            // covered: top surface on the horizontal line out from the axis through the point (3 cm inside .. 15 cm out), within 1.5 cm
            var grid2 = new KdTree(TP);
            bool Covered(V3 p, double back = 0.03)
            {
                double dx = p.X - cx, dy = p.Y - cy, l = Math.Sqrt(dx * dx + dy * dy) + 1e-9; dx /= l; dy /= l;
                // candidates: points within reach of the segment
                var mid = new V3(p.X + dx * (0.15 - back) / 2, p.Y + dy * (0.15 - back) / 2, p.Z);
                var lst = new List<int>(); grid2.Radius(mid, (0.15 + back) / 2 + 0.016, lst);
                foreach (int i in lst)
                {
                    var rel = TP[i] - p; double along = rel.X * dx + rel.Y * dy; double perp2 = rel.Dot(rel) - along * along;
                    if (along > -back && along < 0.15 && perp2 < 0.015 * 0.015) return true;
                }
                return false;
            }
            var tp = TP.Where(q => Math.Abs(q.X) < 0.20 && q.Z > -0.25 && q.Z < 0.70).ToArray(); var tb = tp.Select(Az).ToArray();
            var torsoV = SP.Select(q => Math.Abs(q.X) < 0.20).ToArray();
            var mid_ = Enumerable.Range(0, vc).Select(v => torsoV[v] && SP[v].Z > 0.12 && SP[v].Z < 0.42).ToArray();
            var mb = SP.Select(Az).ToArray();
            var cov = new bool[vc]; Nd.ParallelFor(vc, v => { if (mid_[v]) cov[v] = Covered(SP[v]); });
            var closed = new bool[NB];
            for (int i = 0; i < NB; i++)
            {
                int n = 0, c = 0; for (int v = 0; v < vc; v++) if (mid_[v] && mb[v] == i) { n++; if (cov[v]) c++; }
                if (n >= 10) closed[i] = c / (double)n > 0.9;
            }
            var lo = Enumerable.Repeat(double.NegativeInfinity, NB).ToArray(); var hi = Enumerable.Repeat(double.PositiveInfinity, NB).ToArray();
            // closed just above the top's own lower edge (hip height): a top whose armpits are open at chest height still
            // closes at its waistband on the sides, and the shirt must end there instead of hanging out under the band
            var edge = new double[NB]; var atHem = new bool[NB]; double band = Nd.Env("TRIM_HEM_BAND", 0.08);
            for (int i = 0; i < NB; i++)
            {
                var nb = new[] { (i - 1 + NB) % NB, i, (i + 1) % NB };
                var z = tp.Where((q, k) => nb.Contains(tb[k])).Select(q => q.Z).ToArray();
                if (z.Length <= 40) { edge[i] = double.NaN; continue; }
                edge[i] = Percentile(z, 3);
                if (nb.All(k => closed[k])) hi[i] = Percentile(z, 99.5) - neck;
                int n = 0, c = 0;
                for (int v = 0; v < vc; v++)
                    if (torsoV[v] && mb[v] == i && SP[v].Z > edge[i] + hem && SP[v].Z < edge[i] + hem + band) { n++; if (Covered(SP[v])) c++; }
                atHem[i] = n >= 10 && c / (double)n > 0.9;
            }
            for (int i = 0; i < NB; i++)
            {
                var nb = new[] { (i - 1 + NB) % NB, i, (i + 1) % NB };
                if (!double.IsNaN(edge[i]) && (nb.All(k => closed[k]) || nb.All(k => atHem[k]))) lo[i] = edge[i] + hem;
            }
            var front = Enumerable.Range(0, NB).Where(i => Math.Abs(((i + 0.5) / NB * 2 * Math.PI - Math.PI) - (-Math.PI / 2)) < Math.PI / 8).ToArray();
            bool closedFront = front.All(i => closed[i]);
            // open at the front: the hem stays whole (the shirt hangs under the top), except for tops whose own model is
            // tucked into the trousers (pipeline setting "tuck"): there the shirt is tucked in
            // too, ending 3 cm under the freemode trousers' waistband (z 0.084).
            if (!closedFront) Array.Fill(lo, tuck ? Nd.Env("TRIM_TUCK_Z", 0.055) : double.NegativeInfinity);
            if (waist is double bare) for (int i = 0; i < NB; i++) if (lo[i] > bare) lo[i] = double.NegativeInfinity;
            var neckpts = Enumerable.Range(0, vc).Where(v => torsoV[v] && SP[v].Z > 0.40 && SP[v].Z < 0.50 && front.Contains(mb[v])).ToArray();
            bool closedNeck = neckpts.Length >= 10 && neckpts.Count(v => Covered(SP[v])) / (double)neckpts.Length > 0.9;
            if (!closedNeck) Array.Fill(hi, double.PositiveInfinity);
            var keep = new List<int>(); int dropped = 0;
            for (int t = 0; t < shirt.TC; t++)
            {
                var c = (SP[ST[t * 3]] + SP[ST[t * 3 + 1]] + SP[ST[t * 3 + 2]]) * (1 / 3.0);
                // numpy: mean in float32
                var cf = new V3((float)(((float)SP[ST[t * 3]].X + (float)SP[ST[t * 3 + 1]].X + (float)SP[ST[t * 3 + 2]].X) / 3f), (float)(((float)SP[ST[t * 3]].Y + (float)SP[ST[t * 3 + 1]].Y + (float)SP[ST[t * 3 + 2]].Y) / 3f), (float)(((float)SP[ST[t * 3]].Z + (float)SP[ST[t * 3 + 1]].Z + (float)SP[ST[t * 3 + 2]].Z) / 3f));
                int bi = Az(cf); bool torso = Math.Abs(cf.X) < 0.20;
                if (torso && (cf.Z < lo[bi] || cf.Z > hi[bi])) { dropped++; continue; }
                keep.Add(ST[t * 3]); keep.Add(ST[t * 3 + 1]); keep.Add(ST[t * 3 + 2]);
            }
            var P2 = (V3[])SP.Clone();
            int pushed = 0;
            if (neckClearance && head != null)
            {
                var HP = Nd.Pts(head.P).Select(p => new V3((float)p.X, (float)p.Y, (float)p.Z)).ToArray();
                var HS = Nd.Samples(HP, head.T, new[] { (1 / 3.0, 1 / 3.0), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2) });
                double hz0 = HP.Min(p => p.Z); var hs = HS.Where(p => p.Z < hz0 + 0.08).ToArray();
                var low = hs.Where(p => p.Z < hz0 + 0.03).ToArray(); double hx = low.Average(p => p.X), hy = low.Average(p => p.Y);
                const int NAB = 48; const double ZS = 0.004; int nz = (int)(0.08 / ZS) + 1;
                var RG = new double[nz, NAB];
                foreach (var p in hs)
                {
                    double r = Math.Sqrt((p.X - hx) * (p.X - hx) + (p.Y - hy) * (p.Y - hy)); double a = Math.Atan2(p.Y - hy, p.X - hx);
                    int ab = (((int)((a + Math.PI) / (2 * Math.PI) * NAB)) % NAB + NAB) % NAB; int zb = Math.Clamp((int)((p.Z - hz0) / ZS), 0, nz - 1);
                    if (r > RG[zb, ab]) RG[zb, ab] = r;
                }
                for (int zi = 0; zi < nz; zi++)
                {
                    var row = new double[NAB]; for (int k = 0; k < NAB; k++) row[k] = RG[zi, k];
                    var ok = Enumerable.Range(0, NAB).Where(k => row[k] > 0).ToArray();
                    if (ok.Length < NAB / 2) { for (int k = 0; k < NAB; k++) RG[zi, k] = 0; continue; }
                    row = PeriodicInterp(row, ok, NAB);
                    var mx = new double[NAB]; for (int k = 0; k < NAB; k++) { double m = double.MinValue; for (int t = -2; t <= 2; t++) m = Math.Max(m, row[((k + t) % NAB + NAB) % NAB]); mx[k] = m; }
                    for (int k = 0; k < NAB; k++) { double s = 0; for (int t = -2; t <= 2; t++) s += mx[((k + t) % NAB + NAB) % NAB]; RG[zi, k] = s / 5; }
                }
                for (int zi = 1; zi < nz; zi++) for (int k = 0; k < NAB; k++) if (RG[zi, k] > 0) RG[zi, k] = Math.Max(RG[zi, k], 0.5 * RG[zi, k] + 0.5 * RG[zi - 1, k]);
                double G(int zz, int aa) => RG[Math.Clamp(zz, 0, nz - 1), ((aa % NAB) + NAB) % NAB];
                for (int v = 0; v < vc; v++)
                {
                    var q = P2[v]; double r = Math.Sqrt((q.X - hx) * (q.X - hx) + (q.Y - hy) * (q.Y - hy));
                    if (!(q.Z > hz0 - 0.003 && q.Z < hz0 + 0.08 && r < 0.13)) continue;
                    double a_ = Math.Atan2(q.Y - hy, q.X - hx); double af = (a_ + Math.PI) / (2 * Math.PI) * NAB - 0.5; int a0 = (int)Math.Floor(af); double fa = af - a0;
                    double zf = Nd.Clip((q.Z - hz0) / ZS - 0.5, 0, nz - 1.001); int z0 = (int)Math.Floor(zf); double fz = zf - z0;
                    double rh = (G(z0, a0) * (1 - fa) + G(z0, a0 + 1) * fa) * (1 - fz) + (G(z0 + 1, a0) * (1 - fa) + G(z0 + 1, a0 + 1) * fa) * fz;
                    if (rh > 0 && r < rh + 0.002) { double f = (rh + 0.002) / Math.Max(r, 1e-6); P2[v] = new V3(hx + (q.X - hx) * f, hy + (q.Y - hy) * f, q.Z); pushed++; }
                }
            }
            // weld seam copies on the template's positions
            var TPL = Nd.Pts(template.P).Select(p => new V3((float)p.X, (float)p.Y, (float)p.Z)).ToArray();
            if (template.VC == vc)
            {
                var w = new Welded(TPL, template.T);
                var acc = new V3[w.NW]; for (int v = 0; v < vc; v++) acc[w.Inv[v]] += P2[v];
                for (int v = 0; v < vc; v++) if (w.Count[w.Inv[v]] > 1) P2[v] = acc[w.Inv[v]] * (1.0 / w.Count[w.Inv[v]]);
            }
            Console.WriteLine($"trim: {(closedNeck ? "closed" : "open")} neck, closed dirs {closed.Count(x => x)}, closed at the hem {atHem.Count(x => x)}, dropped {dropped}, neck clearance {pushed}");
            return new MeshBin { VC = vc, P = Nd.Flat(P2), I = shirt.I, W = shirt.W, T = keep.ToArray() };
        }

        public static double Percentile(double[] a, double q)
        {
            var s = a.OrderBy(x => x).ToArray(); if (s.Length == 0) return double.NaN;
            double pos = (s.Length - 1) * q / 100.0; int i = (int)Math.Floor(pos); double f = pos - i;
            return i + 1 < s.Length ? s[i] * (1 - f) + s[i + 1] * f : s[i];
        }

        /// <summary>numpy.interp(idx, idx[ok], row[ok], period=n).</summary>
        public static double[] PeriodicInterp(double[] row, int[] ok, int n)
        {
            var r = new double[n]; int m = ok.Length;
            for (int k = 0; k < n; k++)
            {
                int j = Array.BinarySearch(ok, k);
                if (j >= 0) { r[k] = row[ok[j]]; continue; }
                j = ~j; int a = j == 0 ? ok[m - 1] - n : ok[j - 1], b = j == m ? ok[0] + n : ok[j];
                double ya = row[((a % n) + n) % n], yb = row[((b % n) + n) % n];
                r[k] = ya + (yb - ya) * (k - a) / (double)(b - a);
            }
            return r;
        }
    }
}
