using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>A texture kept as 8-bit BGRA, sampled bilinearly and converted to linear light.</summary>
    public sealed class Tex
    {
        public int W, H; public byte[] Px;   // BGRA
        public bool HasAlpha;                // some texel is less than half opaque
        int masks = -1;

        /// <summary>Holds hair masks (green = shade, red = highlight), not colours: blue is near 0 almost everywhere and
        /// green well above it. Measured on the game: mask textures 92-100 % low blue with green 45-73 above blue; base
        /// hair (real colours), very dark hair and palette-free clothing fail it.</summary>
        public bool Masks
        {
            get
            {
                if (masks >= 0) return masks == 1;
                long g = 0, b = 0; int n = 0, lowB = 0;
                for (int i = 0; i + 3 < Px.Length; i += 4)
                {
                    if (Px[i + 3] < 128) continue;
                    n++; b += Px[i]; g += Px[i + 1];
                    if (Px[i] < 24) lowB++;
                }
                bool m = n > 0 && lowB >= n * 0.9 && (g - b) >= 25L * n;
                masks = m ? 1 : 0;
                return m;
            }
        }

        static readonly float[] Lin = Enumerable.Range(0, 256).Select(i => { double c = i / 255.0; return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4)); }).ToArray();

        /// <summary>The first mip level no bigger than maxSize (pictures never need more texels than pixels).</summary>
        public static Tex From(Texture t, int maxSize = 2048)
        {
            int mip = 0;
            while (mip + 1 < t.Levels && (t.Width >> mip) > maxSize) mip++;
            byte[] px;
            try { px = t.Format == TextureFormat.D3DFMT_BC7 ? Bc7(t, mip) : CodeWalker.Utils.DDSIO.GetPixels(t, mip); }
            catch (Exception) { px = null; }
            if (px == null)
            {
                // a texture whose stored mip levels are shorter than it claims ("Mipmap not in texture!"): its full level
                // through the engine's own decoder
                px = Fixes.Pixels(t) ?? throw new Exception($"texture {t.Name}: {t.Format} {t.Width}x{t.Height} could not be decoded");
                return new Tex { W = t.Width, H = t.Height, Px = px, HasAlpha = px.Where((b, i) => (i & 3) == 3).Any(b => b < 128) };
            }
            var x = new Tex { W = Math.Max(1, t.Width >> mip), H = Math.Max(1, t.Height >> mip), Px = px };
            for (int i = 3; i < px.Length; i += 4) if (px[i] < 128) { x.HasAlpha = true; break; }
            return x;
        }

        /// <summary>BC7 mip level as BGRA (CodeWalker's decoder has no BC7; custom packs often use it).</summary>
        static byte[] Bc7(Texture t, int mip)
        {
            var data = t.Data?.FullData; if (data == null) return null;
            int off = 0;
            for (int i = 0; i < mip; i++) off += Math.Max(1, ((t.Width >> i) + 3) / 4) * Math.Max(1, ((t.Height >> i) + 3) / 4) * 16;
            int w = Math.Max(1, t.Width >> mip), h = Math.Max(1, t.Height >> mip), len = Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * 16;
            if (off + len > data.Length) return null;
            var c = new BCnEncoder.Decoder.BcDecoder().DecodeRaw(data[off..(off + len)], w, h, BCnEncoder.Shared.CompressionFormat.Bc7);
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { px[i * 4] = c[i].b; px[i * 4 + 1] = c[i].g; px[i * 4 + 2] = c[i].r; px[i * 4 + 3] = c[i].a; }
            return px;
        }

        /// <summary>Linear RGB and alpha at (u, v), wrapping.</summary>
        public Vector4 Sample(float u, float v)
        {
            float fx = (u - MathF.Floor(u)) * W - 0.5f, fy = (v - MathF.Floor(v)) * H - 0.5f;
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy); float ax = fx - x0, ay = fy - y0;
            int X(int x) => ((x % W) + W) % W; int Y(int y) => ((y % H) + H) % H;
            int i00 = (Y(y0) * W + X(x0)) * 4, i10 = (Y(y0) * W + X(x0 + 1)) * 4, i01 = (Y(y0 + 1) * W + X(x0)) * 4, i11 = (Y(y0 + 1) * W + X(x0 + 1)) * 4;
            float w00 = (1 - ax) * (1 - ay), w10 = ax * (1 - ay), w01 = (1 - ax) * ay, w11 = ax * ay;
            var p = Px;
            return new Vector4(
                Lin[p[i00 + 2]] * w00 + Lin[p[i10 + 2]] * w10 + Lin[p[i01 + 2]] * w01 + Lin[p[i11 + 2]] * w11,
                Lin[p[i00 + 1]] * w00 + Lin[p[i10 + 1]] * w10 + Lin[p[i01 + 1]] * w01 + Lin[p[i11 + 1]] * w11,
                Lin[p[i00]] * w00 + Lin[p[i10]] * w10 + Lin[p[i01]] * w01 + Lin[p[i11]] * w11,
                (p[i00 + 3] * w00 + p[i10 + 3] * w10 + p[i01 + 3] * w01 + p[i11 + 3] * w11) / 255f);
        }

        /// <summary>Raw (not linearised) value at (u, v) in 0..1, bilinear, wrapping: for normal maps.</summary>
        public Vector3 SampleRaw(float u, float v)
        {
            float fx = (u - MathF.Floor(u)) * W - 0.5f, fy = (v - MathF.Floor(v)) * H - 0.5f;
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy); float ax = fx - x0, ay = fy - y0;
            int X(int x) => ((x % W) + W) % W; int Y(int y) => ((y % H) + H) % H;
            int i00 = (Y(y0) * W + X(x0)) * 4, i10 = (Y(y0) * W + X(x0 + 1)) * 4, i01 = (Y(y0 + 1) * W + X(x0)) * 4, i11 = (Y(y0 + 1) * W + X(x0 + 1)) * 4;
            float w00 = (1 - ax) * (1 - ay), w10 = ax * (1 - ay), w01 = (1 - ax) * ay, w11 = ax * ay;
            var p = Px;
            return new Vector3(p[i00 + 2] * w00 + p[i10 + 2] * w10 + p[i01 + 2] * w01 + p[i11 + 2] * w11,
                               p[i00 + 1] * w00 + p[i10 + 1] * w10 + p[i01 + 1] * w01 + p[i11 + 1] * w11,
                               p[i00] * w00 + p[i10] * w10 + p[i01] * w01 + p[i11] * w11) / 255f;
        }

        /// <summary>Alpha only (for the cutout test while rasterizing).</summary>
        public float Alpha(float u, float v)
        {
            int x = (int)((u - MathF.Floor(u)) * W), y = (int)((v - MathF.Floor(v)) * H);
            return Px[(Math.Min(y, H - 1) * W + Math.Min(x, W - 1)) * 4 + 3] / 255f;
        }
    }

    /// <summary>One draw call of a ped drawable: its vertices (bind pose, then posed), triangles and look.</summary>
    public sealed class Geo
    {
        public float[] P, N, UV;   // bind pose position and normal (xyz), uv
        public float[] Tan;        // tangent xyz + handedness per vertex (null = none)
        public byte[] BI, BW;      // 4 skeleton bone indices + 4 weights (sum 255) per vertex
        public int[] T;
        public float[] PP, PN, PT; // posed position, normal, tangent
        public Tex Diffuse;        // null = body grey
        public Tex Bump;           // tangent-space normal map (null = none)
        public bool[] ArmTri;      // body triangles on the arms and hands (kept below the low cut)
        public bool Body, Cutout, Decal;
        public bool AlphaShader;   // its shader can leave parts of the texture out
        public bool UsesVariant;   // the colour texture goes here (changes per colour)
        public bool Palette;       // hair: the colour texture holds masks (green = shade, red = highlight) that the game
                                   // looks up in the player's hair colour palette, so it is not drawn as it is
        public bool HairSlot;      // an item of the hair slot; elsewhere a hair shader is drawn from the palette only
                                   // when its texture really holds masks (fur on masks has real colours)
        public float MeanLum = 1;   // average brightness of the shorts' cloth texture
        public float ClothAbove = float.MaxValue;   // body part drawn as dark grey cloth above this height (the mannequin's shorts)
        public float[] InsetW;     // per vertex share of the body shrink (null = all; the face gets none: shrinking it wrecks the lips and eyelids)
        public int VC => P.Length / 3;
    }

    /// <summary>How one picture is taken.</summary>
    public sealed class Shot
    {
        public int Size = 1024, Ssaa = 3;
        public double Yaw, Pitch = 8, Margin = 0.06;   // degrees; camera turns around the ped (yaw 0 = front), pitch = from above
        // items cut by a plane (gloves: across the forearm above the cuff): pixels and framing on the side CutN points to are dropped
        public bool ItemCut; public Vector3 CutP, CutN;
        public float ClipLo = -9, ClipHi = 9;         // body is drawn only between these heights (ped space, posed); items always whole
        public float BodyInset = 0.004f;              // body shrunk along its normals so it never pokes through tight cloth
        public float BodyGrey = 0.30f;                // body albedo (linear)
        public float Exposure = 1.6f;
        public bool FrameItemOnly;                    // frame the picture on the item alone (watches, glasses)
        public bool KeepArmsBelow;                    // the low cut leaves the arms and hands (a top's sleeves end below its hem)
        public float ArmsLo = -9;                     // ... but the arms end here (just under the item: the picture stays close on it)
        public float SideCut, SideCx;                 // bust forms: body further than SideCut from x = SideCx is cut (clean shoulders)
        public float PokeHide = 0.03f;                // body seen less than this in front of the item is a poke: the item shows
        public float ChestTop = float.MinValue;       // closed-in patches of the body's trunk under this height, up to ChestPoke in front of the item, are pokes too
        public const float ChestPoke = 0.12f;
        public float[] Hem;                           // per direction round the body (HemBins bins): body below this height is cut
        public float HemCx, HemCy;                    // ... measured round this vertical axis
        public const int HemBins = 24;
        public int HemBin(float x, float y) { int b = (int)((MathF.Atan2(y - HemCy, x - HemCx) + MathF.PI) / (2 * MathF.PI) * HemBins); return ((b % HemBins) + HemBins) % HemBins; }
        public float BumpStrength = 1f;
    }

    public static class Studio
    {
        static readonly bool NoAo = Environment.GetEnvironmentVariable("ARMFIT_NOAO") == "1";
        static readonly uint HDiffuse = JenkHash.GenHash("diffusesampler"), HBump = JenkHash.GenHash("bumpsampler"), HDiffPal = JenkHash.GenHash("texturesamplerdiffpal");
        // the hair colour the pictures show (linear): the darkest and the lightest shade of a natural mid brown
        static readonly Vector3 HairDark = new(0.006f, 0.004f, 0.003f), HairLight = new(0.17f, 0.10f, 0.06f);
        static readonly HashSet<uint> CutoutShaders = new[]
        {
            "ped_alpha.sps", "ped_cutout.sps", "ped_decal.sps", "ped_decal_decoration.sps", "ped_decal_nodiff.sps", "ped_decal_expensive.sps",
            "ped_hair_cutout_alpha.sps", "ped_hair_spiked.sps", "ped_fur.sps", "ped_default_cutout.sps", "ped_wrinkle_cutout.sps", "ped_cloth_enveff.sps",
        }.Select(JenkHash.GenHash).ToHashSet();
        // the game's hair shaders: they take the hair colour from the palette whether or not a file lists its sampler
        static readonly HashSet<uint> HairShaders = new[]
        {
            "ped_hair_cutout_alpha.sps", "ped_hair_spiked.sps", "ped_hair_spiked_enveff.sps", "ped_hair_spiked_mask.sps",
            "ped_hair_spiked_noalpha.sps", "ped_hair_cutout_alpha_cloth.sps", "ped_hair_cutout_alpha_expensive.sps", "ped_hair_spiked_expensive.sps",
        }.Select(JenkHash.GenHash).ToHashSet();
        static readonly uint HairSpiked = JenkHash.GenHash("ped_hair_spiked.sps");
        static readonly HashSet<uint> DecalShaders = new[] { "ped_decal.sps", "ped_decal_decoration.sps", "ped_decal_nodiff.sps", "ped_decal_expensive.sps" }.Select(JenkHash.GenHash).ToHashSet();

        /// <summary>A ydd file (bytes as stored on disk, RSC7 header included) as draw calls. variant = the colour's texture
        /// (from the item's _diff_ ytd); geometries whose diffuse texture is embedded in the ydd keep their own.</summary>
        public static List<Geo> LoadYdd(string path, Tex variant, bool body = false)
        {
            var (d, e) = ReadResource(path);
            return LoadYdd(d, e, variant, body);
        }

        /// <summary>A resource file from disk: uncompressed data and its entry (for CodeWalker's Load).</summary>
        public static (byte[] data, RpfFileEntry entry) ReadResource(string path)
        {
            var b = File.ReadAllBytes(path);
            var e = RpfFile.CreateResourceFileEntry(ref b, 0);
            return (ResourceBuilder.Decompress(b), e);
        }

        public static List<Geo> LoadYdd(byte[] data, RpfFileEntry e, Tex variant, bool body = false, bool hair = false)
        {
            var y = new YddFile(); y.Load(data, e);
            return Geometries(y, variant, body, hair);
        }

        /// <summary>hair: the item is in the hair slot, where any shader can carry hair masks; elsewhere only the hair
        /// shaders can (every ped shader declares the palette sampler, so it says nothing).</summary>
        public static List<Geo> Geometries(YddFile y, Tex variant, bool body = false, bool hair = false)
        {
            var list = new List<Geo>();
            foreach (var d in y.Drawables ?? Array.Empty<Drawable>())
            {
                var embedded = d?.ShaderGroup?.TextureDictionary;
                var colourOf = new List<(Geo geo, uint tex)>();   // each geometry's colour texture (0 = the colour's ytd)
                foreach (var model in d?.DrawableModels?.High ?? Array.Empty<DrawableModel>())
                foreach (var g in model?.Geometries ?? Array.Empty<DrawableGeometry>())
                {
                    var vd = g?.VertexData; var ib = g?.IndexBuffer?.Indices;
                    if (vd?.Info == null || ib == null || vd.VertexCount == 0) continue;
                    if (!body && HairShell(g.Shader)) continue;
                    var geo = Read(vd, ib, g.BoneIds);
                    if (geo == null) continue;
                    geo.Body = body; geo.HairSlot = hair;
                    if (!body)
                    {
                        Tex own = null; uint ownName = 0;
                        var ps = g.Shader?.ParametersList;
                        if (ps?.Parameters != null)
                            for (int i = 0; i < ps.Parameters.Length; i++)
                            {
                                uint h = (uint)ps.Hashes[i];
                                if (h == HDiffPal && hair) geo.Palette = true;
                                if ((h != HDiffuse && h != HBump) || ps.Parameters[i].Data is not TextureBase tb) continue;
                                // the colour texture slot ("..._diff_...") always takes the colour's ytd in game, even when
                                // the drawable carries its own copy (often a checker placeholder); other textures are its own
                                if (h == HDiffuse && variant != null && (tb.Name ?? "").Contains("_diff_", StringComparison.OrdinalIgnoreCase)) continue;
                                var tx = tb as Texture ?? embedded?.Lookup(tb.NameHash);
                                if (tx?.Data?.FullData == null) continue;
                                if (h == HDiffuse) { own = Tex.From(tx); ownName = tb.NameHash; } else if (geo.Tan != null) geo.Bump = Tex.From(tx);
                            }
                        geo.Diffuse = own ?? variant; geo.UsesVariant = own == null;
                        uint fh = g.Shader?.FileName.Hash ?? 0;
                        if (HairShaders.Contains(fh)) geo.Palette = true;
                        colourOf.Add((geo, ownName));
                        geo.Decal = DecalShaders.Contains(fh); geo.AlphaShader = CutoutShaders.Contains(fh) && !geo.Decal;
                        geo.Cutout = geo.Diffuse != null && geo.Diffuse.HasAlpha && CutoutShaders.Contains(fh);
                    }
                    list.Add(geo);
                }
                // a geometry with another shader that uses the same colour texture as hair (a pack's scalp layer) draws
                // the same masks
                var masks = colourOf.Where(c => c.geo.Palette && c.tex != 0).Select(c => c.tex).ToHashSet();
                foreach (var (geo, tex) in colourOf) if (masks.Contains(tex)) geo.Palette = true;
            }
            return list;
        }

        /// <summary>The coarse shell around a hair (200 to 800 triangles, orderNumber 1). It is unwrapped on its own, not
        /// onto the strands of the colour texture, so drawn like the hair it shows as slabs over the head and face.</summary>
        static bool HairShell(ShaderFX shader)
        {
            var ps = shader?.ParametersList;
            if (ps?.Parameters == null || shader.FileName.Hash != HairSpiked) return false;
            for (int i = 0; i < ps.Parameters.Length; i++)
                if ((uint)ps.Hashes[i] == (uint)ShaderParamNames.orderNumber && ps.Parameters[i].Data is Vector4 order) return order.X > 0;
            return false;
        }

        static Geo Read(VertexData vd, ushort[] ib, ushort[] boneIds)
        {
            uint flags = vd.Info.Flags; int n = vd.VertexCount;
            bool Has(int c) => ((flags >> c) & 1) != 0;
            var g = new Geo { P = new float[n * 3], N = new float[n * 3], UV = new float[n * 2], BI = new byte[n * 4], BW = new byte[n * 4], Tan = Has(14) ? new float[n * 4] : null };
            var cloth = new List<int>();
            for (int v = 0; v < n; v++)
            {
                var p = Get(vd, v, 0); g.P[v * 3] = p.X; g.P[v * 3 + 1] = p.Y; g.P[v * 3 + 2] = p.Z;
                var nn = Has(3) ? Get(vd, v, 3) : Vector4.Zero; g.N[v * 3] = nn.X; g.N[v * 3 + 1] = nn.Y; g.N[v * 3 + 2] = nn.Z;
                var uv = Has(6) ? Get(vd, v, 6) : Vector4.Zero; g.UV[v * 2] = uv.X; g.UV[v * 2 + 1] = uv.Y;
                if (g.Tan != null) { var tn = Get(vd, v, 14); g.Tan[v * 4] = tn.X; g.Tan[v * 4 + 1] = tn.Y; g.Tan[v * 4 + 2] = tn.Z; g.Tan[v * 4 + 3] = tn.W < 0 ? -1 : 1; }
                Color wi = Has(1) ? vd.GetColour(v, 1) : new Color(255, 0, 0, 0), ii = Has(2) ? vd.GetColour(v, 2) : new Color(0, 0, 0, 0);
                byte[] idx = { ii.R, ii.G, ii.B, ii.A };
                if (ii.B > 254) cloth.Add(v);
                for (int k = 0; k < 4; k++) g.BI[v * 4 + k] = (byte)(boneIds != null && idx[k] < boneIds.Length ? boneIds[idx[k]] : idx[k]);
                g.BW[v * 4] = wi.R; g.BW[v * 4 + 1] = wi.G; g.BW[v * 4 + 2] = wi.B; g.BW[v * 4 + 3] = wi.A;
            }
            // cloth-simulated vertices carry cloth indices, not bones: give them the nearest skinned vertex's weights
            if (cloth.Count > 0)
            {
                var normal = Enumerable.Range(0, n).Where(v => !cloth.Contains(v)).ToArray();
                foreach (var v in cloth)
                {
                    int bi = -1; float best = float.MaxValue;
                    foreach (var u in normal)
                    {
                        float dx = g.P[v * 3] - g.P[u * 3], dy = g.P[v * 3 + 1] - g.P[u * 3 + 1], dz = g.P[v * 3 + 2] - g.P[u * 3 + 2], d = dx * dx + dy * dy + dz * dz;
                        if (d < best) { best = d; bi = u; }
                    }
                    for (int k = 0; k < 4; k++) { g.BI[v * 4 + k] = bi < 0 ? (byte)0 : g.BI[bi * 4 + k]; g.BW[v * 4 + k] = bi < 0 ? (byte)(k == 0 ? 255 : 0) : g.BW[bi * 4 + k]; }
                }
            }
            // newer Rockstar packs carry placeholder quads metres away from the body: leave them out
            var t = new List<int>(ib.Length);
            for (int k = 0; k + 2 < ib.Length; k += 3)
            {
                bool far = false;
                for (int q = 0; q < 3; q++) { int v = ib[k + q]; if (v >= n || Math.Abs(g.P[v * 3]) > 1.5f || Math.Abs(g.P[v * 3 + 1]) > 1.5f || Math.Abs(g.P[v * 3 + 2]) > 1.8f) far = true; }
                if (!far) { t.Add(ib[k]); t.Add(ib[k + 1]); t.Add(ib[k + 2]); }
            }
            g.T = t.ToArray();
            return g.T.Length == 0 ? null : g;
        }

        internal static Vector4 Get(VertexData vd, int v, int c)
        {
            switch (vd.Info.GetComponentType(c))
            {
                case VertexComponentType.Float: return new Vector4(vd.GetFloat(v, c), 0, 0, 0);
                case VertexComponentType.Float2: { var a = vd.GetVector2(v, c); return new Vector4(a.X, a.Y, 0, 0); }
                case VertexComponentType.Float3: { var a = vd.GetVector3(v, c); return new Vector4(a, 0); }
                case VertexComponentType.Float4: return vd.GetVector4(v, c);
                case VertexComponentType.Half2: { var a = vd.GetHalf2(v, c); return new Vector4((float)a.X, (float)a.Y, 0, 0); }
                case VertexComponentType.Half4: { var a = vd.GetHalf4(v, c); return new Vector4((float)a.X, (float)a.Y, (float)a.Z, (float)a.W); }
                case VertexComponentType.RGBA8SNorm: return vd.GetRGBA8SNorm(v, c);
                case VertexComponentType.Colour: case VertexComponentType.UByte4: { var a = vd.GetColour(v, c); return new Vector4(a.R, a.G, a.B, a.A) / 255f; }
                default: return Vector4.Zero;
            }
        }

        /// <summary>Skins every geometry into the pose (positions and normals).</summary>
        public static void Pose(IEnumerable<Geo> geos, Pose pose)
        {
            foreach (var g in geos)
            {
                int n = g.VC; g.PP = new float[n * 3]; g.PN = new float[n * 3]; g.PT = g.Tan == null ? null : new float[n * 3];
                for (int v = 0; v < n; v++)
                {
                    var p = new Vector3(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]); var nn = new Vector3(g.N[v * 3], g.N[v * 3 + 1], g.N[v * 3 + 2]);
                    var tt = g.Tan == null ? Vector3.Zero : new Vector3(g.Tan[v * 4], g.Tan[v * 4 + 1], g.Tan[v * 4 + 2]);
                    Vector3 sp = Vector3.Zero, sn = Vector3.Zero, st = Vector3.Zero; float ws = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        float w = g.BW[v * 4 + k] / 255f; int b = g.BI[v * 4 + k];
                        if (w <= 0 || b >= pose.Skin.Length) continue;
                        sp += Vector3.TransformCoordinate(p, pose.Skin[b]) * w; sn += Vector3.TransformNormal(nn, pose.Skin[b]) * w; st += Vector3.TransformNormal(tt, pose.Skin[b]) * w; ws += w;
                    }
                    if (ws <= 0) { sp = p; sn = nn; st = tt; } else sp /= ws;
                    if (g.PT != null) { g.PT[v * 3] = st.X; g.PT[v * 3 + 1] = st.Y; g.PT[v * 3 + 2] = st.Z; }
                    if (sn.LengthSquared() > 1e-12f) sn.Normalize();
                    g.PP[v * 3] = sp.X; g.PP[v * 3 + 1] = sp.Y; g.PP[v * 3 + 2] = sp.Z; g.PN[v * 3] = sn.X; g.PN[v * 3 + 1] = sn.Y; g.PN[v * 3 + 2] = sn.Z;
                }
            }
        }

        /// <summary>Places rigid geometries (ped props: hats, glasses, watches) with one bone's posed transform.</summary>
        public static void PoseRigid(IEnumerable<Geo> geos, Matrix m)
        {
            foreach (var g in geos)
            {
                int n = g.VC; g.PP = new float[n * 3]; g.PN = new float[n * 3]; g.PT = g.Tan == null ? null : new float[n * 3];
                for (int v = 0; v < n; v++)
                {
                    var p = Vector3.TransformCoordinate(new Vector3(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]), m);
                    var nn = Vector3.TransformNormal(new Vector3(g.N[v * 3], g.N[v * 3 + 1], g.N[v * 3 + 2]), m);
                    if (nn.LengthSquared() > 1e-12f) nn.Normalize();
                    g.PP[v * 3] = p.X; g.PP[v * 3 + 1] = p.Y; g.PP[v * 3 + 2] = p.Z; g.PN[v * 3] = nn.X; g.PN[v * 3 + 1] = nn.Y; g.PN[v * 3 + 2] = nn.Z;
                    if (g.PT != null) { var t = Vector3.TransformNormal(new Vector3(g.Tan[v * 4], g.Tan[v * 4 + 1], g.Tan[v * 4 + 2]), m); g.PT[v * 3] = t.X; g.PT[v * 3 + 1] = t.Y; g.PT[v * 3 + 2] = t.Z; }
                }
            }
        }

        /// <summary>Renders the posed geometries: orthographic studio camera, three soft lights, ambient occlusion,
        /// supersampled. Returns straight-alpha RGBA8 (transparent background).</summary>
        public static byte[] Render(IReadOnlyList<Geo> geos, Shot s) => Shade(Prepare(geos, s));

        /// <summary>What the camera sees (nearest triangle and its barycentrics per sample, ambient occlusion): the same
        /// for every colour of an item unless the item has see-through (cutout) parts.</summary>
        public sealed class Frame
        {
            internal IReadOnlyList<Geo> Geos; internal Shot S; internal Vector3 F, R, U; internal int W, H;
            internal int[] Tv, Tg, Vbase, Tri; internal float[] Bb1, Bb2, Ao;
            /// <summary>Share of the picture covered by the item (0..1).</summary>
            public double ItemCover;
        }

        public static Frame Prepare(IReadOnlyList<Geo> geos, Shot s)
        {
            double yaw = s.Yaw * Math.PI / 180, pit = s.Pitch * Math.PI / 180;
            // the ped faces +Y; the camera at yaw 0 stands in front of it and looks along -Y; positive yaw walks the camera
            // round to the ped's left side
            var f = new Vector3((float)(Math.Sin(yaw) * Math.Cos(pit)), (float)(-Math.Cos(yaw) * Math.Cos(pit)), (float)-Math.Sin(pit));
            var r = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitZ)); var u = Vector3.Cross(r, f);
            // flatten
            int nv = geos.Sum(g => g.VC), nt = geos.Sum(g => g.T.Length / 3);
            var sx = new float[nv]; var sy = new float[nv]; var sd = new float[nv]; var wx = new float[nv]; var wy = new float[nv]; var wz = new float[nv];
            var tv = new int[nt * 3]; var tg = new int[nt]; var vbase = new int[geos.Count];
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            int vo = 0, to = 0; var tbase = new int[geos.Count];
            for (int gi = 0; gi < geos.Count; gi++)
            {
                var g = geos[gi]; vbase[gi] = vo; tbase[gi] = to;
                var armV = new bool[g.VC];
                // only vertices a triangle uses count for the framing (an item cut down to a part, e.g. one glove, keeps all its vertices)
                var used = new bool[g.VC]; foreach (var ix in g.T) used[ix] = true;
                if (g.ArmTri != null && s.KeepArmsBelow) for (int t = 0; t < g.ArmTri.Length; t++) if (g.ArmTri[t]) armV[g.T[t * 3]] = armV[g.T[t * 3 + 1]] = armV[g.T[t * 3 + 2]] = true;
                for (int v = 0; v < g.VC; v++)
                {
                    var p = new Vector3(g.PP[v * 3], g.PP[v * 3 + 1], g.PP[v * 3 + 2]);
                    if (g.Body) p -= new Vector3(g.PN[v * 3], g.PN[v * 3 + 1], g.PN[v * 3 + 2]) * (s.BodyInset * (g.InsetW?[v] ?? 1));
                    float x = Vector3.Dot(p, r), y = Vector3.Dot(p, u);
                    sx[vo + v] = x; sy[vo + v] = y; sd[vo + v] = Vector3.Dot(p, f); wx[vo + v] = p.X; wy[vo + v] = p.Y; wz[vo + v] = p.Z;
                    bool cutAway = s.ItemCut && !g.Body && Vector3.Dot(p - s.CutP, s.CutN) > 0;
                    bool frame = used[v] && !cutAway && (!g.Body || (!s.FrameItemOnly && p.Z <= s.ClipHi && (s.SideCut <= 0 || Math.Abs(p.X - s.SideCx) <= s.SideCut) && ((armV[v] && p.Z >= s.ArmsLo) || (p.Z >= s.ClipLo && (s.Hem == null || p.Z >= s.Hem[s.HemBin(p.X, p.Y)])))));
                    if (frame) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
                }
                for (int k = 0; k < g.T.Length; k += 3, to++) { tv[to * 3] = vo + g.T[k]; tv[to * 3 + 1] = vo + g.T[k + 1]; tv[to * 3 + 2] = vo + g.T[k + 2]; tg[to] = gi; }
                vo += g.VC;
            }
            int W = s.Size * s.Ssaa, H = W;
            float scale = (float)(W * (1 - 2 * s.Margin) / Math.Max(1e-4, Math.Max(maxX - minX, maxY - minY)));
            float cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            for (int v = 0; v < nv; v++) { sx[v] = (sx[v] - cx) * scale + W / 2f; sy[v] = H / 2f - (sy[v] - cy) * scale; }

            // visibility: nearest triangle per pixel, bands of rows in parallel; once with everything, once with the item
            // alone (body seen just in front of the item pokes through it: the item behind shows instead)
            var zb = new float[W * H]; var tri = new int[W * H]; var bb1 = new float[W * H]; var bb2 = new float[W * H];
            var zi = new float[W * H]; var tii = new int[W * H]; var bi1 = new float[W * H]; var bi2 = new float[W * H];
            Raster(false, zb, tri, bb1, bb2);
            Raster(true, zi, tii, bi1, bi2);
            for (int i = 0; i < W * H; i++)
                if (tri[i] >= 0 && geos[tg[tri[i]]].Body && tii[i] >= 0 && zi[i] - zb[i] < s.PokeHide)
                    TakeItem(i);
            if (s.ChestTop > float.MinValue) HideChestPokes();
            zi = bi1 = bi2 = null; tii = null;

            void TakeItem(int i) { zb[i] = zi[i]; tri[i] = tii[i]; bb1[i] = bi1[i]; bb2[i] = bi2[i]; }

            // a top narrower than the mannequin leaves its chest standing out beside the sleeves. Nearly all of
            // such a patch has cloth right behind it; skin seen through an opening has the top's back behind it, and arms and
            // the neck do not count
            void HideChestPokes()
            {
                bool Body(int i) => tri[i] >= 0 && geos[tg[tri[i]]].Body;
                bool Trunk(int i)
                {
                    int t = tri[i]; var g = geos[tg[t]];
                    if (g.ArmTri != null && g.ArmTri[t - tbase[tg[t]]]) return false;
                    return (1 - bb1[i] - bb2[i]) * wz[tv[t * 3]] + bb1[i] * wz[tv[t * 3 + 1]] + bb2[i] * wz[tv[t * 3 + 2]] < s.ChestTop;
                }
                var seen = new bool[W * H]; var patch = new List<int>();
                for (int start = 0; start < W * H; start++)
                {
                    if (seen[start] || !Body(start)) continue;
                    patch.Clear(); patch.Add(start); seen[start] = true; int close = 0;
                    for (int n = 0; n < patch.Count; n++)
                    {
                        int i = patch[n], x = i % W;
                        if (tii[i] >= 0 && zi[i] - zb[i] < Shot.ChestPoke && Trunk(i)) close++;
                        if (x > 0) Visit(i - 1); if (x < W - 1) Visit(i + 1); if (i >= W) Visit(i - W); if (i < W * (H - 1)) Visit(i + W);
                    }
                    if (close >= patch.Count * 0.75) foreach (int i in patch) if (tii[i] >= 0) TakeItem(i);
                }
                void Visit(int i) { if (!seen[i] && Body(i)) { seen[i] = true; patch.Add(i); } }
            }

            void Raster(bool itemsOnly, float[] zb, int[] tri, float[] bb1, float[] bb2)
            {
            Array.Fill(zb, float.MaxValue); Array.Fill(tri, -1);
            int bands = Math.Max(1, Throttle.Workers * 4), bh = (H + bands - 1) / bands;
            Nd.ParallelFor(bands, band =>
            {
                int y0b = band * bh, y1b = Math.Min(H, y0b + bh);
                for (int t = 0; t < nt; t++)
                {
                    if (itemsOnly && geos[tg[t]].Body) continue;
                    int a = tv[t * 3], b = tv[t * 3 + 1], c = tv[t * 3 + 2];
                    float ty0 = Math.Min(sy[a], Math.Min(sy[b], sy[c])), ty1 = Math.Max(sy[a], Math.Max(sy[b], sy[c]));
                    int ys = Math.Max(y0b, (int)MathF.Ceiling(ty0 - 0.5f)), ye = Math.Min(y1b - 1, (int)MathF.Floor(ty1 - 0.5f));
                    if (ys > ye) continue;
                    float tx0 = Math.Min(sx[a], Math.Min(sx[b], sx[c])), tx1 = Math.Max(sx[a], Math.Max(sx[b], sx[c]));
                    int xs = Math.Max(0, (int)MathF.Ceiling(tx0 - 0.5f)), xe = Math.Min(W - 1, (int)MathF.Floor(tx1 - 0.5f));
                    if (xs > xe) continue;
                    float area = (sx[b] - sx[a]) * (sy[c] - sy[a]) - (sy[b] - sy[a]) * (sx[c] - sx[a]);
                    if (MathF.Abs(area) < 1e-9f) continue;
                    float inv = 1 / area; var g = geos[tg[t]];
                    float bias = g.Decal ? 0.0005f : 0;
                    bool arm = s.KeepArmsBelow && g.ArmTri != null && g.ArmTri[t - tbase[tg[t]]];
                    for (int y = ys; y <= ye; y++)
                    {
                        float py = y + 0.5f;
                        for (int x = xs; x <= xe; x++)
                        {
                            float px = x + 0.5f;
                            float w1 = ((sx[c] - sx[a]) * (py - sy[a]) - (sy[c] - sy[a]) * (px - sx[a])) * -inv;
                            float w2 = ((sx[b] - sx[a]) * (py - sy[a]) - (sy[b] - sy[a]) * (px - sx[a])) * inv;
                            float w0 = 1 - w1 - w2;
                            if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                            float d = w0 * sd[a] + w1 * sd[b] + w2 * sd[c] - bias; int i = y * W + x;
                            if (d >= zb[i]) continue;
                            if (s.ItemCut && !g.Body)
                            {
                                var q = new Vector3(w0 * wx[a] + w1 * wx[b] + w2 * wx[c], w0 * wy[a] + w1 * wy[b] + w2 * wy[c], w0 * wz[a] + w1 * wz[b] + w2 * wz[c]);
                                if (Vector3.Dot(q - s.CutP, s.CutN) > 0) continue;
                            }
                            if (g.Body)
                            {
                                float z = w0 * wz[a] + w1 * wz[b] + w2 * wz[c];
                                if (z > s.ClipHi || (arm && z < s.ArmsLo)) continue;
                                if (s.SideCut > 0 && Math.Abs(w0 * wx[a] + w1 * wx[b] + w2 * wx[c] - s.SideCx) > s.SideCut) continue;
                                if (!arm && (z < s.ClipLo || (s.Hem != null && z < s.Hem[s.HemBin(w0 * wx[a] + w1 * wx[b] + w2 * wx[c], w0 * wy[a] + w1 * wy[b] + w2 * wy[c])]))) continue;
                            }
                            if (g.Cutout)
                            {
                                int la = a - vbase[tg[t]], lb = b - vbase[tg[t]], lc = c - vbase[tg[t]];
                                float uu = w0 * g.UV[la * 2] + w1 * g.UV[lb * 2] + w2 * g.UV[lc * 2], vv = w0 * g.UV[la * 2 + 1] + w1 * g.UV[lb * 2 + 1] + w2 * g.UV[lc * 2 + 1];
                                if (g.Diffuse.Alpha(uu, vv) < 0.5f) continue;
                            }
                            zb[i] = d; tri[i] = t; bb1[i] = w1; bb2[i] = w2;
                        }
                    }
                }
            });
            }

            // ambient occlusion from the depth buffer (world units: the camera is orthographic)
            var ao = new float[W * H]; float rad = 0.035f * scale; const int K = 12;
            Nd.ParallelFor(H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x; if (tri[i] < 0) { ao[i] = 1; continue; }
                    float occ = 0; uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663); float rot = (h % 1000) / 1000f * MathF.PI * 2;
                    // local depth slope (same surface on both sides only): a sloped surface must not shade itself, so a
                    // neighbour only occludes when it is nearer than the surface's own plane predicts (a fold, a crease)
                    float Slope(int a, int b) => a >= 0 && b >= 0 && tri[a] >= 0 && tri[b] >= 0 && MathF.Abs(zb[a] - zb[b]) < 0.02f ? (zb[a] - zb[b]) / 2 : 0;
                    float gx = Slope(x + 1 < W ? i + 1 : -1, x > 0 ? i - 1 : -1), gy = Slope(y + 1 < H ? i + W : -1, y > 0 ? i - W : -1);
                    for (int k = 0; k < K; k++)
                    {
                        float ang = rot + k * (MathF.PI * 2 / K), rr = rad * (0.3f + 0.7f * ((k * 7 % K) + 0.5f) / K);
                        int dx = (int)(MathF.Cos(ang) * rr), dy = (int)(MathF.Sin(ang) * rr), qx = x + dx, qy = y + dy;
                        if (qx < 0 || qy < 0 || qx >= W || qy >= H) continue;
                        int q = qy * W + qx; if (tri[q] < 0) continue;
                        float dz = zb[i] + gx * dx + gy * dy - zb[q];
                        if (dz > 0.004f && dz < 0.12f) occ += 1 - dz / 0.12f;
                    }
                    ao[i] = NoAo ? 1 : 1 - 0.55f * Math.Min(1, occ / K * 1.6f);
                }
            });

            long itemPx = 0; for (int i = 0; i < W * H; i++) if (tri[i] >= 0 && !geos[tg[tri[i]]].Body) itemPx++;
            return new Frame { Geos = geos, S = s, F = f, R = r, U = u, W = W, H = H, Tv = tv, Tg = tg, Vbase = vbase, Tri = tri, Bb1 = bb1, Bb2 = bb2, Ao = ao, ItemCover = (double)itemPx / (W * H) };
        }

        /// <summary>Lights and textures a prepared frame (the item's colour textures can change between calls).</summary>
        public static byte[] Shade(Frame fr)
        {
            var geos = fr.Geos; var s = fr.S; var f = fr.F; var r = fr.R; var u = fr.U; int W = fr.W, H = fr.H;
            var tv = fr.Tv; var tg = fr.Tg; var vbase = fr.Vbase; var tri = fr.Tri; var bb1 = fr.Bb1; var bb2 = fr.Bb2; var ao = fr.Ao;
            // lights, relative to the camera: key from upper left, fill from the right, rim from behind
            var lights = new (Vector3 d, float i)[]
            {
                (Vector3.Normalize(-0.55f * r + 0.6f * u - 0.6f * f), 0.95f),
                (Vector3.Normalize(0.75f * r + 0.15f * u - 0.65f * f), 0.38f),
                (Vector3.Normalize(0.35f * r + 0.55f * u + 0.75f * f), 0.5f),
            };
            var hdr = new Vector4[W * H];
            Nd.ParallelFor(H, y =>
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x, t = tri[i]; if (t < 0) continue;
                    var g = geos[tg[t]]; int gb = vbase[tg[t]];
                    int a = tv[t * 3] - gb, b = tv[t * 3 + 1] - gb, c = tv[t * 3 + 2] - gb;
                    float w1 = bb1[i], w2 = bb2[i], w0 = 1 - w1 - w2;
                    var n = new Vector3(w0 * g.PN[a * 3] + w1 * g.PN[b * 3] + w2 * g.PN[c * 3], w0 * g.PN[a * 3 + 1] + w1 * g.PN[b * 3 + 1] + w2 * g.PN[c * 3 + 1], w0 * g.PN[a * 3 + 2] + w1 * g.PN[b * 3 + 2] + w2 * g.PN[c * 3 + 2]);
                    // face normal decides which side we see
                    var pa = new Vector3(g.PP[a * 3], g.PP[a * 3 + 1], g.PP[a * 3 + 2]);
                    var fn = Vector3.Cross(new Vector3(g.PP[b * 3], g.PP[b * 3 + 1], g.PP[b * 3 + 2]) - pa, new Vector3(g.PP[c * 3], g.PP[c * 3 + 1], g.PP[c * 3 + 2]) - pa);
                    bool back = Vector3.Dot(fn, n) < 0 ? Vector3.Dot(fn, f) < 0 : Vector3.Dot(fn, f) > 0;   // seen from the side the normal points away from
                    Vector3 alb; float k = 1;
                    if (g.Body)
                    {
                        alb = new Vector3(s.BodyGrey);
                        if (!back && w0 * g.PP[a * 3 + 2] + w1 * g.PP[b * 3 + 2] + w2 * g.PP[c * 3 + 2] >= g.ClothAbove)
                        {
                            // the mannequin's shorts: grey cloth, shaded by the brightness of their own texture
                            float lum = 1;
                            if (g.Diffuse != null)
                            {
                                float uu = w0 * g.UV[a * 2] + w1 * g.UV[b * 2] + w2 * g.UV[c * 2], vv = w0 * g.UV[a * 2 + 1] + w1 * g.UV[b * 2 + 1] + w2 * g.UV[c * 2 + 1];
                                var tx = g.Diffuse.Sample(uu, vv);
                                lum = Math.Clamp((0.2126f * tx.X + 0.7152f * tx.Y + 0.0722f * tx.Z) / g.MeanLum, 0.45f, 1.6f);
                            }
                            alb = new Vector3(s.BodyGrey * 0.4f * lum);
                        }
                        if (back)
                        {
                            // looking into the body through a cut: a flat cap on the cut plane. Anywhere else (an opening
                            // of the mesh itself) it is just the dim inside.
                            float z = w0 * g.PP[a * 3 + 2] + w1 * g.PP[b * 3 + 2] + w2 * g.PP[c * 3 + 2];
                            float dHi = Math.Abs(z - s.ClipHi), dLo = Math.Min(Math.Abs(z - s.ClipLo), Math.Abs(z - s.ArmsLo));
                            if (s.Hem != null) { float wxp = w0 * g.PP[a * 3] + w1 * g.PP[b * 3] + w2 * g.PP[c * 3], wyp = w0 * g.PP[a * 3 + 1] + w1 * g.PP[b * 3 + 1] + w2 * g.PP[c * 3 + 1]; dLo = Math.Min(dLo, Math.Abs(z - s.Hem[s.HemBin(wxp, wyp)])); }
                            float xr = w0 * g.PP[a * 3] + w1 * g.PP[b * 3] + w2 * g.PP[c * 3] - s.SideCx;
                            float dSide = s.SideCut > 0 ? Math.Abs(Math.Abs(xr) - s.SideCut) : 9;
                            if (dSide < Math.Min(dHi, dLo) && dSide < 0.04f) { n = xr > 0 ? Vector3.UnitX : -Vector3.UnitX; k = 0.75f; }
                            else if (Math.Min(dHi, dLo) < 0.04f) { n = dHi < dLo ? Vector3.UnitZ : -Vector3.UnitZ; k = 0.75f; }
                            else k = 0.45f;
                        }
                    }
                    else
                    {
                        float uu = w0 * g.UV[a * 2] + w1 * g.UV[b * 2] + w2 * g.UV[c * 2], vv = w0 * g.UV[a * 2 + 1] + w1 * g.UV[b * 2 + 1] + w2 * g.UV[c * 2 + 1];
                        if (g.Palette && g.Diffuse != null && (g.HairSlot || g.Diffuse.Masks))
                        {
                            var mask = g.Diffuse.SampleRaw(uu, vv);
                            alb = Vector3.Lerp(HairDark, HairLight, mask.Y);
                            alb = Vector3.Lerp(alb, HairLight, mask.X * 0.3f);
                        }
                        else
                        {
                            var tx = g.Diffuse?.Sample(uu, vv) ?? new Vector4(0.5f, 0.5f, 0.5f, 1);
                            alb = new Vector3(tx.X, tx.Y, tx.Z);
                        }
                        if (g.Bump != null && g.PT != null && n.LengthSquared() > 1e-8f)
                        {
                            // tangent-space normal map
                            var tn = new Vector3(w0 * g.PT[a * 3] + w1 * g.PT[b * 3] + w2 * g.PT[c * 3], w0 * g.PT[a * 3 + 1] + w1 * g.PT[b * 3 + 1] + w2 * g.PT[c * 3 + 1], w0 * g.PT[a * 3 + 2] + w1 * g.PT[b * 3 + 2] + w2 * g.PT[c * 3 + 2]);
                            var n0 = Vector3.Normalize(n); tn -= n0 * Vector3.Dot(tn, n0);
                            if (tn.LengthSquared() > 1e-8f)
                            {
                                tn.Normalize(); var bn = Vector3.Cross(n0, tn) * g.Tan[a * 4 + 3];
                                var m = g.Bump.SampleRaw(uu, vv); float mx = (m.X * 2 - 1) * s.BumpStrength, my = (m.Y * 2 - 1) * s.BumpStrength;
                                n = tn * mx + bn * my + n0 * MathF.Sqrt(Math.Max(0.05f, 1 - mx * mx - my * my));
                            }
                        }
                        if (back) k = 0.7f;   // inside of the cloth
                    }
                    if (n.LengthSquared() < 1e-8f) n = -f; else n.Normalize();
                    if (Vector3.Dot(n, f) > 0) n = -n;   // shade the side facing the camera
                    float light = 0.28f + 0.1f * n.Z;
                    foreach (var (d, li) in lights) light += li * Math.Max(0, (Vector3.Dot(n, d) + 0.3f) / 1.3f);
                    var col = alb * (light * ao[i] * k * s.Exposure);
                    hdr[i] = new Vector4(col, 1);
                }
            });

            // down to the output size: average covered samples, coverage = alpha; filmic shoulder, sRGB
            int S = s.Size, q2 = s.Ssaa * s.Ssaa; var o = new byte[S * S * 4];
            Nd.ParallelFor(S, y =>
            {
                for (int x = 0; x < S; x++)
                {
                    Vector3 sum = Vector3.Zero; int cov = 0;
                    for (int j = 0; j < s.Ssaa; j++) for (int i2 = 0; i2 < s.Ssaa; i2++)
                    {
                        var h = hdr[(y * s.Ssaa + j) * W + x * s.Ssaa + i2];
                        if (h.W > 0) { sum += new Vector3(1 - MathF.Exp(-h.X), 1 - MathF.Exp(-h.Y), 1 - MathF.Exp(-h.Z)); cov++; }
                    }
                    int oi = (y * S + x) * 4; if (cov == 0) continue;
                    sum /= cov;
                    o[oi] = Srgb(sum.X); o[oi + 1] = Srgb(sum.Y); o[oi + 2] = Srgb(sum.Z); o[oi + 3] = (byte)Math.Round(255.0 * cov / q2);
                }
            });
            return o;
        }

        static byte Srgb(float c) { c = Math.Clamp(c, 0, 1); double s = c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055; return (byte)Math.Round(s * 255); }

        /// <summary>WebP file from straight-alpha RGBA8; quality 100 = lossless.</summary>
        public static void SaveWebp(string path, byte[] rgba, int w, int h, int quality = 100)
        {
            var data = Webp(rgba, w, h, quality);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            SafeFile.WriteAllBytes(path, data);
        }

        public static byte[] Webp(byte[] rgba, int w, int h, int quality = 100)
        {
            var info = new SkiaSharp.SKImageInfo(w, h, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul);
            var hnd = System.Runtime.InteropServices.GCHandle.Alloc(rgba, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                using var pm = new SkiaSharp.SKPixmap(info, hnd.AddrOfPinnedObject(), w * 4);
                var opt = new SkiaSharp.SKWebpEncoderOptions(quality >= 100 ? SkiaSharp.SKWebpEncoderCompression.Lossless : SkiaSharp.SKWebpEncoderCompression.Lossy, Math.Clamp(quality, 1, 100));
                using var data = pm.Encode(opt);
                if (data == null) throw new Exception("WebP encoding failed");
                return data.ToArray();
            }
            finally { hnd.Free(); }
        }

        /// <summary>PNG of straight-alpha RGBA8 over a checker-free mid grey (for quick looks without a WebP viewer).</summary>
        public static void SavePngOver(string path, byte[] rgba, int w, int h, byte bg = 235)
        {
            var rgb = new byte[w * h * 3];
            for (int i = 0; i < w * h; i++)
            {
                float a = rgba[i * 4 + 3] / 255f;
                for (int c = 0; c < 3; c++) rgb[i * 3 + c] = (byte)Math.Round(rgba[i * 4 + c] * a + bg * (1 - a));
            }
            Png.Write(path, w, h, rgb);
        }
    }
}
