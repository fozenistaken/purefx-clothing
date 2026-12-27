using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>One trousers drawable from a bottom made without legs (shorts or trousers some packs put in the undershirt
    /// slot, or legless shorts) and a bare-legs drawable: the legs' geometries go into every level of detail of the
    /// bottom, drawn with the bottom's shader. Ped drawables take one diffuse per variation, so the two textures sit side
    /// by side in one atlas (bottom left, legs right) and every texture coordinate is moved into its half; the embedded
    /// bump and specular maps are joined the same way.</summary>
    public static class LegMerge
    {
        public sealed class Result { public int LegTriangles; public string Note; }

        static YddFile Load(string f) { var (d, e) = Studio.ReadResource(f); var y = new YddFile(); y.Load(d, e); return y; }

        static DrawableModel[] Level(Drawable d, int l) => l switch { 0 => d.DrawableModels?.High, 1 => d.DrawableModels?.Med, 2 => d.DrawableModels?.Low, _ => d.DrawableModels?.VLow };

        static bool UvRange(DrawableModel[] ms, out string why)
        {
            why = null;
            foreach (var m in ms ?? Array.Empty<DrawableModel>())
                foreach (var g in m.Geometries ?? Array.Empty<DrawableGeometry>())
                {
                    var vd = g.VertexData;
                    for (int v = 0; v < vd.VertexCount; v++)
                    {
                        var uv = vd.GetVector2(v, 6);
                        if (uv.X < -0.02f || uv.X > 1.02f) { why = $"texture coordinate u {uv.X:F2} outside 0-1 (tiled texture)"; return false; }
                    }
                }
            return true;
        }

        static void ShiftU(DrawableGeometry g, float scale, float add)
        {
            var vd = g.VertexData;
            for (int v = 0; v < vd.VertexCount; v++) { var uv = vd.GetVector2(v, 6); vd.SetVector2(v, 6, new Vector2(Math.Clamp(uv.X, 0f, 1f) * scale + add, uv.Y)); }
        }

        /// <summary>Left half = a, right half = b, both brought to the same size; the atlas is at most maxSide wide.</summary>
        public static (byte[] px, int w, int h) Atlas(byte[] a, int aw, int ah, byte[] b, int bw, int bh, int maxSide)
        {
            int h = Math.Max(ah, bh), w = Math.Max(aw, bw);
            while (2 * w > maxSide || h > maxSide) { w /= 2; h /= 2; }
            w = Math.Max(4, w & ~3); h = Math.Max(4, h & ~3);
            var ra = aw == w && ah == h ? a : Fixes.Resample(a, aw, ah, w, h);
            var rb = bw == w && bh == h ? b : Fixes.Resample(b, bw, bh, w, h);
            var o = new byte[2 * w * h * 4];
            for (int y = 0; y < h; y++)
            {
                Buffer.BlockCopy(ra, y * w * 4, o, y * 2 * w * 4, w * 4);
                Buffer.BlockCopy(rb, y * w * 4, o, (y * 2 * w + w) * 4, w * 4);
            }
            return (o, 2 * w, h);
        }

        static byte[] Flat(int w, int h, byte b, byte g, byte r, byte a)
        {
            var p = new byte[w * h * 4];
            for (int i = 0; i < p.Length; i += 4) { p[i] = b; p[i + 1] = g; p[i + 2] = r; p[i + 3] = a; }
            return p;
        }

        static Texture[] Embedded(Drawable d) => d.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();

        /// <summary>Texture name per shader parameter hash (bump, specular...), diffuse placeholder left out.</summary>
        static Dictionary<uint, string> Maps(Drawable d)
        {
            var r = new Dictionary<uint, string>();
            var sh = d.ShaderGroup?.Shaders?.data_items?.FirstOrDefault(); if (sh?.ParametersList == null) return r;
            var ps = sh.ParametersList.Parameters; var hs = sh.ParametersList.Hashes;
            for (int i = 0; i < ps.Length && i < hs.Length; i++)
                if (ps[i].Data is TextureBase tb && (uint)hs[i] != JenkHash.GenHash("diffusesampler")) r[(uint)hs[i]] = tb.Name;
            return r;
        }

        static string Diffuse(Drawable d)
        {
            var sh = d.ShaderGroup?.Shaders?.data_items?.FirstOrDefault(); if (sh?.ParametersList == null) return null;
            var ps = sh.ParametersList.Parameters; var hs = sh.ParametersList.Hashes;
            for (int i = 0; i < ps.Length && i < hs.Length; i++)
                if (ps[i].Data is TextureBase tb && (uint)hs[i] == JenkHash.GenHash("diffusesampler")) return tb.Name;
            return null;
        }

        const int HemSides = 16;
        const float Overlap = 0.06f;

        static (int side, int dir) Place(Vector3 p)
        {
            int side = p.X > 0 == BodyMap.Legs[0].X > 0 ? 0 : 1;
            Vector3 hip = BodyMap.Legs[side * 3], knee = BodyMap.Legs[side * 3 + 1], ankle = BodyMap.Legs[side * 3 + 2];
            var axis = p.Z > knee.Z ? Vector3.Lerp(hip, knee, Math.Clamp((hip.Z - p.Z) / (hip.Z - knee.Z), 0, 1)) : Vector3.Lerp(knee, ankle, Math.Clamp((knee.Z - p.Z) / (knee.Z - ankle.Z), 0, 1));
            return (side, MeshFacts.Direction(p.X - axis.X, p.Y - axis.Y, HemSides));
        }

        static float[,] Hem(Drawable d)
        {
            var low = new float[2, HemSides];
            for (int s = 0; s < 2; s++) for (int i = 0; i < HemSides; i++) low[s, i] = float.MaxValue;
            foreach (var m in d.DrawableModels.High)
                foreach (var g in m.Geometries)
                    for (int v = 0; v < g.VertexData.VertexCount; v++)
                    {
                        var p = g.VertexData.GetVector3(v, 0); var (s, i) = Place(p);
                        low[s, i] = Math.Min(low[s, i], p.Z);
                    }
            var hem = new float[2, HemSides];
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < HemSides; i++)
                    hem[s, i] = new[] { low[s, i], low[s, (i + 1) % HemSides], low[s, (i + HemSides - 1) % HemSides] }.Max();
            return hem;
        }

        static bool CutAboveHem(DrawableGeometry g, float[,] hem)
        {
            var ib = g.IndexBuffer.Indices; var keep = new List<ushort>();
            for (int t = 0; t + 2 < ib.Length; t += 3)
            {
                bool below = false;
                for (int k = 0; k < 3; k++)
                {
                    var p = g.VertexData.GetVector3(ib[t + k], 0); var (s, i) = Place(p);
                    below |= hem[s, i] == float.MaxValue || p.Z < hem[s, i] + Overlap;
                }
                if (below) { keep.Add(ib[t]); keep.Add(ib[t + 1]); keep.Add(ib[t + 2]); }
            }
            if (keep.Count == 0) return false;
            g.IndexBuffer.SetIndices(keep.ToArray());
            return true;
        }

        public static Result Run(string bottomYdd, string legsYdd, string legsYtd, string outYdd, IList<(string src, string dst)> ytds, int maxSide = 2048, bool onlyBelowHem = false)
        {
            var by = Load(bottomYdd); var bd = by.Drawables[0];
            var ly0 = Load(legsYdd); var ld0 = ly0.Drawables[0];
            for (int l = 0; l < 4; l++)
            {
                if (!UvRange(Level(bd, l), out var w1)) throw new Exception("bottom: " + w1);
                if (!UvRange(Level(ld0, l), out var w2)) throw new Exception("legs: " + w2);
            }
            var hem = onlyBelowHem ? Hem(bd) : null;
            int tris = 0;
            for (int l = 0; l < 4; l++)
            {
                var bms = Level(bd, l); if (bms == null || bms.Length == 0) continue;
                var ld = Load(legsYdd).Drawables[0];
                var lms = Level(ld, l); if (lms == null || lms.Length == 0) lms = ld.DrawableModels.High;
                var model = bms[0];
                foreach (var g in model.Geometries) ShiftU(g, 0.5f, 0f);
                var geos = model.Geometries.ToList(); var map = model.ShaderMapping.ToList(); var bounds = model.BoundsData.ToList();
                if (geos.Count == 1) bounds.Insert(0, bounds[0]);
                ushort shader = model.ShaderMapping[0];
                var all = bounds[0];
                foreach (var lm in lms)
                    foreach (var g in lm.Geometries)
                    {
                        if (hem != null && !CutAboveHem(g, hem)) continue;
                        ShiftU(g, 0.5f, 0.5f);
                        var vd = g.VertexData; var mn = new Vector3(float.MaxValue); var mx = new Vector3(float.MinValue);
                        for (int v = 0; v < vd.VertexCount; v++) { var p = vd.GetVector3(v, 0); mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
                        geos.Add(g); map.Add(shader);
                        bounds.Add(new AABB_s { Min = new Vector4(mn, 0), Max = new Vector4(mx, 0) });
                        all = new AABB_s { Min = Vector4.Min(all.Min, new Vector4(mn, 0)), Max = Vector4.Max(all.Max, new Vector4(mx, 0)) };
                        if (l == 0) tris += g.IndexBuffer.Indices.Length / 3;
                    }
                bounds[0] = all;
                model.Geometries = geos.ToArray(); model.ShaderMapping = map.ToArray(); model.BoundsData = bounds.ToArray();
                model.GeometriesCount1 = model.GeometriesCount2 = model.GeometriesCount3 = (ushort)geos.Count;
            }
            bd.BoundingBoxMin = Vector3.Min(bd.BoundingBoxMin, ld0.BoundingBoxMin);
            bd.BoundingBoxMax = Vector3.Max(bd.BoundingBoxMax, ld0.BoundingBoxMax);
            bd.BoundingCenter = (bd.BoundingBoxMin + bd.BoundingBoxMax) * 0.5f;
            bd.BoundingSphereRadius = (bd.BoundingBoxMax - bd.BoundingBoxMin).Length() * 0.5f;

            // bump / specular maps of the bottom's shader: atlas with the legs' map of the same kind (flat when the legs
            // have none)
            var bMaps = Maps(bd); var lMaps = Maps(ld0); var lTex = Embedded(ld0).ToDictionary(t => t.Name ?? "", StringComparer.OrdinalIgnoreCase);
            string note = "";
            var (ldat, lent) = Studio.ReadResource(legsYtd); var lyt = new YtdFile(); lyt.Load(ldat, lent);
            var skin = lyt.TextureDict.Textures.data_items[0]; var skinPx = Fixes.Pixels(skin);
            var own = Diffuse(bd);
            foreach (var t in Embedded(bd))
            {
                if (string.Equals(t.Name, own, StringComparison.OrdinalIgnoreCase) && Fixes.Pixels(t) is byte[] cloth)
                {
                    var (dp, dw, dh) = Atlas(cloth, t.Width, t.Height, skinPx, skin.Width, skin.Height, maxSide);
                    Fixes.Replace(t, dp, dw, dh, t.Format);
                    continue;
                }
                var kind = bMaps.FirstOrDefault(kv => string.Equals(kv.Value, t.Name, StringComparison.OrdinalIgnoreCase)).Key;
                if (kind == 0) continue;
                var a = Fixes.Pixels(t); if (a == null) continue;
                byte[] b; int bw, bh;
                if (lMaps.TryGetValue(kind, out var ln) && lTex.TryGetValue(ln, out var lt) && Fixes.Pixels(lt) is byte[] lp) { b = lp; bw = lt.Width; bh = lt.Height; }
                else
                {
                    bool bump = kind == JenkHash.GenHash("bumpsampler");
                    bw = bh = 64; b = bump ? Flat(64, 64, 255, 128, 128, 255) : Flat(64, 64, 0, 0, 0, 255);
                    note += $" legs have no {(bump ? "bump" : "specular")} map: flat;";
                }
                var (px, w, h) = Atlas(a, t.Width, t.Height, b, bw, bh, maxSide);
                Fixes.Replace(t, px, w, h, t.Format);
            }
            bd.BuildAllModels(); bd.BuildVertexDecls();
            SafeFile.WriteAllBytes(outYdd, by.Save());

            // diffuse per colour: bottom colour + the legs' skin
            foreach (var (src, dst) in ytds)
            {
                var (d, e) = Studio.ReadResource(src); var yt = new YtdFile(); yt.Load(d, e);
                foreach (var t in yt.TextureDict.Textures.data_items)
                {
                    var a = Fixes.Pixels(t);
                    var (px, w, h) = Atlas(a, t.Width, t.Height, skinPx, skin.Width, skin.Height, maxSide);
                    Fixes.Replace(t, px, w, h, t.Format);
                }
                SafeFile.WriteAllBytes(dst, yt.Save());
            }
            var back = Load(outYdd);
            return new Result { LegTriangles = tris, Note = note.Trim() + $" read back {back.Drawables[0].DrawableModels.High[0].Geometries.Length} geometries" };
        }
    }
}
