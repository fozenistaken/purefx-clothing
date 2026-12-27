using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>Gloves that keep a button-up's chest V. In GTA a glove is an arm model in the torso slot (component 3), so
    /// wearing one replaces the button-up's torso, and the chest V would go.
    /// For each glove this builds one arm model: the glove's own model with the neck and chest-V skin of arm 15 added as
    /// triangles of the same part (same vertex layout and bone list, checked; the glove's texture sheet is the full torso
    /// skin sheet with the glove painted on, so the chest skin shows as skin in every texture of the glove). Nothing is
    /// layered over anything, so animations cannot show the hand through the glove.</summary>
    public static class GloveV
    {
        /// <summary>The arm-15 triangles of the neck and the chest V: the button-up template's open V (skin a viewer sees
        /// past the template from the front or from 20 / 35 degrees above) plus the neck and the template's collar skin
        /// (NeckArm.Run), down to the bottom of the V. deep: an open jacket instead of a V, so down to the belly, wider, and
        /// two triangles further on every side.</summary>
        public static int[] VTriangles(MeshBin arm15, MeshBin template, bool deep = false)
        {
            double down = deep ? 0.75 : 0.36, wide = deep ? 0.17 : 0.08;
            var P = Nd.Pts(arm15.P); double zt = P.Max(p => p.Z); double ay = P.Where(p => p.Z > zt - 0.05).Average(p => p.Y);
            var TP = Nd.Pts(template.P);
            bool TplHit(V3 o, V3 d)
            {
                for (int u = 0; u < template.TC; u++)
                {
                    V3 a = TP[template.T[u * 3]], e1 = TP[template.T[u * 3 + 1]] - a, e2 = TP[template.T[u * 3 + 2]] - a, pp = d.Cross(e2); double det = e1.Dot(pp);
                    if (Math.Abs(det) <= 1e-12) continue; double inv = 1 / det; var t0 = o - a; double uu = t0.Dot(pp) * inv; if (uu < 0 || uu > 1) continue;
                    var q = t0.Cross(e1); double vv = q.Dot(d) * inv; if (vv < 0 || uu + vv > 1) continue;
                    double tt = e2.Dot(q) * inv; if (tt > 0.0005 && tt < 0.15) return true;
                }
                return false;
            }
            var seen = new bool[arm15.TC]; var low = new double[arm15.TC];
            Nd.ParallelFor(arm15.TC, t =>
            {
                V3 a = P[arm15.T[t * 3]], b = P[arm15.T[t * 3 + 1]], c = P[arm15.T[t * 3 + 2]]; var ce = (a + b + c) * (1 / 3.0);
                low[t] = double.PositiveInfinity;
                if (ce.Z > zt - 0.04 || ce.Z < zt - down || Math.Abs(ce.X) > wide || ce.Y >= ay) return;
                foreach (var o in new[] { ce, (ce + a) * 0.5, (ce + b) * 0.5, (ce + c) * 0.5, a + (ce - a) * 0.1, b + (ce - b) * 0.1, c + (ce - c) * 0.1 })
                {
                    if (o.Z > zt - 0.07 || Math.Abs(o.X) > wide - 0.02) continue;
                    foreach (var pitch in new[] { 0.0, 0.35, 0.6 })
                        if (!TplHit(o, new V3(0, -Math.Cos(pitch), Math.Sin(pitch)))) { seen[t] = true; low[t] = Math.Min(low[t], o.Z); break; }
                }
            });
            double vBottom = Enumerable.Range(0, arm15.TC).Where(t => seen[t]).Select(t => low[t]).DefaultIfEmpty(zt - 0.2).Min();
            var weld = new Welded(P, arm15.T).Inv;
            for (int ring = 0; deep && ring < 2; ring++)
            {
                var near = Enumerable.Range(0, arm15.T.Length).Where(i => seen[i / 3]).Select(i => weld[arm15.T[i]]).ToHashSet();
                for (int t = 0; t < arm15.TC; t++) seen[t] |= P[arm15.T[t * 3]].Y < ay && Enumerable.Range(0, 3).Any(k => near.Contains(weld[arm15.T[t * 3 + k]]));
            }
            var empty = arm15.WithTris(Array.Empty<int>());
            var withV = NeckArm.Run(arm15, empty, template, extra: seen);
            var tris = new List<int>();
            for (int t = 0; t < withV.TC; t++)
            {
                int a = withV.T[t * 3], b = withV.T[t * 3 + 1], c = withV.T[t * 3 + 2];
                double cz = (P[a].Z + P[b].Z + P[c].Z) / 3;
                if (cz < vBottom - 0.01) continue;
                tris.AddRange(new[] { a, b, c });
            }
            return tris.ToArray();
        }

        /// <summary>Byte offset of the blend indices in a vertex of this layout (component 2; sizes by component type).</summary>
        static int BlendIndexOffset(uint flags, ulong types)
        {
            int[] size = { 0, 4, 4, 8, 2, 8, 12, 16, 4, 4, 4, 4, 4, 4, 4, 4 };   // CodeWalker VertexComponentType
            int off = 0;
            for (int c = 0; c < 16; c++)
            {
                if ((flags & (1u << c)) == 0) continue;
                if (c == 2) return off;
                off += size[(int)((types >> (4 * c)) & 0xF)];
            }
            throw new Exception("the layout has no blend indices");
        }

        /// <summary>The glove drawable with the given arm-15 triangles added to its high-detail part. arm15 is Rockstar's
        /// arm 15 drawable; vTris index its high-detail vertices in file order (as arm15.bin). Saved through CodeWalker XML
        /// (the route in-game tested files used).</summary>
        public static byte[] Build(byte[] gloveData, RpfFileEntry gloveEntry, byte[] armData, RpfFileEntry armEntry, int[] vTris, out string info)
        {
            var y = new YddFile(); y.Load(gloveData, gloveEntry);
            var ya = new YddFile(); ya.Load(armData, armEntry);
            var gModels = y.Drawables[0].DrawableModels.High; var aModels = ya.Drawables[0].DrawableModels.High;
            if (gModels.Length != 1) throw new Exception($"glove has {gModels.Length} high-detail models: expected one");
            // the skin goes into the glove's main part (the one with most vertices; some gloves have a second, small part)
            var gg = gModels[0].Geometries.OrderByDescending(x => x.VertexData.VertexCount).First(); var gvd = gg.VertexData;
            // arm 15's high-detail vertices in file order: (part, index in part)
            var parts = aModels.SelectMany(m => m.Geometries).ToList();
            var owner = new List<(DrawableGeometry g, int i)>();
            foreach (var g in parts)
            {
                if (g.VertexData.VertexStride != gvd.VertexStride || g.VertexData.Info.Flags != gvd.Info.Flags || g.VertexData.Info.Types != gvd.Info.Types)
                    throw new Exception("arm 15 and the glove have different vertex layouts");
                for (int i = 0; i < g.VertexData.VertexCount; i++) owner.Add((g, i));
            }
            int st = gvd.VertexStride, n0 = gvd.VertexCount;
            // blend indices point into the part's bone list; arm 15's skin gets the glove part's numbers for the same bones
            // (bones the glove part lacks are added to its list)
            int biOff = BlendIndexOffset((uint)gvd.Info.Flags, (ulong)gvd.Info.Types);
            var gBones = new List<ushort>(gg.BoneIds ?? Array.Empty<ushort>());
            var map = new Dictionary<int, int>(); var add = new List<byte>(); var idx = new List<ushort>(gg.IndexBuffer.Indices);
            foreach (int v in vTris)
            {
                if (!map.TryGetValue(v, out int nv))
                {
                    var (g, i) = owner[v]; nv = n0 + map.Count; map[v] = nv;
                    var b = new byte[st]; Array.Copy(g.VertexData.VertexBytes, i * st, b, 0, st);
                    var aBones = g.BoneIds ?? Array.Empty<ushort>();
                    for (int k = 0; k < 4; k++)
                    {
                        int ai = b[biOff + k]; if (ai >= aBones.Length) continue;
                        int gi = gBones.IndexOf(aBones[ai]);
                        if (gi < 0) { if (gBones.Count >= 255) throw new Exception("the glove part's bone list is full"); gBones.Add(aBones[ai]); gi = gBones.Count - 1; }
                        b[biOff + k] = (byte)gi;
                    }
                    add.AddRange(b);
                }
                if (nv > 65535) throw new Exception("too many vertices for one part");
                idx.Add((ushort)nv);
            }
            var bytes = new byte[(n0 + map.Count) * st]; Array.Copy(gvd.VertexBytes, bytes, n0 * st); add.CopyTo(bytes, n0 * st);
            gvd.VertexBytes = bytes; gvd.VertexCount = n0 + map.Count;
            gg.VertexBuffer.Data1 = gvd; gg.VertexBuffer.Data2 = gvd; gg.VertexBuffer.VertexCount = (uint)gvd.VertexCount;
            gg.IndexBuffer.SetIndices(idx.ToArray());
            if (gBones.Count != (gg.BoneIds?.Length ?? 0)) { gg.BoneIds = gBones.ToArray(); gg.BoneIdsCount = (ushort)gBones.Count; }
            Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
            for (int v = 0; v < gvd.VertexCount; v++) { var p = gvd.GetVector3(v, 0); mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
            var bd = gModels[0].BoundsData;
            if (bd != null && bd.Length > 0)
                for (int i = 0; i < bd.Length; i++) bd[i] = new AABB_s { Min = Vector4.Min(bd[i].Min, new Vector4(mn, 0)), Max = Vector4.Max(bd[i].Max, new Vector4(mx, 0)) };
            var dr = y.Drawables[0]; dr.BuildAllModels(); dr.BuildVertexDecls();
            var tmp = Path.Combine(Path.GetTempPath(), "purefx-glovev-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            try
            {
                var y2 = XmlYdd.GetYdd(YddXml.GetXml(y, tmp), tmp);
                var outBytes = y2.Save();
                info = $"{n0} glove vertices + {map.Count} skin vertices, {vTris.Length / 3} skin triangles";
                return outBytes;
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
    }
}
