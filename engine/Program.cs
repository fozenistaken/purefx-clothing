using ArmFit;

System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
Throttle.Init();

switch (args[0])
{
    case "syscheck": SysCheck.Run(); break;
    case "facts":
        foreach (var f in args.Skip(1))
        {
            var (fd, fe) = ArmFit.Pipe.Studio.ReadResource(f); var m = ArmFit.Pipe.MeshFacts.Of(fd, fe);
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                triangles = m.Triangles, area = m.Area, low = m.Low, high = m.High, leg = m.Leg, ring = m.Ring, textures = m.TextureNames, upperArm = m.UpperArm, forearm = m.Forearm, hoodUp = m.HoodUp, hoodDown = m.HoodDown, openFront = m.OpenFront,
                share = Enum.GetValues<ArmFit.Pipe.Body>().ToDictionary(b => b.ToString().ToLowerInvariant(), b => m.Share[(int)b]),
            }));
        }
        break;
    case "detect":
        {
            if (!ArmFit.Pipe.PieceKey.TryParse(args[1], out var dk)) { Environment.ExitCode = 3; break; }
            var (dd, de) = ArmFit.Pipe.Studio.ReadResource(args[2]);
            var finds = ArmFit.Pipe.Detect.Shape(dk, ArmFit.Pipe.MeshFacts.Of(dd, de), args.Contains("game"));
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { finds }, ArmFit.Pipe.Detect.Json));
        }
        break;
    case "packtorsos":
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { torsos = ArmFit.Pipe.CustomTorsos.Find(args[1][0], Catalog.PackTorsos(args[1][0])) }));
        break;
    case "tags":
        {
            if (!ArmFit.Pipe.PieceKey.TryParse(args[1], out var tk)) { Environment.ExitCode = 3; break; }
            var (td0, te0) = ArmFit.Pipe.Studio.ReadResource(args[2]);
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { tags = ArmFit.Pipe.Tags.Of(tk, ArmFit.Pipe.MeshFacts.Of(td0, te0), args.Skip(3)) }));
        }
        break;
    case "bodycheck":
        foreach (char bg in "mf")
        {
            var sk = ArmFit.Pipe.ProjectGame.Open(args[1], 0, Array.Empty<string>(), Path.Combine(Path.GetTempPath(), "purefx-bodycheck")).Skeleton(bg);
            var joints = sk.BindPose().Joint; var legs = ArmFit.Pipe.BodyMap.Legs;
            var diff = sk.S.Bones.Items.Where(b => ArmFit.Pipe.BodyMap.ByName(b.Name ?? "") != ArmFit.Pipe.BodyMap.Region(b.Index)).Select(b => $"{b.Index} {b.Name}").ToList();
            for (int i = 0; i < legs.Length; i++) { var j = joints[ArmFit.Pipe.BodyMap.LegBones[i]]; if ((j - legs[i]).Length() > 0.001f) diff.Add($"leg joint {i}: {j}"); }
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { gender = bg.ToString(), differences = diff }));
        }
        Directory.Delete(Path.Combine(Path.GetTempPath(), "purefx-bodycheck"), true);
        break;
    case "keycheck": ArmFit.Pipe.PieceKey.Check(args.Skip(1)); break;
    case "copies":
        {
            // copies <gta folder> <regex on "folder/file">: every copy of matching game clothing files, with pack and size
            var gf = ArmFit.Pipe.GameFiles.Open(args[1]);
            var rx = new System.Text.RegularExpressions.Regex(args[2], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (var (key, cl) in gf.Copies.Where(kv => rx.IsMatch(kv.Key)).OrderBy(kv => kv.Key))
                foreach (var c in cl.OrderBy(c => c.prio)) Console.WriteLine($"{key}  prio {c.prio}  {c.pack}  {c.size}  {c.path}");
            break;
        }
    case "ycd": foreach (var a in args.Skip(1)) Inspect.Ycd(a); break;
    case "yft": Inspect.Yft(args[1]); break;
    case "ydd": foreach (var a in args.Skip(1)) Inspect.Ydd(a); break;
    case "preview":
    {
        // preview <m|f> <out.png> <ydd>...   renders body context + given meshes in offline poses
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Preview.OfflinePoses(sk, g);
        Console.WriteLine("poses: " + string.Join(", ", poses.Select(p => p.Name)));
        var meshes = args.Skip(3).Where(a => a != "--nocull").Select(a => a.EndsWith(".bin") ? WebExport.LoadMesh(a) : SkinMesh.Load(a)).ToList();
        foreach (var m in meshes) Console.WriteLine($"  {m.Name}: v={m.VertexCount} t={m.TriCount} cloth={m.ClothVerts} area={m.Area:F3}");
        var head = SkinMesh.Load(Paths.Part(g, "head_000_r.ydd"));
        var legs = SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd"));
        if (args.Length > 4 && args[^1] == "--nocull") Gpu.FrontCCW = !Gpu.FrontCCW;
        // close-up: PV_PIX=0.001 (metres per pixel), PV_WIN=x0,y0,w,h (metres)
        var pinv = System.Globalization.CultureInfo.InvariantCulture;
        float ppix = float.Parse(Environment.GetEnvironmentVariable("PV_PIX") ?? "0.004", pinv);
        var pw = (Environment.GetEnvironmentVariable("PV_WIN") ?? "-0.75,-1.05,1.5,2.0").Split(',').Select(x => float.Parse(x, pinv)).ToArray();
        using var gpu = new Gpu(Preview.StdViews(), poses.Count, ppix, pw[0], pw[1], pw[2], pw[3], 10);
        gpu.SetPoses(poses);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var layers = new List<float[]>();
        foreach (var m in meshes) layers.Add(gpu.Render(m));
        layers.Add(gpu.Render(head)); layers.Add(gpu.Render(legs));
        Console.WriteLine($"render {sw.ElapsedMilliseconds} ms for {layers.Count} meshes");
        Preview.Composite(gpu, layers, args[2]);
        break;
    }
    case "gallery":
    {
        // gallery <m|f> <out.png> <ydd>...   one row per mesh: bind front/back/side, walk front_l. Context: head + legs.
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var all = Preview.OfflinePoses(sk, g);
        var poses = new List<Pose> { all[0] };
        var views = new[] { View.Around(0, 0, "front"), View.Around(180, 0, "back"), View.Around(90, 0, "left"), View.Around(30, 20, "fl") };
        var files = args.Skip(3).ToList();
        var head = SkinMesh.Load(Paths.Part(g, "head_000_r.ydd"));
        var legs = SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd"));
        using var gpu = new Gpu(views, 1, 0.005f, -0.75f, -0.5f, 1.5f, 1.35f, 4);
        gpu.SetPoses(poses);
        var ctxL = new List<float[]> { gpu.Render(head), gpu.Render(legs) };
        int W = gpu.AtlasW, H = gpu.AtlasH;
        var big = new List<float[]>[files.Count];
        string tmp = Path.Combine(Path.GetTempPath(), "purefx-gal"); Directory.CreateDirectory(tmp);
        var rows = new List<byte[]>();
        foreach (var f in files)
        {
            var m = SkinMesh.Load(f);
            Console.WriteLine($"{Path.GetFileName(f)} v={m.VertexCount} area={m.Area:F3} cloth={m.ClothVerts}");
            var p = Path.Combine(tmp, "row.png");
            var rgb = Preview.CompositeRgb(gpu, new List<float[]> { gpu.Render(m), ctxL[0], ctxL[1] }, new[] { Preview.Palette[0], Preview.Palette[3], Preview.Palette[2] });
            rows.Add(rgb);
        }
        var all2 = rows.SelectMany(r => r).ToArray();
        Png.Write(args[2], W, H * rows.Count, all2);
        break;
    }
    case "measure":
    {
        // measure <m|f> <out.jsonl> <tee.ydd> <sleeve.ydd> [--capture poses.json] [--limit n] [--only text]
        string Opt(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        Measure.Run(args[1][0], args[2], args[3], args[4], Opt("--capture"), int.Parse(Opt("--limit") ?? "0"), Opt("--only"));
        break;
    }
    case "debug":
    {
        // debug <m|f> <coll|base> <local> <arms,comma> <mode 0-3> <out.png> <tee> <sleeve> [--poses 0,5,8] [--capture f]
        string Opt(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var ps = Opt("--poses")?.Split(',').Select(int.Parse).ToArray();
        DebugView.Run(args[1][0], args[2], int.Parse(args[3]), args[4].Split(',').Select(int.Parse).ToArray(), int.Parse(args[5]), args[6], args[7], args[8], Opt("--capture"), ps);
        break;
    }
    case "capcheck":
    {
        // capcheck <m|f> <poses.json> <out.png>   fit report, game-vs-offline walk comparison, preview of captured poses
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var (cap, rep) = sk.FromGameCapture(args[2]);
        Console.Write(rep);
        // compare: hand/elbow/head positions game vs offline clip, same clip and phase
        var off = Measure.Poses(sk, g);
        var tags = new ushort[] { 31086, 18905, 57005, 22711, 2992, 11816 };
        foreach (var name in new[] { "walk_0.00", "walk_0.50", "handsup" })
        {
            var a = cap.FirstOrDefault(p => p.Name == name); var b = off.FirstOrDefault(p => p.Name == name);
            if (a == null || b == null) continue;
            var s = new System.Text.StringBuilder($"  {name,-10} game vs offline (mm):");
            foreach (var t in tags)
            {
                int i = sk.TagToIndex[t];
                var bind = SharpDX.Matrix.Invert(sk.S.Bones.Items[i].BindTransformInv);
                var pa = (bind * a.Skin[i]).TranslationVector; var pb = (bind * b.Skin[i]).TranslationVector;
                s.Append($" {sk.S.Bones.Items[i].Name}={(pa - pb).Length() * 1000:F0}");
                if (t == 18905) s.Append($" [game {pa} offline {pb}]");
            }
            Console.WriteLine(s);
        }
        var head = SkinMesh.Load(Paths.Part(g, "head_000_r.ydd"));
        var legs = SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd"));
        var body = SkinMesh.Load(Catalog.Resolve(g, "", "uppr", 15));
        var views = new[] { View.Around(0, 0, "front"), View.Around(90, 0, "left"), View.Around(180, 0, "back"), View.Around(30, 25, "fl") };
        using var gpu = new Gpu(views, cap.Count, 0.005f, -0.8f, -1.1f, 1.6f, 2.4f, 16);
        gpu.SetPoses(cap);
        Preview.Composite(gpu, new List<float[]> { gpu.Render(body), gpu.Render(head), gpu.Render(legs) }, args[3], new[] { Preview.Palette[0], Preview.Palette[3], Preview.Palette[2] });
        Console.WriteLine("poses: " + string.Join(", ", cap.Select(p => p.Name)));
        break;
    }
    case "sheets":
    {
        // sheets <m|f> <list.tsv> <outDir> <tee> <sleeve> <poses.json>
        // list.tsv lines: coll<TAB>local<TAB>arms(comma)<TAB>mode<TAB>name
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var (cap, _) = sk.FromGameCapture(args[6]);
        var poseNames = new[] { "idle", "walk_0.25", "run_0.25", "handsup", "arms_crossed", "cuffed", "pistol_aim", "drive" };
        Directory.CreateDirectory(args[3]);
        foreach (var line in File.ReadAllLines(args[2]).Where(l => l.Trim().Length > 0))
        {
            var p = line.Split('\t');
            DebugView.Sheet(g, p[0], int.Parse(p[1]), p[2].Split(',').Select(int.Parse).ToArray(), int.Parse(p[3]), Path.Combine(args[3], p[4] + ".png"), args[4], args[5], cap, poseNames);
            Throttle.Pace();
            Console.WriteLine("sheet " + p[4]);
        }
        break;
    }
    case "webexport":
    {
        // webexport <m|f> <outDir> <poses.json> <page_data.json> <tee> <sleeve>
        WebExport.Run(args[1][0], args[2], args[3], args[4], args[5], args[6]);
        break;
    }
    case "skincheck":
    {
        // skincheck <m|f> <poses.json>  : finds tops whose skinned vertices fly away in a pose, and which bones cause it
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var (cap, _) = sk.FromGameCapture(args[2]);
        foreach (var p in cap.Take(3)) Console.WriteLine($"root skin {p.Name}: t={p.Skin[0].TranslationVector} r0={p.Skin[0].Row1}");
        Console.WriteLine($"root bone: index {sk.S.Bones.Items[0].Index} tag {sk.S.Bones.Items[0].Tag} inSorted={sk.S.BonesSorted.Contains(sk.S.Bones.Items[0])} tags0={sk.S.Bones.Items.Count(b => b.Tag == 0)} map0={sk.TagToIndex[0]}");
        // bone sanity: skin matrices with odd scale or huge translation
        for (int b = 0; b < sk.Count; b++)
            foreach (var p in cap)
            {
                var m = p.Skin[b];
                float sx = new SharpDX.Vector3(m.M11, m.M12, m.M13).Length();
                if (Math.Abs(sx - 1) > 0.05f || m.TranslationVector.Length() > 1.5f)
                { Console.WriteLine($"bone {b} {sk.S.Bones.Items[b].Name} pose {p.Name}: scale {sx:F2} t {m.TranslationVector.Length():F2}"); break; }
            }
        int bad = 0;
        foreach (var t in Catalog.Tops(g))
        {
            if (t.File == null) continue;
            var m = SkinMesh.Load(t.File);
            var worst = ""; float wd = 0;
            foreach (var p in cap)
                for (int v = 0; v < m.VertexCount; v++)
                {
                    var pos = new SharpDX.Vector3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
                    var s = SharpDX.Vector3.Zero; float ws = 0;
                    for (int k = 0; k < 4; k++) { float w = m.W[v * 4 + k]; if (w == 0) continue; s += SharpDX.Vector3.TransformCoordinate(pos, p.Skin[m.I[v * 4 + k]]) * w; ws += w; }
                    s /= Math.Max(ws, 1);
                    float d = (s - pos).Length();
                    if (d > wd) { wd = d; worst = $"{p.Name} v{v} bones {m.I[v*4]},{m.I[v*4+1]},{m.I[v*4+2]},{m.I[v*4+3]} w {m.W[v*4]},{m.W[v*4+1]},{m.W[v*4+2]},{m.W[v*4+3]}"; }
                }
            // share of vertices that end up far from the body (> 1.2 m from the pelvis) in each pose
            var far = new List<string>();
            foreach (var p in cap)
            {
                int n = 0;
                for (int v = 0; v < m.VertexCount; v++)
                {
                    var pos = new SharpDX.Vector3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
                    var s = SharpDX.Vector3.Zero; float ws = 0;
                    for (int k = 0; k < 4; k++) { float w = m.W[v * 4 + k]; if (w == 0) continue; s += SharpDX.Vector3.TransformCoordinate(pos, p.Skin[m.I[v * 4 + k]]) * w; ws += w; }
                    s /= Math.Max(ws, 1);
                    if (s.Length() > 1.2f && pos.Length() < 1.2f) n++;
                }
                if (n > m.VertexCount / 20) far.Add($"{p.Name}:{100 * n / m.VertexCount}%");
            }
            if (far.Count > 0) { bad++; Console.WriteLine($"BROKEN {t.Key} {string.Join(" ", far)}"); }
        }
        Console.WriteLine($"{bad} tops where over 5% of the body's vertices leave the body in some pose");
        break;
    }
    case "bench":
    {
        // bench <m|f> <poses.json> : times each GPU scoring call
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        using var gpu = Measure.MakeGpu(poses.Count);
        gpu.SetPoses(poses); gpu.InitLayers(arms.Length);
        var swb = System.Diagnostics.Stopwatch.StartNew();
        void T(string n, Action a) { swb.Restart(); a(); Console.WriteLine($"{n}: {swb.ElapsedMilliseconds} ms"); }
        // real scene: body, context, a real top, an undershirt, all arms
        gpu.RenderToSlice(arms[^1], Gpu.SB);
        gpu.RenderToSlice(SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd"))), Gpu.SCtx);
        var topRec = Catalog.Tops(g).First(t => t.Custom && t.File != null);
        gpu.RenderToSlice(SkinMesh.Load(topRec.File), Gpu.STop);
        gpu.RenderToSlice(SkinMesh.Load(Catalog.Resolve(g, "", "accs", 0)), Gpu.SUTee);
        gpu.RenderToSlice(SkinMesh.Load(Catalog.Resolve(g, "", "accs", 0)), Gpu.SUSleeve);
        for (int k = 0; k < arms.Length; k++) gpu.RenderToSlice(arms[k], Gpu.SArm0 + k);
        uint[] fresh = null, old = null;
        for (int i = 0; i < 3; i++) T("Score (new)", () => fresh = gpu.Score());
        gpu.UseOldKernel = true; T("Score (old)", () => old = gpu.Score()); gpu.UseOldKernel = false;
        int diff = 0; long sum = 0; for (int i = 0; i < old.Length; i++) { if (old[i] != fresh[i]) diff++; sum += old[i]; }
        Console.WriteLine($"compare on {topRec.Key}: {diff} of {old.Length} counters differ (total count {sum})");
        uint[] un = null, uo = null;
        for (int i = 0; i < 3; i++) T("ScoreUnder (new)", () => un = gpu.ScoreUnder());
        T("ScoreUnder (old)", () => uo = gpu.ScoreUnderOld());
        Console.WriteLine($"undershirt compare: {un.Where((v, i) => v != uo[i]).Count()} of {un.Length} differ (total {uo.Sum(x => (long)x)})");
        for (int i = 0; i < 3; i++) T("ScoreChest", () => gpu.ScoreChest());
        for (int i = 0; i < 2; i++) T("Score", () => gpu.Score());
        break;
    }
    case "genarm":
    {
        // genarm <m|f> <poses.json> <page_data.json> <viewerDir> <out.jsonl>
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var body = arms[Array.IndexOf(ids, 15)];
        var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        GenArm.Limbs = GenArm.LimbBones(sk);
        Console.WriteLine("limb bones kept fixed: " + string.Join(", ", GenArm.Limbs.Select(i => sk.S.Bones.Items[i].Name)));
        using var gpu = Measure.MakeGpu(poses.Count);
        gpu.SetPoses(poses);
        gpu.InitLayers(arms.Length + 1);   // all Rockstar arms + the generated one in the last slot
        gpu.RenderToSlice(body, Gpu.SB); gpu.RenderToSlice(ctxMesh, Gpu.SCtx);
        for (int k = 0; k < arms.Length; k++) gpu.RenderToSlice(arms[k], Gpu.SArm0 + k);
        var tops = Catalog.Tops(g);
        var want = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3])).RootElement.EnumerateArray()
            .Where(e => e.GetProperty("gender").GetString() == g.ToString() && e.GetProperty("mode").GetInt32() == 0)
            .Select(e => e.GetProperty("topKey").GetString()).Distinct().ToList();
        using var w = new StreamWriter(args[5], false);
        int K = arms.Length + 1, V = gpu.Views.Length, P = poses.Count;
        foreach (var key in want)
        {
            var t = tops.First(x => x.Key == key);
            var top = SkinMesh.Load(t.File);
            gpu.RenderToSlice(top, Gpu.STop); gpu.RenderToSlice(null, Gpu.SUForced);
            gpu.RenderToSlice(null, Gpu.SUTee); gpu.RenderToSlice(null, Gpu.SUSleeve);
            // score all Rockstar arms first, then build a fitted arm from the best two of them and from the full body
            var c0 = gpu.Score(dent: 0.015f);
            int[] Per0(int k, int metric) => Enumerable.Range(0, P).Select(p => Enumerable.Range(0, V).Sum(v => (int)c0[((0 * (K + 1) + k) * (V * P) + p * V + v) * 3 + metric])).ToArray();
            int Bad0(int k) => Per0(k, 0).Zip(Per0(k, 1), (h, q) => h > 300 || q > 60 ? 1 : 0).Sum();
            var bases = Enumerable.Range(0, arms.Length).OrderBy(Bad0).ThenBy(k => Per0(k, 0).Sum()).Take(2).ToList();
            if (!bases.Contains(arms.Length - 1) && ids[arms.Length - 1] == 15) bases.Add(arms.Length - 1);
            // holes = gap px + 3 x poke px over all poses: the tie-break when bad-pose counts are equal (often 20/20 on
            // badly fitting packs, where the amount of clipping is what differs)
            (int bad, int holes) ScoreMesh(SkinMesh m)
            {
                gpu.RenderToSlice(m, Gpu.SArm0 + arms.Length);
                var cc = gpu.Score(dent: 0.015f);
                int[] PerC(int metric) => Enumerable.Range(0, P).Select(p => Enumerable.Range(0, V).Sum(v => (int)cc[((0 * (K + 1) + arms.Length) * (V * P) + p * V + v) * 3 + metric])).ToArray();
                var h = PerC(0); var q = PerC(1);
                return (h.Zip(q, (a, b) => a > 300 || b > 60 ? 1 : 0).Sum(), h.Sum() + 3 * q.Sum());
            }
            var baseList = bases.Select(bk => (name: $"{ids[bk]}", mesh: arms[bk])).ToList();
            // custom tops: the pack's own torsos, and hybrids (pack torso + Rockstar skin only where the pack torso has none,
            // e.g. a crop hoodie's torso without a belly) are tried as starting points too
            if (t.Custom && Environment.GetEnvironmentVariable("ARMFIT_PACKBASES") == "1")
            {
                var packs = Directory.EnumerateFiles(Path.Combine(Catalog.Bundle, "custom_ydd"), $"{Paths.Ped(g)}_{t.Coll}^uppr_*.ydd", SearchOption.AllDirectories)
                    .Select(f => (name: "pack " + Path.GetFileName(f).Split('^')[1].Replace("_r.ydd", "").Replace("_u.ydd", ""), mesh: SkinMesh.Load(f))).Where(x => !x.mesh.IsEmpty)
                    .Select(x => (x.name, x.mesh, sc: ScoreMesh(x.mesh))).OrderBy(x => x.sc.bad).ThenBy(x => x.sc.holes).Take(2).ToList();
                // pack torsos can model gloves or bracelets into the hands: always strip the
                // pack's hands and wrists and fill them with the plain Rockstar hands
                // hand and fingers only: the Rockstar forearm (roll bone) is thicker than many pack forearms and poked through
                // tight female sleeves
                var handBones = new HashSet<int>(sk.S.Bones.Items.Where(b => (b.Name ?? "").Contains("Hand") || (b.Name ?? "").Contains("Finger")).Select(b => (int)b.Index));
                // only the hands come from Rockstar: a fill from the whole Rockstar torso would put back the torso skin these
                // pack torsos leave out on purpose under long sleeves, and that skin pokes through everywhere
                var rockHands = MeshOps.Subset(body, i => Enumerable.Range(0, 3).All(k => handBones.Contains(MeshOps.Dom(body, body.Tri[i * 3 + k]))), "rockhands");
                // belly fill: crop-top pack torsos leave the waist empty. Only Rockstar skin on
                // the pelvis / lower spine that is farther than 1.5 cm from the pack torso is added - not chest, back or arms
                var bellyBones = new HashSet<int>(sk.S.Bones.Items.Where(b => b.Name is "SKEL_Pelvis" or "SKEL_Spine_Root" or "SKEL_Spine0" or "SKEL_Spine1").Select(b => (int)b.Index));
                var rockBelly = MeshOps.Subset(body, i => Enumerable.Range(0, 3).All(k => bellyBones.Contains(MeshOps.Dom(body, body.Tri[i * 3 + k]))), "rockbelly");
                foreach (var pk in packs)
                {
                    // swap only when the pack's hands carry extras (watch, bracelet, gloves): clearly more hand triangles than Rockstar's
                    // jewelry or gloves anywhere on hand or forearm (more triangles there than Rockstar's): the pack torso is not
                    // used at all - a hand swap leaves bracelets on the forearm and a thinner forearm exposes the top's hidden
                    // inner pieces. Pack torsos without extras are used as they ship.
                    var lowerArm = new HashSet<int>(sk.S.Bones.Items.Where(b => (b.Name ?? "").Contains("Hand") || (b.Name ?? "").Contains("Finger") || (b.Name ?? "").Contains("ForeArm")).Select(b => (int)b.Index));
                    int LowerTris(SkinMesh m) => Enumerable.Range(0, m.TriCount).Count(i => Enumerable.Range(0, 3).All(k => lowerArm.Contains(MeshOps.Dom(m, m.Tri[i * 3 + k]))));
                    if (LowerTris(pk.mesh) > 1.25 * LowerTris(body)) { Console.Write($"[{pk.name} skipped: jewelry] "); continue; }
                    var withHands = pk.mesh;
                    baseList.Add((pk.name + " + belly", MeshOps.Fill(withHands, rockBelly, 0.015f, "packbelly")));
                    baseList.Add((pk.name, pk.mesh));   // as it ships (no jewelry)
                }
            }
            GenArm.Result res = null; int resBad = int.MaxValue, resHoles = int.MaxValue; string resBase = "";
            foreach (var (bname, bmesh) in baseList)
            {
                var cand = GenArm.Make(gpu, bmesh, top, ctxMesh);
                var (bad, holes) = ScoreMesh(cand.Mesh);
                // Rockstar-based candidates come first; a later one must be clearly better to win (ties keep Rockstar's shape)
                if (res == null || bad < resBad || (bad == resBad && holes < 0.8 * resHoles)) { res = cand; resBad = bad; resHoles = holes; resBase = bname; }
            }
            Console.Write($"[base arm {resBase}] ");
            WebExport.Mesh(res.Mesh, Path.Combine(args[4], "mesh", $"{Environment.GetEnvironmentVariable("ARMFIT_GENPREFIX") ?? "gen"}_{key.Replace(":", "_")}.bin"));
            var topBin = Path.Combine(args[4], "mesh", $"top_{key.Replace(":", "_")}.bin");
            if (!File.Exists(topBin)) WebExport.Mesh(top, topBin);
            var dbgKey = Environment.GetEnvironmentVariable("ARMFIT_GENDEBUG");
            if (dbgKey == key && DataFolder.DebugDir != null)
            {
                using var dg = new Gpu(Preview.StdViews().Take(8).ToArray(), 4, 0.004f, -0.75f, -0.5f, 1.5f, 1.7f, 8);
                dg.SetPoses(new List<Pose> { poses[0], poses[2], poses[8], poses[19] });
                var bodyD = dg.Render(body); var ctxD = dg.Render(ctxMesh); var topD = dg.Render(top);
                var rows = new List<byte[]> { DebugView.Overlay(dg, bodyD, ctxD, topD, dg.Render(res.Mesh)), DebugView.Overlay(dg, bodyD, ctxD, topD, dg.Render(arms[0])) };
                Png.Write(Path.Combine(DataFolder.DebugDir, "gen_debug.png"), dg.AtlasW, dg.AtlasH * 2, rows.SelectMany(r => r).ToArray());
                Console.WriteLine("debug image written (row 1-4: generated arm, rows 5-8: Rockstar arm 0)");
            }
            gpu.RenderToSlice(top, Gpu.STop); gpu.RenderToSlice(null, Gpu.SUForced);
            gpu.RenderToSlice(null, Gpu.SUTee); gpu.RenderToSlice(null, Gpu.SUSleeve);
            gpu.RenderToSlice(res.Mesh, Gpu.SArm0 + arms.Length);
            var c = gpu.Score(dent: 0.015f);   // same rule for the generated and the Rockstar arms: recessed visible skin is not a hole
            int[] Per(int k, int metric) => Enumerable.Range(0, P).Select(p => Enumerable.Range(0, V).Sum(v => (int)c[((0 * (K + 1) + k) * (V * P) + p * V + v) * 3 + metric])).ToArray();
            var genH = Per(arms.Length, 0); var genP = Per(arms.Length, 1);
            // best Rockstar arm for comparison: fewest poses with holes > 300 or poke > 60, then fewest holes
            int bestK = Enumerable.Range(0, arms.Length).OrderBy(k => Per(k, 0).Zip(Per(k, 1), (h, q) => h > 300 || q > 60 ? 1 : 0).Sum()).ThenBy(k => Per(k, 0).Sum()).First();
            int Bad(int[] h, int[] q) => h.Zip(q, (a, b) => a > 300 || b > 60 ? 1 : 0).Sum();
            var line = System.Text.Json.JsonSerializer.Serialize(new
            {
                key, kept = res.Kept, total = res.Total, droppedHidden = res.DroppedHidden, moved = res.MovedVerts, maxPush = res.MaxPush, pokeRounds = res.PokeLeftPerRound,
                genBadPoses = Bad(genH, genP), genHoles = genH, genPoke = genP,
                bestArm = ids[bestK], bestBadPoses = Bad(Per(bestK, 0), Per(bestK, 1)), bestHoles = Per(bestK, 0), bestPoke = Per(bestK, 1)
            });
            w.WriteLine(line); w.Flush();
            Console.WriteLine($"{key}: kept {res.Kept}/{res.Total} tris, moved {res.MovedVerts} verts (max {res.MaxPush * 100:F1} cm), poke px by round [{string.Join(",", res.PokeLeftPerRound)}]; generated arm bad in {Bad(genH, genP)}/{P} poses, best Rockstar arm {ids[bestK]} bad in {Bad(Per(bestK, 0), Per(bestK, 1))}/{P}");
            Throttle.Pace();
        }
        break;
    }
    case "fixtops":
    {
        // fixtops <m|f> <poses.json> <gen.jsonl> <viewerDir> <out.jsonl> [minBadPoses=3]
        // For every top in gen.jsonl that is still bad with its chosen arm: push its cloth out where skin pokes through.
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var body = arms[Array.IndexOf(ids, 15)];
        var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        int minBad = args.Length > 6 ? int.Parse(args[6]) : 3;
        using var gpu = Measure.MakeGpu(poses.Count);
        gpu.SetPoses(poses);
        gpu.InitLayers(1);
        gpu.RenderToSlice(body, Gpu.SB); gpu.RenderToSlice(ctxMesh, Gpu.SCtx);
        gpu.RenderToSlice(null, Gpu.SUForced); gpu.RenderToSlice(null, Gpu.SUTee); gpu.RenderToSlice(null, Gpu.SUSleeve);
        var tops = Catalog.Tops(g);
        int V = gpu.Views.Length, P = poses.Count;
        using var w = new StreamWriter(args[5], false);
        foreach (var line in File.ReadAllLines(args[3]))
        {
            using var doc = System.Text.Json.JsonDocument.Parse(line); var e = doc.RootElement;
            string key = e.GetProperty("key").GetString();
            var t = tops.First(x => x.Key == key);
            if (!t.Custom) continue;   // never touch Rockstar files
            int genBad = e.GetProperty("genBadPoses").GetInt32(), bestBad = e.GetProperty("bestBadPoses").GetInt32();
            if (Math.Min(genBad, bestBad) < minBad) continue;
            // the arm this top would get: the fitted one unless it is worse than the best Rockstar arm
            string name = key.Replace(":", "_");
            var arm = genBad <= bestBad ? WebExport.LoadMesh(Path.Combine(args[4], "mesh", $"gen_{name}.bin")) : arms[Array.IndexOf(ids, e.GetProperty("bestArm").GetInt32())];
            var top = SkinMesh.Load(t.File);
            var fix = FixTop.Make(gpu, top, arm, ctxMesh);
            (int bad, int holes, int poke) Eval(SkinMesh tp)
            {
                gpu.RenderToSlice(tp, Gpu.STop); gpu.RenderToSlice(arm, Gpu.SArm0);
                var c = gpu.Score(dent: 0.015f);
                int[] Per(int metric) => Enumerable.Range(0, P).Select(p => Enumerable.Range(0, V).Sum(v => (int)c[((0 * 2 + 0) * (V * P) + p * V + v) * 3 + metric])).ToArray();
                var h = Per(0); var q = Per(1);
                return (h.Zip(q, (a, b) => a > 300 || b > 60 ? 1 : 0).Sum(), h.Sum(), q.Sum());
            }
            var before = Eval(top); var after = Eval(fix.Mesh);
            WebExport.Mesh(fix.Mesh, Path.Combine(args[4], "mesh", $"topfix_{name}.bin"));
            WebExport.Mesh(arm, Path.Combine(args[4], "mesh", $"armfinal_{name}.bin"));
            w.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { key, moved = fix.MovedVerts, maxPush = fix.MaxPush, pokeRounds = fix.PokePerRound,
                beforeBad = before.bad, beforeHoles = before.holes, beforePoke = before.poke, afterBad = after.bad, afterHoles = after.holes, afterPoke = after.poke,
                fittedArm = genBad <= bestBad }));
            w.Flush();
            Console.WriteLine($"{key}: moved {fix.MovedVerts} cloth verts (max {fix.MaxPush * 100:F1} cm); bad poses {before.bad} -> {after.bad}, poke {before.poke} -> {after.poke}, holes {before.holes} -> {after.holes}");
            Throttle.Pace();
        }
        break;
    }
    case "packarms":
    {
        // packarms <m|f> <poses.json> <topKey>... : scores a top against Rockstar's arms AND its own pack's arms (batches of 14)
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var body = arms[Array.IndexOf(ids, 15)];
        var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        using var gpu = Measure.MakeGpu(poses.Count);
        gpu.SetPoses(poses); gpu.InitLayers(14);
        gpu.RenderToSlice(body, Gpu.SB); gpu.RenderToSlice(ctxMesh, Gpu.SCtx);
        gpu.RenderToSlice(null, Gpu.SUForced); gpu.RenderToSlice(null, Gpu.SUTee); gpu.RenderToSlice(null, Gpu.SUSleeve);
        var tops = Catalog.Tops(g); int V = gpu.Views.Length, P = poses.Count;
        foreach (var key in args.Skip(3))
        {
            var t = tops.First(x => x.Key == key);
            var cand = ids.Select((n, i) => ($"Rockstar arm {n}", arms[i])).ToList();
            foreach (var f in Directory.EnumerateFiles(Path.Combine(Catalog.Bundle, "custom_ydd"), $"{Paths.Ped(g)}_{t.Coll}^uppr_*.ydd", SearchOption.AllDirectories).OrderBy(x => x))
            {
                var m = SkinMesh.Load(f); if (!m.IsEmpty) cand.Add(($"pack arm {Path.GetFileName(f).Split('^')[1]}", m));
            }
            gpu.RenderToSlice(SkinMesh.Load(t.File), Gpu.STop);
            var results = new List<(string name, int bad, int holes, int poke)>();
            for (int s = 0; s < cand.Count; s += 14)
            {
                var batch = cand.Skip(s).Take(14).ToList();
                for (int k = 0; k < 14; k++) gpu.RenderToSlice(k < batch.Count ? batch[k].Item2 : null, Gpu.SArm0 + k);
                var c = gpu.Score(dent: 0.015f);
                for (int k = 0; k < batch.Count; k++)
                {
                    int[] Per(int metric) => Enumerable.Range(0, P).Select(p => Enumerable.Range(0, V).Sum(v => (int)c[((0 * 15 + k) * (V * P) + p * V + v) * 3 + metric])).ToArray();
                    var h = Per(0); var q = Per(1);
                    results.Add((batch[k].Item1, h.Zip(q, (a, b) => a > 300 || b > 60 ? 1 : 0).Sum(), h.Sum(), q.Sum()));
                }
            }
            Console.WriteLine($"== {key} ({cand.Count} arms tried)");
            foreach (var r in results.OrderBy(r => r.bad).ThenBy(r => r.holes + 5 * r.poke).Take(6))
                Console.WriteLine($"   {r.name,-32} bad in {r.bad,2}/20 poses   holes {r.holes,7}  poke {r.poke,7}");
        }
        break;
    }
    case "wrap":
    {
        // wrap <m|f> <poses.json> <viewerDir> <out.jsonl> <topKey>...  : radial shrink-wrap of the full body under each top
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var body = arms[Array.IndexOf(ids, 15)];
        var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        var fixedBones = GenArm.LimbBones(sk);
        using var gpu = Measure.MakeGpu(poses.Count);
        gpu.SetPoses(poses); gpu.InitLayers(arms.Length + 1);
        gpu.RenderToSlice(body, Gpu.SB); gpu.RenderToSlice(ctxMesh, Gpu.SCtx);
        gpu.RenderToSlice(null, Gpu.SUForced); gpu.RenderToSlice(null, Gpu.SUTee); gpu.RenderToSlice(null, Gpu.SUSleeve);
        for (int k = 0; k < arms.Length; k++) gpu.RenderToSlice(arms[k], Gpu.SArm0 + k);
        var tops = Catalog.Tops(g); int V = gpu.Views.Length, P = poses.Count, K = arms.Length + 1;
        using var w = new StreamWriter(args[4], false);
        foreach (var key in args.Skip(5))
        {
            var t = tops.First(x => x.Key == key);
            var top = SkinMesh.Load(t.File);
            var sw2 = System.Diagnostics.Stopwatch.StartNew();
            var res = ShrinkWrap.Make(sk, poses, body, top, fixedBones);
            res.Mesh = ShrinkWrap.DropHidden(gpu, res.Mesh, top, ctxMesh, out int droppedTris);
            Console.Write($"[dropped {droppedTris} always-hidden triangles] ");
            gpu.RenderToSlice(top, Gpu.STop); gpu.RenderToSlice(res.Mesh, Gpu.SArm0 + arms.Length);
            var c = gpu.Score(dent: 0.015f);
            int[] Per(int k, int metric) => Enumerable.Range(0, P).Select(p => Enumerable.Range(0, V).Sum(v => (int)c[((0 * (K + 1) + k) * (V * P) + p * V + v) * 3 + metric])).ToArray();
            int Bad(int k) => Per(k, 0).Zip(Per(k, 1), (h, q) => h > 300 || q > 60 ? 1 : 0).Sum();
            int best = Enumerable.Range(0, arms.Length).OrderBy(Bad).ThenBy(k => Per(k, 0).Sum() + 5 * Per(k, 1).Sum()).First();
            string name = key.Replace(":", "_");
            WebExport.Mesh(res.Mesh, Path.Combine(args[3], "mesh", $"wrap_{name}.bin"));
            w.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { key, moved = res.Moved, maxMove = res.MaxMove, wrapBad = Bad(arms.Length), wrapHoles = Per(arms.Length, 0).Sum(), wrapPoke = Per(arms.Length, 1).Sum(),
                bestArm = ids[best], bestBad = Bad(best), bestHoles = Per(best, 0).Sum(), bestPoke = Per(best, 1).Sum() }));
            w.Flush();
            if (Environment.GetEnvironmentVariable("ARMFIT_WRAPIMG") == key && DataFolder.DebugDir != null)
            {
                using var dg = new Gpu(new[] { View.Around(0, 0, "front"), View.Around(35, 10, "fl"), View.Around(90, 0, "left"), View.Around(180, 0, "back"), View.Around(215, 10, "br") }, 3, 0.003f, -0.6f, -0.3f, 1.2f, 1.35f, 5);
                dg.SetPoses(new List<Pose> { poses[0], poses.First(p => p.Name == "handsup"), poses.First(p => p.Name == "drive") });
                var topD = dg.Render(top); var ctxD = dg.Render(ctxMesh);
                var cols = new[] { new byte[] { 224, 172, 138 }, new byte[] { 74, 112, 196 }, new byte[] { 190, 190, 190 } };
                var rowsImg = new List<byte[]> {
                    Preview.CompositeRgb(dg, new List<float[]> { dg.Render(res.Mesh), topD, ctxD }, cols),
                    Preview.CompositeRgb(dg, new List<float[]> { dg.Render(body), topD, ctxD }, cols),
                    Preview.CompositeRgb(dg, new List<float[]> { dg.Render(arms[best]), topD, ctxD }, cols) };
                Png.Write(Path.Combine(DataFolder.DebugDir, "wrap_debug.png"), dg.AtlasW, dg.AtlasH * 3, rowsImg.SelectMany(r => r).ToArray());
            }
            Console.WriteLine($"{key}: moved {res.Moved} skin verts (max {res.MaxMove * 100:F1} cm) in {sw2.Elapsed.TotalSeconds:F0}s; wrapped body bad {Bad(arms.Length)}/20 (holes {Per(arms.Length, 0).Sum()}, poke {Per(arms.Length, 1).Sum()}) vs best Rockstar arm {ids[best]} bad {Bad(best)}/20 (holes {Per(best, 0).Sum()}, poke {Per(best, 1).Sum()})");
            Throttle.Pace();
        }
        break;
    }
    case "partbin":
    {
        // partbin <m|f> <part file, e.g. head_000_r.ydd> <out.bin> : a base body part as a viewer mesh (bind pose)
        WebExport.Mesh(SkinMesh.Load(Paths.Part(args[1][0], args[2])), args[3]);
        Console.WriteLine($"{args[3]} written");
        break;
    }
    case "binexport":
    {
        // binexport <m|f> <comp> <outDir> <coll:local>... : writes viewer meshes <g>_<comp>_<coll>_<local>.bin
        char g = args[1][0];
        foreach (var a in args.Skip(4))
        {
            var i = a.LastIndexOf(':'); var coll = a[..i]; if (coll == "base") coll = "";
            var f = Catalog.Resolve(g, coll, args[2], int.Parse(a[(i + 1)..]));
            if (f == null) { Console.WriteLine($"{a}: not found"); continue; }
            WebExport.Mesh(SkinMesh.Load(f), Path.Combine(args[3], $"{g}_{args[2]}_{a.Replace(':', '_')}.bin"));
        }
        break;
    }
    case "teesearch":
    {
        // teesearch <m|f> <poses.json> <keys.json> <out.jsonl> : every undershirt (Rockstar + the top's own pack) x every arm,
        // scored together under the top. Per top: the best undershirt+arm pairs (undershirt poke through the top, arm bad poses).
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        using var gpu = Measure.MakeGpu(poses.Count);
        gpu.SetPoses(poses); gpu.InitLayers(arms.Length);
        gpu.RenderToSlice(arms[Array.IndexOf(ids, 15)], Gpu.SB);
        var ctxM = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        gpu.RenderToSlice(ctxM, Gpu.SCtx); var ctxD = gpu.Render(ctxM);
        gpu.RenderToSlice(null, Gpu.SUForced); gpu.RenderToSlice(null, Gpu.SUSleeve); gpu.RenderToSlice(null, Gpu.SChest);
        for (int k = 0; k < arms.Length; k++) gpu.RenderToSlice(arms[k], Gpu.SArm0 + k);
        using var underDoc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Catalog.Bundle, "scan", $"under_{g}.json")));
        var unders = underDoc.RootElement.EnumerateArray().Select(x => (coll: x.GetProperty("coll").GetString(), local: x.GetProperty("localIndex").GetInt32())).Distinct().ToList();
        var cache = new Dictionary<(string, int), SkinMesh>();
        SkinMesh U((string coll, int local) u)
        {
            if (cache.TryGetValue(u, out var m)) return m;
            var f = Catalog.Resolve(g, u.coll, "accs", u.local); m = f == null ? null : SkinMesh.Load(f);
            if (m != null && (m.IsEmpty || m.TriCount < 50)) m = null;
            return cache[u] = m;
        }
        var tops = Catalog.Tops(g);
        var want = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3])).RootElement.EnumerateArray()
            .Where(e => e.GetProperty("gender").GetString() == g.ToString()).Select(e => e.GetProperty("topKey").GetString()).Distinct().ToList();
        int V = gpu.Views.Length, P = poses.Count, K = arms.Length;
        using var w = new StreamWriter(args[4], false);
        foreach (var key in want)
        {
            var t = tops.FirstOrDefault(x => x.Key == key); if (t?.File == null) continue;
            var top = SkinMesh.Load(t.File); if (top.IsEmpty) continue;
            gpu.RenderToSlice(top, Gpu.STop);
            var topD = gpu.Render(top);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            // the top's own pack first (custom packs ship matching undershirts), then everything else
            var order = unders.OrderBy(u => u.coll == t.Coll ? 0 : 1).ToList();
            var res = new List<(string u, int underBad, long underPx, int arm, int armBad, long holes)>();
            var rockPairs = new List<(string u, int underBad, long underPx, int armBad, long holes)>();
            foreach (var u in order)
            {
                var um = U(u); if (um == null) continue;
                gpu.RenderToSlice(um, Gpu.SUTee);
                // undershirt in front of the top at ANY distance (ScoreUnder only sees the first 2 cm, so a coat worn
                // "under" a top won: mp_m_sum2:0). Counted per tile, front-most against the head and legs too.
                var uD = gpu.Render(um); var up = new uint[V * P];
                for (int y = 0; y < gpu.AtlasH; y++)
                {
                    int ty = y / gpu.TileH;
                    for (int x = 0; x < gpu.AtlasW; x++)
                    {
                        int i = y * gpu.AtlasW + x; float tt = topD[i], uu = uD[i];
                        if (float.IsInfinity(tt) || !(uu < tt - 0.002f) || !(uu < ctxD[i])) continue;
                        int tile = ty * gpu.Cols + x / gpu.TileW; if (tile < up.Length) up[tile]++;
                    }
                }
                // a pose is bad for the undershirt only if it shows through the top clearly (default 600 px over all views):
                // 60 px threw out the shirts Rockstar designed for the jacket (business2: arm 1 + its own accs)
                int upx = int.TryParse(Environment.GetEnvironmentVariable("ARMFIT_UNDERPX"), out var ux) ? ux : 600;
                int underBad = Enumerable.Range(0, P).Count(p => Enumerable.Range(0, V).Sum(v => (long)up[p * V + v]) > upx);
                long underPx = up.Sum(x => (long)x);
                if (underBad > 4 && u.coll != t.Coll) continue;   // pokes through the top in too many poses (own-pack shirts always kept)
                var c = gpu.Score(dent: 0.015f);
                int Per(int k, int p, int metric) => Enumerable.Range(0, V).Sum(v => (int)c[((2 * (K + 1) + k) * (V * P) + p * V + v) * 3 + metric]);
                var best = Enumerable.Range(0, K).Select(k => (k, bad: Enumerable.Range(0, P).Count(p => Per(k, p, 0) > 300 || Per(k, p, 1) > 60), holes: Enumerable.Range(0, P).Sum(p => (long)Per(k, p, 0))))
                    .OrderBy(x => x.bad).ThenBy(x => x.holes).First();
                res.Add(($"{(u.coll == "" ? "base" : u.coll)}:{u.local}", underBad, underPx, ids[best.k], best.bad, best.holes));
                if (t.RockArm is int ra && Array.IndexOf(ids, ra) is var rk && rk >= 0)
                    rockPairs.Add(($"{(u.coll == "" ? "base" : u.coll)}:{u.local}", underBad, underPx,
                        Enumerable.Range(0, P).Count(p => Per(rk, p, 0) > 300 || Per(rk, p, 1) > 60), Enumerable.Range(0, P).Sum(p => (long)Per(rk, p, 0))));
            }
            // Rockstar's own arm for this top (scan table) with every tried undershirt: the designed pairing, reported separately
            var rockRes = new List<(string u, int underBad, long underPx, int armBad, long holes)>();
            var topRes = res.OrderBy(r => r.underBad + r.armBad).ThenBy(r => r.u.StartsWith(t.Coll == "" ? "base" : t.Coll) ? 0 : 1).ThenBy(r => r.underPx + r.holes).Take(8).ToList();
            w.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { key, rockArm = t.RockArm, tried = res.Count, best = topRes.Select(r => new { r.u, r.underBad, r.underPx, r.arm, r.armBad, r.holes }),
                rock = rockPairs.OrderBy(r => r.underBad + r.armBad).ThenBy(r => r.u.StartsWith(t.Coll == "" ? "base" : t.Coll) ? 0 : 1).ThenBy(r => r.underPx).Take(5).Select(r => new { r.u, r.underBad, r.underPx, r.armBad, r.holes }) }));
            w.Flush();
            var b0 = topRes.FirstOrDefault();
            Console.WriteLine($"{key}: {res.Count} undershirts fit; best {b0.u} (pokes in {b0.underBad}/{P} poses) + arm {b0.arm} (bad {b0.armBad}/{P})  [{sw.ElapsedMilliseconds} ms]");
            Throttle.Pace();
        }
        break;
    }
    case "skintee":
    {
        // skintee <top.ydd> <body arm15.ydd> <shader source shirt.ydd> <out.ydd> [r,g,b]
        // A T-shirt made from the body itself, baked into the top: Rockstar's torso + upper-arm skin (arm 15), lifted off
        // the skin by up to 4 mm but always kept under the top's cloth (half the gap where the cloth is close, and pushed in
        // behind the cloth where the cloth sits inside the skin). Plain fabric colour, embedded in the top's file.
        var topB = Inspect.Res(args[1], out var te2); var topY = new CodeWalker.GameFiles.YddFile(); topY.Load(topB, te2);
        var bodyB = Inspect.Res(args[2], out var be2); var bodyY = new CodeWalker.GameFiles.YddFile(); bodyY.Load(bodyB, be2);
        var shB = Inspect.Res(args[3], out var se2); var shY = new CodeWalker.GameFiles.YddFile(); shY.Load(shB, se2);
        var topM = SkinMesh.Load(args[1]); var body = SkinMesh.Load(args[2]);
        var col = (args.Length > 5 ? args[5] : "226,226,222").Split(',').Select(byte.Parse).ToArray();
        var sk = Skel.Load(Paths.Yft(args.Length > 6 ? args[6][0] : 'm'));
        // T-shirt area: spine, clavicles, upper arms (no pelvis: the trousers sit there; no forearms, no hands)
        bool Tee(int bone) { var n = (sk.S.Bones.Items[bone].Name ?? "").ToLowerInvariant(); return n.Contains("spine") || n.Contains("pelvis") || n.Contains("thigh") || n.Contains("clavicle") || n.Contains("upperarm") || (n.Contains("armroll") && !n.Contains("forearm")); }
        var keepTri = new bool[body.TriCount];
        for (int t = 0; t < body.TriCount; t++) keepTri[t] = Enumerable.Range(0, 3).All(k => Tee(MeshOps.Dom(body, body.Tri[t * 3 + k])));
        // hem: a normal T-shirt ends at the trousers' waistband; if the top ends higher (short top), the shirt ends with it
        var legsM = SkinMesh.Load(Paths.Part(args.Length > 6 ? args[6][0] : 'm', "lowr_000_r.ydd"));
        // waistband = the trousers' top opening; its LOWEST point (the front dips lower than the back)
        float maxLegZ = Enumerable.Range(0, legsM.VertexCount).Max(v => legsM.P[v * 3 + 2]);
        var legEdges = new Dictionary<(int, int), int>();
        for (int t = 0; t < legsM.TriCount; t++) for (int k = 0; k < 3; k++) { int a = legsM.Tri[t * 3 + k], b2 = legsM.Tri[t * 3 + (k + 1) % 3]; var e = a < b2 ? (a, b2) : (b2, a); legEdges[e] = legEdges.GetValueOrDefault(e) + 1; }
        var waistV = legEdges.Where(kv => kv.Value == 1).SelectMany(kv => new[] { kv.Key.Item1, kv.Key.Item2 }).Where(v => legsM.P[v * 3 + 2] > maxLegZ - 0.15f).ToList();
        float waistZ = waistV.Count > 0 ? waistV.Min(v => legsM.P[v * 3 + 2]) : maxLegZ;
        bool TorsoBone(int b2) { var n = (sk.S.Bones.Items[b2].Name ?? "").ToLowerInvariant(); return n.Contains("spine") || n.Contains("pelvis"); }
        float topBottomZ = Enumerable.Range(0, topM.VertexCount).Where(v => TorsoBone(MeshOps.Dom(topM, v))).Select(v => topM.P[v * 3 + 2]).DefaultIfEmpty(waistZ).Min();
        float hemZ = Math.Max(waistZ - 0.035f, topBottomZ + 0.015f);   // 3.5 cm under the waistband edge: no gap at the belt
        int belowHem = 0;
        for (int t = 0; t < body.TriCount; t++)
            if (keepTri[t] && Enumerable.Range(0, 3).Any(k => body.P[body.Tri[t * 3 + k] * 3 + 2] < hemZ)) { keepTri[t] = false; belowHem++; }
        Console.WriteLine($"hem at z {hemZ:F3} (waistband {waistZ:F3}, top bottom {topBottomZ:F3}); {belowHem} triangles below it removed");
        // straight hem: lower boundary vertices of the kept shirt go down to the hem line
        {
            var ecount = new Dictionary<(int, int), int>();
            for (int t = 0; t < body.TriCount; t++) if (keepTri[t]) for (int k = 0; k < 3; k++) { int a = body.Tri[t * 3 + k], b2 = body.Tri[t * 3 + (k + 1) % 3]; var e = a < b2 ? (a, b2) : (b2, a); ecount[e] = ecount.GetValueOrDefault(e) + 1; }
            var hemV = new HashSet<int>(); foreach (var kv in ecount) if (kv.Value == 1) { hemV.Add(kv.Key.Item1); hemV.Add(kv.Key.Item2); }
            foreach (var v in hemV) if (body.P[v * 3 + 2] < hemZ + 0.04f) body.P[v * 3 + 2] = hemZ;
        }
        // lift per vertex
        var nrm = MeshOps.VertexNormals(body);
        var tv = new SharpDX.Vector3[topM.VertexCount]; for (int v = 0; v < tv.Length; v++) tv[v] = new SharpDX.Vector3(topM.P[v * 3], topM.P[v * 3 + 1], topM.P[v * 3 + 2]);
        var grid = ShrinkWrap.NewGrid(tv, topM.Tri);
        var lift = new float[body.VertexCount]; var tight = new bool[body.VertexCount];
        Parallel.For(0, body.VertexCount, v =>
        {
            var p = new SharpDX.Vector3(body.P[v * 3], body.P[v * 3 + 1], body.P[v * 3 + 2]); var n = nrm[v];
            if (n.LengthSquared() < 0.5f) { lift[v] = 0.003f; return; }
            float tOut = ShrinkWrap.GridHit(grid, p, n, 0.10f);
            // tight: cloth closer than 12 mm, or cloth inside the skin - no room for a shirt layer that survives motion
            // shirt sleeves (upper arm) are only needed where the top leaves the arm bare: under a sleeve they only poke
            var dn = (sk.S.Bones.Items[MeshOps.Dom(body, v)].Name ?? "").ToLowerInvariant();
            bool sleeve = dn.Contains("upperarm") || (dn.Contains("armroll") && !dn.Contains("forearm"));
            // covered by cloth within 3 cm (or cloth inside the skin): sit 2 mm under the skin - hidden there anyway, and it can
            // never poke out further than the original skin. Open (no cloth in front): 4 mm off the skin.
            float tIn = ShrinkWrap.GridHit(grid, p + n * 0.03f, -n, 0.06f);
            bool covered = (tOut >= 0 && tOut < 0.03f) || tIn >= 0;
            tight[v] = false;
            lift[v] = Environment.GetEnvironmentVariable("TEE_RAW") == "1" ? 0.003f : (covered ? -0.002f : 0.004f);
        });
        // where the top sits tight it hides that skin anyway and a shirt would poke when moving: leave those triangles out
        // (only where all three corners are tight, so the shirt edge stays under the cloth)
        int droppedTight = 0;
        for (int t = 0; t < body.TriCount; t++)
            if (keepTri[t] && tight[body.Tri[t * 3]] && tight[body.Tri[t * 3 + 1]] && tight[body.Tri[t * 3 + 2]]) { keepTri[t] = false; droppedTight++; }
        // smooth the lift so the surface has no steps
        var adj = new List<int>[body.VertexCount]; for (int v = 0; v < adj.Length; v++) adj[v] = new List<int>();
        for (int t = 0; t < body.TriCount; t++) for (int k = 0; k < 3; k++) { int a = body.Tri[t * 3 + k], b = body.Tri[t * 3 + (k + 1) % 3]; adj[a].Add(b); adj[b].Add(a); }
        for (int it = 0; it < 4; it++)
        {
            var nl = (float[])lift.Clone();
            for (int v = 0; v < lift.Length; v++) if (adj[v].Count > 0) nl[v] = (lift[v] + adj[v].Average(u => lift[u])) * 0.5f;
            lift = nl;
        }
        // fabric texture: 256x256 tileable cotton (fine weave + soft grain + light streaks), full mip chain, A8R8G8B8
        int S0 = 256, mips = 9; var levels = new List<byte[]>();
        var rng = new Random(7); var grain = new float[S0 * S0]; for (int i = 0; i < grain.Length; i++) grain[i] = (float)rng.NextDouble();
        float G(int x, int y) => grain[((y % S0 + S0) % S0) * S0 + ((x % S0 + S0) % S0)];
        var lvl0 = new byte[S0 * S0 * 4];
        for (int y = 0; y < S0; y++)
            for (int x = 0; x < S0; x++)
            {
                float weave = ((x / 2 + y / 2) % 2 == 0 ? 1f : -1f) * 0.035f;                      // tiny twill
                float soft = (G(x, y) + G(x + 1, y) + G(x, y + 1) + G(x - 1, y) + G(x, y - 1)) / 5f - 0.5f;
                float streak = MathF.Sin((x + G(x / 16, 3) * 40) * 0.05f) * 0.02f;                  // faint heathering
                float k = 1f + weave + soft * 0.10f + streak;
                int o = (y * S0 + x) * 4;
                lvl0[o] = (byte)Math.Clamp(col[2] * k, 0, 255); lvl0[o + 1] = (byte)Math.Clamp(col[1] * k, 0, 255); lvl0[o + 2] = (byte)Math.Clamp(col[0] * k, 0, 255); lvl0[o + 3] = 255;
            }
        levels.Add(lvl0);
        for (int m = 1, sz = S0 / 2; m < mips; m++, sz /= 2)
        {
            var prev = levels[m - 1]; int ps = sz * 2; var cur = new byte[sz * sz * 4];
            for (int y = 0; y < sz; y++) for (int x = 0; x < sz; x++) for (int c = 0; c < 4; c++)
                cur[(y * sz + x) * 4 + c] = (byte)((prev[((2 * y) * ps + 2 * x) * 4 + c] + prev[((2 * y) * ps + 2 * x + 1) * 4 + c] + prev[((2 * y + 1) * ps + 2 * x) * 4 + c] + prev[((2 * y + 1) * ps + 2 * x + 1) * 4 + c]) / 4);
            levels.Add(cur);
        }
        var dds = new byte[128 + levels.Sum(l => l.Length)];
        void W32(int o, uint x) => BitConverter.GetBytes(x).CopyTo(dds, o);
        W32(0, 0x20534444); W32(4, 124); W32(8, 0x1 | 0x2 | 0x4 | 0x1000 | 0x8 | 0x20000); W32(12, (uint)S0); W32(16, (uint)S0); W32(20, (uint)(S0 * 4)); W32(28, (uint)mips);
        W32(76, 32); W32(80, 0x41); W32(88, 32); W32(92, 0x00FF0000); W32(96, 0x0000FF00); W32(100, 0x000000FF); W32(104, 0xFF000000); W32(108, 0x1000 | 0x8 | 0x400000);
        { int off = 128; foreach (var l in levels) { l.CopyTo(dds, off); off += l.Length; } }
        var tex = CodeWalker.Utils.DDSIO.GetTexture(dds); tex.Name = "purefx_tee_diff"; tex.NameHash = CodeWalker.GameFiles.JenkHash.GenHash(tex.Name);
        var tdr = topY.Drawables[0]; var bdr = bodyY.Drawables[0]; var sdr = shY.Drawables[0];
        var embedded = tdr.ShaderGroup.TextureDictionary ?? new CodeWalker.GameFiles.TextureDictionary();
        var texList = embedded.Textures?.data_items?.ToList() ?? new List<CodeWalker.GameFiles.Texture>();
        texList.Add(tex); embedded.BuildFromTextureList(texList); tdr.ShaderGroup.TextureDictionary = embedded;
        var shader = sdr.ShaderGroup.Shaders.data_items[sdr.DrawableModels.High[0].ShaderMapping[0]];
        // diffuse = fabric; normal map = flat; specular = low, so the shirt reads as matte cotton
        CodeWalker.GameFiles.Texture Flat(string name, byte b, byte g2, byte r, byte a)
        {
            var d = new byte[128 + 64]; void P(int o, uint x) => BitConverter.GetBytes(x).CopyTo(d, o);
            P(0, 0x20534444); P(4, 124); P(8, 0x100F); P(12, 4); P(16, 4); P(20, 16); P(28, 1); P(76, 32); P(80, 0x41); P(88, 32);
            P(92, 0x00FF0000); P(96, 0x0000FF00); P(100, 0x000000FF); P(104, 0xFF000000); P(108, 0x1000);
            for (int i = 0; i < 16; i++) { d[128 + i * 4] = b; d[129 + i * 4] = g2; d[130 + i * 4] = r; d[131 + i * 4] = a; }
            var t = CodeWalker.Utils.DDSIO.GetTexture(d); t.Name = name; t.NameHash = CodeWalker.GameFiles.JenkHash.GenHash(name); return t;
        }
        var nrmTex = Flat("purefx_tee_n", 255, 128, 128, 255); var specTex = Flat("purefx_tee_s", 20, 20, 20, 255);
        texList = embedded.Textures.data_items.ToList(); texList.Add(nrmTex); texList.Add(specTex); embedded.BuildFromTextureList(texList);
        var pl = shader.ParametersList;
        for (int i = 0; i < pl.Parameters.Length; i++)
        {
            var p = pl.Parameters[i]; if (p.DataType != 0 || !(p.Data is CodeWalker.GameFiles.TextureBase)) continue;
            var pn = pl.Hashes[i].ToString().ToLowerInvariant();
            p.Data = pn.Contains("bump") || pn.Contains("normal") ? nrmTex : pn.Contains("spec") ? specTex : tex;
        }
        var shaders = tdr.ShaderGroup.Shaders.data_items.ToList(); int shIdx = shaders.Count; shaders.Add(shader); tdr.ShaderGroup.Shaders.data_items = shaders.ToArray();
        // TEE_FIT: positions from the GPU-fitted tee (same vertices as the body), not from the lift rule
        var fitTee = Environment.GetEnvironmentVariable("TEE_FIT") is string ff && File.Exists(ff) ? WebExport.LoadMesh(ff) : null;
        if (fitTee != null && fitTee.VertexCount != body.VertexCount) { Console.WriteLine("TEE_FIT vertex count differs"); Environment.Exit(2); }
        // body geometries with lifted positions and only the T-shirt triangles
        var tModel = tdr.DrawableModels.High[0]; var geos = tModel.Geometries.ToList(); var map = tModel.ShaderMapping.ToList(); var bounds = tModel.BoundsData.ToList();
        if (geos.Count == 1) bounds.Insert(0, bounds[0]);
        var keepSet = new HashSet<(int, int, int)>();
        if (fitTee != null) for (int t = 0; t < fitTee.TriCount; t++) keepSet.Add((fitTee.Tri[t * 3], fitTee.Tri[t * 3 + 1], fitTee.Tri[t * 3 + 2]));
        else for (int t = 0; t < body.TriCount; t++) if (keepTri[t]) keepSet.Add((body.Tri[t * 3], body.Tri[t * 3 + 1], body.Tri[t * 3 + 2]));
        int baseV = 0, kept = 0;
        foreach (var geo in bdr.DrawableModels.High[0].Geometries)
        {
            var vd = geo.VertexData; int n = vd.VertexCount;
            var mn = new SharpDX.Vector3(float.MaxValue); var mx = new SharpDX.Vector3(float.MinValue);
            for (int v = 0; v < n; v++)
            {
                int gv = baseV + v; var p = fitTee != null ? new SharpDX.Vector3(fitTee.P[gv * 3], fitTee.P[gv * 3 + 1], fitTee.P[gv * 3 + 2])
                    : new SharpDX.Vector3(body.P[gv * 3], body.P[gv * 3 + 1], body.P[gv * 3 + 2]) + nrm[gv] * lift[gv];
                vd.SetVector3(v, 0, p); mn = SharpDX.Vector3.Min(mn, p); mx = SharpDX.Vector3.Max(mx, p);
            }
            var ib = geo.IndexBuffer.Indices; var outIdx = new List<ushort>();
            for (int k = 0; k + 2 < ib.Length; k += 3) if (keepSet.Contains((baseV + ib[k], baseV + ib[k + 1], baseV + ib[k + 2]))) { outIdx.Add(ib[k]); outIdx.Add(ib[k + 1]); outIdx.Add(ib[k + 2]); kept++; }
            baseV += n;
            if (outIdx.Count == 0) continue;
            geo.IndexBuffer.SetIndices(outIdx.ToArray());
            geos.Add(geo); map.Add((ushort)shIdx);
            bounds.Add(new CodeWalker.GameFiles.AABB_s { Min = new SharpDX.Vector4(mn, 0), Max = new SharpDX.Vector4(mx, 0) });
        }
        tModel.Geometries = geos.ToArray(); tModel.ShaderMapping = map.ToArray(); tModel.BoundsData = bounds.ToArray();
        tModel.GeometriesCount1 = tModel.GeometriesCount2 = tModel.GeometriesCount3 = (ushort)tModel.Geometries.Length;
        tdr.BuildAllModels(); tdr.BuildVertexDecls();
        SafeFile.WriteAllBytes(args[4], topY.Save());
        // also the tee alone as a viewer mesh, to check the shape
        var teeMesh = MeshOps.Subset(new SkinMesh { P = Enumerable.Range(0, body.VertexCount).SelectMany(v => { var p = new SharpDX.Vector3(body.P[v * 3], body.P[v * 3 + 1], body.P[v * 3 + 2]) + nrm[v] * lift[v]; return new[] { p.X, p.Y, p.Z }; }).ToArray(), I = body.I, W = body.W, Tri = body.Tri }, t => keepTri[t], "tee");
        WebExport.Mesh(teeMesh, Path.ChangeExtension(args[4], ".tee.bin"));
        var back = SkinMesh.Load(args[4]);
        Console.WriteLine($"{args[4]}: top + body T-shirt ({kept} triangles, {droppedTight} left out under tight cloth, lift {lift.Min() * 1000:F1}..{lift.Max() * 1000:F1} mm), read back {back.TriCount} triangles");
        break;
    }
    case "topfill":
    {
        // topfill <in.ydd> <out.ydd> [maxPerimeterCm] : closes small holes in a top's model. Per geometry, open edges
        // (welded by position) form loops; loops shorter than the limit are holes, not the neck/waist/sleeve/front openings.
        // Each hole is filled with a fan of triangles over its own vertices (both windings, seen from either side), so it
        // takes the cloth's own texture and skin weights.
        float maxPer = (args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 25f) / 100f;
        var b = Inspect.Res(args[1], out var e); var y = new CodeWalker.GameFiles.YddFile(); y.Load(b, e);
        int filled = 0, tris = 0, openings = 0; var report = new List<string>();
        // the body (arm 15 + head + legs): a loop the body passes through is an opening (cuff, neck, hem), never a hole
        char gg = args.Length > 4 ? args[4][0] : 'm'; var (bids, barms) = Measure.Arms(gg);
        var bodyAll = SkinMesh.Merge("b", barms[Array.IndexOf(bids, 15)], SkinMesh.Load(Paths.Part(gg, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(gg, "lowr_000_r.ydd")));
        bool BodyThrough(List<SharpDX.Vector3> L)
        {
            var c = SharpDX.Vector3.Zero; foreach (var q in L) c += q; c /= L.Count;
            var nrm0 = SharpDX.Vector3.Zero; for (int i = 0; i < L.Count; i++) nrm0 += SharpDX.Vector3.Cross(L[i] - c, L[(i + 1) % L.Count] - c);
            if (nrm0.LengthSquared() < 1e-12f) return false; nrm0.Normalize();
            var ax = SharpDX.Vector3.Normalize(L[0] - c); var ay = SharpDX.Vector3.Cross(nrm0, ax);
            var poly = L.Select(q => (SharpDX.Vector3.Dot(q - c, ax), SharpDX.Vector3.Dot(q - c, ay))).ToArray();
            int inside = 0;
            for (int v = 0; v < bodyAll.VertexCount; v++)
            {
                var q = new SharpDX.Vector3(bodyAll.P[v * 3], bodyAll.P[v * 3 + 1], bodyAll.P[v * 3 + 2]) - c;
                if (Math.Abs(SharpDX.Vector3.Dot(q, nrm0)) > 0.015f) continue;
                float px = SharpDX.Vector3.Dot(q, ax), py = SharpDX.Vector3.Dot(q, ay); bool inn = false;
                for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                    if ((poly[i].Item2 > py) != (poly[j].Item2 > py) && px < (poly[j].Item1 - poly[i].Item1) * (py - poly[i].Item2) / (poly[j].Item2 - poly[i].Item2) + poly[i].Item1) inn = !inn;
                if (inn && ++inside >= 3) return true;
            }
            return false;
        }
        foreach (var dr in y.Drawables)
        foreach (var lod in new[] { dr.DrawableModels?.High, dr.DrawableModels?.Med })
        foreach (var model in lod ?? Array.Empty<CodeWalker.GameFiles.DrawableModel>())
        foreach (var geo in model.Geometries)
        {
            var vd = geo.VertexData; int n = vd.VertexCount; var ib = geo.IndexBuffer.Indices;
            var pos = new SharpDX.Vector3[n]; for (int v = 0; v < n; v++) pos[v] = vd.GetVector3(v, 0);
            var key = new int[n]; var map = new Dictionary<(int, int, int), int>();
            for (int v = 0; v < n; v++) { var k = ((int)MathF.Round(pos[v].X * 2000), (int)MathF.Round(pos[v].Y * 2000), (int)MathF.Round(pos[v].Z * 2000)); if (!map.TryGetValue(k, out var g)) map[k] = g = v; key[v] = g; }
            var ecount = new Dictionary<(int, int), int>(); var edir = new Dictionary<(int, int), (int, int)>();
            for (int t = 0; t + 2 < ib.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = key[ib[t + k]], c = key[ib[t + (k + 1) % 3]]; if (a == c) continue;
                    var ed = a < c ? (a, c) : (c, a); ecount[ed] = ecount.GetValueOrDefault(ed) + 1; edir[ed] = (ib[t + k], ib[t + (k + 1) % 3]);
                }
            var next = new Dictionary<int, List<int>>();
            foreach (var kv in ecount) if (kv.Value == 1) { var (a, c) = kv.Key; if (!next.ContainsKey(a)) next[a] = new(); if (!next.ContainsKey(c)) next[c] = new(); next[a].Add(c); next[c].Add(a); }
            var seen = new HashSet<int>(); var add = new List<ushort>();
            foreach (var start in next.Keys)
            {
                if (seen.Contains(start) || next[start].Count != 2) continue;
                var loop = new List<int> { start }; seen.Add(start); int prev = start, cur = next[start][0]; bool ok = true;
                while (cur != start)
                {
                    if (next[cur].Count != 2 || loop.Count > 400) { ok = false; break; }
                    loop.Add(cur); seen.Add(cur); int nx = next[cur][0] == prev ? next[cur][1] : next[cur][0]; prev = cur; cur = nx;
                }
                if (!ok || loop.Count < 3) continue;
                float per = 0; for (int i = 0; i < loop.Count; i++) per += SharpDX.Vector3.Distance(pos[loop[i]], pos[loop[(i + 1) % loop.Count]]);
                if (per > maxPer) continue;
                if (BodyThrough(loop.Select(q => pos[q]).ToList())) { openings++; continue; }
                for (int i = 1; i + 1 < loop.Count; i++)
                {
                    ushort a = (ushort)loop[0], c = (ushort)loop[i], d = (ushort)loop[i + 1];
                    add.AddRange(new[] { a, c, d, a, d, c }); tris += 2;
                }
                filled++; report.Add($"{per * 100:F1}cm/{loop.Count}v");
            }
            if (add.Count > 0) geo.IndexBuffer.SetIndices(ib.Concat(add).ToArray());
        }
        SafeFile.WriteAllBytes(args[2], y.Save());
        var back = SkinMesh.Load(args[2]);
        Console.WriteLine($"{Path.GetFileName(args[2])}: {openings} openings kept, {filled} holes closed ({tris} triangles): {string.Join(" ", report.Take(12))}; read back {back.TriCount} tris");
        break;
    }
    case "skinshow":
    {
        // skinshow <m|f> <poses.json> <keys.json> <meshDir> <out.jsonl>   (args[5] = out)
        // Per top: with Rockstar's full torso (arm 15), how much chest/belly/back skin is seen through the top per pose and
        // view (pixels where torso skin is the nearest surface and lies inside the top's outline), plus the top's own
        // pixel area. Signal for "this top needs a shirt under it".
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var body = arms[Array.IndexOf(ids, 15)];
        var ctx = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        bool Torso(int b) { var n = (sk.S.Bones.Items[b].Name ?? "").ToLowerInvariant(); return n.Contains("spine") || n.Contains("pelvis") || n.Contains("clavicle"); }
        var torsoTri = new bool[body.TriCount];
        for (int t = 0; t < body.TriCount; t++) torsoTri[t] = Torso(MeshOps.Dom(body, body.Tri[t * 3]));
        using var gp = Measure.MakeGpu(poses.Count); gp.SetPoses(poses);
        var (A, AId) = gp.RenderWithIds(body); var C = gp.Render(ctx);
        int W = gp.AtlasW, TW = gp.TileW, TH = gp.TileH, V = gp.Views.Length;
        var keys = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3])).RootElement.EnumerateArray()
            .Where(e => e.GetProperty("gender").GetString() == g.ToString()).Select(e => e.GetProperty("topKey").GetString()).ToList();
        using var w = new StreamWriter(args[5], false);
        foreach (var key in keys)
        {
            var topFile = Path.Combine(args[4], $"top_{key.Replace(":", "_")}.bin");
            if (!File.Exists(topFile)) { Console.WriteLine($"{key}: no mesh"); continue; }
            var T = gp.Render(WebExport.LoadMesh(topFile));
            var skin = new int[poses.Count * V]; var cloth = new int[poses.Count * V];
            Parallel.For(0, poses.Count * V, tile =>
            {
                var (ox, oy) = gp.TileOrigin(tile / V, tile % V);
                // the top's outline per row: torso skin between the leftmost and rightmost cloth pixel of its row is "inside"
                for (int y = 0; y < TH; y++)
                {
                    int l = -1, r = -1;
                    for (int x = 0; x < TW; x++) if (!float.IsInfinity(T[(oy + y) * W + ox + x])) { if (l < 0) l = x; r = x; }
                    if (l < 0) continue;
                    for (int x = l; x <= r; x++)
                    {
                        int i = (oy + y) * W + ox + x;
                        if (!float.IsInfinity(T[i]) && T[i] <= A[i] && T[i] <= C[i]) { cloth[tile]++; continue; }
                        if (AId[i] > 0 && AId[i] - 1 < torsoTri.Length && torsoTri[AId[i] - 1] && A[i] < T[i] && A[i] < C[i]) skin[tile]++;
                    }
                }
            });
            w.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { key, views = gp.Views.Select(v => v.Name), skin, cloth }));
            w.Flush();
        }
        break;
    }
    case "teeshell":
    {
        // teeshell <body arm15 .ydd|.bin> <panel.bin> <out.bin> [sleeveCm] [liftMm]
        // A full real T-shirt around the body: torso (front, back, sides), shoulders and short sleeves, from the base of the
        // neck down to the panel's hem height. Made from the body's own surface, lifted off the skin (and out over the
        // trousers below the waistband). Triangles that lie under Rockstar's front panel are left out: the panel is the front.
        SkinMesh LoadAny(string f) => f.EndsWith(".bin") ? WebExport.LoadMesh(f) : SkinMesh.Load(f);
        var body = LoadAny(args[1]); var pan = WebExport.LoadMesh(args[2]);
        float sleeve = (args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 13f) / 100f;
        float lift = (args.Length > 5 ? float.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) : 6f) / 1000f;
        var sk = Skel.Load(Paths.Yft('m'));
        var legs = SkinMesh.Load(Paths.Part('m', "lowr_000_r.ydd"));
        string Bn(int v) => (sk.S.Bones.Items[MeshOps.Dom(body, v)].Name ?? "").ToLowerInvariant();
        float hemZ = Enumerable.Range(0, pan.VertexCount).Min(v => pan.P[v * 3 + 2]);
        int N = body.VertexCount; var inTee = new bool[N];
        var clav = Enumerable.Range(0, N).Where(v => Bn(v).Contains("clavicle")).ToArray();
        for (int v = 0; v < N; v++)
        {
            var n = Bn(v); float z = body.P[v * 3 + 2];
            if (n.Contains("neck") || n.Contains("head") || n.Contains("hand") || n.Contains("finger") || n.Contains("forearm")) continue;
            if (z < hemZ) continue;
            if (n.Contains("spine") || n.Contains("pelvis") || n.Contains("clavicle") || n.Contains("thigh")) { inTee[v] = true; continue; }
            if (n.Contains("upperarm") || n.Contains("armroll"))
            {
                float best = float.MaxValue;
                foreach (var c in clav) { float dx = body.P[c * 3] - body.P[v * 3], dy = body.P[c * 3 + 1] - body.P[v * 3 + 1], dz = body.P[c * 3 + 2] - body.P[v * 3 + 2]; best = Math.Min(best, dx * dx + dy * dy + dz * dz); }
                inTee[v] = MathF.Sqrt(best) < sleeve;
            }
        }
        var nrm = MeshOps.VertexNormals(body);
        var lv = new SharpDX.Vector3[legs.VertexCount]; for (int v = 0; v < lv.Length; v++) lv[v] = new SharpDX.Vector3(legs.P[v * 3], legs.P[v * 3 + 1], legs.P[v * 3 + 2]);
        var lgrid = ShrinkWrap.NewGrid(lv, legs.Tri);
        var pv = new SharpDX.Vector3[pan.VertexCount]; for (int v = 0; v < pv.Length; v++) pv[v] = new SharpDX.Vector3(pan.P[v * 3], pan.P[v * 3 + 1], pan.P[v * 3 + 2]);
        var pgrid = ShrinkWrap.NewGrid(pv, pan.Tri);
        // panel edge: open-edge vertices of the panel, with their height over the skin. The shell rises to meet that edge
        // and blends back down to the plain lift away from it, so panel and shell form one surface.
        var pe = new Dictionary<(int, int), int>();
        for (int t = 0; t < pan.TriCount; t++) for (int k = 0; k < 3; k++) { int a = pan.Tri[t * 3 + k], b2 = pan.Tri[t * 3 + (k + 1) % 3]; var e = a < b2 ? (a, b2) : (b2, a); pe[e] = pe.GetValueOrDefault(e) + 1; }
        var edgeV = pe.Where(kv => kv.Value == 1).SelectMany(kv => new[] { kv.Key.Item1, kv.Key.Item2 }).Distinct().ToArray();
        var edgeP = edgeV.Select(v => pv[v]).ToArray();
        var edgeH = new float[edgeV.Length];
        for (int i = 0; i < edgeV.Length; i++)
        {
            float best = float.MaxValue; int bi = 0;
            for (int u = 0; u < N; u++) { float d = SharpDX.Vector3.DistanceSquared(edgeP[i], new SharpDX.Vector3(body.P[u * 3], body.P[u * 3 + 1], body.P[u * 3 + 2])); if (d < best) { best = d; bi = u; } }
            edgeH[i] = Math.Max(lift, SharpDX.Vector3.Dot(edgeP[i] - new SharpDX.Vector3(body.P[bi * 3], body.P[bi * 3 + 1], body.P[bi * 3 + 2]), nrm[bi]));
        }
        var P = (float[])body.P.Clone(); var underPanel = new bool[N];
        Parallel.For(0, N, v =>
        {
            if (!inTee[v]) return;
            var p = new SharpDX.Vector3(body.P[v * 3], body.P[v * 3 + 1], body.P[v * 3 + 2]); var n = nrm[v];
            if (n.LengthSquared() < 0.5f) return;
            // height of the nearest panel edge, blended out over 8 cm (weighted by distance to the 4 nearest edge points)
            float out1 = lift;
            if (edgeV.Length > 0)
            {
                var near = Enumerable.Range(0, edgeV.Length).Select(i => (d: SharpDX.Vector3.Distance(p, edgeP[i]), h: edgeH[i])).OrderBy(x => x.d).Take(4).ToArray();
                float ws = 0, hs = 0; foreach (var (d, h) in near) { float w = 1f / (d + 0.005f); ws += w; hs += w * h; }
                float hEdge = hs / ws, dEdge = near[0].d, blend = Math.Clamp(1f - dEdge / 0.08f, 0f, 1f);
                blend = blend * blend * (3 - 2 * blend);
                out1 = lift + (hEdge - lift) * blend;
            }
            float tl = ShrinkWrap.GridHit(lgrid, p - n * 0.01f, n, 0.08f);          // trousers over this skin: go out over them
            if (tl >= 0) out1 = Math.Max(out1, tl - 0.01f + lift);
            var pp2 = new SharpDX.Vector3(body.P[v * 3], body.P[v * 3 + 1], body.P[v * 3 + 2]);
            var q = p + n * out1;
            P[v * 3] = q.X; P[v * 3 + 1] = q.Y; P[v * 3 + 2] = q.Z;
            underPanel[v] = ShrinkWrap.GridHit(pgrid, p - n * 0.01f, n, 0.06f) >= 0;   // Rockstar's panel covers it in front
        });
        var keep = new List<int>();
        for (int t = 0; t < body.TriCount; t++)
        {
            int a = body.Tri[t * 3], b = body.Tri[t * 3 + 1], c = body.Tri[t * 3 + 2];
            if (!(inTee[a] && inTee[b] && inTee[c])) continue;
            if (underPanel[a] && underPanel[b] && underPanel[c]) continue;
            keep.Add(a); keep.Add(b); keep.Add(c);
        }
        // hip band: the upper body ends at the waist, so below it the shirt is made from the trousers' surface (lowr_000),
        // from the panel's hem height up to the waistband, lifted 8 mm over the trousers; not where the panel already hangs
        var ln = MeshOps.VertexNormals(legs); int NL = legs.VertexCount;
        var LP = (float[])legs.P.Clone(); var lUnder = new bool[NL]; var lIn = new bool[NL];
        for (int v = 0; v < NL; v++)
        {
            float z = legs.P[v * 3 + 2]; if (z < hemZ) continue;
            var lnm = (sk.S.Bones.Items[MeshOps.Dom(legs, v)].Name ?? "").ToLowerInvariant();
            if (!(lnm.Contains("pelvis") || lnm.Contains("spine") || lnm.Contains("thigh"))) continue;
            var p = new SharpDX.Vector3(legs.P[v * 3], legs.P[v * 3 + 1], legs.P[v * 3 + 2]); var n = ln[v]; if (n.LengthSquared() < 0.5f) continue;
            lIn[v] = true;
            var q = p + n * 0.014f; LP[v * 3] = q.X; LP[v * 3 + 1] = q.Y; LP[v * 3 + 2] = q.Z;
            lUnder[v] = ShrinkWrap.GridHit(pgrid, p - n * 0.01f, n, 0.12f) >= 0;
        }
        // wrap the band round the outside of the trousers: per vertex, the radius from the hip axis is the largest trouser
        // radius in its neighbourhood (±2.5 cm height, ±12 deg) + 9 mm, so it clears belt loops and waistband ridges smoothly
        {
            var bandV = Enumerable.Range(0, NL).Where(v => lIn[v]).ToArray();
            float cx = bandV.Average(v => legs.P[v * 3]), cy = bandV.Average(v => legs.P[v * 3 + 1]);
            var all = Enumerable.Range(0, NL).Where(v => legs.P[v * 3 + 2] >= hemZ - 0.04f).Select(v => (z: legs.P[v * 3 + 2], th: MathF.Atan2(legs.P[v * 3 + 1] - cy, legs.P[v * 3] - cx), r: MathF.Sqrt((legs.P[v * 3] - cx) * (legs.P[v * 3] - cx) + (legs.P[v * 3 + 1] - cy) * (legs.P[v * 3 + 1] - cy)))).ToArray();
            foreach (var v in bandV)
            {
                float z = legs.P[v * 3 + 2], th = MathF.Atan2(legs.P[v * 3 + 1] - cy, legs.P[v * 3] - cx), r = 0;
                foreach (var (z2, th2, r2) in all)
                {
                    if (Math.Abs(z2 - z) > 0.025f) continue;
                    float dth = MathF.Abs(MathF.IEEERemainder(th2 - th, 2 * MathF.PI)); if (dth > 0.21f) continue;
                    r = Math.Max(r, r2);
                }
                r += 0.009f;
                LP[v * 3] = cx + r * MathF.Cos(th); LP[v * 3 + 1] = cy + r * MathF.Sin(th); LP[v * 3 + 2] = z;
            }
            // the shirt's body part above the band: never inside that hull either, so body part and band meet without a step
            float topZ = all.Max(x => x.z);
            for (int v = 0; v < N; v++)
            {
                if (!inTee[v] || underPanel[v]) continue;
                float z = P[v * 3 + 2]; if (z > topZ + 0.06f) continue;
                float th = MathF.Atan2(P[v * 3 + 1] - cy, P[v * 3] - cx), rc = MathF.Sqrt((P[v * 3] - cx) * (P[v * 3] - cx) + (P[v * 3 + 1] - cy) * (P[v * 3 + 1] - cy)), r = 0;
                foreach (var (z2, th2, r2) in all)
                {
                    if (Math.Abs(z2 - Math.Min(z, topZ)) > 0.025f) continue;
                    float dth = MathF.Abs(MathF.IEEERemainder(th2 - th, 2 * MathF.PI)); if (dth > 0.21f) continue;
                    r = Math.Max(r, r2);
                }
                if (r == 0) continue;
                float w = Math.Clamp(1f - (z - topZ) / 0.06f, 0f, 1f); float target = r + 0.009f;
                if (target > rc) { float nr = rc + (target - rc) * w; P[v * 3] = cx + nr * MathF.Cos(th); P[v * 3 + 1] = cy + nr * MathF.Sin(th); }
            }
        }
        var lkeep = new List<int>();
        for (int t = 0; t < legs.TriCount; t++)
        {
            int a = legs.Tri[t * 3], b = legs.Tri[t * 3 + 1], c = legs.Tri[t * 3 + 2];
            if (!(lIn[a] && lIn[b] && lIn[c])) continue;
            if (lUnder[a] && lUnder[b] && lUnder[c]) continue;
            lkeep.Add(a + N); lkeep.Add(b + N); lkeep.Add(c + N);
        }
        // one mesh: body vertices first, then trouser vertices (shirtcombine splits them back by count)
        var shell = new SkinMesh { Name = "teeshell", P = P.Concat(LP).ToArray(), I = body.I.Concat(legs.I).ToArray(), W = body.W.Concat(legs.W).ToArray(), Tri = keep.Concat(lkeep).ToArray() };
        WebExport.Mesh(shell, args[3]);
        Console.WriteLine($"  hip band: {lkeep.Count / 3} triangles from the trousers' surface");
        Console.WriteLine($"{Path.GetFileName(args[3])}: {shell.TriCount} shell triangles (hem z {hemZ:F3}, sleeve {sleeve * 100:F0} cm, lift {lift * 1000:F0} mm)");
        break;
    }
    case "shirtcombine":
    {
        // shirtcombine <panel src.ydd> <panel fit.bin> <body arm15.ydd> <shell fit.bin> <out.ydd>
        // The undershirt drawable = Rockstar's panel (fitted, its kept triangles) + the body-made shell as extra geometries
        // drawn with the panel's shader. Shell texture coordinates come from the nearest panel vertex, so it takes the
        // shirt's fabric and colour.
        var py = new CodeWalker.GameFiles.YddFile(); { var b0 = Inspect.Res(args[1], out var e0); py.Load(b0, e0); }
        var by = new CodeWalker.GameFiles.YddFile(); { var b1 = Inspect.Res(args[3], out var e1); by.Load(b1, e1); }
        var pfit = WebExport.LoadMesh(args[2]); var sfit = WebExport.LoadMesh(args[4]);
        var pdr = py.Drawables[0]; var pModel = pdr.DrawableModels.High[0];
        // 1) panel: fitted positions + kept triangles (same as yddexport, high model only)
        var keepP = new HashSet<(int, int, int)>(); for (int t = 0; t < pfit.TriCount; t++) keepP.Add((pfit.Tri[t * 3], pfit.Tri[t * 3 + 1], pfit.Tri[t * 3 + 2]));
        var uvs = new List<(SharpDX.Vector3 p, SharpDX.Vector2 uv)>();
        int baseV = 0;
        foreach (var geo in pModel.Geometries)
        {
            var vd = geo.VertexData; int n = vd.VertexCount;
            for (int v = 0; v < n; v++)
            {
                var p = new SharpDX.Vector3(pfit.P[(baseV + v) * 3], pfit.P[(baseV + v) * 3 + 1], pfit.P[(baseV + v) * 3 + 2]);
                vd.SetVector3(v, 0, p); uvs.Add((p, vd.GetVector2(v, 6)));
            }
            var ib = geo.IndexBuffer.Indices; var outIdx = new List<ushort>();
            for (int k = 0; k + 2 < ib.Length; k += 3) if (keepP.Contains((baseV + ib[k], baseV + ib[k + 1], baseV + ib[k + 2]))) { outIdx.Add(ib[k]); outIdx.Add(ib[k + 1]); outIdx.Add(ib[k + 2]); }
            if (outIdx.Count == 0) outIdx.AddRange(new ushort[] { 0, 0, 0 });
            geo.IndexBuffer.SetIndices(outIdx.ToArray()); baseV += n;
        }
        ushort shader = pModel.ShaderMapping[0];
        // 2) shell: the body's geometries, shell positions and triangles, panel shader, uv from nearest panel vertex
        var keepS = new HashSet<(int, int, int)>(); for (int t = 0; t < sfit.TriCount; t++) keepS.Add((sfit.Tri[t * 3], sfit.Tri[t * 3 + 1], sfit.Tri[t * 3 + 2]));
        var geos = pModel.Geometries.ToList(); var map = pModel.ShaderMapping.ToList(); var bounds = pModel.BoundsData.ToList();
        if (geos.Count == 1) bounds.Insert(0, bounds[0]);
        baseV = 0; int added = 0;
        foreach (var geo in by.Drawables[0].DrawableModels.High[0].Geometries)
        {
            var vd = geo.VertexData; int n = vd.VertexCount;
            var mn = new SharpDX.Vector3(float.MaxValue); var mx = new SharpDX.Vector3(float.MinValue);
            for (int v = 0; v < n; v++)
            {
                int gv = baseV + v; var p = new SharpDX.Vector3(sfit.P[gv * 3], sfit.P[gv * 3 + 1], sfit.P[gv * 3 + 2]);
                vd.SetVector3(v, 0, p); mn = SharpDX.Vector3.Min(mn, p); mx = SharpDX.Vector3.Max(mx, p);
                float best = float.MaxValue; var uv = SharpDX.Vector2.Zero;
                foreach (var (q, u) in uvs) { float d = SharpDX.Vector3.DistanceSquared(p, q); if (d < best) { best = d; uv = u; } }
                vd.SetVector2(v, 6, uv);
            }
            var ib = geo.IndexBuffer.Indices; var outIdx = new List<ushort>();
            for (int k = 0; k + 2 < ib.Length; k += 3) if (keepS.Contains((baseV + ib[k], baseV + ib[k + 1], baseV + ib[k + 2]))) { outIdx.Add(ib[k]); outIdx.Add(ib[k + 1]); outIdx.Add(ib[k + 2]); added++; }
            baseV += n;
            if (outIdx.Count == 0) continue;
            geo.IndexBuffer.SetIndices(outIdx.ToArray());
            geos.Add(geo); map.Add(shader);
            bounds.Add(new CodeWalker.GameFiles.AABB_s { Min = new SharpDX.Vector4(mn, 0), Max = new SharpDX.Vector4(mx, 0) });
        }
        // trouser-made hip band: vertices after the body's
        var ly = new CodeWalker.GameFiles.YddFile(); { var b2 = Inspect.Res(Paths.Part('m', "lowr_000_r.ydd"), out var e2); ly.Load(b2, e2); }
        foreach (var geo in ly.Drawables[0].DrawableModels.High[0].Geometries)
        {
            var vd = geo.VertexData; int n = vd.VertexCount;
            if (baseV + n > sfit.VertexCount) break;
            var mn = new SharpDX.Vector3(float.MaxValue); var mx = new SharpDX.Vector3(float.MinValue);
            for (int v = 0; v < n; v++)
            {
                int gv = baseV + v; var p = new SharpDX.Vector3(sfit.P[gv * 3], sfit.P[gv * 3 + 1], sfit.P[gv * 3 + 2]);
                vd.SetVector3(v, 0, p); mn = SharpDX.Vector3.Min(mn, p); mx = SharpDX.Vector3.Max(mx, p);
                float best = float.MaxValue; var uv = SharpDX.Vector2.Zero;
                foreach (var (q, u) in uvs) { float d = SharpDX.Vector3.DistanceSquared(p, q); if (d < best) { best = d; uv = u; } }
                vd.SetVector2(v, 6, uv);
            }
            var ib = geo.IndexBuffer.Indices; var outIdx = new List<ushort>();
            for (int k = 0; k + 2 < ib.Length; k += 3) if (keepS.Contains((baseV + ib[k], baseV + ib[k + 1], baseV + ib[k + 2]))) { outIdx.Add(ib[k]); outIdx.Add(ib[k + 1]); outIdx.Add(ib[k + 2]); added++; }
            baseV += n;
            if (outIdx.Count == 0) continue;
            geo.IndexBuffer.SetIndices(outIdx.ToArray());
            geos.Add(geo); map.Add(shader);
            bounds.Add(new CodeWalker.GameFiles.AABB_s { Min = new SharpDX.Vector4(mn, 0), Max = new SharpDX.Vector4(mx, 0) });
        }
        pModel.Geometries = geos.ToArray(); pModel.ShaderMapping = map.ToArray(); pModel.BoundsData = bounds.ToArray();
        pModel.GeometriesCount1 = pModel.GeometriesCount2 = pModel.GeometriesCount3 = (ushort)pModel.Geometries.Length;
        pdr.BuildAllModels(); pdr.BuildVertexDecls();
        SafeFile.WriteAllBytes(args[5], py.Save());
        var back = SkinMesh.Load(args[5]);
        Console.WriteLine($"{Path.GetFileName(args[5])}: panel + {added} shell triangles, read back {back.TriCount}");
        break;
    }
    case "legmerge":
    {
        // legmerge <bottom.ydd> <legs.ydd> <legs diffuse.ytd> <out.ydd> <bottom colour.ytd> <out colour.ytd> [...pairs]
        // A bottom made without legs + a bare-legs drawable as one trousers drawable (see Pipe/LegMerge.cs)
        var pairs = new List<(string, string)>(); for (int i = 5; i + 1 < args.Length; i += 2) pairs.Add((args[i], args[i + 1]));
        var r = ArmFit.Pipe.LegMerge.Run(args[1], args[2], args[3], args[4], pairs);
        Console.WriteLine($"{Path.GetFileName(args[4])}: legs {r.LegTriangles} triangles, {pairs.Count} colours; {r.Note}");
        break;
    }
    case "panelclamp":
    {
        // panelclamp <top.ydd> <body arm15.ydd> <panel.bin> <out.bin> [marginMm]
        // Keeps a Rockstar undershirt panel's shape but never lets it reach the top's cloth: per panel vertex, the nearest
        // skin point and normal give its height over the skin; the top's cloth along that normal gives the room. Where the
        // room is smaller than the height (+margin), the vertex is lowered to fit (cloth inside the skin: 2 mm under it).
        // The lowering is spread to neighbours so the panel bends smoothly instead of denting.
        SkinMesh LoadAny(string f) => f.EndsWith(".bin") ? WebExport.LoadMesh(f) : SkinMesh.Load(f);
        var topM = LoadAny(args[1]); var pan = WebExport.LoadMesh(args[3]);
        // body = arm 15 + legs: below the belt the hem's nearest skin is the hips/thighs, not the belly
        var body = SkinMesh.Merge("b", LoadAny(args[2]), SkinMesh.Load(Paths.Part('m', "lowr_000_r.ydd")));
        float margin = (args.Length > 5 ? float.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) : 6f) / 1000f;
        float discR = float.Parse(Environment.GetEnvironmentVariable("PANEL_DISC") ?? "0.02", System.Globalization.CultureInfo.InvariantCulture);
        int discMin = int.Parse(Environment.GetEnvironmentVariable("PANEL_DISC_MIN") ?? "6");
        var bn = MeshOps.VertexNormals(body);
        var tv = new SharpDX.Vector3[topM.VertexCount]; for (int v = 0; v < tv.Length; v++) tv[v] = new SharpDX.Vector3(topM.P[v * 3], topM.P[v * 3 + 1], topM.P[v * 3 + 2]);
        var grid = ShrinkWrap.NewGrid(tv, topM.Tri);
        int N = pan.VertexCount; var drop = new float[N]; var dirs = new SharpDX.Vector3[N];
        var dbg = Environment.GetEnvironmentVariable("PANEL_DBG") != null ? new List<string>() : null;
        var roomA = new float[N]; var puA = new SharpDX.Vector3[N]; var nA = new SharpDX.Vector3[N]; for (int v = 0; v < N; v++) roomA[v] = float.MaxValue;
        // collar: the template's ring around the neck (above the torso's top minus 6 cm, within 6 cm of the neck). It keeps its
        // shape: never lowered here, never dropped in teefit
        bool keepCollar = Environment.GetEnvironmentVariable("PANEL_COLLAR") == "1";
        var torso = LoadAny(args[2]); float ztop = float.MinValue; for (int u = 0; u < torso.VertexCount; u++) ztop = Math.Max(ztop, torso.P[u * 3 + 2]);
        float ncx = 0, ncy = 0; int ncn = 0; for (int u = 0; u < torso.VertexCount; u++) if (torso.P[u * 3 + 2] > ztop - 0.02f) { ncx += torso.P[u * 3]; ncy += torso.P[u * 3 + 1]; ncn++; }
        ncx /= Math.Max(1, ncn); ncy /= Math.Max(1, ncn); float nr = 0;
        for (int u = 0; u < torso.VertexCount; u++) if (torso.P[u * 3 + 2] > ztop - 0.02f) nr += MathF.Sqrt((torso.P[u * 3] - ncx) * (torso.P[u * 3] - ncx) + (torso.P[u * 3 + 1] - ncy) * (torso.P[u * 3 + 1] - ncy));
        nr /= Math.Max(1, ncn);
        float cDrop = float.Parse(Environment.GetEnvironmentVariable("PANEL_COLLAR_DROP") ?? "0.06", System.Globalization.CultureInfo.InvariantCulture);
        var collar = new bool[N];
        for (int v = 0; v < N; v++)
        {
            float x = pan.P[v * 3] - ncx, y = pan.P[v * 3 + 1] - ncy, z = pan.P[v * 3 + 2];
            collar[v] = keepCollar && z > ztop - cDrop && MathF.Sqrt(x * x + y * y) < nr + 0.06f;
        }
        Parallel.For(0, N, v =>
        {
            var p = new SharpDX.Vector3(pan.P[v * 3], pan.P[v * 3 + 1], pan.P[v * 3 + 2]);
            float best = float.MaxValue; int bi = 0;
            for (int u = 0; u < body.VertexCount; u++) { float dx = body.P[u * 3] - p.X, dy = body.P[u * 3 + 1] - p.Y, dz = body.P[u * 3 + 2] - p.Z, d = dx * dx + dy * dy + dz * dz; if (d < best) { best = d; bi = u; } }
            var n = bn[bi]; if (n.LengthSquared() < 0.5f) return;
            if (collar[v]) return;
            var pu = new SharpDX.Vector3(body.P[bi * 3], body.P[bi * 3 + 1], body.P[bi * 3 + 2]);
            float h = SharpDX.Vector3.Dot(p - pu, n);
            // room = nearest cloth over a disc around the vertex, not one ray: template triangles are ~3 cm wide, so a
            // lining edge that passes between two vertices still cuts the triangle (sawtooth along openings)
            var t1 = SharpDX.Vector3.Cross(n, Math.Abs(n.Z) < 0.9f ? SharpDX.Vector3.UnitZ : SharpDX.Vector3.UnitX); t1.Normalize();
            var t2 = SharpDX.Vector3.Cross(n, t1);
            bool signed = Environment.GetEnvironmentVariable("PANEL_SIGNED") == "1"; float tInDbg = -1;
            // signed mode: rays start 3 cm inside the skin (cloth under the skin pushes the shirt deeper, up to 2.5 cm).
            // default: rays start on the skin; cloth inside the skin puts the shirt 2 mm under the skin, never deeper
            var st = signed ? pu - n * 0.03f : pu; float off = signed ? 0.03f : 0f;
            float tOut = ShrinkWrap.GridHit(grid, st, n, 0.15f + off);
            // ring: the nearest cloth among 16 rays around the vertex counts only when at least PANEL_DISC_MIN of them hit
            // (one or two stray hits in an open front pulled the shirt onto the body)
            var ringHits = new List<float>();
            foreach (float rr in new[] { discR * 0.5f, discR })
                for (int a = 0; a < 8 && discR > 0; a++)
                {
                    var o = st + (t1 * MathF.Cos(a * MathF.PI / 4) + t2 * MathF.Sin(a * MathF.PI / 4)) * rr;
                    float ts = ShrinkWrap.GridHit(grid, o, n, 0.15f + off);
                    if (ts >= 0) ringHits.Add(ts);
                }
            if (ringHits.Count >= discMin) { float rmin = ringHits.Min(); if (tOut < 0 || rmin < tOut) tOut = rmin; }
            float room;
            if (signed) room = tOut >= 0 ? Math.Max(tOut - off - margin, -0.025f) : float.MaxValue;
            else
            {
                float tIn = ShrinkWrap.GridHit(grid, pu + n * 0.03f, -n, 0.06f); tInDbg = tIn;
                // cloth under the skin: up to 12 mm deep it is tight cloth and the shirt goes 3 mm under it; deeper it is
                // hidden inner geometry (lining, fill) that the shirt covers, so it is ignored
                float depth = tIn - 0.03f;
                if (tIn >= 0 && depth > -0.0005f && depth <= 0.012f) room = -(Math.Max(depth, 0) + 0.003f);
                else room = tOut >= 0 ? Math.Max(tOut - margin, -0.002f) : float.MaxValue;
            }
            roomA[v] = room; puA[v] = pu; nA[v] = n;
            if (dbg != null && room < h) lock (dbg) dbg.Add(FormattableString.Invariant($"{p.X:F4} {p.Y:F4} {p.Z:F4} {h:F4} {room:F4} {tOut:F4} {n.X:F3} {n.Y:F3} {n.Z:F3} {tInDbg:F4}"));
            if (room < h) { drop[v] = h - room; dirs[v] = n; }
        });
        if (dbg != null) SafeFile.WriteAllLines(Environment.GetEnvironmentVariable("PANEL_DBG"), dbg);
        // spread: neighbours take a share of the drop so there is no step
        var adj = new List<int>[N]; for (int v = 0; v < N; v++) adj[v] = new List<int>();
        for (int t = 0; t < pan.TriCount; t++) for (int k = 0; k < 3; k++) { int a = pan.Tri[t * 3 + k], b = pan.Tri[t * 3 + (k + 1) % 3]; adj[a].Add(b); adj[b].Add(a); }
        var vec = new SharpDX.Vector3[N]; for (int v = 0; v < N; v++) vec[v] = dirs[v] * drop[v];
        for (int it = 0; it < 4; it++)
        {
            var nv = (SharpDX.Vector3[])vec.Clone();
            for (int v = 0; v < N; v++)
            {
                if (adj[v].Count == 0) continue;
                var avg = SharpDX.Vector3.Zero; foreach (var u in adj[v]) avg += vec[u]; avg /= adj[v].Count;
                nv[v] = avg.LengthSquared() * 0.5f > vec[v].LengthSquared() ? avg * 0.5f : vec[v];   // only ever add lowering
            }
            vec = nv;
        }
        int moved = 0; float mx = 0;
        for (int v = 0; v < N; v++) { if (vec[v].LengthSquared() > 1e-8f) { moved++; mx = Math.Max(mx, vec[v].Length()); } pan.P[v * 3] -= vec[v].X; pan.P[v * 3 + 1] -= vec[v].Y; pan.P[v * 3 + 2] -= vec[v].Z; }
        // smooth the lowered region: a vertex set at a fixed height over the skin copies the body's shape (abs, ribs
        // showing through the opening). Average with neighbours, then never above the room again.
        int smoothIt = int.Parse(Environment.GetEnvironmentVariable("PANEL_SMOOTH") ?? "8");
        var low = new bool[N]; for (int v = 0; v < N; v++) low[v] = vec[v].LengthSquared() > 1e-8f;
        for (int it = 0; it < smoothIt; it++)
        {
            var np = (float[])pan.P.Clone();
            for (int v = 0; v < N; v++)
            {
                if (!low[v] || adj[v].Count == 0) continue;
                var avg = SharpDX.Vector3.Zero; foreach (var u in adj[v]) avg += new SharpDX.Vector3(pan.P[u * 3], pan.P[u * 3 + 1], pan.P[u * 3 + 2]); avg /= adj[v].Count;
                var p = new SharpDX.Vector3(pan.P[v * 3], pan.P[v * 3 + 1], pan.P[v * 3 + 2]) * 0.5f + avg * 0.5f;
                if (nA[v].LengthSquared() > 0.5f && roomA[v] < float.MaxValue)
                {
                    float hh = SharpDX.Vector3.Dot(p - puA[v], nA[v]);
                    if (hh > roomA[v]) p -= nA[v] * (hh - roomA[v]);
                }
                np[v * 3] = p.X; np[v * 3 + 1] = p.Y; np[v * 3 + 2] = p.Z;
            }
            pan.P = np;
        }
        WebExport.Mesh(pan, args[4]);
        if (keepCollar) SafeFile.WriteAllLines(args[4] + ".collar", Enumerable.Range(0, N).Where(v => collar[v]).Select(v => v.ToString()));
        Console.WriteLine($"collar: {collar.Count(c => c)} verts kept whole (neck r {nr * 100:F1} cm, top z {ztop:F3})");
        // check: shirt edges that still pass through the top's cloth (bind pose)
        int cross = 0, edges = 0; var crossAt = new List<SharpDX.Vector3>();
        for (int t = 0; t < pan.TriCount; t++) for (int k = 0; k < 3; k++)
        {
            int a = pan.Tri[t * 3 + k], b = pan.Tri[t * 3 + (k + 1) % 3]; if (a > b) continue; edges++;
            var pa = new SharpDX.Vector3(pan.P[a * 3], pan.P[a * 3 + 1], pan.P[a * 3 + 2]); var d = new SharpDX.Vector3(pan.P[b * 3], pan.P[b * 3 + 1], pan.P[b * 3 + 2]) - pa;
            float len = d.Length(); if (len < 1e-5f) continue; d /= len;
            if (ShrinkWrap.GridHit(grid, pa, d, len) >= 0) { cross++; crossAt.Add(pa + d * len * 0.5f); }
        }
        if (Environment.GetEnvironmentVariable("PANEL_DUMP") is string dumpF)
            SafeFile.WriteAllLines(dumpF, crossAt.Select(c => FormattableString.Invariant($"{c.X:F4} {c.Y:F4} {c.Z:F4}")));
        Console.WriteLine($"{Path.GetFileName(args[4])}: lowered {moved} of {N} verts, max {mx * 100:F1} cm, edges through top {cross} of {edges}");
        break;
    }
    case "shirtinfo":
    {
        // shirtinfo <shirt.ydd> <body arm15.ydd> <out.bin> : how a real undershirt sits on the body: per body region the
        // distance from skin (nearest body vertex), its vertical extent vs the trousers' waistband, sleeve reach. Writes the
        // shirt as a viewer mesh too.
        var sh = SkinMesh.Load(args[1]); var body = SkinMesh.Load(args[2]);
        var sk = Skel.Load(Paths.Yft('m'));
        var legs = SkinMesh.Load(Paths.Part('m', "lowr_000_r.ydd"));
        float waist = Enumerable.Range(0, legs.VertexCount).Max(v => legs.P[v * 3 + 2]);
        Console.WriteLine($"{Path.GetFileName(args[1])}: {sh.VertexCount} verts, {sh.TriCount} tris, geoms from file; z {Enumerable.Range(0, sh.VertexCount).Min(v => sh.P[v * 3 + 2]):F3}..{Enumerable.Range(0, sh.VertexCount).Max(v => sh.P[v * 3 + 2]):F3}, trousers top z {waist:F3}");
        var byRegion = new Dictionary<string, List<float>>();
        for (int v = 0; v < sh.VertexCount; v++)
        {
            var bn = sk.S.Bones.Items[MeshOps.Dom(sh, v)].Name ?? "?";
            float best = float.MaxValue; int bi = 0;
            for (int u = 0; u < body.VertexCount; u++) { float dx = body.P[u * 3] - sh.P[v * 3], dy = body.P[u * 3 + 1] - sh.P[v * 3 + 1], dz = body.P[u * 3 + 2] - sh.P[v * 3 + 2], d = dx * dx + dy * dy + dz * dz; if (d < best) { best = d; bi = u; } }
            if (!byRegion.TryGetValue(bn, out var l)) byRegion[bn] = l = new(); l.Add(MathF.Sqrt(best) * 1000);
        }
        foreach (var kv in byRegion.OrderByDescending(k => k.Value.Count))
        {
            var l = kv.Value.OrderBy(x => x).ToList();
            Console.WriteLine($"  {kv.Key,-22} {l.Count,5} verts  gap to skin mm: median {l[l.Count / 2],5:F1}  p90 {l[(int)(l.Count * 0.9)],5:F1}  max {l[^1],5:F1}");
        }
        WebExport.Mesh(sh, args[3]);
        break;
    }
    case "ytdtint":
    {
        // ytdtint <in.ytd> <out.ytd> <bright 0..1> <name> : copy of a texture (top mip) as A8R8G8B8 with full mips, brightness scaled
        var b0 = Inspect.Res(args[1], out var e0); var y0 = new CodeWalker.GameFiles.YtdFile(); y0.Load(b0, e0);
        var t0 = y0.TextureDict.Textures.data_items.First(); var px = CodeWalker.Utils.DDSIO.GetPixels(t0, 0);
        float k = float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture); int Wd = t0.Width, Ht = t0.Height; var l0 = new byte[Wd * Ht * 4];
        for (int i = 0; i < Wd * Ht; i++) { for (int c = 0; c < 3; c++) l0[i * 4 + c] = (byte)Math.Clamp(px[i * 4 + c] * k + (k < 0.5f ? 14 : 0), 0, 255); l0[i * 4 + 3] = px[i * 4 + 3]; }
        ArmFit.Pipe.ShirtTexture.Write(args[2], args[4], Wd, Ht, l0);
        Console.WriteLine($"{args[2]}: {Wd}x{Ht}, brightness {k}");
        break;
    }
    case "ytdshirt":
        // ytdshirt <out.ytd> <white|black> <name> <in.ytd> : a plain white or black shirt texture with the folds and
        // seams of the given one
        ArmFit.Pipe.ShirtTexture.Make(args[1], args[2] == "black", args[3], args[4], null);
        break;
    case "teeytd":
    {
        // teeytd <out.ytd> <r,g,b> <textureName> : 256x256 cotton fabric texture (weave + grain), full mips, as a .ytd
        var col = args[2].Split(',').Select(byte.Parse).ToArray();
        int S0 = 256, mips = 9; var levels = new List<byte[]>();
        var rng = new Random(7); var grain = new float[S0 * S0]; for (int i = 0; i < grain.Length; i++) grain[i] = (float)rng.NextDouble();
        float G(int x, int y) => grain[((y % S0 + S0) % S0) * S0 + ((x % S0 + S0) % S0)];
        bool dark = col.Max() < 80;
        var lvl0 = new byte[S0 * S0 * 4];
        for (int y = 0; y < S0; y++)
            for (int x = 0; x < S0; x++)
            {
                float weave = ((x / 2 + y / 2) % 2 == 0 ? 1f : -1f) * 0.03f;
                float soft = (G(x, y) + G(x + 1, y) + G(x, y + 1) + G(x - 1, y) + G(x, y - 1)) / 5f - 0.5f;
                float k = 1f + weave + soft * 0.08f; int o = (y * S0 + x) * 4;
                float add = dark ? (weave + soft * 0.08f) * 40f : 0f;   // dark cloth: add texture as light, not as a factor
                lvl0[o] = (byte)Math.Clamp(dark ? col[2] + add : col[2] * k, 0, 255); lvl0[o + 1] = (byte)Math.Clamp(dark ? col[1] + add : col[1] * k, 0, 255);
                lvl0[o + 2] = (byte)Math.Clamp(dark ? col[0] + add : col[0] * k, 0, 255); lvl0[o + 3] = 255;
            }
        levels.Add(lvl0);
        for (int m = 1, sz = S0 / 2; m < mips; m++, sz /= 2)
        {
            var prev = levels[m - 1]; int ps = sz * 2; var cur = new byte[sz * sz * 4];
            for (int y = 0; y < sz; y++) for (int x = 0; x < sz; x++) for (int c = 0; c < 4; c++)
                cur[(y * sz + x) * 4 + c] = (byte)((prev[((2 * y) * ps + 2 * x) * 4 + c] + prev[((2 * y) * ps + 2 * x + 1) * 4 + c] + prev[((2 * y + 1) * ps + 2 * x) * 4 + c] + prev[((2 * y + 1) * ps + 2 * x + 1) * 4 + c]) / 4);
            levels.Add(cur);
        }
        var dds = new byte[128 + levels.Sum(l => l.Length)];
        void W32(int o, uint x) => BitConverter.GetBytes(x).CopyTo(dds, o);
        W32(0, 0x20534444); W32(4, 124); W32(8, 0x1 | 0x2 | 0x4 | 0x1000 | 0x8 | 0x20000); W32(12, (uint)S0); W32(16, (uint)S0); W32(20, (uint)(S0 * 4)); W32(28, (uint)mips);
        W32(76, 32); W32(80, 0x41); W32(88, 32); W32(92, 0x00FF0000); W32(96, 0x0000FF00); W32(100, 0x000000FF); W32(104, 0xFF000000); W32(108, 0x1000 | 0x8 | 0x400000);
        { int off = 128; foreach (var l in levels) { l.CopyTo(dds, off); off += l.Length; } }
        var tex = CodeWalker.Utils.DDSIO.GetTexture(dds); tex.Name = args[3]; tex.NameHash = CodeWalker.GameFiles.JenkHash.GenHash(args[3]);
        var td = new CodeWalker.GameFiles.TextureDictionary(); td.BuildFromTextureList(new List<CodeWalker.GameFiles.Texture> { tex });
        var ytd = new CodeWalker.GameFiles.YtdFile { TextureDict = td };
        SafeFile.WriteAllBytes(args[1], ytd.Save());
        var chk = new CodeWalker.GameFiles.YtdFile(); var cb = Inspect.Res(args[1], out var ce); chk.Load(cb, ce);
        Console.WriteLine($"{args[1]}: {chk.TextureDict.Textures.data_items.Length} texture(s), {chk.TextureDict.Textures.data_items[0].Width}px");
        break;
    }
    case "ytdpng":
    {
        // ytdpng <file.ytd|.ydd> <out.png> [index] : one texture of a texture dictionary (or embedded in a model) as a PNG
        var b = Inspect.Res(args[1], out var e);
        CodeWalker.GameFiles.Texture[] texs;
        if (args[1].EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
        { var yd = new CodeWalker.GameFiles.YddFile(); yd.Load(b, e); texs = yd.Drawables.SelectMany(dr => dr?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<CodeWalker.GameFiles.Texture>()).ToArray(); }
        else { var y = new CodeWalker.GameFiles.YtdFile(); y.Load(b, e); texs = y.TextureDict.Textures.data_items; }
        var t = texs[args.Length > 3 ? int.Parse(args[3]) : 0];
        var px = ArmFit.Pipe.Fixes.Pixels(t);   // BGRA
        var rgb = new byte[t.Width * t.Height * 3];
        for (int i = 0; i < t.Width * t.Height; i++) { rgb[i * 3] = px[i * 4 + 2]; rgb[i * 3 + 1] = px[i * 4 + 1]; rgb[i * 3 + 2] = px[i * 4]; }
        Png.Write(args[2], t.Width, t.Height, rgb);
        Console.WriteLine($"{t.Name} {t.Width}x{t.Height} -> {args[2]}");
        break;
    }
    case "bakeshirt":
    {
        // bakeshirt <top.ydd> <shirt.ydd> <fitted shirt.bin> <shirt diffuse.ytd> <out.ydd>
        // Builds a top with a T-shirt inside its own model: the shirt drawable's high-detail geometries (moved to the fitted
        // positions) and their shaders are appended to the top's high-detail model, and the shirt's diffuse texture is embedded
        // under a unique name, so the shirt keeps its look whatever texture variation of the top is worn.
        var topBytes = Inspect.Res(args[1], out var te); var top = new CodeWalker.GameFiles.YddFile(); top.Load(topBytes, te);
        var shBytes = Inspect.Res(args[2], out var se); var sh = new CodeWalker.GameFiles.YddFile(); sh.Load(shBytes, se);
        var fit = WebExport.LoadMesh(args[3]);
        var ytdBytes = Inspect.Res(args[4], out var ye); var ytd = new CodeWalker.GameFiles.YtdFile(); ytd.Load(ytdBytes, ye);
        var tdr = top.Drawables[0]; var sdr = sh.Drawables[0];
        var tModel = tdr.DrawableModels.High[0]; var sModel = sdr.DrawableModels.High[0];
        // shirt texture, embedded under a unique name
        var tex = ytd.TextureDict.Textures.data_items.First();
        tex.Name = "purefx_shirt_diff"; tex.NameHash = CodeWalker.GameFiles.JenkHash.GenHash(tex.Name);
        var embedded = tdr.ShaderGroup.TextureDictionary ?? new CodeWalker.GameFiles.TextureDictionary();
        var texList = embedded.Textures?.data_items?.ToList() ?? new List<CodeWalker.GameFiles.Texture>();
        bool skipTex = Environment.GetEnvironmentVariable("BAKE_SKIPTEX") == "1", skipGeo = Environment.GetEnvironmentVariable("BAKE_SKIPGEO") == "1";
        if (!skipTex) { texList.Add(tex); embedded.BuildFromTextureList(texList); tdr.ShaderGroup.TextureDictionary = embedded; }
        // shirt shaders appended; their diffuse points at the embedded texture
        var shaders = tdr.ShaderGroup.Shaders.data_items.ToList(); int shaderBase = shaders.Count;
        foreach (var s in sdr.ShaderGroup.Shaders.data_items)
        {
            foreach (var p in s.ParametersList.Parameters)
                if (p.DataType == 0 && p.Data is CodeWalker.GameFiles.TextureBase tb && (tb.Name ?? "").Contains("diff")) p.Data = tex;
            shaders.Add(s);
        }
        tdr.ShaderGroup.Shaders.data_items = shaders.ToArray();
        // geometries with fitted positions, in the shirt's own vertex order (same as the fit mesh)
        int baseV = 0; var geos = tModel.Geometries.ToList(); var map = tModel.ShaderMapping.ToList(); var bounds = tModel.BoundsData.ToList();
        if (geos.Count == 1) bounds.Insert(0, bounds[0]);   // with several geometries the first entry is the overall box
        for (int gi = 0; gi < (skipGeo ? 0 : sModel.Geometries.Length); gi++)
        {
            var geo = sModel.Geometries[gi]; var vd = geo.VertexData; int n = vd.VertexCount;
            var mn = new SharpDX.Vector3(float.MaxValue); var mx = new SharpDX.Vector3(float.MinValue);
            for (int v = 0; v < n; v++)
            {
                var p = new SharpDX.Vector3(fit.P[(baseV + v) * 3], fit.P[(baseV + v) * 3 + 1], fit.P[(baseV + v) * 3 + 2]);
                vd.SetVector3(v, 0, p); mn = SharpDX.Vector3.Min(mn, p); mx = SharpDX.Vector3.Max(mx, p);
            }
            baseV += n;
            geos.Add(geo); map.Add((ushort)(shaderBase + sModel.ShaderMapping[gi]));
            bounds.Add(new CodeWalker.GameFiles.AABB_s { Min = new SharpDX.Vector4(mn, 0), Max = new SharpDX.Vector4(mx, 0) });
        }
        if (!skipGeo && baseV != fit.VertexCount) { Console.WriteLine($"vertex count differs ({baseV} vs {fit.VertexCount})"); Environment.Exit(2); }
        tModel.Geometries = geos.ToArray(); tModel.ShaderMapping = map.ToArray(); tModel.BoundsData = bounds.ToArray();
        // CodeWalker lays the model out with its stored geometry count before it recounts: set the counts first
        tModel.GeometriesCount1 = tModel.GeometriesCount2 = tModel.GeometriesCount3 = (ushort)tModel.Geometries.Length;
        tdr.BuildAllModels(); tdr.BuildVertexDecls();
        SafeFile.WriteAllBytes(args[5], top.Save());
        var back = SkinMesh.Load(args[5]);
        Console.WriteLine($"{args[5]}: top + shirt, {tModel.Geometries.Length} geometries, read back {back.TriCount} triangles");
        break;
    }
    case "teefit":
    {
        // teefit <m|f> <poses.json> <jobs.json: [{topKey, tee}]> <outDir> : the fitted-arm push applied to a body T-shirt:
        // wherever it pokes through the top in any pose it is pushed in behind the cloth; seen parts stay put
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        GenArm.Limbs = new HashSet<int>();
        Environment.SetEnvironmentVariable("ARMFIT_FIXSEAMS", "0"); Environment.SetEnvironmentVariable("ARMFIT_KEEPHIDDEN", "1");
        Environment.SetEnvironmentVariable("ARMFIT_VISFRAC", Environment.GetEnvironmentVariable("TEEFIT_VISFRAC") ?? "0.05");
        float tfMax = float.TryParse(Environment.GetEnvironmentVariable("TEEFIT_MAXPUSH"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tm) ? tm : 0.05f;
        int tfRounds = int.TryParse(Environment.GetEnvironmentVariable("TEEFIT_ROUNDS"), out var tr2) ? tr2 : 5;
        using var gp = Measure.MakeGpu(poses.Count); gp.SetPoses(poses);
        var tops = Catalog.Tops(g).ToDictionary(t => t.Key);
        using var jobs = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3]));
        Directory.CreateDirectory(args[4]);
        var C = gp.Render(ctxMesh);
        bool panel = Environment.GetEnvironmentVariable("TEEFIT_NOTRIM") == "1";
        foreach (var job in jobs.RootElement.EnumerateArray())
        {
            Pause.Point();
            string key = job.GetProperty("topKey").GetString(); if (key[0] != g) continue;
            if (!tops.TryGetValue(key, out var tr) || tr.File == null) { Console.WriteLine($"{key}: no top mesh"); continue; }
            var tee = WebExport.LoadMesh(job.GetProperty("tee").GetString());
            // TEEFIT_TOPDIR: the top as worn (topvis output: hidden inner pieces removed) instead of the full drawable
            var visTop = Environment.GetEnvironmentVariable("TEEFIT_TOPDIR") is string tdir ? Path.Combine(tdir, $"top_{key.Replace(":", "_")}.bin") : null;
            var topM = visTop != null && File.Exists(visTop) ? WebExport.LoadMesh(visTop) : SkinMesh.Load(tr.File);
            // TEEFIT_SEENONLY=1: no fitting, only write which triangles of the finished shirt are seen (<out>/teefit_<key>.seen)
            bool seenOnly = Environment.GetEnvironmentVariable("TEEFIT_SEENONLY") == "1";
            var r = seenOnly ? null : GenArm.Make(gp, tee, topM, ctxMesh, rounds: tfRounds, maxPush: tfMax);
            // keep the shirt only where it is seen cleanly (no cloth just behind... i.e. open areas) in some pose, plus 2 rings
            var fitM = seenOnly ? tee : r.Mesh; var T = gp.Render(topM); var (S, SId) = gp.RenderWithIds(fitM);
            int TC = fitM.TriCount; var clean = new int[TC]; var pokeN = new int[TC];
            // covered: cloth within 6 cm along the shirt's normal (either side) in the bind pose. Seen in front of the cloth
            // it is a poke, not open shirt, so it never counts as seen.
            var tnrm = MeshOps.VertexNormals(fitM);
            var tv2 = new SharpDX.Vector3[topM.VertexCount]; for (int v = 0; v < tv2.Length; v++) tv2[v] = new SharpDX.Vector3(topM.P[v * 3], topM.P[v * 3 + 1], topM.P[v * 3 + 2]);
            var tgrid = ShrinkWrap.NewGrid(tv2, topM.Tri);
            var covV = new bool[fitM.VertexCount];
            Parallel.For(0, fitM.VertexCount, v =>
            {
                var p = new SharpDX.Vector3(fitM.P[v * 3], fitM.P[v * 3 + 1], fitM.P[v * 3 + 2]); var n = tnrm[v];
                if (n.LengthSquared() < 0.5f) return;
                covV[v] = ShrinkWrap.GridHit(tgrid, p - n * 0.06f, n, 0.12f) >= 0;
            });
            // pixel counts per triangle, in row bands on the worker threads, added up afterwards
            int bands = Throttle.Workers * 4, per = (S.Length + bands - 1) / bands;
            Parallel.For(0, bands, () => (clean: new int[TC], poke: new int[TC]), (band, _, own) =>
            {
                for (int i = band * per, end = Math.Min(S.Length, i + per); i < end; i++)
                {
                    if (SId[i] == 0 || SId[i] - 1 >= TC || !(S[i] < C[i])) continue;
                    int tri = (int)SId[i] - 1;
                    bool cov = covV[fitM.Tri[tri * 3]] && covV[fitM.Tri[tri * 3 + 1]] && covV[fitM.Tri[tri * 3 + 2]];
                    // poke = shirt in front of cloth that covers it (cloth within 6 cm of the shirt in the bind pose). Shirt in front of
                    // cloth that only lies behind it (a jacket's lining or back panel seen through the opening) is the shirt being seen.
                    if (!float.IsInfinity(T[i]) && S[i] < T[i] && (T[i] - S[i] < 0.02f || (cov && !panel))) { own.poke[tri]++; continue; }
                    if (float.IsInfinity(T[i]) || T[i] > S[i] + 0.02f || (!cov && S[i] < T[i])) own.clean[tri]++;   // open, through a hole, or lining just behind
                }
                return own;
            }, own => { lock (clean) for (int t2 = 0; t2 < TC; t2++) { clean[t2] += own.clean[t2]; pokeN[t2] += own.poke[t2]; } });
            if (seenOnly)
            {
                // per triangle two int32: pixels shown cleanly (open, through a hole, past an edge) and pixels poking through
                // the top, over all poses and views
                var seen = new byte[TC * 8]; int ns = 0;
                for (int t2 = 0; t2 < TC; t2++) { BitConverter.TryWriteBytes(seen.AsSpan(t2 * 8), clean[t2]); BitConverter.TryWriteBytes(seen.AsSpan(t2 * 8 + 4), pokeN[t2]); if (clean[t2] >= 2) ns++; }
                SafeFile.WriteAllBytes(Path.Combine(args[4], $"teefit_{key.Replace(":", "_")}.seen"), seen);
                Console.WriteLine($"{key}: seen {ns} of {TC} shirt triangles");
                continue;
            }
            var keep = new bool[TC]; for (int t2 = 0; t2 < TC; t2++) keep[t2] = clean[t2] >= 3 && clean[t2] > pokeN[t2];
            // template panels: keep the whole shirt except pieces that poke through the top more often than they show
            if (panel) for (int t2 = 0; t2 < TC; t2++) keep[t2] = !(pokeN[t2] >= 3 && pokeN[t2] > clean[t2]);
            // cuts decided from fixed cameras show as holes from other angles; keep every triangle, push only
            if (Environment.GetEnvironmentVariable("TEEFIT_NODROP") == "1") for (int t2 = 0; t2 < TC; t2++) keep[t2] = true;
            // NODROP=2: drop only pieces that poke and are never seen cleanly from any view in any pose (fully under cloth)
            if (Environment.GetEnvironmentVariable("TEEFIT_NODROP") == "2") for (int t2 = 0; t2 < TC; t2++) keep[t2] = !(pokeN[t2] >= 2 && clean[t2] == 0);
            var collarF = job.GetProperty("tee").GetString() + ".collar";
            if (File.Exists(collarF))
            {
                var cset = File.ReadAllLines(collarF).Where(l => l.Length > 0).Select(int.Parse).ToHashSet();
                for (int t2 = 0; t2 < TC; t2++) if (cset.Contains(fitM.Tri[t2 * 3]) || cset.Contains(fitM.Tri[t2 * 3 + 1]) || cset.Contains(fitM.Tri[t2 * 3 + 2])) keep[t2] = true;
            }
            var vt = new List<int>[fitM.VertexCount]; for (int v = 0; v < vt.Length; v++) vt[v] = new List<int>();
            for (int t2 = 0; t2 < TC; t2++) for (int k = 0; k < 3; k++) vt[fitM.Tri[t2 * 3 + k]].Add(t2);
            for (int ring = 0; ring < (panel ? 0 : 2); ring++)
            {
                var grow = (bool[])keep.Clone();
                for (int t2 = 0; t2 < TC; t2++) if (keep[t2]) for (int k = 0; k < 3; k++) foreach (var u in vt[fitM.Tri[t2 * 3 + k]]) if (pokeN[u] <= clean[u]) grow[u] = true;
                keep = grow;
            }
            var outM = MeshOps.Subset(fitM, t2 => keep[t2], "tee");
            WebExport.Mesh(outM, Path.Combine(args[4], $"teefit_{key.Replace(":", "_")}.bin"));
            Console.WriteLine($"{key}: kept {outM.TriCount} of {TC} shirt triangles (seen in some pose + 2 rings)");
            Console.WriteLine($"{key}: moved {r.MovedVerts} verts, max push {r.MaxPush * 100:F1} cm, poke left {string.Join(",", r.PokeLeftPerRound ?? Array.Empty<int>())}");
        }
        break;
    }
    case "shirtfit":
    {
        // shirtfit <m|f> <poses.json> <jobs.json> <shirtDir> <outDir> <out.jsonl>
        // jobs: [{topKey, arm: "rock:N" | "<arm.bin>"}]. For each top, every Rockstar base undershirt (accs 0-14 in shirtDir)
        // is fitted: pushed in behind the top's cloth where it pokes through (visible parts stay), then pushed out over the
        // skin where the skin pokes through it. Scored over all poses: shirt poking through the top, and torso skin still
        // visible (chest, belly, neck region). Best fit saved as <outDir>/shirt_<top>.bin with its source undershirt.
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        GenArm.Limbs = new HashSet<int>();                      // a shirt has no limb skin to protect
        Environment.SetEnvironmentVariable("ARMFIT_FIXSEAMS", "0");   // hem, collar and cuffs may move too
        Environment.SetEnvironmentVariable("ARMFIT_KEEPHIDDEN", "1"); // never drop shirt triangles
        Environment.SetEnvironmentVariable("ARMFIT_VISFRAC", "0.05");
        using var gp = Measure.MakeGpu(poses.Count); gp.SetPoses(poses);
        var C = gp.Render(ctxMesh);
        var shirts = Enumerable.Range(0, 15).Select(n => (n, f: Directory.GetFiles(args[4], $"accs_{n:000}_*.ydd").OrderByDescending(x => new FileInfo(x).Length).FirstOrDefault()))
            .Where(x => x.f != null).Select(x => (x.n, x.f, m: SkinMesh.Load(x.f))).Where(x => !x.m.IsEmpty).ToList();
        Console.WriteLine($"{shirts.Count} base undershirts");
        var torsoBones = sk.S.Bones.Items.Where(b => { var n = (b.Name ?? "").ToLowerInvariant(); return n.Contains("spine") || n.Contains("pelvis") || n.Contains("neck") || n.Contains("clavicle"); }).Select(b => (int)b.Index).ToHashSet();
        Directory.CreateDirectory(args[5]);
        using var jobs = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3]));
        using var w = new StreamWriter(args[6], false);
        var tops = Catalog.Tops(g).ToDictionary(t => t.Key);
        foreach (var job in jobs.RootElement.EnumerateArray())
        {
            Pause.Point();
            string key = job.GetProperty("topKey").GetString(); if (key[0] != g) continue;
            if (!tops.TryGetValue(key, out var tr) || tr.File == null) { Console.WriteLine($"{key}: no top mesh"); continue; }
            string armSpec = job.GetProperty("arm").GetString();
            int ai = armSpec.StartsWith("rock:") ? Array.IndexOf(ids, int.Parse(armSpec[5..])) : -2;
            if (ai == -1) { Console.WriteLine($"{key}: Rockstar arm {armSpec} not loaded, using 15"); ai = Array.IndexOf(ids, 15); }
            var arm = ai >= 0 ? arms[ai] : WebExport.LoadMesh(armSpec);
            var top = SkinMesh.Load(tr.File);
            var T = gp.Render(top); var (A, AId) = gp.RenderWithIds(arm);
            var armTorso = new bool[arm.TriCount];
            for (int t2 = 0; t2 < arm.TriCount; t2++) armTorso[t2] = torsoBones.Contains(MeshOps.Dom(arm, arm.Tri[t2 * 3]));
            var results = new List<(int n, long poke, long skin, SkinMesh fit)>();
            foreach (var (n, f, m) in shirts)
            {
                var inner = GenArm.Make(gp, m, top, ctxMesh).Mesh;          // in behind the top's cloth
                var fit = FixTop.Make(gp, inner, arm, ctxMesh).Mesh;         // out over the skin
                var S = gp.Render(fit);
                long poke = 0, skin = 0;
                for (int i = 0; i < S.Length; i++)
                {
                    if (!float.IsInfinity(T[i]) && S[i] < T[i] - 0.002f && S[i] > T[i] - 0.02f && S[i] < C[i]) poke++;   // shirt just in front of the top's cloth
                    if (AId[i] > 0 && AId[i] - 1 < armTorso.Length && armTorso[AId[i] - 1] && A[i] < T[i] && A[i] < S[i] - 0.002f && A[i] < C[i]) skin++;   // torso skin seen
                }
                results.Add((n, poke, skin, fit));
            }
            var best = results.OrderBy(r => r.poke * 3 + r.skin).First();
            WebExport.Mesh(best.fit, Path.Combine(args[5], $"shirt_{key.Replace(":", "_")}.bin"));
            w.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { key, arm = armSpec, shirt = best.n, poke = best.poke, skin = best.skin,
                all = results.Select(r => new[] { r.n, r.poke, r.skin }) }));
            w.Flush();
            Console.WriteLine($"{key}: best undershirt {best.n} (poke {best.poke} px, torso skin {best.skin} px)");
        }
        break;
    }
    case "geohash":
    {
        // geohash <dir> <out.tsv> : one line per .ydd under dir: path, vertex count, triangle count, hash of the high-detail
        // geometry (positions rounded to 1 mm + triangles). Same hash = same model (Rockstar repeats one model per texture).
        var outL = new List<string>();
        foreach (var f in Directory.EnumerateFiles(args[1], "*.ydd", SearchOption.AllDirectories))
        {
            try
            {
                var m = SkinMesh.Load(f);
                using var md5 = System.Security.Cryptography.MD5.Create();
                var b = new byte[m.P.Length * 4 + m.Tri.Length * 4];
                for (int i = 0; i < m.P.Length; i++) BitConverter.GetBytes((int)MathF.Round(m.P[i] * 1000)).CopyTo(b, i * 4);
                Buffer.BlockCopy(m.Tri, 0, b, m.P.Length * 4, m.Tri.Length * 4);
                outL.Add($"{f}\t{m.VertexCount}\t{m.TriCount}\t{Convert.ToHexString(md5.ComputeHash(b))}");
            }
            catch (Exception e) { outL.Add($"{f}\t0\t0\tERR {e.Message}"); }
        }
        SafeFile.WriteAllLines(args[2], outL);
        Console.WriteLine($"{outL.Count} drawables hashed");
        break;
    }
    case "yddbatch":
    {
        // yddbatch <m|f> <library.json> <meshDir> <outStream> <collPrefix> <texDir> <srcDir>...
        // Writes every shared arm of the library as an add-on arm drawable in collections <collPrefix>1, 2, ... (255 each).
        // Each arm's source drawable is found among the .ydd files under <srcDir>s by vertex count and identical skin
        // data; its diffuse texture is looked up by name under <texDir> (Rockstar) and the srcDirs (packs).
        char g = args[1][0]; string ped = Paths.Ped(g);
        using var libDoc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[2]));
        var lib = libDoc.RootElement.GetProperty(g.ToString()).EnumerateArray()
            .Select(e => (rep: e.GetProperty("rep").GetString(), members: e.GetProperty("members").EnumerateArray().Select(x => x.GetString()).ToList())).ToList();
        lib.Insert(0, ($"handsarm_w4_{g}.bin", new List<string> { "*hands_w4" }));
        string Hash(SkinMesh m) { using var md5 = System.Security.Cryptography.MD5.Create(); var b = new byte[m.I.Length + m.W.Length]; m.I.CopyTo(b, 0); m.W.CopyTo(b, m.I.Length); return Convert.ToHexString(md5.ComputeHash(b)); }
        var sources = new Dictionary<(int, string), string>();
        string genderTag = g == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
        foreach (var dir in args.Skip(7))
            foreach (var f in Directory.EnumerateFiles(dir, "*uppr_*.ydd", SearchOption.AllDirectories))
            {
                var fn = Path.GetFileName(f); var parent = Path.GetFileName(Path.GetDirectoryName(f));
                // no gender filter: the skin-data hash only matches the right gender's drawable
                try { var sm = SkinMesh.Load(f); sources.TryAdd((sm.VertexCount, Hash(sm)), f); } catch { }
            }
        Console.WriteLine($"{sources.Count} candidate source drawables");
        string TexFor(string src)
        {
            var fn = Path.GetFileNameWithoutExtension(src);                  // ...^uppr_012_r  or  uppr_012_r
            var m = System.Text.RegularExpressions.Regex.Match(fn, @"^(.*?)(\^?)uppr_(\d{3})_");
            string pre = m.Groups[1].Value + m.Groups[2].Value, num = m.Groups[3].Value;
            foreach (var dir in new[] { args[6], Path.GetDirectoryName(src) }.Concat(args.Skip(7)))
                foreach (var pat in new[] { $"{pre}uppr_diff_{num}_a_whi.ytd", $"{pre}uppr_diff_{num}_a_uni.ytd" })
                {
                    var hit = Directory.EnumerateFiles(dir, pat, SearchOption.AllDirectories).FirstOrDefault(x => x.Contains(genderTag));
                    if (hit != null) return hit;
                }
            return null;
        }
        Directory.CreateDirectory(args[4]);
        var map = new List<object>(); int idx = 0, failed = 0;
        foreach (var (rep, members) in lib)
        {
            var arm = WebExport.LoadMesh(Path.Combine(args[3], rep));
            if (!sources.TryGetValue((arm.VertexCount, Hash(arm)), out var src)) { Console.WriteLine($"{rep}: no source drawable found"); failed++; continue; }
            var tex = TexFor(src);
            if (tex == null) { Console.WriteLine($"{rep}: no texture for {Path.GetFileName(src)}"); failed++; continue; }
            string coll = $"{args[5]}{idx / 255 + 1}"; int local = idx % 255;
            string baseName = $"{ped}_{coll}^uppr_{local:000}_r";
            var tmp = Path.Combine(args[4], baseName + ".bin"); SafeFile.Copy(Path.Combine(args[3], rep), tmp, true);
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath, $"yddexport \"{src}\" \"{tmp}\" \"{Path.Combine(args[4], baseName + ".ydd")}\"") { RedirectStandardOutput = true, UseShellExecute = false });
            var o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); File.Delete(tmp);
            if (p.ExitCode != 0 || !File.Exists(Path.Combine(args[4], baseName + ".ydd"))) { Console.WriteLine($"{rep}: export failed {o.Trim()}"); failed++; continue; }
            SafeFile.Copy(tex, Path.Combine(args[4], $"{ped}_{coll}^uppr_diff_{local:000}_a_whi.ytd"), true);
            map.Add(new { collection = $"{ped}_{coll}", local, rep, source = Path.GetFileName(src), members });
            idx++;
        }
        SafeFile.WriteAllText(Path.Combine(args[4], $"armlib_{g}.json"), System.Text.Json.JsonSerializer.Serialize(map));
        Console.WriteLine($"{g}: {idx} arms written, {failed} failed");
        break;
    }
    case "ydd2bin":
    {
        // ydd2bin <file.ydd> <out.bin> : any drawable as a viewer mesh (bind pose), to look at it with the colour renders
        WebExport.Mesh(SkinMesh.Load(args[1]), args[2]); Console.WriteLine($"{args[2]} written");
        break;
    }
    case "glovev":
    {
        // glovev <gta folder> <arm15.bin> <button-up template.bin> <gloves.json> <template.ymt> <shirt resource in> <shirt resource out> <map.json out>
        // Each glove of gloves.json ([{c, l}] lower-case collection, local index) as an arm model with the button-up's neck and
        // chest V added, written into the shirt resource's collections as component 3 (half in each), with its textures;
        // the collections' .ymt rebuilt with both components. map.json: [{c, l, coll, i, tex}].
        var g = ArmFit.Pipe.GameFiles.Open(args[1]);
        var arm15 = ArmFit.Pipe.MeshBin.Load(args[2]); var tpl = ArmFit.Pipe.MeshBin.Load(args[3]);
        var vt = ArmFit.Pipe.GloveV.VTriangles(arm15, tpl); Console.WriteLine($"neck and chest V: {vt.Length / 3} triangles");
        var (ad, ae) = g.Load("mp_m_freemode_01", "uppr_015_r.ydd");
        var gloves = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[4])).RootElement.EnumerateArray().Select(e => (c: e.GetProperty("c").GetString(), l: e.GetProperty("l").GetInt32())).ToList();
        string inDir = args[6], outDir = args[7];
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
        foreach (var f in Directory.GetFiles(inDir, "*", SearchOption.AllDirectories)) { var t = Path.Combine(outDir, Path.GetRelativePath(inDir, f)); Directory.CreateDirectory(Path.GetDirectoryName(t)); SafeFile.Copy(f, t); }
        var stream = Path.Combine(outDir, "stream");
        var colls = Directory.GetFiles(stream, "*.ymt").Select(f => Path.GetFileNameWithoutExtension(f).Replace("mp_m_freemode_01_", "")).OrderBy(x => x).ToList();
        var folders = g.Folders().ToDictionary(f => f.ToLowerInvariant(), f => f);
        var outMap = new List<Dictionary<string, object>>(); var texCounts = colls.ToDictionary(c => c, c => new List<int>());
        int half = (gloves.Count + colls.Count - 1) / colls.Count, done = 0;
        foreach (var (c, l) in gloves)
        {
            string coll = colls[Math.Min(colls.Count - 1, done / half)]; int i = texCounts[coll].Count;
            if (!folders.TryGetValue("mp_m_freemode_01_" + c, out var folder)) { Console.WriteLine($"{c}:{l}: no game folder"); continue; }
            var files = g.Files(folder).ToList();
            string ydd = files.FirstOrDefault(f => f.Equals($"uppr_{l:000}_r.ydd", StringComparison.OrdinalIgnoreCase)) ?? files.FirstOrDefault(f => f.Equals($"uppr_{l:000}_u.ydd", StringComparison.OrdinalIgnoreCase));
            if (ydd == null) { Console.WriteLine($"{c}:{l}: no model"); continue; }
            var rx = new System.Text.RegularExpressions.Regex($@"^uppr_diff_{l:000}_([a-z])_(\w+)\.ytd$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var texs = files.Select(f => (f, m: rx.Match(f))).Where(x => x.m.Success).ToList();
            if (texs.Count == 0) { Console.WriteLine($"{c}:{l}: no textures"); continue; }
            var (gd, ge) = g.Load(folder, ydd);
            var bytes = ArmFit.Pipe.GloveV.Build(gd, ge, ad, ae, vt, out var info);
            var sb = $"mp_m_freemode_01_{coll}";
            SafeFile.WriteAllBytes(Path.Combine(stream, $"{sb}^uppr_{i:000}_r.ydd"), bytes);
            foreach (var (f, m) in texs)
            {
                var (td, te) = g.Load(folder, f);
                var raw = te is CodeWalker.GameFiles.RpfResourceFileEntry re ? CodeWalker.GameFiles.ResourceBuilder.AddResourceHeader(re, CodeWalker.GameFiles.ResourceBuilder.Compress(td)) : td;
                SafeFile.WriteAllBytes(Path.Combine(stream, $"{sb}^uppr_diff_{i:000}_{m.Groups[1].Value.ToLowerInvariant()}_{m.Groups[2].Value.ToLowerInvariant()}.ytd"), raw);
            }
            int nt = texs.Select(x => x.m.Groups[1].Value.ToLowerInvariant()).Distinct().Count();
            texCounts[coll].Add(nt);
            outMap.Add(new() { ["c"] = c, ["l"] = l, ["coll"] = coll, ["i"] = i, ["tex"] = nt });
            Console.WriteLine($"{c}:{l} -> {coll} uppr {i}: {info}, {nt} textures");
            done++;
        }
        foreach (var coll in colls)
        {
            var sb = $"mp_m_freemode_01_{coll}";
            int nAccs = Directory.GetFiles(stream, $"{sb}^accs_*_u.ydd").Length;
            var ymt = ArmFit.Pipe.YmtWriter.Build(args[5], coll, new[] { (3, texCounts[coll].ToArray()), (8, Enumerable.Repeat(2, nAccs).ToArray()) });
            SafeFile.WriteAllBytes(Path.Combine(stream, $"{sb}.ymt"), ymt);
            Console.WriteLine($"{coll}: {nAccs} undershirts, {texCounts[coll].Count} gloves with the chest V");
        }
        SafeFile.WriteAllText(args[8], System.Text.Json.JsonSerializer.Serialize(outMap));
        break;
    }
    case "glovelayer":
    {
        char who = args.Contains("--gender") ? args[Array.IndexOf(args, "--gender") + 1][0] : 'm'; string ped = Paths.Ped(who); ArmFit.Pipe.WristCut.Gender = who;
        LoadWornOver(args[1], who);
        // glovelayer <gta folder> <gloves.json (classifier: items with glove, coll, li, base)> <template.ymt> <shirt resource in>
        //            <shirt resource out> <map.json out> [--dry] [--layout <layout.json>] [--gender f]
        // One glove layer per glove design (GloveLayer), written into the shirt resource's collections as component 10
        // (decals slot) with its textures; the collections' .ymt rebuilt with the undershirts (8) and the layers (10).
        // The arm-model gloves with the chest V (component 3) are left out: the torso stays the same for every glove.
        // map.json: [{c, l, coll, i, tex, d, keepHands}] per source glove (c lower-case collection, "" = base game; d = design number;
        // keepHands: a one-hand glove, a flush layer worn over the arm's own hands, no arm swap).
        bool dry = args.Contains("--dry"); int layoutAt = Array.IndexOf(args, "--layout");
        string inDir = args[4], outDir = args[5], work = outDir.TrimEnd('\\', '/') + ".work", jdir = outDir.TrimEnd('\\', '/') + ".resume";
        var jkey = ArmFit.Pipe.Journal.Key(string.Join("\n", args.Concat(Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(k => k.StartsWith("GLOVE_")).Order().Select(k => $"{k}={Environment.GetEnvironmentVariable(k)}"))),
            new[] { inDir, args[2], args[3], layoutAt > 0 ? args[layoutAt + 1] : null, Path.Combine(args[1], "GTA5.exe"), Path.Combine(args[1], "update", "update.rpf") });
        var j = dry ? null : ArmFit.Pipe.Journal.Open(jdir, jkey, work, outDir);
        if (j?.Passed("swapped") == true)
        {
            if (File.Exists(args[6]))
            {
                foreach (var e in j.Lines("design").Where(e => e.N[2] == 1)) Console.WriteLine($"design skipped: {e.Text[2]}: {e.Text[1]}");
                Console.WriteLine($"gloves: {outDir} is up to date");
                break;
            }
            j.Close(); j = ArmFit.Pipe.Journal.Open(jdir, jkey, work, outDir);
        }
        var g = ArmFit.Pipe.GameFiles.Open(args[1]);
        var items = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[2])).RootElement.GetProperty("items").EnumerateArray()
            .Where(e => e.GetProperty("glove").GetBoolean()).Select(e => (c: e.GetProperty("coll").GetString().ToLowerInvariant(), l: e.GetProperty("li").GetInt32(), b: e.GetProperty("base").GetInt32())).ToList();
        var folders = g.Folders().ToDictionary(f => f.ToLowerInvariant(), f => f);
        string Folder(string c) => folders.TryGetValue(c == "" ? ped : ped + "_" + c, out var f) ? f : null;
        var baseArms = new Dictionary<int, (byte[], CodeWalker.GameFiles.RpfFileEntry)>();
        (byte[], CodeWalker.GameFiles.RpfFileEntry) BaseArm(int b) { if (!baseArms.TryGetValue(b, out var x)) baseArms[b] = x = g.Load(Folder(""), $"uppr_{b:000}_r.ydd"); return x; }
        var rows = new List<(string c, int l, int b, string folder, string ydd, List<(string f, System.Text.RegularExpressions.Match m)> texs, string key)>();
        var clothOf = new Dictionary<(string, int), int>();
        foreach (var (c, l, b0) in items)
        {
            int b = b0;
            var folder = Folder(c); if (folder == null) { Console.WriteLine($"{c}:{l}: no game folder"); continue; }
            var files = g.Files(folder).ToList();
            string ydd = files.FirstOrDefault(f => f.Equals($"uppr_{l:000}_r.ydd", StringComparison.OrdinalIgnoreCase)) ?? files.FirstOrDefault(f => f.Equals($"uppr_{l:000}_u.ydd", StringComparison.OrdinalIgnoreCase));
            if (ydd == null) { Console.WriteLine($"{c}:{l}: no model"); continue; }
            var rx = new System.Text.RegularExpressions.Regex($@"^uppr_diff_{l:000}_([a-z])_(\w+)\.ytd$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var texs = files.Select(f => (f, m: rx.Match(f))).Where(x => x.m.Success).OrderBy(x => x.f).ToList();
            if (texs.Count == 0) { Console.WriteLine($"{c}:{l}: no textures"); continue; }
            var (gd, ge) = g.Load(folder, ydd);
            // the Rockstar arm the glove was really made on: the one whose skin leaves the least of the model as cloth
            // (the classifier's nearest style left whole forearms of skin as "cloth" on some heist gloves)
            int cloth = int.MaxValue, skin = 0;
            for (int bb = 0; bb < 16; bb++)
            {
                if (!g.Files(Folder("")).Any(f => f.Equals($"uppr_{bb:000}_r.ydd", StringComparison.OrdinalIgnoreCase))) continue;
                var (bd0, be0) = BaseArm(bb); var (_, cl, sk) = ArmFit.Pipe.GloveLayer.Scan(gd, ge, bd0, be0);
                if (cl < cloth) { cloth = cl; skin = sk; b = bb; }
            }
            var (bd, be) = BaseArm(b);
            var texList = new List<CodeWalker.GameFiles.Texture>();
            foreach (var (f, _) in texs) { var (td, te) = g.Load(folder, f); var yt = new CodeWalker.GameFiles.YtdFile(); yt.Load(td, te); var t0 = yt.TextureDict?.Textures?.data_items?.FirstOrDefault(); if (t0 != null) texList.Add(t0); }
            // the same glove for another arm style: same hand cloth, same colours
            string key = Environment.GetEnvironmentVariable("GLOVE_KEY") == "mesh" ? ArmFit.Pipe.GloveLayer.DesignKey(gd, ge, bd, be, texList) : ArmFit.Pipe.GloveLayer.TextureKey(texList);
            rows.Add((c, l, b, folder, ydd, texs, key)); clothOf[(c, l)] = cloth;
            if (dry) Console.WriteLine($"{c}:{l} base {b}: cloth {cloth} skin {skin} key {key}");
        }
        var designs = rows.Select(r => r.key).Distinct().ToList();
        Console.WriteLine($"{rows.Count} gloves, {designs.Count} designs");
        if (dry) break;
        foreach (var f in Directory.GetFiles(inDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(inDir, f); if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"\^uppr_", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;   // the old glove arm models
            var t = Path.Combine(work, rel); if (j.Resumed && File.Exists(t)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(t)); SafeFile.Copy(f, t);
        }
        var stream = Path.Combine(work, "stream");
        var built = j.Done("design");
        var colls = Directory.GetFiles(stream, "*.ymt").Select(f => Path.GetFileNameWithoutExtension(f).Replace(ped + "_", "")).OrderBy(x => x).ToList();
        var texCounts = colls.ToDictionary(c => c, c => new List<int>()); var where = new Dictionary<string, (string coll, int i, int nt)>(); var keeps = new HashSet<string>();
        int half = (designs.Count + colls.Count - 1) / colls.Count, done = 0;
        var locked = layoutAt > 0 ? ArmFit.Pipe.Layout.Load(args[layoutAt + 1]) : null;
        var slots = new ArmFit.Pipe.FitSlots(locked, who, "glove", 10, Path.GetFileName(inDir.TrimEnd('\\', '/')), n => throw new Exception("the shirt collections have no room for another glove"), 255, colls);
        string GloveId(string key) => ArmFit.Pipe.FitSlots.Id("glove", "design", key, key);
        var known = slots.Known(designs.Select(d => (GloveId(d), new[] { d })));
        foreach (var lost in slots.Names.Except(colls, StringComparer.OrdinalIgnoreCase).Where(n => slots.Size(n) > 0)) throw new Exception($"the shirt resource has no collection {lost}, which holds gloves of the last export");
        // per design the cleanest version (least cloth left: no skin kept by mistake)
        foreach (var r in rows.OrderBy(r => r.key).ThenBy(r => clothOf[(r.c, r.l)]))
        {
            if (where.ContainsKey(r.key)) continue;
            bool has = known.TryGetValue(GloveId(r.key), out var was);
            var (coll, i) = has ? (was.place.Collection, was.place.Index) : slots.Locked ? slots.Next() : (colls[Math.Min(colls.Count - 1, done / half)], texCounts[colls[Math.Min(colls.Count - 1, done / half)]].Count);
            var sb = $"{ped}_{coll}";
            bool keepHands = false; string info = null;
            Pause.Point();
            if (built.TryGetValue(r.key, out var was2) && was2.Text[0] == coll && was2.N[0] == i)
            {
                info = was2.Text[1]; keepHands = was2.N[1] == 1;
                if (was2.N[2] == 1) { Console.WriteLine($"design skipped: {r.c}:{r.l}: {info}"); where[r.key] = ("", -1, 0); continue; }
            }
            else
            {
                var (gd, ge) = g.Load(r.folder, r.ydd); var (bd, be) = BaseArm(r.b);
                CodeWalker.GameFiles.Texture Tx(string folder, string file) { var (td0, te0) = g.Load(folder, file); var yt = new CodeWalker.GameFiles.YtdFile(); yt.Load(td0, te0); return yt.TextureDict?.Textures?.data_items?.FirstOrDefault(); }
                var gTex = Tx(r.folder, r.texs[0].f);
                var skinFile = g.Files(Folder("")).FirstOrDefault(f => f.StartsWith($"uppr_diff_{r.b:000}_a_", StringComparison.OrdinalIgnoreCase)) ?? g.Files(Folder("")).First(f => f.StartsWith("uppr_diff_000_a_", StringComparison.OrdinalIgnoreCase));
                // GLOVE_V2=1 (women: always, unless 0): the glove's whole hand, for arms without hands (the arm swap); else the flush layer
                bool v2 = (Environment.GetEnvironmentVariable("GLOVE_V2") ?? (who == 'f' ? "1" : "")) == "1";
                var bytes = v2 ? ArmFit.Pipe.GloveLayer2.Build(gd, ge, bd, be, ArmFit.Pipe.Nd.Env("GLOVE_CUT", 0.008), out info, gTex, Tx(Folder(""), skinFile)) : null;
                if (!v2) bytes = ArmFit.Pipe.GloveLayer.BuildChecked(gd, ge, bd, be, (float)ArmFit.Pipe.Nd.Env("GLOVE_PUFF", 0.001), out info, gTex, Tx(Folder(""), skinFile));
                else keepHands = ArmFit.Pipe.GloveLayer2.OneHand;
                var entry = new ArmFit.Pipe.Journal.Entry { Id = r.key, N = new long[] { i, keepHands ? 1 : 0, bytes == null ? 1 : 0 }, Text = new[] { coll, info, $"{r.c}:{r.l}" } };
                if (bytes == null) { j.Record("design", entry); Console.WriteLine($"design skipped: {r.c}:{r.l}: {info}"); where[r.key] = ("", -1, 0); continue; }
                var written = new List<string> { Path.Combine(stream, $"{sb}^decl_{i:000}_u.ydd") };
                SafeFile.WriteAllBytes(written[0], bytes);
                foreach (var (f, m) in r.texs)
                {
                    var (td, te) = g.Load(r.folder, f);
                    var raw = te is CodeWalker.GameFiles.RpfResourceFileEntry re ? CodeWalker.GameFiles.ResourceBuilder.AddResourceHeader(re, CodeWalker.GameFiles.ResourceBuilder.Compress(td)) : td;
                    written.Add(Path.Combine(stream, $"{sb}^decl_diff_{i:000}_{m.Groups[1].Value.ToLowerInvariant()}_uni.ytd"));
                    SafeFile.WriteAllBytes(written[^1], raw);
                }
                foreach (var w in written) ArmFit.Pipe.Journal.Durable(w);
                j.Record("design", entry);
            }
            int nt = r.texs.Select(x => x.m.Groups[1].Value.ToLowerInvariant()).Distinct().Count();
            slots.At(GloveId(r.key), coll, i, new[] { r.key });
            while (texCounts[coll].Count <= i) texCounts[coll].Add(1);
            texCounts[coll][i] = nt; where[r.key] = (coll, i, nt); if (keepHands) keeps.Add(r.key); done++;
            Console.WriteLine($"design {done}: {r.c}:{r.l} -> {coll} decl {i}: {info}, {nt} colours");
        }
        foreach (var coll in colls)
        {
            var sb = $"{ped}_{coll}";
            while (texCounts[coll].Count < slots.Size(coll)) texCounts[coll].Add(1);
            for (int i = 0; i < texCounts[coll].Count; i++)
            {
                var ydd = Path.Combine(stream, $"{sb}^decl_{i:000}_u.ydd"); if (File.Exists(ydd)) continue;
                SafeFile.WriteAllBytes(ydd, ArmFit.Pipe.EmptyModel.Ydd($"decl_{i:000}")); SafeFile.WriteAllBytes(Path.Combine(stream, $"{sb}^decl_diff_{i:000}_a_uni.ytd"), ArmFit.Pipe.EmptyModel.Ytd());
            }
            int nAccs = Directory.GetFiles(stream, $"{sb}^accs_*_u.ydd").Length;
            SafeFile.WriteAllBytes(Path.Combine(stream, $"{sb}.ymt"), ArmFit.Pipe.YmtWriter.Collection(args[3], coll, (8, Enumerable.Repeat(2, nAccs).ToArray(), 'u', "uni"), (10, texCounts[coll].ToArray(), 'u', "uni")));
            Console.WriteLine($"{coll}: {nAccs} undershirts, {texCounts[coll].Count} glove layers");
        }
        if (layoutAt > 0) { var fit = new ArmFit.Pipe.FitPart(); fit.Take(slots.Part()); new ArmFit.Pipe.Layout { Fit = fit }.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[6])), "layout.json")); }
        var dIdx = designs.Select((k, n) => (k, n)).ToDictionary(x => x.k, x => x.n);
        SafeFile.WriteAllText(args[6], System.Text.Json.JsonSerializer.Serialize(rows.Where(r => where[r.key].i >= 0).Select(r => new Dictionary<string, object> { ["c"] = r.c, ["l"] = r.l, ["coll"] = where[r.key].coll, ["i"] = where[r.key].i, ["tex"] = where[r.key].nt, ["d"] = dIdx[r.key], ["b"] = r.b, ["keepHands"] = keeps.Contains(r.key) })));
        j.Swap(work, outDir);
        break;
    }
    case "handdiff":
    {
        // handdiff <gta folder> <ref style> <arm.ydd|style number ...> : how far each arm's hand (vertices mostly on hand and
        // finger bones) lies from the reference Rockstar arm's hand: median, 95th percentile and maximum distance in mm
        var g = ArmFit.Pipe.GameFiles.Open(args[1]);
        var baseF = g.Folders().First(f => f.Equals("mp_m_freemode_01", StringComparison.OrdinalIgnoreCase));
        (byte[], CodeWalker.GameFiles.RpfFileEntry) Get(string a) => int.TryParse(a, out var st) ? g.Load(baseF, $"uppr_{st:000}_r.ydd") : ArmFit.Pipe.Studio.ReadResource(a);
        // weights per hand vertex (bone id -> weight), keyed by rounded position, for the weight comparison
        Dictionary<(int, int, int), Dictionary<int, int>> HandW(string a)
        {
            var (d, e) = Get(a); var y = new CodeWalker.GameFiles.YddFile(); y.Load(d, e); var r = new Dictionary<(int, int, int), Dictionary<int, int>>();
            foreach (var m in y.Drawables[0].DrawableModels.High) foreach (var gg in m.Geometries)
            {
                var vd = gg.VertexData; int st = vd.VertexStride; var ids = gg.BoneIds;
                int Off(int comp) { int[] Sz = { 0, 4, 4, 8, 2, 8, 12, 16, 4, 4, 4, 4, 4, 4, 4, 4 }; int o = 0; for (int c = 0; c < 16; c++) { if ((((uint)vd.Info.Flags) & (1u << c)) == 0) continue; if (c == comp) return o; o += Sz[(int)((((ulong)vd.Info.Types) >> (4 * c)) & 0xF)]; } return -1; }
                int wo = Off(1), io = Off(2); if (wo < 0 || io < 0) continue;
                for (int v = 0; v < vd.VertexCount; v++)
                {
                    var w = new Dictionary<int, int>(); double hw = 0;
                    for (int k = 0; k < 4; k++) { int li = vd.VertexBytes[v * st + io + k]; int b = ids != null && li < ids.Length ? ids[li] : li; int ww = vd.VertexBytes[v * st + wo + k]; if (ww == 0) continue; w[b] = w.GetValueOrDefault(b) + ww; if ((b >= 42 && b <= 64) || (b >= 71 && b <= 93)) hw += ww / 255.0; }
                    if (hw < 0.5) continue; var p = vd.GetVector3(v, 0); r[((int)MathF.Round(p.X * 2000), (int)MathF.Round(p.Y * 2000), (int)MathF.Round(p.Z * 2000))] = w;
                }
            }
            return r;
        }
        List<SharpDX.Vector3> Hand(string a)
        {
            var (d, e) = Get(a); var y = new CodeWalker.GameFiles.YddFile(); y.Load(d, e); var r = new List<SharpDX.Vector3>();
            foreach (var m in y.Drawables[0].DrawableModels.High) foreach (var gg in m.Geometries)
            {
                var vd = gg.VertexData; int st = vd.VertexStride; var ids = gg.BoneIds;
                int Off(int comp) { int[] Sz = { 0, 4, 4, 8, 2, 8, 12, 16, 4, 4, 4, 4, 4, 4, 4, 4 }; int o = 0; for (int c = 0; c < 16; c++) { if ((((uint)vd.Info.Flags) & (1u << c)) == 0) continue; if (c == comp) return o; o += Sz[(int)((((ulong)vd.Info.Types) >> (4 * c)) & 0xF)]; } return -1; }
                int wo = Off(1), io = Off(2); if (wo < 0 || io < 0) continue;
                for (int v = 0; v < vd.VertexCount; v++)
                {
                    double w = 0; for (int k = 0; k < 4; k++) { int li = vd.VertexBytes[v * st + io + k]; int b = ids != null && li < ids.Length ? ids[li] : li; if ((b >= 42 && b <= 64) || (b >= 71 && b <= 93)) w += vd.VertexBytes[v * st + wo + k] / 255.0; }
                    if (w >= 0.5) r.Add(vd.GetVector3(v, 0));
                }
            }
            return r;
        }
        var refH = Hand(args[2]); var refW = HandW(args[2]);
        if (Environment.GetEnvironmentVariable("HANDDIFF_WEIGHTS") == "1")
        {
            foreach (var a in args.Skip(3))
            {
                var hw = HandW(a); int same = 0, diff = 0, missing = 0; int worst = 0;
                foreach (var kv in hw)
                {
                    if (!refW.TryGetValue(kv.Key, out var rw)) { missing++; continue; }
                    int dsum = kv.Value.Keys.Union(rw.Keys).Sum(b => Math.Abs(kv.Value.GetValueOrDefault(b) - rw.GetValueOrDefault(b)));
                    if (dsum > 6) { diff++; worst = Math.Max(worst, dsum); } else same++;
                }
                Console.WriteLine($"{Path.GetFileName(a)}: hand verts {hw.Count}, same weights {same}, other weights {diff} (worst {worst}/510), not at a reference place {missing}");
            }
            break;
        }
        foreach (var a in args.Skip(3))
        {
            var h = Hand(a); if (h.Count == 0) { Console.WriteLine($"{a}: no hand"); continue; }
            var ds = h.Select(p => refH.Min(q => SharpDX.Vector3.Distance(p, q)) * 1000).OrderBy(x => x).ToList();
            Console.WriteLine($"{Path.GetFileName(a)}: {h.Count} hand verts, median {ds[ds.Count / 2]:F2} mm, p95 {ds[(int)(ds.Count * 0.95)]:F2}, max {ds[^1]:F2}");
        }
        break;
    }
    case "geoweights":
    {
        // geoweights <file.ydd> <out.csv> : high detail vertices as the picture renderer reads them: position, bone:weight
        using var w = new StreamWriter(args[2]);
        foreach (var g in ArmFit.Pipe.Studio.LoadYdd(args[1], null))
            for (int v = 0; v < g.P.Length / 3; v++)
                w.WriteLine($"{g.P[v * 3]:F4},{g.P[v * 3 + 1]:F4},{g.P[v * 3 + 2]:F4},{string.Join(" ", Enumerable.Range(0, 4).Where(i => g.BW[v * 4 + i] > 0).Select(i => $"{g.BI[v * 4 + i]}:{g.BW[v * 4 + i]}").OrderBy(x => x))}");
        break;
    }
    case "glovepose":
    {
        // glovepose <arm.ydd> <glove layer.ydd> : arm and glove skinned into each captured game pose (as the pictures are);
        // per pose the hand skin vertices that come through the glove (glove surface less than 0.2 mm above them)
        var sk = Skel.Load(Paths.Yft('m'));
        var posesFile = Environment.GetEnvironmentVariable("ARMFIT_POSES_CALM") ?? DataFolder.CalmPoses('m');
        var poses = sk.FromGameCapture(posesFile).poses;
        var armG = ArmFit.Pipe.Studio.LoadYdd(args[1], null); var glG = ArmFit.Pipe.Studio.LoadYdd(args[2], null);
        if (Environment.GetEnvironmentVariable("GLOVEPOSE_REWEIGHT") == "1")
        {
            // test: the glove's weights replaced by those of the nearest arm vertex (as GloveLayer means to write them)
            int changed = 0, same = 0;
            foreach (var g in glG) for (int v = 0; v < g.P.Length / 3; v++)
            {
                float best = 0.02f * 0.02f; ArmFit.Pipe.Geo bg = null; int bv = -1;
                foreach (var a in armG) for (int u = 0; u < a.P.Length / 3; u++) { float dx = a.P[u * 3] - g.P[v * 3], dy = a.P[u * 3 + 1] - g.P[v * 3 + 1], dz = a.P[u * 3 + 2] - g.P[v * 3 + 2], d = dx * dx + dy * dy + dz * dz; if (d < best) { best = d; bg = a; bv = u; } }
                if (bg == null) continue; bool eq = true;
                for (int q = 0; q < 4; q++) { if (g.BI[v * 4 + q] != bg.BI[bv * 4 + q] || g.BW[v * 4 + q] != bg.BW[bv * 4 + q]) eq = false; g.BI[v * 4 + q] = bg.BI[bv * 4 + q]; g.BW[v * 4 + q] = bg.BW[bv * 4 + q]; }
                if (eq) same++; else changed++;
            }
            Console.WriteLine($"reweighted: {changed} glove vertices had other weights than the nearest arm vertex, {same} the same");
        }
        static SharpDX.Vector3 Cl(SharpDX.Vector3 p, SharpDX.Vector3 a, SharpDX.Vector3 b, SharpDX.Vector3 c)
        {
            var ab = b - a; var ac = c - a; var ap = p - a; float d1 = SharpDX.Vector3.Dot(ab, ap), d2 = SharpDX.Vector3.Dot(ac, ap); if (d1 <= 0 && d2 <= 0) return a;
            var bp = p - b; float d3 = SharpDX.Vector3.Dot(ab, bp), d4 = SharpDX.Vector3.Dot(ac, bp); if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            var cp = p - c; float d5 = SharpDX.Vector3.Dot(ab, cp), d6 = SharpDX.Vector3.Dot(ac, cp); if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4; if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float den = 1 / (va + vb + vc); return a + ab * (vb * den) + ac * (vc * den);
        }
        if (Environment.GetEnvironmentVariable("GLOVEPOSE_DUMP") is string gpd)
        {
            ArmFit.Pipe.Studio.Pose(glG, poses[0]);
            using var pw = new StreamWriter(gpd);
            foreach (var g in glG) for (int v = 0; v < g.P.Length / 3; v++) pw.WriteLine($"{g.P[v * 3]:F4},{g.P[v * 3 + 1]:F4},{g.P[v * 3 + 2]:F4},{g.PP[v * 3]:F5},{g.PP[v * 3 + 1]:F5},{g.PP[v * 3 + 2]:F5}");
            ArmFit.Pipe.Studio.Pose(armG, poses[0]);
            using var pa = new StreamWriter(gpd + ".arm.csv");
            foreach (var g in armG) for (int v = 0; v < g.P.Length / 3; v++) pa.WriteLine($"{g.P[v * 3]:F4},{g.P[v * 3 + 1]:F4},{g.P[v * 3 + 2]:F4},{g.PP[v * 3]:F5},{g.PP[v * 3 + 1]:F5},{g.PP[v * 3 + 2]:F5},{string.Join(" ", Enumerable.Range(0, 4).Where(i => g.BW[v * 4 + i] > 0).Select(i => $"{g.BI[v * 4 + i]}:{g.BW[v * 4 + i]}").OrderBy(x => x))}");
        }
        foreach (var pose in new[] { (ArmFit.Pose)null }.Concat(poses))
        {
            if (pose != null) { ArmFit.Pipe.Studio.Pose(armG, pose); ArmFit.Pipe.Studio.Pose(glG, pose); }
            SharpDX.Vector3 V(ArmFit.Pipe.Geo g, int v, bool n = false) { var a = pose == null ? (n ? g.N : g.P) : (n ? g.PN : g.PP); return new SharpDX.Vector3(a[v * 3], a[v * 3 + 1], a[v * 3 + 2]); }
            var tris = new List<(SharpDX.Vector3 a, SharpDX.Vector3 b, SharpDX.Vector3 c)>(); var triN = new List<SharpDX.Vector3>();
            foreach (var g in glG) for (int k = 0; k + 2 < g.T.Length; k += 3) { tris.Add((V(g, g.T[k]), V(g, g.T[k + 1]), V(g, g.T[k + 2]))); var tn = V(g, g.T[k], true) + V(g, g.T[k + 1], true) + V(g, g.T[k + 2], true); if (tn.LengthSquared() > 1e-12f) tn.Normalize(); triN.Add(tn); }
            bool facing = Environment.GetEnvironmentVariable("GLOVEPOSE_FACING") == "1";
            var grid = new Dictionary<(int, int, int), List<int>>(); (int, int, int) K(SharpDX.Vector3 p) => ((int)MathF.Floor(p.X / 0.01f), (int)MathF.Floor(p.Y / 0.01f), (int)MathF.Floor(p.Z / 0.01f));
            for (int t = 0; t < tris.Count; t++) { var k = K((tris[t].a + tris[t].b + tris[t].c) / 3f); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new(); l.Add(t); }
            int under = 0, poke = 0; float worst = 0; var worstAt = new Dictionary<int, int>();
            foreach (var g in armG) for (int v = 0; v < g.P.Length / 3; v++)
            {
                double hw = 0; for (int q = 0; q < 4; q++) { int b = g.BI[v * 4 + q]; if ((b >= 42 && b <= 64) || (b >= 71 && b <= 93)) hw += g.BW[v * 4 + q] / 255.0; }
                if (hw < 0.5) continue;
                var p = V(g, v); var nrm = V(g, v, true); nrm.Normalize(); var (x, y, z) = K(p);
                float best = 0.01f; SharpDX.Vector3 bc = default; bool any = false;
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                    if (grid.TryGetValue((x + i, y + j, z + k), out var l)) foreach (var t in l) { if (facing && triN[t] != SharpDX.Vector3.Zero && SharpDX.Vector3.Dot(triN[t], nrm) < 0.3f) continue; var cp = Cl(p, tris[t].a, tris[t].b, tris[t].c); float dd = SharpDX.Vector3.Distance(p, cp); if (dd < best) { best = dd; bc = cp; any = true; } }
                if (!any) continue; float h = SharpDX.Vector3.Dot(bc - p, nrm);
                if ((bc - p - nrm * h).Length() > 0.002f) continue; under++;
                if (h < 0.0002f) { poke++; worst = Math.Min(worst, h); int db = 0, bw = -1; for (int q = 0; q < 4; q++) if (g.BW[v * 4 + q] > bw) { bw = g.BW[v * 4 + q]; db = g.BI[v * 4 + q]; } worstAt[db] = worstAt.GetValueOrDefault(db) + 1; }
            }
            Console.WriteLine($"{pose?.Name ?? "rest"}: {under} hand skin vertices under the glove, {poke} through it (deepest {worst * 1000:F1} mm) bones {string.Join(",", worstAt.OrderByDescending(kv => kv.Value).Take(5).Select(kv => $"{kv.Key}:{kv.Value}"))}");
        }
        break;
    }
    case "glovecheck":
    {
        // glovecheck <gta folder> <base style> <glove layer.ydd> : rest pose, high detail. Every hand skin vertex of the
        // Rockstar arm that has glove within 1 cm: is it under the glove's surface (good) or through it (pokes)?
        var g = ArmFit.Pipe.GameFiles.Open(args[1]);
        var baseF = g.Folders().First(f => f.Equals("mp_m_freemode_01", StringComparison.OrdinalIgnoreCase));
        var (bd, be) = int.TryParse(args[2], out var bst) ? g.Load(baseF, $"uppr_{bst:000}_r.ydd") : ArmFit.Pipe.Studio.ReadResource(args[2]); var arm = new CodeWalker.GameFiles.YddFile(); arm.Load(bd, be);
        var (gd, ge2) = ArmFit.Pipe.Studio.ReadResource(args[3]); var gl = new CodeWalker.GameFiles.YddFile(); gl.Load(gd, ge2);
        var tris = new List<(SharpDX.Vector3 a, SharpDX.Vector3 b, SharpDX.Vector3 c)>();
        foreach (var m in gl.Drawables[0].DrawableModels.High) foreach (var gg in m.Geometries) { var ib = gg.IndexBuffer.Indices; for (int k = 0; k + 2 < ib.Length; k += 3) tris.Add((gg.VertexData.GetVector3(ib[k], 0), gg.VertexData.GetVector3(ib[k + 1], 0), gg.VertexData.GetVector3(ib[k + 2], 0))); }
        var grid = new Dictionary<(int, int, int), List<int>>(); (int, int, int) K(SharpDX.Vector3 p) => ((int)MathF.Floor(p.X / 0.01f), (int)MathF.Floor(p.Y / 0.01f), (int)MathF.Floor(p.Z / 0.01f));
        for (int t = 0; t < tris.Count; t++) { var k = K((tris[t].a + tris[t].b + tris[t].c) / 3f); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new(); l.Add(t); }
        static SharpDX.Vector3 Closest(SharpDX.Vector3 p, SharpDX.Vector3 a, SharpDX.Vector3 b, SharpDX.Vector3 c)
        {
            var ab = b - a; var ac = c - a; var ap = p - a; float d1 = SharpDX.Vector3.Dot(ab, ap), d2 = SharpDX.Vector3.Dot(ac, ap); if (d1 <= 0 && d2 <= 0) return a;
            var bp = p - b; float d3 = SharpDX.Vector3.Dot(ab, bp), d4 = SharpDX.Vector3.Dot(ac, bp); if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            var cp = p - c; float d5 = SharpDX.Vector3.Dot(ab, cp), d6 = SharpDX.Vector3.Dot(ac, cp); if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4; if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float den = 1 / (va + vb + vc); return a + ab * (vb * den) + ac * (vc * den);
        }
        int covered = 0, poke = 0, edge = 0; var hs = new List<float>();
        foreach (var m in arm.Drawables[0].DrawableModels.High) foreach (var gg in m.Geometries)
        {
            var vd = gg.VertexData; if ((((uint)vd.Info.Flags) & (1u << 3)) == 0) continue;
            for (int v = 0; v < vd.VertexCount; v++)
            {
                var p = vd.GetVector3(v, 0); var nrm = vd.GetVector3(v, 3); nrm.Normalize(); var (x, y, z) = K(p);
                float best = 0.01f; SharpDX.Vector3 bc = default; bool any = false; int bt = -1;
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                    if (grid.TryGetValue((x + i, y + j, z + k), out var l)) foreach (var t in l) { var cp = Closest(p, tris[t].a, tris[t].b, tris[t].c); float d = SharpDX.Vector3.Distance(p, cp); if (d < best) { best = d; bc = cp; any = true; bt = t; } }
                if (!any) continue; covered++;
                // along the glove's surface normal (facing the skin's way), as GloveLayer measures it
                var nt = SharpDX.Vector3.Cross(tris[bt].b - tris[bt].a, tris[bt].c - tris[bt].a); if (nt.LengthSquared() < 1e-14f) { edge++; continue; }
                nt.Normalize(); if (SharpDX.Vector3.Dot(nt, nrm) < 0) nt = -nt; nrm = nt;
                float h = SharpDX.Vector3.Dot(bc - p, nrm);
                // beside an opening's edge (cuff, fingerless tips), not under the glove: the nearest glove is off to the side
                if ((bc - p - nrm * h).Length() > 0.002f) { edge++; continue; }
                hs.Add(h * 1000); if (h < 0.0002f) poke++;
            }
        }
        hs.Sort();
        Console.WriteLine($"{covered - edge} skin vertices under glove ({edge} beside an edge), {poke} through it (glove less than 0.2 mm above); glove height over skin mm: p1 {hs[hs.Count / 100]:F2}, p5 {hs[hs.Count / 20]:F2}, median {hs[hs.Count / 2]:F2}, p95 {hs[hs.Count * 95 / 100]:F2}");
        break;
    }
    case "glovelayerone":
    {
        LoadWornOver(args[1]);
        // glovelayerone <gta folder> <collection lower, "" = base> <local> <base arm style> <out.ydd> : one glove layer (test)
        var g = ArmFit.Pipe.GameFiles.Open(args[1]);
        var folders = g.Folders().ToDictionary(f => f.ToLowerInvariant(), f => f);
        string F(string c) => folders[c == "" ? "mp_m_freemode_01" : "mp_m_freemode_01_" + c];
        int l = int.Parse(args[3]), b = int.Parse(args[4]);
        var files = g.Files(F(args[2])).ToList();
        string ydd = files.First(f => f.Equals($"uppr_{l:000}_r.ydd", StringComparison.OrdinalIgnoreCase) || f.Equals($"uppr_{l:000}_u.ydd", StringComparison.OrdinalIgnoreCase));
        var (gd, ge) = g.Load(F(args[2]), ydd);
        if (b < 0)
        {
            // -1: the Rockstar arm the glove was made on (least cloth left), as glovelayer picks it
            int best = int.MaxValue;
            for (int bb = 0; bb < 16; bb++)
            {
                if (!g.Files(F("")).Any(f => f.Equals($"uppr_{bb:000}_r.ydd", StringComparison.OrdinalIgnoreCase))) continue;
                var (bd0, be0) = g.Load(F(""), $"uppr_{bb:000}_r.ydd"); var (_, cl, _) = ArmFit.Pipe.GloveLayer.Scan(gd, ge, bd0, be0);
                if (cl < best) { best = cl; b = bb; }
            }
            Console.WriteLine($"base {b}, cloth {best}");
        }
        var (bd, be) = g.Load(F(""), $"uppr_{b:000}_r.ydd");
        CodeWalker.GameFiles.Texture Tx1(string folder, string file) { var (td0, te0) = g.Load(folder, file); var yt = new CodeWalker.GameFiles.YtdFile(); yt.Load(td0, te0); return yt.TextureDict?.Textures?.data_items?.FirstOrDefault(); }
        var gtf = files.First(f => f.StartsWith($"uppr_diff_{l:000}_a_", StringComparison.OrdinalIgnoreCase));
        var stf = g.Files(F("")).First(f => f.StartsWith($"uppr_diff_{b:000}_a_", StringComparison.OrdinalIgnoreCase));
        var outB = ArmFit.Pipe.GloveLayer.BuildChecked(gd, ge, bd, be, (float)ArmFit.Pipe.Nd.Env("GLOVE_PUFF", 0.001), out var info, Tx1(F(args[2]), gtf), Tx1(F(""), stf));
        if (outB != null) SafeFile.WriteAllBytes(args[5], outB);
        Console.WriteLine($"{args[5]}: {info}");
        break;
    }
    case "armnearest":
    {
        // armnearest <stream dir> <files.json: names to place> <out.json> : for each named arm, the closest other arm with the
        // same vertices (not in the list): triangles one has and the other lacks, and the largest vertex distance (mm)
        var all = Directory.GetFiles(args[1], "*^uppr_*.ydd").ToList();
        var want = System.Text.Json.JsonSerializer.Deserialize<List<string>>(File.ReadAllText(args[2])).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ms = new System.Collections.Concurrent.ConcurrentDictionary<string, SkinMesh>();
        Parallel.ForEach(all, new ParallelOptions { MaxDegreeOfParallelism = 6 }, f => { try { ms[Path.GetFileName(f)] = SkinMesh.Load(f); } catch { } });
        HashSet<(int, int, int)> Tris(SkinMesh m) { var h = new HashSet<(int, int, int)>(); for (int t = 0; t + 2 < m.Tri.Length; t += 3) { var x = new[] { m.Tri[t], m.Tri[t + 1], m.Tri[t + 2] }; Array.Sort(x); h.Add((x[0], x[1], x[2])); } return h; }
        var tris = ms.ToDictionary(kv => kv.Key, kv => Tris(kv.Value));
        var res = new System.Collections.Concurrent.ConcurrentDictionary<string, object>();
        Parallel.ForEach(want.Where(ms.ContainsKey), new ParallelOptions { MaxDegreeOfParallelism = 6 }, w =>
        {
            var m = ms[w]; var tw = tris[w]; (string n, int diff, double mm) best = (null, int.MaxValue, 0);
            foreach (var (n, q) in ms)
            {
                if (want.Contains(n) || q.VertexCount != m.VertexCount) continue;
                int diff = tw.Count(x => !tris[n].Contains(x)) + tris[n].Count(x => !tw.Contains(x));
                if (diff > best.diff) continue;
                double worst = 0; for (int v = 0; v < m.VertexCount; v++) { double dx = m.P[v * 3] - q.P[v * 3], dy = m.P[v * 3 + 1] - q.P[v * 3 + 1], dz = m.P[v * 3 + 2] - q.P[v * 3 + 2]; worst = Math.Max(worst, Math.Sqrt(dx * dx + dy * dy + dz * dz)); }
                if (diff < best.diff || worst * 1000 < best.mm) best = (n, diff, worst * 1000);
            }
            res[w] = new { to = best.n, diff = best.diff, mm = Math.Round(best.mm, 1), tris = tw.Count };
        });
        SafeFile.WriteAllText(args[3], System.Text.Json.JsonSerializer.Serialize(res));
        foreach (var (k, v) in res.OrderBy(x => x.Key)) Console.WriteLine($"{k}: {System.Text.Json.JsonSerializer.Serialize(v)}");
        break;
    }
    case "armcluster":
    {
        // armcluster <stream dir> <tolerance mm> <out.json> : arms with the same triangles whose every vertex lies within the
        // tolerance of one kept arm share it (handless copies of thin arms differ by a millimetre or two)
        double tol = double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) / 1000.0;
        var files = Directory.GetFiles(args[1], "*^uppr_*.ydd").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        var meshes = new System.Collections.Concurrent.ConcurrentDictionary<string, SkinMesh>();
        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 6 }, f => { try { meshes[f] = SkinMesh.Load(f); } catch { } });
        string TopoKey(SkinMesh m) { var t = m.Tri.ToArray(); var h = System.Security.Cryptography.SHA1.HashData(t.SelectMany(BitConverter.GetBytes).ToArray()); return m.VertexCount + ":" + Convert.ToHexString(h)[..16]; }
        var reps = new Dictionary<string, List<string>>(); var map = new Dictionary<string, string>();
        foreach (var f in files.Where(meshes.ContainsKey))
        {
            var m = meshes[f]; var k = TopoKey(m); if (!reps.TryGetValue(k, out var list)) reps[k] = list = new();
            string hit = null;
            foreach (var r in list)
            {
                var q = meshes[r]; double worst = 0;
                for (int v = 0; v < m.VertexCount && worst <= tol; v++) { double dx = m.P[v * 3] - q.P[v * 3], dy = m.P[v * 3 + 1] - q.P[v * 3 + 1], dz = m.P[v * 3 + 2] - q.P[v * 3 + 2]; worst = Math.Max(worst, Math.Sqrt(dx * dx + dy * dy + dz * dz)); }
                if (worst <= tol) { hit = r; break; }
            }
            if (hit == null) { list.Add(f); hit = f; }
            map[Path.GetFileName(f)] = Path.GetFileName(hit);
        }
        SafeFile.WriteAllText(args[3], System.Text.Json.JsonSerializer.Serialize(map));
        Console.WriteLine($"{map.Count} arms -> {map.Values.Distinct().Count()} at {args[2]} mm");
        break;
    }
    case "glovetops":
    {
        // glovetops <ydd...> : per glove model, the height of its top edge above the wrist joint (lowest and highest point
        // of its top rim on both hands, cm) and its lowest point
        foreach (var f in args.Skip(1))
        {
            var (gd, ge) = ArmFit.Pipe.Studio.ReadResource(f); var y = new CodeWalker.GameFiles.YddFile(); y.Load(gd, ge);
            var hs = new List<double>();
            foreach (var m in y.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries)
                for (int v = 0; v < g.VertexData.VertexCount; v++) { var h = ArmFit.Pipe.WristCut.Height(g.VertexData.GetVector3(v, 0)); if (!double.IsNaN(h)) hs.Add(h); }
            hs.Sort();
            Console.WriteLine($"{Path.GetFileName(f)}: top {hs[^1] * 100:F1} cm, 99% {hs[(int)(hs.Count * 0.99)] * 100:F1} cm, bottom {hs[0] * 100:F1} cm");
            // the rim in 16 directions around each forearm: the highest point in each (cm); the lowest of these is where
            // an arm cut must stay under
            var rim = new double[2, 16]; for (int sd = 0; sd < 2; sd++) for (int k = 0; k < 16; k++) rim[sd, k] = double.NaN;
            foreach (var m in y.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries)
                for (int v = 0; v < g.VertexData.VertexCount; v++)
                {
                    var (sd, h, dir) = ArmFit.Pipe.WristCut.Where(g.VertexData.GetVector3(v, 0)); if (sd < 0 || h > 0.12) continue;
                    int k = (int)(dir * 16) % 16; if (double.IsNaN(rim[sd, k]) || h > rim[sd, k]) rim[sd, k] = h;
                }
            var fing = new int[2];
            foreach (var m in y.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries)
                for (int t = 0; t + 2 < g.IndexBuffer.Indices.Length; t += 3)
                {
                    var c = (g.VertexData.GetVector3(g.IndexBuffer.Indices[t], 0) + g.VertexData.GetVector3(g.IndexBuffer.Indices[t + 1], 0) + g.VertexData.GetVector3(g.IndexBuffer.Indices[t + 2], 0)) / 3f;
                    var (sd, h, _) = ArmFit.Pipe.WristCut.Where(c); if (sd >= 0 && h < -0.04) fing[sd]++;
                }
            Console.WriteLine($"  triangles 4 cm or more below the wrist: L {fing[0]}, R {fing[1]}");
            for (int sd = 0; sd < 2; sd++)
                Console.WriteLine($"  {(sd == 0 ? "L" : "R")} rim: " + string.Join(" ", Enumerable.Range(0, 16).Select(k => double.IsNaN(rim[sd, k]) ? "-" : (rim[sd, k] * 100).ToString("F1"))));
        }
        break;
    }
    case "fitarm":
    {
        // fitarm <arm.ydd> <top.ydd> <out.ydd> [clear 0.004] : the arm at its own size, with the skin the top covers moved in
        // until the cloth is `clear` metres over it in the rest pose and every captured calm pose (ARMFIT_POSES_CALM)
        double clear = args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 0.004;
        var skel = Skel.Load(Paths.Yft('m'));
        var posesFile = Environment.GetEnvironmentVariable("ARMFIT_POSES_CALM") ?? DataFolder.CalmPoses('m');
        var poses = File.Exists(posesFile) ? skel.FromGameCapture(posesFile).poses : new List<Pose>();
        var (moved, most) = ArmFit.Pipe.FitArm.Make(args[1], args[2], args[3], clear, poses);
        Console.WriteLine($"{Path.GetFileName(args[3])}: {moved} skin vertices moved under the cloth (most {most * 1000:F1} mm) over {poses.Count + 1} poses");
        break;
    }
    case "shapecmp":
    {
        // shapecmp <a.ydd> <b.ydd> : high-detail vertex counts, boxes (cm) and how much of their 1 cm and 2 cm cells overlap
        (int n, HashSet<(int, int, int)> v1, HashSet<(int, int, int)> v2, float[] box) Read(string f)
        {
            var (d, e) = ArmFit.Pipe.Studio.ReadResource(f); var y = new CodeWalker.GameFiles.YddFile(); y.Load(d, e);
            var a1 = new HashSet<(int, int, int)>(); var a2 = new HashSet<(int, int, int)>(); int n = 0; var bx = new[] { 1e9f, 1e9f, 1e9f, -1e9f, -1e9f, -1e9f };
            foreach (var m in y.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries)
                for (int v = 0; v < g.VertexData.VertexCount; v++)
                {
                    var q = g.VertexData.GetVector3(v, 0); n++;
                    a1.Add(((int)MathF.Floor(q.X * 100), (int)MathF.Floor(q.Y * 100), (int)MathF.Floor(q.Z * 100)));
                    a2.Add(((int)MathF.Floor(q.X * 50), (int)MathF.Floor(q.Y * 50), (int)MathF.Floor(q.Z * 50)));
                    bx[0] = Math.Min(bx[0], q.X); bx[1] = Math.Min(bx[1], q.Y); bx[2] = Math.Min(bx[2], q.Z); bx[3] = Math.Max(bx[3], q.X); bx[4] = Math.Max(bx[4], q.Y); bx[5] = Math.Max(bx[5], q.Z);
                }
            return (n, a1, a2, bx);
        }
        static double J(HashSet<(int, int, int)> a, HashSet<(int, int, int)> b) { int i = a.Count(b.Contains); return (double)i / (a.Count + b.Count - i); }
        var A = Read(args[1]); var B = Read(args[2]);
        Console.WriteLine($"vertices {A.n} / {B.n}; 1 cm overlap {J(A.v1, B.v1):F3}; 2 cm overlap {J(A.v2, B.v2):F3}");
        Console.WriteLine("box a " + string.Join(" ", A.box.Select(x => (x * 100).ToString("F1"))) + " | b " + string.Join(" ", B.box.Select(x => (x * 100).ToString("F1"))));
        break;
    }
    case "gloveskin":
    {
        // gloveskin <glove layer.ydd> <arm.ydd> : bind pose, high detail: glove vertices the arm's skin rises above (skin
        // through the glove), by height above the wrist (cm bands) and the deepest (mm)
        var (gd, ge) = ArmFit.Pipe.Studio.ReadResource(args[1]); var gy = new CodeWalker.GameFiles.YddFile(); gy.Load(gd, ge);
        var (ad, ae) = ArmFit.Pipe.Studio.ReadResource(args[2]); var ay = new CodeWalker.GameFiles.YddFile(); ay.Load(ad, ae);
        var field = new ArmFit.Pipe.SkinRays(new[] { ay });
        var bands = new SortedDictionary<int, (int n, int bad, float deep)>();
        foreach (var m in gy.Drawables[0].DrawableModels.High) foreach (var g in m.Geometries)
        {
            var vd = g.VertexData; var used = new bool[vd.VertexCount]; foreach (var ix in g.IndexBuffer.Indices) used[ix] = true;
            for (int v = 0; v < vd.VertexCount; v++)
            {
                if (!used[v]) continue;
                var p = vd.GetVector3(v, 0); var n = vd.GetVector3(v, 3); if (n.LengthSquared() < 1e-6f) continue; n.Normalize();
                var h = ArmFit.Pipe.WristCut.Height(p); int band = double.IsNaN(h) ? 99 : (int)Math.Floor(h * 100 / 5) * 5;
                float up = field.Out(p, n, 0, 0.03f);
                var b0 = bands.GetValueOrDefault(band); b0.n++; if (up > 0) { b0.bad++; b0.deep = Math.Max(b0.deep, up); } bands[band] = b0;
            }
        }
        foreach (var (k, v) in bands) Console.WriteLine($"{(k == 99 ? "far" : k + " cm")}: {v.n} vertices, {v.bad} under the skin, deepest {v.deep * 1000:F1} mm");
        break;
    }
    case "handlesspack": Environment.ExitCode = ArmFit.Pipe.Handless.Pack(args); break;
    case "handless":
    {
        // handless <arm.ydd> <out.ydd> [cut -0.015] [inset 0.0025] : the arm without its hands (worn while a glove is on)
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var (hd, hk) = ArmFit.Pipe.Handless.Make(args[1], args[2], args.Length > 3 ? double.Parse(args[3], inv) : ArmFit.Pipe.WristCut.ArmEnd, args.Length > 4 ? double.Parse(args[4], inv) : 0.0025);
        Console.WriteLine($"{Path.GetFileName(args[2])}: {hd} hand triangles dropped, {hk} kept");
        break;
    }
    case "reshade":
    {
        // reshade <gta folder> <in.ydd> <out.ydd> [game top, default jbib_001_u.ydd] : body shaders (ped_wrinkle*: wrinkle maps and
        // the fat / snow effect, made for Rockstar's torso slot) on a clothing item become Rockstar's clothing shader "ped",
        // copied from a game top, with the item's own diffuse, normal and spec textures; the wrinkle textures leave the
        // file. One top wore ped_wrinkle_enveff and showed a glittering band in game.
        // CodeWalker writes a shader name it does not know as a bare hash
        foreach (var sn in new[] { "ped", "ped_default", "ped_wrinkle", "ped_wrinkle_cs", "ped_wrinkle_enveff", "ped_wrinkle_cloth", "ped_wrinkle_cloth_enveff", "ped_enveff", "ped_cloth", "ped_cloth_enveff", "ped_default_enveff" })
        { CodeWalker.GameFiles.JenkIndex.Ensure(sn); CodeWalker.GameFiles.JenkIndex.Ensure(sn + ".sps"); }
        if (args[2] == "--scan")
        {
            // reshade <gta> --scan <folder> : every model with a body shader, except arms (uppr), where it belongs
            var bodyShaders = new HashSet<uint>(new[] { "ped_wrinkle", "ped_wrinkle_cs", "ped_wrinkle_enveff", "ped_wrinkle_cloth", "ped_wrinkle_cloth_enveff" }.Select(CodeWalker.GameFiles.JenkHash.GenHash));
            var scan = Directory.GetFiles(args[3], "*.ydd", SearchOption.AllDirectories).Where(f => !Path.GetFileName(f).Contains("^uppr_", StringComparison.OrdinalIgnoreCase)).ToList();
            var hits = new System.Collections.Concurrent.ConcurrentBag<string>();
            Parallel.ForEach(scan, new ParallelOptions { MaxDegreeOfParallelism = 6 }, f =>
            {
                try
                {
                    var (sd, se) = ArmFit.Pipe.Studio.ReadResource(f); var sy = new CodeWalker.GameFiles.YddFile(); sy.Load(sd, se);
                    if ((sy.Drawables ?? Array.Empty<CodeWalker.GameFiles.Drawable>()).Any(dr => (dr?.ShaderGroup?.Shaders?.data_items ?? Array.Empty<CodeWalker.GameFiles.ShaderFX>()).Any(s => bodyShaders.Contains(s.Name.Hash)))) hits.Add(f);
                }
                catch { }
            });
            foreach (var h in hits.OrderBy(x => x)) Console.WriteLine("body shader: " + h);
            Console.WriteLine($"{hits.Count} of {scan.Count} models use a body shader");
            break;
        }
        var gf = ArmFit.Pipe.GameFiles.Open(args[1]);
        var (td, te) = gf.Load("mp_m_freemode_01", args.Length > 4 ? args[4] : "jbib_001_u.ydd");
        var ty = new CodeWalker.GameFiles.YddFile(); ty.Load(td, te);
        var (rd, re) = ArmFit.Pipe.Studio.ReadResource(args[2]); var ry = new CodeWalker.GameFiles.YddFile(); ry.Load(rd, re);
        var tmp = Path.Combine(Path.GetTempPath(), "purefx-reshade-" + Guid.NewGuid().ToString("N")); var tmpT = tmp + "_t";
        Directory.CreateDirectory(tmp); Directory.CreateDirectory(tmpT);
        try
        {
            var x = new System.Xml.XmlDocument(); x.LoadXml(CodeWalker.GameFiles.YddXml.GetXml(ry, tmp));
            var tx = new System.Xml.XmlDocument(); tx.LoadXml(CodeWalker.GameFiles.YddXml.GetXml(ty, tmpT));
            var tpl = tx.SelectNodes("//Shaders/Item").OfType<System.Xml.XmlElement>().First(s => s["Name"].InnerText.Trim() == "ped");
            int n = 0; var dropTex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sh in x.SelectNodes("//Shaders/Item").OfType<System.Xml.XmlElement>().ToList())
            {
                if (!sh["Name"].InnerText.Trim().StartsWith("ped_wrinkle", StringComparison.OrdinalIgnoreCase)) continue;
                string TexOf(string p) => sh.SelectNodes("Parameters/Item").OfType<System.Xml.XmlElement>().FirstOrDefault(q => q.GetAttribute("name").Equals(p, StringComparison.OrdinalIgnoreCase))?["Name"]?.InnerText;
                var keep = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["DiffuseSampler"] = TexOf("DiffuseSampler"), ["BumpSampler"] = TexOf("BumpSampler"), ["SpecSampler"] = TexOf("SpecSampler"), ["VolumeSampler"] = TexOf("VolumeSampler") };
                foreach (var p in sh.SelectNodes("Parameters/Item").OfType<System.Xml.XmlElement>().Where(q => q.GetAttribute("type") == "Texture"))
                { var nm = p["Name"]?.InnerText; if (!string.IsNullOrEmpty(nm) && !keep.Values.Contains(nm, StringComparer.OrdinalIgnoreCase)) dropTex.Add(nm); }
                var ns = (System.Xml.XmlElement)x.ImportNode(tpl, true);
                foreach (var p in ns.SelectNodes("Parameters/Item").OfType<System.Xml.XmlElement>().Where(q => q.GetAttribute("type") == "Texture"))
                    if (keep.TryGetValue(p.GetAttribute("name"), out var v) && v != null && p["Name"] != null) p["Name"].InnerText = v;
                sh.ParentNode.ReplaceChild(ns, sh); n++;
            }
            var used = new HashSet<string>(x.SelectNodes("//Shaders/Item/Parameters/Item/Name").OfType<System.Xml.XmlElement>().Select(q => q.InnerText), StringComparer.OrdinalIgnoreCase);
            int dropped = 0;
            foreach (var t in x.SelectNodes("//TextureDictionary/Item").OfType<System.Xml.XmlElement>().ToList())
                if (dropTex.Contains(t["Name"].InnerText) && !used.Contains(t["Name"].InnerText)) { t.ParentNode.RemoveChild(t); dropped++; }
            var outBytes = CodeWalker.GameFiles.XmlYdd.GetYdd(x.OuterXml, tmp).Save();
            SafeFile.WriteAllBytes(args[3], outBytes);
            Console.WriteLine($"{Path.GetFileName(args[2])}: {n} body shader(s) -> ped, {dropped} wrinkle textures dropped; memory {ArmFit.Pipe.Rsc.Memory(File.ReadAllBytes(args[2])) / 1048576.0:F1} -> {ArmFit.Pipe.Rsc.Memory(outBytes) / 1048576.0:F1} MiB");
        }
        finally { try { Directory.Delete(tmp, true); Directory.Delete(tmpT, true); } catch { } }
        break;
    }
    case "shaderinfo":
    {
        // shaderinfo <gta folder> <game folder> <file name> | shaderinfo - <file.ydd> : each shader's name, render bucket and parameters
        CodeWalker.GameFiles.YddFile y = new();
        if (args[1] == "-") { var (d, e) = ArmFit.Pipe.Studio.ReadResource(args[2]); y.Load(d, e); }
        else { var g = ArmFit.Pipe.GameFiles.Open(args[1]); var f = g.Folders().First(x => x.Equals(args[2], StringComparison.OrdinalIgnoreCase)); var (d, e) = g.Load(f, args[3]); y.Load(d, e); }
        foreach (var dr in y.Drawables)
            foreach (var sh in dr.ShaderGroup?.Shaders?.data_items ?? Array.Empty<CodeWalker.GameFiles.ShaderFX>())
            {
                Console.WriteLine($"shader {sh.Name} file {sh.FileName} bucket {sh.RenderBucket}");
                foreach (var p in sh.ParametersList?.Parameters ?? Array.Empty<CodeWalker.GameFiles.ShaderParameter>())
                    Console.WriteLine($"   {p.DataType} {(p.Data is CodeWalker.GameFiles.TextureBase tb ? "tex " + tb.Name : p.Data is SharpDX.Vector4 v4 ? v4.ToString() : p.Data?.GetType().Name)}");
                var names = sh.ParametersList?.Hashes; if (names != null) Console.WriteLine("   names " + string.Join(",", names.Select(h => h.ToString())));
            }
        break;
    }
    case "yddcompare":
    {
        // yddcompare <a.ydd> <b.ydd> : vertex layout and bone id lists of each high-detail part, to see if parts can be joined
        foreach (var f in args.Skip(1))
        {
            var (d, e) = ArmFit.Pipe.Studio.ReadResource(f); var y = new CodeWalker.GameFiles.YddFile(); y.Load(d, e);
            foreach (var m in y.Drawables[0].DrawableModels.High)
                foreach (var g in m.Geometries)
                    Console.WriteLine($"{Path.GetFileName(f)}: verts {g.VertexData.VertexCount} stride {g.VertexData.VertexStride} flags {g.VertexData.Info.Flags:X} types {g.VertexData.Info.Types:X} bones {g.BoneIdsCount} [{string.Join(",", (g.BoneIds ?? Array.Empty<ushort>()).Take(200))}] shader {m.ShaderMapping[0]}");
        }
        break;
    }
    case "sleevecut":
    {
        // sleevecut <skeleton.yft> <poses.json> <arm.ydd> <out.ydd> <top.ydd|top.bin>[+<shirt.ydd>]...|@<list.txt> (ARMFIT_FULLARM=<arm.ydd>: the arm the fit started from) : the arm without the skin deep inside the sleeves of all these tops
        var poses = Skel.Load(args[1]).FromGameCapture(args[2]).poses;
        var worn = args.Skip(5).SelectMany(f => f[0] == '@' ? File.ReadAllLines(f[1..]) : new[] { f }).ToList();
        ArmFit.Pipe.MeshBin Cloth(string f, bool solid) => f.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) ? ArmFit.Pipe.MeshBin.Load(f) : ArmFit.Pipe.MeshBin.Merge(f.Split('+').Select(x =>
        {
            var part = ArmFit.Pipe.FitArm.Joined(ArmFit.Pipe.Studio.LoadYdd(x, null)); return solid ? ArmFit.Pipe.SeeThrough.Solid(part, x, ArmFit.Pipe.SeeThrough.Textures(x)) ?? part : part;
        }).ToArray());
        var (dropped, of) = ArmFit.Pipe.SleeveCut.Make(args[3], args[4], worn.Select(f => Cloth(f, false)), poses,
            Environment.GetEnvironmentVariable("ARMFIT_FULLARM") is string fullArm ? ArmFit.Pipe.FitArm.Joined(ArmFit.Pipe.Studio.LoadYdd(fullArm, null)) : null, worn.Select(f => Cloth(f, true)).ToList());
        Console.WriteLine($"{Path.GetFileName(args[4])}: {dropped} of {of} triangles cut");
        break;
    }
    case "yddexport":
    {
        // yddexport <src.ydd> <arm.bin> <out.ydd> : writes a generated arm as a real GTA drawable. The source is the Rockstar
        // drawable the arm was made from (arm 15): same vertices in the same order, so only positions (pushed skin) and the
        // triangle lists (cut skin) change. The lower-detail model follows: each of its vertices takes the move of the nearest
        // high-detail vertex, and its triangles are kept only where that skin is kept.
        var srcBytes = Inspect.Res(args[1], out var entry);
        var y = new CodeWalker.GameFiles.YddFile(); y.Load(srcBytes, entry);
        var arm = WebExport.LoadMesh(args[2]);
        var src = SkinMesh.Load(args[1]);
        if (src.VertexCount != arm.VertexCount) { Console.WriteLine($"vertex count differs ({src.VertexCount} vs {arm.VertexCount}): not made from this drawable"); Environment.Exit(2); }
        var used = new bool[arm.VertexCount]; foreach (var t in arm.Tri) used[t] = true;
        var keepTri = new HashSet<(int, int, int)>();
        for (int t = 0; t < arm.TriCount; t++) { int a = arm.Tri[t * 3], b = arm.Tri[t * 3 + 1], c = arm.Tri[t * 3 + 2]; keepTri.Add((a, b, c)); }
        var dr = y.Drawables[0];
        int baseV = 0, kept = 0, total = 0;
        foreach (var model in dr.DrawableModels.High)
            foreach (var geo in model.Geometries)
            {
                var vd = geo.VertexData; int n = vd.VertexCount;
                for (int v = 0; v < n; v++)
                    vd.SetVector3(v, 0, new SharpDX.Vector3(arm.P[(baseV + v) * 3], arm.P[(baseV + v) * 3 + 1], arm.P[(baseV + v) * 3 + 2]));
                var ib = geo.IndexBuffer.Indices; var outIdx = new List<ushort>();
                for (int k = 0; k + 2 < ib.Length; k += 3)
                {
                    total++;
                    if (!keepTri.Contains((baseV + ib[k], baseV + ib[k + 1], baseV + ib[k + 2]))) continue;
                    outIdx.Add(ib[k]); outIdx.Add(ib[k + 1]); outIdx.Add(ib[k + 2]); kept++;
                }
                if (outIdx.Count == 0) outIdx.AddRange(new ushort[] { 0, 0, 0 });   // a geometry needs one (empty) triangle
                geo.IndexBuffer.SetIndices(outIdx.ToArray());
                baseV += n;
            }
        // lower-detail models
        var hiIdx = Enumerable.Range(0, src.VertexCount).ToArray();
        int medKept = 0, medTotal = 0;
        foreach (var model in dr.DrawableModels.Med ?? Array.Empty<CodeWalker.GameFiles.DrawableModel>())
            foreach (var geo in model.Geometries)
            {
                var vd = geo.VertexData; int n = vd.VertexCount; var map = new int[n];
                for (int v = 0; v < n; v++)
                {
                    var p = vd.GetVector3(v, 0); float best = float.MaxValue; int bi = 0;
                    for (int h = 0; h < src.VertexCount; h++)
                    {
                        float dx = src.P[h * 3] - p.X, dy = src.P[h * 3 + 1] - p.Y, dz = src.P[h * 3 + 2] - p.Z, d = dx * dx + dy * dy + dz * dz;
                        if (d < best) { best = d; bi = h; }
                    }
                    map[v] = bi;
                    vd.SetVector3(v, 0, p + new SharpDX.Vector3(arm.P[bi * 3] - src.P[bi * 3], arm.P[bi * 3 + 1] - src.P[bi * 3 + 1], arm.P[bi * 3 + 2] - src.P[bi * 3 + 2]));
                }
                var ib = geo.IndexBuffer.Indices; var outIdx = new List<ushort>();
                for (int k = 0; k + 2 < ib.Length; k += 3)
                {
                    medTotal++;
                    if (!(used[map[ib[k]]] && used[map[ib[k + 1]]] && used[map[ib[k + 2]]])) continue;
                    outIdx.Add(ib[k]); outIdx.Add(ib[k + 1]); outIdx.Add(ib[k + 2]); medKept++;
                }
                if (outIdx.Count == 0) outIdx.AddRange(new ushort[] { 0, 0, 0 });
                geo.IndexBuffer.SetIndices(outIdx.ToArray());
            }
        SafeFile.WriteAllBytes(args[3], y.Save());
        // read back
        var back = SkinMesh.Load(args[3]);
        Console.WriteLine($"{args[3]}: high {kept} of {total} triangles, lower-detail {medKept} of {medTotal}; read back {back.TriCount} triangles, {back.VertexCount} vertices");
        break;
    }
    case "topvis":
    {
        // topvis <m|f> <poses.json> <jobs.json: [{topKey, arm: "rock:N"|"<arm.bin>"}]> <outDir> : writes top_<key>.bin with
        // only the triangles of the top that can be seen when worn with its intended torso (any pose, any view). Hidden inner
        // pieces (fill under the chest skin that Rockstar covers with the torso) are dropped, so the undershirt is fitted to
        // the cloth people see and not pushed behind those pieces.
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        using var gp = Measure.MakeGpu(poses.Count); gp.SetPoses(poses);
        var C = gp.Render(ctxMesh);
        var tops = Catalog.Tops(g).ToDictionary(t => t.Key);
        Directory.CreateDirectory(args[4]);
        using var jobs = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3]));
        foreach (var job in jobs.RootElement.EnumerateArray())
        {
            Pause.Point();
            string key = job.GetProperty("topKey").GetString(); if (key[0] != g) continue;
            if (!tops.TryGetValue(key, out var tr) || tr.File == null) { Console.WriteLine($"{key}: no top mesh"); continue; }
            var topM = SkinMesh.Load(tr.File);
            string armSpec = job.GetProperty("arm").GetString();
            SkinMesh arm = armSpec.StartsWith("rock:") ? arms[Math.Max(0, Array.IndexOf(ids, int.Parse(armSpec[5..])))] : WebExport.LoadMesh(armSpec);
            var A = gp.Render(arm);
            var (T, TI) = gp.RenderWithIds(topM);
            var seen = new int[topM.TriCount];
            for (int i = 0; i < T.Length; i++)
            {
                if (TI[i] == 0 || TI[i] - 1 >= topM.TriCount) continue;
                if (T[i] < A[i] - 0.0005f && T[i] < C[i] - 0.0005f) seen[TI[i] - 1]++;
            }
            var keep = Enumerable.Range(0, topM.TriCount).Select(t => seen[t] >= 2).ToArray();
            // keep a 1-ring around seen cloth so edges and folds stay closed
            var vt = new List<int>[topM.VertexCount]; for (int v = 0; v < vt.Length; v++) vt[v] = new List<int>();
            for (int t = 0; t < topM.TriCount; t++) for (int k = 0; k < 3; k++) vt[topM.Tri[t * 3 + k]].Add(t);
            var grow = (bool[])keep.Clone();
            for (int t = 0; t < topM.TriCount; t++) if (keep[t]) for (int k = 0; k < 3; k++) foreach (var u in vt[topM.Tri[t * 3 + k]]) grow[u] = true;
            var outM = MeshOps.Subset(topM, t => grow[t], "topvis");
            WebExport.Mesh(outM, Path.Combine(args[4], $"top_{key.Replace(":", "_")}.bin"));
            Console.WriteLine($"{key}: {outM.TriCount} of {topM.TriCount} top triangles seen with {armSpec}");
        }
        break;
    }
    case "vbcheck":
    {
        // vbcheck <ydd> : per high-detail geometry, vertex counts of both vertex data blocks, the buffer count and the
        // largest index used (all must agree, or the game draws garbage or nothing)
        var bq = Inspect.Res(args[1], out var eq); var yq = new CodeWalker.GameFiles.YddFile(); yq.Load(bq, eq);
        foreach (var g in yq.Drawables[0].DrawableModels.High.SelectMany(m => m.Geometries))
        {
            var vb = g.VertexBuffer;
            Console.WriteLine($"data1 {vb.Data1?.VertexCount} ({vb.Data1?.VertexBytes?.Length} bytes), data2 {vb.Data2?.VertexCount} ({vb.Data2?.VertexBytes?.Length} bytes), same={ReferenceEquals(vb.Data1, vb.Data2)}, ptr1 {vb.DataPointer1:X} ptr2 {vb.DataPointer2:X}, buffer count {vb.VertexCount}, geom verts {g.VerticesCount}, max index {g.IndexBuffer.Indices.Max()}");
        }
        break;
    }
    case "yddsubexport":
    {
        // yddsubexport <src.ydd> <parents.json> <fit.bin> <out.ydd> : like yddexport, for a shirt made from a subdivided
        // template. parents.json gives each vertex's two parent vertices (originals: itself twice); new
        // vertices are added to their parents' geometry with averaged normals, UVs, colours and merged bone weights, then
        // every position comes from the fitted mesh and the triangles from its triangle list.
        var srcBytes = Inspect.Res(args[1], out var entry);
        var y = new CodeWalker.GameFiles.YddFile(); y.Load(srcBytes, entry);
        var src = SkinMesh.Load(args[1]); int n0 = src.VertexCount;
        var par = System.Text.Json.JsonSerializer.Deserialize<int[][]>(File.ReadAllText(args[2]));
        var fit = WebExport.LoadMesh(args[3]);
        if (par.Length != fit.VertexCount) { Console.WriteLine($"parents ({par.Length}) and fit ({fit.VertexCount}) differ"); Environment.Exit(2); }
        var dr = y.Drawables[0];
        var geos = dr.DrawableModels.High.SelectMany(m => m.Geometries).ToList();
        var geoOf = new int[par.Length]; var local = new int[par.Length]; var counts = geos.Select(g => g.VertexData.VertexCount).ToArray();
        int b0 = 0;
        for (int gi = 0; gi < geos.Count; gi++) { for (int v = 0; v < counts[gi]; v++) { geoOf[b0 + v] = gi; local[b0 + v] = v; } b0 += counts[gi]; }
        if (b0 != n0) { Console.WriteLine($"source vertex count {b0} vs {n0}"); Environment.Exit(2); }
        for (int v = n0; v < par.Length; v++) { geoOf[v] = geoOf[par[v][0]]; local[v] = counts[geoOf[v]]++; }
        if (counts.Any(c => c > 65535)) { Console.WriteLine("geometry over 65535 vertices"); Environment.Exit(2); }
        for (int gi = 0; gi < geos.Count; gi++)
        {
            var vd = geos[gi].VertexData; var nb = new byte[counts[gi] * vd.VertexStride];
            Array.Copy(vd.VertexBytes, nb, vd.VertexCount * vd.VertexStride); vd.VertexBytes = nb; vd.VertexCount = counts[gi];
            // the vertex buffer keeps two data blocks; the game reads the second, so both must be the new data
            var vb = geos[gi].VertexBuffer; vb.Data1 = vd; vb.Data2 = vd; vb.VertexCount = (uint)counts[gi];
        }
        SharpDX.Vector4 C4(SharpDX.Color c) => new SharpDX.Vector4(c.R, c.G, c.B, c.A);
        SharpDX.Color Col(SharpDX.Vector4 v) => new SharpDX.Color((byte)Math.Round(v.X), (byte)Math.Round(v.Y), (byte)Math.Round(v.Z), (byte)Math.Round(v.W));
        for (int v = n0; v < par.Length; v++)
        {
            var vd = geos[geoOf[v]].VertexData; int st = vd.VertexStride, la = local[par[v][0]], lb = local[par[v][1]], lv = local[v];
            Array.Copy(vd.VertexBytes, la * st, vd.VertexBytes, lv * st, st);
            uint flags = vd.Info.Flags;
            for (int c = 0; c < 16; c++)
            {
                if (((flags >> c) & 1) == 0 || c == 1 || c == 2) continue;
                switch (vd.Info.GetComponentType(c))
                {
                    case CodeWalker.GameFiles.VertexComponentType.Float: vd.SetFloat(lv, c, (vd.GetFloat(la, c) + vd.GetFloat(lb, c)) / 2); break;
                    case CodeWalker.GameFiles.VertexComponentType.Float2: vd.SetVector2(lv, c, (vd.GetVector2(la, c) + vd.GetVector2(lb, c)) / 2); break;
                    case CodeWalker.GameFiles.VertexComponentType.Float3:
                        { var x = (vd.GetVector3(la, c) + vd.GetVector3(lb, c)) / 2; if (c == 3 && x.LengthSquared() > 1e-8f) x.Normalize(); vd.SetVector3(lv, c, x); break; }
                    case CodeWalker.GameFiles.VertexComponentType.Float4:
                        { var x = (vd.GetVector4(la, c) + vd.GetVector4(lb, c)) / 2; if (c == 14) { var t = new SharpDX.Vector3(x.X, x.Y, x.Z); if (t.LengthSquared() > 1e-8f) t.Normalize(); x = new SharpDX.Vector4(t, vd.GetVector4(la, c).W); } vd.SetVector4(lv, c, x); break; }
                    case CodeWalker.GameFiles.VertexComponentType.Half2:
                        { var p = vd.GetHalf2(la, c); var q = vd.GetHalf2(lb, c); vd.SetHalf2(lv, c, new SharpDX.Half2(((float)p.X + (float)q.X) / 2, ((float)p.Y + (float)q.Y) / 2)); break; }
                    case CodeWalker.GameFiles.VertexComponentType.Half4:
                        { var p = vd.GetHalf4(la, c); var q = vd.GetHalf4(lb, c); vd.SetHalf4(lv, c, new SharpDX.Half4(((float)p.X + (float)q.X) / 2, ((float)p.Y + (float)q.Y) / 2, ((float)p.Z + (float)q.Z) / 2, ((float)p.W + (float)q.W) / 2)); break; }
                    case CodeWalker.GameFiles.VertexComponentType.Colour: vd.SetColour(lv, c, Col((C4(vd.GetColour(la, c)) + C4(vd.GetColour(lb, c))) / 2)); break;
                    case CodeWalker.GameFiles.VertexComponentType.UByte4: vd.SetUByte4(lv, c, Col((C4(vd.GetUByte4(la, c)) + C4(vd.GetUByte4(lb, c))) / 2)); break;
                    case CodeWalker.GameFiles.VertexComponentType.RGBA8SNorm:
                        { var x = (vd.GetRGBA8SNorm(la, c) + vd.GetRGBA8SNorm(lb, c)) / 2; vd.SetRGBA8SNorm(lv, c, x); break; }
                }
            }
            // bone weights (1) and indices (2), channel by channel: merge both ends, keep the 4 largest, sum 255
            if (((flags >> 1) & 1) != 0 && ((flags >> 2) & 1) != 0)
            {
                SharpDX.Color Get(int vv, int c) => vd.Info.GetComponentType(c) == CodeWalker.GameFiles.VertexComponentType.UByte4 ? vd.GetUByte4(vv, c) : vd.GetColour(vv, c);
                void Set(int vv, int c, SharpDX.Color x) { if (vd.Info.GetComponentType(c) == CodeWalker.GameFiles.VertexComponentType.UByte4) vd.SetUByte4(vv, c, x); else vd.SetColour(vv, c, x); }
                var d = new Dictionary<byte, int>();
                foreach (var e in new[] { la, lb })
                {
                    var w = Get(e, 1); var ix = Get(e, 2);
                    var ws = new[] { w.R, w.G, w.B, w.A }; var ids = new[] { ix.R, ix.G, ix.B, ix.A };
                    for (int k = 0; k < 4; k++) if (ws[k] > 0) d[ids[k]] = (d.TryGetValue(ids[k], out var o) ? o : 0) + ws[k];
                }
                var top = d.OrderByDescending(kv => kv.Value).Take(4).ToList(); int sum = Math.Max(1, top.Sum(kv => kv.Value));
                var ow = new byte[4]; var oi = new byte[4];
                for (int k = 0; k < top.Count; k++) { oi[k] = top[k].Key; ow[k] = (byte)Math.Round(255.0 * top[k].Value / sum); }
                ow[0] = (byte)(ow[0] + 255 - ow.Sum(x => x));
                Set(lv, 1, new SharpDX.Color(ow[0], ow[1], ow[2], ow[3])); Set(lv, 2, new SharpDX.Color(oi[0], oi[1], oi[2], oi[3]));
            }
        }
        for (int v = 0; v < par.Length; v++)
            geos[geoOf[v]].VertexData.SetVector3(local[v], 0, new SharpDX.Vector3(fit.P[v * 3], fit.P[v * 3 + 1], fit.P[v * 3 + 2]));
        // bone weights from the fitted mesh (transferred from the top near its cloth): skeleton bone -> geometry bone slot
        var slot = geos.Select(g => g.BoneIds?.ToList()).ToArray(); int wrote = 0;
        for (int v = 0; v < par.Length; v++)
        {
            var gg = geos[geoOf[v]]; var vd = gg.VertexData; uint fl = vd.Info.Flags;
            if (((fl >> 1) & 1) == 0 || ((fl >> 2) & 1) == 0) continue;
            var ids = new byte[4];
            for (int k = 0; k < 4; k++)
            {
                byte bone = fit.I[v * 4 + k]; var sl = slot[geoOf[v]];
                if (sl == null) { ids[k] = bone; continue; }
                int at = sl.IndexOf(bone); if (at < 0) { sl.Add(bone); at = sl.Count - 1; }
                ids[k] = (byte)at;
            }
            var wc = new SharpDX.Color(fit.W[v * 4], fit.W[v * 4 + 1], fit.W[v * 4 + 2], fit.W[v * 4 + 3]); var ic = new SharpDX.Color(ids[0], ids[1], ids[2], ids[3]);
            if (vd.Info.GetComponentType(1) == CodeWalker.GameFiles.VertexComponentType.UByte4) vd.SetUByte4(local[v], 1, wc); else vd.SetColour(local[v], 1, wc);
            if (vd.Info.GetComponentType(2) == CodeWalker.GameFiles.VertexComponentType.UByte4) vd.SetUByte4(local[v], 2, ic); else vd.SetColour(local[v], 2, ic);
            wrote++;
        }
        for (int gi = 0; gi < geos.Count; gi++) if (slot[gi] != null) geos[gi].BoneIds = slot[gi].ToArray();
        var idx = geos.Select(_ => new List<ushort>()).ToArray();
        for (int t = 0; t < fit.TriCount; t++)
        {
            int a = fit.Tri[t * 3], b = fit.Tri[t * 3 + 1], c = fit.Tri[t * 3 + 2];
            if (geoOf[a] != geoOf[b] || geoOf[a] != geoOf[c]) continue;
            idx[geoOf[a]].Add((ushort)local[a]); idx[geoOf[a]].Add((ushort)local[b]); idx[geoOf[a]].Add((ushort)local[c]);
        }
        for (int gi = 0; gi < geos.Count; gi++) { if (idx[gi].Count == 0) idx[gi].AddRange(new ushort[] { 0, 0, 0 }); geos[gi].IndexBuffer.SetIndices(idx[gi].ToArray()); }
        // the game draws at most 65535 indices per geometry (16-bit count): a 22k-triangle shirt showed only its first
        // ~780 triangles in game. Split every geometry into parts of at most 60000 indices, each with only the vertices
        // it uses; extra parts are fresh copies of the source geometry (same shader, layout and bone list).
        const int maxIdx = 60000;
        var hiModel = dr.DrawableModels.High[0];
        if (dr.DrawableModels.High.Length != 1) { Console.WriteLine("split: expected one high-detail model"); Environment.Exit(2); }
        var newGeos = new List<CodeWalker.GameFiles.DrawableGeometry>(); var newMap = new List<ushort>(); var newBounds = new List<CodeWalker.GameFiles.AABB_s>();
        int partsTotal = 0;
        for (int gi = 0; gi < geos.Count; gi++)
        {
            var g0 = geos[gi]; var vd0 = g0.VertexData; int st0 = vd0.VertexStride; var ind = g0.IndexBuffer.Indices;
            int nParts = (ind.Length + maxIdx - 1) / maxIdx;
            for (int part = nParts - 1; part >= 0; part--)   // part 0 reuses the source geometry: do it last, its bytes are read by the others
            {
                var g = g0;
                if (part > 0)
                {
                    var yc = new CodeWalker.GameFiles.YddFile(); yc.Load(srcBytes, entry);
                    g = yc.Drawables[0].DrawableModels.High.SelectMany(m => m.Geometries).ElementAt(gi);
                }
                var seg = ind.Skip(part * maxIdx).Take(maxIdx).ToArray();
                var remap = new Dictionary<ushort, ushort>(); var order = new List<ushort>();
                var outI = new ushort[seg.Length];
                for (int q = 0; q < seg.Length; q++)
                {
                    if (!remap.TryGetValue(seg[q], out var nv)) { nv = (ushort)order.Count; remap[seg[q]] = nv; order.Add(seg[q]); }
                    outI[q] = nv;
                }
                var bytes = new byte[order.Count * st0];
                var mn = new SharpDX.Vector3(float.MaxValue); var mx = new SharpDX.Vector3(float.MinValue);
                for (int q = 0; q < order.Count; q++)
                {
                    Array.Copy(vd0.VertexBytes, order[q] * st0, bytes, q * st0, st0);
                    var p = vd0.GetVector3(order[q], 0); mn = SharpDX.Vector3.Min(mn, p); mx = SharpDX.Vector3.Max(mx, p);
                }
                var vdn = g.VertexData; vdn.VertexBytes = bytes; vdn.VertexCount = order.Count;
                g.VertexBuffer.Data1 = vdn; g.VertexBuffer.Data2 = vdn; g.VertexBuffer.VertexCount = (uint)order.Count;
                g.IndexBuffer.SetIndices(outI);
                if (slot[gi] != null) g.BoneIds = slot[gi].ToArray();
                newGeos.Add(g); newMap.Add(hiModel.ShaderMapping[gi]);
                newBounds.Add(new CodeWalker.GameFiles.AABB_s { Min = new SharpDX.Vector4(mn, 0), Max = new SharpDX.Vector4(mx, 0) });
                partsTotal++;
            }
        }
        if (newGeos.Count != geos.Count)
        {
            if (newGeos.Count > 1)
            {
                // with several geometries the first bounds entry is the box around all of them
                var all = newBounds.Aggregate((a, b) => new CodeWalker.GameFiles.AABB_s { Min = SharpDX.Vector4.Min(a.Min, b.Min), Max = SharpDX.Vector4.Max(a.Max, b.Max) });
                newBounds.Insert(0, all);
            }
            hiModel.Geometries = newGeos.ToArray(); hiModel.ShaderMapping = newMap.ToArray(); hiModel.BoundsData = newBounds.ToArray();
            hiModel.GeometriesCount1 = hiModel.GeometriesCount2 = hiModel.GeometriesCount3 = (ushort)newGeos.Count;
            dr.BuildAllModels(); dr.BuildVertexDecls();
        }
        // lower-detail models: each vertex takes the move of the nearest original high-detail vertex
        foreach (var model in dr.DrawableModels.Med ?? Array.Empty<CodeWalker.GameFiles.DrawableModel>())
            foreach (var geo in model.Geometries)
            {
                var vd = geo.VertexData;
                for (int v = 0; v < vd.VertexCount; v++)
                {
                    var p = vd.GetVector3(v, 0); float best = float.MaxValue; int bi = 0;
                    for (int h = 0; h < n0; h++)
                    {
                        float dx = src.P[h * 3] - p.X, dy = src.P[h * 3 + 1] - p.Y, dz = src.P[h * 3 + 2] - p.Z, dd = dx * dx + dy * dy + dz * dz;
                        if (dd < best) { best = dd; bi = h; }
                    }
                    vd.SetVector3(v, 0, p + new SharpDX.Vector3(fit.P[bi * 3] - src.P[bi * 3], fit.P[bi * 3 + 1] - src.P[bi * 3 + 1], fit.P[bi * 3 + 2] - src.P[bi * 3 + 2]));
                }
            }
        // build the file fresh through CodeWalker's XML (the route used for working custom clothing): editing Rockstar's
        // binary in place with grown vertex buffers loaded fine in CodeWalker but drew nothing in game
        if (Environment.GetEnvironmentVariable("SUB_INPLACE") != "1")
        {
            var tmpDir = Path.Combine(Path.GetTempPath(), "purefx-yddxml-" + Environment.ProcessId); Directory.CreateDirectory(tmpDir);
            var xml = CodeWalker.GameFiles.YddXml.GetXml(y, tmpDir);
            if (Environment.GetEnvironmentVariable("SUB_XMLDUMP") is string xd) SafeFile.WriteAllText(xd, xml);
            var y2 = CodeWalker.GameFiles.XmlYdd.GetYdd(xml, tmpDir);
            SafeFile.WriteAllBytes(args[4], y2.Save());
            try { Directory.Delete(tmpDir, true); } catch { }
        }
        else SafeFile.WriteAllBytes(args[4], y.Save());
        var back = SkinMesh.Load(args[4]);
        var bb = Inspect.Res(args[4], out var eb); var yb = new CodeWalker.GameFiles.YddFile(); yb.Load(bb, eb);
        var bg = yb.Drawables[0].DrawableModels.High.SelectMany(m => m.Geometries).ToList();
        var d2 = string.Join(",", bg.Select(g => $"{g.VertexBuffer.VertexCount} verts/{g.IndexBuffer.Indices.Length} indices"));
        if (bg.Any(g => g.IndexBuffer.Indices.Length > 65535 || g.VertexBuffer.VertexCount > 65535 || g.IndexBuffer.Indices.Max() >= g.VertexBuffer.VertexCount)) { Console.WriteLine($"{args[4]}: GEOMETRY OVER GAME LIMITS: {d2}"); Environment.Exit(3); }
        Console.WriteLine($"{args[4]}: {par.Length} vertices ({par.Length - n0} new), {fit.TriCount} triangles; read back {back.VertexCount} vertices, {back.TriCount} triangles; parts {d2}");
        break;
    }
    case "handsarm":
    {
        // handsarm <m|f> <outDir> : partial Rockstar bodies (arm 15) for tops that cover the torso: hands only, hands + wrist
        // roll, hands + forearm, and each with the neck kept. Writes handsarm_<variant>_<g>.bin
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var (ids, arms) = Measure.Arms(g);
        var body = arms[Array.IndexOf(ids, 15)];
        HashSet<int> Bones(Func<string, bool> f) => sk.S.Bones.Items.Where(b => f(b.Name ?? "")).Select(b => (int)b.Index).ToHashSet();
        // GTA names: SKEL_L_Forearm, RB_L_ForeArmRoll (wrist twist), RB_L_ArmRoll / SKEL_L_UpperArm (upper arm); arm 15 has no neck
        bool Hand(string n) => n.Contains("hand") || n.Contains("finger") || n.Contains("wrist");
        bool Fore(string n) => n.Contains("forearm");
        bool Upper(string n) => n.Contains("upperarm") || (n.Contains("armroll") && !n.Contains("forearm"));
        var sets = new (string name, HashSet<int> bones)[]
        {
            ("h", Bones(n => Hand(n.ToLowerInvariant()))),
            ("hr", Bones(n => Hand(n.ToLowerInvariant()) || n.ToLowerInvariant().Contains("forearmroll"))),
            ("hf", Bones(n => Hand(n.ToLowerInvariant()) || Fore(n.ToLowerInvariant()))),
            ("hfu", Bones(n => Hand(n.ToLowerInvariant()) || Fore(n.ToLowerInvariant()) || Upper(n.ToLowerInvariant()))),
        };
        var domCount = new Dictionary<string, int>();
        for (int v = 0; v < body.VertexCount; v++) { var bn = sk.S.Bones.Items[MeshOps.Dom(body, v)].Name ?? "?"; domCount[bn] = domCount.GetValueOrDefault(bn) + 1; }
        Console.WriteLine("dominant bones: " + string.Join(", ", domCount.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}")));
        Directory.CreateDirectory(args[2]);
        foreach (var (name, bones) in sets)
        {
            var m = MeshOps.ByBones(body, bones, true, "hands_" + name);
            WebExport.Mesh(m, Path.Combine(args[2], $"handsarm_{name}_{g}.bin"));
            Console.WriteLine($"{name}: {m.TriCount} of {body.TriCount} triangles");
        }
        // wrist strips: hands plus the skin within d cm (bind pose) of the hand, so a sleeve sliding up never shows the cut edge
        //
        var handSet = sets[0].bones;
        var isHand = new bool[body.VertexCount];
        for (int v = 0; v < body.VertexCount; v++) isHand[v] = handSet.Contains(MeshOps.Dom(body, v));
        var handIdx = Enumerable.Range(0, body.VertexCount).Where(v => isHand[v]).ToArray();
        var dist = new float[body.VertexCount];
        Parallel.For(0, body.VertexCount, v =>
        {
            if (isHand[v]) return;
            float best = float.MaxValue;
            foreach (var h in handIdx)
            {
                float dx = body.P[v * 3] - body.P[h * 3], dy = body.P[v * 3 + 1] - body.P[h * 3 + 1], dz = body.P[v * 3 + 2] - body.P[h * 3 + 2];
                best = Math.Min(best, dx * dx + dy * dy + dz * dz);
            }
            dist[v] = MathF.Sqrt(best);
        });
        foreach (int cm in new[] { 2, 4, 6, 8 })
        {
            float d = cm / 100f;
            var m = MeshOps.Subset(body, t2 => Enumerable.Range(0, 3).All(k => dist[body.Tri[t2 * 3 + k]] <= d), $"hands_w{cm}");
            WebExport.Mesh(m, Path.Combine(args[2], $"handsarm_w{cm}_{g}.bin"));
            Console.WriteLine($"w{cm}: {m.TriCount} of {body.TriCount} triangles");
        }
        break;
    }
    case "rockcut":
    {
        // rockcut <m|f> <poses.json> <keys.json> <meshDir> <wristCm> <rings> <minPx> <prefix>
        // Rockstar body (arm 15) with no pushing, keeping only: hands + wrist strip, and the triangles seen cleanly (skin with no
        // cloth just behind it: open neck, cut-outs, short tops) in at least minPx pixels over all poses and views, grown by
        // `rings` triangle rings so the cut edge stays under the cloth. Writes <prefix>_<g>_<top>.bin
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var body = arms[Array.IndexOf(ids, 15)];
        float wrist = float.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) / 100f;
        int rings = int.Parse(args[6]), minPx = int.Parse(args[7]); string prefix = args[8];
        var handSet = sk.S.Bones.Items.Where(b => { var n = (b.Name ?? "").ToLowerInvariant(); return n.Contains("hand") || n.Contains("finger") || n.Contains("wrist"); }).Select(b => (int)b.Index).ToHashSet();
        var isHand = new bool[body.VertexCount];
        for (int v = 0; v < body.VertexCount; v++) isHand[v] = handSet.Contains(MeshOps.Dom(body, v));
        var handIdx = Enumerable.Range(0, body.VertexCount).Where(v => isHand[v]).ToArray();
        var dist = new float[body.VertexCount];
        Parallel.For(0, body.VertexCount, v =>
        {
            if (isHand[v]) return;
            float best = float.MaxValue;
            foreach (var h in handIdx)
            {
                float dx = body.P[v * 3] - body.P[h * 3], dy = body.P[v * 3 + 1] - body.P[h * 3 + 1], dz = body.P[v * 3 + 2] - body.P[h * 3 + 2];
                best = Math.Min(best, dx * dx + dy * dy + dz * dz);
            }
            dist[v] = MathF.Sqrt(best);
        });
        int TC = body.TriCount;
        var baseKeep = new bool[TC];
        for (int t2 = 0; t2 < TC; t2++) baseKeep[t2] = Enumerable.Range(0, 3).All(k => dist[body.Tri[t2 * 3 + k]] <= wrist);
        // triangles sharing a vertex
        var vt = new List<int>[body.VertexCount]; for (int v = 0; v < vt.Length; v++) vt[v] = new List<int>();
        for (int t2 = 0; t2 < TC; t2++) for (int k = 0; k < 3; k++) vt[body.Tri[t2 * 3 + k]].Add(t2);
        using var gp = Measure.MakeGpu(poses.Count); gp.SetPoses(poses);
        var ctxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        var C = gp.Render(ctxMesh);
        var (A, AId) = gp.RenderWithIds(body);
        // ARMFIT_CUTPUSH=1: the kept skin then goes through the fitted push (seen skin stays still, the overlap strip under the
        // cloth edge is pushed in; that strip can peek out below the edge of strapless and halter tops)
        bool push = Environment.GetEnvironmentVariable("ARMFIT_CUTPUSH") == "1";
        int cutPokeMax = int.TryParse(Environment.GetEnvironmentVariable("ARMFIT_CUTPOKEMAX"), out var cpm) ? cpm : int.MaxValue;
        if (push) GenArm.Limbs = GenArm.LimbBones(sk);
        var keys = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3])).RootElement.EnumerateArray()
            .Where(e => e.GetProperty("gender").GetString() == g.ToString()).Select(e => e.GetProperty("topKey").GetString()).ToList();
        foreach (var key in keys)
        {
            Pause.Point();
            var nm = key.Replace(":", "_");
            var tf = Path.Combine(args[4], $"top_{nm}.bin");
            if (!File.Exists(tf)) { Console.WriteLine($"{key}: mesh missing"); continue; }
            var topM = WebExport.LoadMesh(tf);
            var T = gp.Render(topM);
            // skin with cloth within 6 cm along its normal in the bind pose is covered: seen in front of the cloth it is a deep
            // poke, not open skin, so it never counts as seen cleanly
            var nrm = MeshOps.VertexNormals(body);
            var tv = new SharpDX.Vector3[topM.VertexCount]; for (int v = 0; v < tv.Length; v++) tv[v] = new SharpDX.Vector3(topM.P[v * 3], topM.P[v * 3 + 1], topM.P[v * 3 + 2]);
            var grid = ShrinkWrap.NewGrid(tv, topM.Tri);
            var covV = new bool[body.VertexCount];
            Parallel.For(0, body.VertexCount, v =>
            {
                var p = new SharpDX.Vector3(body.P[v * 3], body.P[v * 3 + 1], body.P[v * 3 + 2]); var n = nrm[v];
                if (n.LengthSquared() < 0.5f) return;
                covV[v] = ShrinkWrap.GridHit(grid, p - n * 0.06f, n, 0.12f) >= 0;
            });
            var clean = new int[TC]; var poke = new int[TC];
            for (int i = 0; i < A.Length; i++)
            {
                if (AId[i] == 0 || AId[i] - 1 >= TC || !(A[i] < C[i])) continue;
                int tri = (int)AId[i] - 1;
                bool covered = covV[body.Tri[tri * 3]] && covV[body.Tri[tri * 3 + 1]] && covV[body.Tri[tri * 3 + 2]];
                // poking: skin in front of cloth that lies just behind it, or covered skin seen at all
                if (!float.IsInfinity(T[i]) && A[i] < T[i] && (T[i] - A[i] < 0.02f || covered)) poke[tri]++;
                if (covered) continue;
                if (float.IsInfinity(T[i]) || T[i] > A[i] + 0.02f) clean[tri]++;
            }
            var keep = new bool[TC];
            for (int t2 = 0; t2 < TC; t2++) keep[t2] = baseKeep[t2] || clean[t2] >= minPx;
            for (int r = 0; r < rings; r++)
            {
                var grow = (bool[])keep.Clone();
                for (int t2 = 0; t2 < TC; t2++)
                    if (keep[t2]) for (int k = 0; k < 3; k++) foreach (var u in vt[body.Tri[t2 * 3 + k]]) grow[u] = true;
                keep = grow;
            }
            // ARMFIT_CUTPOKE=1: drop skin (outside the hands and wrist strip) that is seen poking more often than seen cleanly
            //
            if (Environment.GetEnvironmentVariable("ARMFIT_CUTPOKE") == "1")
                for (int t2 = 0; t2 < TC; t2++)
                {
                    // skin seen clearly somewhere is never cut
                    if (!keep[t2] || poke[t2] <= clean[t2] || clean[t2] >= cutPokeMax) continue;
                    // hands and wrist strip stay unless the top covers them itself (a glove built into the sleeve)
                    bool cov = covV[body.Tri[t2 * 3]] && covV[body.Tri[t2 * 3 + 1]] && covV[body.Tri[t2 * 3 + 2]];
                    if (!baseKeep[t2] || cov) keep[t2] = false;
                }
            var m = MeshOps.Subset(body, t2 => keep[t2], $"{prefix}_{nm}");
            if (push) { m = GenArm.Make(gp, m, topM, ctxMesh).Mesh; gp.SetPoses(poses); }
            WebExport.Mesh(m, Path.Combine(args[4], $"{prefix}_{nm}.bin"));
            Console.WriteLine($"{key}: kept {m.TriCount} of {TC} triangles");
        }
        break;
    }
    case "blobscore":
    {
        // blobscore <m|f> <poses.json> <keys.json> <meshDir> <armPrefix> <out.jsonl>
        // Per top and tile (pose x view): size of the largest connected patch of skin poking through the cloth and of the
        // largest gap (4-connected, after a 1-pixel erosion), plus total poke pixels. Same pixel rules as the debug overlay.
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        using var gp = Measure.MakeGpu(poses.Count); gp.SetPoses(poses);
        var bodyM = Environment.GetEnvironmentVariable("ARMFIT_BODY") is { Length: > 0 } ownBody ? WebExport.LoadMesh(ownBody) : arms[Array.IndexOf(ids, 15)];
        var (B, BId) = gp.RenderWithIds(bodyM);
        var C = gp.Render(SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd"))));
        int W = gp.AtlasW, TW = gp.TileW, TH = gp.TileH, V = gp.Views.Length;
        // body regions by the heaviest bone of a triangle's first vertex: 0 neck, 1 chest, 2 belly, 3 shoulder/upper arm,
        // 4 elbow/forearm, 5 wrist/hand. Pokes use the fitted arm's triangle, gaps the Rockstar body's triangle.
        const int NR = 6;
        int BoneRegion(int b)
        {
            var n = (b < sk.S.Bones.Items.Length ? sk.S.Bones.Items[b].Name ?? "" : "").ToLowerInvariant();
            if (n.Contains("hand") || n.Contains("finger") || n.Contains("wrist") || n.Contains("forearmroll")) return 5;
            if (n.Contains("forearm") || n.Contains("elbow")) return 4;
            if (n.Contains("upperarm") || n.Contains("armroll") || n.Contains("shoulder") || n.Contains("clavicle")) return 3;
            if (n.Contains("neck") || n.Contains("head")) return 0;
            if (n.Contains("spine0") || n.Contains("spine1") || n.Contains("spine_root") || n.Contains("pelvis") || n.Contains("thigh")) return 2;
            return 1;
        }
        int[] TriRegion(SkinMesh m)
        {
            var r = new int[m.TriCount];
            for (int t2 = 0; t2 < r.Length; t2++)
            {
                int v = m.Tri[t2 * 3], best = 0;
                for (int k = 1; k < 4; k++) if (m.W[v * 4 + k] > m.W[v * 4 + best]) best = k;
                r[t2] = BoneRegion(m.I[v * 4 + best]);
            }
            return r;
        }
        var bodyReg = TriRegion(bodyM);
        long Q(SkinMesh mm, int v) { long x = (long)MathF.Round(mm.P[v * 3] * 2000), y = (long)MathF.Round(mm.P[v * 3 + 1] * 2000), z = (long)MathF.Round(mm.P[v * 3 + 2] * 2000); return (x * 73856093) ^ (y * 19349663) ^ (z * 83492791); }
        Dictionary<(long, long), int> Edges(SkinMesh mm)
        {
            var d = new Dictionary<(long, long), int>();
            for (int t2 = 0; t2 < mm.TriCount; t2++)
                for (int k = 0; k < 3; k++)
                {
                    long p = Q(mm, mm.Tri[t2 * 3 + k]), q = Q(mm, mm.Tri[t2 * 3 + (k + 1) % 3]);
                    var e = p < q ? (p, q) : (q, p); d[e] = d.GetValueOrDefault(e) + 1;
                }
            return d;
        }
        var be = Edges(bodyM);
        // the arm's render, normals, regions and the triangles owning a cut edge: open edges of this arm that are not open
        // edges of Rockstar's body (by position). A fixed arm ("file:") is the same for every top and is made once.
        (SkinMesh armM, float[] A, uint[] AId, SharpDX.Vector3[] nrm, int[] armReg, bool[] cutTri) ArmOf(string file)
        {
            var armM = WebExport.LoadMesh(file); var (A, AId) = gp.RenderWithIds(armM);
            var cutTri = new bool[armM.TriCount]; var ae = Edges(armM);
            for (int t2 = 0; t2 < armM.TriCount; t2++)
                for (int k = 0; k < 3; k++)
                {
                    long p = Q(armM, armM.Tri[t2 * 3 + k]), q = Q(armM, armM.Tri[t2 * 3 + (k + 1) % 3]);
                    var e = p < q ? (p, q) : (q, p);
                    if (ae[e] == 1 && be.GetValueOrDefault(e) != 1) cutTri[t2] = true;
                }
            return (armM, A, AId, MeshOps.VertexNormals(armM), TriRegion(armM), cutTri);
        }
        bool fixedArm = args[5].StartsWith("file:");
        (SkinMesh, float[], uint[], SharpDX.Vector3[], int[], bool[])? shared = null;
        var keys = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3])).RootElement.EnumerateArray()
            .Where(e => e.GetProperty("gender").GetString() == g.ToString()).Select(e => e.GetProperty("topKey").GetString()).ToList();
        // the scores take their name when they are complete: a stopped run leaves the last whole file
        var w = new StreamWriter(args[6] + ".tmp", false);
        foreach (var key in keys)
        {
            Pause.Point();
            var nm = key.Replace(":", "_");
            // armPrefix "file:<path>" scores one fixed arm mesh (e.g. hands only) against every top
            var tf = Path.Combine(args[4], $"top_{nm}.bin");
            var af = args[5].StartsWith("file:") ? args[5][5..] : Path.Combine(args[4], $"{args[5]}_{nm}.bin");
            if (!File.Exists(tf) || !File.Exists(af)) { Console.WriteLine($"{key}: mesh missing"); continue; }
            var topM = WebExport.LoadMesh(tf);
            var (armM, A, AId, nrm, armReg, cutTri) = fixedArm ? (shared ??= ArmOf(af)) : ArmOf(af);
            var T = gp.Render(topM);
            // what hides the body: the top without its see-through cloth
            var sfile = Path.Combine(args[4], $"solid_{nm}.bin"); var S = T;
            if (File.Exists(sfile)) { var solid = WebExport.LoadMesh(sfile); S = solid.TriCount > 0 ? gp.Render(solid) : Enumerable.Repeat(float.PositiveInfinity, T.Length).ToArray(); }
            // covered skin: in the bind pose the garment lies within 6 cm along the skin normal (either side). Skin poking
            // through its own cover is counted at any depth (the 2 cm window missed the big patches on tight tops).
            var tv = new SharpDX.Vector3[topM.VertexCount]; for (int v = 0; v < tv.Length; v++) tv[v] = new SharpDX.Vector3(topM.P[v * 3], topM.P[v * 3 + 1], topM.P[v * 3 + 2]);
            var grid = ShrinkWrap.NewGrid(tv, topM.Tri);
            var covV = new bool[armM.VertexCount];
            Parallel.For(0, armM.VertexCount, v =>
            {
                var p = new SharpDX.Vector3(armM.P[v * 3], armM.P[v * 3 + 1], armM.P[v * 3 + 2]); var n = nrm[v];
                if (n.LengthSquared() < 0.5f) return;
                covV[v] = ShrinkWrap.GridHit(grid, p - n * 0.06f, n, 0.12f) >= 0;
            });
            var covT = new bool[armM.TriCount];
            for (int t2 = 0; t2 < covT.Length; t2++) covT[t2] = covV[armM.Tri[t2 * 3]] && covV[armM.Tri[t2 * 3 + 1]] && covV[armM.Tri[t2 * 3 + 2]];
            var res = new int[poses.Count * V][]; var reg = new int[poses.Count * V][];
            Parallel.For(0, poses.Count * V, tile =>
            {
                var (ox, oy) = gp.TileOrigin(tile / V, tile % V);
                var poke = new bool[TW * TH]; var hole = new bool[TW * TH];
                // a gap needs something wrong to be seen: when the top's own cloth is the nearest surface and sits within 4 cm of
                // where the body was, the cloth covers it (tight tops press deeper than Rockstar's chest) and it is not a gap
                bool Hole(int i)
                {
                    float occ = Math.Min(S[i], C[i]); float r = Math.Min(B[i], occ); bool dent = A[i] < occ && A[i] <= r + 0.04f;
                    bool clothShown = S[i] <= A[i] && S[i] <= C[i] && S[i] <= B[i] + 0.04f;
                    return B[i] < occ && Math.Min(A[i], occ) > r + 0.02f && !dent && !clothShown;
                }
                // skin seen through a thin slit in the top: arm visible here, the top's cloth visible on both sides within 3 px
                bool ArmShown(int i) => A[i] < T[i] - 0.002f && A[i] < C[i];
                bool TopShown(int i) => !float.IsInfinity(T[i]) && T[i] <= A[i] && T[i] <= C[i];
                bool Slit(int i)
                {
                    if (!ArmShown(i) || float.IsInfinity(T[i])) return false;
                    foreach (int st in new[] { 1, W })
                    {
                        bool a = false, b = false;
                        for (int k = 1; k <= 3; k++) { a |= TopShown(i - k * st); b |= TopShown(i + k * st); }
                        if (a && b) return true;
                    }
                    return false;
                }
                bool Poke(int i) => !float.IsInfinity(T[i]) && A[i] < T[i] - 0.002f && A[i] > T[i] - 0.02f && A[i] < C[i];
                bool Deep(int i) => !float.IsInfinity(T[i]) && A[i] < T[i] - 0.002f && A[i] < C[i] && AId[i] > 0 && AId[i] - 1 < covT.Length && covT[AId[i] - 1];
                var deep = new bool[TW * TH];
                int total = 0, slit = 0, cutEdge = 0; var rc = new int[NR * 4];
                // a cut edge in view: skin of a cut-edge triangle is the nearest surface here, and within 2 px the nearest
                // surface is 1 cm or more behind it and not skin (background, or the inside of the cloth)
                float Near(int i) => Math.Min(A[i], Math.Min(T[i], C[i]));
                bool CutEdge(int i)
                {
                    if (!ArmShown(i) || AId[i] == 0 || AId[i] - 1 >= cutTri.Length || !cutTri[AId[i] - 1]) return false;
                    foreach (int st in new[] { 1, -1, W, -W })
                        for (int k = 1; k <= 2; k++) { int j = i + k * st; if (!ArmShown(j) && Near(j) > A[i] + 0.01f) return true; }
                    return false;
                }
                int RA(int i) => AId[i] > 0 && AId[i] - 1 < armReg.Length ? armReg[AId[i] - 1] : 1;
                int RB(int i) => BId[i] > 0 && BId[i] - 1 < bodyReg.Length ? bodyReg[BId[i] - 1] : 1;
                // each test once per pixel of the tile less a 3-pixel border; a pixel counts when it and its 4 neighbours pass
                int MW = TW - 6, MH = TH - 6;
                var pokeAt = new bool[MW * MH]; var holeAt = new bool[MW * MH]; var deepAt = new bool[MW * MH];
                for (int y = 3; y < TH - 3; y++)
                    for (int x = 3; x < TW - 3; x++)
                    {
                        int i = (oy + y) * W + ox + x, m = (y - 3) * MW + x - 3;
                        pokeAt[m] = Poke(i); holeAt[m] = Hole(i); deepAt[m] = Deep(i);
                    }
                bool P4(bool[] at, int m) => at[m] && at[m + 1] && at[m - 1] && at[m + MW] && at[m - MW];
                for (int y = 4; y < TH - 4; y++)
                    for (int x = 4; x < TW - 4; x++)
                    {
                        int i = (oy + y) * W + ox + x, m = (y - 3) * MW + x - 3;
                        if (P4(pokeAt, m)) { poke[y * TW + x] = true; total++; rc[RA(i) * 4]++; }
                        if (P4(holeAt, m)) { hole[y * TW + x] = true; rc[RB(i) * 4 + 1]++; }
                        if (P4(deepAt, m)) { deep[y * TW + x] = true; rc[RA(i) * 4 + 2]++; }
                        if (Slit(i)) { slit++; rc[RA(i) * 4 + 3]++; }
                        if (CutEdge(i)) cutEdge++;
                    }
                reg[tile] = rc;
                int Largest(bool[] m)
                {
                    var seen = new bool[m.Length]; int best = 0; var st = new Stack<int>();
                    for (int s = 0; s < m.Length; s++)
                    {
                        if (!m[s] || seen[s]) continue;
                        int n = 0; st.Push(s); seen[s] = true;
                        while (st.Count > 0)
                        {
                            int p = st.Pop(); n++; int px = p % TW, py = p / TW;
                            foreach (var q in new[] { p - 1, p + 1, p - TW, p + TW })
                            {
                                if (q < 0 || q >= m.Length || seen[q] || !m[q]) continue;
                                if ((q == p - 1 && px == 0) || (q == p + 1 && px == TW - 1)) continue;
                                seen[q] = true; st.Push(q);
                            }
                        }
                        best = Math.Max(best, n);
                    }
                    return best;
                }
                res[tile] = new[] { Largest(poke), Largest(hole), total, Largest(deep), deep.Count(b => b), slit, cutEdge };
            });
            w.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { key, views = gp.Views.Select(v => v.Name), tiles = res, reg }));
            w.Flush();
            Console.WriteLine($"{key}: max poke patch {res.Max(r => r[0])} px, max gap patch {res.Max(r => r[1])} px");
        }
        w.Dispose(); File.Move(args[6] + ".tmp", args[6], true);
        break;
    }
    case "mtlcheck":
    {
        // mtlcheck <m|f> <poses.json> : Metal backend vs CPU backend on the same scene (depth, triangle ids, Judge, Score, tiles), with timings
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var ctx = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        var topRec = Catalog.Tops(g).First(t => t.Custom && t.File != null);
        var top = SkinMesh.Load(topRec.File); var tee = SkinMesh.Load(Catalog.Resolve(g, "", "accs", 0));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        (float[] d, uint[] t, uint[] j, uint[] s, uint[] u, uint[] c, long ms) Run(bool metal)
        {
            Gpu.DisableMetal = !metal;
            using var gp = Measure.MakeGpu(poses.Count); gp.SetPoses(poses);
            sw.Restart();
            var (d, t) = gp.RenderWithIds(top);
            gp.InitLayers(arms.Length);
            gp.RenderToSlice(arms[^1], Gpu.SB); gp.RenderToSlice(ctx, Gpu.SCtx); gp.RenderToSlice(top, Gpu.STop);
            gp.RenderToSlice(null, Gpu.SUForced); gp.RenderToSlice(tee, Gpu.SUTee); gp.RenderToSlice(tee, Gpu.SUSleeve); gp.RenderToSlice(arms[0], Gpu.SChest);
            for (int k = 0; k < arms.Length; k++) gp.RenderToSlice(arms[k], Gpu.SArm0 + k);
            var j = gp.Judge(); var s = gp.Score(dent: 0.015f); var u = gp.ScoreUnder(); var c = gp.ScoreChest();
            Console.WriteLine($"{(gp.Mtl ? "Metal" : "CPU")}: {sw.ElapsedMilliseconds} ms for {arms.Length + 9} renders + judge + score + 2 tile counts");
            return (d, t, j, s, u, c, sw.ElapsedMilliseconds);
        }
        var A = Run(true); var B = Run(false);
        int dd = 0, inf = 0, td = 0; for (int i = 0; i < A.d.Length; i++) { if (float.IsInfinity(A.d[i]) != float.IsInfinity(B.d[i])) inf++; else if (!float.IsInfinity(A.d[i]) && Math.Abs(A.d[i] - B.d[i]) > 0.001f) dd++; if (A.t[i] != B.t[i]) td++; }
        long cov = B.d.Count(x => !float.IsInfinity(x));
        Console.WriteLine($"depth: {inf} coverage mismatches, {dd} depth > 1 mm, of {cov} covered pixels; triangle ids differ on {td}");
        void Cmp(string n, uint[] a, uint[] b) { long sa = a.Sum(x => (long)x), sb = b.Sum(x => (long)x); Console.WriteLine($"{n}: Metal total {sa}, CPU total {sb} ({(sb == 0 ? 0 : 100.0 * (sa - sb) / sb):F2}%), {a.Where((x, i) => x != b[i]).Count()} of {a.Length} counters differ"); }
        Cmp("judge", A.j, B.j); Cmp("score", A.s, B.s); Cmp("under", A.u, B.u); Cmp("chest", A.c, B.c);
        Console.WriteLine($"speed-up: {(double)B.ms / Math.Max(1, A.ms):F1}x");
        break;
    }
    case "judgeview":
    {
        // judgeview <m|f> <poses.json> <top.bin> <armA.bin|rock:N> <armB.bin|rock:N> <out.png> <pose,pose,...>
        // Judge overlay (red = gap, yellow = poke) for two arms on the 28 dense views; row block A above row block B.
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var names = args[7].Split(',');
        var poses = Measure.Poses(sk, g, args[2]).Where(p => names.Contains(p.Name)).ToList();
        var (ids, arms) = Measure.Arms(g);
        SkinMesh Arm(string s) => s.StartsWith("rock:") ? arms[Array.IndexOf(ids, int.Parse(s[5..]))] : WebExport.LoadMesh(s);
        // close-up: JV_VIEWS=h0,h45 (subset), JV_PIX=0.0012, JV_WIN=x0,y0,w,h (metres)
        var views = Preview.DenseViews();
        if (Environment.GetEnvironmentVariable("JV_VIEWS") is string jvv) { var want = jvv.Split(','); views = views.Where(v => want.Contains(v.Name)).ToArray(); }
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        float jpix = float.Parse(Environment.GetEnvironmentVariable("JV_PIX") ?? "0.004", inv);
        var jw = (Environment.GetEnvironmentVariable("JV_WIN") ?? "-0.75,-0.5,1.5,1.7").Split(',').Select(x => float.Parse(x, inv)).ToArray();
        using var dg = new Gpu(views, poses.Count, jpix, jw[0], jw[1], jw[2], jw[3], views.Length);
        dg.SetPoses(poses);
        var bodyD = dg.Render(arms[Array.IndexOf(ids, 15)]);
        var ctxD = dg.Render(SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd"))));
        var topD = dg.Render(WebExport.LoadMesh(args[3]));
        var rows = new List<byte[]> { DebugView.Overlay(dg, bodyD, ctxD, topD, dg.Render(Arm(args[4]))), DebugView.Overlay(dg, bodyD, ctxD, topD, dg.Render(Arm(args[5]))) };
        Png.Write(args[6], dg.AtlasW, dg.AtlasH * 2, rows.SelectMany(r => r).ToArray());
        Console.WriteLine($"{args[6]}: {poses.Count} poses x {views.Length} views, rows: A then B");
        break;
    }
    case "bakeoff":
    {
        // bakeoff <m|f> <poses.json> <keys.txt> <out.jsonl> : every method on every listed top, judged the same way
        char g = args[1][0];
        var sk = Skel.Load(Paths.Yft(g));
        var poses = Measure.Poses(sk, g, args[2]);
        var (ids, arms) = Measure.Arms(g);
        var mc = new Methods.Ctx { Sk = sk, Poses = poses, Body = arms[Array.IndexOf(ids, 15)], Fixed = GenArm.LimbBones(sk) };
        mc.CtxMesh = SkinMesh.Merge("ctx", SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")));
        mc.Limbs = new HashSet<int>(sk.S.Bones.Items.Where(b => (b.Name ?? "").Contains("Arm") || (b.Name ?? "").Contains("Hand") || (b.Name ?? "").Contains("Finger") || (b.Name ?? "").Contains("Elbow")).Select(b => (int)b.Index));
        GenArm.Limbs = mc.Fixed;
        using var gpu = Measure.MakeGpu(poses.Count); mc.Gpu = gpu;
        gpu.SetPoses(poses); gpu.InitLayers(14);
        gpu.RenderToSlice(mc.Body, Gpu.SB); gpu.RenderToSlice(mc.CtxMesh, Gpu.SCtx);
        var tops = Catalog.Tops(g); int V = gpu.Views.Length, P = poses.Count;
        // generalisation test: unseen poses (other clip phases and clips), judged separately; methods never see them
        Gpu tgpu = null; int TP = 0;
        if (Environment.GetEnvironmentVariable("ARMFIT_TESTPOSES") == "1")
        {
            var tp = new List<Pose>();
            void Clip(string dict, string clip, float ph, string name) { try { tp.Add(sk.FromClip(Preview.Ycd(dict), clip, ph, name)); } catch (Exception e) { Console.WriteLine($"test pose {name} skipped: {e.Message}"); } }
            string gen = g == 'm' ? "move_m@generic" : "move_f@generic", mp = g == 'm' ? "move_m@multiplayer" : "move_f@multiplayer";
            foreach (var ph in new[] { 0.125f, 0.375f, 0.625f, 0.875f }) Clip(g == 'm' ? gen : mp, "walk", ph, $"walk_{ph:F3}");
            foreach (var ph in new[] { 0.1f, 0.5f, 0.9f }) Clip(mp, "run", ph, $"run_{ph:F1}");
            Clip(gen, "sprint", 0.7f, "sprint_0.7"); Clip(gen, "idle", 0.5f, "gen_idle"); Clip(gen, "walk_turn_180_l", 0.5f, "turn180");
            Clip(gen, "run_turn_180_l", 0.5f, "runturn180"); Clip(gen, "wstop_l_0", 0.5f, "wstop");
            Clip("missminuteman_1ig_2", "handsup_enter", 0.5f, "handsup_enter"); Clip("missminuteman_1ig_2", "handsup_exit", 0.5f, "handsup_exit");
            Clip("weapons@pistol@", "idle", 0.5f, "pistol_idle");
            Clip("veh@std@ds@base", "steer_lean_left", 0.5f, "steer_left"); Clip("veh@std@ds@base", "steer_lean_right", 0.5f, "steer_right"); Clip("veh@std@ds@base", "horn", 0.5f, "horn");
            tgpu = Measure.MakeGpu(tp.Count); tgpu.SetPoses(tp); tgpu.InitLayers(14); TP = tp.Count;
            tgpu.RenderToSlice(mc.Body, Gpu.SB); tgpu.RenderToSlice(mc.CtxMesh, Gpu.SCtx);
            Console.WriteLine($"test poses: {string.Join(", ", tp.Select(p => p.Name))}");
        }
        var tscores = new Dictionary<string, int[][]>();
        using var w = new StreamWriter(args[4], false);
        var keys = File.ReadAllLines(args[3]).Where(l => l.StartsWith(g + ":")).ToList();
        int done = 0;
        foreach (var key in keys)
        {
            var t = tops.FirstOrDefault(x => x.Key == key); if (t?.File == null) continue;
            var top = SkinMesh.Load(t.File); if (top.IsEmpty) continue;
            var cands = new List<(string name, string kind, SkinMesh mesh, SkinMesh topOv)>();
            for (int i = 0; i < arms.Length; i++) cands.Add(($"Rockstar arm {ids[i]}", "rock", arms[i], null));
            if (t.Custom)
                foreach (var f in Directory.EnumerateFiles(Path.Combine(Catalog.Bundle, "custom_ydd"), $"{Paths.Ped(g)}_{t.Coll}^uppr_*.ydd", SearchOption.AllDirectories).OrderBy(x => x))
                { var m = SkinMesh.Load(f); if (!m.IsEmpty) cands.Add(($"pack arm {Path.GetFileName(f).Split('^')[1]}", "pack", m, null)); }
            var scores = new Dictionary<string, int[][]>();
            tscores.Clear();
            void JudgeOn(Gpu jg, int np, Dictionary<string, int[][]> into, List<(string name, string kind, SkinMesh mesh, SkinMesh topOv)> list, SkinMesh topMesh)
            {
                jg.RenderToSlice(topMesh, Gpu.STop);
                for (int s = 0; s < list.Count; s += 14)
                {
                    var b = list.Skip(s).Take(14).ToList();
                    for (int k = 0; k < 14; k++) jg.RenderToSlice(k < b.Count ? b[k].mesh : null, Gpu.SArm0 + k);
                    var c = jg.Judge();
                    for (int k = 0; k < b.Count; k++)
                        into[b[k].name] = Enumerable.Range(0, np).Select(p => Enumerable.Range(0, 3).Select(m => Enumerable.Range(0, V).Sum(v => (int)c[((0 * 15 + k) * (V * np) + p * V + v) * 3 + m])).ToArray()).ToArray();
                }
            }
            void JudgeBatch(List<(string name, string kind, SkinMesh mesh, SkinMesh topOv)> list, SkinMesh topMesh)
            {
                JudgeOn(gpu, P, scores, list, topMesh);
                if (tgpu != null) JudgeOn(tgpu, TP, tscores, list, topMesh);
            }
            JudgeBatch(cands, top);
            int Cost(int[][] s) => s.Sum(x => x[0] + 3 * x[1] + x[2]);
            var bestRock = cands.Where(c => c.kind == "rock").OrderBy(c => Cost(scores[c.name])).First();
            var gens = Methods.Build(mc, top, bestRock.mesh).Select(x => (name: x.name, kind: "gen", mesh: x.mesh, topOv: x.topOverride)).ToList();
            JudgeBatch(gens.Where(x => x.topOv == null).ToList(), top);
            var saveDir = Environment.GetEnvironmentVariable("ARMFIT_SAVEMESH");
            if (saveDir != null)
            {
                var nm = key.Replace(":", "_"); Directory.CreateDirectory(Path.Combine(saveDir, "mesh"));
                WebExport.Mesh(top, Path.Combine(saveDir, "mesh", $"top_{nm}.bin"));
                foreach (var x in gens) WebExport.Mesh(x.mesh, Path.Combine(saveDir, "mesh", $"m{x.name[..2]}_{nm}.bin"));
            }
            foreach (var x in gens.Where(x => x.topOv != null)) JudgeBatch(new List<(string name, string kind, SkinMesh mesh, SkinMesh topOv)> { x }, x.topOv);
            w.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { key, custom = t.Custom, bestRock = bestRock.name,
                cands = cands.Concat(gens).Where(c => scores.ContainsKey(c.name)).Select(c => new { c.name, c.kind, tris = c.mesh.TriCount, s = scores[c.name],
                    t = tscores.TryGetValue(c.name, out var ts) ? ts : null }) }));
            w.Flush();
            Console.WriteLine($"{++done}/{keys.Count} {key}: {cands.Count + gens.Count} candidates");
            Throttle.Pace();
        }
        break;
    }
    case "run":
    {
        // run <pipeline.json> [--force] [--only key1,key2] : the whole undershirt + torso pipeline (Pipe/Pipeline.cs)
        Environment.ExitCode = ArmFit.Pipe.Pipeline.Run(args);
        break;
    }
    // ---- shirt pipeline passes (see Pipe/*.cs) ----
    case "shirtlayer":
    {
        // shirtlayer <top.bin> <body arm15.bin> <template.bin> <collar ids txt|-> <out.bin> [gap] [floor]
        // env: OFF_SEEN (strict calm map), OFF_SEEN2 (loose all-pose map), PIPE_LOWR, PIPE_HEAD (trousers / head meshes), OFF_* tuning
        var inp = new ArmFit.Pipe.ShirtLayer.Inputs
        {
            Top = ArmFit.Pipe.MeshBin.Load(args[1]), Body = ArmFit.Pipe.MeshBin.Load(args[2]), Template = ArmFit.Pipe.MeshBin.Load(args[3]),
            CollarIds = args[4] == "-" ? null : File.ReadAllLines(args[4]).Where(l => l.Trim().Length > 0).Select(int.Parse).ToArray(),
        };
        if (args.Length > 6) inp.Gap = double.Parse(args[6], System.Globalization.CultureInfo.InvariantCulture);
        if (args.Length > 7) inp.Floor = double.Parse(args[7], System.Globalization.CultureInfo.InvariantCulture);
        var lp = Environment.GetEnvironmentVariable("PIPE_LOWR"); if (!string.IsNullOrEmpty(lp) && File.Exists(lp)) inp.Lowr = ArmFit.Pipe.MeshBin.Load(lp);
        var hp = Environment.GetEnvironmentVariable("PIPE_HEAD"); if (!string.IsNullOrEmpty(hp) && File.Exists(hp)) inp.Head = ArmFit.Pipe.MeshBin.Load(hp);
        var s1 = Environment.GetEnvironmentVariable("OFF_SEEN"); if (!string.IsNullOrEmpty(s1) && File.Exists(s1)) inp.SeenCalm = ArmFit.Pipe.ShirtCut.LoadSeen(s1);
        var s2 = Environment.GetEnvironmentVariable("OFF_SEEN2"); if (!string.IsNullOrEmpty(s2) && File.Exists(s2)) inp.SeenAll = ArmFit.Pipe.ShirtCut.LoadSeen(s2);
        var o = ArmFit.Pipe.ShirtLayer.Run(inp, out var info); o.Save(args[5]);
        Console.WriteLine($"{args[5]} {info}");
        break;
    }
    case "wxfer":
    {
        // wxfer <top.bin> <shirt.bin> <out.bin> : bone weights from the top's surface
        ArmFit.Pipe.WeightXfer.Run(ArmFit.Pipe.MeshBin.Load(args[1]), ArmFit.Pipe.MeshBin.Load(args[2])).Save(args[3]);
        Console.WriteLine($"{args[3]} written");
        break;
    }
    case "shirttrim":
    {
        // shirttrim <top.bin> <shirt.bin> <template.bin> <head.bin|-> <neck clearance 0|1> <out.bin>
        var o = ArmFit.Pipe.ShirtTrim.Run(ArmFit.Pipe.MeshBin.Load(args[1]), ArmFit.Pipe.MeshBin.Load(args[2]), ArmFit.Pipe.MeshBin.Load(args[3]),
            args[4] == "-" ? null : ArmFit.Pipe.MeshBin.Load(args[4]), args[5] == "1");
        o.Save(args[6]); Console.WriteLine($"{args[6]} written");
        break;
    }
    case "shirtcheck": Environment.ExitCode = ArmFit.Pipe.ShirtCheck.Run(args); break;
    case "shirtcut":
    {
        // shirtcut <template.bin> <collar ids txt|-> <shirt.bin> <seen strict> <seen loose> <out.bin> <top.bin|-> <cut sleeves 0|1>
        var tpl = ArmFit.Pipe.MeshBin.Load(args[1]);
        var cids = args[2] == "-" ? null : File.ReadAllLines(args[2]).Where(l => l.Trim().Length > 0).Select(int.Parse).ToArray();
        var o = ArmFit.Pipe.ShirtCut.Run(tpl, cids, ArmFit.Pipe.MeshBin.Load(args[3]), ArmFit.Pipe.ShirtCut.LoadSeen(args[4]), ArmFit.Pipe.ShirtCut.LoadSeen(args[5]),
            args[7] == "-" ? null : ArmFit.Pipe.MeshBin.Load(args[7]), args[8] == "1", out var info, lowr: args.Length > 9 ? ArmFit.Pipe.MeshBin.Load(args[9]) : null);
        o.Save(args[6]); Console.WriteLine($"{args[6]} {info}");
        break;
    }
    case "subdiv":
    {
        // subdiv <in.bin> <out.bin> <levels> [parents.json]
        var (m, par) = ArmFit.Pipe.Subdiv.Run(ArmFit.Pipe.MeshBin.Load(args[1]), int.Parse(args[3]));
        m.Save(args[2]);
        if (args.Length > 4) SafeFile.WriteAllText(args[4], "[" + string.Join(", ", par.Select(p => $"[{p[0]}, {p[1]}]")) + "]");
        Console.WriteLine($"{args[2]} {m.VC} verts {m.TC} tris");
        break;
    }
    case "collarids":
    {
        // collarids <template.bin> <torso arm15.bin> <out.txt>
        var ids = ArmFit.Pipe.Collar.Ids(ArmFit.Pipe.MeshBin.Load(args[1]), ArmFit.Pipe.MeshBin.Load(args[2]));
        SafeFile.WriteAllLines(args[3], ids.Select(i => i.ToString())); Console.WriteLine($"{args[3]} {ids.Length} collar vertices");
        break;
    }
    case "vtorso":
    {
        // vtorso <arm15.bin> <partial arm.bin> <button-up template.bin> <fitted shirt.bin> <top.bin> <out.bin> : one top's
        // button-up torso with the skin its V shows (as the pipeline builds it)
        var arm15 = ArmFit.Pipe.MeshBin.Load(args[1]);
        var open = ArmFit.Pipe.NeckArm.Open(arm15, ArmFit.Pipe.MeshBin.Load(args[4]), ArmFit.Pipe.MeshBin.Load(args[5]));
        var o = ArmFit.Pipe.NeckArm.Run(arm15, ArmFit.Pipe.MeshBin.Load(args[2]), ArmFit.Pipe.MeshBin.Load(args[3]), extra: open);
        o.Save(args[6]); Console.WriteLine($"{args[6]}: {open.Count(x => x)} open triangles, {o.TC} triangles");
        break;
    }
    case "neckarm":
    {
        // neckarm <arm15.bin> <partial arm.bin> <shirt template.bin> <out.bin> [rings]
        var o = ArmFit.Pipe.NeckArm.Run(ArmFit.Pipe.MeshBin.Load(args[1]), ArmFit.Pipe.MeshBin.Load(args[2]), ArmFit.Pipe.MeshBin.Load(args[3]), args.Length > 5 ? int.Parse(args[5]) : 2);
        o.Save(args[4]); Console.WriteLine($"{args[4]} {o.TC} triangles");
        break;
    }
    case "armsubset":
    {
        // armsubset <arm15.bin> <other arm.bin> <out.bin> : the other arm's triangles on arm 15's vertices
        var o = ArmFit.Pipe.NeckArm.SubsetOf(ArmFit.Pipe.MeshBin.Load(args[1]), ArmFit.Pipe.MeshBin.Load(args[2]));
        o.Save(args[3]); Console.WriteLine($"{args[3]} {o.TC} triangles");
        break;
    }
    case "ymtbuild":
    {
        // ymtbuild <template.ymt> <collection> <component> <tex counts comma list> <out.ymt>
        var data = ArmFit.Pipe.YmtWriter.Build(args[1], args[2], int.Parse(args[3]), args[4].Split(',').Select(int.Parse).ToArray());
        SafeFile.WriteAllBytes(args[5], data); Console.WriteLine($"{args[5]} {data.Length} bytes");
        break;
    }
    case "ymtxml":
    {
        // ymtxml <in.ymt> <out.xml> : CodeWalker XML of a .ymt (inspection)
        SafeFile.Save(ArmFit.Pipe.Packs.YmtXml(args[1]), args[2]); Console.WriteLine($"{args[2]} written");
        break;
    }
    case "resolve":
    {
        // resolve <m|f> <coll> <comp> <local>
        Console.WriteLine(Catalog.Resolve(args[1][0], args[2] == "base" ? "" : args[2], args[3], int.Parse(args[4])));
        break;
    }
    case "shot":
    {
        // shot <m|f> <item.ydd> <colour.ytd|-> <out.webp|.png> [body part=file ...] : one studio picture of an item
        // body parts: head=, torso=, legs=, feet= (ydd files); env ARMFIT_POSES_CALM = game-captured calm poses (idle used)
        char g = args[1][0]; var sk = Skel.Load(Paths.Yft(g));
        var poses = Environment.GetEnvironmentVariable("ARMFIT_POSES_CALM") ?? DataFolder.CalmPoses(g);
        var pose = sk.FromGameCapture(poses).poses.First(p => p.Name == "idle");
        var body = args.Skip(5).Select(a => a.Split('=', 2)).ToDictionary(a => a[0], a => a[1]);
        var taker = new ArmFit.Pipe.Pictures(sk, pose, p => body.TryGetValue(p, out var f) ? ArmFit.Pipe.Studio.ReadResource(f) : (null, null));
        string item = args[2], ytd = args[3];
        var it = new ArmFit.Pipe.ItemRef { Gender = g, Coll = "x", Comp = ArmFit.Pipe.Pictures.Comp(item), Ydd = () => ArmFit.Pipe.Studio.ReadResource(item) };
        // with=<ydd>|<ytd> : more clothing worn in the same picture (the generated undershirt)
        // flat:RRGGBB in place of a texture: one plain colour (diagnostic renders: gaps and overlaps show at once)
        static ArmFit.Pipe.Tex Colour(string t)
        {
            if (t == null || t == "-") return null;
            if (!t.StartsWith("flat:")) return ArmFit.Pipe.Pictures.LoadYtd(t);
            int v = Convert.ToInt32(t[5..], 16); var px = new byte[16 * 4];
            for (int i = 0; i < 16; i++) { px[i * 4] = (byte)(v & 255); px[i * 4 + 1] = (byte)((v >> 8) & 255); px[i * 4 + 2] = (byte)(v >> 16); px[i * 4 + 3] = 255; }
            return new ArmFit.Pipe.Tex { W = 4, H = 4, Px = px };
        }
        foreach (var w in body.Where(kv => kv.Key.StartsWith("with")).Select(kv => kv.Value.Split('|')))
        { var (wy, wt) = (w[0], w.Length > 1 ? w[1] : null); it.With.Add((wy, () => Colour(wt))); }
        it.Colours.Add(("a", () => Colour(ytd)));
        var s = new ArmFit.Pipe.Shot();
        if (int.TryParse(Environment.GetEnvironmentVariable("SHOT_SIZE"), out var sz)) s.Size = sz;
        // SHOT_YAW: degrees the camera turns round the ped (180 = back)
        double? yaw = double.TryParse(Environment.GetEnvironmentVariable("SHOT_YAW"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var yw) ? yw : null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var res = taker.Take(it, s, null, yaw);
        if (res.Skipped != null) { Console.WriteLine("no picture: " + res.Skipped); break; }
        foreach (var n in res.Notes) Console.WriteLine("note: " + n);
        var px = res.Pictures[0].rgba;
        if (args[4].EndsWith(".png")) ArmFit.Pipe.Studio.SavePngOver(args[4], px, s.Size, s.Size);
        else ArmFit.Pipe.Studio.SaveWebp(args[4], px, s.Size, s.Size);
        Console.WriteLine($"{args[4]} ({sw.ElapsedMilliseconds} ms)");
        break;
    }
    case "views": Environment.ExitCode = ArmFit.Pipe.Views.Run(args); break;
    case "scene": Environment.ExitCode = ArmFit.Pipe.Scene.Run(args); break;
    case "shape": Environment.ExitCode = ArmFit.Pipe.ShapeEdit.Run(args); break;
    case "problemzip": Environment.ExitCode = ArmFit.Pipe.ProblemZip.Run(args); break;
    case "classify": Environment.ExitCode = ArmFit.Pipe.Classify.Run(args); break;
    case "jobwords": ArmFit.Pipe.JobWords.Check(args[1]); break;
    case "import": Environment.ExitCode = ArmFit.Pipe.Import.Run(args); break;
    case "matchfile": ArmFit.Pipe.MatchFile.Check(args[1], args[2]); break;
    case "torsocheck": ArmFit.Pipe.FitTorsos.Check(args[1]); break;
    case "apply": Environment.ExitCode = ArmFit.Pipe.Apply.Run(args); break;
    case "layoutdiff": Environment.ExitCode = ArmFit.Pipe.Layout.Diff(args); break;
    case "pictures": Environment.ExitCode = ArmFit.Pipe.PictureRun.Run(args); break;
    case "optimise": Environment.ExitCode = ArmFit.Pipe.Optimise.Run(args); break;
    case "extract": Environment.ExitCode = ArmFit.Pipe.Extract.Run(args); break;
    case "parcel": Environment.ExitCode = ArmFit.Pipe.Parcel.Run(args); break;
    case "gen9": Environment.ExitCode = ArmFit.Pipe.Enhanced.Run(args); break;
    case "merge": Environment.ExitCode = ArmFit.Pipe.Merge.Run(args); break;
    case "thumbs":
    {
        // thumbs <in dir> <out dir> [size 256] [quality 75] : every .webp under <in dir> again under <out dir> (same
        // relative path), shrunk to fit size x size, lossy WebP. Item pictures for an in-game menu: every player
        // downloads them, so they stay small (the full pictures stay for inventories).
        string src = args[1], dst = args[2]; int size = args.Length > 3 ? int.Parse(args[3]) : 256, q = args.Length > 4 ? int.Parse(args[4]) : 75;
        var list = Directory.EnumerateFiles(src, "*.webp", SearchOption.AllDirectories).ToList();
        long before = 0, after = 0; int n = 0, done = 0;
        ArmFit.Pipe.Nd.ParallelFor(list.Count, i =>
        {
            var f = list[i]; var to = Path.Combine(dst, Path.GetRelativePath(src, f));
            using var bmp = SkiaSharp.SKBitmap.Decode(f); if (bmp == null) return;
            float k = Math.Min(1f, size / (float)Math.Max(bmp.Width, bmp.Height));
            int w = Math.Max(1, (int)Math.Round(bmp.Width * k)), h = Math.Max(1, (int)Math.Round(bmp.Height * k));
            using var small = bmp.Resize(new SkiaSharp.SKImageInfo(w, h, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul), new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear, SkiaSharp.SKMipmapMode.Nearest));
            ArmFit.Pipe.Studio.SaveWebp(to, small.Bytes, w, h, q);
            Interlocked.Add(ref before, new FileInfo(f).Length); Interlocked.Add(ref after, new FileInfo(to).Length); Interlocked.Increment(ref n);
            int d = Interlocked.Increment(ref done); if (d % 200 == 0) Console.WriteLine($"progress: thumbnails {d * 100 / list.Count}%");
        });
        Console.WriteLine($"thumbs: {n} pictures, {before / 1048576.0:F0} MB -> {after / 1048576.0:F0} MB");
        break;
    }
    case "lodinfo":
    {
        // lodinfo <file.ydd ...> : each drawable's level-of-detail distances and triangle counts per level
        foreach (var f in args.Skip(1))
        {
            var (d, e) = ArmFit.Pipe.Studio.ReadResource(f); var y = new CodeWalker.GameFiles.YddFile(); y.Load(d, e);
            foreach (var dr in y.Drawables)
            {
                int Tri(CodeWalker.GameFiles.DrawableModel[] ms) => ms == null ? 0 : ms.Sum(m => m.Geometries.Sum(g => g.IndexBuffer.Indices.Length / 3));
                var etex = dr.ShaderGroup?.TextureDictionary?.Textures?.data_items;
                Console.WriteLine($"{Path.GetFileName(f)}: embedded textures {etex?.Length ?? 0} [{string.Join(",", (etex ?? Array.Empty<CodeWalker.GameFiles.Texture>()).Select(t => t.Name + ":" + t.Width + "x" + t.Height + ":" + t.Levels))}]; lod dist high {dr.LodDistHigh} med {dr.LodDistMed} low {dr.LodDistLow} vlow {dr.LodDistVlow}; triangles {Tri(dr.DrawableModels?.High)}/{Tri(dr.DrawableModels?.Med)}/{Tri(dr.DrawableModels?.Low)}/{Tri(dr.DrawableModels?.VLow)}");
            }
        }
        break;
    }
    case "ytdinfo":
        // ytdinfo <files.ytd|.ydd...> : every texture's name, format, size, mip levels, stride and the data bytes CodeWalker
        // reads for it (for a .ydd the textures embedded in it), and the file's memory
        foreach (var f in args.Skip(1))
        {
            var (d, e) = ArmFit.Pipe.Studio.ReadResource(f);
            CodeWalker.GameFiles.Texture[] texs;
            if (f.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
            {
                var yd = new CodeWalker.GameFiles.YddFile(); yd.Load(d, e);
                texs = (yd.Drawables ?? Array.Empty<CodeWalker.GameFiles.Drawable>()).SelectMany(dr => dr?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<CodeWalker.GameFiles.Texture>()).ToArray();
            }
            else { var y = new CodeWalker.GameFiles.YtdFile(); y.Load(d, e); texs = y.TextureDict?.Textures?.data_items ?? Array.Empty<CodeWalker.GameFiles.Texture>(); }
            Console.WriteLine($"{Path.GetFileName(f)}: {ArmFit.Pipe.Rsc.Memory(File.ReadAllBytes(f)) / 1048576.0:F1} MiB");
            foreach (var t in texs)
                Console.WriteLine($"   {t.Name}: {t.Format} {t.Width}x{t.Height}, {t.Levels} levels, stride {t.Stride}, data {t.Data?.FullData?.Length ?? 0} bytes");
        }
        break;
    case "ytdalpha":
    {
        // ytdalpha <file.ytd> <out.png> : the first texture's colour (left) and its alpha channel as grey (right)
        var (d, e) = ArmFit.Pipe.Studio.ReadResource(args[1]); var y = new CodeWalker.GameFiles.YtdFile(); y.Load(d, e);
        var t = y.TextureDict.Textures.data_items[0]; var px = CodeWalker.Utils.DDSIO.GetPixels(t, 0); int W = t.Width, H = t.Height;
        var rgb = new byte[W * 2 * H * 3]; long a255 = 0, a0 = 0;
        for (int yy = 0; yy < H; yy++) for (int xx = 0; xx < W; xx++)
        {
            int si = (yy * W + xx) * 4, di = (yy * W * 2 + xx) * 3, da = (yy * W * 2 + W + xx) * 3; byte al = px[si + 3];
            rgb[di] = px[si + 2]; rgb[di + 1] = px[si + 1]; rgb[di + 2] = px[si]; rgb[da] = rgb[da + 1] = rgb[da + 2] = al;
            if (al == 255) a255++; else if (al == 0) a0++;
        }
        Png.Write(args[2], W * 2, H, rgb);
        Console.WriteLine($"{t.Name} {W}x{H} {t.Format}: alpha 255 {a255 * 100.0 / (W * H):F1}%, alpha 0 {a0 * 100.0 / (W * H):F1}%");
        break;
    }
    case "ytdmips":
    {
        // ytdmips <file.ytd> [out.png] : each texture's mip levels, every level decoded; optional sheet of the levels
        var (d, e) = ArmFit.Pipe.Studio.ReadResource(args[1]); var y = new CodeWalker.GameFiles.YtdFile(); y.Load(d, e);
        foreach (var t in y.TextureDict.Textures.data_items)
        {
            var ok = Enumerable.Range(0, t.Levels).Select(l => CodeWalker.Utils.DDSIO.GetPixels(t, l) != null).ToList();
            Console.WriteLine($"{t.Name}: {t.Width}x{t.Height} {t.Format}, {t.Levels} levels, decoded {ok.Count(x => x)}/{t.Levels}");
            if (args.Length > 2)
            {
                int W = t.Width + t.Width / 2, H = t.Height; var rgb = new byte[W * H * 3]; Array.Fill(rgb, (byte)200); int x0 = 0, y0 = 0;
                for (int l = 0; l < t.Levels; l++)
                {
                    int w = Math.Max(1, t.Width >> l), h = Math.Max(1, t.Height >> l); var px = CodeWalker.Utils.DDSIO.GetPixels(t, l);
                    if (l == 1) { x0 = t.Width; y0 = 0; }
                    for (int yy = 0; yy < h; yy++) for (int xx = 0; xx < w; xx++) { int si = (yy * w + xx) * 4, di = ((y0 + yy) * W + x0 + xx) * 3; if (di + 2 < rgb.Length) { rgb[di] = px[si + 2]; rgb[di + 1] = px[si + 1]; rgb[di + 2] = px[si]; } }
                    if (l >= 1) y0 += h;
                }
                Png.Write(args[2], W, H, rgb); break;
            }
        }
        break;
    }
    case "texfix":
        // texfix <maxSize|0> <off|light|balanced|small> <files.ytd...> : texture settings on files, in place
        foreach (var f in args.Skip(3))
        {
            try {
            var (n, b, a, m0, m1) = ArmFit.Pipe.Fixes.Textures(f, new ArmFit.Pipe.Fixes.TextureSettings(int.Parse(args[1]), args[2], true));
            Console.WriteLine($"{Path.GetFileName(f)}: {n} textures changed; video memory {m0 / 1024} KB -> {m1 / 1024} KB, file {b / 1024} KB -> {a / 1024} KB");
            } catch (ArmFit.Pipe.Fixes.KeepException e) { Console.WriteLine($"{Path.GetFileName(f)}: kept: {e.Message}"); }
        }
        break;
    case "gloves":
    {
        // gloves <m|f> <manifest.csv> <out.json> : which game arm models (component 3) are gloves, which base arm (0-15)
        // each one is made for, and which of them are the same glove (same hand mesh) on different arms.
        // Hand = vertices weighted at least half to the hand and finger bones; arm = the rest of the arm bones.
        char g = args[1][0]; string gender = g == 'm' ? "male" : "female", ped = g == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
        var HAND = new bool[256]; for (int b = 42; b <= 64; b++) HAND[b] = true; for (int b = 71; b <= 93; b++) HAND[b] = true;
        var ARM = new bool[256]; foreach (var b in new[] { 40, 41, 65, 69, 70, 94 }) ARM[b] = true;
        (ArmFit.Pipe.V3[] arm, ArmFit.Pipe.V3[] hand) Parts(SkinMesh m)
        {
            var a = new List<ArmFit.Pipe.V3>(); var h = new List<ArmFit.Pipe.V3>();
            for (int v = 0; v < m.VertexCount; v++)
            {
                double wh = 0, wa = 0;
                for (int k = 0; k < 4; k++) { int b = m.I[v * 4 + k]; double w = m.W[v * 4 + k] / 255.0; if (HAND[b]) wh += w; else if (ARM[b]) wa += w; }
                var p = new ArmFit.Pipe.V3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
                if (wh >= 0.5) h.Add(p); else if (wa >= 0.5) a.Add(p);
            }
            return (a.ToArray(), h.ToArray());
        }
        double Mean(ArmFit.Pipe.V3[] from, ArmFit.Pipe.KdTree to) { if (from.Length == 0) return 1; double s = 0; foreach (var p in from) s += to.Nearest(p).d; return s / from.Length; }
        double Sym(ArmFit.Pipe.V3[] a, ArmFit.Pipe.KdTree ta, ArmFit.Pipe.V3[] b, ArmFit.Pipe.KdTree tb) => Math.Max(Mean(a, tb), Mean(b, ta));
        // base arms
        var bases = new List<(int n, ArmFit.Pipe.V3[] arm, ArmFit.Pipe.KdTree ta, ArmFit.Pipe.V3[] hand, ArmFit.Pipe.KdTree th)>();
        for (int n = 0; n < 16; n++)
        {
            var f = Paths.BaseArm(g, n); if (!File.Exists(f)) continue;
            var (a, h) = Parts(SkinMesh.Load(f));
            bases.Add((n, a, a.Length > 0 ? new ArmFit.Pipe.KdTree(a) : null, h, h.Length > 0 ? new ArmFit.Pipe.KdTree(h) : null));
        }
        var rows = File.ReadAllLines(args[2]).Skip(0).Select(l => l.Split(',')).Where(r => r.Length > 5 && r[0] == $"\"{gender}\"" && r[2] == "\"uppr\"").ToList();
        var outRows = new List<Dictionary<string, object>>(); var styles = new List<(ArmFit.Pipe.V3[] hand, ArmFit.Pipe.KdTree th)>();
        foreach (var r in rows)
        {
            string folder = r[1].Trim('"'), file = r[3].Trim('"');
            var mm = System.Text.RegularExpressions.Regex.Match(file, @"^uppr_(\d+)_"); if (!mm.Success) continue;
            int li = int.Parse(mm.Groups[1].Value);
            string coll = folder == "base" ? "" : folder.Substring(ped.Length + 1);
            var path = Path.Combine(Paths.Rock, gender, folder, file); if (!File.Exists(path)) continue;
            SkinMesh m; try { m = SkinMesh.Load(path); } catch { continue; }
            if (m == null || m.IsEmpty) continue;
            var (a, h) = Parts(m); if (h.Length < 20) continue;
            var ta = a.Length > 0 ? new ArmFit.Pipe.KdTree(a) : null; var th = new ArmFit.Pipe.KdTree(h);
            int best = -1; double bd = double.MaxValue;
            foreach (var b in bases) { if (b.ta == null || ta == null) continue; double d = Sym(a, ta, b.arm, b.ta); if (d < bd) { bd = d; best = b.n; } }
            var bb = bases.FirstOrDefault(x => x.n == best);
            double hd = bb.th != null ? Sym(h, th, bb.hand, bb.th) : 1;
            bool glove = hd > 0.0015;
            int style = -1;
            if (glove)
            {
                for (int s = 0; s < styles.Count && style < 0; s++) if (Sym(h, th, styles[s].hand, styles[s].th) < ArmFit.Pipe.Nd.Env("GLOVE_STYLE_MM", 0.6) / 1000) style = s;
                if (style < 0) { style = styles.Count; styles.Add((h, th)); }
            }
            outRows.Add(new() { ["coll"] = coll, ["li"] = li, ["base"] = best, ["armMm"] = Math.Round(bd * 1000, 2), ["handMm"] = Math.Round(hd * 1000, 2), ["glove"] = glove, ["style"] = style });
        }
        SafeFile.WriteAllText(args[3], System.Text.Json.JsonSerializer.Serialize(new { gender = g.ToString(), styles = styles.Count, items = outRows }));
        Console.WriteLine($"{outRows.Count} arm models, {outRows.Count(x => (bool)x["glove"])} gloves in {styles.Count} styles");
        break;
    }
    case "bones":
        // bones <m|f> : skeleton bone index, tag and name
        foreach (var b in Skel.Load(Paths.Yft(args[1][0])).S.Bones.Items) Console.WriteLine($"{b.Index}	{b.Tag}	{b.Name}");
        break;
    case "vfill":
        // vfill <arm15.bin> <base.bin> <top.bin> <out.bin> : the base torso plus the neck and chest skin seen through the
        // top's own opening at the neck (its V), cut at the bottom of the V (GloveV.VTriangles with the top as template)
        {
            var a15 = ArmFit.Pipe.MeshBin.Load(args[1]); var bas = ArmFit.Pipe.MeshBin.Load(args[2]);
            var v = ArmFit.Pipe.GloveV.VTriangles(a15, ArmFit.Pipe.MeshBin.Load(args[3]));
            var have = new HashSet<(int, int, int)>(); var tris = new List<int>(bas.T);
            for (int t = 0; t < bas.TC; t++) have.Add((bas.T[t * 3], bas.T[t * 3 + 1], bas.T[t * 3 + 2]));
            int added = 0; for (int t = 0; t < v.Length / 3; t++) if (have.Add((v[t * 3], v[t * 3 + 1], v[t * 3 + 2]))) { tris.AddRange(new[] { v[t * 3], v[t * 3 + 1], v[t * 3 + 2] }); added++; }
            bas.WithTris(tris.ToArray()).Save(args[4]); Console.WriteLine($"{args[4]}: {bas.TC} base triangles + {added} neck and V triangles");
        }
        break;
    case "chestopen":
        // chestopen <arm15.bin> <top.bin...> : share of the front chest each top leaves bare (ChestCover.Open)
        { var a15 = ArmFit.Pipe.MeshBin.Load(args[1]); foreach (var f in args.Skip(2)) { var top = ArmFit.Pipe.MeshBin.Load(f); bool worn = ArmFit.Pipe.ChestCover.Layered(a15, top, out var why); Console.WriteLine($"{Path.GetFileName(f)}	{ArmFit.Pipe.ChestCover.Open(a15, top):F3}	{worn}	{why}"); } }
        break;
    case "armneed":
        // armneed <arm15.bin> <top.bin...> : per top the tight-top gap (m) and the chest/neck triangles seen past it (V fill)
        {
            var a15 = ArmFit.Pipe.MeshBin.Load(args[1]);
            var files = args.Skip(2).ToArray(); var res = new string[files.Length];
            System.Threading.Tasks.Parallel.For(0, files.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = ArmFit.Throttle.Workers }, i =>
            {
                var top = ArmFit.Pipe.MeshBin.Load(files[i]);
                res[i] = $"{Path.GetFileName(files[i])}	{ArmFit.Pipe.ChestCover.Gap(a15, top):F4}	{ArmFit.Pipe.GloveV.VTriangles(a15, top).Length / 3}";
            });
            foreach (var r in res) Console.WriteLine(r);
        }
        break;
    case "fixweights":
        // fixweights <arm15.bin> <in.ydd> <out.ydd | -> [far m=0.25] : see Pipe/FarWeights ("-": scan only, lists the vertices)
        {
            var skin = ArmFit.Pipe.FarWeights.ArmSkin(ArmFit.Pipe.MeshBin.Load(args[1]));
            double far = args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 0.25;
            bool scan = args[3] == "-";
            int n = ArmFit.Pipe.FarWeights.Fix(skin, args[2], scan ? null : args[3], far, scan ? Console.WriteLine : null);
            Console.WriteLine(n == 0 ? $"{args[2]}: nothing to fix" : scan ? $"{args[2]}: {n} vertices far from their arm (scan only)" : $"{args[3]}: {n} vertices took the weights of their nearest healthy neighbour");
        }
        break;
    case "thinarm":
        // thinarm <arm.bin> <top.bin> <out.bin> [margin m] [<m|f> <calm poses.json>] : the arm made thinner inside the top's
        // slim sleeves (ThinArm); with poses, the fit's whole chain (FitArm.Thin)
        {
            var arm = ArmFit.Pipe.MeshBin.Load(args[1]); var top = ArmFit.Pipe.MeshBin.Load(args[2]);
            double margin = args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 0.006;
            string inf; var o = args.Length > 6
                ? ArmFit.Pipe.FitArm.Thin(arm, top, Skel.Load(Paths.Yft(args[5][0])).FromGameCapture(args[6]).poses, out inf, margin)
                : ArmFit.Pipe.ThinArm.Make(arm, top, out inf, margin);
            o.Save(args[3]); Console.WriteLine($"{args[3]}: {inf}");
        }
        break;
    case "opening":
        // opening <arm.bin> <top.bin> : the skin vertices that belong to the top's opening (FitArm.Opening), one line of numbers
        Console.WriteLine("opening: " + string.Join(" ", ArmFit.Pipe.FitArm.Opening(ArmFit.Pipe.MeshBin.Load(args[1]), ArmFit.Pipe.MeshBin.Load(args[2])))); break;
    case "seethrough":
    {
        // seethrough <top.ydd> <out.bin> : the top without its see-through cloth (SeeThrough.Solid), with the colour textures beside it
        var top = ArmFit.Pipe.FitArm.Joined(ArmFit.Pipe.Studio.LoadYdd(args[1], null)); var solid = ArmFit.Pipe.SeeThrough.Solid(top, args[1], ArmFit.Pipe.SeeThrough.Textures(args[1])) ?? top;
        solid.Save(args[2]); Console.WriteLine($"{solid.TC} of {top.TC} triangles are solid");
        break;
    }
    case "lacks":
        // lacks <body.bin> <top.bin> <the top's solid part.bin> <head.bin> <arm.bin>... : cm2 of skin each arm misses in the bind pose (FitArm.Missing)
        Console.WriteLine("lacks: " + string.Join(" ", ArmFit.Pipe.FitArm.Missing(ArmFit.Pipe.MeshBin.Load(args[1]), ArmFit.Pipe.MeshBin.Load(args[2]), ArmFit.Pipe.MeshBin.Load(args[4]), new Pose { Name = "bind", Skin = Array.Empty<SharpDX.Matrix>() },
            args.Skip(5).Select(ArmFit.Pipe.MeshBin.Load), ArmFit.Pipe.MeshBin.Load(args[3])).Select(x => (x * 1e4).ToString("F0")))); break;
    case "sleevehidden":
    case "sleevefilled":
    {
        // sleevehidden <arm.bin> <top.bin>... : the skin vertices deep inside the sleeves of all these tops, in the bind pose (SleeveCut.Hidden), one line of numbers
        // sleevefilled <arm.bin> <top.bin> <full arm.bin> <out.bin> : the arm with its own size back inside the hem (SleeveCut.Filled), in the bind pose
        var rest = new Pose { Name = "rest", Skin = Enumerable.Repeat(SharpDX.Matrix.Identity, 256).ToArray(), Joint = new SharpDX.Vector3[256] };
        if (args[0] == "sleevefilled")
        {
            ArmFit.Pipe.SleeveCut.Filled(ArmFit.Pipe.MeshBin.Load(args[1]), ArmFit.Pipe.MeshBin.Load(args[3]), new[] { ArmFit.Pipe.MeshBin.Load(args[2]) }, new[] { rest }).Save(args[4]); break;
        }
        var gone = ArmFit.Pipe.SleeveCut.Hidden(ArmFit.Pipe.MeshBin.Load(args[1]), args.Skip(2).Select(ArmFit.Pipe.MeshBin.Load), new[] { rest });
        Console.WriteLine("hidden: " + string.Join(" ", Enumerable.Range(0, gone.Length).Where(v => gone[v]))); break;
    }
    case "slimsleeve":
        // slimsleeve <arm15.bin> <top.bin...> : the slim-sleeve test of the torso choice
        { var arm = ArmFit.Pipe.MeshBin.Load(args[1]); foreach (var f in args.Skip(2)) Console.WriteLine($"{Path.GetFileName(f)}	{ArmFit.Pipe.Pipeline.IsSlimSleeve(ArmFit.Pipe.MeshBin.Load(f), arm)}"); }
        break;
    case "fixfile":
        // fixfile <file.ydd|file.ytd> : split oversized model parts / add missing mipmaps, in place
        foreach (var f in args.Skip(1))
            Console.WriteLine(f.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) ? $"{f}: {ArmFit.Pipe.Fixes.SplitParts(f)} parts split" : $"{f}: {ArmFit.Pipe.Fixes.AddMips(f)} textures got mipmaps");
        break;
    case "buildcheck":
    {
        // buildcheck <gta folder> <build> <scan_m.json|scan_f.json> <m|f> : game tops' drawable numbers on a build, against an
        // in-game scan (each top's real number, collection and local index, read in game on that build)
        var g = ArmFit.Pipe.GameFiles.Open(args[1]); var (bb, bn) = g.SetBuild(int.Parse(args[2]));
        var mine = ArmFit.Pipe.Pictures.FromGame(g, args[4][0]).Where(i => i.Comp == "jbib").ToDictionary(i => (i.Coll == "base" ? "" : i.Coll.ToLowerInvariant(), i.Index), i => i.Global);
        if (args.Length > 5)
        {
            // pack folders in the server's ensure order: their tops are checked too
            var notes = new List<string>();
            foreach (var i in ArmFit.Pipe.Pictures.FromFolders(args.Skip(5), args[4][0], ArmFit.Pipe.Pictures.GameCounts(g, args[4][0]), notes).Where(i => i.Comp == "jbib"))
                mine[(i.Coll.ToLowerInvariant(), i.Index)] = i.Global;
            foreach (var n in notes) Console.WriteLine("note: " + n);
        }
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[3]));
        int ok = 0, bad = 0, missing = 0; var badColl = new Dictionary<string, int>();
        foreach (var t in doc.RootElement.GetProperty("tops").EnumerateArray())
        {
            string coll = t.GetProperty("coll").GetString().ToLowerInvariant(); int li = t.GetProperty("localIndex").GetInt32(), top = t.GetProperty("top").GetInt32();
            if (!mine.TryGetValue((coll, li), out var gl)) { missing++; continue; }
            if (gl == top) ok++; else { bad++; badColl[coll] = badColl.GetValueOrDefault(coll) + 1; if (bad <= 5) Console.WriteLine($"  {coll}:{li} game {top}, mine {gl}"); }
        }
        Console.WriteLine($"build {bb} ({bn}): {ok} tops numbered right, {bad} wrong, {missing} not game tops (packs) or not found");
        foreach (var kv in badColl) Console.WriteLine($"  wrong in {kv.Key}: {kv.Value}");
        Console.WriteLine($"  my game tops: {mine.Count}, highest number {mine.Values.Max()}");
        if (Environment.GetEnvironmentVariable("BUILDCHECK_ORDER") == "1")
            foreach (var c in ArmFit.Pipe.Pictures.FromGame(g, args[4][0]).Where(i => i.Comp == "jbib").GroupBy(i => i.Coll).OrderBy(c => c.Min(i => i.Global))) Console.WriteLine($"  {c.Min(i => i.Global),4} {c.Key} ({c.First().Pack})");
        break;
    }
    case "tattoos": Environment.ExitCode = ArmFit.Pipe.Tattoos.Run(args); break;
    case "gamels":
    {
        // gamels <gta folder> <folder regex> <file regex> [out dir] : list (and optionally copy out) ped files from the game
        var g = ArmFit.Pipe.GameFiles.Open(args[1]);
        var fr = new System.Text.RegularExpressions.Regex(args[2], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var nr = new System.Text.RegularExpressions.Regex(args[3], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var folder in g.Folders().Where(f => fr.IsMatch(f)).OrderBy(f => f))
            foreach (var f in g.Files(folder).Where(f => nr.IsMatch(f)).OrderBy(f => f))
            {
                Console.WriteLine($"{folder}/{f}");
                if (Environment.GetEnvironmentVariable("GAMELS_COPIES") == "1")
                    foreach (var c in g.Copies[folder + "/" + f]) Console.WriteLine($"    {c.prio} {c.size} {c.path}");
                if (args.Length > 4)
                {
                    var (d, e) = g.Load(folder, f); var dir = Path.Combine(args[4], folder); Directory.CreateDirectory(dir);
                    var raw = e is CodeWalker.GameFiles.RpfResourceFileEntry re ? CodeWalker.GameFiles.ResourceBuilder.AddResourceHeader(re, CodeWalker.GameFiles.ResourceBuilder.Compress(d)) : d;
                    SafeFile.WriteAllBytes(Path.Combine(dir, f), raw);
                }
            }
        foreach (var e in g.Errors.Take(5)) Console.WriteLine("error: " + e);
        if (Environment.GetEnvironmentVariable("GAMELS_DLC") == "1")
        {
            Console.WriteLine("dlclist: " + string.Join(" ", g.DlcList.Select(d => $"{d}={g.PackOrder.GetValueOrDefault(d, -1)}")));
            foreach (var f in g.Folders().Where(f => fr.IsMatch(f)).OrderBy(f => f)) Console.WriteLine($"folder {f} <- {g.PackOf(f)}");
        }
        break;
    }
    default: Console.WriteLine($"unknown command: {args[0]}"); Environment.ExitCode = 2; break;
}



static partial class Program
{
    /// <summary>GLOVE_ARMS = folders (';'-separated) of arm models (uppr_*_r.ydd) the glove layers are worn over, plus
    /// Rockstar's 16 arm styles: the layers clear the widest forearm of them all. GLOVE_ARMS=rockstar: those 16 only (the
    /// arm swap's layers: generated arms carry cloth cuffs a glove sits under, which pushed gloves 3 cm out).</summary>
    static void LoadWornOver(string gta, char who = 'm')
    {
        ArmFit.Pipe.GloveLayer.WornOver.Clear(); ArmFit.Pipe.GloveLayer.Poses.Clear();
        var posesFile = Environment.GetEnvironmentVariable("ARMFIT_POSES_CALM") ?? DataFolder.CalmPoses(who);
        if (File.Exists(posesFile)) { var skl = Skel.Load(Paths.Yft(who)); ArmFit.Pipe.GloveLayer.Poses.AddRange(skl.FromGameCapture(posesFile).poses); Console.WriteLine($"gloves checked in {ArmFit.Pipe.GloveLayer.Poses.Count} poses"); }
        var env = Environment.GetEnvironmentVariable("GLOVE_ARMS"); if (who == 'f' && string.IsNullOrEmpty(env)) env = "rockstar"; if (string.IsNullOrEmpty(env)) return;
        var g = ArmFit.Pipe.GameFiles.Open(gta);
        var baseF = g.Folders().First(f => f.Equals(Paths.Ped(who), StringComparison.OrdinalIgnoreCase));
        bool TwoSided(CodeWalker.GameFiles.YddFile y)
        {
            var centres = (y.Drawables ?? Array.Empty<CodeWalker.GameFiles.Drawable>()).SelectMany(x => x?.DrawableModels?.High ?? Array.Empty<CodeWalker.GameFiles.DrawableModel>())
                .SelectMany(m => m?.Geometries ?? Array.Empty<CodeWalker.GameFiles.DrawableGeometry>()).Where(x => x?.VertexData != null && x.IndexBuffer?.Indices != null)
                .SelectMany(x => Enumerable.Range(0, x.IndexBuffer.Indices.Length / 3).Select(i => { var ib = x.IndexBuffer.Indices; var c = x.VertexData.GetVector3(ib[i * 3], 0) + x.VertexData.GetVector3(ib[i * 3 + 1], 0) + x.VertexData.GetVector3(ib[i * 3 + 2], 0); return (MathF.Round(c.X * 2000), MathF.Round(c.Y * 2000), MathF.Round(c.Z * 2000)); })).ToList();
            return centres.Distinct().Count() < 0.75 * centres.Count;
        }
        for (int b = 0; b < 16; b++)
        {
            var name = $"uppr_{b:000}_r.ydd"; if (!g.Files(baseF).Any(f => f.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            var (d, e) = g.Load(baseF, name); var y = new CodeWalker.GameFiles.YddFile(); y.Load(d, e);
            if (who == 'f' && TwoSided(y)) { Console.WriteLine($"arm {b}: every triangle is there twice, gloves are not fitted over it"); continue; }
            ArmFit.Pipe.GloveLayer.WornOver.Add(y);
        }
        if (env != "rockstar")
        foreach (var dir in env.Split(';', StringSplitOptions.RemoveEmptyEntries))
            foreach (var f in Directory.GetFiles(dir, $"{Paths.Ped(who)}*uppr_*_r.ydd"))
            {
                var (d, e) = ArmFit.Pipe.Studio.ReadResource(f); var y = new CodeWalker.GameFiles.YddFile(); y.Load(d, e); ArmFit.Pipe.GloveLayer.WornOver.Add(y);
            }
        Console.WriteLine($"gloves cleared over {ArmFit.Pipe.GloveLayer.WornOver.Count} arm styles");
    }
}
