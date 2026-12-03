using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ArmFit.Pipe
{
    public sealed record GlbPart(string Name, Geo Geo);

    public static class Glb
    {
        const int MaxTexture = 1024, Quality = 90;

        public static void Write(string path, IReadOnlyList<GlbPart> parts, Rig rig = null)
        {
            var bin = new MemoryStream();
            var views = new List<object>(); var accessors = new List<object>(); var meshes = new List<object>(); var nodes = new List<object>();
            var materials = new List<object>(); var images = new List<object>(); var textures = new List<object>();
            var textureOf = new Dictionary<(Tex, bool), int>();

            int View(byte[] data, int? target)
            {
                while (bin.Length % 4 != 0) bin.WriteByte(0);
                var v = new Dictionary<string, object> { ["buffer"] = 0, ["byteOffset"] = bin.Length, ["byteLength"] = data.Length };
                if (target != null) v["target"] = target;
                bin.Write(data); views.Add(v);
                return views.Count - 1;
            }
            int Accessor(byte[] data, int? target, int componentType, int count, string type, float[] min = null, float[] max = null, bool normalized = false)
            {
                var a = new Dictionary<string, object> { ["bufferView"] = View(data, target), ["componentType"] = componentType, ["count"] = count, ["type"] = type };
                if (min != null) { a["min"] = min; a["max"] = max; }
                if (normalized) a["normalized"] = true;
                accessors.Add(a);
                return accessors.Count - 1;
            }
            int Texture(Tex t, bool alpha)
            {
                if (textureOf.TryGetValue((t, alpha), out var i)) return i;
                images.Add(new { bufferView = View(Webp(t, alpha), null), mimeType = "image/webp" });
                textures.Add(new { sampler = 0, extensions = new { EXT_texture_webp = new { source = images.Count - 1 } } });
                return textureOf[(t, alpha)] = textures.Count - 1;
            }

            foreach (var part in parts)
            {
                var g = part.Geo;
                var (p, n, uv, idx, joints, weights) = Compact(g);
                int count = p.Length / 3;
                if (count == 0) continue;
                var min = new[] { float.MaxValue, float.MaxValue, float.MaxValue }; var max = new[] { float.MinValue, float.MinValue, float.MinValue };
                for (int i = 0; i < p.Length; i++) { min[i % 3] = Math.Min(min[i % 3], p[i]); max[i % 3] = Math.Max(max[i % 3], p[i]); }
                int pos = Accessor(Bytes(p), 34962, 5126, count, "VEC3", min, max), nor = Accessor(Bytes(n), 34962, 5126, count, "VEC3"),
                    tex = Accessor(Bytes(uv), 34962, 5126, count, "VEC2"), ind = Accessor(Bytes(idx), 34963, 5125, idx.Length, "SCALAR");
                bool alpha = g.Cutout || g.Decal;
                var pbr = new Dictionary<string, object> { ["metallicFactor"] = 0, ["roughnessFactor"] = 0.9 };
                if (g.Diffuse != null) pbr["baseColorTexture"] = new { index = Texture(g.Diffuse, alpha) };
                else pbr["baseColorFactor"] = new[] { 0.5, 0.5, 0.5, 1 };
                var material = new Dictionary<string, object> { ["pbrMetallicRoughness"] = pbr, ["doubleSided"] = true, ["alphaMode"] = g.Decal ? "BLEND" : g.Cutout ? "MASK" : "OPAQUE" };
                materials.Add(material);
                var attributes = new Dictionary<string, int> { ["POSITION"] = pos, ["NORMAL"] = nor, ["TEXCOORD_0"] = tex };
                if (rig != null) { attributes["JOINTS_0"] = Accessor(joints, 34962, 5121, count, "VEC4"); attributes["WEIGHTS_0"] = Accessor(weights, 34962, 5121, count, "VEC4", normalized: true); }
                meshes.Add(new { primitives = new[] { new { attributes, indices = ind, material = materials.Count - 1 } } });
                var node = new Dictionary<string, object> { ["name"] = part.Name, ["mesh"] = meshes.Count - 1 };
                if (rig != null) node["skin"] = 0;
                nodes.Add(node);
            }

            var roots = Enumerable.Range(0, nodes.Count).ToList();
            object skins = null; var animations = new List<object>();
            if (rig != null)
            {
                int armature = nodes.Count, first = armature + 1;
                roots.Add(armature);
                var bones = rig.Skel.S.Bones.Items;
                nodes.Add(new { name = "armature", rotation = new[] { 0, 0.70710678f, 0.70710678f, 0 }, children = bones.Where(b => b.Parent == null).Select(b => first + b.Index).ToArray() });
                foreach (var b in bones)
                {
                    var (t, r) = rig.Rest[b.Index];
                    var node = new Dictionary<string, object> { ["name"] = b.Name, ["translation"] = new[] { t.X, t.Y, t.Z }, ["rotation"] = new[] { r.X, r.Y, r.Z, r.W } };
                    var children = bones.Where(c => c.Parent == b).Select(c => first + c.Index).ToArray();
                    if (children.Length > 0) node["children"] = children;
                    nodes.Add(node);
                }
                var turn = new SharpDX.Matrix(-1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 1);
                var inverse = bones.SelectMany(b => Rig.Clean(turn * Rig.Clean(b.BindTransformInv)).ToArray()).ToArray();
                skins = new[] { new { inverseBindMatrices = Accessor(Bytes(inverse), null, 5126, bones.Length, "MAT4"), joints = bones.Select(b => first + b.Index).ToArray(), skeleton = armature } };
                foreach (var anim in rig.Anims)
                {
                    int time = Accessor(Bytes(anim.Times), null, 5126, anim.Times.Length, "SCALAR", new[] { anim.Times[0] }, new[] { anim.Times[^1] });
                    int still = Accessor(Bytes(new[] { 0f }), null, 5126, 1, "SCALAR", new[] { 0f }, new[] { 0f });
                    var samplers = new List<object>(); var channels = new List<object>();
                    void Track(int bone, string path, float[][] keys, string type)
                    {
                        bool constant = keys.All(k => k.Zip(keys[0], (a, b) => Math.Abs(a - b)).Max() < 1e-6f);
                        var used = constant ? keys[..1] : keys;
                        samplers.Add(new { input = constant ? still : time, output = Accessor(Bytes(used.SelectMany(k => k).ToArray()), null, 5126, used.Length, type), interpolation = "LINEAR" });
                        channels.Add(new { sampler = samplers.Count - 1, target = new { node = first + bone, path } });
                    }
                    foreach (var c in anim.Channels)
                    {
                        if (c.Rotations != null) Track(c.Bone, "rotation", c.Rotations.Select(q => q.ToArray()).ToArray(), "VEC4");
                        if (c.Moves != null) Track(c.Bone, "translation", c.Moves.Select(v => v.ToArray()).ToArray(), "VEC3");
                    }
                    animations.Add(new { name = anim.Name, samplers, channels });
                }
            }

            var doc = new Dictionary<string, object>
            {
                ["asset"] = new { version = "2.0", generator = "PureFX" },
                ["scene"] = 0,
                ["nodes"] = nodes, ["meshes"] = meshes, ["materials"] = materials, ["accessors"] = accessors, ["bufferViews"] = views,
                ["buffers"] = new[] { new { byteLength = bin.Length } },
            };
            doc["scenes"] = new[] { new { nodes = roots } };
            if (skins != null) doc["skins"] = skins;
            if (animations.Count > 0) doc["animations"] = animations;
            if (rig != null) doc["extras"] = new { anims = rig.Clips };
            if (textures.Count > 0)
            {
                doc["images"] = images; doc["textures"] = textures; doc["samplers"] = new[] { new { magFilter = 9729, minFilter = 9987, wrapS = 10497, wrapT = 10497 } };
                doc["extensionsUsed"] = doc["extensionsRequired"] = new[] { "EXT_texture_webp" };
            }
            var json = Padded(JsonSerializer.SerializeToUtf8Bytes(doc), (byte)' ');
            var body = Padded(bin.ToArray(), 0);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = $"{path}.{Environment.ProcessId}.tmp";
            using (var w = new BinaryWriter(File.Create(temp)))
            {
                w.Write(Encoding.ASCII.GetBytes("glTF")); w.Write(2); w.Write(12 + 8 + json.Length + 8 + body.Length);
                w.Write(json.Length); w.Write(Encoding.ASCII.GetBytes("JSON")); w.Write(json);
                w.Write(body.Length); w.Write(Encoding.ASCII.GetBytes("BIN\0")); w.Write(body);
            }
            File.Move(temp, path, true);
        }

        static (float[] p, float[] n, float[] uv, int[] idx, byte[] joints, byte[] weights) Compact(Geo g)
        {
            var map = new Dictionary<int, int>();
            var p = new List<float>(); var n = new List<float>(); var uv = new List<float>(); var idx = new int[g.T.Length]; var joints = new List<byte>(); var weights = new List<byte>();
            for (int i = 0; i < g.T.Length; i++)
            {
                int v = g.T[i];
                if (!map.TryGetValue(v, out var m))
                {
                    map[v] = m = map.Count;
                    p.Add(-g.PP[v * 3]); p.Add(g.PP[v * 3 + 2]); p.Add(g.PP[v * 3 + 1]);
                    float nx = -g.PN[v * 3], ny = g.PN[v * 3 + 2], nz = g.PN[v * 3 + 1], len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
                    if (len > 1e-6f) { n.Add(nx / len); n.Add(ny / len); n.Add(nz / len); } else { n.Add(0); n.Add(0); n.Add(1); }
                    uv.Add(g.UV[v * 2]); uv.Add(g.UV[v * 2 + 1]);
                    for (int k = 0; k < 4; k++) { joints.Add(g.BI[v * 4 + k]); weights.Add(g.BW[v * 4 + k]); }
                }
                idx[i] = m;
            }
            return (p.ToArray(), n.ToArray(), uv.ToArray(), idx, joints.ToArray(), weights.ToArray());
        }

        static byte[] Webp(Tex t, bool alpha)
        {
            int w = t.W, h = t.H; var px = t.Px;
            if (Math.Max(w, h) > MaxTexture)
            {
                double s = (double)MaxTexture / Math.Max(w, h);
                int nw = Math.Max(1, (int)(w * s)), nh = Math.Max(1, (int)(h * s));
                px = Fixes.Resample(px, w, h, nw, nh); w = nw; h = nh;
            }
            var rgba = new byte[px.Length];
            for (int i = 0; i < px.Length; i += 4) { rgba[i] = px[i + 2]; rgba[i + 1] = px[i + 1]; rgba[i + 2] = px[i]; rgba[i + 3] = alpha ? px[i + 3] : (byte)255; }
            return Studio.Webp(rgba, w, h, Quality);
        }

        static byte[] Bytes<T>(T[] a) where T : struct => MemoryMarshal.AsBytes(a.AsSpan()).ToArray();

        static byte[] Padded(byte[] b, byte fill)
        {
            int n = (b.Length + 3) & ~3; if (n == b.Length) return b;
            var o = new byte[n]; b.CopyTo(o, 0); Array.Fill(o, fill, b.Length, n - b.Length);
            return o;
        }
    }
}
