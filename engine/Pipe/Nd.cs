// Shared numeric helpers for the shirt pipeline: viewer-mesh IO, a 3D k-d tree,
// welding of seam copies, triangle sampling and graph propagation on the welded mesh.
using System.Collections.Concurrent;

namespace ArmFit.Pipe
{
    /// <summary>Viewer mesh (.bin): uint32 vertex count, uint32 index count, float32 P[3n], uint8 bone[4n], uint8 weight[4n], uint32 tris.</summary>
    public sealed class MeshBin
    {
        public int VC;
        public double[] P;   // 3 * VC
        public byte[] I;     // 4 * VC
        public byte[] W;     // 4 * VC
        public int[] T;      // 3 * TC
        public int TC => T.Length / 3;

        public static MeshBin Load(string f)
        {
            var b = File.ReadAllBytes(f);
            int vc = (int)BitConverter.ToUInt32(b, 0), ic = (int)BitConverter.ToUInt32(b, 4);
            var m = new MeshBin { VC = vc, P = new double[vc * 3], I = new byte[vc * 4], W = new byte[vc * 4], T = new int[ic] };
            for (int i = 0; i < vc * 3; i++) m.P[i] = BitConverter.ToSingle(b, 8 + 4 * i);
            Buffer.BlockCopy(b, 8 + 12 * vc, m.I, 0, vc * 4);
            Buffer.BlockCopy(b, 8 + 16 * vc, m.W, 0, vc * 4);
            for (int i = 0; i < ic; i++) m.T[i] = (int)BitConverter.ToUInt32(b, 8 + 20 * vc + 4 * i);
            return m;
        }

        public void Save(string f)
        {
            var b = new byte[8 + 20 * VC + 4 * T.Length];
            BitConverter.GetBytes((uint)VC).CopyTo(b, 0); BitConverter.GetBytes((uint)T.Length).CopyTo(b, 4);
            for (int i = 0; i < VC * 3; i++) BitConverter.GetBytes((float)P[i]).CopyTo(b, 8 + 4 * i);
            Buffer.BlockCopy(I, 0, b, 8 + 12 * VC, VC * 4);
            Buffer.BlockCopy(W, 0, b, 8 + 16 * VC, VC * 4);
            for (int i = 0; i < T.Length; i++) BitConverter.GetBytes((uint)T[i]).CopyTo(b, 8 + 20 * VC + 4 * i);
            var dir = Path.GetDirectoryName(Path.GetFullPath(f)); if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            SafeFile.WriteAllBytes(f, b);
        }

        public MeshBin Copy() => new MeshBin { VC = VC, P = (double[])P.Clone(), I = (byte[])I.Clone(), W = (byte[])W.Clone(), T = (int[])T.Clone() };

        /// <summary>Mesh with the same vertices and only the given triangles.</summary>
        public MeshBin WithTris(int[] tris) => new MeshBin { VC = VC, P = P, I = I, W = W, T = tris };

        public static MeshBin Merge(params MeshBin[] ms)
        {
            int vc = ms.Sum(m => m.VC), ic = ms.Sum(m => m.T.Length);
            var r = new MeshBin { VC = vc, P = new double[vc * 3], I = new byte[vc * 4], W = new byte[vc * 4], T = new int[ic] };
            int vb = 0, tb = 0;
            foreach (var m in ms)
            {
                Array.Copy(m.P, 0, r.P, vb * 3, m.VC * 3); Array.Copy(m.I, 0, r.I, vb * 4, m.VC * 4); Array.Copy(m.W, 0, r.W, vb * 4, m.VC * 4);
                for (int i = 0; i < m.T.Length; i++) r.T[tb + i] = m.T[i] + vb;
                vb += m.VC; tb += m.T.Length;
            }
            return r;
        }
    }

    public struct V3
    {
        public double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
        public static V3 operator *(double s, V3 a) => new(a.X * s, a.Y * s, a.Z * s);
        public static V3 operator -(V3 a) => new(-a.X, -a.Y, -a.Z);
        public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public V3 Cross(V3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public double Len => Math.Sqrt(X * X + Y * Y + Z * Z);
        public V3 Norm(double eps = 1e-12) { double l = Len + eps; return new V3(X / l, Y / l, Z / l); }
        public override string ToString() => $"({X:F4},{Y:F4},{Z:F4})";
    }

    /// <summary>Point arrays as V3[] plus helpers.</summary>
    public static class Nd
    {
        public static V3[] Pts(double[] p) { var r = new V3[p.Length / 3]; for (int i = 0; i < r.Length; i++) r[i] = new V3(p[i * 3], p[i * 3 + 1], p[i * 3 + 2]); return r; }
        public static double[] Flat(V3[] p) { var r = new double[p.Length * 3]; for (int i = 0; i < p.Length; i++) { r[i * 3] = p[i].X; r[i * 3 + 1] = p[i].Y; r[i * 3 + 2] = p[i].Z; } return r; }
        public static double Env(string name, double def) => double.TryParse(Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : def;
        public static int EnvI(string name, int def) => int.TryParse(Environment.GetEnvironmentVariable(name), out var v) ? v : def;
        public static double Smooth(double w) => w * w * (3 - 2 * w);
        public static double Clip(double v, double a, double b) => v < a ? a : v > b ? b : v;

        /// <summary>Area-weighted vertex normals (sum of unnormalised face normals).</summary>
        public static V3[] VertexNormals(V3[] P, int[] T)
        {
            var N = new V3[P.Length];
            for (int t = 0; t < T.Length / 3; t++)
            {
                int a = T[t * 3], b = T[t * 3 + 1], c = T[t * 3 + 2];
                var fn = (P[b] - P[a]).Cross(P[c] - P[a]);
                N[a] += fn; N[b] += fn; N[c] += fn;
            }
            for (int i = 0; i < N.Length; i++) N[i] = N[i].Norm();
            return N;
        }

        public static V3 FaceNormalRaw(V3[] P, int[] T, int t) => (P[T[t * 3 + 1]] - P[T[t * 3]]).Cross(P[T[t * 3 + 2]] - P[T[t * 3]]);

        /// <summary>Points every `step` over every triangle (barycentric grid, k = ceil(longest edge / step) clipped to 1..maxK),
        /// plus the vertices; then one point per (step * cell) cube, the first in input order. With normals: interpolated and
        /// normalised.</summary>
        public static (V3[] pts, V3[] nrm) Dense(V3[] V, int[] T, double step, V3[] N = null, int maxK = 48, double cell = 0.8)
        {
            var outP = new List<V3>(V.Length * 4); var outN = N != null ? new List<V3>(V.Length * 4) : null;
            outP.AddRange(V); if (N != null) outN.AddRange(N);
            int tc = T.Length / 3;
            var ks = new int[tc];
            for (int t = 0; t < tc; t++)
            {
                V3 A = V[T[t * 3]], B = V[T[t * 3 + 1]], C = V[T[t * 3 + 2]];
                double L = Math.Max(Math.Max((A - B).Len, (B - C).Len), (C - A).Len);
                ks[t] = (int)Math.Clamp(Math.Ceiling(L / step), 1, maxK);
            }
            // same order as numpy: grouped by k ascending, then by (u, v), then by triangle
            foreach (int k in ks.Distinct().OrderBy(x => x))
            {
                var sel = Enumerable.Range(0, tc).Where(t => ks[t] == k).ToArray();
                var uv = new List<(double u, double v)>();
                if (k == 1) uv.Add((1.0 / 3, 1.0 / 3));
                else for (int i = 0; i <= k; i++) for (int j = 0; j <= k - i; j++) uv.Add((i / (double)k, j / (double)k));
                foreach (var (u, v) in uv)
                    foreach (int t in sel)
                    {
                        int a = T[t * 3], b = T[t * 3 + 1], c = T[t * 3 + 2];
                        outP.Add(V[a] * u + V[b] * v + V[c] * (1 - u - v));
                        if (N != null) outN.Add(N[a] * u + N[b] * v + N[c] * (1 - u - v));
                    }
            }
            return Dedupe(outP, outN, step * cell);
        }

        /// <summary>One point per cube of side `cell` (floor of P / cell), keeping the first point in input order.</summary>
        public static (V3[] pts, V3[] nrm) Dedupe(List<V3> P, List<V3> N, double cell)
        {
            var seen = new HashSet<(long, long, long)>(); var rp = new List<V3>(); var rn = N != null ? new List<V3>() : null;
            for (int i = 0; i < P.Count; i++)
            {
                var k = ((long)Math.Floor(P[i].X / cell), (long)Math.Floor(P[i].Y / cell), (long)Math.Floor(P[i].Z / cell));
                if (!seen.Add(k)) continue;
                rp.Add(P[i]); if (N != null) rn.Add(N[i].Norm());
            }
            return (rp.ToArray(), rn?.ToArray());
        }

        /// <summary>Fixed barycentric samples per triangle, plus the vertices.</summary>
        public static List<V3> Samples(V3[] V, int[] T, (double u, double v)[] uv)
        {
            var r = new List<V3>(V.Length + uv.Length * T.Length / 3); r.AddRange(V);
            foreach (var (u, v) in uv)
                for (int t = 0; t < T.Length / 3; t++) r.Add(V[T[t * 3]] * u + V[T[t * 3 + 1]] * v + V[T[t * 3 + 2]] * (1 - u - v));
            return r;
        }

        public static void ParallelFor(int n, Action<int> f) => Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = Throttle.Workers }, f);
    }

    /// <summary>Static 3D k-d tree over a point set.</summary>
    public sealed class KdTree
    {
        readonly V3[] pts; readonly int[] idx; readonly int[] nodeSplitDim; readonly double[] nodeSplit; readonly int[] lo, hi, left, right;
        int nodes;
        const int Leaf = 12;
        public V3[] Points => pts;

        public KdTree(V3[] p)
        {
            pts = p; idx = Enumerable.Range(0, p.Length).ToArray();
            int cap = 4 * (p.Length / Leaf + 1) + 8;   // leaves hold Leaf/2..Leaf points
            nodeSplitDim = new int[cap]; nodeSplit = new double[cap]; lo = new int[cap]; hi = new int[cap]; left = new int[cap]; right = new int[cap];
            if (p.Length > 0) Build(0, p.Length);
        }

        static double C(V3 v, int d) => d == 0 ? v.X : d == 1 ? v.Y : v.Z;

        int Build(int a, int b)
        {
            int n = nodes++;
            lo[n] = a; hi[n] = b; left[n] = right[n] = -1;
            if (b - a <= Leaf) return n;
            double mnx = double.MaxValue, mny = double.MaxValue, mnz = double.MaxValue, mxx = double.MinValue, mxy = double.MinValue, mxz = double.MinValue;
            for (int i = a; i < b; i++) { var q = pts[idx[i]]; mnx = Math.Min(mnx, q.X); mxx = Math.Max(mxx, q.X); mny = Math.Min(mny, q.Y); mxy = Math.Max(mxy, q.Y); mnz = Math.Min(mnz, q.Z); mxz = Math.Max(mxz, q.Z); }
            int d = (mxx - mnx >= mxy - mny && mxx - mnx >= mxz - mnz) ? 0 : (mxy - mny >= mxz - mnz ? 1 : 2);
            int m = (a + b) / 2;
            Select(a, b - 1, m, d);
            nodeSplitDim[n] = d; nodeSplit[n] = C(pts[idx[m]], d);
            left[n] = Build(a, m); right[n] = Build(m, b);
            return n;
        }

        void Select(int l, int r, int k, int d)
        {
            while (r > l)
            {
                double pivot = C(pts[idx[(l + r) >> 1]], d);
                int i = l, j = r;
                while (i <= j)
                {
                    while (C(pts[idx[i]], d) < pivot) i++;
                    while (C(pts[idx[j]], d) > pivot) j--;
                    if (i <= j) { (idx[i], idx[j]) = (idx[j], idx[i]); i++; j--; }
                }
                if (k <= j) r = j; else if (k >= i) l = i; else return;
            }
        }

        /// <summary>Nearest point within maxDist: (index, distance), or (-1, +inf).</summary>
        public (int i, double d) Nearest(V3 q, double maxDist = double.PositiveInfinity)
        {
            if (pts.Length == 0) return (-1, double.PositiveInfinity);
            int best = -1; double bd = maxDist * maxDist;
            if (double.IsPositiveInfinity(maxDist)) bd = double.PositiveInfinity;
            NearestRec(0, q, ref best, ref bd);
            return best < 0 ? (-1, double.PositiveInfinity) : (best, Math.Sqrt(bd));
        }

        void NearestRec(int n, V3 q, ref int best, ref double bd)
        {
            if (left[n] < 0)
            {
                for (int i = lo[n]; i < hi[n]; i++)
                {
                    var p = pts[idx[i]]; double dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z, dd = dx * dx + dy * dy + dz * dz;
                    if (dd < bd || (dd == bd && idx[i] < best)) { bd = dd; best = idx[i]; }
                }
                return;
            }
            double diff = C(q, nodeSplitDim[n]) - nodeSplit[n];
            int first = diff < 0 ? left[n] : right[n], second = diff < 0 ? right[n] : left[n];
            NearestRec(first, q, ref best, ref bd);
            if (diff * diff <= bd) NearestRec(second, q, ref best, ref bd);
        }

        /// <summary>k nearest points (sorted by distance), within maxDist.</summary>
        public (int[] i, double[] d) KNearest(V3 q, int k, double maxDist = double.PositiveInfinity)
        {
            var hi_ = new List<(double dd, int i)>(k + 1); double lim = double.IsPositiveInfinity(maxDist) ? double.PositiveInfinity : maxDist * maxDist;
            if (pts.Length > 0) KRec(0, q, k, hi_, ref lim);
            hi_.Sort((a, b) => a.dd != b.dd ? a.dd.CompareTo(b.dd) : a.i.CompareTo(b.i));
            return (hi_.Select(x => x.i).ToArray(), hi_.Select(x => Math.Sqrt(x.dd)).ToArray());
        }

        void KRec(int n, V3 q, int k, List<(double dd, int i)> h, ref double lim)
        {
            if (left[n] < 0)
            {
                for (int i = lo[n]; i < hi[n]; i++)
                {
                    var p = pts[idx[i]]; double dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z, dd = dx * dx + dy * dy + dz * dz;
                    if (dd > lim) continue;
                    h.Add((dd, idx[i]));
                    if (h.Count > k) { int wi = 0; for (int j = 1; j < h.Count; j++) if (h[j].dd > h[wi].dd) wi = j; h.RemoveAt(wi); }
                    if (h.Count == k) { double w = 0; foreach (var e in h) w = Math.Max(w, e.dd); lim = Math.Min(lim, w); }
                }
                return;
            }
            double diff = C(q, nodeSplitDim[n]) - nodeSplit[n];
            int first = diff < 0 ? left[n] : right[n], second = diff < 0 ? right[n] : left[n];
            KRec(first, q, k, h, ref lim);
            if (diff * diff <= lim) KRec(second, q, k, h, ref lim);
        }

        /// <summary>All points within r (unsorted).</summary>
        public void Radius(V3 q, double r, List<int> outIdx)
        {
            outIdx.Clear(); if (pts.Length > 0) RRec(0, q, r * r, outIdx);
        }

        void RRec(int n, V3 q, double r2, List<int> o)
        {
            if (left[n] < 0)
            {
                for (int i = lo[n]; i < hi[n]; i++) { var p = pts[idx[i]]; double dx = p.X - q.X, dy = p.Y - q.Y, dz = p.Z - q.Z; if (dx * dx + dy * dy + dz * dz < r2) o.Add(idx[i]); }
                return;
            }
            double diff = C(q, nodeSplitDim[n]) - nodeSplit[n];
            int first = diff < 0 ? left[n] : right[n], second = diff < 0 ? right[n] : left[n];
            RRec(first, q, r2, o);
            if (diff * diff < r2) RRec(second, q, r2, o);
        }
    }

    /// <summary>Welded view of a mesh: seam copies (same position within 0.2 mm grid) share one id.</summary>
    public sealed class Welded
    {
        public int[] Inv;     // vertex -> welded id
        public int NW;
        public int[] E0, E1;  // directed edges (both directions of every triangle edge, duplicates kept, as numpy E)
        public double[] ELen;
        public double[] Deg;  // bincount(E0) + 1
        public int[] Count;   // vertices per welded id

        public Welded(V3[] P, int[] T, double grid = 0.0002)
        {
            int vc = P.Length; Inv = new int[vc];
            // numpy: unique of rounded keys (sorted) -> ids in sorted key order
            var keys = new (long, long, long)[vc];
            for (int v = 0; v < vc; v++) keys[v] = ((long)Math.Round(P[v].X / grid, MidpointRounding.ToEven), (long)Math.Round(P[v].Y / grid, MidpointRounding.ToEven), (long)Math.Round(P[v].Z / grid, MidpointRounding.ToEven));
            var uniq = keys.Distinct().OrderBy(k => k.Item1).ThenBy(k => k.Item2).ThenBy(k => k.Item3).ToArray();
            var map = new Dictionary<(long, long, long), int>(uniq.Length); for (int i = 0; i < uniq.Length; i++) map[uniq[i]] = i;
            for (int v = 0; v < vc; v++) Inv[v] = map[keys[v]];
            NW = uniq.Length;
            Count = new int[NW]; foreach (var w in Inv) Count[w]++;
            int tc = T.Length / 3; int ne = tc * 3;
            E0 = new int[ne * 2]; E1 = new int[ne * 2]; ELen = new double[ne * 2];
            int e = 0;
            foreach (var (pa, pb) in new[] { (0, 1), (1, 2), (2, 0) })
                for (int t = 0; t < tc; t++)
                {
                    int a = T[t * 3 + pa], b = T[t * 3 + pb];
                    E0[e] = Inv[a]; E1[e] = Inv[b]; ELen[e] = (P[a] - P[b]).Len; e++;
                }
            for (int i = 0; i < ne; i++) { E0[ne + i] = E1[i]; E1[ne + i] = E0[i]; ELen[ne + i] = ELen[i]; }
            Deg = new double[NW]; for (int i = 0; i < E0.Length; i++) Deg[E0[i]] += 1; for (int i = 0; i < NW; i++) Deg[i] += 1;
            BuildCsr();
        }

        // CSR over directed edges (receiver -> list of edge indices)
        public int[] RowStart, RowEdges;
        void BuildCsr()
        {
            RowStart = new int[NW + 1]; foreach (var a in E0) RowStart[a + 1]++;
            for (int i = 0; i < NW; i++) RowStart[i + 1] += RowStart[i];
            RowEdges = new int[E0.Length]; var fill = (int[])RowStart.Clone();
            for (int e = 0; e < E0.Length; e++) RowEdges[fill[E0[e]]++] = e;
        }

        /// <summary>max over vertices into welded ids.</summary>
        public double[] MaxToW(double[] x, double init = 0)
        {
            var r = new double[NW]; Array.Fill(r, init);
            for (int v = 0; v < x.Length; v++) if (x[v] > r[Inv[v]]) r[Inv[v]] = x[v];
            return r;
        }
        public double[] MinToW(double[] x, double init = double.PositiveInfinity)
        {
            var r = new double[NW]; Array.Fill(r, init);
            for (int v = 0; v < x.Length; v++) if (x[v] < r[Inv[v]]) r[Inv[v]] = x[v];
            return r;
        }

        /// <summary>numpy: r = max over inv of x; then `rounds` times r = max(r, max over neighbours).</summary>
        public double[] SpreadMax(double[] x, int rounds)
        {
            var r = MaxToW(x, 0);
            for (int k = 0; k < rounds; k++)
            {
                var m = (double[])r.Clone();
                for (int e = 0; e < E0.Length; e++) if (r[E1[e]] > m[E0[e]]) m[E0[e]] = r[E1[e]];
                r = m;
            }
            return r;
        }

        /// <summary>numpy: `rounds` times r = (r + sum over directed edges of r[neighbour]) / deg.</summary>
        public double[] SpreadAvg(double[] r, int rounds)
        {
            r = (double[])r.Clone();
            for (int k = 0; k < rounds; k++)
            {
                var acc = new double[NW];
                for (int e = 0; e < E0.Length; e++) acc[E0[e]] += r[E1[e]];
                for (int i = 0; i < NW; i++) r[i] = (r[i] + acc[i]) / Deg[i];
            }
            return r;
        }

        /// <summary>Converged result of x = min(x, x[neighbour] + w(edge)) (multi-source shortest paths with start values).</summary>
        public double[] MinPlus(double[] start, Func<int, double> edgeCost)
        {
            var d = (double[])start.Clone();
            var pq = new PriorityQueue<int, double>();
            for (int i = 0; i < NW; i++) if (!double.IsPositiveInfinity(d[i])) pq.Enqueue(i, d[i]);
            // edges e: from E1 (source) to E0 (receiver); outgoing from u = edges with E1 == u = reverse of RowEdges (both directions present)
            while (pq.TryDequeue(out int u, out double du))
            {
                if (du > d[u]) continue;
                for (int k = RowStart[u]; k < RowStart[u + 1]; k++)
                {
                    int e = RowEdges[k];          // E0[e] == u, E1[e] = v; the reverse edge (v receives from u) has the same length
                    int v = E1[e]; int er = e < E0.Length / 2 ? e + E0.Length / 2 : e - E0.Length / 2;   // E0[er]==v, E1[er]==u
                    double nd = du + edgeCost(er);
                    if (nd < d[v]) { d[v] = nd; pq.Enqueue(v, nd); }
                }
            }
            return d;
        }

        /// <summary>Converged result of x = max(x, x[neighbour] - w(edge)).</summary>
        public double[] MaxMinus(double[] start, Func<int, double> edgeCost)
        {
            var neg = start.Select(x => -x).ToArray();
            var r = MinPlus(neg, edgeCost);
            return r.Select(x => -x).ToArray();
        }

        /// <summary>Average position of seam copies.</summary>
        public void WeldPositions(V3[] P)
        {
            var acc = new V3[NW];
            for (int v = 0; v < P.Length; v++) acc[Inv[v]] += P[v];
            for (int v = 0; v < P.Length; v++) P[v] = acc[Inv[v]] * (1.0 / Count[Inv[v]]);
        }
    }
}
