using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    public static class Rerig
    {
        const double Reach = 0.04, Soft = 0.02;

        public static MeshBin Body(params string[] ydds) => MeshBin.Merge(ydds.Select(f => Bin(SkinMesh.Load(f))).ToArray());

        static MeshBin Bin(SkinMesh m) => new() { VC = m.VertexCount, P = m.P.Select(x => (double)x).ToArray(), I = m.I, W = m.W, T = m.Tri };

        internal static void Fix(SkinMesh m, MeshBin body) => (m.I, m.W) = Weights(Nd.Pts(m.P.Select(x => (double)x).ToArray()), body);

        public static byte[] File(string ydd, MeshBin body)
        {
            var y = Load(System.IO.File.ReadAllBytes(ydd)); var before = Size(y);
            Fix(y, body);
            var bytes = y.Save();
            if (Size(Load(bytes)) != before) throw new Exception("saving changed the model");
            return bytes;
        }

        public static void Fix(YddFile y, MeshBin body)
        {
            foreach (var g in Geometries(y))
            {
                var vd = g.VertexData;
                if ((vd.Info.Flags & 6) != 6) throw new Exception("the model has no place for movement data");
                var (I, W) = Weights(Enumerable.Range(0, vd.VertexCount).Select(v => { var p = vd.GetVector3(v, 0); return new V3(p.X, p.Y, p.Z); }).ToArray(), body);
                int bones = I.Max() + 1;
                if (g.BoneIds == null || g.BoneIds.Length < bones || g.BoneIds.Take(bones).Where((b, i) => b != i).Any())
                {
                    g.BoneIds = Enumerable.Range(0, Math.Max(128, bones)).Select(i => (ushort)i).ToArray();
                    g.BoneIdsCount = (ushort)g.BoneIds.Length;
                }
                for (int v = 0; v < vd.VertexCount; v++)
                {
                    vd.SetColour(v, 1, new Color(W[v * 4], W[v * 4 + 1], W[v * 4 + 2], W[v * 4 + 3]));
                    vd.SetColour(v, 2, new Color(I[v * 4], I[v * 4 + 1], I[v * 4 + 2], I[v * 4 + 3]));
                }
                g.VertexBuffer.Data1 = vd; g.VertexBuffer.Data2 = vd;
            }
        }

        static (byte[] I, byte[] W) Weights(V3[] points, MeshBin body)
        {
            var P = Nd.Pts(body.P); var used = body.T.Distinct().ToArray();
            var at = new List<V3>(); var from = new List<(int a, int b, int c, double u, double v)>();
            foreach (var v in used) { at.Add(P[v]); from.Add((v, v, v, 1, 0)); }
            for (int t = 0; t < body.TC; t++)
            {
                int a = body.T[t * 3], b = body.T[t * 3 + 1], c = body.T[t * 3 + 2];
                foreach (var (u, v) in new[] { (1 / 3.0, 1 / 3.0), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2) }) { at.Add(P[a] * u + P[b] * v + P[c] * (1 - u - v)); from.Add((a, b, c, u, v)); }
            }
            var tree = new KdTree(at.ToArray()); var I = new byte[points.Length * 4]; var W = new byte[points.Length * 4];
            var bones = Enumerable.Range(0, 256).ToArray();
            Nd.ParallelFor(points.Length, i =>
            {
                var (_, d0) = tree.Nearest(points[i]); var near = new List<int>(); tree.Radius(points[i], Math.Max(Reach, d0 + Soft), near);
                var w = new double[256];
                void Add(int v, double part) { if (part > 0) for (int k = 0; k < 4; k++) w[body.I[v * 4 + k]] += part * body.W[v * 4 + k]; }
                foreach (var n in near)
                {
                    var q = at[n] - points[i]; double g = Math.Exp(-(q.Dot(q) - d0 * d0) / (2 * Soft * Soft)); var (a, b, c, u, v) = from[n];
                    Add(a, g * u); Add(b, g * v); Add(c, g * (1 - u - v));
                }
                WeightXfer.Top4(w, bones, I, W, i);
            });
            return (I, W);
        }

        static IEnumerable<DrawableGeometry> Geometries(YddFile y) => (y.Drawables ?? Array.Empty<Drawable>())
            .SelectMany(d => new[] { d.DrawableModels?.High, d.DrawableModels?.Med, d.DrawableModels?.Low, d.DrawableModels?.VLow })
            .SelectMany(m => m ?? Array.Empty<DrawableModel>()).SelectMany(m => m.Geometries ?? Array.Empty<DrawableGeometry>()).Where(g => g.VertexData != null);

        static YddFile Load(byte[] b) { var e = RpfFile.CreateResourceFileEntry(ref b, 0); var y = new YddFile(); y.Load(ResourceBuilder.Decompress(b), e); return y; }

        static (int, int) Size(YddFile y) => (Geometries(y).Sum(g => g.VertexData.VertexCount), Geometries(y).Sum(g => g.IndexBuffer?.Indices?.Length ?? 0));
    }
}
