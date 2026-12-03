using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit
{
    static class Paths
    {
        public static readonly string Rock = Environment.GetEnvironmentVariable("ARMFIT_ROCK") ?? DataFolder.Of("rock");
        public static readonly string Parts = Environment.GetEnvironmentVariable("ARMFIT_PARTS") ?? DataFolder.Of("parts");
        public static readonly string Anims = Environment.GetEnvironmentVariable("ARMFIT_ANIMS") ?? DataFolder.Of("anims");
        public static string Ped(char g) => g == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
        public static string Gender(char g) => g == 'm' ? "male" : "female";
        public static string BaseArm(char g, int n) => Path.Combine(Rock, Gender(g), "base", $"uppr_{n:000}_{(g == 'm' ? "r" : "r")}.ydd");
        public static string Yft(char g) => Path.Combine(Rock, Gender(g), "base", Ped(g) + ".yft");
        public static string Part(char g, string file) => Path.Combine(Parts, Ped(g), file);
    }

    static class Preview
    {
        public static YcdFile Ycd(string name)
        {
            var d = Inspect.Res(Path.Combine(Paths.Anims, name + ".ycd"), out var e);
            var y = new YcdFile(); y.Load(d, e); return y;
        }

        /// Offline test poses from clips (fallback until game-captured poses exist).
        public static List<Pose> OfflinePoses(Skel sk, char g)
        {
            string mv = g == 'm' ? "move_m@generic" : "move_f@generic";
            var gen = Ycd(mv); var hu = Ycd("missminuteman_1ig_2");
            var amb = Ycd(g == 'm' ? "amb@world_human_hang_out_street@male_c@base" : "amb@world_human_hang_out_street@female_hold_arm@base");
            var veh = Ycd("veh@std@ds@base");
            var ps = new List<Pose> { sk.BindPose() };
            ps.Add(sk.FromClip(gen, "walk", 0.0f, "walk_a"));
            ps.Add(sk.FromClip(gen, "walk", 0.5f, "walk_b"));
            ps.Add(sk.FromClip(gen, "run", 0.25f, "run_a"));
            ps.Add(sk.FromClip(gen, "run", 0.75f, "run_b"));
            ps.Add(sk.FromClip(hu, "handsup_base", 0.5f, "handsup"));
            ps.Add(sk.FromClip(amb, "base", 0.5f, "idle_arms"));
            var vehClip = veh.ClipMap.Values.Select(c => c.Clip?.ShortName).FirstOrDefault(n => n == "sit") ?? veh.ClipMap.Values.Select(c => c.Clip?.ShortName).FirstOrDefault(n => n != null && n.StartsWith("steer")) ?? "horn";
            ps.Add(sk.FromClip(veh, vehClip, 0.5f, "drive"));
            return ps;
        }

        public static View[] StdViews() => new[] {
            View.Around(0, 0, "front"), View.Around(45, 0, "front_l"), View.Around(90, 0, "left"), View.Around(135, 0, "back_l"),
            View.Around(180, 0, "back"), View.Around(225, 0, "back_r"), View.Around(270, 0, "right"), View.Around(315, 0, "front_r"),
            View.Around(0, 40, "front_hi"), View.Around(180, 40, "back_hi") };

        /// 28 views: the 8 horizontal ones, 8 raised 40°, 4 steep 70° (into the collar), 8 lowered -30° (up into the sleeves).
        public static View[] DenseViews()
        {
            var v = new List<View>();
            for (int a = 0; a < 360; a += 45) v.Add(View.Around(a, 0, $"h{a}"));
            for (int a = 0; a < 360; a += 45) v.Add(View.Around(a, 40, $"hi{a}"));
            for (int a = 0; a < 360; a += 90) v.Add(View.Around(a, 70, $"top{a}"));
            for (int a = 0; a < 360; a += 45) v.Add(View.Around(a, -30, $"lo{a}"));
            return v.ToArray();
        }
        /// 16 views a person standing around sees: the 8 horizontal ones and the 8 raised 40° (no views from below into
        /// the hem or steeply down into the collar). Used to judge how open a top is.
        public static View[] LevelViews() => DenseViews().Where(v => v.Name.StartsWith("h")).ToArray();
        public static View[] JudgeViews() => Environment.GetEnvironmentVariable("ARMFIT_VIEWS") switch { "dense" => DenseViews(), "level" => LevelViews(), _ => StdViews() };

        public static readonly byte[][] Palette = {
            new byte[] { 222, 170, 140 }, new byte[] { 70, 110, 200 }, new byte[] { 200, 200, 200 }, new byte[] { 60, 60, 60 },
            new byte[] { 90, 170, 90 }, new byte[] { 230, 60, 60 }, new byte[] { 230, 200, 40 } };

        /// Composite: each mesh colored, front-most wins, shaded by depth slope.
        public static void Composite(Gpu gpu, List<float[]> layers, string png, byte[][] colors = null)
            => Png.Write(png, gpu.AtlasW, gpu.AtlasH, CompositeRgb(gpu, layers, colors));

        public static byte[] CompositeRgb(Gpu gpu, List<float[]> layers, byte[][] colors = null)
        {
            colors ??= Palette;
            int W = gpu.AtlasW, H = gpu.AtlasH; var rgb = new byte[W * H * 3];
            var depth = new float[W * H]; var id = new int[W * H];
            for (int i = 0; i < W * H; i++)
            {
                float best = float.PositiveInfinity; int bi = -1;
                for (int l = 0; l < layers.Count; l++) if (layers[l][i] < best) { best = layers[l][i]; bi = l; }
                depth[i] = best; id[i] = bi;
            }
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                byte[] c = id[i] < 0 ? new byte[] { 25, 25, 30 } : colors[id[i] % colors.Length];
                float shade = 1;
                if (id[i] >= 0 && x + 1 < W && y + 1 < H && !float.IsInfinity(depth[i + 1]) && !float.IsInfinity(depth[i + W]))
                {
                    float dx = (depth[i + 1] - depth[i]) / gpu.PixelSize, dy = (depth[i + W] - depth[i]) / gpu.PixelSize;
                    var n = Vector3.Normalize(new Vector3(-dx, dy, -1));
                    shade = 0.35f + 0.65f * Math.Max(0, Vector3.Dot(n, Vector3.Normalize(new Vector3(-0.4f, 0.5f, -1))));
                }
                for (int k = 0; k < 3; k++) rgb[i * 3 + k] = (byte)Math.Min(255, c[k] * shade);
            }
            // thin separator line at the top of each tile row
            for (int x = 0; x < W; x++) { rgb[x * 3] = 80; rgb[x * 3 + 1] = 80; rgb[x * 3 + 2] = 90; }
            return rgb;
        }
    }
}
