using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit
{
    public static class Indices
    {
        /// <summary>A new triangle list for a part, with its count: the file keeps the count apart, and the game draws by it.</summary>
        public static void SetIndices(this IndexBuffer buffer, ushort[] indices) { buffer.Indices = indices; buffer.IndicesCount = (uint)indices.Length; }
    }

    /// High-LOD triangles of one ped drawable with skinning data (4 bone indices + 4 weights per vertex).
    sealed class SkinMesh
    {
        public string Name;
        public float[] P;     // xyz per vertex, bind pose, ped space
        public byte[] I;      // 4 bone indices per vertex (skeleton bone index; ped drawables use identity bone remap)
        public byte[] W;      // 4 weights per vertex, sum 255
        public int[] Tri;     // 3 indices per triangle
        public int ClothVerts;
        public int DroppedFar;   // placeholder triangles removed (far from the body)
        public double Area;   // total triangle area, m^2
        public int VertexCount => P.Length / 3;
        public int TriCount => Tri.Length / 3;
        public bool IsEmpty => TriCount < 8;

        public static SkinMesh Load(string path)
        {
            var b = File.ReadAllBytes(path);
            var e = RpfFile.CreateResourceFileEntry(ref b, 0);
            var y = new YddFile();
            y.Load(ResourceBuilder.Decompress(b), e);
            var m = new SkinMesh { Name = Path.GetFileName(path) };
            var P = new List<float>(); var I = new List<byte>(); var W = new List<byte>(); var T = new List<int>();
            foreach (var d in y.Drawables ?? Array.Empty<Drawable>())
            foreach (var model in d?.DrawableModels?.High ?? Array.Empty<DrawableModel>())
            foreach (var g in model?.Geometries ?? Array.Empty<DrawableGeometry>())
            {
                var vd = g?.VertexData; var ib = g?.IndexBuffer?.Indices;
                if (vd?.Info == null || ib == null) continue;
                uint flags = vd.Info.Flags;
                bool hasW = ((flags >> 1) & 1) != 0, hasI = ((flags >> 2) & 1) != 0;
                int baseV = P.Count / 3;
                var boneIds = g.BoneIds;
                for (int v = 0; v < vd.VertexCount; v++)
                {
                    var p = vd.GetVector3(v, 0);
                    P.Add(p.X); P.Add(p.Y); P.Add(p.Z);
                    Color wi = hasW ? vd.GetColour(v, 1) : new Color(255, 0, 0, 0);
                    Color ii = hasI ? vd.GetColour(v, 2) : new Color(0, 0, 0, 0);
                    byte[] idx = { ii.R, ii.G, ii.B, ii.A };
                    if (ii.B > 254) m.ClothVerts++;
                    if (boneIds != null)
                        for (int k = 0; k < 4; k++) idx[k] = (byte)(idx[k] < boneIds.Length ? boneIds[idx[k]] : idx[k]);
                    I.AddRange(idx);
                    W.Add(wi.R); W.Add(wi.G); W.Add(wi.B); W.Add(wi.A);
                }
                for (int k = 0; k + 2 < ib.Length; k += 3)
                {
                    // newer Rockstar packs carry placeholder quads metres away from the body: drop triangles outside the ped
                    bool far = false;
                    for (int q = 0; q < 3; q++) { int vi = baseV + ib[k + q]; if (Math.Abs(P[vi * 3]) > 1.5f || Math.Abs(P[vi * 3 + 1]) > 1.5f || Math.Abs(P[vi * 3 + 2]) > 1.8f) far = true; }
                    if (far) { m.DroppedFar++; continue; }
                    T.Add(baseV + ib[k]); T.Add(baseV + ib[k + 1]); T.Add(baseV + ib[k + 2]);
                }
            }
            m.P = P.ToArray(); m.I = I.ToArray(); m.W = W.ToArray(); m.Tri = T.ToArray();
            for (int t = 0; t < m.Tri.Length; t += 3)
            {
                var a = V(m.P, m.Tri[t]); var bb = V(m.P, m.Tri[t + 1]); var c = V(m.P, m.Tri[t + 2]);
                m.Area += Vector3.Cross(bb - a, c - a).Length() * 0.5;
            }
            if (m.ClothVerts > 0) m.FixClothVerts();
            return m;
        }

        static Vector3 V(float[] p, int i) => new Vector3(p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);

        // Cloth-simulated vertices carry cloth indices, not bone indices. Give each the skin weights of the
        // nearest normal vertex, so it follows the body like the cloth would at rest.
        void FixClothVerts()
        {
            int n = VertexCount;
            var normal = Enumerable.Range(0, n).Where(v => I[v * 4 + 2] <= 254).ToArray();
            if (normal.Length == 0) { for (int v = 0; v < n; v++) { I[v * 4] = 0; I[v * 4 + 1] = I[v * 4 + 2] = I[v * 4 + 3] = 0; W[v * 4] = 255; W[v * 4 + 1] = W[v * 4 + 2] = W[v * 4 + 3] = 0; } return; }
            for (int v = 0; v < n; v++)
            {
                if (I[v * 4 + 2] <= 254) continue;
                var p = V(P, v); float best = float.MaxValue; int bi = normal[0];
                foreach (var u in normal) { float d = Vector3.DistanceSquared(p, V(P, u)); if (d < best) { best = d; bi = u; } }
                for (int k = 0; k < 4; k++) { I[v * 4 + k] = I[bi * 4 + k]; W[v * 4 + k] = W[bi * 4 + k]; }
            }
        }

        /// Triangles whose three vertices all have their heaviest bone in the given set.
        public SkinMesh SubsetByBones(HashSet<int> bones, string name)
        {
            int Dom(int v) { int bi = 0; for (int k = 1; k < 4; k++) if (W[v * 4 + k] > W[v * 4 + bi]) bi = k; return I[v * 4 + bi]; }
            var m = new SkinMesh { Name = name, P = P, I = I, W = W };
            var t = new List<int>();
            for (int i = 0; i < Tri.Length; i += 3)
                if (bones.Contains(Dom(Tri[i])) && bones.Contains(Dom(Tri[i + 1])) && bones.Contains(Dom(Tri[i + 2]))) { t.Add(Tri[i]); t.Add(Tri[i + 1]); t.Add(Tri[i + 2]); }
            m.Tri = t.ToArray();
            return m;
        }

        public static SkinMesh Merge(string name, params SkinMesh[] parts)
        {
            var m = new SkinMesh { Name = name };
            var P = new List<float>(); var I = new List<byte>(); var W = new List<byte>(); var T = new List<int>();
            foreach (var p in parts.Where(x => x != null))
            {
                int b = P.Count / 3;
                P.AddRange(p.P); I.AddRange(p.I); W.AddRange(p.W); T.AddRange(p.Tri.Select(t => t + b));
                m.Area += p.Area; m.ClothVerts += p.ClothVerts;
            }
            m.P = P.ToArray(); m.I = I.ToArray(); m.W = W.ToArray(); m.Tri = T.ToArray();
            return m;
        }
    }
}
