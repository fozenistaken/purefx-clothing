using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>The line the arm and the glove meet at: a plane across each forearm, `d` metres up from the wrist joint
    /// (bind pose), the same for every model. Hand weights could not be used: glove models weight their wrists differently
    /// from the arms, so a weight line left a gap that was see-through in renders.</summary>
    public static class WristCut
    {
        /// <summary>Where the handless arms end: 1.5 cm below the wrist joint, under every glove's wrist (the glove's own
        /// painted wrist skin is dropped, and the arm's skin shows there in one tone).</summary>
        public const double ArmEnd = -0.015;
        static (SharpDX.Vector3 w, SharpDX.Vector3 n)[] sides;
        static char gender = 'm';
        public static char Gender { get => gender; set { gender = value; sides = null; } }
        static (SharpDX.Vector3 w, SharpDX.Vector3 n)[] Sides()
        {
            if (sides != null) return sides;
            var sk = Skel.Load(Paths.Yft(gender)); var bp = sk.BindPose();
            SharpDX.Vector3 J(ushort t) => bp.Joint[sk.TagToIndex[t]];
            SharpDX.Vector3 N(SharpDX.Vector3 v) { v.Normalize(); return v; }
            return sides = new[] { (J(18905), N(J(61163) - J(18905))), (J(57005), N(J(28252) - J(57005))) };   // left, right: hand -> forearm
        }
        /// <summary>True when point `c` lies on the hand side of the cut (within 30 cm of a wrist).</summary>
        public static bool Below(SharpDX.Vector3 c, double d)
        {
            var s = Sides(); var side = SharpDX.Vector3.DistanceSquared(c, s[0].w) < SharpDX.Vector3.DistanceSquared(c, s[1].w) ? s[0] : s[1];
            return SharpDX.Vector3.Distance(c, side.w) < 0.3f && SharpDX.Vector3.Dot(c - side.w, side.n) < d;
        }
        /// <summary>Height of a point above its nearer wrist joint, along that forearm (metres); NaN beyond 30 cm.</summary>
        public static double Height(SharpDX.Vector3 c)
        {
            var s = Sides(); var side = SharpDX.Vector3.DistanceSquared(c, s[0].w) < SharpDX.Vector3.DistanceSquared(c, s[1].w) ? s[0] : s[1];
            return SharpDX.Vector3.Distance(c, side.w) < 0.3f ? SharpDX.Vector3.Dot(c - side.w, side.n) : double.NaN;
        }
        /// <summary>How far direction `n` at point `c` runs along that forearm (0 across it, 1 along it).</summary>
        public static float Along(SharpDX.Vector3 c, SharpDX.Vector3 n) { var s = Sides(); var side = SharpDX.Vector3.DistanceSquared(c, s[0].w) < SharpDX.Vector3.DistanceSquared(c, s[1].w) ? s[0] : s[1]; return Math.Abs(SharpDX.Vector3.Dot(n, side.n)); }
        /// <summary>Side (0 left, 1 right), height above that wrist (m) and direction around the forearm (0..1) of a point;
        /// side -1 beyond 30 cm.</summary>
        public static (int side, double h, double dir) Where(SharpDX.Vector3 c)
        {
            var s = Sides(); int i = SharpDX.Vector3.DistanceSquared(c, s[0].w) < SharpDX.Vector3.DistanceSquared(c, s[1].w) ? 0 : 1;
            var (w, n) = s[i]; if (SharpDX.Vector3.Distance(c, w) >= 0.3f) return (-1, 0, 0);
            var u = SharpDX.Vector3.Cross(n, SharpDX.Vector3.UnitZ); if (u.LengthSquared() < 1e-6f) u = SharpDX.Vector3.Cross(n, SharpDX.Vector3.UnitX); u.Normalize();
            var v = SharpDX.Vector3.Cross(n, u); var r = c - w;
            return (i, SharpDX.Vector3.Dot(r, n), (Math.Atan2(SharpDX.Vector3.Dot(r, v), SharpDX.Vector3.Dot(r, u)) / (2 * Math.PI) + 1) % 1);
        }
        public static bool Below(VertexData vd, ushort a, ushort b, ushort c, double d) => Below((vd.GetVector3(a, 0) + vd.GetVector3(b, 0) + vd.GetVector3(c, 0)) / 3f, d);
    }

    /// <summary>
    /// Arms without hands, worn while a glove is on: the glove is then the only hand surface. A glove laid over the arm's
    /// own hand fought it for depth in game (skin blotches through the glove) and had to be flattened onto the hand
    /// (thick gloves looked painted on). Every level of detail drops the triangles whose three corners follow the hand and
    /// finger bones; vertices, weights and everything else stay as they are (the route the generated arms took, which draw
    /// in game).
    /// </summary>
    public static class Handless
    {
        /// <summary>Hand weight of each vertex of a part (0..1): its blend weights on the hand and finger bones.</summary>
        internal static double[] HandWeights(DrawableGeometry g)
        {
            var vd = g.VertexData; int st = vd.VertexStride; var ids = g.BoneIds;
            int wo = GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 1), io = GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 2);
            var h = new double[vd.VertexCount];
            if (wo < 0 || io < 0) return h;
            for (int v = 0; v < vd.VertexCount; v++)
                for (int k = 0; k < 4; k++)
                {
                    int li = vd.VertexBytes[v * st + io + k]; int bn = ids != null && li < ids.Length ? ids[li] : li;
                    if (GloveLayer.HandBone(bn)) h[v] += vd.VertexBytes[v * st + wo + k] / 255.0;
                }
            return h;
        }

        /// <summary>`handlesspack &lt;gta&gt; &lt;arms.json&gt; &lt;template.ymt&gt; &lt;out resource&gt; [cut]`: a staging resource with the
        /// handless copy of every listed arm ([{coll, li, ydd, ytds}]; coll "" = the game's own arm, read from the game), in
        /// collections kithl_m1, kithl_m2 ... (255 each), for `merge` to append; list.json maps each arm to its copy.
        /// With `--into &lt;shirt resource&gt; --layout &lt;layout.json of the last export&gt;` the copies go into the arm slot of a copy
        /// of that resource, every arm keeps its place, and list.json and layout.json are written beside the out resource. `--gender f` makes the women's.</summary>
        public static int Pack(string[] args)
        {
            string Option(string name) => Array.IndexOf(args, name) is var at && at > 0 && at + 1 < args.Length ? args[at + 1] : null;
            string into = Option("--into"), layout = Option("--layout"), match = Option("--match");
            var folders = Enumerable.Range(0, args.Length - 1).Where(i => args[i] == "--arms").Select(i => args[i + 1]).ToList();
            string glovesMap = Option("--gloves"), library = Option("--library");
            char who = (Option("--gender") ?? "m")[0]; string ped = Paths.Ped(who); WristCut.Gender = who;
            if ((into == null) != (layout == null)) return Views.Missing("handlesspack needs both --into and --layout, or neither");
            args = args.TakeWhile(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
            bool own = args[2] == "-";
            if (own && (into == null || match == null)) return Views.Missing("handlesspack without an arm list needs --match, --into and --layout");
            foreach (var f in new[] { match, glovesMap, library }) if (f != null && !File.Exists(f)) return Views.Missing($"not found: {f}");
            double cut = args.Length > 5 ? double.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture) : WristCut.ArmEnd;
            var game = GameFiles.Open(args[1]);
            var listFile = args[2];
            if (own)
            {
                listFile = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[4]).TrimEnd('\\', '/')), "arms.json");
                Directory.CreateDirectory(Path.GetDirectoryName(listFile));
                SafeFile.WriteAllText(listFile, HandlessArms.List(game, who, match, glovesMap, library, folders.Where(Directory.Exists), cut).ToJsonString(Detect.Json));
            }
            var listText = File.ReadAllText(listFile);
            using var doc = System.Text.Json.JsonDocument.Parse(listText);
            var final = args[4]; string outDir = final.TrimEnd('\\', '/') + ".work", jdir = final.TrimEnd('\\', '/') + ".resume";
            var jkey = Journal.Key(string.Join("\n", args.Concat(new[] { into, layout, match, glovesMap, library, who.ToString(), listText }).Concat(folders)),
                folders.Concat(new[] { into, layout, match, glovesMap, library, args[3], Path.Combine(args[1], "GTA5.exe"), Path.Combine(args[1], "update", "update.rpf") }));
            var j = Journal.Open(jdir, jkey, outDir, final);
            if (j.Passed("swapped"))
            {
                var beside0 = Path.GetDirectoryName(Path.GetFullPath(final).TrimEnd('\\', '/'));
                if (into == null || File.Exists(Path.Combine(beside0, "list.json"))) { Console.WriteLine($"handless: {final} is up to date"); return 0; }
                j.Close(); j = Journal.Open(jdir, jkey, outDir, final);
            }
            var stream = Path.Combine(outDir, "stream");
            Directory.CreateDirectory(stream);
            var made = j.Done("arm");
            var arms = doc.RootElement.EnumerateArray().ToList(); FitSlots slots = null; var packed = new Dictionary<FitSlots.Spot, YmtPiece>(); var colls = new Dictionary<string, Collection>(StringComparer.OrdinalIgnoreCase);
            var spots = new List<FitSlots.Spot>();
            if (into != null)
            {
                foreach (var f in Directory.EnumerateFiles(into, "*", SearchOption.AllDirectories))
                {
                    var t = Path.Combine(outDir, Path.GetRelativePath(into, f));
                    if (j.Resumed && File.Exists(t) && !f.EndsWith(".ymt", StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(t)); SafeFile.Copy(f, t, true);
                }
                colls = Packs.Read(new[] { outDir }, (_, _) => { }).SelectMany(r => r.Collections).Where(c => c.Ymt != null && c.Ped == ped).ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
                if (colls.Values.FirstOrDefault(c => c.Drawables.GetValueOrDefault("uppr") > 0) is { } full) return Views.Missing($"{full.Name} already holds arms: give the shirt resource without them");
                slots = new FitSlots(Layout.Load(layout), who, "handless", 3, Path.GetFileName(final.TrimEnd('\\', '/')), _ => throw new Exception("the shirt collections have no room for another arm"), 255, colls.Keys);
                if (slots.Names.FirstOrDefault(n => slots.Size(n) > 0 && !colls.ContainsKey(n)) is string lost) return Views.Missing($"the shirt resource has no collection {lost}, which holds arms of the last export");
                var ids = arms.Select(e => ArmId(e, who)).ToList();
                var known = slots.Known(ids);
                spots = ids.Select(i => known.TryGetValue(i.id, out var was) ? slots.Keep(i.id, was.id, i.files) : null).ToList();
                for (int i = 0; i < ids.Count; i++) spots[i] ??= slots.Append(ids[i].id, ids[i].files);
            }
            var tmp = Path.Combine(Path.GetTempPath(), "purefx-handless-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            var counts = new List<List<int>>(); var map = new List<Dictionary<string, object>>();
            try
            {
                for (int n = 0; n < arms.Count; n++)
                {
                    var e = arms[n];
                    string coll = e.GetProperty("coll").GetString(); int li = e.GetProperty("li").GetInt32();
                    if (slots == null && (counts.Count == 0 || counts[^1].Count == 255)) counts.Add(new());
                    string kcoll = slots != null ? spots[n].Coll : $"kithl_{who}{counts.Count}", full = $"{ped}_{kcoll}"; int idx = slots != null ? spots[n].Index : counts[^1].Count;
                    Pause.Point();
                    var id = $"{n}|{coll}|{li}|{kcoll}|{idx}";
                    string race; List<string> letters; int dropped, kept;
                    if (made.TryGetValue(id, out var was))
                    {
                        if (was.N[2] == 1) { Console.WriteLine(was.Text[0]); continue; }
                        race = was.Text[0]; letters = was.Text.Skip(1).ToList(); dropped = (int)was.N[0]; kept = (int)was.N[1];
                    }
                    else
                    {
                        string src; var texs = new List<(string letterRace, byte[] bytes)>();
                        if (!e.TryGetProperty("ydd", out _))
                        {
                            var baseF = HandlessArms.Folder(game, ped, coll) ?? throw new Exception($"the game has no arms {coll}");
                            var files = game.Files(baseF).ToList();
                            var f = files.FirstOrDefault(x => x.Equals($"uppr_{li:000}_r.ydd", StringComparison.OrdinalIgnoreCase)) ?? files.FirstOrDefault(x => x.Equals($"uppr_{li:000}_u.ydd", StringComparison.OrdinalIgnoreCase));
                            if (f == null)
                            {
                                var note = $"game arm {li}: no model, left out ({string.Join(", ", files.Where(x => x.StartsWith($"uppr_{li:000}", StringComparison.OrdinalIgnoreCase) || x.StartsWith($"uppr_diff_{li:000}", StringComparison.OrdinalIgnoreCase)).Take(6))})";
                                j.Record("arm", new Journal.Entry { Id = id, N = new long[] { 0, 0, 1 }, Text = new[] { note } });
                                Console.WriteLine(note); continue;
                            }
                            var (d, en) = game.Load(baseF, f); src = Path.Combine(tmp, $"{n}_r.ydd");
                            SafeFile.WriteAllBytes(src, en is RpfResourceFileEntry re ? ResourceBuilder.AddResourceHeader(re, ResourceBuilder.Compress(d)) : d);
                            var rx = new System.Text.RegularExpressions.Regex($@"^uppr_diff_{li:000}_([a-z]_\w+)\.ytd$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            foreach (var t in files.Where(x => rx.IsMatch(x)))
                            {
                                var (td, te) = game.Load(baseF, t);
                                texs.Add((rx.Match(t).Groups[1].Value.ToLowerInvariant(), te is RpfResourceFileEntry rt ? ResourceBuilder.AddResourceHeader(rt, ResourceBuilder.Compress(td)) : td));
                            }
                        }
                        else
                        {
                            src = e.GetProperty("ydd").GetString();
                            foreach (var t in e.GetProperty("ytds").EnumerateArray().Select(x => x.GetString()))
                            {
                                var m = System.Text.RegularExpressions.Regex.Match(Path.GetFileName(t), @"_diff_\d{3}_([a-z]_\w+)\.ytd$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                                if (m.Success) texs.Add((m.Groups[1].Value.ToLowerInvariant(), File.ReadAllBytes(t)));
                            }
                        }
                        race = Path.GetFileNameWithoutExtension(src).EndsWith("_u", StringComparison.OrdinalIgnoreCase) ? "u" : "r";
                        var written = new List<string> { Path.Combine(stream, $"{full}^uppr_{idx:000}_{race}.ydd") };
                        (dropped, kept) = Make(src, written[0], cut);
                        foreach (var (lr, bytes) in texs) { written.Add(Path.Combine(stream, $"{full}^uppr_diff_{idx:000}_{lr}.ytd")); SafeFile.WriteAllBytes(written[^1], bytes); }
                        letters = texs.Select(x => x.letterRace).ToList();
                        foreach (var w in written) Journal.Durable(w);
                        j.Record("arm", new Journal.Entry { Id = id, N = new long[] { dropped, kept, 0 }, Text = letters.Prepend(race).ToArray() });
                    }
                    if (slots != null) packed[spots[n]] = new YmtPiece("uppr", race[0], letters.OrderBy(x => x, StringComparer.Ordinal).GroupBy(x => x[0]).Select(g => g.First()[2..]).DefaultIfEmpty("uni").ToList());
                    else counts[^1].Add(Math.Max(1, letters.Select(x => x[0]).Distinct().Count()));
                    map.Add(new() { ["coll"] = coll, ["li"] = li, ["kcoll"] = kcoll, ["ki"] = idx, ["dropped"] = dropped, ["kept"] = kept });
                }
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            if (slots != null)
            {
                foreach (var name in slots.Names.Where(n => slots.Size(n) > 0))
                {
                    for (int i = 0; i < slots.Size(name); i++)
                    {
                        if (!packed.TryGetValue(new(name, i), out var piece)) { piece = LockedCombine.EmptyPiece("uppr"); LockedCombine.EmptyFiles(Path.Combine(stream, $"{ped}_{name}^uppr"), "uppr", i); }
                        Pipe.Apply.AddToYmt(colls[name], "uppr", piece);
                    }
                    SafeFile.WriteAllBytes(colls[name].YmtPath, XmlMeta.GetData(colls[name].Ymt, MetaFormat.RSC, ""));
                }
                var beside = Path.GetDirectoryName(Path.GetFullPath(outDir).TrimEnd('\\', '/'));
                SafeFile.WriteAllText(Path.Combine(beside, "list.json"), System.Text.Json.JsonSerializer.Serialize(map));
                var fit = new FitPart(); fit.Take(slots.Part());
                new Layout { Fit = fit }.Save(Path.Combine(beside, "layout.json"));
                j.Swap(outDir, final);
                Console.WriteLine($"handless: {map.Count} arms in {Path.GetFileName(final)}");
                return 0;
            }
            var metas = new List<string>();
            for (int c = 0; c < counts.Count; c++)
            {
                string name = $"kithl_{who}{c + 1}", full = $"{ped}_{name}";
                SafeFile.WriteAllBytes(Path.Combine(stream, $"{full}.ymt"), YmtWriter.Collection(args[3], name, (3, counts[c].ToArray(), 'r', "whi")));
                SafeFile.WriteAllText(Path.Combine(outDir, $"{full}.meta"), $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<ShopPedApparel>\n  <pedName>{ped}</pedName>\n  <dlcName>{name}</dlcName>\n  <fullDlcName>{full}</fullDlcName>\n  <eCharacter>SCR_CHAR_MULTIPLAYER</eCharacter>\n  <creatureMetaData></creatureMetaData>\n  <pedOutfits />\n  <pedComponents />\n  <pedProps />\n</ShopPedApparel>\n");
                metas.Add($"{full}.meta");
            }
            SafeFile.WriteAllText(Path.Combine(outDir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta5'\nfiles {\n" + string.Concat(metas.Select(m => $"  '{m}',\n")) + "}\n" + string.Concat(metas.Select(m => $"data_file 'SHOP_PED_APPAREL_META_FILE' '{m}'\n")));
            SafeFile.WriteAllText(Path.Combine(outDir, "list.json"), System.Text.Json.JsonSerializer.Serialize(map));
            j.Swap(outDir, final);
            Console.WriteLine($"handless pack: {map.Count} arms in {counts.Count} collection(s)");
            return 0;
        }

        static (string id, string[] files) ArmId(System.Text.Json.JsonElement e, char who)
        {
            string coll = e.GetProperty("coll").GetString().ToLowerInvariant(); int li = e.GetProperty("li").GetInt32();
            if (!e.TryGetProperty("ydd", out _)) return (FitSlots.Id("handless", "arm", coll == "" ? $"game-{li}" : $"game-{coll}-{li}", $"{coll}:{li}"), Array.Empty<string>());
            var c = Classify.ContentsOf(e.GetProperty("ytds").EnumerateArray().Select(x => x.GetString()).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Prepend(e.GetProperty("ydd").GetString()), who);
            return (FitSlots.Id("handless", "arm", c.Print, $"{coll}:{li}"), c.Files);
        }

        /// <summary>Writes `outPath`: `inPath` without its hands. Returns (triangles dropped, triangles kept) over all levels.</summary>
        public static (int dropped, int kept) Make(string inPath, string outPath, double cut = 0, double inset = 0.0025)
        {
            var (data, entry) = Studio.ReadResource(inPath);
            var y = new YddFile(); y.Load(data, entry);
            int dropped = 0, kept = 0, moved = 0;
            foreach (var dr in y.Drawables ?? Array.Empty<Drawable>())
                foreach (var model in dr?.AllModels ?? Array.Empty<DrawableModel>())
                    foreach (var g in model?.Geometries ?? Array.Empty<DrawableGeometry>())
                    {
                        if (g?.VertexData == null || g.IndexBuffer?.Indices == null) continue;
                        // the forearm skin left under the glove's cuff sits a little inside it (cuffs lie close to the skin and
                        // fought it for depth): pushed in along its normals, fully up to 22 cm above the wrist, none from 28 cm
                        var vd = g.VertexData; bool hasN = GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 3) >= 0;
                        if (inset > 0 && hasN)
                            for (int v = 0; v < vd.VertexCount; v++)
                            {
                                var pv = vd.GetVector3(v, 0); var hh = WristCut.Height(pv);
                                if (double.IsNaN(hh) || hh < -0.02 || hh > 0.28) continue;
                                double k = hh <= 0.22 ? 1 : (0.28 - hh) / 0.06;
                                var nv = vd.GetVector3(v, 3); if (nv.LengthSquared() < 1e-6f) continue; nv.Normalize();
                                vd.SetVector3(v, 0, pv - nv * (float)(inset * k)); moved++;
                            }
                        var ib = g.IndexBuffer.Indices; var keep = new List<ushort>(ib.Length);
                        for (int t = 0; t + 2 < ib.Length; t += 3)
                        {
                            // the arm ends at the wrist, below every glove's cuff (lowest 1.1 cm), so it always reaches inside
                            // the glove: glove models have nothing above their cuff, and any cut above one left a gap
                            if (WristCut.Below(g.VertexData, ib[t], ib[t + 1], ib[t + 2], cut)) { dropped++; continue; }
                            keep.Add(ib[t]); keep.Add(ib[t + 1]); keep.Add(ib[t + 2]); kept++;
                        }
                        if (keep.Count == 0) keep.AddRange(new ushort[] { 0, 0, 0 });   // a part needs one (empty) triangle
                        g.IndexBuffer.SetIndices(keep.ToArray());
                    }
            SafeFile.WriteAllBytes(outPath, y.Save());
            return (dropped, kept);
        }
    }
}
