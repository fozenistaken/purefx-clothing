using System.Text;
using System.Text.Json;

namespace ArmFit
{
    static class Measure
    {
        public static List<Pose> Poses(Skel sk, char g, string captureJson = null)
        {
            if (captureJson != null && File.Exists(captureJson))
            {
                var (cap, rep) = sk.FromGameCapture(captureJson);
                Console.Write(rep);
                return cap;
            }
            var ps = new List<Pose> { sk.BindPose() };
            var gen = Preview.Ycd(g == 'm' ? "move_m@generic" : "move_f@generic");
            var mp = Preview.Ycd(g == 'm' ? "move_m@multiplayer" : "move_f@multiplayer");
            var walkSrc = g == 'm' ? gen : mp;
            foreach (var ph in new[] { 0f, 0.25f, 0.5f, 0.75f }) ps.Add(sk.FromClip(walkSrc, "walk", ph, $"walk_{ph:F2}"));
            ps.Add(sk.FromClip(mp, "run", 0.25f, "run_0.25")); ps.Add(sk.FromClip(mp, "run", 0.75f, "run_0.75"));
            ps.Add(sk.FromClip(gen, "sprint", 0.3f, "sprint_0.30"));
            ps.Add(sk.FromClip(Preview.Ycd("missminuteman_1ig_2"), "handsup_base", 0.5f, "handsup"));
            ps.Add(sk.FromClip(Preview.Ycd(g == 'm' ? "amb@world_human_hang_out_street@male_c@base" : "amb@world_human_hang_out_street@female_hold_arm@base"), "base", 0.5f, "hangout"));
            ps.Add(sk.FromClip(Preview.Ycd("anim@heists@heist_corona@single_team"), "single_team_loop_one", 0.3f, "arms_crossed"));
            ps.Add(sk.FromClip(Preview.Ycd("veh@std@ds@base"), "steer_no_lean", 0.5f, "drive"));
            ps.Add(sk.FromClip(Preview.Ycd("weapons@pistol@"), "aim_med_loop", 0f, "pistol_aim"));
            return ps;
        }

        public static Gpu MakeGpu(int poseCount) =>
            new Gpu(Preview.JudgeViews(), poseCount, 0.004f, -0.75f, -0.5f, 1.5f, 1.7f, 16);

        public static (int[] ids, SkinMesh[] arms) Arms(char g)
        {
            var ids = new List<int>(); var arms = new List<SkinMesh>();
            for (int n = 0; n <= 15; n++)
            {
                var f = Catalog.Resolve(g, "", "uppr", n);
                if (f == null) continue;
                var m = SkinMesh.Load(f);
                if (m.IsEmpty) continue;
                ids.Add(n); arms.Add(m);
            }
            return (ids.ToArray(), arms.ToArray());
        }

        public static void Run(char g, string outJsonl, string tee, string sleeve, string capture, int limit, string only)
        {
            var sk = Skel.Load(Paths.Yft(g));
            var poses = Poses(sk, g, capture);
            var (ids, arms) = Arms(g);
            Console.WriteLine($"{g}: poses={poses.Count} [{string.Join(",", poses.Select(p => p.Name))}] arms=[{string.Join(",", ids)}]");
            var body = arms[Array.IndexOf(ids, 15)];
            var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
            using var gpu = MakeGpu(poses.Count);
            gpu.SetPoses(poses);
            gpu.InitLayers(arms.Length);
            gpu.RenderToSlice(body, Gpu.SB);
            gpu.RenderToSlice(ctxMesh, Gpu.SCtx);
            // tee: comma-separated candidates in order of preference; each top gets the first one that fits under it
            var teeFiles = tee.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            var teeMeshes = teeFiles.Select(SkinMesh.Load).ToArray();
            const int TeeOk = 150;  // worst pose: at most this many poke pixels over all views (about 2 cm2 per view)
            gpu.RenderToSlice(SkinMesh.Load(sleeve), Gpu.SUSleeve);
            for (int k = 0; k < arms.Length; k++) gpu.RenderToSlice(arms[k], Gpu.SArm0 + k);
            // chest: bare-body triangles driven by the upper spine (SKEL_Spine2, SKEL_Spine3)
            var chest = body.SubsetByBones(new HashSet<int> { sk.TagToIndex[24817], sk.TagToIndex[24818] }, "chest");
            gpu.RenderToSlice(chest, Gpu.SChest);
            int[] frontViews = { 0, 1, 7, 8 };   // front, front-left, front-right, front from above
            int idleP = Math.Max(0, poses.FindIndex(p => p.Name == "idle" || p.Name == "bind"));
            int ChestFront(uint[] t) => frontViews.Sum(v => (int)t[idleP * gpu.Views.Length + v]);
            gpu.RenderToSlice(null, Gpu.STop);
            int chestRef = ChestFront(gpu.ScoreChest());
            Console.WriteLine($"chest reference (no top): {chestRef} px in front views, pose {poses[idleP].Name}");

            var tops = Catalog.Tops(g);
            if (only != null) tops = tops.Where(t => t.Key.Contains(only, StringComparison.OrdinalIgnoreCase)).ToList();
            if (limit > 0) tops = tops.Take(limit).ToList();
            int K = arms.Length, V = gpu.Views.Length, P = poses.Count, T = V * P;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using var w = new StreamWriter(outJsonl, false, new UTF8Encoding(false));
            w.WriteLine(JsonSerializer.Serialize(new { header = true, g = g.ToString(), arms = ids, tees = teeFiles.Select(Path.GetFileName), teeFiles, armArea = arms.Select(a => Math.Round(a.Area, 4)), poses = poses.Select(p => p.Name), views = gpu.Views.Select(v => v.Name), modes = new[] { "alone", "forced", "tee", "sleeve" }, pixel = gpu.PixelSize }));
            int done = 0, missing = 0;
            foreach (var t in tops)
            {
                if (t.File == null) { missing++; w.WriteLine(JsonSerializer.Serialize(new { key = t.Key, missing = true })); continue; }
                SkinMesh top, forced = null;
                try { top = SkinMesh.Load(t.File); if (t.ForcedFile != null) forced = SkinMesh.Load(t.ForcedFile); }
                catch (Exception ex) { w.WriteLine(JsonSerializer.Serialize(new { key = t.Key, error = ex.Message })); continue; }
                var st = System.Diagnostics.Stopwatch.StartNew(); bool verbose = Environment.GetEnvironmentVariable("ARMFIT_VERBOSE") == "1";
                gpu.RenderToSlice(top, Gpu.STop);
                gpu.RenderToSlice(forced, Gpu.SUForced);
                if (verbose) Console.WriteLine($"    render {st.ElapsedMilliseconds} ms");
                double chestShare = chestRef > 0 ? Math.Round(ChestFront(gpu.ScoreChest()) / (double)chestRef, 3) : 0;
                // undershirt fit: poke of each candidate through this top, worst pose and total
                var teeWorst = new int[teeMeshes.Length]; var teeTotal = new int[teeMeshes.Length];
                for (int ti = 0; ti < teeMeshes.Length; ti++)
                {
                    gpu.RenderToSlice(teeMeshes[ti], Gpu.SUTee);
                    var u = gpu.ScoreUnder();
                    for (int p = 0; p < P; p++) { int s = 0; for (int v = 0; v < V; v++) s += (int)u[p * V + v]; teeWorst[ti] = Math.Max(teeWorst[ti], s); teeTotal[ti] += s; }
                }
                int teeChoice = Array.FindIndex(teeWorst, x => x <= TeeOk);
                if (teeChoice < 0) teeChoice = Array.IndexOf(teeTotal, teeTotal.Min());
                if (teeChoice != teeMeshes.Length - 1) gpu.RenderToSlice(teeMeshes[teeChoice], Gpu.SUTee);
                if (verbose) Console.WriteLine($"    chest+tees {st.ElapsedMilliseconds} ms");
                var c = gpu.Score();
                if (verbose) Console.WriteLine($"    score {st.ElapsedMilliseconds} ms");
                // sum views per pose: out[mode][k][pose][metric]
                var res = new int[Gpu.Modes][][][];
                for (int mo = 0; mo < Gpu.Modes; mo++)
                {
                    res[mo] = new int[K + 1][][];
                    for (int k = 0; k <= K; k++)
                    {
                        res[mo][k] = new int[P][];
                        for (int p = 0; p < P; p++)
                        {
                            var s = new int[3];
                            for (int v = 0; v < V; v++) { int b = ((mo * (K + 1) + k) * T + p * V + v) * 3; for (int m = 0; m < 3; m++) s[m] += (int)c[b + m]; }
                            res[mo][k][p] = s;
                        }
                    }
                }
                w.WriteLine(JsonSerializer.Serialize(new
                {
                    key = t.Key, g = t.G.ToString(), coll = t.Coll, local = t.Local, global = t.Global, custom = t.Custom,
                    file = t.File, rockArm = t.RockArm, forced8 = t.Forced8, forcedNote = t.ForcedNote, forcedFile = t.ForcedFile,
                    verts = top.VertexCount, cloth = top.ClothVerts, area = Math.Round(top.Area, 4), dropped = top.DroppedFar,
                    chest = chestShare, tee = teeChoice, teeWorst, teeTotal, teeOk = Enumerable.Range(0, teeMeshes.Length).Where(i => teeWorst[i] <= TeeOk).ToArray(), r = res
                }));
                if (Environment.GetEnvironmentVariable("ARMFIT_VERBOSE") == "1") { w.Flush(); Console.WriteLine($"  {t.Key} v={top.VertexCount} cloth={top.ClothVerts} {sw.Elapsed.TotalSeconds:F1}s"); }
                Throttle.Pace();
                if (++done % 100 == 0) Console.WriteLine($"  {done}/{tops.Count}  {sw.Elapsed.TotalSeconds:F0}s");
            }
            Console.WriteLine($"done {done} tops, {missing} missing files, {sw.Elapsed.TotalSeconds:F1}s");
        }
    }
}
