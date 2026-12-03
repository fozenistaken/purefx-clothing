namespace ArmFit
{
    static class DebugView
    {
        /// Hole (red) / poke (yellow) overlay for an arm mesh that is already in hand (same rules as the scoring, dent 4 cm).
        public static byte[] Overlay(Gpu gpu, float[] B, float[] C, float[] T, float[] A)
        {
            int W = gpu.AtlasW, H = gpu.AtlasH;
            bool Hole(int i) { float occ = Math.Min(T[i], C[i]); float r = Math.Min(B[i], occ); bool dent = A[i] < occ && A[i] <= r + 0.04f; return B[i] < occ && Math.Min(A[i], occ) > r + 0.02f && !dent; }
            bool Poke(int i) => !float.IsInfinity(T[i]) && A[i] < T[i] - 0.002f && A[i] > T[i] - 0.02f && A[i] < C[i];
            bool Er(Func<int, bool> f, int i) { int x = i % W, y = i / W, lx = x % gpu.TileW, ly = y % gpu.TileH; return lx > 0 && ly > 0 && lx < gpu.TileW - 1 && ly < gpu.TileH - 1 && f(i) && f(i + 1) && f(i - 1) && f(i + W) && f(i - W); }
            var rgb = Preview.CompositeRgb(gpu, new List<float[]> { A, T, C }, new[] { Preview.Palette[0], Preview.Palette[1], Preview.Palette[2] });
            for (int i = 0; i < W * H; i++)
            {
                if (Er(Hole, i)) { rgb[i * 3] = 255; rgb[i * 3 + 1] = 0; rgb[i * 3 + 2] = 40; }
                else if (Er(Poke, i)) { rgb[i * 3] = 255; rgb[i * 3 + 1] = 230; rgb[i * 3 + 2] = 0; }
            }
            return rgb;
        }

        /// Review strip: one row per arm, columns = chosen poses x {front-left, back-right}. Plain shading, no marks.
        /// mode: 0 alone, 1 forced, 2 tee, 3 sleeve. Context: head + pants.
        public static void Sheet(char g, string coll, int local, int[] armIds, int mode, string png, string tee, string sleeve, List<Pose> allPoses, string[] poseNames)
        {
            var poses = poseNames.Select(n => allPoses.First(p => p.Name == n)).ToList();
            var top = Catalog.Tops(g).First(t => t.Coll.Equals(coll == "base" ? "" : coll, StringComparison.OrdinalIgnoreCase) && t.Local == local);
            var views = new[] { View.Around(35, 10, "front_l"), View.Around(215, 10, "back_r") };
            using var gpu = new Gpu(views, poses.Count, 0.004f, -0.58f, -0.25f, 1.16f, 1.25f, poses.Count * 2);
            gpu.SetPoses(poses);
            var C = gpu.Render(SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd"))));
            var T = gpu.Render(SkinMesh.Load(top.File));
            string uFile = mode switch { 1 => top.ForcedFile, 2 => tee, 3 => sleeve, _ => null };
            var U = gpu.Render(uFile == null ? null : SkinMesh.Load(uFile));
            var rows = new List<byte[]>();
            foreach (var armId in armIds)
            {
                var A = gpu.Render(SkinMesh.Load(Catalog.Resolve(g, "", "uppr", armId)));
                rows.Add(Preview.CompositeRgb(gpu, new List<float[]> { A, T, U, C },
                    new[] { new byte[] { 224, 172, 138 }, new byte[] { 74, 112, 196 }, new byte[] { 120, 170, 110 }, new byte[] { 190, 190, 190 } }));
            }
            Png.Write(png, gpu.AtlasW, gpu.AtlasH * rows.Count, rows.SelectMany(r => r).ToArray());
        }

        /// Renders scene "arm + top (+ undershirt) + head/legs" for the given poses, marking hole pixels red and poke pixels yellow,
        /// with exactly the same rules as the GPU scoring shader (including the 4-neighbour erosion).
        public static void Run(char g, string coll, int local, int[] armIds, int mode, string png, string tee, string sleeve, string capture, int[] poseSel)
        {
            var sk = Skel.Load(Paths.Yft(g));
            var allPoses = Measure.Poses(sk, g, capture);
            var poses = poseSel == null ? allPoses : poseSel.Select(i => allPoses[i]).ToList();
            var top = Catalog.Tops(g).First(t => t.Coll.Equals(coll == "base" ? "" : coll, StringComparison.OrdinalIgnoreCase) && t.Local == local);
            using var gpu = new Gpu(Preview.StdViews().Take(8).ToArray(), poses.Count, 0.004f, -0.75f, -0.5f, 1.5f, 1.7f, 8);
            gpu.SetPoses(poses);
            var B = gpu.Render(SkinMesh.Load(Catalog.Resolve(g, "", "uppr", 15)));
            var C = gpu.Render(SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd"))));
            var T = gpu.Render(SkinMesh.Load(top.File));
            string uFile = mode switch { 1 => top.ForcedFile, 2 => tee, 3 => sleeve, _ => null };
            var Uw = gpu.Render(uFile == null ? null : SkinMesh.Load(uFile));
            int W = gpu.AtlasW, H = gpu.AtlasH;
            var rows = new List<byte[]>();
            foreach (var armId in armIds)
            {
                var A = gpu.Render(SkinMesh.Load(Catalog.Resolve(g, "", "uppr", armId)));
                var tm = new float[W * H]; for (int i = 0; i < tm.Length; i++) tm[i] = Math.Min(T[i], Uw[i]);
                bool Hole(int i) { float occ = Math.Min(tm[i], C[i]); float r = Math.Min(B[i], occ); return B[i] < occ && Math.Min(A[i], occ) > r + 0.02f; }
                bool Poke(int i) => !float.IsInfinity(tm[i]) && A[i] < tm[i] - 0.002f && A[i] > tm[i] - 0.02f && A[i] < C[i];
                bool Eroded(Func<int, bool> f, int i)
                {
                    int x = i % W, y = i / W, lx = x % gpu.TileW, ly = y % gpu.TileH;
                    if (lx == 0 || ly == 0 || lx == gpu.TileW - 1 || ly == gpu.TileH - 1) return false;
                    return f(i) && f(i + 1) && f(i - 1) && f(i + W) && f(i - W);
                }
                var rgb = Preview.CompositeRgb(gpu, new List<float[]> { A, T, Uw, C }, new[] { Preview.Palette[0], Preview.Palette[1], Preview.Palette[4], Preview.Palette[2] });
                int nh = 0, np = 0;
                for (int i = 0; i < W * H; i++)
                {
                    if (Eroded(Hole, i)) { rgb[i * 3] = 255; rgb[i * 3 + 1] = 0; rgb[i * 3 + 2] = 40; nh++; }
                    else if (Eroded(Poke, i)) { rgb[i * 3] = 255; rgb[i * 3 + 1] = 230; rgb[i * 3 + 2] = 0; np++; }
                }
                Console.WriteLine($"arm {armId}: hole={nh} poke={np}");
                rows.Add(rgb);
            }
            Png.Write(png, W, H * rows.Count, rows.SelectMany(r => r).ToArray());
        }
    }
}
