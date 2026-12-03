using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit
{
    static class Inspect
    {
        public static byte[] Res(string path, out RpfResourceFileEntry e)
        {
            var b = File.ReadAllBytes(path);
            e = RpfFile.CreateResourceFileEntry(ref b, 0);
            return ResourceBuilder.Decompress(b);
        }

        public static void Ycd(string path)
        {
            var d = Res(path, out var e);
            var y = new YcdFile(); y.Load(d, e);
            Console.WriteLine($"== {Path.GetFileName(path)} clips={y.ClipMap?.Count}");
            foreach (var kv in y.ClipMap.OrderBy(k => k.Value.Clip?.ShortName))
            {
                var c = kv.Value.Clip;
                string info = c switch
                {
                    ClipAnimation ca => $"anim {ca.StartTime:F2}-{ca.EndTime:F2} frames={ca.Animation?.Frames} bones={ca.Animation?.BoneIds?.data_items?.Length}",
                    ClipAnimationList cl => $"list n={cl.Animations?.Count} dur={cl.Duration:F2}",
                    _ => c?.GetType().Name
                };
                Console.WriteLine($"  {c?.ShortName,-40} {info}");
            }
        }

        public static void Yft(string path)
        {
            var d = Res(path, out var e);
            var y = new YftFile(); y.Load(d, e);
            var sk = y.Fragment.Drawable.Skeleton;
            Console.WriteLine($"== {Path.GetFileName(path)} bones={sk.Bones.Items.Length}");
            foreach (var b in sk.Bones.Items.Take(400))
                Console.WriteLine($"  {b.Index,3} tag={b.Tag,5} parent={b.ParentIndex,3} {b.Name,-24} T={b.Translation}");
        }

        public static void Ydd(string path)
        {
            var d = Res(path, out var e);
            var y = new YddFile(); y.Load(d, e);
            Console.WriteLine($"== {Path.GetFileName(path)} drawables={y.Drawables.Length}");
            foreach (var dr in y.Drawables)
            {
                Console.WriteLine($"  drawable skel={(dr.Skeleton != null)} high={dr.DrawableModels?.High?.Length} med={dr.DrawableModels?.Med?.Length}");
                foreach (var m in dr.DrawableModels?.High ?? Array.Empty<DrawableModel>())
                {
                    Console.WriteLine($"   model skinFlag={m.SkeletonBinding:X8} geoms={m.Geometries?.Length}");
                    foreach (var g in m.Geometries)
                    {
                        var vd = g.VertexData;
                        int n = vd.VertexCount, cloth = 0, maxIdx = 0;
                        for (int v = 0; v < n; v++)
                        {
                            var bi = vd.GetColour(v, 2);
                            if (bi.B > 254) cloth++;
                            maxIdx = Math.Max(maxIdx, Math.Max(Math.Max(bi.R, bi.G), Math.Max(bi.B, bi.A)));
                        }
                        Console.WriteLine($"    geom shader={g.Shader?.Name} verts={n} tris={g.IndexBuffer.Indices.Length / 3} flags={vd.Info.Flags:X} types={vd.Info.Types:X} boneIds={g.BoneIds?.Length} maxIdx={maxIdx} clothVerts={cloth}");
                        if (g.BoneIds != null) Console.WriteLine("      boneIds: " + string.Join(",", g.BoneIds.Take(60)));
                        for (int v = 0; v < Math.Min(3, n); v++)
                            Console.WriteLine($"      v{v} p={vd.GetVector3(v, 0)} w={vd.GetColour(v, 1)} i={vd.GetColour(v, 2)}");
                    }
                }
            }
        }
    }
}
