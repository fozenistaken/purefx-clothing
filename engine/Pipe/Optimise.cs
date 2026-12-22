using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>`purefx-engine optimise &lt;optimise.json&gt;`: checks clothing packs, combines their collections into one
    /// resource (fewer .ymt collections for the server) and optionally caps texture sizes. Writes &lt;out&gt;/&lt;outName&gt;/
    /// (the run-ready resource), &lt;out&gt;/flags.json (everything worth a look) and progress.json. Nothing is changed in the
    /// pack folders themselves.</summary>
    public static class Optimise
    {
        public sealed class Config
        {
            public List<string> Packs { get; set; } = new();   // resource folders in the server's ensure order
            public string Out { get; set; }
            public string OutName { get; set; } = "purefx_clothes";
            public bool Combine { get; set; } = true;
            public int MaxPerCollection { get; set; } = 255;
            // combine per slot block into the fewest collections (true) or whole packs in load order (false, keeps every
            // drawable number). Per slot needs reset saved outfits. Example: true
            public bool PerSlot { get; set; }
            public int MaxTexture { get; set; }                  // 0 = any size; else width / height brought down to it (4096, 2048, 1024, ...)
            public string TextureCompression { get; set; } = "off";   // off | light | balanced | small (see Fixes.TextureSettings)
            public int FlagTextureAbove { get; set; } = 2048;     // textures larger than this are reported
            public bool CheckFiles { get; set; } = true;          // open every model and texture (slow on big packs)
            public bool FixParts { get; set; } = true;            // split model parts the game would draw only partly
            public bool FixMipmaps { get; set; } = true;          // add the mip levels textures lack
            public double Load { get; set; } = 0.7;
            // analyse only: read and check everything, write analyse.json and flags.json, change nothing (the app's
            // first look at a server's packs, minutes instead of hours)
            public bool Analyse { get; set; }
            // add-on clothing collections the server can stream per body; the combined result must stay at or under it
            public int MaxCollections { get; set; } = 10;
            // high-detail vertex budgets per category: shoes, hats, masks, glasses and accessories
            // 15k, tops, pants and hair 40k, the rest 60k; heavier models are flagged (decimating them comes later)
            public int VertsSmall { get; set; } = 15000;
            public int VertsMid { get; set; } = 40000;
            public int VertsBig { get; set; } = 60000;
            // tops (and arms, undershirts) with cloth weighted to an arm bone far from the arm: fixed in the combined output
            // (spikes in game, see FarWeights). Needs the GTA folder (Rockstar arm 15 of each body is the reference).
            public bool FixWeights { get; set; } = true;
            // parcel every output resource bigger than this many GB into parts (see Parcel): a server starts several
            // smaller resources in time where one 17 GB resource ran past txAdmin's start limit. 0 = never.
            public double PartGB { get; set; } = 5;
            public string Gta { get; set; }
            public int GameBuild { get; set; }
            // layout.json of the last export: every piece in it keeps its collection and number. A path that does not exist
            // yet starts a new layout. Empty = no layout is kept. Example: "layout.json" in the project folder.
            public string Layout { get; set; }
        }

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            Throttle.Set(C.Load);
            Directory.CreateDirectory(C.Out);
            var flags = new ConcurrentBag<Dictionary<string, string>>();
            void Flag(string key, string reason) => flags.Add(new() { ["key"] = key, ["reason"] = reason });
            var prog = new Progress(C.Out); prog.Stage("reading");

            var res = Packs.Read(C.Packs, Flag);
            // combined: one resource of merged collections. Not combined: every pack copied under its own name (its
            // collections, file names and numbers unchanged) and the same fixes applied to the copies
            var outDirs = (C.Combine ? new[] { C.OutName } : res.Select(r => r.Name)).Select(n => Path.Combine(C.Out, n)).ToList();
            if (!C.Analyse && NotUsable(C, res, outDirs) is string problem) return Views.Missing(problem);
            var j = new Journal(Path.Combine(C.Out, "_resume"), Journal.Key(File.ReadAllText(args[1]), C.Packs.Append(C.Layout)));
            var colls = res.SelectMany(r => r.Collections).ToList();
            Console.WriteLine($"optimise: {res.Count} resource{(res.Count == 1 ? "" : "s")}, {colls.Count} collections, {colls.Sum(c => c.Files.Count)} clothing files");
            foreach (var c in colls) Packs.Check(c, Flag);
            // the collection limit per body (crash rule 1)
            foreach (var grp in colls.GroupBy(c => c.Ped))
            {
                int n = grp.Count();
                if (n > C.MaxCollections) Flag("*", $"{grp.Key}: {n} add-on collections, over the limit of {C.MaxCollections} (more can crash players on load): {(C.Combine ? "combining brings them down" : "turn on Combine packs")}");
            }
            // alternate variations per pack (crash rule 2: the game keeps at most 512 per DLC; more overflows and crashes)
            var altCount = new Dictionary<string, int>();
            foreach (var r in res)
                foreach (var a in r.Alternates)
                {
                    try
                    {
                        var d = new System.Xml.XmlDocument(); d.Load(a);
                        int n = d.SelectNodes("//peds/Item/switches/Item").Count;
                        altCount[r.Name] = altCount.GetValueOrDefault(r.Name) + n;
                        if (n > 512) Flag(r.Name, $"{Path.GetFileName(a)}: {n} alternate variations, over the game's 512 per DLC (\"Overflowing alternates array\", then ERR_MEM_MULTIALLOC_FREE crashes): only the first 512 can ship");
                    }
                    catch (Exception e) { Flag(r.Name, $"{Path.GetFileName(a)}: not readable ({e.Message})"); }
                }

            // asset checks: oversized files, textures, geometry the game draws only partly
            var files = C.CheckFiles ? colls.SelectMany(c => c.Files.Select(f => (c, f))).ToList() : new();
            prog.Plan("check", files.Count);
            if (!C.Analyse)
            {
                var input = colls.SelectMany(c => c.Files).ToList();
                bool every = C.MaxTexture > 0 || (C.TextureCompression ?? "off") != "off";
                prog.Plan("texture", every ? input.Count(f => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase)) : 0);
                if (C.FixWeights) prog.Plan("weights", input.Count(f => WeightFile.IsMatch(Path.GetFileName(f))));
                prog.Plan("recheck", files.Count);
            }
            prog.Stage("checking files");
            Checks(j, "check", files, C, prog, Flag);
            if (C.FixParts) prog.Plan("fix", NeedSplit.Count);

            if (C.Analyse)
            {
                long partBytes = (long)(C.PartGB * 1073741824);
                var sizes = res.ToDictionary(r => r.Name, r => r.Parts.Prepend(r.Dir).Sum(Parcel.Size));
                foreach (var r in res)
                {
                    int parts = Parcel.PartsFor(sizes[r.Name], partBytes > 0 ? partBytes : 5L * 1073741824);
                    if (parts > 1) Flag(r.Name, $"{sizes[r.Name] / 1073741824.0:F1} GB in one resource: a server starts it slowly (one 17 GB resource ran past txAdmin's start limit). " +
                        (partBytes > 0 ? $"Optimise parcels it into {parts} resources of up to {C.PartGB:0.#} GB" : $"Recommended: turn on Parcel big resources ({parts} parts of 5 GB)"));
                }
                var all = flags.ToList();
                var summary = new Dictionary<string, object>
                {
                    ["resources"] = res.Select(r => new { r.Name, collections = r.Collections.Select(c => new { c.Ped, c.Name, files = c.Files.Count }), alternates = altCount.GetValueOrDefault(r.Name),
                        bytes = sizes[r.Name], parts = Parcel.PartsFor(sizes[r.Name], partBytes > 0 ? partBytes : 5L * 1073741824) }),
                    ["partGB"] = C.PartGB,
                    ["collectionsPerBody"] = colls.GroupBy(c => c.Ped).ToDictionary(g => g.Key, g => g.Count()),
                    ["maxCollections"] = C.MaxCollections,
                    ["files"] = colls.Sum(c => c.Files.Count),
                    ["bytes"] = colls.Sum(c => c.Files.Sum(f => new FileInfo(f).Length)),
                    ["items"] = new[] { 'm', 'f' }.ToDictionary(g => g.ToString(), g => Pictures.FromFolders(C.Packs, g).GroupBy(i => i.Comp).ToDictionary(x => x.Key, x => x.Count())),
                    ["flags"] = all.Count,
                };
                SafeFile.WriteAllText(Path.Combine(C.Out, "analyse.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
                SafeFile.WriteAllText(Path.Combine(C.Out, "flags.json"), JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
                prog.Stage("done");
                j.Close();
                Console.WriteLine($"analyse: {all.Count} flags, summary in {Path.Combine(C.Out, "analyse.json")}");
                return 0;
            }
            // what the input had goes to flags_input.json; flags.json lists what the fixes did and what the output still has
            var found = flags.ToList(); flags.Clear();
            SafeFile.WriteAllText(Path.Combine(C.Out, "flags_input.json"), JsonSerializer.Serialize(found.OrderBy(f => f["key"], StringComparer.OrdinalIgnoreCase), new JsonSerializerOptions { WriteIndented = true }));
            {
                Dictionary<string, Combine.Placement> place = null; string dir = null;
                var prints = string.IsNullOrEmpty(C.Layout) ? null : ArmFit.Pipe.Layout.Prints(C.Packs.Where(Directory.Exists));
                // files in the output are this job's own only after its first clearing: a run can stop before that
                bool resume = j.Passed("cleared");
                if (resume) foreach (var d in outDirs.Where(Directory.Exists)) Parcel.Join(d);
                if (j.Resumed) SafeFile.DeleteLeftovers(C.Out);
                var combined = new ConcurrentQueue<(string key, string reason)>();
                while (true)
                {
                    int copied = 0; combined.Clear();
                    if (!resume)
                    {
                        j.Drop("cleared", "copy", "texture", "fix", "weights", "recheck");
                        foreach (var d in outDirs) Parcel.Clear(d);
                        j.Pass("cleared");
                    }
                    if (C.Combine)
                    {
                        prog.Stage("combining");
                        dir = outDirs[0];
                        var o = new Combine.Options { OutName = C.OutName, MaxPerCollection = C.MaxPerCollection, PerSlot = C.PerSlot, Locked = ArmFit.Pipe.Layout.Load(C.Layout), Prints = prints, Resume = resume };
                        place = Combine.Run(res, dir, o, (k, r) => combined.Enqueue((k, r)));
                        copied = o.Copied;
                    }
                    else
                    {
                        prog.Stage("copying");
                        for (int ri = 0; ri < res.Count; ri++)
                        {
                            var r = res[ri]; var to = outDirs[ri];
                            foreach (var (f, inside) in r.Files())
                            {
                                var t = Path.Combine(to, inside);
                                Directory.CreateDirectory(Path.GetDirectoryName(t));
                                if (!(resume && File.Exists(t))) { SafeFile.Copy(f, t, true); copied++; }
                                Combine.Copies[f] = t;
                            }
                            Console.WriteLine($"copied {r.Name}");
                        }
                    }
                    if (!(resume && j.Passed("copy") && copied > 0)) break;
                    Console.WriteLine($"resume: {copied} output files were missing, the output is made again");
                    resume = false;
                }
                foreach (var (k, r) in combined) Flag(k, r);
                j.Pass("copy");
                // textures: size cap, compression level and missing mips in one pass (only files that need it)
                var ts = new Fixes.TextureSettings(C.MaxTexture, (C.TextureCompression ?? "off").ToLowerInvariant(), C.FixMipmaps);
                bool all = ts.MaxSize > 0 || ts.Compression != "off";
                // models too: many packs carry a model's textures inside the .ydd (Fixes.Textures handles both)
                var ytds = all ? outDirs.SelectMany(d => Directory.GetFiles(d, "*.ytd", SearchOption.AllDirectories).Concat(Directory.GetFiles(d, "*.ydd", SearchOption.AllDirectories))).ToList()
                               : NeedMips.Keys.Where(Combine.Copies.ContainsKey).Select(f => Combine.Copies[f]).ToList();
                prog.Replan("texture", ytds.Count > 0 && (all || ts.Mips) ? ytds.Count : 0);
                if (ytds.Count > 0 && (all || ts.Mips))
                {
                    prog.Stage("textures");
                    long before = 0, after = 0, mb = 0, ma = 0; int changed = 0;
                    Each(j, "texture", ytds, C.Out, prog, Flag, (i, staged, flag) =>
                    {
                        try
                        {
                            var (n, b, a, m0, m1) = Fixes.Textures(ytds[i], ts, staged);
                            return (n > 0, new[] { n, b, a, m0, m1 });
                        }
                        catch (Fixes.KeepException e) { flag(Path.GetFileName(ytds[i]), "textures not changed: " + e.Message); }
                        catch (Exception e) { flag(Path.GetFileName(ytds[i]), "textures left as they were: " + e.Message); }
                        return (false, new long[5]);
                    }, (i, n) =>
                    {
                        Interlocked.Add(ref before, n[1]); Interlocked.Add(ref after, n[2]); Interlocked.Add(ref mb, n[3]); Interlocked.Add(ref ma, n[4]);
                        if (n[0] > 0) { Interlocked.Add(ref changed, (int)n[0]); TexturesChanged[ytds[i]] = true; }
                    });
                    Console.WriteLine($"textures: {changed} changed; video memory {mb / 1048576.0:F0} MB -> {ma / 1048576.0:F0} MB, files {before / 1048576.0:F0} MB -> {after / 1048576.0:F0} MB (cap {(ts.MaxSize > 0 ? ts.MaxSize.ToString() : "none")}, compression {ts.Compression}, mips {(ts.Mips ? "added" : "kept")})");
                    if (changed > 0) Flag("*", $"textures: {changed} changed; video memory {mb / 1048576.0:F0} MB -> {ma / 1048576.0:F0} MB, files {before / 1048576.0:F0} MB -> {after / 1048576.0:F0} MB");
                }
                prog.Stage("verifying");
                FixOutput(C, j, prog, Flag);
                if (C.FixWeights) WeightPass(C, j, outDirs, prog, Flag);
                if (C.Combine)
                {
                    Verify(C.Packs, dir, place, false, Flag);
                    int n = place.Values.Select(p => p.NewName).Distinct().Count();
                    Console.WriteLine($"combined: {place.Count} collections -> {n} ({string.Join(", ", place.Values.Select(p => p.NewName).Distinct())})");
                }
                else Console.WriteLine($"optimised copies: {string.Join(", ", outDirs.Select(Path.GetFileName))}");
                // the output checked again with the same rules: what is still wrong after the fixes
                var outRes = Packs.Read(outDirs, Flag);
                var outColls = outRes.SelectMany(r => r.Collections).ToList();
                foreach (var c in outColls) Packs.Check(c, Flag);
                foreach (var grp in outColls.GroupBy(c => c.Ped))
                    if (grp.Count() > C.MaxCollections) Flag("*", $"{grp.Key}: {grp.Count()} add-on collections in the output, over the limit of {C.MaxCollections} (more can crash players on load)");
                var outFiles = C.CheckFiles ? outColls.SelectMany(c => c.Files.Select(f => (c, f))).ToList() : new();
                prog.Replan("recheck", outFiles.Count); prog.Stage("checking the result");
                Checks(j, "recheck", outFiles, C, prog, Flag);
                Console.WriteLine($"result: {flags.Count} flags ({found.Count} in the input)");
                // big resources in parts the server starts in time; resources.txt lists them in start order
                prog.Stage("parcelling");
                var parts = ArmFit.Pipe.Layout.Load(C.Layout)?.Parts;
                var made = outDirs.SelectMany(d => Parcel.Split(d, (long)(C.PartGB * 1073741824), Flag, parts?.GetValueOrDefault(Path.GetFileName(d.TrimEnd('\\', '/'))))).ToList();
                SafeFile.WriteAllLines(Path.Combine(C.Out, "resources.txt"), made);
                if (prints != null) WriteLayout(C, res, place, prints, made, outDirs);
            }
            var list = flags.OrderBy(f => f["key"], StringComparer.OrdinalIgnoreCase).ToList();
            SafeFile.WriteAllText(Path.Combine(C.Out, "flags.json"), JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
            prog.Stage("done");
            j.Close();
            Console.WriteLine($"optimise: {list.Count} flags -> {Path.Combine(C.Out, "flags.json")}");
            return 0;
        }

        const string Staged = ".purefx-new";

        static void Each(Journal j, string phase, List<string> files, string root, Progress prog, Action<string, string> flag,
            Func<int, string, Action<string, string>, (bool changed, long[] n)> work, Action<int, long[]> took)
        {
            var ids = files.Select(f => Path.GetRelativePath(root, f)).ToList();
            var done = j.Done(phase); var todo = new List<int>();
            for (int i = 0; i < ids.Count; i++)
            {
                if (!done.TryGetValue(ids[i], out var e)) { todo.Add(i); continue; }
                if (e.Changed && File.Exists(files[i] + Staged)) File.Move(files[i] + Staged, files[i], true);
                foreach (var f in e.Flags) flag(f[0], f[1]);
                took(i, e.N);
            }
            prog.Skip(phase, ids.Count - todo.Count);
            Nd.ParallelFor(todo.Count, t =>
            {
                int i = todo[t]; string staged = files[i] + Staged; prog.Start(phase);
                File.Delete(staged);
                var mine = new List<string[]>();
                var (changed, n) = work(i, staged, (k, r) => mine.Add(new[] { k, r }));
                if (changed) Journal.Durable(staged);
                j.Record(phase, new Journal.Entry { Id = ids[i], Changed = changed, N = n, Flags = mine.ToArray() });
                if (changed) File.Move(staged, files[i], true);
                foreach (var f in mine) flag(f[0], f[1]);
                took(i, n);
                prog.Done(phase);
            });
        }

        static void Checks(Journal j, string phase, List<(Collection c, string f)> files, Config C, Progress prog, Action<string, string> flag)
        {
            var ids = files.Select(x => x.c.Name + "|" + x.f).ToList();
            var done = j.Done(phase); var todo = new List<int>();
            for (int i = 0; i < ids.Count; i++)
            {
                if (!done.TryGetValue(ids[i], out var e)) { todo.Add(i); continue; }
                foreach (var f in e.Flags) flag(f[0], f[1]);
                Need(files[i].f, e.N);
            }
            prog.Skip(phase, ids.Count - todo.Count);
            Nd.ParallelFor(todo.Count, t =>
            {
                int i = todo[t]; var (c, f) = files[i]; prog.Start(phase);
                var mine = new List<string[]>();
                try { CheckFile(c, f, C, (k, r) => mine.Add(new[] { k, r })); } catch (Exception e) { mine.Add(new[] { $"{c.Name}:{Path.GetFileName(f)}", "not readable: " + e.Message }); }
                var n = new long[] { NeedMips.ContainsKey(f) ? 1 : 0, NeedSplit.ContainsKey(f) ? 1 : 0 };
                j.Record(phase, new Journal.Entry { Id = ids[i], N = n, Flags = mine.ToArray() });
                foreach (var x in mine) flag(x[0], x[1]);
                prog.Done(phase);
            });
        }

        static void Need(string f, long[] n)
        {
            if (n[0] > 0) NeedMips[f] = true;
            if (n[1] > 0) NeedSplit[f] = true;
        }

        /// <summary>Why the output folders cannot be written: they are made again on every run, so none may be, hold or lie
        /// in one of the packs, reach out of the output folder, or serve two packs.</summary>
        static string NotUsable(Config C, List<PackResource> res, List<string> outDirs)
        {
            string root = Path.GetFullPath(C.Out).TrimEnd('\\', '/');
            var sources = C.Packs.Where(Directory.Exists).Concat(res.SelectMany(r => r.Parts.Prepend(r.Dir))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var d in outDirs)
            {
                if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(d)), root, StringComparison.OrdinalIgnoreCase)) return $"not a folder name for the result: {Path.GetFileName(d)}";
                foreach (var o in Parcel.PartsOf(d).Append(d))
                    if (sources.FirstOrDefault(s => SafeFolder.Overlap(s, o)) is string pack) return $"the pack {pack} is where the result {o} goes: pick another output folder or name";
            }
            return outDirs.GroupBy(d => d, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice ? $"two packs are named {Path.GetFileName(twice.Key)}: rename one" : null;
        }

        static readonly ConcurrentDictionary<string, bool> NeedSplit = new(), NeedMips = new();
        static readonly System.Text.RegularExpressions.Regex WeightFile = new(@"\^(jbib|uppr|accs)_\d{3}_", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly ConcurrentDictionary<string, bool> Fixed = new(StringComparer.OrdinalIgnoreCase);   // output files changed by a fix
        static ConcurrentDictionary<string, bool> TexturesChanged => Fixed;

        /// <summary>Cloth weighted to an arm bone far from the arm (FarWeights), on every top, arm and undershirt of the
        /// combined resource; Rockstar arm 15 of each body (from the user's game) is the reference.</summary>
        static void WeightPass(Config C, Journal j, List<string> dirs, Progress prog, Action<string, string> flag)
        {
            if (string.IsNullOrEmpty(C.Gta)) { prog.Replan("weights", 0); flag("*", "far-weight check skipped: no GTA folder given (the reference arm comes from the game)"); return; }
            var game = GameFiles.Open(C.Gta);
            var skins = new Dictionary<char, Dictionary<int, SharpDX.Vector3[]>>();
            foreach (var g in new[] { 'm', 'f' })
            {
                string ped = g == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
                var (d, e) = game.Load(ped, "uppr_015_r.ydd"); if (d == null) continue;
                var tmp = Path.Combine(Path.GetTempPath(), $"purefx-arm15-{g}-{Guid.NewGuid():N}");
                try
                {
                    var raw = e is RpfResourceFileEntry re ? ResourceBuilder.AddResourceHeader(re, ResourceBuilder.Compress(d)) : d;
                    SafeFile.WriteAllBytes(tmp + ".ydd", raw);
                    WebExport.Mesh(SkinMesh.Load(tmp + ".ydd"), tmp + ".bin");
                    skins[g] = FarWeights.ArmSkin(MeshBin.Load(tmp + ".bin"));
                }
                finally { try { File.Delete(tmp + ".ydd"); File.Delete(tmp + ".bin"); } catch { } }
            }
            var files = dirs.SelectMany(d => Directory.GetFiles(d, "*.ydd", SearchOption.AllDirectories)).Where(f => WeightFile.IsMatch(Path.GetFileName(f))).ToList();
            prog.Replan("weights", files.Count); prog.Stage("weights");
            int fixedFiles = 0, verts = 0;
            Each(j, "weights", files, C.Out, prog, flag, (i, staged, fl) =>
            {
                var f = files[i]; char g = Path.GetFileName(f).StartsWith("mp_f", StringComparison.OrdinalIgnoreCase) ? 'f' : 'm';
                if (skins.TryGetValue(g, out var skin))
                {
                    try
                    {
                        int n = FarWeights.Fix(skin, f, staged);
                        if (n > 0 && File.Exists(staged))
                        {
                            fl(Path.GetFileName(f), $"fixed: {n} vertices were weighted to an arm bone far from the arm (they would spike out when the arm moves)");
                            return (true, new long[] { n });
                        }
                    }
                    catch (Fixes.KeepException ke) { fl(Path.GetFileName(f), "far-weight fix not applied: " + ke.Message); }
                    catch (Exception ex) { fl(Path.GetFileName(f), "far-weight check failed, file kept as it was: " + ex.Message); }
                }
                return (false, new long[1]);
            }, (i, n) =>
            {
                if (n[0] == 0) return;
                Fixed[files[i]] = true; Interlocked.Increment(ref fixedFiles); Interlocked.Add(ref verts, (int)n[0]);
            });
            Console.WriteLine($"weights: {fixedFiles} files fixed ({verts} vertices)");
        }

        /// <summary>Applies the fixes to the combined resource's copies of the flagged files.</summary>
        static void FixOutput(Config C, Journal j, Progress prog, Action<string, string> flag)
        {
            var jobs = (C.FixParts ? NeedSplit.Keys.Select(f => (f, split: true)) : Enumerable.Empty<(string, bool)>())

                .Where(j => Combine.Copies.ContainsKey(j.Item1)).ToList();
            prog.Replan("fix", jobs.Count);
            if (jobs.Count == 0) return;
            prog.Stage("fixing");
            int parts = 0, textures = 0;
            var outs = jobs.Select(x => Combine.Copies[x.Item1]).ToList();
            Each(j, "fix", outs, C.Out, prog, flag, (i, staged, fl) =>
            {
                var (_, split) = jobs[i]; var outF = outs[i];
                try
                {
                    int n = split ? Fixes.SplitParts(outF, staged) : Fixes.AddMips(outF, staged);
                    if (n > 0)
                    {
                        if (split) fl(Path.GetFileName(outF), $"fixed: {n} part(s) split into pieces of at most 60000 indices");
                        else fl(Path.GetFileName(outF), $"fixed: mipmaps added to {n} texture(s)");
                        return (true, new long[] { n });
                    }
                }
                catch (Fixes.KeepException e) { fl(Path.GetFileName(outF), "not fixed: " + e.Message); }
                catch (Exception e) { fl(Path.GetFileName(outF), $"fix failed, file kept as it was: {e.Message}"); }
                return (false, new long[1]);
            }, (i, n) =>
            {
                if (n[0] == 0) return;
                Fixed[outs[i]] = true;
                if (jobs[i].Item2) Interlocked.Add(ref parts, (int)n[0]); else Interlocked.Add(ref textures, (int)n[0]);
            });
            Console.WriteLine($"fixed: {parts} model parts split, {textures} textures given mipmaps");
        }

        internal static bool WillFix(string file) => NeedMips.ContainsKey(file) || NeedSplit.ContainsKey(file);

        internal static void CheckFile(Collection c, string f, Config C, Action<string, string> flag)
        {
            var name = Path.GetFileName(f); long size = new FileInfo(f).Length;
            var (rsc7, sys, gfx) = Rsc.Header(f);
            if (!rsc7 && (name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".yft", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)))
            { flag($"{c.Name}:{name}", "not an RSC7 resource (locked by FiveM escrow, or broken): build 3570 can't load it"); return; }
            if ((name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)) && Legacy.State(f) == FileState.Enhanced)
            { flag($"{c.Name}:{name}", "made for GTA V Enhanced: PureFX and GTA V Legacy servers need Legacy files. Add it with Add clothing in the Library, which converts it"); return; }
            double mem = (sys + gfx) / 1048576.0;
            if (mem > 16) flag($"{c.Name}:{name}", $"takes {mem:F1} MiB of memory (system {sys / 1048576.0:F1} + graphics {gfx / 1048576.0:F1}): over 16 MiB, FiveM warns about oversized assets and players freeze or get dropped while it loads");
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext == ".ytd")
            {
                var (d, e) = Studio.ReadResource(f); var y = new YtdFile(); y.Load(d, e);
                foreach (var t in y.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>())
                {
                    if ((t.Name ?? "").Any(ch => ch > 126 || ch < 32)) flag($"{c.Name}:{name}", $"texture name \"{t.Name}\" has characters (such as the 0xD7 x sign) CodeWalker changes when saving: the game would not find the texture, so this file is never re-saved");
                    if ((t.Width % 4 != 0 || t.Height % 4 != 0) && t.Format.ToString().Contains("DXT", StringComparison.OrdinalIgnoreCase)) flag($"{c.Name}:{name}", $"texture {t.Name} is {t.Width}x{t.Height}: block-compressed sides must be multiples of 4 (crashes or renders blank)");
                    if (Math.Max(t.Width, t.Height) > C.FlagTextureAbove) flag($"{c.Name}:{name}", $"texture {t.Name} is {t.Width}x{t.Height}: heavy on players' video memory");
                    if (t.Levels <= 1 && Math.Max(t.Width, t.Height) > 64) { flag($"{c.Name}:{name}", $"texture {t.Name} has no mipmaps: shimmers at distance and costs more memory"); NeedMips[f] = true; }
                }
            }
            else if (ext == ".ydd")
            {
                var (d, e) = Studio.ReadResource(f); var y = new YddFile(); y.Load(d, e);
                // textures carried inside the model: same checks as a .ytd's
                foreach (var t in (y.Drawables ?? Array.Empty<Drawable>()).SelectMany(dr => dr?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()))
                {
                    if ((t.Name ?? "").Any(ch => ch > 126 || ch < 32)) flag($"{c.Name}:{name}", $"embedded texture name \"{t.Name}\" has characters CodeWalker changes when saving: this file is never re-saved");
                    if ((t.Width % 4 != 0 || t.Height % 4 != 0) && t.Format.ToString().Contains("DXT", StringComparison.OrdinalIgnoreCase)) flag($"{c.Name}:{name}", $"embedded texture {t.Name} is {t.Width}x{t.Height}: block-compressed sides must be multiples of 4 (crashes or renders blank)");
                    if (Math.Max(t.Width, t.Height) > C.FlagTextureAbove) flag($"{c.Name}:{name}", $"embedded texture {t.Name} is {t.Width}x{t.Height}: heavy on players' video memory");
                    if (t.Format is TextureFormat.D3DFMT_A8R8G8B8 or TextureFormat.D3DFMT_X8R8G8B8 or TextureFormat.D3DFMT_A8B8G8R8 && Math.Max(t.Width, t.Height) >= 256) flag($"{c.Name}:{name}", $"embedded texture {t.Name} is uncompressed ({t.Width}x{t.Height}, {t.Format}): 4 to 8 times the memory of a compressed one");
                }
                {
                    int verts = (y.Drawables ?? Array.Empty<Drawable>()).Sum(dr => (dr?.DrawableModels?.High ?? Array.Empty<DrawableModel>()).Sum(m => (m?.Geometries ?? Array.Empty<DrawableGeometry>()).Sum(g => g?.VertexData?.VertexCount ?? 0)));
                    var rest = name.Contains('^') ? name[(name.IndexOf('^') + 1)..] : name;
                    string pre = rest.StartsWith("p_") ? "p_" : rest.Length >= 4 ? rest[..4].ToLowerInvariant() : rest;
                    int budget = pre switch { "feet" or "p_" or "berd" or "teef" or "hand" => C.VertsSmall, "jbib" or "lowr" or "hair" or "accs" or "uppr" => C.VertsMid, _ => C.VertsBig };
                    if (verts > budget) flag($"{c.Name}:{name}", $"{verts} vertices in its high detail, over the {budget / 1000}k budget for this category: heavy to stream, a decimate candidate");
                }
                foreach (var dr in y.Drawables ?? Array.Empty<Drawable>())
                    foreach (var m in dr?.DrawableModels?.High ?? Array.Empty<DrawableModel>())
                        foreach (var g in m?.Geometries ?? Array.Empty<DrawableGeometry>())
                            if ((g?.IndexBuffer?.Indices?.Length ?? 0) > 65535)
                            { flag($"{c.Name}:{name}", $"a part has {g.IndexBuffer.Indices.Length} indices: the game draws only its first 65535 (holes in game)"); NeedSplit[f] = true; return; }
            }
        }

        static void WriteLayout(Config C, List<PackResource> res, Dictionary<string, Combine.Placement> place, Dictionary<PieceKey, Contents> prints, List<string> made, List<string> outDirs)
        {
            var layout = ArmFit.Pipe.Layout.Load(C.Layout) ?? new Layout();
            var now = new List<(string id, PieceKey at, string resource, string[] files)>();
            foreach (var c in res.SelectMany(r => r.Collections).Where(c => c.Ymt != null))
                foreach (var (prefix, n) in c.Drawables.Concat(c.Props))
                    for (int i = 0; i < n; i++)
                    {
                        var key = new PieceKey(c.Ped[3], c.Name, prefix, i);
                        var at = place == null ? key : place.TryGetValue(c.Key, out var p) && p.At(prefix, i) is { } to ? key with { Coll = to.name, Index = to.index } : null;
                        if (at != null) now.Add((ArmFit.Pipe.Layout.IdOf(prints, key), at, place == null ? c.Resource : C.OutName, ArmFit.Pipe.Layout.ContentsOf(prints, key).Files));
                    }
            if (place == null) layout.Pieces.Clear();
            else foreach (var (id, was) in ArmFit.Pipe.Layout.Match(layout, now.Select(x => (x.id, x.at.Gender.ToString(), x.at.SlotText, x.files)))) if (id != was) layout.Pieces.Remove(was);
            foreach (var p in layout.Pieces.Values) p.Empty = true;
            foreach (var (id, at, resource, files) in now) layout.Add(id, at, resource, files);
            layout.GameBuild = C.GameBuild; layout.Resources = made.Select(d => Path.GetFileName(d.TrimEnd('\\', '/'))).ToList();
            layout.ReadCollections(outDirs); layout.Parts = Parcel.Parts(made);
            layout.Save(Path.Combine(C.Out, "layout.json"));
        }

        /// <summary>Proof: every item of the packs is in the combined resource with the same drawable number (counted
        /// from the start of the first pack) and, unless textures were capped, the very same file bytes.</summary>
        static void Verify(List<string> packs, string outDir, Dictionary<string, Combine.Placement> place, bool texturesChanged, Action<string, string> flag)
        {
            int bad = 0, ok = 0, files = 0, same = 0;
            var zero = new Dictionary<string, int>();
            foreach (var g in new[] { 'm', 'f' })
            {
                var before = Pictures.FromFolders(packs, g, zero); var after = Pictures.FromFolders(new[] { outDir }, g, zero);
                var byKey = after.ToDictionary(i => (i.Coll.ToLowerInvariant(), i.Comp, i.Index), i => i);
                foreach (var i in before)
                {
                    if (!place.TryGetValue(Collection.KeyOf(g == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01", i.Coll), out var p)) continue;
                    var to = p.At(i.Comp, i.Index) ?? (p.Name(i.Comp), i.Index);
                    if (!byKey.TryGetValue((to.Item1.ToLowerInvariant(), i.Comp, to.Item2), out var j)) { bad++; flag(i.Key, "missing after combining"); continue; }
                    if (p.NameOf.Count == 0 && p.Pieces == null && i.Global != j.Global) { bad++; flag(i.Key, $"drawable number changes: {i.Global} -> {j.Global}"); continue; }
                    ok++;
                }
            }
            // file bytes
            var map = Directory.GetFiles(Path.Combine(outDir, "stream")).ToDictionary(f => Path.GetFileName(f).ToLowerInvariant(), f => f);
            foreach (var r in Packs.Read(packs, (_, _) => { }))
                foreach (var c in r.Collections)
                {
                    if (!place.TryGetValue(c.Key, out var p)) continue;
                    foreach (var f in c.Files)
                    {
                        var n = Path.GetFileName(f); var rest = n[(n.IndexOf('^') + 1)..]; var parsed = Packs.Parse(rest);
                        if (parsed == null || p.At(parsed.Value.prefix, parsed.Value.index) is not { } to) continue;
                        var (prefix, index, at) = parsed.Value; bool prop = prefix.StartsWith("p_");
                        var nn = $"{(prop ? $"{c.Ped}_p_{to.name}" : $"{c.Ped}_{to.name}")}^{rest[..at]}{to.index:000}{rest[(at + 3)..]}".ToLowerInvariant();
                        files++;
                        if (!map.TryGetValue(nn, out var g2)) { bad++; flag(n, "file missing after combining"); continue; }
                        if ((texturesChanged && n.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)) || Fixed.ContainsKey(g2)) { same++; continue; }   // changed on purpose
                        if (Hash(f) == Hash(g2)) same++; else { bad++; flag(n, "file content changed while combining"); }
                    }
                }
            Console.WriteLine($"verify: {ok} items keep their drawable number, {same} of {files} files unchanged (or changed only by a fix), {bad} problems");
            if (bad > 0) flag("*", $"combining check found {bad} problems: do not use the combined resource before they are looked at");
        }

        static string Hash(string f) { using var s = File.OpenRead(f); return Convert.ToHexString(SHA1.HashData(s)); }
    }
}
