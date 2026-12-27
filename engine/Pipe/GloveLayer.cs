using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>Gloves as their own layer. In GTA a glove is a
    /// whole arm model in the torso slot, shipped once per arm style. Here only the glove's own cloth is kept: every
    /// triangle whose corners all sit on the skin of the Rockstar arm it was made for is dropped, the cloth is pushed out a
    /// few millimetres along its normal (so the hand inside cannot come through it in animations), and the result is worn in the decals slot (component 10) over whatever torso the top has.
    /// Gloves whose cloth is the same shape and whose textures are the same are one design.</summary>
    public static class GloveLayer
    {
        internal sealed class PosSet
        {
            readonly Dictionary<(int, int, int), List<Vector3>> cells = new(); readonly float cell;
            public PosSet(float cell) { this.cell = cell; }
            (int, int, int) K(Vector3 p) => ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell));
            public void Add(Vector3 p) { var k = K(p); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new(); l.Add(p); }
            public bool Near(Vector3 p, float d)
            {
                var (x, y, z) = K(p); float d2 = d * d;
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                    if (cells.TryGetValue((x + i, y + j, z + k), out var l)) foreach (var q in l) if (Vector3.DistanceSquared(p, q) < d2) return true;
                return false;
            }
        }

        /// <summary>The Rockstar arm's high-detail skin with its vertex normals, for "how far outside the skin is this point".
        /// Every arm style (Rockstar's and the generated ones) has the very same hand, so a glove clear of this hand is clear
        /// of every arm's hand.</summary>
        internal sealed class SkinField
        {
            public sealed class Pt { public Vector3 P, N; public int[] Bones = new int[4]; public byte[] W = new byte[4]; public int Dom = -1; }
            readonly Dictionary<(int, int, int), List<Pt>> cells = new(); const float Cell = 0.01f;
            public readonly List<Pt> All = new();
            static (int, int, int) K(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));
            public SkinField(YddFile arm) : this(new[] { arm }, false) { }
            /// <summary>Several arms at once (`armsOnly`: only their hands and forearms, each place once): a glove must clear
            /// the widest forearm of every arm style it can be worn over.</summary>
            public SkinField(IEnumerable<YddFile> arms, bool armsOnly)
            {
                var seen = new HashSet<(int, int, int)>();
                foreach (var arm in arms) foreach (var m in arm.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries)
                {
                    var vd = g.VertexData; if ((((uint)vd.Info.Flags) & (1u << 3)) == 0) continue;
                    int st = vd.VertexStride, wo = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 1), io = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 2); var ids = g.BoneIds;
                    for (int v = 0; v < vd.VertexCount; v++)
                    {
                        var p = vd.GetVector3(v, 0); var n = vd.GetVector3(v, 3); if (n.LengthSquared() < 1e-12f) continue; n.Normalize();
                        var e = new Pt { P = p, N = n };
                        if (wo >= 0 && io >= 0)
                        {
                            int bw = -1;
                            for (int q = 0; q < 4; q++)
                            {
                                int li = vd.VertexBytes[v * st + io + q]; e.Bones[q] = ids != null && li < ids.Length ? ids[li] : li; e.W[q] = vd.VertexBytes[v * st + wo + q];
                                if (e.W[q] > bw) { bw = e.W[q]; e.Dom = e.Bones[q]; }
                            }
                        }
                        if (armsOnly && !(HandBone(e.Dom) || ArmBone(e.Dom))) continue;
                        if (!seen.Add(((int)MathF.Round(p.X * 3000), (int)MathF.Round(p.Y * 3000), (int)MathF.Round(p.Z * 3000)))) continue;
                        var k = K(p); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new(); l.Add(e); All.Add(e);
                    }
                }
            }
            /// <summary>Signed height of p over the nearest skin vertex (along that vertex's normal) and that normal; null when
            /// no skin lies within 2 cm.</summary>
            public (float h, Vector3 n)? Height(Vector3 p)
            {
                var e = Nearest(p, -1); if (e == null) return null;
                return (Vector3.Dot(p - e.P, e.N), e.N);
            }
            /// <summary>How far the skin around g (within `r`, facing the same way as n) rises above the plane through g
            /// along n: the most of it. A glove triangle spans several skin vertices, and where the skin curves the other
            /// way (between the knuckles) they come through the flat triangle even when its corners are clear.</summary>
            public float Above(Vector3 g, Vector3 n, float r)
            {
                var (x, y, z) = K(g); float best = float.NegativeInfinity, r2 = r * r;
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                    if (cells.TryGetValue((x + i, y + j, z + k), out var l))
                        foreach (var e in l)
                        {
                            if (Vector3.DistanceSquared(g, e.P) > r2 || Vector3.Dot(e.N, n) < 0.5f) continue;
                            best = Math.Max(best, Vector3.Dot(e.P - g, n));
                        }
                return best;
            }
            /// <summary>The nearest skin vertex within 2 cm; with `dom` >= 0 the nearest one mostly on that bone, when there is
            /// one (so a glove finger takes its weights from the same finger, not from the one beside it).</summary>
            public Pt Nearest(Vector3 p, int dom)
            {
                var (x, y, z) = K(p); float best = 0.02f * 0.02f, bestD = best; Pt q = null, qd = null;
                for (int i = -2; i <= 2; i++) for (int j = -2; j <= 2; j++) for (int k = -2; k <= 2; k++)
                    if (cells.TryGetValue((x + i, y + j, z + k), out var l))
                        foreach (var e in l)
                        {
                            float d = Vector3.DistanceSquared(p, e.P);
                            if (d < best) { best = d; q = e; }
                            if (dom >= 0 && e.Dom == dom && d < bestD) { bestD = d; qd = e; }
                        }
                return qd ?? q;
            }
        }

        static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = b - a; var ac = c - a; var ap = p - a; float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap); if (d1 <= 0 && d2 <= 0) return a;
            var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp); if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp); if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4; if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float den = 1 / (va + vb + vc); return a + ab * (vb * den) + ac * (vc * den);
        }

        static IEnumerable<DrawableModel[]> Lods(Drawable d) => new[] { d.DrawableModels?.High, d.DrawableModels?.Med, d.DrawableModels?.Low, d.DrawableModels?.VLow }.Where(m => m != null);

        /// <summary>The glove's cloth as a hash of its rounded high-detail positions (the same glove made for another arm
        /// style has the same cloth), plus the number of cloth and skin triangles.</summary>
        public static (string key, int cloth, int skin) Scan(byte[] glove, RpfFileEntry ge, byte[] baseArm, RpfFileEntry be)
        {
            var (y, set) = Open(glove, ge, baseArm, be);
            var pts = new List<(int, int, int)>(); int cloth = 0, skin = 0;
            foreach (var m in y.Drawables[0].DrawableModels.High)
                foreach (var g in m.Geometries)
                {
                    var vd = g.VertexData; var ib = g.IndexBuffer.Indices;
                    var isSkin = new bool[vd.VertexCount]; for (int v = 0; v < vd.VertexCount; v++) isSkin[v] = set.Near(vd.GetVector3(v, 0), 0.0012f);
                    for (int k = 0; k + 2 < ib.Length; k += 3)
                    {
                        if (isSkin[ib[k]] && isSkin[ib[k + 1]] && isSkin[ib[k + 2]]) { skin++; continue; }
                        cloth++;
                        foreach (var v in new[] { ib[k], ib[k + 1], ib[k + 2] }) { var p = vd.GetVector3(v, 0); pts.Add(((int)MathF.Round(p.X * 500), (int)MathF.Round(p.Y * 500), (int)MathF.Round(p.Z * 500))); }
                    }
                }
            var h = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.ASCII.GetBytes(string.Join(";", pts.Distinct().OrderBy(x => x))));
            return (Convert.ToHexString(h)[..12], cloth, skin);
        }

        static readonly int[] Size = { 0, 4, 4, 8, 2, 8, 12, 16, 4, 4, 4, 4, 4, 4, 4, 4 };
        internal static int Off(uint flags, ulong types, int comp) { int o = 0; for (int c = 0; c < 16; c++) { if ((flags & (1u << c)) == 0) continue; if (c == comp) return o; o += Size[(int)((types >> (4 * c)) & 0xF)]; } return -1; }
        internal static bool HandBone(int b) => (b >= 42 && b <= 64) || (b >= 71 && b <= 93);
        static bool ArmBone(int b) => b == 40 || b == 41 || b == 65 || b == 66 || b == 69 || b == 70 || b == 94 || b == 95;

        /// <summary>Every arm style the gloves are worn over (Rockstar's and the generated ones); set by the caller. Empty:
        /// the glove's own Rockstar arm only.</summary>
        public static List<YddFile> WornOver = new();
        /// <summary>The game's captured poses the layers must also cover the hand in (idle, walk, run, sprint); set by the
        /// caller. Empty: the rest pose only.</summary>
        public static List<Pose> Poses = new();

        /// <summary>A glove design's identity: the shape of its cloth on the hand and fingers (the cuff over the forearm is
        /// made differently for each arm style), plus its colours sampled from each of its textures at that cloth's UVs. The
        /// same glove made for another arm style gets the same key; two gloves on one mesh with other colours do not.</summary>
        public static string DesignKey(byte[] glove, RpfFileEntry ge, byte[] baseArm, RpfFileEntry be, List<Texture> textures)
        {
            var (y, set) = Open(glove, ge, baseArm, be);
            var pts = new SortedSet<(int, int, int)>(); var uvs = new List<(Vector3 p, Vector2 uv)>();
            foreach (var m in y.Drawables[0].DrawableModels.High)
                foreach (var g in m.Geometries)
                {
                    var vd = g.VertexData; int st = vd.VertexStride;
                    int wo = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 1), io = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 2);
                    var ids = g.BoneIds;
                    for (int v = 0; v < vd.VertexCount; v++)
                    {
                        var p = vd.GetVector3(v, 0); if (set.Near(p, 0.0012f)) continue;
                        double hw = 0;
                        if (wo >= 0 && io >= 0) for (int k = 0; k < 4; k++) { int li = vd.VertexBytes[v * st + io + k]; int b = ids != null && li < ids.Length ? ids[li] : li; if (HandBone(b)) hw += vd.VertexBytes[v * st + wo + k] / 255.0; }
                        if (hw < 0.5) continue;
                        pts.Add(((int)MathF.Round(p.X * 400), (int)MathF.Round(p.Y * 400), (int)MathF.Round(p.Z * 400)));
                        uvs.Add((p, vd.GetVector2(v, 6)));
                    }
                }
            var sb = new System.Text.StringBuilder(string.Join(";", pts));
            // colours: a fixed sample of the hand cloth's UVs (sorted by place, so every version samples the same points)
            var sample = uvs.OrderBy(u => u.p.X).ThenBy(u => u.p.Y).ThenBy(u => u.p.Z).Where((_, i) => i % Math.Max(1, uvs.Count / 64) == 0).ToList();
            foreach (var t in textures)
            {
                var tx = Tex.From(t, 64); sb.Append('|');
                foreach (var (_, uv) in sample)
                {
                    int x = Math.Clamp((int)((uv.X - MathF.Floor(uv.X)) * tx.W), 0, tx.W - 1), yy = Math.Clamp((int)((uv.Y - MathF.Floor(uv.Y)) * tx.H), 0, tx.H - 1);
                    int o = (yy * tx.W + x) * 4; sb.Append($"{tx.Px[o] >> 5}{tx.Px[o + 1] >> 5}{tx.Px[o + 2] >> 5}");
                }
            }
            return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.ASCII.GetBytes(sb.ToString())))[..12] + $"-{textures.Count}";
        }

        /// <summary>The glove's colours alone: each texture shrunk to 16 x 16, quantised (versions of one glove for different
        /// arm styles share their texture sheets; their hand meshes differ slightly).</summary>
        public static string TextureKey(List<Texture> textures)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var t in textures)
            {
                var tx = Tex.From(t, 16); sb.Append('|').Append(tx.W).Append('x').Append(tx.H);
                for (int i = 0; i + 2 < tx.Px.Length; i += 4) sb.Append((char)('a' + (tx.Px[i] >> 5) * 64 / 8 % 26)).Append(tx.Px[i + 1] >> 5).Append(tx.Px[i + 2] >> 5);
            }
            return Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.ASCII.GetBytes(sb.ToString())))[..12] + $"-{textures.Count}";
        }

        static (YddFile y, PosSet set) Open(byte[] glove, RpfFileEntry ge, byte[] baseArm, RpfFileEntry be) { var (y, set, _) = Open3(glove, ge, baseArm, be); return (y, set); }

        static (YddFile y, PosSet set, YddFile arm) Open3(byte[] glove, RpfFileEntry ge, byte[] baseArm, RpfFileEntry be)
        {
            var y = new YddFile(); y.Load(glove, ge);
            var yb = new YddFile(); yb.Load(baseArm, be);
            var set = new PosSet(0.004f);
            foreach (var m in yb.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries) for (int v = 0; v < g.VertexData.VertexCount; v++) set.Add(g.VertexData.GetVector3(v, 0));
            return (y, set, yb);
        }

        /// <summary>Per triangle: glove (true) where the glove's texture differs from Rockstar's plain skin texture at the
        /// triangle's UVs (a glove's texture sheet is the arm's skin sheet with the glove painted on; DLC gloves' arm skin
        /// does not match a base arm's shape, and some gloves are only painted on the hand).</summary>
        static bool[] PaintedTris(DrawableGeometry g, Tex gt, Tex st, bool baseTone, (int b, int g, int r)? sheetSkin)
        {
            var vd = g.VertexData; var ib = g.IndexBuffer.Indices; var r = new bool[ib.Length / 3];
            float Diff(Vector2 uv)
            {
                float u = uv.X - MathF.Floor(uv.X), v = uv.Y - MathF.Floor(uv.Y);
                int gx = Math.Clamp((int)(u * gt.W), 0, gt.W - 1), gy = Math.Clamp((int)(v * gt.H), 0, gt.H - 1);
                int sx = Math.Clamp((int)(u * st.W), 0, st.W - 1), sy = Math.Clamp((int)(v * st.H), 0, st.H - 1);
                int go = (gy * gt.W + gx) * 4, so = (sy * st.W + sx) * 4;
                return (Math.Abs(gt.Px[go] - st.Px[so]) + Math.Abs(gt.Px[go + 1] - st.Px[so + 1]) + Math.Abs(gt.Px[go + 2] - st.Px[so + 2])) / 3f;
            }
            // the skin tone: the median colour of Rockstar's skin sheet; glove texels that close to it are skin too (DLC
            // gloves paint their arm's skin at other places of the sheet)
            int Med(int ch) { var l = new List<int>(); for (int i = ch; i < st.Px.Length; i += 4) l.Add(st.Px[i]); l.Sort(); return l[l.Count / 2]; }
            int mb = Med(0), mg = Med(1), mr = Med(2);
            bool SkinTone(Vector2 uv)
            {
                float u = uv.X - MathF.Floor(uv.X), v = uv.Y - MathF.Floor(uv.Y);
                int gx = Math.Clamp((int)(u * gt.W), 0, gt.W - 1), gy = Math.Clamp((int)(v * gt.H), 0, gt.H - 1); int go = (gy * gt.W + gx) * 4;
                float dBase = (Math.Abs(gt.Px[go] - mb) + Math.Abs(gt.Px[go + 1] - mg) + Math.Abs(gt.Px[go + 2] - mr)) / 3f;
                if (baseTone && dBase < 26) return true;
                // the glove sheet's own skin tone (sampled on its forearm): its painted skin can differ from Rockstar's
                // sheet and showed as a lighter band above the cuff
                if (sheetSkin is var (sb, sg, sr) && (Math.Abs(gt.Px[go] - sb) + Math.Abs(gt.Px[go + 1] - sg) + Math.Abs(gt.Px[go + 2] - sr)) / 3f < 22) return true;
                return false;
            }
            for (int t = 0; t < r.Length; t++)
            {
                var a = vd.GetVector2(ib[t * 3], 6); var b = vd.GetVector2(ib[t * 3 + 1], 6); var c = vd.GetVector2(ib[t * 3 + 2], 6);
                var ce = (a + b + c) / 3f; int votes = 0;
                foreach (var uv in new[] { ce, (ce + a) / 2, (ce + b) / 2, (ce + c) / 2 }) if (Diff(uv) > 28 && !SkinTone(uv)) votes++;
                r[t] = votes >= 2;
            }
            return r;
        }

        /// <summary>Build, then check the saved layer the way the pictures render it: arm and glove skinned into the rest
        /// pose and every captured game pose; wherever hand skin comes within `puff` of the glove's surface, the glove there is pushed out (turned back into the rest pose) and the layer
        /// built again, until no skin comes through.</summary>
        public static byte[] BuildChecked(byte[] glove, RpfFileEntry ge, byte[] baseArm, RpfFileEntry be, float puff, out string info, Texture gloveTex = null, Texture skinTex = null)
        {
            var extra = new Dictionary<(int, int, int), Vector3>(); byte[] bytes = null; info = ""; int left = -1, first = -1;
            for (int it = 0; it < (int)Nd.Env("GLOVE_VERIFY", 1); it++)
            {
                var landed = new Dictionary<(int, int, int), (int, int, int)>();
                bytes = Build(glove, ge, baseArm, be, puff, out info, gloveTex, skinTex, extra, landed);
                if (bytes == null) return null;
                var push = PosedPokes(bytes, baseArm, be, puff, out left);
                if (first < 0) first = left;
                if (left == 0) break;
                // the push is keyed by where a vertex landed; the next build keys it by where the relaxation put it
                foreach (var kv in push) if (landed.TryGetValue(kv.Key, out var qk)) extra[qk] = extra.GetValueOrDefault(qk) + kv.Value;
            }
            info += $"; skin through it in the game poses: {first} points before the check, {left} after";
            return bytes;
        }

        /// <summary>Per glove vertex (rounded rest position) the rest-pose push that clears every hand skin vertex, over the
        /// rest pose and the captured poses; `poking` counts skin vertices less than 0.2 mm under the glove's surface.</summary>
        static Dictionary<(int, int, int), Vector3> PosedPokes(byte[] layer, byte[] baseArm, RpfFileEntry be, float puff, out int poking)
        {
            var tmp = Path.Combine(Path.GetTempPath(), "purefx-glovecheck-" + Guid.NewGuid().ToString("N") + ".ydd");
            SafeFile.WriteAllBytes(tmp, layer);
            List<Geo> armG, glG;
            try { glG = Studio.LoadYdd(tmp, null); } finally { try { File.Delete(tmp); } catch { } }
            armG = Studio.LoadYdd(baseArm, be, null);
            var push = new Dictionary<(int, int, int), Vector3>(); poking = 0;
            (int, int, int) RK(Geo g, int v) => ((int)MathF.Round(g.P[v * 3] * 5000), (int)MathF.Round(g.P[v * 3 + 1] * 5000), (int)MathF.Round(g.P[v * 3 + 2] * 5000));
            foreach (var pose in new Pose[] { null }.Concat(Poses))
            {
                if (pose != null) { Studio.Pose(armG, pose); Studio.Pose(glG, pose); }
                Vector3 V(Geo g, int v, bool nrm = false) { var a = pose == null ? (nrm ? g.N : g.P) : (nrm ? g.PN : g.PP); return new Vector3(a[v * 3], a[v * 3 + 1], a[v * 3 + 2]); }
                var tris = new List<(Geo g, int a, int b, int c)>(); var triN = new List<Vector3>();
                foreach (var g in glG) for (int k = 0; k + 2 < g.T.Length; k += 3)
                {
                    tris.Add((g, g.T[k], g.T[k + 1], g.T[k + 2]));
                    var tn = V(g, g.T[k], true) + V(g, g.T[k + 1], true) + V(g, g.T[k + 2], true); if (tn.LengthSquared() > 1e-12f) tn.Normalize(); triN.Add(tn);
                }
                var grid = new Dictionary<(int, int, int), List<int>>();
                (int, int, int) GK(Vector3 p) => ((int)MathF.Floor(p.X / 0.01f), (int)MathF.Floor(p.Y / 0.01f), (int)MathF.Floor(p.Z / 0.01f));
                for (int t = 0; t < tris.Count; t++) { var (g, a, b, c) = tris[t]; var k = GK((V(g, a) + V(g, b) + V(g, c)) / 3f); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new(); l.Add(t); }
                foreach (var g0 in armG) for (int v = 0; v < g0.P.Length / 3; v++)
                {
                    double hw = 0; for (int q = 0; q < 4; q++) { int b = g0.BI[v * 4 + q]; if (HandBone(b)) hw += g0.BW[v * 4 + q] / 255.0; }
                    if (hw < 0.5) continue;
                    var p = V(g0, v); var n = V(g0, v, true); if (n.LengthSquared() < 1e-12f) continue; n.Normalize();
                    var (x, y, z) = GK(p); float best = 0.01f; int bt = -1; Vector3 bc = default;
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                        if (grid.TryGetValue((x + i, y + j, z + k), out var l))
                            foreach (var t in l)
                            {
                                if (triN[t] != Vector3.Zero && Vector3.Dot(triN[t], n) < 0.3f) continue;
                                var (g, a, b, c) = tris[t]; var cp = Closest(p, V(g, a), V(g, b), V(g, c)); float d = Vector3.Distance(p, cp); if (d < best) { best = d; bt = t; bc = cp; }
                            }
                    if (bt < 0) continue;
                    var off = bc - p; float h = Vector3.Dot(off, n);
                    if ((off - n * h).Length() > 0.002f || h >= puff * 0.9f) continue;
                    if (h < 0.0002f) { poking++; }
                    var nr = new Vector3(g0.N[v * 3], g0.N[v * 3 + 1], g0.N[v * 3 + 2]); if (nr.LengthSquared() > 1e-12f) nr.Normalize();
                    var needR = nr * (puff - h);
                    var tr = tris[bt];
                    foreach (var cv in new[] { tr.a, tr.b, tr.c })
                    {
                        var need = needR;
                        var key = RK(tr.g, cv);
                        if (!push.TryGetValue(key, out var old) || old.LengthSquared() < need.LengthSquared()) push[key] = need;
                    }
                }
            }
            return push;
        }

        /// <summary>The glove drawn the way Rockstar draws decals (logos lying on a shirt): its "ped" shader becomes
        /// "ped_decal_decoration" (render bucket 2, the decal pass with its depth bias) and "ped_default" the cutout file
        /// (bucket 3), exactly the pair Rockstar's own decal drawables carry; the parameter lists stay as they are (the
        /// same ones). Lying a millimetre over the hand's skin, the glove otherwise fought the skin for the same depth and
        /// the skin showed through in blotches.</summary>
        static void DecalShaders(Drawable dr)
        {
            if (Environment.GetEnvironmentVariable("GLOVE_DECAL") == "0") return;
            uint ped = JenkHash.GenHash("ped"), pedDefault = JenkHash.GenHash("ped_default");
            JenkIndex.Ensure("ped_decal_decoration"); JenkIndex.Ensure("ped_decal_decoration.sps"); JenkIndex.Ensure("ped_default_cutout.sps"); JenkIndex.Ensure("ped_default");
            foreach (var sh in dr.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>())
            {
                if (sh.Name.Hash == ped) { sh.Name = new MetaHash(JenkHash.GenHash("ped_decal_decoration")); sh.FileName = new MetaHash(JenkHash.GenHash("ped_decal_decoration.sps")); sh.RenderBucket = 2; }
                else if (sh.Name.Hash == pedDefault) { sh.FileName = new MetaHash(JenkHash.GenHash("ped_default_cutout.sps")); sh.RenderBucket = 3; }
            }
        }

        /// <summary>The glove's cloth only, pushed out by `puff` (m) along its normals. Every detail level: lower ones test
        /// against the base arm's high-detail skin with a looser distance.</summary>
        public static byte[] Build(byte[] glove, RpfFileEntry ge, byte[] baseArm, RpfFileEntry be, float puff, out string info, Texture gloveTex = null, Texture skinTex = null, Dictionary<(int, int, int), Vector3> extra = null, Dictionary<(int, int, int), (int, int, int)> landed = null)
        {
            var (y, set, armY) = Open3(glove, ge, baseArm, be);
            var field = WornOver.Count > 0 ? new SkinField(WornOver.Append(armY), true) : new SkinField(armY);
            Tex gt = gloveTex != null ? Tex.From(gloveTex, 2048) : null, stx = skinTex != null ? Tex.From(skinTex, 2048) : null; bool shapeMatch = false;
            // the shape test where the glove's skin is a Rockstar arm's skin (at least 30 % of its high-detail triangles);
            // the texture test only where it is not (DLC gloves have their own arm shape)
            {
                int on = 0, all = 0;
                foreach (var m in y.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries)
                {
                    var vd = g.VertexData; var ib = g.IndexBuffer.Indices;
                    for (int k = 0; k + 2 < ib.Length; k += 3) { all++; if (set.Near(vd.GetVector3(ib[k], 0), 0.0012f) && set.Near(vd.GetVector3(ib[k + 1], 0), 0.0012f) && set.Near(vd.GetVector3(ib[k + 2], 0), 0.0012f)) on++; }
                }
                shapeMatch = all > 0 && on >= 0.3 * all;
            }
            // the glove sheet's skin tone: its texels on the plain forearm and upper-arm skin (shape-matched gloves only)
            (int, int, int)? sheetSkin = null;
            if (shapeMatch && gt != null)
            {
                var lb = new List<int>(); var lg = new List<int>(); var lr = new List<int>();
                var armB = new HashSet<int> { 40, 41, 66, 69, 70, 95 };
                foreach (var m in y.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries)
                {
                    var vd = g.VertexData; int st = vd.VertexStride; var ib = g.IndexBuffer.Indices; var ids = g.BoneIds;
                    int wo = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 1), io = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 2); if (wo < 0 || io < 0) continue;
                    double ArmW(int v) { double w = 0; for (int k = 0; k < 4; k++) { int li = vd.VertexBytes[v * st + io + k]; int bn = ids != null && li < ids.Length ? ids[li] : li; if (armB.Contains(bn)) w += vd.VertexBytes[v * st + wo + k] / 255.0; } return w; }
                    for (int k = 0; k + 2 < ib.Length; k += 3)
                    {
                        if (!(ArmW(ib[k]) >= 0.9 && ArmW(ib[k + 1]) >= 0.9 && ArmW(ib[k + 2]) >= 0.9)) continue;
                        if (!(set.Near(vd.GetVector3(ib[k], 0), 0.0012f) && set.Near(vd.GetVector3(ib[k + 1], 0), 0.0012f) && set.Near(vd.GetVector3(ib[k + 2], 0), 0.0012f))) continue;
                        var uv = (vd.GetVector2(ib[k], 6) + vd.GetVector2(ib[k + 1], 6) + vd.GetVector2(ib[k + 2], 6)) / 3f;
                        float u = uv.X - MathF.Floor(uv.X), vv = uv.Y - MathF.Floor(uv.Y);
                        int o = (Math.Clamp((int)(vv * gt.H), 0, gt.H - 1) * gt.W + Math.Clamp((int)(u * gt.W), 0, gt.W - 1)) * 4;
                        lb.Add(gt.Px[o]); lg.Add(gt.Px[o + 1]); lr.Add(gt.Px[o + 2]);
                    }
                }
                if (lb.Count >= 20 && stx != null)
                {
                    lb.Sort(); lg.Sort(); lr.Sort(); var cand = (lb[lb.Count / 2], lg[lg.Count / 2], lr[lr.Count / 2]);
                    // only when it is a skin tone (near Rockstar's): on a yellow or white glove the sheet's "forearm" is glove
                    int Med(int ch) { var l = new List<int>(); for (int i = ch; i < stx.Px.Length; i += 4) l.Add(stx.Px[i]); l.Sort(); return l[l.Count / 2]; }
                    if ((Math.Abs(cand.Item1 - Med(0)) + Math.Abs(cand.Item2 - Med(1)) + Math.Abs(cand.Item3 - Med(2))) / 3.0 < 40) sheetSkin = cand;
                }
            }
            int kept = 0, dropped = 0, lod = 0, weighted = 0; var finalTris = new List<(Vector3 a, Vector3 b, Vector3 c)>(); var finalN = new List<Vector3>();
            foreach (var models in Lods(y.Drawables[0]))
            {
                float tol = lod == 0 ? 0.0012f : 0.004f; lod++;
                foreach (var m in models)
                    foreach (var g in m.Geometries)
                    {
                        var vd = g.VertexData; int n = vd.VertexCount; var ib = g.IndexBuffer.Indices;
                        var P = new Vector3[n]; var isSkin = new bool[n];
                        for (int v = 0; v < n; v++) { P[v] = vd.GetVector3(v, 0); isSkin[v] = set.Near(P[v], tol); }
                        var outIdx = new List<ushort>(); var nrm = new Vector3[n]; var inCloth = new bool[n];
                        // Rockstar's skin tone only for DLC gloves: a white glove is close to it and lost pieces
                        var painted = shapeMatch && gt != null && stx != null ? PaintedTris(g, gt, stx, false, sheetSkin) : null;
                        // the painted test is per triangle and flickers on thin finger strips (a yellow glove's fingers came
                        // out in shards): each triangle takes what most of its neighbours are, twice
                        if (painted != null)
                        {
                            int tn0 = ib.Length / 3; var byV = new Dictionary<(int, int, int), List<int>>();
                            (int, int, int) VK(int v) => ((int)MathF.Round(P[v].X * 5000), (int)MathF.Round(P[v].Y * 5000), (int)MathF.Round(P[v].Z * 5000));
                            for (int t = 0; t < tn0; t++) for (int q = 0; q < 3; q++) { var kk = VK(ib[t * 3 + q]); if (!byV.TryGetValue(kk, out var l)) byV[kk] = l = new(); l.Add(t); }
                            for (int pass = 0; pass < 2; pass++)
                            {
                                var nx = (bool[])painted.Clone();
                                for (int t = 0; t < tn0; t++)
                                {
                                    int yes = 0, all = 0; var seenT = new HashSet<int>();
                                    for (int q = 0; q < 3; q++) foreach (var u in byV[VK(ib[t * 3 + q])]) if (u != t && seenT.Add(u)) { all++; if (painted[u]) yes++; }
                                    if (all >= 3) { if (yes * 3 >= all * 2) nx[t] = true; else if (yes * 3 <= all) nx[t] = false; }
                                }
                                painted = nx;
                            }
                        }
                        // per triangle: its texture is a skin tone (near Rockstar's skin sheet median, or the glove sheet's
                        // own forearm skin) at most of its sample points
                        bool[] toned = null;
                        if (painted != null)
                        {
                            toned = new bool[ib.Length / 3];
                            int Med(int ch) { var l = new List<int>(); for (int i = ch; i < stx.Px.Length; i += 4) l.Add(stx.Px[i]); l.Sort(); return l[l.Count / 2]; }
                            int mb = Med(0), mg = Med(1), mr = Med(2);
                            bool Tone(Vector2 uv)
                            {
                                float u = uv.X - MathF.Floor(uv.X), v = uv.Y - MathF.Floor(uv.Y);
                                int o = (Math.Clamp((int)(v * gt.H), 0, gt.H - 1) * gt.W + Math.Clamp((int)(u * gt.W), 0, gt.W - 1)) * 4;
                                if ((Math.Abs(gt.Px[o] - mb) + Math.Abs(gt.Px[o + 1] - mg) + Math.Abs(gt.Px[o + 2] - mr)) / 3f < 30) return true;
                                return sheetSkin is var (sb, sg, sr) && (Math.Abs(gt.Px[o] - sb) + Math.Abs(gt.Px[o + 1] - sg) + Math.Abs(gt.Px[o + 2] - sr)) / 3f < 22;
                            }
                            for (int t = 0; t < toned.Length; t++)
                            {
                                var a = vd.GetVector2(ib[t * 3], 6); var b = vd.GetVector2(ib[t * 3 + 1], 6); var c = vd.GetVector2(ib[t * 3 + 2], 6); var ce = (a + b + c) / 3f;
                                toned[t] = new[] { ce, (ce + a) / 2, (ce + b) / 2, (ce + c) / 2 }.Count(Tone) >= 3;
                            }
                        }
                        int vst = vd.VertexStride, wof = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 1), iof = Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 2); var gids = g.BoneIds;
                        // per finger segment one decision: each triangle on a finger bone takes the majority call of its
                        // segment
                        int DomBone(int v)
                        {
                            if (wof < 0 || iof < 0) return -1; int best = -1, bw = -1;
                            for (int q = 0; q < 4; q++) { int w = vd.VertexBytes[v * vst + wof + q]; if (w > bw) { bw = w; int li = vd.VertexBytes[v * vst + iof + q]; best = gids != null && li < gids.Length ? gids[li] : li; } }
                            return best;
                        }
                        bool FingerBone(int bn) => (bn >= 43 && bn <= 64) || (bn >= 72 && bn <= 93);
                        var rawSkin = new bool[ib.Length / 3]; var seg = new int[ib.Length / 3];
                        for (int k = 0; k + 2 < ib.Length; k += 3)
                        {
                            int a = ib[k], b = ib[k + 1], c = ib[k + 2];
                            bool onSkin0 = isSkin[a] && isSkin[b] && isSkin[c];
                            seg[k / 3] = DomBone(a);
                            // costume and DLC hands (not built on a Rockstar arm) keep their whole hand: only arm skin goes
                            bool handPart = FingerBone(seg[k / 3]) || seg[k / 3] == 42 || seg[k / 3] == 71;
                            // off the Rockstar skin but painted with skin (the glove model's own wrist and the skin inside its
                            // openings): skin as well. Kept, it sat over the arm as a strip of another tone with a hard edge
                            // above the cuff; the arm's own skin is
                            // underneath everywhere, since every arm style has the same hand
                            bool skinPaint = shapeMatch && painted != null && !painted[k / 3] && toned != null && toned[k / 3];
                            rawSkin[k / 3] = shapeMatch ? (onSkin0 && (painted == null || !painted[k / 3])) || skinPaint : onSkin0 && !handPart;
                        }
                        var segSkin = new Dictionary<int, (int skin, int all)>();
                        for (int t = 0; t < rawSkin.Length; t++) if (FingerBone(seg[t])) { var x = segSkin.GetValueOrDefault(seg[t]); segSkin[seg[t]] = (x.skin + (rawSkin[t] ? 1 : 0), x.all + 1); }
                        // whole fingers: a glove does not stop half-way along a finger (fingerless ones stop after the first
                        // joint), so when two of a finger's three segments are glove the whole finger is (a yellow glove's
                        // fingertips read as skin on its texture and were cut)
                        var segGlove = new Dictionary<int, bool>();
                        int[][] chains = { new[] { 43, 44, 45 }, new[] { 48, 49, 50 }, new[] { 52, 53, 54 }, new[] { 55, 56, 57 }, new[] { 58, 59, 60 },
                                           new[] { 72, 73, 74 }, new[] { 77, 78, 79 }, new[] { 81, 82, 83 }, new[] { 84, 85, 86 }, new[] { 87, 88, 89 } };
                        double GloveFrac(int bn) => segSkin.TryGetValue(bn, out var x) && x.all > 0 ? 1 - x.skin / (double)x.all : -1;
                        foreach (var ch in chains)
                        {
                            int votes = ch.Count(bn => GloveFrac(bn) >= 0.4);
                            foreach (var bn in ch) if (segSkin.ContainsKey(bn)) segGlove[bn] = votes >= 2 || GloveFrac(bn) >= 0.5;
                        }
                        foreach (var kv in segSkin) if (!segGlove.ContainsKey(kv.Key)) segGlove[kv.Key] = kv.Value.skin * 2 <= kv.Value.all;
                        // the skin calls, then small islands of "skin" inside the glove are glove after all: a glove has
                        // no holes of one or two triangles, only real openings
                        var drop = new bool[ib.Length / 3];
                        for (int t = 0; t < drop.Length; t++)
                        {
                            drop[t] = rawSkin[t];
                            if (FingerBone(seg[t]) && segGlove.TryGetValue(seg[t], out var gl0)) drop[t] = !gl0;
                        }
                        {
                            var byPlace = new Dictionary<(int, int, int), List<int>>();
                            (int, int, int) PK(int v) => ((int)MathF.Round(P[v].X * 5000), (int)MathF.Round(P[v].Y * 5000), (int)MathF.Round(P[v].Z * 5000));
                            for (int t = 0; t < drop.Length; t++) for (int q = 0; q < 3; q++) { var kk = PK(ib[t * 3 + q]); if (!byPlace.TryGetValue(kk, out var l)) byPlace[kk] = l = new(); l.Add(t); }
                            var seenI = new bool[drop.Length];
                            for (int t0 = 0; t0 < drop.Length; t0++)
                            {
                                if (!drop[t0] || seenI[t0]) continue;
                                var comp = new List<int> { t0 }; seenI[t0] = true; bool touchesGlove = false;
                                for (int qi = 0; qi < comp.Count; qi++)
                                {
                                    int t = comp[qi];
                                    for (int q = 0; q < 3; q++) foreach (var u in byPlace[PK(ib[t * 3 + q])])
                                    {
                                        if (!drop[u]) { touchesGlove = true; continue; }
                                        if (!seenI[u]) { seenI[u] = true; comp.Add(u); }
                                    }
                                }
                                if (touchesGlove && comp.Count < 8) foreach (var t in comp) drop[t] = false;
                            }
                        }
                        for (int k = 0; k + 2 < ib.Length; k += 3)
                        {
                            int a = ib[k], b = ib[k + 1], c = ib[k + 2];
                            // on a Rockstar arm's skin and not painted as glove: skin; off the skin: cloth
                            bool onSkin = isSkin[a] && isSkin[b] && isSkin[c];
                            // other gloves (DLC, costume hands): shape only. Their own hands and cuffs match no Rockstar arm, so
                            // they stay whole; the texture test cut light, yellow and skin-coloured gloves apart
                            if (drop[k / 3])
                            {
                                dropped++;
                                continue;
                            }
                            outIdx.Add(ib[k]); outIdx.Add(ib[k + 1]); outIdx.Add(ib[k + 2]); kept++;
                            var fn = Vector3.Cross(P[b] - P[a], P[c] - P[a]);
                            nrm[a] += fn; nrm[b] += fn; nrm[c] += fn; inCloth[a] = inCloth[b] = inCloth[c] = true;
                        }
                        // loose pieces apart from the glove itself (skin strips the tests missed): only pieces of at least 8 %
                        // of the largest one stay
                        if (outIdx.Count > 0)
                        {
                            int tn = outIdx.Count / 3; var parent = Enumerable.Range(0, n).ToArray();
                            int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
                            var place = new Dictionary<(int, int, int), int>();
                            for (int v = 0; v < n; v++) { var key = ((int)MathF.Round(P[v].X * 5000), (int)MathF.Round(P[v].Y * 5000), (int)MathF.Round(P[v].Z * 5000)); if (place.TryGetValue(key, out var o)) parent[Find(v)] = Find(o); else place[key] = v; }
                            for (int t = 0; t < tn; t++) { int a = outIdx[t * 3], b = outIdx[t * 3 + 1], c = outIdx[t * 3 + 2]; parent[Find(a)] = Find(b); parent[Find(b)] = Find(c); }
                            var size = new Dictionary<int, int>(); for (int t = 0; t < tn; t++) { int r0 = Find(outIdx[t * 3]); size[r0] = size.GetValueOrDefault(r0) + 1; }
                            int big = size.Values.Max(); var keep = new List<ushort>(); var nrm2 = new Vector3[n]; var in2 = new bool[n];
                            for (int t = 0; t < tn; t++)
                            {
                                if (size[Find(outIdx[t * 3])] < 0.08 * big) { kept--; dropped++; continue; }
                                int a = outIdx[t * 3], b = outIdx[t * 3 + 1], c = outIdx[t * 3 + 2]; keep.Add((ushort)a); keep.Add((ushort)b); keep.Add((ushort)c);
                                var fn = Vector3.Cross(P[b] - P[a], P[c] - P[a]); nrm2[a] += fn; nrm2[b] += fn; nrm2[c] += fn; in2[a] = in2[b] = in2[c] = true;
                            }
                            outIdx = keep; nrm = nrm2; inCloth = in2;
                        }
                        // seam copies share a place: one normal per place, so the cloth does not split open when pushed
                        var byPos = new Dictionary<(int, int, int), Vector3>();
                        (int, int, int) Key(Vector3 p) => ((int)MathF.Round(p.X * 5000), (int)MathF.Round(p.Y * 5000), (int)MathF.Round(p.Z * 5000));
                        for (int v = 0; v < n; v++) if (inCloth[v]) { var key = Key(P[v]); byPos[key] = byPos.GetValueOrDefault(key) + nrm[v]; }
                        // outward: one direction for the whole part (the winding's own normals, flipped once if most of them
                        // point at the hand inside); a per-vertex flip tore the fingertips into shards
                        int inward = 0, outward = 0;
                        for (int v = 0; v < n; v++)
                        {
                            if (!inCloth[v]) continue; var nn0 = byPos[Key(P[v])]; if (nn0.LengthSquared() < 1e-20f) continue; nn0.Normalize();
                            bool ahead = set.Near(P[v] + nn0 * 0.006f, 0.005f), behind = set.Near(P[v] - nn0 * 0.006f, 0.005f);
                            if (ahead && !behind) inward++; else if (behind && !ahead) outward++;
                        }
                        float flip = inward > outward ? -1f : 1f;
                        // the model's own vertex normals (what the game lights it with) point outward: averaged per place
                        bool hasN = (((uint)vd.Info.Flags) & (1u << 3)) != 0;
                        var byPosN = new Dictionary<(int, int, int), Vector3>();
                        if (hasN) for (int v = 0; v < n; v++) if (inCloth[v]) { var key = Key(P[v]); byPosN[key] = byPosN.GetValueOrDefault(key) + vd.GetVector3(v, 3); }
                        // no uniform push: a glove pushed out 3 mm all over looked swollen, out of proportion. Each vertex only rises to `puff` over the arm's skin under it (painted-on parts lie on that
                        // skin; modelled cloth mostly sits clear of it already and stays where Rockstar put it). Seam copies
                        // share a place and get the same lift, so the cloth does not split.
                        // the glove's vertices take the weights of the hand skin under them: with its own weights the glove
                        // bent differently from the hand in poses and the skin came through in patches
                        int moved = 0;
                        if (wof >= 0 && iof >= 0 && Environment.GetEnvironmentVariable("GLOVE_WEIGHTS") != "own")
                            for (int v = 0; v < n; v++)
                            {
                                if (!inCloth[v]) continue;
                                // gloves made on a Rockstar arm: all their cloth (thick padding too; it folded apart from the thumb web);
                                // costume hands only close on the skin, their fur, claws and loose cuffs keep their own weights
                                var q = field.Nearest(P[v], DomBone(v)); if (q == null || Vector3.Distance(q.P, P[v]) > (shapeMatch ? 0.02f : 0.008f)) continue;
                                var li = new byte[4]; bool ok = true;
                                for (int qq = 0; qq < 4 && ok; qq++)
                                {
                                    if (q.W[qq] == 0) { li[qq] = 0; continue; }
                                    int idx = gids != null ? Array.IndexOf(gids, (ushort)q.Bones[qq]) : (q.Bones[qq] < 256 ? q.Bones[qq] : -1);
                                    if (idx < 0 || idx > 255) ok = false; else li[qq] = (byte)idx;
                                }
                                if (!ok) continue;
                                for (int qq = 0; qq < 4; qq++) { vd.VertexBytes[v * vst + wof + qq] = q.W[qq]; vd.VertexBytes[v * vst + iof + qq] = li[qq]; }
                                moved++;
                            }
                        if (lod == 1) weighted += moved;
                        float reach = (float)Nd.Env("GLOVE_REACH", 0.006);
                        var lift = new Dictionary<(int, int, int), Vector3>();
                        for (int v = 0; v < n; v++)
                        {
                            if (!inCloth[v]) continue; var key = Key(P[v]); if (lift.ContainsKey(key)) continue;
                            var hn = field.Height(P[v]); var add = Vector3.Zero;
                            if (hn is var (h, sn2) && h > -0.01f)
                            {
                                float up = Math.Max(-h, field.Above(P[v], sn2, reach)) + puff;
                                if (up > 0) add = sn2 * up;
                            }
                            lift[key] = add;
                        }
                        // then from the skin's side: every skin vertex under the glove must have the glove's surface (not
                        // only its corners) at least `puff` above it. A flat glove triangle over a curved finger sags
                        // between its corners, and the skin came through there in patches. The triangle over a skin vertex
                        // that is too close is pushed out along that skin's normal; a few rounds.
                        if (outIdx.Count >= 3)
                        {
                            var Q = new Dictionary<(int, int, int), Vector3>(); foreach (var kv in lift) Q[kv.Key] = kv.Key is var kk ? Vector3.Zero : Vector3.Zero;
                            for (int v = 0; v < n; v++) if (inCloth[v]) Q[Key(P[v])] = P[v] + lift[Key(P[v])];
                            var triK = new List<((int, int, int) a, (int, int, int) b, (int, int, int) c)>();
                            for (int t = 0; t + 2 < outIdx.Count; t += 3) triK.Add((Key(P[outIdx[t]]), Key(P[outIdx[t + 1]]), Key(P[outIdx[t + 2]])));
                            // in the rest pose and (high detail) in the game's captured poses too: skin and glove posed
                            // with their weights; skin that comes through in a pose pushes the glove out, the push turned
                            // back into the rest pose with the glove vertex's own blend
                            var poseList = new List<Matrix[]> { null };
                            if (lod == 1) foreach (var ps in Poses) poseList.Add(ps.Skin);
                            static Matrix Blend(int[] bones, byte[] w, Matrix[] M)
                            {
                                var r = new Matrix(); float ws = 0;
                                for (int qq = 0; qq < 4; qq++) { if (w[qq] == 0 || bones[qq] < 0 || bones[qq] >= M.Length) continue; float f = w[qq] / 255f; r += M[bones[qq]] * f; ws += f; }
                                return ws > 0 ? r / ws : Matrix.Identity;
                            }
                            var keyB = new Dictionary<(int, int, int), (int[] b, byte[] w)>();
                            for (int v = 0; v < n; v++)
                            {
                                if (!inCloth[v] || keyB.ContainsKey(Key(P[v]))) continue;
                                var bb = new int[4]; var ww = new byte[4];
                                if (wof >= 0 && iof >= 0) for (int qq = 0; qq < 4; qq++) { int li = vd.VertexBytes[v * vst + iof + qq]; bb[qq] = gids != null && li < gids.Length ? gids[li] : li; ww[qq] = vd.VertexBytes[v * vst + wof + qq]; }
                                keyB[Key(P[v])] = (bb, ww);
                            }
                            var skinP = new List<Vector3[]>(); var skinN = new List<Vector3[]>(); var keyM = new List<Dictionary<(int, int, int), Matrix>>(); var keyInv = new List<Dictionary<(int, int, int), Matrix>>();
                            foreach (var M in poseList)
                            {
                                var sp0 = new Vector3[field.All.Count]; var sn0 = new Vector3[field.All.Count];
                                for (int qi = 0; qi < sp0.Length; qi++)
                                {
                                    var e = field.All[qi];
                                    if (M == null) { sp0[qi] = e.P; sn0[qi] = e.N; continue; }
                                    var bm = Blend(e.Bones, e.W, M); sp0[qi] = Vector3.TransformCoordinate(e.P, bm); var nn2 = Vector3.TransformNormal(e.N, bm); nn2.Normalize(); sn0[qi] = nn2;
                                }
                                skinP.Add(sp0); skinN.Add(sn0);
                                var km = new Dictionary<(int, int, int), Matrix>(); var ki = new Dictionary<(int, int, int), Matrix>();
                                foreach (var kv in keyB) { var bm = M == null ? Matrix.Identity : Blend(kv.Value.b, kv.Value.w, M); km[kv.Key] = bm; ki[kv.Key] = M == null ? Matrix.Identity : Matrix.Invert(bm); }
                                keyM.Add(km); keyInv.Add(ki);
                            }
                            int rounds = (int)Nd.Env("GLOVE_ROUNDS", 16); float step = (float)Nd.Env("GLOVE_STEP", 0.8);
                            for (int round = 0; round < rounds; round++)
                            {
                                var push = new Dictionary<(int, int, int), Vector3>(); int low = 0;
                                for (int pi = 0; pi < poseList.Count; pi++)
                                {
                                    var Qp = new Dictionary<(int, int, int), Vector3>();
                                    foreach (var kv in Q) Qp[kv.Key] = keyM[pi].TryGetValue(kv.Key, out var bm) ? Vector3.TransformCoordinate(kv.Value, bm) : kv.Value;
                                    var grid = new Dictionary<(int, int, int), List<int>>();
                                    (int, int, int) GK(Vector3 p) => ((int)MathF.Floor(p.X / 0.01f), (int)MathF.Floor(p.Y / 0.01f), (int)MathF.Floor(p.Z / 0.01f));
                                    for (int t = 0; t < triK.Count; t++) { var gk = GK((Qp[triK[t].a] + Qp[triK[t].b] + Qp[triK[t].c]) / 3f); if (!grid.TryGetValue(gk, out var gl)) grid[gk] = gl = new(); gl.Add(t); }
                                    var SP = skinP[pi]; var SN = skinN[pi];
                                    var triN = new Vector3[triK.Count];
                                    if (hasN) for (int t = 0; t < triK.Count; t++)
                                    {
                                        var tn = Vector3.Zero;
                                        foreach (var kk in new[] { triK[t].a, triK[t].b, triK[t].c }) if (byPosN.TryGetValue(kk, out var cn)) tn += pi == 0 ? cn : Vector3.TransformNormal(cn, keyM[pi][kk]);
                                        if (tn.LengthSquared() > 1e-12f) tn.Normalize(); triN[t] = tn;
                                    }
                                    for (int qi = 0; qi < SP.Length; qi++)
                                    {
                                        var spP = SP[qi]; var spN = SN[qi];
                                        var (x, y2, z) = GK(spP); float best = 0.01f; int bt = -1; Vector3 bc = default;
                                        for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int kq = -1; kq <= 1; kq++)
                                            if (grid.TryGetValue((x + i, y2 + j, z + kq), out var gl))
                                                foreach (var t in gl)
                                                {
                                                    // only glove that faces the way this skin does: the next finger's glove faces the other
                                                    // way, and measuring against it pushed this finger's glove into folds
                                                    if (hasN && triN[t] != Vector3.Zero && Vector3.Dot(triN[t], spN) < 0.3f) continue;
                                                    var cp = Closest(spP, Qp[triK[t].a], Qp[triK[t].b], Qp[triK[t].c]); float d = Vector3.Distance(spP, cp); if (d < best) { best = d; bt = t; bc = cp; }
                                                }
                                        if (bt < 0) continue;
                                        var off = bc - spP; float h = Vector3.Dot(off, spN);
                                        // only skin that lies under the glove, not beside an opening's edge (measuring along the
                                        // glove's own face normal instead tore costume hands apart)
                                        if ((off - spN * h).Length() > 0.002f || h >= puff * 0.9f) continue;
                                        // outward along the skin's rest normal, by what this pose lacks: every pose then pushes the
                                        // same way (turning a posed push back into the rest pose made poses push against each
                                        // other, and the glove never settled)
                                        low++; var needR = field.All[qi].N * (puff - h);
                                        foreach (var kk in new[] { triK[bt].a, triK[bt].b, triK[bt].c })
                                        {
                                            var need = needR;
                                            if (!push.TryGetValue(kk, out var old) || old.LengthSquared() < need.LengthSquared()) push[kk] = need;
                                        }
                                    }
                                }
                                if (low == 0) break;
                                foreach (var kv in push) Q[kv.Key] += kv.Value * step;
                            }
                            for (int v = 0; v < n; v++) if (inCloth[v])
                            {
                                // the verified push of the last round (keyed by where this vertex lands, which is the same
                                // every round): the high detail only, the one seen close up
                                var q = Q[Key(P[v])];
                                var qk0 = Key(q);
                                if (lod == 1 && extra != null && extra.TryGetValue(qk0, out var ex)) q += ex;
                                if (lod == 1 && landed != null) landed[Key(q)] = qk0;
                                vd.SetVector3(v, 0, q);
                            }
                            if (lod == 1) for (int t = 0; t < triK.Count; t++)
                            {
                                finalTris.Add((Q[triK[t].a], Q[triK[t].b], Q[triK[t].c]));
                                var tn = Vector3.Zero; foreach (var kk in new[] { triK[t].a, triK[t].b, triK[t].c }) if (byPosN.TryGetValue(kk, out var cn)) tn += cn;
                                finalN.Add(tn);
                            }
                        }
                        else for (int v = 0; v < n; v++) if (inCloth[v]) vd.SetVector3(v, 0, P[v] + lift[Key(P[v])]);
                        if (outIdx.Count == 0) outIdx.AddRange(new ushort[] { 0, 0, 0 });
                        g.IndexBuffer.SetIndices(outIdx.ToArray());
                    }
            }
            if (kept < 50) { info = $"only {kept} glove triangles: not a glove of its own (left out)"; return null; }
            // a costume hand with fewer or shorter fingers than the hand: the hand's fingertips come out of it. Per fingertip segment of the hand, how much lies under the glove and how
            // much out past a closed glove tip (a fingerless glove's open finger ends count for neither)
            if (!shapeMatch && finalTris.Count > 0)
            {
                var gridT = new Dictionary<(int, int, int), List<int>>();
                (int, int, int) TK(Vector3 p) => ((int)MathF.Floor(p.X / 0.01f), (int)MathF.Floor(p.Y / 0.01f), (int)MathF.Floor(p.Z / 0.01f));
                for (int t = 0; t < finalTris.Count; t++) { var k = TK((finalTris[t].a + finalTris[t].b + finalTris[t].c) / 3f); if (!gridT.TryGetValue(k, out var l)) gridT[k] = l = new(); l.Add(t); }
                var tips = new HashSet<int> { 45, 50, 54, 57, 60, 74, 79, 83, 86, 89 }; var cover = new Dictionary<int, (int under, int outside)>();
                foreach (var e in field.All)
                {
                    if (!tips.Contains(e.Dom)) continue;
                    var (x, yy, z) = TK(e.P); float best = 0.02f; int bt = -1; Vector3 bc = default;
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                        if (gridT.TryGetValue((x + i, yy + j, z + k), out var l)) foreach (var t in l) { var cp = Closest(e.P, finalTris[t].a, finalTris[t].b, finalTris[t].c); float d = Vector3.Distance(e.P, cp); if (d < best) { best = d; bt = t; bc = cp; } }
                    var c0 = cover.GetValueOrDefault(e.Dom);
                    if (bt < 0) continue;
                    // inside the glove (behind its outward surface, however thick the padding): under it. Out past a
                    // closed tip: in front of a surface that faces this skin point. Past an open finger end the rim's
                    // surface faces sideways and the point counts for neither.
                    var fn = finalN[bt]; if (fn.LengthSquared() < 1e-12f) continue; fn.Normalize();
                    var dv = e.P - bc; float side = Vector3.Dot(dv, fn);
                    if (side < 0.0005f) cover[e.Dom] = (c0.under + 1, c0.outside);
                    else if (dv.LengthSquared() > 1e-10f && Vector3.Dot(Vector3.Normalize(dv), fn) > 0.7f) cover[e.Dom] = (c0.under, c0.outside + 1);
                }
                // a fingertip mostly out of the glove (a costume hand with fewer or shorter fingers than the hand); a work glove's
                // slightly short tips (up to about a quarter out in the measure) look right worn and stay
                int poking = cover.Count(kv => kv.Value.outside >= 8 && kv.Value.outside >= 0.5 * (kv.Value.under + kv.Value.outside));
                if (poking >= 2) { info = $"costume hand with fewer or shorter fingers: {poking} fingertips come through it (left out)"; return null; }
            }
            var dr = y.Drawables[0];
            DecalShaders(dr);
            dr.BuildAllModels(); dr.BuildVertexDecls();
            var tmp = Path.Combine(Path.GetTempPath(), "purefx-glovelayer-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            try
            {
                var outBytes = XmlYdd.GetYdd(YddXml.GetXml(y, tmp), tmp).Save();
                info = $"{kept} cloth triangles kept, {dropped} skin triangles dropped, at least {puff * 1000:F1} mm over the skin, {weighted} vertices weighted like the skin";
                return outBytes;
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
    }
}
