using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>
    /// Cloth vertices skinned mostly (over 50 %) to an arm bone but far from that arm (more than `far` from Rockstar arm
    /// 15's skin on that bone) take the weights of the nearest healthy vertex of the same part. In game the arm drags such
    /// vertices out of the cloth as a spike when it moves. Every detail
    /// level; saved through CodeWalker XML, then checked: the same vertices, triangles and embedded textures, else the
    /// file is left as it was.
    /// </summary>
    public static class FarWeights
    {
        static readonly int[] ArmBones = { 39, 40, 41, 42, 65, 66, 67, 68, 69, 70, 71, 94, 95, 96 };
        static readonly int[] Size = { 0, 4, 4, 8, 2, 8, 12, 16, 4, 4, 4, 4, 4, 4, 4, 4 };
        static int Off(uint flags, ulong types, int comp) { int o = 0; for (int c = 0; c < 16; c++) { if ((flags & (1u << c)) == 0) continue; if (c == comp) return o; o += Size[(int)((types >> (4 * c)) & 0xF)]; } return -1; }

        /// <summary>Arm 15's skin per arm bone (vertices at least 30 % on it).</summary>
        public static Dictionary<int, Vector3[]> ArmSkin(MeshBin a15)
        {
            var skin = new Dictionary<int, Vector3[]>();
            foreach (var b in ArmBones)
            {
                var l = new List<Vector3>();
                for (int v = 0; v < a15.VC; v++) { double w = 0; for (int k = 0; k < 4; k++) if (a15.I[v * 4 + k] == b) w += a15.W[v * 4 + k] / 255.0; if (w > 0.3) l.Add(new Vector3((float)a15.P[v * 3], (float)a15.P[v * 3 + 1], (float)a15.P[v * 3 + 2])); }
                skin[b] = l.ToArray();
            }
            return skin;
        }

        static (int verts, int tris, string tex) Shape(YddFile y)
        {
            int v = 0, t = 0;
            foreach (var dr in y.Drawables ?? Array.Empty<Drawable>())
                foreach (var ms in new[] { dr.DrawableModels?.High, dr.DrawableModels?.Med, dr.DrawableModels?.Low, dr.DrawableModels?.VLow })
                    foreach (var m in ms ?? Array.Empty<DrawableModel>())
                        foreach (var g in m.Geometries ?? Array.Empty<DrawableGeometry>()) { v += g.VertexData?.VertexCount ?? 0; t += (g.IndexBuffer?.Indices?.Length ?? 0) / 3; }
            var tex = string.Join(",", (y.Drawables ?? Array.Empty<Drawable>()).SelectMany(d => d.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()).Select(x => $"{x.Name}:{x.Width}x{x.Height}:{x.Levels}"));
            return (v, t, tex);
        }

        /// <summary>Returns the number of vertices fixed (0 = nothing to fix; with outYdd null nothing is written). Throws
        /// Fixes.KeepException when the file cannot be saved safely.</summary>
        public static int Fix(Dictionary<int, Vector3[]> skin, string inYdd, string outYdd, double far = 0.25, Action<string> report = null)
        {
            var bytes = Inspect.Res(inYdd, out var entry); var y = new YddFile(); y.Load(bytes, entry);
            int fixedN = 0; var dr = y.Drawables[0];
            foreach (var models in new[] { dr.DrawableModels?.High, dr.DrawableModels?.Med, dr.DrawableModels?.Low, dr.DrawableModels?.VLow })
                foreach (var model in models ?? Array.Empty<DrawableModel>())
                    foreach (var g in model.Geometries)
                    {
                        var vd = g.VertexData; int st = vd.VertexStride, n = vd.VertexCount;
                        int wo = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 1), io = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 2);
                        if (wo < 0 || io < 0) continue;
                        var ids = g.BoneIds; int Bone(int local) => ids != null && local < ids.Length ? ids[local] : local;
                        var bad = new bool[n]; var pos = new Vector3[n];
                        for (int v = 0; v < n; v++)
                        {
                            pos[v] = vd.GetVector3(v, 0);
                            var w = new Dictionary<int, double>();
                            for (int k = 0; k < 4; k++) { int b = Bone(vd.VertexBytes[v * st + io + k]); w[b] = w.GetValueOrDefault(b) + vd.VertexBytes[v * st + wo + k] / 255.0; }
                            foreach (var (b, ww) in w)
                                if (ww > 0.5 && skin.TryGetValue(b, out var sp) && sp.Length > 0 && sp.Min(q => Vector3.Distance(q, pos[v])) > far)
                                {
                                    bad[v] = true;
                                    if (report != null && model == dr.DrawableModels?.High?.FirstOrDefault()) report($"   vertex at {pos[v].X:F2},{pos[v].Y:F2},{pos[v].Z:F2} {ww * 100:F0}% on bone {b}, {sp.Min(q => Vector3.Distance(q, pos[v])) * 100:F0} cm from that arm");
                                }
                        }
                        // a neighbour's weights fit here when none of its arm bones (over 50 %) is far from this place too:
                        // the nearest healthy vertex of a sleeve cuff was healthy where it was, and still dragged a hem
                        // vertex of the low detail to the arm
                        bool Fits(int u, Vector3 at)
                        {
                            var w = new Dictionary<int, double>();
                            for (int k = 0; k < 4; k++) { int b = Bone(vd.VertexBytes[u * st + io + k]); w[b] = w.GetValueOrDefault(b) + vd.VertexBytes[u * st + wo + k] / 255.0; }
                            foreach (var (b, ww) in w) if (ww > 0.5 && skin.TryGetValue(b, out var sp) && sp.Length > 0 && sp.Min(q => Vector3.Distance(q, at)) > far) return false;
                            return true;
                        }
                        for (int v = 0; v < n; v++)
                        {
                            if (!bad[v]) continue; int best = -1; float bd = float.MaxValue;
                            for (int u = 0; u < n; u++) if (!bad[u]) { float d = Vector3.DistanceSquared(pos[u], pos[v]); if (d < bd && Fits(u, pos[v])) { bd = d; best = u; } }
                            if (best < 0) continue;
                            Array.Copy(vd.VertexBytes, best * st + wo, vd.VertexBytes, v * st + wo, 4);
                            Array.Copy(vd.VertexBytes, best * st + io, vd.VertexBytes, v * st + io, 4);
                            fixedN++;
                        }
                    }
            if (fixedN == 0 || outYdd == null) return fixedN;
            var before = Shape(Load(inYdd));
            if (before.tex.Any(ch => ch > 126 || ch < 32)) throw new Fixes.KeepException("an embedded texture name has characters CodeWalker would change when saving: file kept as it was");
            dr.BuildAllModels(); dr.BuildVertexDecls();
            var tmp = Path.Combine(Path.GetTempPath(), "purefx-fixw-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            byte[] outBytes;
            try { outBytes = XmlYdd.GetYdd(YddXml.GetXml(y, tmp), tmp).Save(); }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            var check = Path.Combine(Path.GetTempPath(), "purefx-fixw-" + Guid.NewGuid().ToString("N") + ".ydd");
            SafeFile.WriteAllBytes(check, outBytes);
            try
            {
                var after = Shape(Load(check));
                if (after != before) throw new Fixes.KeepException($"saving changed the model (vertices {before.verts} -> {after.verts}, triangles {before.tris} -> {after.tris}, textures {(before.tex == after.tex ? "same" : "changed")}): file kept as it was");
            }
            finally { File.Delete(check); }
            SafeFile.WriteAllBytes(outYdd, outBytes);
            return fixedN;
        }

        static YddFile Load(string f) { var b = Inspect.Res(f, out var e); var y = new YddFile(); y.Load(b, e); return y; }
    }
}
