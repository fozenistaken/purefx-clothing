using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>
    /// Glove layers for the arm swap: worn with an arm that has no hand (Handless, the same cut), so nothing lies under the
    /// glove's hand. From the glove's own model the whole hand is kept, below the cut, skin included (fingerless gloves keep
    /// their fingers); above the cut only the cloth, the cuff (triangles not lying on the Rockstar arm's skin). The model
    /// keeps its shape, weights and shaders: no flattening onto the hand (thick gloves looked painted on) and no decal
    /// shaders (there is no skin to fight).
    /// </summary>
    public static class GloveLayer2
    {
        /// <summary>Set by the last Build when the glove covers one hand only (worn over the arm's own hands, no swap).</summary>
        [ThreadStatic] public static bool OneHand;
        public static byte[] Build(byte[] glove, RpfFileEntry ge, byte[] baseArm, RpfFileEntry be, double cut, out string info, Texture gloveTex = null, Texture skinTex = null)
        {
            OneHand = false; bool women = WristCut.Gender == 'f'; int bare = 0;
            var y = new YddFile(); y.Load(glove, ge);
            var ba = new YddFile(); ba.Load(baseArm, be);
            // the Rockstar arm's skin at every level of detail (a glove's lower levels are matched with the arm's)
            var set = new GloveLayer.PosSet(0.004f);
            foreach (var dr in ba.Drawables ?? Array.Empty<Drawable>())
                foreach (var m in dr?.AllModels ?? Array.Empty<DrawableModel>())
                    foreach (var g in m?.Geometries ?? Array.Empty<DrawableGeometry>())
                        for (int v = 0; v < (g?.VertexData?.VertexCount ?? 0); v++) set.Add(g.VertexData.GetVector3(v, 0));
            // the arms it is worn over (WornOver: every arm style, else the Rockstar arm): cloth above the wrist that lies on
            // or under their skin (long gauntlets were made for slimmer arms and the forearm came through them in renders)
            // moves out along its normal until it clears the widest of them by GLOVE_CLEAR metres
            var field = new SkinRays(GloveLayer.WornOver.Count > 0 ? GloveLayer.WornOver : new List<YddFile> { ba });   // all skin: a long glove's sleeve meets the shoulder
            float clear = (float)Nd.Env("GLOVE_CLEAR", 0.0015); int pushed = 0, reweighted = 0; float most = 0;
            // the Rockstar arm's skin with its weights: sleeve and cuff cloth above the wrist bends with it (with their own
            // weights long gloves bent apart from the arm at the elbow and the skin came through in posed renders)
            var under = new GloveLayer.SkinField(new List<YddFile> { ba }, false);
            // skin painted on the glove's own sheet above the cut (its forearm skin did not lie on Rockstar's and was kept as
            // cuff: a band of another shade above the cuff in game): triangles whose texture is a skin tone, Rockstar's (the
            // skin sheet's median) or the sheet's own (sampled where its triangles do lie on Rockstar's skin)
            Tex gt = gloveTex != null ? Tex.From(gloveTex, 1024) : null, stx = skinTex != null ? Tex.From(skinTex, 1024) : null;
            (int b, int g, int r)? rock = null, sheet = null;
            int[] At(Tex t, Vector2 uv) { float u = uv.X - MathF.Floor(uv.X), v = uv.Y - MathF.Floor(uv.Y); int o = (Math.Clamp((int)(v * t.H), 0, t.H - 1) * t.W + Math.Clamp((int)(u * t.W), 0, t.W - 1)) * 4; return new int[] { t.Px[o], t.Px[o + 1], t.Px[o + 2] }; }
            static float Dist(int[] x, (int b, int g, int r) c) => (Math.Abs(x[0] - c.b) + Math.Abs(x[1] - c.g) + Math.Abs(x[2] - c.r)) / 3f;
            if (gt != null && stx != null)
            {
                int Med(int ch) { var l = new List<int>(); for (int i = ch; i < stx.Px.Length; i += 4) l.Add(stx.Px[i]); l.Sort(); return l[l.Count / 2]; }
                rock = (Med(0), Med(1), Med(2));
                var lb = new List<int>(); var lg = new List<int>(); var lr = new List<int>();
                foreach (var m in y.Drawables?[0]?.DrawableModels?.High ?? Array.Empty<DrawableModel>())
                    foreach (var g in m.Geometries ?? Array.Empty<DrawableGeometry>())
                    {
                        var vd = g.VertexData; var ib = g.IndexBuffer.Indices;
                        for (int t = 0; t + 2 < ib.Length; t += 3)
                        {
                            if (WristCut.Below(vd, ib[t], ib[t + 1], ib[t + 2], cut + 0.03)) continue;
                            if (!(set.Near(vd.GetVector3(ib[t], 0), 0.0012f) && set.Near(vd.GetVector3(ib[t + 1], 0), 0.0012f) && set.Near(vd.GetVector3(ib[t + 2], 0), 0.0012f))) continue;
                            var px = At(gt, (vd.GetVector2(ib[t], 6) + vd.GetVector2(ib[t + 1], 6) + vd.GetVector2(ib[t + 2], 6)) / 3f); lb.Add(px[0]); lg.Add(px[1]); lr.Add(px[2]);
                        }
                    }
                if (lb.Count >= 20) { lb.Sort(); lg.Sort(); lr.Sort(); var c = (lb[lb.Count / 2], lg[lg.Count / 2], lr[lr.Count / 2]); if (Dist(new[] { c.Item1, c.Item2, c.Item3 }, rock.Value) < 40) sheet = c; }
            }
            bool Toned(VertexData vd, ushort a, ushort b, ushort c)
            {
                if (rock == null) return false;
                var ua = vd.GetVector2(a, 6); var ub = vd.GetVector2(b, 6); var uc = vd.GetVector2(c, 6); var ce = (ua + ub + uc) / 3f; int n = 0;
                foreach (var uv in new[] { ce, (ce + ua) / 2, (ce + ub) / 2, (ce + uc) / 2 })
                {
                    var px = At(gt, uv); var sk = At(stx, uv); if (women && px[2] - px[0] < 0.15f * px[2]) continue;
                    if ((Math.Abs(px[0] - sk[0]) + Math.Abs(px[1] - sk[1]) + Math.Abs(px[2] - sk[2])) / 3f <= 28 || (sheet is { } sh && Dist(px, sh) < 22)) n++;
                }
                return n >= 3;
            }
            int hand = 0, cuff = 0, skin = 0, painted = 0; var handSide = new int[2];
            foreach (var dr in y.Drawables ?? Array.Empty<Drawable>())
                foreach (var m in dr?.AllModels ?? Array.Empty<DrawableModel>())
                    foreach (var g in m?.Geometries ?? Array.Empty<DrawableGeometry>())
                    {
                        if (g?.VertexData == null || g.IndexBuffer?.Indices == null) continue;
                        var vd = g.VertexData; var hw = Handless.HandWeights(g); var ib = g.IndexBuffer.Indices;
                        var onSkin = new bool[vd.VertexCount]; for (int v = 0; v < vd.VertexCount; v++) onSkin[v] = set.Near(vd.GetVector3(v, 0), 0.0012f);
                        int st = vd.VertexStride, wo = GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 1), io = GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 2); var gids = g.BoneIds;
                        if (wo >= 0 && io >= 0 && Environment.GetEnvironmentVariable("GLOVE_WEIGHTS") != "own")
                            for (int v = 0; v < vd.VertexCount; v++)
                            {
                                var p = vd.GetVector3(v, 0); var hh = WristCut.Height(p); if (!double.IsNaN(hh) && hh <= cut + 0.02) continue;
                                var q = under.Nearest(p, -1); if (q == null || Vector3.Distance(q.P, p) > 0.02f) continue;   // fur and loose cloth keep theirs
                                var li = new byte[4]; bool ok = true;
                                for (int k = 0; k < 4 && ok; k++)
                                {
                                    if (q.W[k] == 0) continue;
                                    int idx = gids != null ? Array.IndexOf(gids, (ushort)q.Bones[k]) : (q.Bones[k] < 256 ? q.Bones[k] : -1);
                                    if (idx < 0 || idx > 255) ok = false; else li[k] = (byte)idx;
                                }
                                if (!ok) continue;
                                for (int k = 0; k < 4; k++) { vd.VertexBytes[v * st + wo + k] = q.W[k]; vd.VertexBytes[v * st + io + k] = li[k]; }
                                reweighted++;
                            }
                        // a flat triangle across the round arm dips under the skin between its corners (large sleeve triangles
                        // showed the upper arm through in slivers): each corner also clears that sag, edge^2 / 8R (R 4 cm)
                        var edge = new float[vd.VertexCount];
                        for (int t = 0; t + 2 < ib.Length; t += 3)
                            for (int k = 0; k < 3; k++)
                            {
                                int i0 = ib[t + k], i1 = ib[t + (k + 1) % 3]; float l = Vector3.Distance(vd.GetVector3(i0, 0), vd.GetVector3(i1, 0));
                                edge[i0] = Math.Max(edge[i0], l); edge[i1] = Math.Max(edge[i1], l);
                            }
                        if (GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 3) >= 0)
                            for (int v = 0; v < vd.VertexCount; v++)
                            {

                                var p = vd.GetVector3(v, 0); var hh = WristCut.Height(p); if (!double.IsNaN(hh) && hh <= WristCut.ArmEnd - 0.01) continue;   // the hand stays; everything over the arm (it ends below the wrist) and the whole sleeve of a long glove counts
                                var n = vd.GetVector3(v, 3); if (n.LengthSquared() < 1e-6f) continue; n.Normalize();
                                float cv = clear + Math.Min(0.004f, edge[v] * edge[v] / (8 * 0.04f)); float up = field.Out(p, n, cv, 0.03f) + cv;
                                if (up > 0 && up <= 0.025f && !(women && hh > 0 && WristCut.Along(p, n) > 0.6f)) { vd.SetVector3(v, 0, p + n * up); pushed++; most = Math.Max(most, up); }   // deeper than 2.5 cm is no sleeve under the skin (pieces of the source model inside a shoulder)
                            }
                        // painted skin over the arm (from just below the wrist up): per triangle, then each takes what most of
                        // its neighbours are, twice (single triangles flickered: holes in cloth, shards of cloth over skin)
                        int tn = ib.Length / 3; var paint = new bool[tn];
                        for (int t = 0; t < tn; t++)
                        {
                            var ctr = (vd.GetVector3(ib[t * 3], 0) + vd.GetVector3(ib[t * 3 + 1], 0) + vd.GetVector3(ib[t * 3 + 2], 0)) / 3f; var h0 = WristCut.Height(ctr);
                            paint[t] = (double.IsNaN(h0) || h0 > WristCut.ArmEnd + 0.003) && Toned(vd, ib[t * 3], ib[t * 3 + 1], ib[t * 3 + 2]);
                        }
                        if (rock != null)
                        {
                            var byV = new Dictionary<(int, int, int), List<int>>();
                            (int, int, int) VK(int v) { var q = vd.GetVector3(v, 0); return ((int)MathF.Round(q.X * 5000), (int)MathF.Round(q.Y * 5000), (int)MathF.Round(q.Z * 5000)); }
                            for (int t = 0; t < tn; t++) for (int q = 0; q < 3; q++) { var kk = VK(ib[t * 3 + q]); if (!byV.TryGetValue(kk, out var l)) byV[kk] = l = new(); l.Add(t); }
                            for (int pass = 0; pass < 2; pass++)
                            {
                                var nx = (bool[])paint.Clone();
                                for (int t = 0; t < tn; t++)
                                {
                                    var ctr = (vd.GetVector3(ib[t * 3], 0) + vd.GetVector3(ib[t * 3 + 1], 0) + vd.GetVector3(ib[t * 3 + 2], 0)) / 3f; var h0 = WristCut.Height(ctr);
                                    if (!double.IsNaN(h0) && h0 <= WristCut.ArmEnd + 0.003) continue;
                                    int yes = 0, all = 0; var seenT = new HashSet<int>();
                                    for (int q = 0; q < 3; q++) foreach (var u in byV[VK(ib[t * 3 + q])]) if (u != t && seenT.Add(u)) { all++; if (paint[u]) yes++; }
                                    if (all >= 3) { if (yes * 3 >= all * 2) nx[t] = true; else if (yes * 3 <= all) nx[t] = false; }
                                }
                                paint = nx;
                            }
                        }
                        var keep = new List<ushort>(ib.Length);
                        for (int t = 0; t + 2 < ib.Length; t += 3)
                        {
                            int a = ib[t], b = ib[t + 1], c = ib[t + 2];
                            bool inHand = WristCut.Below(vd, ib[t], ib[t + 1], ib[t + 2], cut);   // the same plane as Handless: no gap, no overlap
                            bool isSkin = onSkin[a] && onSkin[b] && onSkin[c];
                            if (paint[t / 3]) { painted++; continue; }   // the glove's painted skin over the arm: the arm's own shows there
                            if (inHand) { hand++; if (women && isSkin && Toned(vd, ib[t], ib[t + 1], ib[t + 2])) bare++; var (sd, hh, _) = WristCut.Where((vd.GetVector3(a, 0) + vd.GetVector3(b, 0) + vd.GetVector3(c, 0)) / 3f); if (sd >= 0 && hh < -0.04) handSide[sd]++; }
                            else if (isSkin) { skin++; continue; }
                            else cuff++;
                            keep.Add(ib[t]); keep.Add(ib[t + 1]); keep.Add(ib[t + 2]);
                        }
                        if (keep.Count == 0) keep.AddRange(new ushort[] { 0, 0, 0 });
                        g.IndexBuffer.SetIndices(keep.ToArray());
                    }
            info = $"{hand} hand triangles, {cuff} cuff triangles kept, {skin} arm skin triangles dropped, {painted} painted skin triangles dropped, {pushed} vertices moved off the skin (most {most * 1000:F1} mm), {reweighted} bend with the arm";
            // a glove on one hand only (mp_m_security:0 paints it on the skin hand of a one-handed model): without the arm's
            // hands the other hand would be missing, so it is worn over the arm's own hands (the wardrobe keeps them) and its
            // hand sits GLOVE_PUFF metres off that skin, as the flush layers did
            if (handSide[0] == 0 || handSide[1] == 0)
            {
                if (women && bare > 0.8 * hand) { info += "; an arm with one hand, no glove on it"; return null; }
                OneHand = true; float puff = (float)Nd.Env("GLOVE_PUFF", 0.001);
                foreach (var dr in y.Drawables ?? Array.Empty<Drawable>())
                    foreach (var m in dr?.AllModels ?? Array.Empty<DrawableModel>())
                        foreach (var g in m?.Geometries ?? Array.Empty<DrawableGeometry>())
                        {
                            var vd = g?.VertexData; if (vd == null || GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 3) < 0) continue;
                            for (int v = 0; v < vd.VertexCount; v++)
                            {
                                var p = vd.GetVector3(v, 0); var hh = WristCut.Height(p); if (double.IsNaN(hh) || hh > cut) continue;
                                var n = vd.GetVector3(v, 3); if (n.LengthSquared() < 1e-6f) continue; n.Normalize();
                                vd.SetVector3(v, 0, p + n * puff);
                            }
                        }
                info += $"; one hand only (left {handSide[0]}, right {handSide[1]} finger triangles): worn over the arm's own hands";
            }
            return hand == 0 ? null : y.Save();
        }
    }
}
