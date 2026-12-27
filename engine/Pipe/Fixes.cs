using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>Repairs for pack files that the game shows wrongly. Each one rewrites a file only when it needs it.</summary>
    public static class Fixes
    {
        const int MaxIndices = 60000;   // the game draws at most 65535 indices per part (16-bit count)

        /// <summary>Splits every model part with more than 65535 indices into parts of at most 60000, each holding only
        /// the vertices it uses; extra parts are fresh copies of the source part (same shader, layout and bones). The file
        /// is rebuilt through CodeWalker XML: a binary edited in place with changed vertex buffers drew nothing in game,
        /// the XML route is what in-game tested files used. Returns how many parts were split (0 = file untouched).</summary>
        public static int SplitParts(string path, string to = null)
        {
            var original = File.ReadAllBytes(path);
            var (data, entry) = Studio.ReadResource(path);
            var y = new YddFile(); y.Load(data, entry);
            int split = 0;
            List<string> TexNames(YddFile f) => (f.Drawables ?? Array.Empty<Drawable>()).SelectMany(d => d?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()).Select(t => t.Name).ToList();
            var names = TexNames(y);
            if (names.Any(n => (n ?? "").Any(ch => ch > 126 || ch < 32))) throw new KeepException("an embedded texture name has characters CodeWalker would change when saving: file kept as it was");
            var drs = y.Drawables ?? Array.Empty<Drawable>();
            for (int di = 0; di < drs.Length; di++)
            {
                var dr = drs[di]; var models = dr?.DrawableModels; if (models == null) continue;
                bool changed = false;
                foreach (var (lod, arr) in new[] { (0, models.High), (1, models.Med), (2, models.Low), (3, models.VLow) })
                    for (int mi = 0; mi < (arr?.Length ?? 0); mi++)
                    {
                        var model = arr[mi]; var geos = model.Geometries;
                        if (geos == null || !geos.Any(g => (g?.IndexBuffer?.Indices?.Length ?? 0) > 65535)) continue;
                        var newGeos = new List<DrawableGeometry>(); var map = new List<ushort>(); var bounds = new List<AABB_s>();
                        for (int gi = 0; gi < geos.Length; gi++)
                        {
                            var g0 = geos[gi]; var ind = g0.IndexBuffer.Indices; var vd0 = g0.VertexData; int st = vd0.VertexStride;
                            if (ind.Length > 65535)
                            {
                                // triangles in vertex order, so each piece uses a compact run of vertices: far fewer
                                // vertices end up copied into two pieces (in file order a jacket grew from 37k to 67k)
                                var src0 = ind;
                                var order0 = Enumerable.Range(0, src0.Length / 3).OrderBy(t => Math.Min(src0[t * 3], Math.Min(src0[t * 3 + 1], src0[t * 3 + 2]))).ToArray();
                                var sorted = new ushort[order0.Length * 3];
                                for (int t = 0; t < order0.Length; t++) { sorted[t * 3] = src0[order0[t] * 3]; sorted[t * 3 + 1] = src0[order0[t] * 3 + 1]; sorted[t * 3 + 2] = src0[order0[t] * 3 + 2]; }
                                ind = sorted;
                            }
                            var src = vd0.VertexBytes; var srcCount = vd0.VertexCount;
                            int parts = Math.Max(1, (ind.Length + MaxIndices - 1) / MaxIndices);
                            if (parts > 1) split++;
                            for (int part = 0; part < parts; part++)
                            {
                                var g = g0;
                                if (part > 0)
                                {
                                    // a fresh copy of the same part from the original file
                                    var yc = new YddFile(); yc.Load(data, entry);
                                    var mc = yc.Drawables[di].DrawableModels; var ac = lod == 0 ? mc.High : lod == 1 ? mc.Med : lod == 2 ? mc.Low : mc.VLow;
                                    g = ac[mi].Geometries[gi];
                                }
                                Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
                                if (parts > 1)
                                {
                                    var seg = ind.Skip(part * MaxIndices).Take(MaxIndices).ToArray();
                                    var remap = new Dictionary<ushort, ushort>(); var order = new List<ushort>(); var outI = new ushort[seg.Length];
                                    for (int q = 0; q < seg.Length; q++)
                                    {
                                        if (!remap.TryGetValue(seg[q], out var nv)) { nv = (ushort)order.Count; remap[seg[q]] = nv; order.Add(seg[q]); }
                                        outI[q] = nv;
                                    }
                                    var bytes = new byte[order.Count * st];
                                    for (int q = 0; q < order.Count; q++) Array.Copy(src, order[q] * st, bytes, q * st, st);
                                    var vdn = g.VertexData; vdn.VertexBytes = bytes; vdn.VertexCount = order.Count;
                                    g.VertexBuffer.Data1 = vdn; g.VertexBuffer.Data2 = vdn; g.VertexBuffer.VertexCount = (uint)order.Count;
                                    g.IndexBuffer.SetIndices(outI);
                                }
                                for (int v = 0; v < g.VertexData.VertexCount; v++) { var p = g.VertexData.GetVector3(v, 0); mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
                                newGeos.Add(g); map.Add(model.ShaderMapping[gi]);
                                bounds.Add(new AABB_s { Min = new Vector4(mn, 0), Max = new Vector4(mx, 0) });
                            }
                        }
                        if (newGeos.Count > 1)
                            bounds.Insert(0, bounds.Aggregate((a, b) => new AABB_s { Min = Vector4.Min(a.Min, b.Min), Max = Vector4.Max(a.Max, b.Max) }));
                        model.Geometries = newGeos.ToArray(); model.ShaderMapping = map.ToArray(); model.BoundsData = bounds.ToArray();
                        model.GeometriesCount1 = model.GeometriesCount2 = model.GeometriesCount3 = (ushort)newGeos.Count;
                        changed = true;
                    }
                if (changed) { dr.BuildAllModels(); dr.BuildVertexDecls(); }
            }
            if (split == 0) return 0;
            var tmp = Path.Combine(Path.GetTempPath(), "purefx-yddfix-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            try
            {
                var y2 = XmlYdd.GetYdd(YddXml.GetXml(y, tmp), tmp);
                var bytes = y2.Save();
                // read back: every part within the game's limits
                var back = new YddFile(); var b2 = bytes; var e2 = RpfFile.CreateResourceFileEntry(ref b2, 0); back.Load(ResourceBuilder.Decompress(b2), e2);
                foreach (var dr in back.Drawables ?? Array.Empty<Drawable>())
                    foreach (var m in dr?.AllModels ?? Array.Empty<DrawableModel>())
                        foreach (var g in m?.Geometries ?? Array.Empty<DrawableGeometry>())
                            if (g.IndexBuffer.Indices.Length > 65535 || g.VertexBuffer.VertexCount > 65535) throw new Exception("a part is still over the game's limits after splitting");
                if (!names.SequenceEqual(TexNames(back))) throw new KeepException("embedded texture names or count changed when saving: file kept as it was");
                if (Rsc.Version(bytes) != Rsc.Version(original)) throw new KeepException("resource version changed when saving: file kept as it was");
                SafeFile.WriteAllBytes(to ?? path, bytes);
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            return split;
        }

        /// <summary>Adds the mip levels textures lack (shimmering at distance, more video memory). The full-size level is
        /// kept byte for byte; the smaller levels are made from it and compressed in the texture's own format.
        /// Returns how many textures got mips (0 = file untouched).</summary>
        public static int AddMips(string path, string to = null)
        {
            var (data, entry) = Studio.ReadResource(path);
            var y = new YtdFile(); y.Load(data, entry);
            int fixedCount = 0;
            foreach (var t in y.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>())
            {
                if (t.Levels > 1 || Math.Max(t.Width, t.Height) <= 4 || t.Data?.FullData == null) continue;
                if (t.Format is TextureFormat.D3DFMT_A8B8G8R8 or TextureFormat.D3DFMT_X8R8G8B8) continue;   // mips would come out in another byte order
                var fmt = Format(t.Format); if (fmt == null) continue;   // formats without a known encoder stay as they are
                int levels = 1; while (Math.Max(t.Width >> levels, t.Height >> levels) >= 4) levels++;
                var px = Pixels(t);
                if (px == null) continue;
                byte[][] mips;
                if (fmt == BCnEncoder.Shared.CompressionFormat.Bgra)
                    mips = BoxMips(px, t.Width, t.Height, levels);
                else
                {
                    var enc = new BCnEncoder.Encoder.BcEncoder(fmt.Value);
                    enc.OutputOptions.GenerateMipMaps = true; enc.OutputOptions.MaxMipMapLevel = levels;
                    enc.OutputOptions.Quality = BCnEncoder.Encoder.CompressionQuality.Balanced;
                    mips = enc.EncodeToRawBytes(px, t.Width, t.Height, BCnEncoder.Encoder.PixelFormat.Bgra32);
                }
                int top = t.Data.FullData.Length;
                var full = new List<byte>(t.Data.FullData);   // level 0 exactly as it was
                for (int l = 1; l < mips.Length && l < levels; l++) full.AddRange(mips[l]);
                t.Data.FullData = full.ToArray(); t.Levels = (byte)Math.Min(levels, mips.Length);
                fixedCount++;
            }
            if (fixedCount > 0) SafeFile.WriteAllBytes(to ?? path, y.Save());
            return fixedCount;
        }

        /// <summary>Texture settings of a run. MaxSize: 0 = any size, else width and height are brought down to it.
        /// Compression: off (formats kept), light (uncompressed textures to BC7), balanced (light + DXT5 / DXT3 whose alpha
        /// is unused to DXT1), small (everything else to DXT1, or DXT5 where alpha is used; DXT5 / DXT3 as in balanced).
        /// DXT5 / DXT3 become DXT1 only without loss (Dxt1: the colour blocks moved as they are); any other keeps its
        /// format. Normal maps (BC5/BC4) keep their
        /// format: compressing them differently breaks the lighting. Mips: add the mip levels a texture lacks.</summary>
        public sealed record TextureSettings(int MaxSize, string Compression, bool Mips);

        /// <summary>One texture dictionary under the settings. Textures that need nothing are left as they are; dropping
        /// mip levels (resize of a texture that has them) copies the smaller levels byte for byte; anything else decodes
        /// the texture once, scales it, and encodes it with fresh mips. Returns (textures changed, bytes before, after).</summary>
        public static (int changed, long before, long after, long memBefore, long memAfter) Textures(string path, TextureSettings s, string to = null)
        {
            long before = new FileInfo(path).Length;
            var original = File.ReadAllBytes(path);
            long memBefore = Rsc.Memory(original);
            var (data, entry) = Studio.ReadResource(path);
            if (path.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase)) return EmbeddedTextures(path, original, data, entry, s, to);
            var y = new YtdFile(); y.Load(data, entry);
            var all = y.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
            // CodeWalker writes texture names as UTF-8: a name with other bytes (e.g. 0xD7 "x") would change and the
            // game would not find the texture any more, so such a file is never rewritten
            if (all.Any(t => (t.Name ?? "").Any(ch => ch > 126 || ch < 32))) throw new KeepException("a texture name has characters CodeWalker would change when saving: file kept as it was");
            var names = all.Select(t => t.Name).ToList();
            int changed = FixList(all, s);
            if (changed == 0) return (0, before, before, memBefore, memBefore);
            var bytes = y.Save();
            long memAfter = Rsc.Memory(bytes);
            // never ship a file that takes more memory, or lost / renamed a texture
            if (memAfter > memBefore) throw new KeepException($"would take more memory ({memBefore / 1048576.0:F1} -> {memAfter / 1048576.0:F1} MiB): file kept as it was");
            var back = new YtdFile(); var b2 = bytes; var e2 = RpfFile.CreateResourceFileEntry(ref b2, 0); back.Load(ResourceBuilder.Decompress(b2), e2);
            var names2 = (back.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()).Select(t => t.Name).ToList();
            if (!names.SequenceEqual(names2)) throw new KeepException("texture names or count changed when saving: file kept as it was");
            if (Rsc.Version(bytes) != Rsc.Version(original)) throw new KeepException("resource version changed when saving: file kept as it was");
            SafeFile.WriteAllBytes(to ?? path, bytes);
            return (changed, before, bytes.Length, memBefore, memAfter);
        }

        /// <summary>The textures a model file carries inside it (each drawable's own texture dictionary).</summary>
        static Texture[] Embedded(YddFile f) => (f.Drawables ?? Array.Empty<Drawable>()).SelectMany(d => d?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()).ToArray();

        /// <summary>Geometry fingerprint used to prove a re-saved model kept every part: vertex and index counts per part.</summary>
        static string Shape(YddFile f) => string.Join(",", (f.Drawables ?? Array.Empty<Drawable>()).SelectMany(d => d?.AllModels ?? Array.Empty<DrawableModel>())
            .SelectMany(m => m?.Geometries ?? Array.Empty<DrawableGeometry>()).Select(g => $"{g?.VertexData?.VertexCount ?? 0}/{g?.IndexBuffer?.Indices?.Length ?? 0}"));

        /// <summary>Textures embedded in a model file (.ydd) under the same settings as a .ytd: many packs carry a model's
        /// textures inside it, uncompressed, which left 64 MiB models of 18 vertices untouched. The file is rebuilt through
        /// CodeWalker XML (the route in-game tested model files used) and kept only when every part, every texture name
        /// and the resource version come back the same and the memory went down.</summary>
        static (int, long, long, long, long) EmbeddedTextures(string path, byte[] original, byte[] data, RpfFileEntry entry, TextureSettings s, string to)
        {
            long before = original.Length, memBefore = Rsc.Memory(original);
            var y = new YddFile(); y.Load(data, entry);
            var all = Embedded(y);
            if (all.Length == 0) return (0, before, before, memBefore, memBefore);
            if (all.Any(t => (t.Name ?? "").Any(ch => ch > 126 || ch < 32))) throw new KeepException("an embedded texture name has characters CodeWalker would change when saving: file kept as it was");
            var names = all.Select(t => t.Name).ToList(); var shape = Shape(y);
            int changed = FixList(all, s);
            if (changed == 0) return (0, before, before, memBefore, memBefore);
            var tmp = Path.Combine(Path.GetTempPath(), "purefx-yddtex-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            try
            {
                var bytes = XmlYdd.GetYdd(YddXml.GetXml(y, tmp), tmp).Save();
                long memAfter = Rsc.Memory(bytes);
                if (memAfter > memBefore) throw new KeepException($"would take more memory ({memBefore / 1048576.0:F1} -> {memAfter / 1048576.0:F1} MiB): file kept as it was");
                var back = new YddFile(); var b2 = bytes; var e2 = RpfFile.CreateResourceFileEntry(ref b2, 0); back.Load(ResourceBuilder.Decompress(b2), e2);
                var names2 = Embedded(back).Select(t => t.Name).ToList();
                // the XML route sorts each dictionary by name hash (how the game looks textures up): compare as sets
                if (!names.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(names2.OrderBy(n => n, StringComparer.Ordinal))) throw new KeepException($"embedded texture names or count changed when saving ({string.Join(", ", names)} -> {string.Join(", ", names2)}): file kept as it was");
                if (Shape(back) != shape) throw new KeepException("model parts changed when saving: file kept as it was");
                if (Rsc.Version(bytes) != Rsc.Version(original)) throw new KeepException("resource version changed when saving: file kept as it was");
                SafeFile.WriteAllBytes(to ?? path, bytes);
                return (changed, before, bytes.Length, memBefore, memAfter);
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        /// <summary>Applies the settings to a list of textures in place. Returns how many changed.</summary>
        static int FixList(Texture[] all, TextureSettings s)
        {
            var touched = new HashSet<Texture>();
            foreach (var t in all)
            {
                if (t.Data?.FullData == null || Format(t.Format) == null) continue;
                // a block texture stored with its whole block row as Stride (many packs' tools do that): CodeWalker reads four
                // times its data, the real levels first, and would write all of it back when the file is saved
                if (Block(t.Format) && t.Stride == RowBytes(t.Format, t.Width) && t.Stride != Stride(t.Format, t.Width, t.Height))
                {
                    int real = 0; for (int l = 0; l < t.Levels; l++) real += MipBytes(t, l);
                    if (t.Data.FullData.Length > real) t.Data.FullData = t.Data.FullData[..real];
                    t.Stride = (ushort)Stride(t.Format, t.Width, t.Height);
                }
                // render targets, palettes, emissive / glow and lightmaps stay byte for byte (a script_rt texture given mips
                // can crash players); textures under 256 px don't need mips
                if (Protected.IsMatch(t.Name ?? "")) continue;
                // normal maps: BC5/BC4, or named so ("Normal_Base_color" is a colour texture, not a normal map)
                bool normal = t.Format is TextureFormat.D3DFMT_ATI2 or TextureFormat.D3DFMT_ATI1 ||
                    (NormalName.IsMatch(t.Name ?? "") && !ColourName.IsMatch(t.Name ?? ""));
                int drop = 0;
                if (s.MaxSize > 0) while (Math.Max(t.Width >> drop, t.Height >> drop) > s.MaxSize && Math.Min(t.Width >> drop, t.Height >> drop) > 4) drop++;
                bool needMips = s.Mips && t.Levels <= 1 && Math.Max(t.Width, t.Height) >= 256;
                // block-compressed sides must be multiples of 4 (anything else crashes or draws blank): a texture that is not
                // gets resampled to the multiple of 4 below its size; one brought down to the cap the same (2532 x 2052
                // halves to 1266 x 1026)
                bool badSides = Block(t.Format) && (t.Width % 4 != 0 || t.Height % 4 != 0);
                bool halvesBad = Block(t.Format) && drop > 0 && ((t.Width >> drop) % 4 != 0 || (t.Height >> drop) % 4 != 0);
                bool uncompressed = t.Format is TextureFormat.D3DFMT_A8R8G8B8 or TextureFormat.D3DFMT_X8R8G8B8 or TextureFormat.D3DFMT_A8B8G8R8;
                // which format the texture should end in (alpha use is only known after decoding: decided below)
                // an uncompressed normal map may go to BC7 (keeps all four channels at high quality); never to DXT1
                bool maybeChange = normal ? uncompressed && s.Compression != "off" : s.Compression switch
                {
                    "light" => uncompressed,
                    "balanced" => uncompressed || t.Format is TextureFormat.D3DFMT_DXT5 or TextureFormat.D3DFMT_DXT3,
                    "small" => t.Format != TextureFormat.D3DFMT_DXT1,
                    _ => false,
                };
                if (drop == 0 && !needMips && !maybeChange && !badSides) continue;
                // mips alone in the same format only add memory (about a third): never done on their own, memory must go down
                if (drop == 0 && !maybeChange && !badSides) continue;
                if (!maybeChange && !needMips && !halvesBad && drop > 0 && drop < t.Levels)
                {
                    // resize by dropping the largest mip levels: the smaller ones are copied as they are
                    int off = 0; for (int i = 0; i < drop; i++) off += MipBytes(t, i);
                    t.Data.FullData = t.Data.FullData[off..];
                    t.Width = (ushort)Math.Max(1, t.Width >> drop); t.Height = (ushort)Math.Max(1, t.Height >> drop); t.Levels = (byte)(t.Levels - drop); t.Stride = (ushort)Stride(t.Format, t.Width, t.Height);
                    touched.Add(t); continue;
                }
                bool exactOnly = !normal && t.Format is TextureFormat.D3DFMT_DXT5 or TextureFormat.D3DFMT_DXT3 && s.Compression is "balanced" or "small";
                if (exactOnly && !badSides && !halvesBad && drop < t.Levels && Dxt1.From(t, drop, out int kept, out _) is byte[] dxt1)
                {
                    int dw = Math.Max(1, t.Width >> drop), dh = Math.Max(1, t.Height >> drop);
                    t.Format = TextureFormat.D3DFMT_DXT1; t.Width = (ushort)dw; t.Height = (ushort)dh; t.Levels = (byte)(kept - drop);
                    t.Stride = (ushort)Stride(t.Format, dw, dh); t.Data.FullData = dxt1;
                    if (needMips)
                    {
                        int ml = 1; while (Math.Max(dw >> ml, dh >> ml) >= 4) ml++;
                        var made = Encode(Pixels(t), dw, dh, t.Format, Format(t.Format).Value, ml);
                        var chain = new List<byte>(dxt1); for (int l = 1; l < made.Length && l < ml; l++) chain.AddRange(made[l]);
                        t.Levels = (byte)Math.Min(ml, made.Length); t.Data.FullData = chain.ToArray();
                    }
                    touched.Add(t); continue;
                }
                var px = Pixels(t);
                if (px == null) continue;
                int w = t.Width, h = t.Height;
                for (int i = 0; i < drop; i++) { px = Half(px, w, h); w = Math.Max(1, w >> 1); h = Math.Max(1, h >> 1); }
                bool alpha = false; for (int i = 3; i < px.Length; i += 4) if (px[i] < 250) { alpha = true; break; }
                var target = t.Format;
                if (normal) { if (uncompressed && s.Compression != "off") target = TextureFormat.D3DFMT_BC7; }
                else
                    switch (s.Compression)
                    {
                        case "light": if (uncompressed) target = TextureFormat.D3DFMT_BC7; break;
                        case "balanced":
                            if (uncompressed) target = TextureFormat.D3DFMT_BC7;
                            break;
                        case "small": target = exactOnly ? (alpha && t.Format == TextureFormat.D3DFMT_DXT3 ? TextureFormat.D3DFMT_DXT5 : t.Format) : alpha ? TextureFormat.D3DFMT_DXT5 : TextureFormat.D3DFMT_DXT1; break;
                    }
                // pixels come out as B, G, R, A: an uncompressed texture is written back in that layout (A8R8G8B8)
                if (target is TextureFormat.D3DFMT_A8B8G8R8 or TextureFormat.D3DFMT_X8R8G8B8) target = TextureFormat.D3DFMT_A8R8G8B8;
                if (target == t.Format && drop == 0 && !needMips && !badSides) continue;   // nothing to gain (a DXT5 that does use its alpha)
                if (Block(target) && (w % 4 != 0 || h % 4 != 0)) { int nw = Math.Max(4, w & ~3), nh = Math.Max(4, h & ~3); px = Resample(px, w, h, nw, nh); w = nw; h = nh; }
                int levels = 1; while (Math.Max(w >> levels, h >> levels) >= 4) levels++;
                if (t.Levels <= 1 && !s.Mips) levels = 1;
                // only the sides fixed: keep the level count (mips on top would add memory and get the whole file refused)
                if (drop == 0 && target == t.Format && t.Levels <= 1) levels = 1;
                var mips = Encode(px, w, h, target, Format(target).Value, levels);
                var full = new List<byte>();
                // same format, same size, only mips missing: keep the full-size level exactly as it was
                if (target == t.Format && drop == 0 && w == t.Width && h == t.Height) full.AddRange(t.Data.FullData.AsSpan(0, MipBytes(t, 0)).ToArray()); else full.AddRange(mips[0]);
                for (int l = 1; l < mips.Length && l < levels; l++) full.AddRange(mips[l]);
                t.Format = target; t.Width = (ushort)w; t.Height = (ushort)h; t.Levels = (byte)Math.Min(levels, mips.Length);
                t.Stride = (ushort)Stride(target, w, h); t.Data.FullData = full.ToArray();
                touched.Add(t);
            }
            return touched.Count;
        }

        /// <summary>texconv (DirectXTex) next to the engine: encodes BC7 on the GPU in well under a
        /// second where the CPU encoder took 20-60 s per 2048 texture. Null when not available (the CPU encoder is used).</summary>
        static readonly string TexconvExe = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "texconv.exe"),
        }.FirstOrDefault(File.Exists);
        static readonly SemaphoreSlim TexconvGate = new(2, 2);   // the GPU encoder gains nothing from more at once

        /// <summary>BGRA level 0 -> mip chain in a block format, through texconv. Null when texconv is missing or failed.</summary>
        static byte[][] Texconv(byte[] bgra, int w, int h, TextureFormat target, int levels)
        {
            if (TexconvExe == null) return null;
            string f = target switch { TextureFormat.D3DFMT_BC7 => "BC7_UNORM", TextureFormat.D3DFMT_DXT1 => "BC1_UNORM", TextureFormat.D3DFMT_DXT5 => "BC3_UNORM", TextureFormat.D3DFMT_DXT3 => "BC2_UNORM", TextureFormat.D3DFMT_ATI1 => "BC4_UNORM", TextureFormat.D3DFMT_ATI2 => "BC5_UNORM", _ => null };
            if (f == null) return null;
            var dir = Path.Combine(Path.GetTempPath(), "purefx-texconv-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try
            {
                // uncompressed A8R8G8B8 DDS in: the bytes are already B, G, R, A
                var src = Path.Combine(dir, "in.dds");
                using (var bw = new BinaryWriter(File.Create(src)))
                {
                    bw.Write(0x20534444u); bw.Write(124u); bw.Write(0x1u | 0x2u | 0x4u | 0x1000u | 0x8u); bw.Write((uint)h); bw.Write((uint)w); bw.Write((uint)(w * 4)); bw.Write(0u); bw.Write(1u);
                    for (int i = 0; i < 11; i++) bw.Write(0u);
                    bw.Write(32u); bw.Write(0x41u); bw.Write(0u); bw.Write(32u); bw.Write(0x00FF0000u); bw.Write(0x0000FF00u); bw.Write(0x000000FFu); bw.Write(0xFF000000u);
                    bw.Write(0x1000u); bw.Write(0u); bw.Write(0u); bw.Write(0u); bw.Write(0u);
                    bw.Write(bgra, 0, w * h * 4);
                }
                TexconvGate.Wait();
                try
                {
                    var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(TexconvExe, $"-nologo -y -f {f} -m {levels} -dx10 -o \"{dir}\" -sx _out \"{src}\"") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
                    p.StandardOutput.ReadToEnd(); p.WaitForExit(120000);
                    if (p.ExitCode != 0) return null;
                }
                finally { TexconvGate.Release(); }
                var outF = Path.Combine(dir, "in_out.dds"); if (!File.Exists(outF)) return null;
                var dds = File.ReadAllBytes(outF);
                int off = 4 + 124 + (BitConverter.ToUInt32(dds, 84) == 0x30315844u ? 20 : 0);   // "DX10" header after the main one
                int mipCount = Math.Max(1, (int)BitConverter.ToUInt32(dds, 28));
                var r = new byte[mipCount][];
                for (int l = 0; l < mipCount; l++)
                {
                    int lw = Math.Max(1, w >> l), lh = Math.Max(1, h >> l);
                    int n = RowBytes(target, lw) * Math.Max(1, (lh + 3) / 4);
                    if (off + n > dds.Length) return null;
                    r[l] = dds[off..(off + n)]; off += n;
                }
                return r;
            }
            catch { return null; }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        /// <summary>Textures that must stay byte for byte (render targets, palettes, emissive, glow, lightmaps).</summary>
        static readonly System.Text.RegularExpressions.Regex NormalName = new(@"normal|_n$|_nrm|_nm$|_norm", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex ColourName = new(@"base|diff|albedo|colou?r", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        public static readonly System.Text.RegularExpressions.Regex Protected = new(@"emis|glow|script_rt|lightmap|_pal$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>A fix that was not applied on purpose: the file stays exactly as it was.</summary>
        public sealed class KeepException : Exception { public KeepException(string m) : base(m) { } }

        /// <summary>BGRA at half size (2x2 average).</summary>
        static byte[] Half(byte[] p, int w, int h)
        {
            int nw = Math.Max(1, w >> 1), nh = Math.Max(1, h >> 1); var o = new byte[nw * nh * 4];
            for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++) for (int c = 0; c < 4; c++)
            {
                int s = 0;
                for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++) s += p[(Math.Min(h - 1, y * 2 + dy) * w + Math.Min(w - 1, x * 2 + dx)) * 4 + c];
                o[(y * nw + x) * 4 + c] = (byte)((s + 2) / 4);
            }
            return o;
        }

        /// <summary>Bilinear resample of BGRA pixels to another size (sides to multiples of 4).</summary>
        public static byte[] Resample(byte[] p, int w, int h, int nw, int nh)
        {
            var o = new byte[nw * nh * 4];
            for (int y = 0; y < nh; y++)
            {
                double sy = Math.Max(0, (y + 0.5) * h / nh - 0.5); int y0 = Math.Min(h - 1, (int)sy), y1 = Math.Min(h - 1, y0 + 1); double fy = sy - y0;
                for (int x = 0; x < nw; x++)
                {
                    double sx = Math.Max(0, (x + 0.5) * w / nw - 0.5); int x0 = Math.Min(w - 1, (int)sx), x1 = Math.Min(w - 1, x0 + 1); double fx = sx - x0;
                    for (int c = 0; c < 4; c++)
                    {
                        double a = p[(y0 * w + x0) * 4 + c] * (1 - fx) + p[(y0 * w + x1) * 4 + c] * fx;
                        double b = p[(y1 * w + x0) * 4 + c] * (1 - fx) + p[(y1 * w + x1) * 4 + c] * fx;
                        o[(y * nw + x) * 4 + c] = (byte)Math.Round(a * (1 - fy) + b * fy);
                    }
                }
            }
            return o;
        }

        static bool Block(TextureFormat f) => f is TextureFormat.D3DFMT_DXT1 or TextureFormat.D3DFMT_ATI1 or TextureFormat.D3DFMT_DXT3 or TextureFormat.D3DFMT_DXT5 or TextureFormat.D3DFMT_ATI2 or TextureFormat.D3DFMT_BC7;

        /// <summary>The Stride a GTA V texture stores: the first level's bytes divided by its height, so for block formats a
        /// quarter of a block row (Rockstar's DXT1 512 x 512: 256; CodeWalker's DDS import does the same). CodeWalker reads
        /// a texture's data as Stride x Height per level.</summary>
        public static int Stride(TextureFormat f, int w, int h) => RowBytes(f, w) * (Block(f) ? Math.Max(1, (h + 3) / 4) : h) / Math.Max(1, h);

        public static int RowBytes(TextureFormat f, int w) => f switch
        {
            TextureFormat.D3DFMT_DXT1 or TextureFormat.D3DFMT_ATI1 => Math.Max(1, (w + 3) / 4) * 8,
            TextureFormat.D3DFMT_DXT3 or TextureFormat.D3DFMT_DXT5 or TextureFormat.D3DFMT_ATI2 or TextureFormat.D3DFMT_BC7 => Math.Max(1, (w + 3) / 4) * 16,
            TextureFormat.D3DFMT_A8R8G8B8 or TextureFormat.D3DFMT_X8R8G8B8 or TextureFormat.D3DFMT_A8B8G8R8 => w * 4,
            TextureFormat.D3DFMT_L8 or TextureFormat.D3DFMT_A8 => w,
            _ => throw new Exception($"format {f} not supported"),
        };

        public static int MipBytes(Texture t, int mip)
        {
            int w = Math.Max(1, t.Width >> mip), h = Math.Max(1, t.Height >> mip);
            return RowBytes(t.Format, w) * (Block(t.Format) ? Math.Max(1, (h + 3) / 4) : h);
        }

        static BCnEncoder.Shared.CompressionFormat? Format(TextureFormat f) => f switch
        {
            TextureFormat.D3DFMT_DXT1 => BCnEncoder.Shared.CompressionFormat.Bc1WithAlpha,
            TextureFormat.D3DFMT_DXT3 => BCnEncoder.Shared.CompressionFormat.Bc2,
            TextureFormat.D3DFMT_DXT5 => BCnEncoder.Shared.CompressionFormat.Bc3,
            TextureFormat.D3DFMT_ATI1 => BCnEncoder.Shared.CompressionFormat.Bc4,
            TextureFormat.D3DFMT_ATI2 => BCnEncoder.Shared.CompressionFormat.Bc5,
            TextureFormat.D3DFMT_BC7 => BCnEncoder.Shared.CompressionFormat.Bc7,
            // the other 32-bit layouts decode the same way; they are written back as A8R8G8B8 (see Textures)
            TextureFormat.D3DFMT_A8R8G8B8 or TextureFormat.D3DFMT_A8B8G8R8 or TextureFormat.D3DFMT_X8R8G8B8 => BCnEncoder.Shared.CompressionFormat.Bgra,
            _ => null,
        };

        /// <summary>Level 0 of a texture as BGRA. CodeWalker's decoder throws "Mipmap not in texture" on block-compressed
        /// textures whose sides are not multiples of 4 (1024 x 1902): those are decoded here over whole blocks and cropped.</summary>
        public static byte[] Pixels(Texture t)
        {
            if (t.Format == TextureFormat.D3DFMT_BC7) return Bc7(t);
            try { return CodeWalker.Utils.DDSIO.GetPixels(t, 0); }
            catch (Exception) when (Block(t.Format))
            {
                var f = Format(t.Format).Value;
                // some exporters stored only the whole block rows (1902 high: 475 rows, not 476): use the rows that are
                // there and repeat the last pixel row below them
                int bw = (t.Width + 3) & ~3, rb = RowBytes(t.Format, t.Width);
                int rows = Math.Min((t.Height + 3) / 4, t.Data.FullData.Length / rb), bh = rows * 4;
                if (rows == 0) throw new Exception("texture has no data");
                var c = new BCnEncoder.Decoder.BcDecoder().DecodeRaw(t.Data.FullData[..(rows * rb)], bw, bh, f);
                var px = new byte[t.Width * t.Height * 4];
                for (int y = 0; y < t.Height; y++)
                    for (int x = 0; x < t.Width; x++)
                    {
                        var q = c[Math.Min(y, bh - 1) * bw + x]; int o = (y * t.Width + x) * 4;
                        px[o] = q.b; px[o + 1] = q.g; px[o + 2] = q.r; px[o + 3] = q.a;
                    }
                return px;
            }
        }

        public static byte[] Bc7(Texture t)
        {
            // level 0 only: the decoder refuses a buffer holding the mips too (every BC7 texture with mips failed here)
            var c = new BCnEncoder.Decoder.BcDecoder().DecodeRaw(t.Data.FullData[..MipBytes(t, 0)], t.Width, t.Height, BCnEncoder.Shared.CompressionFormat.Bc7);
            var px = new byte[t.Width * t.Height * 4];
            for (int i = 0; i < c.Length; i++) { px[i * 4] = c[i].b; px[i * 4 + 1] = c[i].g; px[i * 4 + 2] = c[i].r; px[i * 4 + 3] = c[i].a; }
            return px;
        }

        /// <summary>Puts new BGRA pixels into a texture in the given format, with a full mip chain; sides are brought to
        /// multiples of 4 for block formats.</summary>
        public static void Replace(Texture t, byte[] px, int w, int h, TextureFormat target)
        {
            if (target is TextureFormat.D3DFMT_A8B8G8R8 or TextureFormat.D3DFMT_X8R8G8B8) target = TextureFormat.D3DFMT_A8R8G8B8;
            if (Format(target) == null) target = TextureFormat.D3DFMT_DXT5;
            if (Block(target) && (w % 4 != 0 || h % 4 != 0)) { int nw = Math.Max(4, w & ~3), nh = Math.Max(4, h & ~3); px = Resample(px, w, h, nw, nh); w = nw; h = nh; }
            int levels = 1; while (Math.Max(w >> levels, h >> levels) >= 4) levels++;
            var fmt = Format(target) ?? throw new Exception($"format {target} not supported");
            var mips = Encode(px, w, h, target, fmt, levels);
            var full = new List<byte>(); for (int l = 0; l < mips.Length && l < levels; l++) full.AddRange(mips[l]);
            t.Format = target; t.Width = (ushort)w; t.Height = (ushort)h; t.Levels = (byte)Math.Min(levels, mips.Length);
            t.Stride = (ushort)Stride(target, w, h); t.Data.FullData = full.ToArray();
        }

        static byte[][] Encode(byte[] px, int w, int h, TextureFormat target, BCnEncoder.Shared.CompressionFormat fmt, int levels)
        {
            if (fmt == BCnEncoder.Shared.CompressionFormat.Bgra) return BoxMips(px, w, h, levels);
            if (Texconv(px, w, h, target, levels) is { } mips) return mips;
            var enc = new BCnEncoder.Encoder.BcEncoder(fmt);
            enc.OutputOptions.GenerateMipMaps = levels > 1; enc.OutputOptions.MaxMipMapLevel = levels;
            // on the CPU, BC7 at "balanced" needs about a minute per 2048 texture; "fast" is still far better than DXT1
            enc.OutputOptions.Quality = target == TextureFormat.D3DFMT_BC7 ? BCnEncoder.Encoder.CompressionQuality.Fast : BCnEncoder.Encoder.CompressionQuality.Balanced;
            return enc.EncodeToRawBytes(px, w, h, BCnEncoder.Encoder.PixelFormat.Bgra32);
        }

        /// <summary>Uncompressed BGRA mip chain by 2x2 averaging.</summary>
        static byte[][] BoxMips(byte[] px, int w, int h, int levels)
        {
            var r = new byte[levels][]; r[0] = px;
            for (int l = 1; l < levels; l++)
            {
                int pw = Math.Max(1, w >> (l - 1)), ph = Math.Max(1, h >> (l - 1)), nw = Math.Max(1, pw >> 1), nh = Math.Max(1, ph >> 1);
                var p = r[l - 1]; var o = new byte[nw * nh * 4];
                for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++) for (int c = 0; c < 4; c++)
                {
                    int s = 0, n = 0;
                    for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++)
                    { int sx = Math.Min(pw - 1, x * 2 + dx), sy = Math.Min(ph - 1, y * 2 + dy); s += p[(sy * pw + sx) * 4 + c]; n++; }
                    o[(y * nw + x) * 4 + c] = (byte)(s / n);
                }
                r[l] = o;
            }
            return r;
        }
    }
}
