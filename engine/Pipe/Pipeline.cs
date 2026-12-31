using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArmFit.Pipe
{
    /// <summary>
    /// One command for the generated-undershirt work (milestone 1): folder inputs in, ready FiveM resources out.
    ///   purefx-engine run &lt;pipeline.json&gt; [--force] [--only key1,key2]
    /// Stages (each skips work whose output already exists, so an interrupted run resumes):
    ///   assets  body, head, trousers, shirt templates (subdivided, collar ring), fixed torso meshes
    ///   tops    the top's mesh per key (tops with no usable drawable are flagged and left out)
    ///   fit     shirt layer (first pass) -> weights -> seen maps -> layer with the pose pass -> weights -> trim -> seen maps
    ///           -> cut (sleeves unless a vest, hidden shirt). Closed tops (shirt chest seen in under openChest px) get no shirt.
    ///   torso   top + shirt as one garment: generated torso (Rockstar skin seen with it), candidates scored, pick
    ///   export  shirt and torso drawables split over as many collections as needed (255 drawables each), textures, .ymt,
    ///           shop meta, fxmanifest, card data (shirt_map.json, shirt_torso.json); every top left out or with an issue
    ///           is listed in flags.json
    /// </summary>
    public static class Pipeline
    {
        public sealed class Config
        {
            public string Gender { get; set; } = "m";
            public string Data { get; set; }          // game data folder: rock/, parts/, anims/, bundle/, forced_game.txt
            public string Rock { get; set; }          // optional: each of them somewhere else
            public string Parts { get; set; }
            public string Anims { get; set; }
            public string Bundle { get; set; }
            public string Forced { get; set; }
            public string Poses { get; set; }         // all poses (json)
            public string PosesCalm { get; set; }     // calm poses: idle, walk, run, sprint
            public string Keys { get; set; }          // optional json list of top keys to look at (default: every top of the gender)
            public List<string> NoShirt { get; set; }    // tops that never get a shirt (e.g. tops with their own inner shirt)
            public List<string> ForceShirt { get; set; } // tops that always get one (the user's "needs a shirt" answer)
            public List<string> Tuck { get; set; }       // tops whose own model is tucked into the trousers: the shirt is tucked in too
            public List<string> SlimSleeves { get; set; } // tops whose slim sleeves let Rockstar 8's forearm through: T-shirt torso = hands + wrist
            public int OpenChest { get; set; } = 10000;  // a top is open (gets a shirt) when the shirt's front chest shows in this many pixels
            // tops with a small V (a hoodie or jacket open at the neck) get an optional T-shirt from this many pixels: no
            // button-up, and the menu's Auto leaves them without
            public int OptionalChest { get; set; } = 6000;
            public double TightGap { get; set; } = -0.006;
            public double OptionalDepth { get; set; } = 0.06;   // closed tops whose front opening runs this far down the middle get an optional T-shirt (0 = off)
            // small-V tops whose front opening runs this far down the middle (m) are open: a zip jacket open to below the chest
            // (25 cm) needs its T-shirt; half-zips and zip tops closed at the chest run 6.5 to 20 cm. 0 = off, e.g. 0.22
            public double OpenDepth { get; set; } = 0.22;
            // the hands arm (hands + wrist + the chest in the top's V, fitted to the top) is worn when it scores within this
            // share of the best arm with more skin: skin the top always covers can only poke through. 0 = off,
            // sensible 0.05 .. 0.2, e.g. 0.1
            public double HandsOnlyWithin { get; set; } = 0.1;
            // a closed top whose front chest shows in this many pixels has a V: its hands arm keeps the neck and chest.
            // Crew necks and hoodies show 0-40, a shirt collar open at the neck about 170. Sensible 50 .. 500, e.g. 100
            public int ArmVChest { get; set; } = 100;
            public string ArmCheck { get; set; }   // [{key, current: "rock:N" | arm .bin path | null}]: tops whose own arm (no shirt on) is checked against thin arms   // tops whose cloth sits more than this inside the skin (median) get no undershirt
            public string Work { get; set; }          // intermediate files
            public string Out { get; set; }           // finished resources
            public string Textures { get; set; }      // jt_white.ytd, jt_black.ytd, jb_white.ytd, jb_black.ytd, arm.ytd
            public string YmtTemplate { get; set; }   // .ymt of a pack the game loads (flags for new collections)
            public string ShirtCollection { get; set; }   // first collection; more are numbered on (m2, m3, ...); default per body: BodyFacts
            public string TorsoCollection { get; set; }
            public string ShirtResource { get; set; }
            public string TorsoResource { get; set; }
            public int MaxPerCollection { get; set; } = 255;   // drawables per collection (255 = the one-byte drawable index)
            public double? Load { get; set; }
            // only the arm check (the top's own arm without a shirt) and the sleeve list: no shirts are fitted or exported
            public bool ArmsOnly { get; set; }          // share of the machine the engine may use, 0.05 .. 1 (default 0.7)
            // layout.json of the last export: every shirt and arm in it keeps its collection and number. A path that does not
            // exist yet starts a new one. Empty = no layout is kept. Example: "layout.json" in the project folder
            public string Layout { get; set; }
            // folder of the torsos shaped in the Library (shapes_<g>.json, models/): each keeps its number in every run, and a
            // new one gets its number here. Example: "shaped" in the project folder
            public string Shaped { get; set; }
            // pack torsos ("collection:index") the arm check may pick. Empty = every custom torso found in the packs
            public List<string> CustomArms { get; set; }
            // tops whose movement is repaired before they are fitted. Example: ["f:my_pack_f1:25"]
            public List<string> Repair { get; set; }
            // pack torsos never used as a body or an arm, one number or a range. Example: ["my_pack_f1:0-240", "my_pack_f2:3"]
            public List<string> SkipTorsos { get; set; }
        }

        static Config C; static char G; static string W; static bool Force; static HashSet<string> Only; static Progress Prog;
        static readonly List<Dictionary<string, string>> Flags = new();

        /// <summary>A top left out (or an issue worth reporting): written to &lt;out&gt;/flags.json for the user.</summary>
        static void Flag(string key, string stage, string reason, bool skipped = true)
        {
            lock (Flags) Flags.Add(new() { ["key"] = key, ["stage"] = stage, ["reason"] = reason, ["result"] = skipped ? "left out" : "note" });
            Log($"FLAG {key} [{stage}] {reason}");
        }
        static string[] Styles => Body.Crop == null ? new[] { "t", "b" } : new[] { "t", "b", "c" };
        static readonly HashSet<string> Optional = new(StringComparer.OrdinalIgnoreCase);   // small-V tops: optional T-shirt only
        static readonly HashSet<string> TeeOnly = new(StringComparer.OrdinalIgnoreCase);    // small-V tops open far down the front: T-shirt only, worn by Auto
        static readonly Dictionary<string, long> ChestSeen = new(StringComparer.OrdinalIgnoreCase);   // front chest pixels a top shows (OpenChest)
        static bool OneShirt(string k) => Optional.Contains(k) || TeeOnly.Contains(k);
        static BodyFacts Body => BodyFacts.Of(G);
        static bool OpenNeck(string st) => st != "t";
        const double CustomFrom = 10000, PokeFrom = 300;
        static List<string> packArms;
        static List<string> PackArms()
        {
            if (C.CustomArms != null) return C.CustomArms;
            if (packArms != null) return packArms;
            var ours = C.TorsoCollection.TrimEnd("0123456789".ToCharArray());
            var skip = (C.SkipTorsos ?? new()).Select(s => { int colon = s.LastIndexOf(':'); var n = s[(colon + 1)..].Split('-').Select(int.Parse).ToArray(); return (coll: s[..colon], from: n[0], to: n[^1]); }).ToList();
            var rows = CustomTorsos.Find(G, Catalog.PackTorsos(G).Where(x => !x.coll.StartsWith(ours, StringComparison.OrdinalIgnoreCase) && !skip.Any(s => s.coll.Equals(x.coll, StringComparison.OrdinalIgnoreCase) && x.index >= s.from && x.index <= s.to)), Path.Combine(W, "arms", "pack_torsos.json"));
            packArms = rows.Where(r => r.Left == null).Select(r => r.Key).ToList();
            Log($"custom torsos: {packArms.Count} of {rows.Count} in the packs; " + string.Join(", ", rows.Where(r => r.Left != null).GroupBy(r => r.Left.StartsWith("a fitted copy") ? "fitted copies" : r.Left).Select(g => $"{g.Count()} {g.Key}")));
            return packArms;
        }

        static string Tpl(string st) => st == "t" ? Body.Tee : st == "c" ? Body.Crop : Body.ButtonUp;
        static string TplColl(string st) => st == "t" ? Body.TeeColl : st == "b" ? Body.ButtonUpColl : Body.CropColl;
        static string TplFile(string st) => $"{(TplColl(st).Length > 0 ? TplColl(st) + "_" : "")}jbib_{Tpl(st)}";
        static string Kind(string st) => st == "t" ? "tee" : st == "c" ? "crop" : "bu";
        static string N(string key) => key.Replace(':', '_');

        public static int Run(string[] args)
        {
            C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Force = args.Contains("--force");
            if (C.Load is double load) Throttle.Set(load);
            int oi = Array.IndexOf(args, "--only"); Only = oi > 0 ? args[oi + 1].Split(',').Select(TopKey).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
            G = C.Gender[0]; W = Path.GetFullPath(C.Work); Directory.CreateDirectory(W);
            C.ShirtCollection ??= Body.ShirtCollection; C.TorsoCollection ??= Body.TorsoCollection; C.ShirtResource ??= Body.ShirtResource; C.TorsoResource ??= Body.TorsoResource;
            if (string.IsNullOrEmpty(C.PosesCalm) || C.PosesCalm == C.Poses) C.PosesCalm = CalmPoses();
            // game data locations for every part of the engine (and the child processes)
            void Env(string n, string v) => Environment.SetEnvironmentVariable(n, v);
            string D(string own, string sub) => own ?? Path.Combine(C.Data ?? throw new Exception("config: data folder missing"), sub);
            Env("ARMFIT_ROCK", D(C.Rock, "rock")); Env("ARMFIT_PARTS", D(C.Parts, "parts")); Env("ARMFIT_ANIMS", D(C.Anims, "anims"));
            Env("ARMFIT_BUNDLE", D(C.Bundle, "bundle")); Env("ARMFIT_FORCED", D(C.Forced, "forced_game.txt")); Env("ARMFIT_VIEWS", "dense");
            ArmPoses = JumpPoses(D(C.Anims, "anims"));
            var all = C.Keys != null ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(C.Keys)) : Catalog.Tops(G).Select(t => t.Key).ToList();
            all = all.Where(k => k[0] == G).Distinct().ToList();
            var keys = all.Where(k => Only == null || Only.Contains(k)).ToList();
            foreach (var k in Only ?? new()) if (!keys.Contains(k, StringComparer.OrdinalIgnoreCase)) Flag(k, "tops", "not in the clothing list");
            var sw = Stopwatch.StartNew();
            // work units for the progress bar and the estimated finish time (see Progress)
            Prog = new Progress(W); int n = keys.Count;
            Prog.Plan("assets", 1); Prog.Plan("top", n);
            foreach (var (kind, per) in Kinds) Prog.Plan(kind, per * n);
            Prog.Plan("export", n);
            if (C.ArmCheck != null) foreach (var (kind, per) in ArmKinds) Prog.Plan(kind, per * n);
            Log($"run: {keys.Count} tops, work {W}, out {C.Out}, load {Throttle.Load * 100:F0}% ({Throttle.Workers} of {Throttle.Cores} cores)");
            Prog.Stage("assets"); Prog.Start("assets"); Assets(); Prog.Done("assets"); Log($"assets done ({sw.Elapsed:mm\\:ss})");
            Directory.CreateDirectory(C.Out);
            try
            {
            Prog.Stage("tops"); keys = Tops(keys); var allTops = keys.ToList(); Log($"tops done ({sw.Elapsed:mm\\:ss})");
            // forearm cloth per top (cm2): long sleeves cover Rockstar 8's forearm, which then comes through them when the
            // arm bends
            var sleeves = allTops.ToDictionary(k => k, k => Math.Round(ClothOn(MeshBin.Load(TopBin(k)), new[] { 41, 65, 70, 94 }) * 1e4));
            SafeFile.WriteAllText(Path.Combine(C.Out, "sleeves.json"), JsonSerializer.Serialize(sleeves));
            LongSleeves = sleeves.Where(kv => kv.Value > 300).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (C.ArmsOnly) keys = new();
            Prog.Stage("fit"); keys = Fit(keys); Log($"fit done ({sw.Elapsed:mm\\:ss})");
            if (!Body.Women) { VTorsos(keys); Log("button-up V torsos done"); }
            Prog.Stage("torso"); var picks = Torso(keys); Log($"torso done ({sw.Elapsed:mm\\:ss})");
            Prog.Stage("arms"); var arms = Arms(allTops, picks); Prog.Finish("thinarm", "body", "armgen", "armrough", "arm"); Log($"arm check done ({sw.Elapsed:mm\\:ss})");
            if (Only != null) keys = WithEarlierTops(all, keys, picks, arms);
            // numbers go out in the order of the top list, whichever tops this run scored
            arms = arms.OrderBy(a => all.FindIndex(k => k.Equals(a.Key, StringComparison.OrdinalIgnoreCase))).ToDictionary(a => a.Key, a => a.Value);
            SaveState(picks, arms);
            Prog.Stage("export"); Export(keys, picks, arms); Prog.Stage("done"); Log($"export done ({sw.Elapsed:mm\\:ss})");
            }
            finally
            {
                if (Only != null) Flags.InsertRange(0, EarlierFlags(all));
                SafeFile.WriteAllText(Path.Combine(C.Out, "flags.json"), JsonSerializer.Serialize(Flags, new JsonSerializerOptions { WriteIndented = true }));
                Log($"{Flags.Count} flags written to {Path.Combine(C.Out, "flags.json")}");
            }
            return 0;
        }

        // ------------------------------------------------------------------ helpers
        static readonly object logLock = new();
        static void Log(string s) { lock (logLock) { Console.WriteLine(s); File.AppendAllText(Path.Combine(W, "run.log"), $"{DateTime.Now:HH:mm:ss} {s}\n"); } }
        static string A(string f) => Path.Combine(W, "assets", f);
        /// <summary>True when `f` must be made: forced, missing, or older than one of its inputs.</summary>
        static bool Need(string f, params string[] inputs)
        {
            if (!File.Exists(f) || (Force && (Only == null || OfOnly(f)))) return true;
            var t = File.GetLastWriteTimeUtc(f);
            return inputs.Any(i => File.Exists(i) && File.GetLastWriteTimeUtc(i) > t);
        }

        /// <summary>What a work file was made from that its inputs' times do not tell (version, settings, source file), kept beside it.</summary>
        static bool Noted(string f, string note) => File.Exists(f + ".v") && File.ReadAllText(f + ".v") == note;

        /// <summary>Writes `f` and its note. A file that was made again only because of its note keeps its time when it comes
        /// out the same, so the steps after it are not made again. Returns true when `f` changed.</summary>
        static bool Save(string f, string note, bool needed, Action<string> write)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f)); var fresh = f + ".new"; write(fresh);
            bool same = !needed && File.ReadAllBytes(f).AsSpan().SequenceEqual(File.ReadAllBytes(fresh));
            if (same) File.Delete(fresh); else File.Move(fresh, f, true);
            SafeFile.WriteAllText(f + ".v", note);
            return !same;
        }

        /// <summary>Size and time of a source file. A changed one only means the file is read again: Save compares the mesh, so
        /// a pack or game data copied anew (same models, other times) refits nothing.</summary>
        static string SourceNote(string file) { var f = new FileInfo(file); return $"{f.Length}|{f.LastWriteTimeUtc.Ticks}"; }

        static bool Repaired(string k) => C.Repair?.Contains(k, StringComparer.OrdinalIgnoreCase) == true;
        /// <summary>The cloth a body is fitted to when the top's own file is not the model that is worn (repaired movement).</summary>
        static MeshBin RepairedCloth(string k) => Repaired(k) ? MeshBin.Load(TopBin(k)) : null;
        static bool Tucked(string k) => C.Tuck?.Contains(k, StringComparer.OrdinalIgnoreCase) == true;
        static string ShirtNote(string k) => ShirtLayer.Version + (Tucked(k) ? " tucked" : "") + (Repaired(k) ? " repaired" : "");

        static readonly HashSet<string> Calm = new() { "idle", "walk_0.00", "walk_0.25", "walk_0.50", "walk_0.75", "run_0.25", "run_0.75", "sprint_0.30" };

        /// <summary>Frames of the game's jump (move_jump, jump_launch_l) where the top swings off the body: a slit or a lifted
        /// hem there showed the inside of a closed hoodie over an arms-only torso, and no captured pose moves that way.</summary>
        static readonly float[] JumpFrames = { 0.4f, 0.6f };

        /// <summary>The arm check's poses: the captured ones plus the jump frames, when the data folder has the jump clip
        /// (extract copies it); otherwise the captured ones alone, with a flag.</summary>
        static string JumpPoses(string anims)
        {
            if (!File.Exists(Path.Combine(anims, "move_jump.ycd"))) { Flag("*", "arms", "no jump clip in the game data (extract it again): the arm check runs without a jump", skipped: false); return C.Poses; }
            var doc = JsonNode.Parse(File.ReadAllText(C.Poses)); var list = doc["poses"].AsArray();
            foreach (var f in JumpFrames) list.Add(new JsonObject { ["name"] = $"jump_{f:F2}", ["clip"] = new JsonArray("move_jump", "jump_launch_l", f) });
            string file = Path.Combine(W, "poses_arms.json"), text = doc.ToJsonString();
            if (!File.Exists(file) || File.ReadAllText(file) != text) SafeFile.WriteAllText(file, text);
            return file;
        }

        static string ArmPoses;

        static string CalmPoses()
        {
            var doc = JsonNode.Parse(File.ReadAllText(C.Poses));
            doc["poses"] = new JsonArray(doc["poses"].AsArray().Where(p => Calm.Contains(p["name"].GetValue<string>())).Select(p => p.DeepClone()).ToArray());
            string file = Path.Combine(W, "poses_calm.json"), text = doc.ToJsonString();
            if (!File.Exists(file) || File.ReadAllText(file) != text) SafeFile.WriteAllText(file, text);
            return file;
        }

        /// <summary>The poses a body is fitted to: the calm ones, and hands up, which lifts the shoulders through a top that
        /// covers them in every calm pose.</summary>
        static List<Pose> BodyPoses()
        {
            var sk = Skel.Load(Paths.Yft(G)); var list = sk.FromGameCapture(C.PosesCalm).poses;
            if (!list.Any(p => p.Name == "handsup")) list.AddRange(sk.FromGameCapture(C.Poses).poses.Where(p => p.Name == "handsup"));
            return list;
        }

        static string TopKey(string key)
        {
            var p = key.Trim().Split(':');
            return p.Length == 4 && p[2] == "11" ? $"{p[0]}:{(p[1].Length == 0 ? "base" : p[1])}:{p[3]}" : key.Trim();
        }

        static bool OfOnly(string file)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            return Only.Any(k => name.Equals(N(k), StringComparison.OrdinalIgnoreCase) || name.EndsWith("_" + N(k), StringComparison.OrdinalIgnoreCase));
        }

        sealed class State
        {
            public Dictionary<string, Dictionary<string, string>> Picks { get; set; } = new();
            public Dictionary<string, string> Arms { get; set; } = new();
            public List<string> Optional { get; set; } = new();
            public List<string> TeeOnly { get; set; } = new();
            public List<string> Empty { get; set; } = new();
        }

        static string StateFile => Path.Combine(W, "state.json");
        static readonly HashSet<string> Empty = new(StringComparer.OrdinalIgnoreCase);

        static void SaveState(Dictionary<string, Dictionary<string, string>> picks, Dictionary<string, (string c, string f)> arms)
        {
            var s = new State { Picks = picks, Arms = arms.ToDictionary(a => a.Key, a => a.Value.c), Optional = Optional.ToList(), TeeOnly = TeeOnly.ToList(), Empty = Empty.ToList() };
            SafeFile.WriteAllText(StateFile + ".tmp", JsonSerializer.Serialize(s)); File.Move(StateFile + ".tmp", StateFile, true);
        }

        static string ArmFile(string key, string c) => c is "thin" or "thinv" or "thinw" or "thinwv" or "thinf" or "gen" or "body" ? Path.Combine(W, "arms", $"{c}_{N(key)}.bin") : null;

        static List<string> WithEarlierTops(List<string> all, List<string> keys, Dictionary<string, Dictionary<string, string>> picks, Dictionary<string, (string c, string f)> arms)
        {
            if (!File.Exists(StateFile)) return keys;
            var s = JsonSerializer.Deserialize<State>(File.ReadAllText(StateFile));
            // the tops outside this run that are still in the packs
            var earlier = all.Where(k => !Only.Contains(k)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, p) in s.Picks)
            {
                if (!earlier.Contains(k) || Styles.Any(st => !File.Exists(F(st, "shirt", k)))) continue;
                picks[k] = p;
                if (s.Optional.Contains(k)) Optional.Add(k);
                if (s.TeeOnly.Contains(k)) TeeOnly.Add(k);
            }
            foreach (var (k, c) in s.Arms) if (earlier.Contains(k) && (ArmFile(k, c) is not string f || File.Exists(f))) arms[k] = (c, ArmFile(k, c));
            foreach (var k in s.Empty) if (earlier.Contains(k)) Empty.Add(k);
            return all.Where(picks.ContainsKey).ToList();
        }

        /// <summary>Flags of the tops outside this run. General ones ("*") tell about the run that wrote them, so only this
        /// run's own stay.</summary>
        static List<Dictionary<string, string>> EarlierFlags(List<string> all)
        {
            var f = Path.Combine(C.Out, "flags.json"); var known = all.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return File.Exists(f) ? JsonSerializer.Deserialize<List<Dictionary<string, string>>>(File.ReadAllText(f)).Where(x => x.GetValueOrDefault("key") is string k && !Only.Contains(k) && known.Contains(k)).ToList() : new();
        }

        static string ScoreFile(string dir, string c) => Path.Combine(dir, $"score_{c.Replace(':', '_')}{(Only == null ? "" : "_only")}.jsonl");

        /// <summary>The top a score line is about; null for a line cut off by a power loss, so its top is scored again.</summary>
        static string ScoredKey(string line)
        {
            try { using var d = JsonDocument.Parse(line); return d.RootElement.GetProperty("key").GetString(); }
            catch (JsonException) { return null; }
        }

        static void KeepScores(string dir, string c)
        {
            if (Only == null) return;
            string fresh = ScoreFile(dir, c), full = Path.Combine(dir, $"score_{c.Replace(':', '_')}.jsonl");
            if (!File.Exists(full) || !File.Exists(fresh)) return;
            var lines = File.ReadLines(full).Where(l => ScoredKey(l) is string k && !Only.Contains(k)).Concat(File.ReadLines(fresh)).ToList();
            SafeFile.WriteAllLines(full, lines);
        }

        /// <summary>Runs another command of this engine as a child process (GPU stages keep their own memory).</summary>
        static void Self(string label, IDictionary<string, string> env, params string[] a) => SelfP(label, env, null, a);

        /// <summary>As Self; every output line that starts with a top key ("m:...") counts one unit of `kind`.</summary>
        static void SelfP(string label, IDictionary<string, string> env, string kind, params string[] a)
        {
            var logf = Path.Combine(W, "logs", label + ".log"); Directory.CreateDirectory(Path.GetDirectoryName(logf));
            int code = Child(logf, env, kind, a);
            if (Crashes.Contains(code)) { Log($"{label} crashed (exit {code:X8}), started again"); code = Child(logf, env, kind, a); }
            if (code != 0) throw new Exception($"{label} failed (exit {code}), see {logf}");
        }

        /// <summary>Exit codes of a process that broke down by itself (.NET runtime error, access violation, heap corruption,
        /// stack check), not by an error in its input.</summary>
        static readonly int[] Crashes = { unchecked((int)0x80131506), unchecked((int)0xC0000005), unchecked((int)0xC0000374), unchecked((int)0xC0000409) };

        static int Child(string logf, IDictionary<string, string> env, string kind, string[] a)
        {
            var exe = Environment.ProcessPath; var pre = new List<string>();
            if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) pre.Add(typeof(Pipeline).Assembly.Location);
            var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var x in pre.Concat(a)) psi.ArgumentList.Add(x);
            if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;
            using var p = new Process { StartInfo = psi };
            var outp = new System.Text.StringBuilder(); var errp = new System.Text.StringBuilder();
            if (kind != null) Prog.Start(kind);
            p.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (outp) outp.AppendLine(e.Data);
                if (e.Data is "paused" or "resumed") Console.WriteLine(e.Data);
                if (kind != null && e.Data.Length > 2 && e.Data[0] == G && e.Data[1] == ':') Prog.Done(kind);
            };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (errp) errp.AppendLine(e.Data); };
            p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine(); p.WaitForExit();
            if (kind != null) Prog.Stop(kind);
            SafeFile.WriteAllText(logf, outp.ToString() + errp);
            return p.ExitCode;
        }

        static void Jobs(string file, IEnumerable<(string key, string tee)> jobs) =>
            SafeFile.WriteAllText(file, JsonSerializer.Serialize(jobs.Select(j => new Dictionary<string, string> { ["topKey"] = j.key, ["tee"] = j.tee })));

        static void SaveSkin(SkinMesh m, string f) { Directory.CreateDirectory(Path.GetDirectoryName(f)); WebExport.Mesh(m, f); }

        // ------------------------------------------------------------------ stages
        static void Assets()
        {
            Directory.CreateDirectory(A(""));
            if (Need(A("arm15.bin")))
            {
                var (ids, arms) = Measure.Arms(G);
                SaveSkin(arms[Array.IndexOf(ids, 15)], A("arm15.bin"));
                if (Body.HasArm8) SaveSkin(arms[Array.IndexOf(ids, 8)], A("arm8.bin"));
            }
            if (Need(A("head.bin"))) SaveSkin(SkinMesh.Load(Paths.Part(G, "head_000_r.ydd")), A("head.bin"));
            if (Need(A("lowr.bin"))) SaveSkin(SkinMesh.Load(Paths.Part(G, "lowr_000_r.ydd")), A("lowr.bin"));
            var arm15 = MeshBin.Load(A("arm15.bin"));
            foreach (var st in Styles)
            {
                string s = TplFile(st), raw = A($"{s}.bin"), sub = A($"{s}_s2.bin");
                if (Need(raw)) SaveSkin(SkinMesh.Load(Catalog.Resolve(G, TplColl(st), "jbib", int.Parse(Tpl(st)))), raw);
                if (Need(sub))
                {
                    var (m, par) = Subdiv.Run(MeshBin.Load(raw), 2); m.Save(sub);
                    SafeFile.WriteAllText(A($"{s}_s2.map.json"), "[" + string.Join(", ", par.Select(p => $"[{p[0]}, {p[1]}]")) + "]");
                }
                if (Need(A($"{s}_s2.collar"))) SafeFile.WriteAllLines(A($"{s}_s2.collar"), Collar.Ids(MeshBin.Load(sub), arm15).Select(i => i.ToString()));
            }
            // fixed torsos: Rockstar 8 on arm 15's vertices, hands + wrist, arms only, and each with the collar skin a button-up leaves open
            if (Body.HasArm8 && Need(A("torso_r8.bin"))) NeckArm.SubsetOf(arm15, MeshBin.Load(A("arm8.bin"))).Save(A("torso_r8.bin"));
            if (Need(A("torso_w4.bin")) || Need(A("torso_hfu.bin")) || (!Body.HasArm8 && Need(A("torso_r8.bin"))))
            {
                var tmp = A("handsarm"); Self("handsarm", null, "handsarm", G.ToString(), tmp);
                SafeFile.Copy(Path.Combine(tmp, $"handsarm_w4_{G}.bin"), A("torso_w4.bin"), true);
                SafeFile.Copy(Path.Combine(tmp, $"handsarm_hfu_{G}.bin"), A("torso_hfu.bin"), true);
                if (!Body.HasArm8) SafeFile.Copy(Path.Combine(tmp, $"handsarm_hf_{G}.bin"), A("torso_r8.bin"), true);
            }
            var bu = MeshBin.Load(A($"{TplFile("b")}_s2.bin"));
            foreach (var (from, to) in new[] { ("r8", "r8n"), ("w4", "w4n"), ("hfu", "hfun") })
                if (Need(A($"torso_{to}.bin"))) NeckArm.Run(arm15, MeshBin.Load(A($"torso_{from}.bin")), bu).Save(A($"torso_{to}.bin"));
        }

        static MeshBin collarSkin, lowrForCut;
        /// <summary>The skin a button-up torso may show: the front half of arm 15's neck and upper-chest zone (the V part
        /// is chosen from it after the cut). The button-up shirt is kept outside it in the cut.</summary>
        static MeshBin CollarSkin()
        {
            var arm = MeshBin.Load(A("arm15.bin")); var P = Nd.Pts(arm.P); var zone = NeckArm.Zone(arm);
            double zt = P.Max(p => p.Z); double ay = P.Where(p => p.Z > zt - 0.05).Average(p => p.Y);
            var tris = new List<int>();
            for (int t = 0; t < arm.TC; t++)
            {
                if (!zone[t]) continue;
                double cy = (P[arm.T[t * 3]].Y + P[arm.T[t * 3 + 1]].Y + P[arm.T[t * 3 + 2]].Y) / 3;
                if (cy < ay) tris.AddRange(new[] { arm.T[t * 3], arm.T[t * 3 + 1], arm.T[t * 3 + 2] });   // the ped faces -Y in these meshes
            }
            return arm.WithTris(tris.ToArray());
        }

        /// <summary>The skin each fitted button-up leaves open in its collar V (NeckArm.Open over the top and its cut shirt),
        /// cached per top next to the cut shirt. Each button-up torso is rebuilt from it at the export, with the top and its
        /// shirt counted as one piece of clothing. The shared r8n / w4n / hfun (template collar skin) stay as they are
        /// for the scoring: a union of all tops' V parts made one big skin patch that covered the shirt on other tops.</summary>
        static void VTorsos(List<string> keys)
        {
            if (!Styles.Contains("b")) return;
            var arm15 = MeshBin.Load(A("arm15.bin"));
            var dir = Path.Combine(W, "fit", "b", "vopen"); Directory.CreateDirectory(dir); int n = 0;
            foreach (var k in keys)
            {
                var f = VOpen(k);
                if (!Need(f, F("b", "shirt", k), TopBin(k))) continue;
                var open = NeckArm.Open(arm15, MeshBin.Load(F("b", "shirt", k)), MeshBin.Load(TopBin(k)));
                SafeFile.WriteAllLines(f, Enumerable.Range(0, open.Length).Where(t => open[t]).Select(t => t.ToString())); n++;
            }
            // shared torsos built from an earlier union of V parts go back to the template's collar skin
            var uf = A("vopen_union.txt");
            if (File.Exists(uf))
            {
                var bu = MeshBin.Load(A($"{TplFile("b")}_s2.bin"));
                foreach (var (from, to) in new[] { ("r8", "r8n"), ("w4", "w4n"), ("hfu", "hfun") })
                    NeckArm.Run(arm15, MeshBin.Load(A($"torso_{from}.bin")), bu).Save(A($"torso_{to}.bin"));
                File.Delete(uf);
            }
            Log($"button-up V parts: {n} of {keys.Count} tops measured");
        }

        /// <summary>A thin arm written to f (FitArm.Thin over the body poses and the jump frames).</summary>
        static void Thin(string f, MeshBin arm, string cloth, string what)
        {
            Prog.Start("thinarm");
            FitArm.Thin(arm, MeshBin.Load(cloth), ThinSet, out var info).Save(f); SafeFile.WriteAllText(f + ".v", ThinArm.Version);
            Log($"{what}: {info}"); Prog.Done("thinarm");
        }

        static bool NeedThin(string f, params string[] inputs) => Need(f, inputs) || !Noted(f, ThinArm.Version);

        static readonly object thinLock = new();
        static IReadOnlyList<Pose> thinSet;
        static IReadOnlyList<Pose> ThinSet
        {
            get
            {
                lock (thinLock)
                {
                    if (thinSet != null) return thinSet;
                    var list = BodyPoses();
                    if (ArmPoses != C.Poses) list.AddRange(Skel.Load(Paths.Yft(G)).FromGameCapture(ArmPoses).poses.Where(p => p.Name.StartsWith("jump_")));
                    return thinSet = list;
                }
            }
        }

        static string VOpen(string k) => Path.Combine(W, "fit", "b", "vopen", $"{N(k)}.txt");

        /// <summary>The button-up torso with thin arms: arms + collar skin + this shirt's V (VTorso of hfun), then the arms
        /// made thinner inside the top's and the shirt's sleeves.</summary>
        static string VThin(string k)
        {
            var v = VTorso(k, "hfun"); var merged = Path.Combine(W, "torso", "b", $"top_{N(k)}.bin"); var f = Path.Combine(W, "torso", "b", $"vthin_{N(k)}.bin");
            if (NeedThin(f, v, merged)) Thin(f, MeshBin.Load(v), merged, $"{k} b thin V torso");
            return f;
        }

        /// <summary>The button-up torso for one top: the picked shared torso's base (r8, w4 or hfu) plus the neck, the
        /// template's collar skin and the skin this top's own shirt leaves open in its V.</summary>
        static string VTorso(string k, string c)
        {
            var from = c[..^1]; var f = Path.Combine(W, "torso", "b", $"v_{c}_{N(k)}.bin");
            if (!Need(f, VOpen(k), A($"torso_{from}.bin"))) return f;
            var arm15 = MeshBin.Load(A("arm15.bin")); var extra = new bool[arm15.TC];
            foreach (var l in File.ReadLines(VOpen(k))) if (l.Length > 0) extra[int.Parse(l)] = true;
            // all of the front neck and upper chest too, not only the skin found open. The cut keeps the
            // shirt 3 mm off exactly this skin (CollarSkin), so under the shirt it stays hidden.
            // but never skin that would sit in front of the shirt
            {
                var P = Nd.Pts(arm15.P); var zone = NeckArm.Zone(arm15);
                double zt = P.Max(p => p.Z); double ay = P.Where(p => p.Z > zt - 0.05).Average(p => p.Y);
                var sh = MeshBin.Load(F("b", "shirt", k)); var SP = Nd.Pts(sh.P); int stc = sh.TC;
                bool Hits(V3 o, V3 d, double maxt)
                {
                    for (int u = 0; u < stc; u++)
                    {
                        V3 a = SP[sh.T[u * 3]], e1 = SP[sh.T[u * 3 + 1]] - a, e2 = SP[sh.T[u * 3 + 2]] - a, pp = d.Cross(e2); double det = e1.Dot(pp);
                        if (Math.Abs(det) <= 1e-12) continue; double inv = 1 / det; var t0 = o - a; double uu = t0.Dot(pp) * inv; if (uu < 0 || uu > 1) continue;
                        var q = t0.Cross(e1); double vv = q.Dot(d) * inv; if (vv < 0 || uu + vv > 1) continue;
                        double tt = e2.Dot(q) * inv; if (tt > 0.0005 && tt < maxt) return true;
                    }
                    return false;
                }
                var front = new V3(0, -1, 0);   // towards the viewer (the ped faces -Y)
                Nd.ParallelFor(arm15.TC, t =>
                {
                    if (extra[t] || !zone[t]) return;
                    var c = (P[arm15.T[t * 3]] + P[arm15.T[t * 3 + 1]] + P[arm15.T[t * 3 + 2]]) * (1 / 3.0); if (c.Y >= ay) return;
                    if (Hits(c, front, 0.15)) { extra[t] = true; return; }   // covered by the shirt: hidden, fills the body
                    if (Hits(c, -front, 0.03)) return;                        // shirt just behind it: the skin would show through
                    extra[t] = true;                                          // nothing in front: open, the chest shows
                });
            }
            var torso = NeckArm.Run(arm15, MeshBin.Load(A($"torso_{from}.bin")), MeshBin.Load(A($"{TplFile("b")}_s2.bin")), extra: extra);
            // last check on the finished torso: no chest or neck triangle in front of the shirt (the skin grown around the V
            // came through the shirt beside the placket on renders of hipster:2, base:3 and Heist:9)
            {
                var P = Nd.Pts(torso.P); double zt = P.Max(p => p.Z); double ay = P.Where(p => p.Z > zt - 0.05).Average(p => p.Y);
                var sh = MeshBin.Load(F("b", "shirt", k)); var SP = Nd.Pts(sh.P); int stc = sh.TC;
                bool Hits(V3 o, V3 d, double maxt)
                {
                    for (int u = 0; u < stc; u++)
                    {
                        V3 a = SP[sh.T[u * 3]], e1 = SP[sh.T[u * 3 + 1]] - a, e2 = SP[sh.T[u * 3 + 2]] - a, pp = d.Cross(e2); double det = e1.Dot(pp);
                        if (Math.Abs(det) <= 1e-12) continue; double inv = 1 / det; var t0 = o - a; double uu = t0.Dot(pp) * inv; if (uu < 0 || uu > 1) continue;
                        var q = t0.Cross(e1); double vv = q.Dot(d) * inv; if (vv < 0 || uu + vv > 1) continue;
                        double tt = e2.Dot(q) * inv; if (tt > 0.0005 && tt < maxt) return true;
                    }
                    return false;
                }
                var front = new V3(0, -1, 0); var drop = new bool[torso.TC]; var pokes = new bool[torso.TC]; var pokesSide = new bool[torso.TC];
                Nd.ParallelFor(torso.TC, t =>
                {
                    V3 a = P[torso.T[t * 3]], b = P[torso.T[t * 3 + 1]], c = P[torso.T[t * 3 + 2]];
                    var ce = (a + b + c) * (1 / 3.0);
                    if (ce.Z < zt - 0.36 || Math.Abs(ce.X) > 0.16 || ce.Y >= ay) return;
                    int poke = 0, side = 0;
                    foreach (var o in new[] { ce, (ce + a) * 0.5, (ce + b) * 0.5, (ce + c) * 0.5, a + (ce - a) * 0.15, b + (ce - b) * 0.15, c + (ce - c) * 0.15 })
                        if (!Hits(o, front, 0.15) && Hits(o, -front, 0.05)) { poke++; if (Math.Abs(o.X) > 0.035) side++; }
                    pokesSide[t] = side > 0;
                    pokes[t] = poke >= 1;   // used for the rings grown around the V: no grown skin in front of the shirt
                });
                // and nothing below the V: the V's
                // bottom is the lowest chest skin seen in the middle (within 6 cm of it); chest and neck skin lower than that
                // goes. The base torso's own parts (hands, forearms) are elsewhere and stay.
                var seen = new bool[torso.TC];
                Nd.ParallelFor(torso.TC, t =>
                {
                    var ce = (P[torso.T[t * 3]] + P[torso.T[t * 3 + 1]] + P[torso.T[t * 3 + 2]]) * (1 / 3.0);
                    if (drop[t] || ce.Z < zt - 0.36 || Math.Abs(ce.X) > 0.06 || ce.Y >= ay) return;
                    // seen straight on or from 20 / 35 degrees above (a viewer looks down at the chest; the V is seen from above)
                    foreach (var pitch in new[] { 0.0, 0.35, 0.6 })
                        if (!Hits(ce, new V3(0, -Math.Cos(pitch), Math.Sin(pitch)), 0.15)) { seen[t] = true; break; }
                });
                // the V's bottom: the lowest chest skin in the middle that a viewer sees past the button-up TEMPLATE (front or
                // from 20 / 35 degrees above). The collar keeps the template's shape, so its V is the right V; the fitted
                // shirt's own crumples and the specks of skin beside it set it wrong on most tops.
                double Cz(int t) => (P[torso.T[t * 3]].Z + P[torso.T[t * 3 + 1]].Z + P[torso.T[t * 3 + 2]].Z) / 3;
                var tpl = MeshBin.Load(A($"{TplFile("b")}_s2.bin")); var TPp = Nd.Pts(tpl.P);
                bool TplHit(V3 o, V3 d)
                {
                    for (int u = 0; u < tpl.TC; u++)
                    {
                        V3 a = TPp[tpl.T[u * 3]], e1 = TPp[tpl.T[u * 3 + 1]] - a, e2 = TPp[tpl.T[u * 3 + 2]] - a, pp = d.Cross(e2); double det = e1.Dot(pp);
                        if (Math.Abs(det) <= 1e-12) continue; double inv = 1 / det; var t0 = o - a; double uu = t0.Dot(pp) * inv; if (uu < 0 || uu > 1) continue;
                        var q = t0.Cross(e1); double vv = q.Dot(d) * inv; if (vv < 0 || uu + vv > 1) continue;
                        double tt = e2.Dot(q) * inv; if (tt > 0.0005 && tt < 0.15) return true;
                    }
                    return false;
                }
                // several points per triangle (the torso's triangles are large; their centres sat under the collar's edge)
                var tplSeen = new bool[torso.TC]; var tplLow = new double[torso.TC];
                Nd.ParallelFor(torso.TC, t =>
                {
                    V3 a = P[torso.T[t * 3]], b = P[torso.T[t * 3 + 1]], c = P[torso.T[t * 3 + 2]]; var ce = (a + b + c) * (1 / 3.0);
                    tplLow[t] = double.PositiveInfinity;
                    if (ce.Z > zt - 0.04 || ce.Z < zt - 0.36 || Math.Abs(ce.X) > 0.08 || ce.Y >= ay) return;
                    foreach (var o in new[] { ce, (ce + a) * 0.5, (ce + b) * 0.5, (ce + c) * 0.5, a + (ce - a) * 0.1, b + (ce - b) * 0.1, c + (ce - c) * 0.1 })
                    {
                        if (o.Z > zt - 0.07 || Math.Abs(o.X) > 0.06) continue;
                        foreach (var pitch in new[] { 0.0, 0.35, 0.6 })
                            if (!TplHit(o, new V3(0, -Math.Cos(pitch), Math.Sin(pitch)))) { tplSeen[t] = true; tplLow[t] = Math.Min(tplLow[t], o.Z); break; }
                    }
                });
                double vBottom = double.PositiveInfinity;
                for (int t = 0; t < torso.TC; t++) if (tplSeen[t]) vBottom = Math.Min(vBottom, tplLow[t]);
                // keep of the chest only the V itself: the triangles seen past the template, grown by 2 rings (so its edges sit
                // under the shirt), and the neck band; the rest of the chest went through the jacket at the sides
                (long, long, long) Key(int v) => ((long)Math.Round(P[v].X / 0.0005), (long)Math.Round(P[v].Y / 0.0005), (long)Math.Round(P[v].Z / 0.0005));
                var keepV = (bool[])tplSeen.Clone();
                // the V's own skin stays even where the fitted shirt's crumples are behind it: in the V the chest belongs in front;
                // but not a V triangle that comes through the shirt off to the side of the V
                for (int t = 0; t < torso.TC; t++) if (pokesSide[t]) keepV[t] = false;
                for (int ring = 0; ring < Nd.EnvI("ARMFIT_VTORSO_RINGS", 0); ring++)   // 0: grown rings came through the shirt (renders)
                {
                    var keys = new HashSet<(long, long, long)>();
                    for (int t = 0; t < torso.TC; t++) if (keepV[t]) for (int k3 = 0; k3 < 3; k3++) keys.Add(Key(torso.T[t * 3 + k3]));
                    for (int t = 0; t < torso.TC; t++) if (!keepV[t] && !pokes[t]) for (int k3 = 0; k3 < 3; k3++) if (keys.Contains(Key(torso.T[t * 3 + k3]))) { keepV[t] = true; break; }
                }
                // the V's skin and the triangles round its tip: where the shirt cuts through one it stays and goes back behind
                // the cloth (a missing one shows the inside of the jacket through the V); its corners at the neck seam stay
                var vSkin = (bool[])tplSeen.Clone();
                {
                    var rim = new HashSet<(long, long, long)>();
                    for (int t = 0; t < torso.TC; t++) if (tplSeen[t]) for (int k3 = 0; k3 < 3; k3++) rim.Add(Key(torso.T[t * 3 + k3]));
                    for (int t = 0; t < torso.TC; t++)
                        if (!vSkin[t] && Math.Abs((P[torso.T[t * 3]].X + P[torso.T[t * 3 + 1]].X + P[torso.T[t * 3 + 2]].X) / 3) < 0.04 && Cz(t) < zt - 0.07 && Enumerable.Range(0, 3).Any(k3 => rim.Contains(Key(torso.T[t * 3 + k3])))) vSkin[t] = true;
                }
                {
                    var VP = (double[])torso.P.Clone(); int pushed = 0; double most = 0;
                    for (int round = 0; round < 4; round++)
                    {
                        var need = new Dictionary<(long, long, long), double>();
                        for (int t = 0; t < torso.TC; t++)
                        {
                            if (!vSkin[t] || !pokes[t]) continue;
                            V3 At(int corner) { int v = torso.T[t * 3 + corner]; return new V3(VP[v * 3], VP[v * 3 + 1], VP[v * 3 + 2]); }
                            V3 p0 = At(0), p1 = At(1), p2 = At(2), mid = (p0 + p1 + p2) * (1 / 3.0); double far = 0;
                            foreach (var o in new[] { mid, (mid + p0) * 0.5, (mid + p1) * 0.5, (mid + p2) * 0.5, p0 + (mid - p0) * 0.15, p1 + (mid - p1) * 0.15, p2 + (mid - p2) * 0.15 })
                                if (!Hits(o, front, 0.15)) { double d = 0.0005; while (d <= 0.012 && !Hits(o, -front, d)) d += 0.0005; if (d <= 0.012) far = Math.Max(far, d + 0.0015); }
                            if (far > 0) for (int k3 = 0; k3 < 3; k3++) { var key = Key(torso.T[t * 3 + k3]); need[key] = Math.Max(need.GetValueOrDefault(key), far); }
                        }
                        if (need.Count == 0) break;
                        for (int v = 0; v < torso.VC; v++)
                            if (P[v].Z < zt - 0.06 && need.TryGetValue(Key(v), out var d)) { VP[v * 3 + 1] = Math.Min(VP[v * 3 + 1] + d, torso.P[v * 3 + 1] + 0.012); most = Math.Max(most, VP[v * 3 + 1] - torso.P[v * 3 + 1]); pushed++; }
                    }
                    if (pushed > 0) Log($"{k} button-up torso: V skin moved behind the shirt, up to {1000 * most:F1} mm");
                    torso = new MeshBin { VC = torso.VC, P = VP, I = torso.I, W = torso.W, T = torso.T };
                }
                // the chest down to the V's bottom stays (it fills whatever the fitted shirt leaves open in its V), except skin
                // that comes through the shirt; below the V's bottom the chest goes
                for (int t = 0; t < torso.TC; t++)
                {
                    var ce = (P[torso.T[t * 3]] + P[torso.T[t * 3 + 1]] + P[torso.T[t * 3 + 2]]) * (1 / 3.0);
                    if (ce.Z >= zt - 0.07 || ce.Z <= zt - 0.36 || Math.Abs(ce.X) >= 0.16 || ce.Y >= ay) continue;
                    if (vSkin[t]) continue;
                    if (double.IsFinite(vBottom) && ce.Z < vBottom - 0.01) drop[t] = true;
                    else if (pokes[t]) drop[t] = true;
                }
                var tris = new List<int>(); for (int t = 0; t < torso.TC; t++) if (!drop[t]) tris.AddRange(new[] { torso.T[t * 3], torso.T[t * 3 + 1], torso.T[t * 3 + 2] });
                Log($"{k} button-up torso: {torso.TC} triangles, {seen.Count(x => x)} chest seen, {tplSeen.Count(x => x)} V skin past the template, V bottom {(double.IsFinite(vBottom) ? (zt - vBottom).ToString("F3") + " m below the neck top" : "none")}, {drop.Count(x => x)} dropped");
                torso = torso.WithTris(tris.ToArray());
            }
            torso.Save(f);
            return f;
        }

        static string TopBin(string key) => Path.Combine(W, "tops", $"top_{N(key)}.bin");

        /// <summary>The top without its see-through cloth. A top that is solid has no such file.</summary>
        static string SolidBin(string key) => Path.Combine(W, "tops", $"solid_{N(key)}.bin");
        static MeshBin Solid(string key) => File.Exists(SolidBin(key)) ? MeshBin.Load(SolidBin(key)) : null;

        /// <summary>The solid part beside a top_ file, or the file itself when the top has no see-through cloth.</summary>
        static string SolidBeside(string top) => Path.Combine(Path.GetDirectoryName(top), "solid_" + Path.GetFileName(top)["top_".Length..]) is var f && File.Exists(f) ? f : top;

        static void SaveSolid(string k, string ydd)
        {
            var f = SolidBin(k); var textures = SeeThrough.Textures(ydd); var note = $"{SeeThrough.Version}{(Repaired(k) ? " repaired" : "")}|{string.Join(",", textures.Prepend(ydd).Select(SourceNote))}";
            if (Noted(f, note)) return;
            if (SeeThrough.Solid(MeshBin.Load(TopBin(k)), ydd, textures) is { } solid) { solid.Save(f); Log($"{k}: {(1 - solid.TC / (double)MeshBin.Load(TopBin(k)).TC) * 100:F0}% see-through"); } else File.Delete(f);
            SafeFile.WriteAllText(f + ".v", note);
        }

        /// <summary>Puts the top's solid part beside `top`, the copy the scores read, with the shirt when one is worn.</summary>
        static void CarrySolid(string k, string top, string shirt = null)
        {
            var f = Path.Combine(Path.GetDirectoryName(top), $"solid_{N(k)}.bin");
            if (Solid(k) is { } solid) { if (Need(f, SolidBin(k), top)) (shirt == null ? solid : MeshBin.Merge(solid, MeshBin.Load(shirt))).Save(f); }
            else if (File.Exists(f)) { File.Delete(f); File.SetLastWriteTimeUtc(top, DateTime.UtcNow); }
        }

        /// <summary>The top's mesh per key. Tops with no usable drawable are flagged and left out (empty placeholder
        /// models, missing or unreadable files, meshes with no triangles).</summary>
        static List<string> Tops(List<string> keys)
        {
            var tops = Catalog.Tops(G).GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.First());
            var ok = new List<string>(); MeshBin body = null;
            foreach (var k in keys)
            {
                bool repair = Repaired(k); var repaired = TopBin(k) + ".repaired";
                bool needed = Need(TopBin(k)) || repair != File.Exists(repaired); tops.TryGetValue(k, out var t);
                if (!needed && t?.File != null && Noted(TopBin(k), SourceNote(t.File))) { SaveSolid(k, t.File); Prog.Skip("top"); ok.Add(k); continue; }
                Prog.Start("top");
                try
                {
                    if (t == null) { Flag(k, "tops", "not in the clothing list"); continue; }
                    if (t.File == null) { Empty.Add(k); Flag(k, "tops", "no drawable: an empty placeholder model or a missing file (the game shows nothing new for it)"); continue; }
                    var m = SkinMesh.Load(t.File);
                    if (m == null || m.TriCount == 0) { Empty.Add(k); Flag(k, "tops", "the model has no triangles"); continue; }
                    if (repair) Rerig.Fix(m, body ??= MeshBin.Merge(MeshBin.Load(A("arm15.bin")), MeshBin.Load(A("lowr.bin"))));
                    if (Save(TopBin(k), SourceNote(t.File), needed, f => SaveSkin(m, f)) && !needed) Log($"{k}: its model changed, fitted again");
                    SaveSolid(k, t.File); ok.Add(k);
                    if (repair) SafeFile.WriteAllText(repaired, ""); else File.Delete(repaired);
                }
                catch (Exception e) { Flag(k, "tops", "unreadable model: " + e.Message); }
                finally { Prog.Done("top"); }
            }
            Prog.Unplan(keys.Count - ok.Count, Kinds);
            return ok;
        }

        static string F(string st, string stage, string key) => Path.Combine(W, "fit", st, stage, $"{N(key)}.bin");
        static string SeenDir(string st, string name) => Path.Combine(W, "fit", st, name);
        static string Seen(string st, string name, string key) => Path.Combine(SeenDir(st, name), $"teefit_{N(key)}.seen");

        /// <summary>Teefit seen maps for many shirts in one GPU process.</summary>
        static void SeenMaps(string st, string name, string poses, bool strict, List<string> keys, Func<string, string> shirt, string views = null)
        {
            var todo = keys.Where(k => Need(Seen(st, name, k), shirt(k))).ToList(); Prog.Skip("seen", keys.Count - todo.Count); if (todo.Count == 0) return;
            var job = Path.Combine(SeenDir(st, name), "jobs.json"); Directory.CreateDirectory(SeenDir(st, name));
            Jobs(job, todo.Select(k => (k, shirt(k))));
            var env = new Dictionary<string, string> { ["TEEFIT_SEENONLY"] = "1", ["TEEFIT_TOPDIR"] = Path.Combine(W, "tops") }; if (strict) env["TEEFIT_NOTRIM"] = "1"; if (views != null) env["ARMFIT_VIEWS"] = views;
            SelfP($"seen_{st}_{name}", env, "seen", "teefit", G.ToString(), poses, job, SeenDir(st, name));
        }

        /// <summary>Per-top work units of every later stage (for taking a dropped top out of the plan).</summary>
        static (string kind, int per)[] Kinds
        {
            get
            {
                int s = Styles.Length;
                return new[] { ("layer", s), ("seen", 4 * s + 1), ("layer2", s), ("cut", s), ("merge", s), ("rockcut", s), ("score", Cands.Values.Sum(c => c.Length)), ("export", s), (Body.Women ? "body" : "thinarm", s) };
            }
        }

        /// <summary>Units per top of the arm check; women's tops with a shirt do not need it.</summary>
        static (string kind, int per)[] ArmKinds => Body.Women ? new[] { ("thinarm", 2), ("arm", 5), ("armrough", 21) } : new[] { ("thinarm", 5), ("arm", 8) };

        /// <summary>Runs `work` for each key; a key whose work throws is flagged and dropped.</summary>
        static List<string> Each(List<string> keys, string stage, Action<string> work)
        {
            var ok = new List<string>();
            foreach (var k in keys)
            {
                try { work(k); ok.Add(k); }
                catch (Exception e) { Flag(k, stage, e.Message); }
            }
            Prog.Unplan(keys.Count - ok.Count, Kinds);
            return ok;
        }

        /// <summary>Keys whose seen map was written (teefit skips tops it cannot load); the others are flagged and dropped.</summary>
        static List<string> HaveMaps(List<string> keys, string st, string name)
        {
            var ok = keys.Where(k => File.Exists(Seen(st, name, k))).ToList();
            foreach (var k in keys.Except(ok)) Flag(k, "fit", $"no seen map ({st} {name}): the renderer could not load the top");
            Prog.Unplan(keys.Count - ok.Count, Kinds);
            return ok;
        }

        /// <summary>How open a top is: pixels of the first-fit T-shirt's front chest seen cleanly in the calm poses from
        /// the 16 views a person standing around sees (level and raised 40°; loose rule: shirt in front of cloth that covers
        /// it counts as poking, not as seen). Front chest = within 12 cm of the middle, facing forward, from 3 cm above the
        /// top's own hem in that direction (a shirt hanging out below a T-shirt is not an opening) to 3 cm under the collar.
        /// Calibrated on 284 tops: tops that need a shirt 13930 px and up, closed tops (polos, T-shirts, hoodies, sweaters)
        /// 7375 px and less.</summary>
        static long OpenChest(string k, MeshBin tpl, int[] cid)
        {
            double colz = cid.Min(v => (double)(float)tpl.P[v * 3 + 2]);
            const int NB = 24;
            static int Az(double x, double y) { int b = (int)((Math.Atan2(y - 0.01, x) + Math.PI) / (2 * Math.PI) * NB); return ((b % NB) + NB) % NB; }
            var top = MeshBin.Load(TopBin(k)); var hem = Enumerable.Repeat(9.0, NB).ToArray(); var low = new double[NB]; Array.Fill(low, 9.0);
            for (int v = 0; v < top.VC; v++)
            {
                double x = top.P[v * 3], y = top.P[v * 3 + 1], z = top.P[v * 3 + 2];
                if (Math.Abs(x) < 0.20 && z > -0.3 && z < 0.6) { int b = Az(x, y); low[b] = Math.Min(low[b], z); }
            }
            for (int b = 0; b < NB; b++) hem[b] = Math.Min(low[b], Math.Min(low[(b + NB - 1) % NB], low[(b + 1) % NB]));
            var sh = MeshBin.Load(F("t", "w1", k)); var seen = ShirtCut.LoadSeen(Seen("t", "open", k));
            var P = Nd.Pts(sh.P); V3 mean = default; foreach (var q in P) mean += q; mean = mean * (1.0 / P.Length);
            var fn = new V3[sh.TC]; var cen = new V3[sh.TC]; double sgn = 0;
            for (int t = 0; t < sh.TC; t++)
            {
                fn[t] = Nd.FaceNormalRaw(P, sh.T, t).Norm(); cen[t] = (P[sh.T[t * 3]] + P[sh.T[t * 3 + 1]] + P[sh.T[t * 3 + 2]]) * (1 / 3.0);
                sgn += fn[t].Dot(cen[t] - mean);
            }
            long sum = 0;
            for (int t = 0; t < sh.TC; t++)
            {
                var c = cen[t]; double ny = sgn < 0 ? -fn[t].Y : fn[t].Y;
                if (c.Z > hem[Az(c.X, c.Y)] + 0.03 && c.Z < colz - 0.03 && Math.Abs(c.X) < 0.12 && ny < -0.3) sum += seen[2 * t];
            }
            return sum;
        }

        static List<string> Fit(List<string> keys)
        {
            var arm15 = MeshBin.Load(A("arm15.bin")); var head = MeshBin.Load(A("head.bin")); var lowr = MeshBin.Load(A("lowr.bin"));
            var tpl = Styles.ToDictionary(st => st, st => MeshBin.Load(A($"{TplFile(st)}_s2.bin")));
            var cids = Styles.ToDictionary(st => st, st => File.ReadAllLines(A($"{TplFile(st)}_s2.collar")).Where(l => l.Length > 0).Select(int.Parse).ToArray());
            ShirtLayer.Inputs In(string st, string k) => new() { Top = MeshBin.Load(TopBin(k)), Body = arm15, Template = tpl[st], CollarIds = cids[st], KeepCollar = Body.Women && st == "b", Lowr = lowr, Head = head, TentMax = st == "b" && Environment.GetEnvironmentVariable("OFF_TENT_MAX_BU") is string tb ? double.Parse(tb, System.Globalization.CultureInfo.InvariantCulture) : null,
                BellyTent = st == "b" ? Nd.Env("OFF_BELLY_TENT_BU", 0.012) : null };
            if (Body.Women)
            {
                var worn = new List<string>(); int all = keys.Count;
                foreach (var k in keys)
                {
                    if (C.NoShirt?.Contains(k) == true) { Flag(k, "fit", "no shirt: listed in noShirt"); continue; }
                    if (C.ForceShirt?.Contains(k) != true && !ChestCover.Layered(arm15, MeshBin.Load(TopBin(k)), out var why)) { Flag(k, "fit", $"no shirt: {why}"); continue; }
                    worn.Add(k);
                }
                keys = worn; Prog.Unplan(all - keys.Count, Kinds);
                if (keys.Count == 0) return keys;
            }
            // first pass, both styles
            foreach (var st in Styles)
                keys = Each(keys, "fit", k =>
                {
                    var f = F(st, "w1", k); bool needed = Need(f, TopBin(k), A($"{TplFile(st)}_s2.bin"));
                    if (!needed && Noted(f, ShirtNote(k))) { Prog.Skip("layer"); return; }
                    Prog.Start("layer");
                    var o = ShirtLayer.Run(In(st, k), out var info); Log($"{k} {st} layer 1: {info}");
                    Save(f, ShirtNote(k), needed || Repaired(k), to => WeightXfer.Run(MeshBin.Load(TopBin(k)), o).Save(to)); Prog.Done("layer");
                });
            foreach (var st in Styles)
            {
                SeenMaps(st, "seen1_calm", C.PosesCalm, true, keys, k => F(st, "w1", k)); keys = HaveMaps(keys, st, "seen1_calm");
                SeenMaps(st, "seen1_all", C.Poses, false, keys, k => F(st, "w1", k)); keys = HaveMaps(keys, st, "seen1_all");
            }
            SeenMaps("t", "open", C.PosesCalm, false, keys, k => F("t", "w1", k), views: "level"); keys = HaveMaps(keys, "t", "open");
            // closed tops get no shirt: too little of the shirt's chest shows (hoodies, pullovers, high collars)
            var no = new HashSet<string>(C.NoShirt ?? new()); var yes = new HashSet<string>(C.ForceShirt ?? new());
            var open = new List<string>();
            foreach (var k in keys)
            {
                if (no.Contains(k)) { Flag(k, "fit", "no shirt: listed in noShirt"); continue; }
                // a tight top (slim or skinny T-shirt: the cloth sits inside the skin) gets no undershirt: it can only come
                // through the cloth and hang out below the hem
                if (Body.Women) { open.Add(k); continue; }
                double gap = ChestCover.Gap(arm15, MeshBin.Load(TopBin(k)));
                if (gap < C.TightGap && !yes.Contains(k)) { Flag(k, "fit", $"no shirt: tight top (its cloth sits {-gap * 1000:F0} mm inside the skin)"); continue; }
                long px = OpenChest(k, tpl["t"], cids["t"]); ChestSeen[k] = px;
                double vd = C.OptionalDepth > 0 || C.OpenDepth > 0 ? ChestCover.OpeningDepth(arm15, MeshBin.Load(TopBin(k))) : 0;
                bool deep = px < C.OpenChest && C.OptionalChest > 0 && px >= C.OptionalChest && C.OpenDepth > 0 && vd >= C.OpenDepth && !yes.Contains(k);
                if (deep)
                {
                    TeeOnly.Add(k);
                    Flag(k, "fit", $"T-shirt only: small V (front chest seen in {px} px), but the opening runs {vd * 100:F1} cm down the front (open from {C.OpenDepth * 100:F0} cm): worth a look", skipped: false);
                }
                else if (px < C.OpenChest && !yes.Contains(k))
                {
                    if (C.OptionalChest > 0 && px >= C.OptionalChest)
                    {
                        Optional.Add(k); open.Add(k);
                        Flag(k, "fit", $"optional T-shirt only: small V (front chest seen in {px} px, optional from {C.OptionalChest}, open from {C.OpenChest})", skipped: false);
                        continue;
                    }
                    // a small V the pixel count misses: the opening runs down the middle (half-zips, zip jackets)
                    if (C.OptionalDepth > 0 && vd >= C.OptionalDepth)
                    {
                        Optional.Add(k); open.Add(k);
                        Flag(k, "fit", $"optional T-shirt only: opening {vd * 100:F1} cm down the front (front chest seen in {px} px)", skipped: false);
                        continue;
                    }
                    Flag(k, "fit", $"no shirt: closed top (front chest seen in {px} px, open from {C.OpenChest})"); continue;
                }
                if (px < 1.5 * C.OpenChest && !deep) Flag(k, "fit", $"shirt made, but only just open (front chest seen in {px} px, open from {C.OpenChest}): worth a look", skipped: false);
                open.Add(k);
            }
            Prog.Unplan(keys.Count - open.Count, Kinds.Where(x => x.kind != "layer").Select(x => x.kind == "seen" ? (x.kind, 2 * Styles.Length) : x).ToArray());   // the 4 second-pass maps
            keys = open;
            // second pass with the pose pass, weights, trim; seen maps; cut
            foreach (var st in Styles)
                keys = Each(keys, "fit", k =>
                {
                    var f = F(st, "trim", k); bool needed = Need(f, Seen(st, "seen1_calm", k), Seen(st, "seen1_all", k));
                    if (!needed && Noted(f, ShirtNote(k))) { Prog.Skip("layer2"); return; }
                    Prog.Start("layer2");
                    var inp = In(st, k); inp.SeenCalm = ShirtCut.LoadSeen(Seen(st, "seen1_calm", k)); inp.SeenAll = ShirtCut.LoadSeen(Seen(st, "seen1_all", k));
                    var o = ShirtLayer.Run(inp, out var info); Log($"{k} {st} layer 2: {info}");
                    var top = MeshBin.Load(TopBin(k));
                    Save(f, ShirtNote(k), needed, to =>
                    {
                        var made = ShirtTrim.Run(top, WeightXfer.Run(top, o), tpl[st], head, neckClearance: !OpenNeck(st), tuck: Tucked(k), waist: Body.Women ? lowr.P.Where((_, i) => i % 3 == 2).Max() : null);
                        if (!Body.Women && (st == "b" || IsVest(top))) made = CollarKeep.Run(tpl[st], st == "b" ? cids[st] : null, top, arm15, made, IsVest(top));
                        made.Save(to);
                    }); Prog.Done("layer2");
                });
            foreach (var st in Styles)
            {
                SeenMaps(st, "seen2_strict", C.Poses, true, keys, k => F(st, "trim", k)); keys = HaveMaps(keys, st, "seen2_strict");
                SeenMaps(st, "seen2_loose", C.Poses, false, keys, k => F(st, "trim", k)); keys = HaveMaps(keys, st, "seen2_loose");
            }
            foreach (var st in Styles)
                keys = Each(keys, "fit", k =>
                {
                    var f = F(st, "shirt", k); bool needed = Need(f, F(st, "trim", k), Seen(st, "seen2_strict", k), Seen(st, "seen2_loose", k));
                    if (!needed && Noted(f, ShirtNote(k))) { Prog.Skip("cut"); return; }
                    Prog.Start("cut");
                    var top = MeshBin.Load(TopBin(k)); bool vest = IsVest(top);
                    var o = ShirtCut.Run(tpl[st], cids[st], MeshBin.Load(F(st, "trim", k)), ShirtCut.LoadSeen(Seen(st, "seen2_strict", k)), ShirtCut.LoadSeen(Seen(st, "seen2_loose", k)), top, cutSleeve: !vest, out var info, arms: vest ? MeshBin.Load(A("arm15.bin")) : null,
                        collarSkin: OpenNeck(st) && !(Body.Women && st == "b") ? (collarSkin ??= CollarSkin()) : null, keepHem: !Tucked(k), lowr: lowrForCut ??= MeshBin.Load(A("lowr.bin")), skin: Body.Women ? MeshBin.Load(A("arm15.bin")) : null, overTrousers: Body.Women && st == "t", openNeck: !Body.Women && st == "b" ? MeshBin.Load(A("arm15.bin")) : null, head: !Body.Women && st == "b" ? MeshBin.Load(A("head.bin")) : null);
                    if (o.TC == 0) throw new Exception("nothing of the shirt is left after the cut");
                    Save(f, ShirtNote(k), needed, to => o.Save(to)); Prog.Done("cut"); Log($"{k} {st} cut{(vest ? " (vest: sleeves kept)" : "")}: {info}");
                });
            // shirt in front of its top's cloth shows through the top in game (`shirtcheck` fails on it)
            foreach (var k in keys)
                foreach (var st in Styles)
                {
                    if (st != "t" && OneShirt(k)) continue;
                    var (n, worst, at) = ShirtCheck.Outside(MeshBin.Load(TopBin(k)), MeshBin.Load(F(st, "shirt", k)), arm15);
                    if (n > 0) Flag(k, "fit", $"its {Kind(st)} comes through the top: {n} vertices in front of the cloth, up to {worst * 1000:F1} mm, at {at}: worth a look", skipped: false);
                }
            return keys;
        }

        /// <summary>A vest: under 500 cm2 of the top's cloth weighted to the arm bones.</summary>
        public static bool IsVest(MeshBin top) => ClothOn(top, new[] { 40, 41, 65, 66, 69, 70, 94, 95 }) * 1e4 < 500;

        /// <summary>Slim sleeves: long sleeves (over 300 cm2 of cloth on the forearm bones) whose cloth lies close to the
        /// forearm skin (a quarter of it within 8 mm of Rockstar's arm). There the forearm of Rockstar 8 comes through the
        /// sleeve in game (business2:1, and 10 of the first 65 shirt tops), so the T-shirt torso is hands + wrist.</summary>
        public static bool IsSlimSleeve(MeshBin top, MeshBin arm)
        {
            int[] fore = { 41, 65, 70, 94 };
            if (ClothOn(top, fore) * 1e4 <= 300) return false;
            var F = new bool[256]; foreach (var b in fore) F[b] = true;
            bool OnFore(MeshBin m, int v) { double w = 0; for (int k = 0; k < 4; k++) if (F[m.I[v * 4 + k]]) w += m.W[v * 4 + k] / 255.0; return w > 0.5; }
            var AP = Nd.Pts(arm.P); var skin = Enumerable.Range(0, arm.VC).Where(v => OnFore(arm, v)).Select(v => AP[v]).ToArray();
            if (skin.Length == 0) return false;
            var tree = new KdTree(skin); var TP = Nd.Pts(top.P);
            var d = Enumerable.Range(0, top.VC).Where(v => OnFore(top, v)).Select(v => tree.Nearest(TP[v]).d).OrderBy(x => x).ToList();
            return d.Count > 20 && d[d.Count / 4] < 0.008;
        }

        /// <summary>Area (m2) of the top's cloth, each triangle weighted by how much it follows the given bones.</summary>
        static double ClothOn(MeshBin top, int[] bones)
        {
            var ARM = new bool[256]; foreach (var b in bones) ARM[b] = true;
            var P = Nd.Pts(top.P); double area = 0;
            var w = new double[top.VC]; for (int v = 0; v < top.VC; v++) for (int k = 0; k < 4; k++) if (ARM[top.I[v * 4 + k]]) w[v] += top.W[v * 4 + k] / 255.0;
            for (int t = 0; t < top.TC; t++)
            {
                int a = top.T[t * 3], b = top.T[t * 3 + 1], c = top.T[t * 3 + 2];
                area += Nd.FaceNormalRaw(P, top.T, t).Len / 2 * (w[a] + w[b] + w[c]) / 3;
            }
            return area;
        }

        // ------------------------------------------------------------------ torso
        // button-ups: only torsos with neck and collar skin
        // (generated torsos drop collar skin that pokes in some poses: the V then showed the inside of the shirt; the torso
        // for button-ups is Rockstar 8 plus the neck and collar-V skin, r8n)
        // thin / thinn: the arms-only torso (hfu / hfun) made thinner inside slim sleeves (ThinArm;
        // Rockstar 8 left the upper arm missing under the short sleeve, the full arm came through it)
        static Dictionary<string, string[]> Cands => Body.Women ? Styles.ToDictionary(st => st, st => st == "t" ? new[] { "in", "gen" } : new[] { "in" }) : new() { ["t"] = new[] { "r8", "w4", "hfu", "gen", "thin" }, ["b"] = new[] { "r8n", "w4n", "hfun", "thinn" } };
        static string ThinFile(string st, string k) => Path.Combine(W, "torso", st, $"{(st == "t" ? "thin" : "thinn")}_{N(k)}.bin");
        static Dictionary<string, string> Default => Body.Women ? Styles.ToDictionary(st => st, _ => "in") : new() { ["t"] = "r8", ["b"] = "r8n" };
        static string InFile(string st, string k) => Path.Combine(W, "torso", st, $"in_{N(k)}.bin");
        static HashSet<string> LongSleeves = new();

        /// <summary>Per key and style the torso: generated (gen) or one of the fixed ones. Returns key -> style -> candidate.</summary>
        static Dictionary<string, Dictionary<string, string>> Torso(List<string> keys)
        {
            var picks = keys.ToDictionary(k => k, k => new Dictionary<string, string>());
            var moves = Body.Women ? Skel.Load(Paths.Yft(G)).FromGameCapture(C.Poses).poses : null;
            foreach (var st in Styles)
            {
                var dir = Path.Combine(W, "torso", st); Directory.CreateDirectory(dir);
                foreach (var k in keys)
                {
                    var f = Path.Combine(dir, $"top_{N(k)}.bin");
                    if (Need(f, TopBin(k), F(st, "shirt", k))) { Prog.Start("merge"); MeshBin.Merge(MeshBin.Load(TopBin(k)), MeshBin.Load(F(st, "shirt", k))).Save(f); Prog.Done("merge"); }
                    else Prog.Skip("merge");
                    CarrySolid(k, f, F(st, "shirt", k));
                    var tf = ThinFile(st, k); var tb = A(st == "t" ? "torso_hfu.bin" : "torso_hfun.bin");
                    if (Body.Women && !Need(InFile(st, k), f) && Noted(InFile(st, k), FitArm.Version)) Prog.Skip("body");
                    else if (Body.Women)
                    {
                        Prog.Start("body");
                        string body = Path.ChangeExtension(InFile(st, k), ".ydd"), fresh = Path.ChangeExtension(InFile(st, k), ".new.ydd");
                        var (moved, most) = FitArm.Make(Catalog.Resolve(G, "", "uppr", 15), null, fresh, 0.004, moves, keepEdges: true, cloth: MeshBin.Load(f));
                        bool changed = Save(InFile(st, k), FitArm.Version, Need(InFile(st, k), f), to => SaveSkin(SkinMesh.Load(fresh), to));
                        if (changed || !File.Exists(body)) File.Move(fresh, body, true); else File.Delete(fresh);
                        Log($"{k} {st} body under the top and the shirt: {moved} vertices pushed in (at most {most * 1000:F1} mm)"); Prog.Done("body");
                    }
                    if (!Body.Women && NeedThin(tf, f, tb)) Thin(tf, MeshBin.Load(tb), f, $"{k} {st} thin arm");
                    else if (!Body.Women) Prog.Skip("thinarm");
                }
                var kj = Path.Combine(dir, Only == null ? "keys.json" : "keys_only.json");
                var kjText = JsonSerializer.Serialize(keys.Select(k => new Dictionary<string, string> { ["topKey"] = k, ["gender"] = G.ToString() }));
                if (!File.Exists(kj) || File.ReadAllText(kj) != kjText) SafeFile.WriteAllText(kj, kjText);
                if (keys.Any(k => Need(Path.Combine(dir, $"gen_{N(k)}.bin"), Path.Combine(dir, $"top_{N(k)}.bin"))))
                {
                    try { SelfP($"rockcut_{st}", new Dictionary<string, string> { ["ARMFIT_CUTPOKE"] = "1" }, "rockcut", "rockcut", G.ToString(), C.Poses, kj, dir, "4", "0", "3", "gen"); }
                    catch (Exception e) { Flag("*", "torso", $"generated torsos ({st}) failed, only the fixed torsos are used: {e.Message}", skipped: false); }
                }
                else Prog.Skip("rockcut", keys.Count);
                var cost = new Dictionary<string, Dictionary<string, double>>(); var pokes = new Dictionary<string, Dictionary<string, double>>();
                bool unsure = false;
                foreach (var c in Cands[st])
                {
                    var sf = ScoreFile(dir, c);
                    bool perTop = c is "gen" or "in" || c.StartsWith("thin");
                    if (Only != null || !ScoresFor(sf, keys) || Need(sf, keys.SelectMany(k => new[] { perTop ? $"{c}_{N(k)}.bin" : $"top_{N(k)}.bin", $"solid_{N(k)}.bin" }).Select(x => Path.Combine(dir, x)).Append(kj).Concat(perTop ? Array.Empty<string>() : new[] { A($"torso_{c}.bin") }).ToArray()))
                    {
                        try { SelfP($"score_{st}_{c}", null, "score", "blobscore", G.ToString(), C.Poses, kj, dir, perTop ? c : "file:" + A($"torso_{c}.bin"), sf); }
                        catch (Exception e) { Flag("*", "torso", $"scoring torso {c} ({st}) failed, left out of the choice: {e.Message}", skipped: false); unsure = true; continue; }
                    }
                    else Prog.Skip("score", keys.Count);
                    if (!File.Exists(sf)) continue;
                    KeepScores(dir, c);
                    foreach (var line in File.ReadLines(sf))
                    {
                        using var d = JsonDocument.Parse(line); var key = d.RootElement.GetProperty("key").GetString();
                        double hole = 0, poke = 0, edge = 0;
                        foreach (var t in d.RootElement.GetProperty("tiles").EnumerateArray()) { var x = t.EnumerateArray().Select(e => e.GetDouble()).ToArray(); poke += x[0]; hole += x[1]; edge = Math.Max(edge, x[6]); }
                        if (c == "gen" && edge > 100) continue;   // cut edge in view: the rule good cut arms pass
                        if (!cost.TryGetValue(key, out var m)) cost[key] = m = new();
                        m[c] = hole + 3 * poke;
                        if (!pokes.TryGetValue(key, out var pm)) pokes[key] = pm = new();
                        pm[c] = poke;
                    }
                }
                foreach (var k in keys)
                {
                    if (unsure) Flag(k, "torso", $"a torso ({st}) could not be scored (see the log): it is picked again in the next run", skipped: false);
                    if (!cost.TryGetValue(k, out var c) || c.Count == 0)
                    {
                        picks[k][st] = Default[st] == "gen" ? "r8n" : Default[st];
                        Flag(k, "torso", $"no torso scores ({st}): the default torso {picks[k][st]} is used", skipped: false); continue;
                    }
                    // T-shirt under slim sleeves: Rockstar 8's forearm came through a slim jacket sleeve in game (business2:1)
                    // while the judge scored it no worse: hands + wrist instead
                    var cands = Cands[st]; var def = Default[st];
                    // (bind-pose distance can't tell slim sleeves apart: the poke appears when the arm moves; listed per top
                    // until a pose-based measure does it)
                    // the button-up's torso too: its r8n has the same forearm
                    // and under any long sleeve: the judge's poses do not show the forearm coming through when the arm bends
                    if (!Body.Women && (C.SlimSleeves?.Contains(k, StringComparer.OrdinalIgnoreCase) == true || LongSleeves.Contains(k)))
                    {
                        if (st == "t") { cands = new[] { "w4", "gen", "thin" }; def = "w4"; }
                        else { cands = new[] { "w4n", "hfun", "thinn" }; def = "w4n"; }
                    }
                    c = c.Where(kv => cands.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                    if (c.Count == 0) { picks[k][st] = def; continue; }
                    double lo = c.Values.Min();
                    var best = cands.First(x => c.ContainsKey(x) && c[x] <= lo * 1.03 + 50);
                    if (c.TryGetValue(def, out var dc) && lo >= dc * 0.85 - 100) best = def;
                    // skin through the cloth is what players notice: a torso that pokes clearly more than the least poking one
                    // is not used even when its total is close
                    if (pokes.TryGetValue(k, out var pk))
                    {
                        double pmin = pk.Values.Min();
                        // but not one that leaves far more body missing: Rockstar 8 replaced the generated torso on slim tees
                        // that way and the upper arm was gone under the sleeve
                        if (pk.TryGetValue(best, out var pb) && pb > pmin + 1500)
                        {
                            var b0 = best;
                            best = cands.Where(x => c.ContainsKey(x) && pk.ContainsKey(x) && pk[x] <= pmin + 1500 && c[x] <= c[b0] * 1.25 + 20000).OrderBy(x => c[x]).DefaultIfEmpty(best).First();
                        }
                    }
                    picks[k][st] = best;
                }
                Log($"torso {st}: " + string.Join(", ", picks.Values.GroupBy(p => p[st]).Select(g => $"{g.Key} {g.Count()}")));
            }
            if (Only == null) SafeFile.WriteAllText(Path.Combine(W, "torso", "picks.json"), JsonSerializer.Serialize(picks, new JsonSerializerOptions { WriteIndented = true }));
            return picks;
        }

        /// <summary>True when the score file holds every key (a run with --only scores fewer tops).</summary>
        static bool ScoresFor(string sf, List<string> keys)
        {
            if (!File.Exists(sf)) return false;
            var have = File.ReadLines(sf).Select(ScoredKey).ToHashSet();
            return !have.Contains(null) && keys.All(have.Contains);
        }

        // ------------------------------------------------------------------ export
        /// <summary>Collection names from the configured first one: purefx_shirts_m1 -> purefx_shirts_m1, _m2, ...</summary>
        static string Coll(string first, int i)
        {
            int d = first.Length; while (d > 0 && char.IsDigit(first[d - 1])) d--;
            int start = d < first.Length ? int.Parse(first[d..]) : 1;
            return first[..d] + (start + i);
        }

        /// <summary>Most drawables of one component per collection (at most 255: the drawable index is one byte).</summary>
        static int MaxDrawables => Math.Clamp(C.MaxPerCollection, 2, 255);

        // ------------------------------------------------------------------ arms without a shirt
        /// <summary>A cropped top: all around the back its hem is above the trousers, so the body needs a back too.</summary>
        static bool BareBack(MeshBin top, double waist)
        {
            var P = Nd.Pts(top.P); var hem = Enumerable.Repeat(double.PositiveInfinity, 18).ToArray();
            for (int i = 0; i < top.T.Length; i += 3)
            {
                V3 a = P[top.T[i]], b = P[top.T[i + 1]], c = P[top.T[i + 2]];
                foreach (var p in new[] { a, b, c, (a + b) * 0.5, (b + c) * 0.5, (a + c) * 0.5 })
                    if (p.Y > 0 && Math.Abs(p.X) < 0.24) { int side = Math.Min(17, (int)(Math.Atan2(p.Y, p.X) / Math.PI * 18)); hem[side] = Math.Min(hem[side], p.Z); }
            }
            return hem.All(z => z > waist - 0.005);
        }

        /// <summary>The top's own arm (worn when no shirt is on) for the tops listed in armCheck: tops with no arm at all
        /// (the game kept the previous top's arm: a jersey showed a hand with no forearm), tight tops (the arm came through a
        /// slim sleeve) and flagged tops; with "all", every top (the torso made for a shirt leaves the upper arms and the
        /// chest out, or pushes them in behind the shirt, which shows when the shirt is off). Candidates: the current arm, the arms-only torso made thin inside the
        /// sleeves (thin), that plus the neck and chest skin seen through the top's own V (thinv), hands + wrist, Rockstar 8 and arms only. Scored like the shirt torsos; a new
        /// arm replaces a current one only when clearly better. Returns key -> (candidate, mesh file or null).</summary>
        static Dictionary<string, (string c, string f)> Arms(List<string> keys, Dictionary<string, Dictionary<string, string>> picks)
        {
            var res = new Dictionary<string, (string c, string f)>();
            if (C.ArmCheck == null) return res;
            var dir = Path.Combine(W, "arms"); Directory.CreateDirectory(dir);
            bool every = C.ArmCheck == "all";
            var cur = new Dictionary<string, string>(); var mesh = new Dictionary<string, string>(); var known = new Dictionary<string, string>();
            var knownFile = Path.Combine(dir, "known.json");
            ReadChangedTorsos(dir, knownFile);
            if (every)
            {
                if (File.Exists(knownFile)) known = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(knownFile));
                foreach (var k in keys)
                {
                    mesh[k] = $"{Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(TopBin(k))))}|{string.Join(",", PackArms())}{(Body.Women ? $"|body{FitArm.Version}" : "")}|thin{ThinArm.Version}|hands3:{C.HandsOnlyWithin}:{C.ArmVChest}{(Repaired(k) ? "|repaired" : "")}{(File.Exists(SolidBin(k)) ? $"|solid{Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(SolidBin(k))))}" : "")}";
                    if (!(Force && (Only == null || Only.Contains(k))) && known.TryGetValue(mesh[k], out var c) && (ArmFile(k, c) is not string f || File.Exists(f))) res[k] = (c, ArmFile(k, c));
                    else cur[k] = null;
                }
            }
            else
            {
                using var jd = JsonDocument.Parse(File.ReadAllText(C.ArmCheck));
                var have = keys.ToHashSet();
                foreach (var e in jd.RootElement.EnumerateArray())
                {
                    var k = e.GetProperty("key").GetString(); if (!have.Contains(k)) continue;
                    cur[k] = e.TryGetProperty("current", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                }
            }
            Prog.Left("thinarm", cur.Count * (Body.Women ? 2 : 5)); Prog.Left("arm", 0);
            var ks = cur.Keys.ToList(); if (ks.Count == 0) return res;
            var arm15 = MeshBin.Load(A("arm15.bin")); var hfu = MeshBin.Load(A("torso_hfu.bin")); var w4 = MeshBin.Load(A("torso_w4.bin"));
            MeshBin WithV(MeshBin arm, int[] v)
            {
                var seen = new HashSet<(int, int, int)>(); var tris = new List<int>();
                foreach (var src in new[] { arm.T, v }) for (int t = 0; t + 2 < src.Length; t += 3) if (seen.Add((src[t], src[t + 1], src[t + 2]))) tris.AddRange(new[] { src[t], src[t + 1], src[t + 2] });
                return arm.WithTris(tris.ToArray());
            }
            foreach (var k in ks)
            {
                var top = Path.Combine(dir, $"top_{N(k)}.bin");
                if (Need(top, TopBin(k))) SafeFile.Copy(TopBin(k), top, true);
                CarrySolid(k, top);
                var thin = Path.Combine(dir, $"thin_{N(k)}.bin"); var thinv = Path.Combine(dir, $"thinv_{N(k)}.bin"); var thinw = Path.Combine(dir, $"thinw_{N(k)}.bin");
                if (NeedThin(thin, top, A("torso_hfu.bin"))) Thin(thin, hfu, top, $"{k} arm thin"); else Prog.Skip("thinarm");
                var thinwv = Path.Combine(dir, $"thinwv_{N(k)}.bin");
                bool hasV = !ChestSeen.TryGetValue(k, out var chest) || chest >= C.ArmVChest; string kind = hasV ? " with the V" : "";
                bool needV = NeedThin(thinv, top, A("torso_hfu.bin")), needWv = !Body.Women && NeedThin(thinwv, top, A("torso_w4.bin"));
                bool needW = !Body.Women && (needWv || Need(thinw, top, A("torso_w4.bin")) || !Noted(thinw, ThinArm.Version + kind));
                var v = needV || needWv ? GloveV.VTriangles(arm15, MeshBin.Load(top), deep: !Body.Women) : null;
                if (needV) Thin(thinv, WithV(hfu, v), top, $"{k} arm thin + V"); else Prog.Skip("thinarm");
                // hands + wrist fitted to the top, with and without the neck and chest: a hood's opening needs the neck, a
                // crew neck's collar lets it through. A top with a V (or not measured: tight tops) gets only the one with the chest:
                // the score cannot see an empty V.
                if (needWv) Thin(thinwv, WithV(w4, v), top, $"{k} arm hands + V"); else if (!Body.Women) Prog.Skip("thinarm");
                if (needW && !hasV) Thin(thinw, w4, top, $"{k} arm hands");
                else
                {
                    if (needW) { SafeFile.Copy(thinwv, thinw, true); SafeFile.WriteAllText(thinw + ".v", ThinArm.Version + kind); }
                    if (!Body.Women) Prog.Skip("thinarm");
                }
                var thinf = Path.Combine(dir, $"thinf_{N(k)}.bin");
                if (!Body.Women && NeedThin(thinf, top, A("arm15.bin"))) Thin(thinf, arm15, top, $"{k} arm thin + body");
                else if (!Body.Women) Prog.Skip("thinarm");
                var cf = Path.Combine(dir, $"cur_{N(k)}.bin");
                if (cur[k] is string cs && !File.Exists(cf))
                {
                    if (cs.StartsWith("rock:")) Self($"arm_cur_{N(k)}", null, "ydd2bin", Catalog.Resolve(G, "", "uppr", int.Parse(cs[5..])), cf);
                    else SafeFile.Copy(cs, cf, true);
                }
            }
            string Kj(IEnumerable<string> list, string name)
            {
                var f = Path.Combine(dir, name); var txt = JsonSerializer.Serialize(list.Select(k => new Dictionary<string, string> { ["topKey"] = k, ["gender"] = G.ToString() }));
                if (!File.Exists(f) || File.ReadAllText(f) != txt) SafeFile.WriteAllText(f, txt);
                return f;
            }
            var withCur = ks.Where(k => File.Exists(Path.Combine(dir, $"cur_{N(k)}.bin"))).ToList();
            var kjAll = Kj(ks, Only == null ? "keys.json" : "keys_only.json"); var kjCur = Kj(withCur, Only == null ? "keys_cur.json" : "keys_cur_only.json");
            // custom torsos from the packs (skinny torsos and the like, config customArms "collection:index"): candidates for
            // every top, scored like the fixed ones; a pick is worn as that pack arm itself
            var custom = new Dictionary<string, string>();
            // tops with a candidate that could not be made or scored: their pick holds for this run only
            var unsure = new HashSet<string>();
            foreach (var ca in PackArms())
            {
                var p = ca.Split(':'); if (p.Length != 2 || !int.TryParse(p[1], out var ci)) { Flag("*", "arms", $"customArms entry '{ca}' is not collection:index", skipped: false); continue; }
                var bin = Path.Combine(dir, $"cust_{p[0]}_{ci}.bin");
                try { if (!File.Exists(bin)) TorsoBin(bin, Catalog.Resolve(G, p[0], "uppr", ci)); custom[$"cust:{p[0]}:{ci}"] = bin; }
                catch (Exception e) { Flag("*", "arms", $"custom torso {ca} not readable, left out: {e.Message}", skipped: false); }
            }
            if (Body.Women)
            {
                var (ids, arms) = Measure.Arms(G);
                for (int i = 0; i < ids.Length; i++)
                {
                    if (arms[i].TriCount < 1000) continue;
                    var bin = Path.Combine(dir, $"game_{ids[i]}.bin");
                    if (!File.Exists(bin)) TorsoBin(bin, Catalog.Resolve(G, "", "uppr", ids[i]));
                    custom[$"game:{ids[i]}"] = bin;
                }
                if (ks.Any(k => Need(Path.Combine(dir, $"gen_{N(k)}.bin"), Path.Combine(dir, $"top_{N(k)}.bin"))))
                {
                    Prog.Left("armgen", ks.Count);
                    try { SelfP("rockcut_arms", new Dictionary<string, string> { ["ARMFIT_CUTPOKE"] = "1" }, "armgen", "rockcut", G.ToString(), C.Poses, kjAll, dir, "4", "0", "3", "gen"); }
                    catch (Exception e) { Flag("*", "arms", $"generated torsos failed, left out: {e.Message}", skipped: false); unsure.UnionWith(ks); }
                }
            }
            var bodyOf = Body.Women ? Bodies(ks, dir) : new();
            string CandFile(string c) => custom.TryGetValue(c, out var cb) ? cb : A($"torso_{c}.bin");
            var cands = new[] { "cur", "thin", "thinv", "w4", "r8", "hfu" }.Concat(custom.Keys).Concat(Body.Women ? new[] { "gen", "body" } : new[] { "thinf", "thinw", "thinwv" }).ToArray();
            var cost = new Dictionary<string, Dictionary<string, double>>(); var pokes = new Dictionary<string, Dictionary<string, double>>();
            var groups = bodyOf.Count == 0 ? new[] { (name: "", bin: (string)null, keys: ks) }.ToList()
                : ks.GroupBy(k => bodyOf[k].Name).Select(g => (name: "@" + g.Key.Replace(':', '_').Replace(' ', '_'), bin: Path.Combine(dir, $"ref_{g.Key.Replace(':', '_').Replace(' ', '_')}.bin"), keys: g.ToList())).ToList();
            var pieces = groups.Where(g => g.bin != null).ToDictionary(g => g.name, g => custom.Where(x => !x.Key.StartsWith("cust:") || BodyPick.PieceOf(bodyOf[g.keys[0]], MeshBin.Load(x.Value))).Select(x => x.Key).ToHashSet());
            List<string> Mine((string name, string bin, List<string> keys) g) => cands.Where(c => g.bin == null || !custom.ContainsKey(c) || pieces[g.name].Contains(c)).ToList();
            List<string> Run((string name, string bin, List<string> keys) g) => Mine(g).Where(c => g.bin != null || C.CustomArms != null || !custom.ContainsKey(c)).ToList();
            int Guess((string name, string bin, List<string> keys) g)
            {
                var run = Run(g);
                if (g.bin == null) return run.Sum(c => c == "cur" ? withCur.Count : g.keys.Count);
                return Math.Min(run.Count(c => c != "cur"), 7) * g.keys.Count + (run.Contains("cur") ? withCur.Count : 0);
            }
            var whole = Body.Women ? Whole(ks, bodyOf, c => c == "cur" ? null : k => ArmFile(k, c) ?? CandFile(c), cands) : null;
            List<string> Fits(string c, IEnumerable<string> from) => from.Where(k => c == "cur" || whole == null || whole[k].Contains(c)).ToList();
            Prog.Left("armrough", groups.Where(g => g.bin != null).Sum(g => Run(g).Where(c => c != "cur").Sum(c => Fits(c, g.keys).Count)));
            Prog.Left("arm", groups.Sum(Guess));
            List<(string key, double hole, double poke, double edge)> Scores(string c, (string name, string bin, List<string> keys) group, List<string> keysHere, string kj, string poses, string tag)
            {
                var list = new List<(string, double, double, double)>(); if (keysHere.Count == 0) return list;
                bool perTop = c is "cur" or "thin" or "thinv" or "thinw" or "thinwv" or "thinf" or "gen" or "body"; string name = tag + c + group.name; var sf = ScoreFile(dir, name);
                var kind = tag == "" ? "arm" : "armrough";
                if (Only != null || !ScoresFor(sf, keysHere) || Need(sf, keysHere.SelectMany(k => new[] { perTop ? $"{c}_{N(k)}.bin" : $"top_{N(k)}.bin", $"solid_{N(k)}.bin" }).Select(x => Path.Combine(dir, x)).Append(kj).Append(poses).Concat(perTop ? Array.Empty<string>() : new[] { CandFile(c) }).ToArray()))
                {
                    try { SelfP($"armscore_{name.Replace(':', '_')}", group.bin == null ? null : new Dictionary<string, string> { ["ARMFIT_BODY"] = group.bin }, kind, "blobscore", G.ToString(), poses, kj, dir, perTop ? c : "file:" + CandFile(c), sf); }
                    catch (Exception e) { Flag("*", "arms", $"scoring arm {c} failed, left out: {e.Message}", skipped: false); unsure.UnionWith(keysHere); return list; }
                }
                else Prog.Skip(kind, keysHere.Count);
                foreach (var line in File.ReadLines(sf))
                {
                    using var d = JsonDocument.Parse(line); double hole = 0, poke = 0, edge = 0;
                    foreach (var t in d.RootElement.GetProperty("tiles").EnumerateArray()) { var x = t.EnumerateArray().Select(e => e.GetDouble()).ToArray(); poke += x[0]; hole += x[1]; edge = Math.Max(edge, x[6]); }
                    if (c != "gen" || edge <= 100) list.Add((d.RootElement.GetProperty("key").GetString(), hole, poke, edge));
                }
                return list;
            }
            string only = Only == null ? "" : "_only";
            foreach (var group in groups)
            {
                var mine = Mine(group);
                var wanted = mine.ToDictionary(c => c, c => c == "cur" ? withCur : group.keys);
                if (group.bin != null)
                {
                    var rough = new Dictionary<string, Dictionary<string, double>>();
                    foreach (var c in mine.Where(c => c != "cur"))
                        foreach (var (key, hole, poke, _) in Scores(c, group, Fits(c, group.keys), Kj(Fits(c, group.keys), $"keys_rough_{c.Replace(':', '_')}{group.name}{only}.json"), C.PosesCalm, "rough_"))
                        { if (!rough.TryGetValue(key, out var r)) rough[key] = r = new(); r[c] = hole + 3 * poke; }
                    var best = rough.ToDictionary(x => x.Key, x => x.Value.OrderBy(y => y.Value).Take(5).Select(y => y.Key).Append("body").Append("thinv").ToHashSet());
                    foreach (var c in mine.Where(c => c != "cur")) wanted[c] = Fits(c, group.keys.Where(k => best.TryGetValue(k, out var f) && f.Contains(c)));
                    Prog.Plan("arm", mine.Where(c => c != "cur").Sum(c => wanted[c].Count) - Math.Min(mine.Count(c => c != "cur"), 7) * group.keys.Count);
                }
                foreach (var c in Run(group).Concat(Tried()))
                {
                    var kj = c == "cur" ? kjCur : group.bin == null && wanted[c].Count == group.keys.Count ? kjAll : Kj(wanted[c], $"keys_{c.Replace(':', '_')}{group.name}{only}.json");
                    foreach (var (key, hole, poke, _) in Scores(c, group, wanted[c], kj, ArmPoses, ""))
                    {
                        if (!cost.TryGetValue(key, out var m)) cost[key] = m = new();
                        m[c] = hole + 3 * poke;
                        if (!pokes.TryGetValue(key, out var pm)) pokes[key] = pm = new();
                        pm[c] = poke;
                    }
                }
                IEnumerable<string> Tried()
                {
                    if (group.bin != null || C.CustomArms != null || custom.Count == 0) yield break;
                    var poor = group.keys.Where(k => cost.TryGetValue(k, out var m) && m.Values.Min() > CustomFrom).ToList(); var all = Kj(poor, $"keys_custom{only}.json");
                    Prog.Plan("armrough", custom.Count * poor.Count); Prog.Plan("arm", Math.Min(3, custom.Count) * poor.Count);
                    var rough = new Dictionary<string, Dictionary<string, double>>();
                    foreach (var c in custom.Keys)
                        foreach (var (key, hole, poke, _) in Scores(c, group, poor, all, C.PosesCalm, "rough_"))
                        { if (!rough.TryGetValue(key, out var r)) rough[key] = r = new(); r[c] = hole + 3 * poke; }
                    var best = rough.ToDictionary(x => x.Key, x => x.Value.OrderBy(y => y.Value).Take(3).Select(y => y.Key).ToHashSet());
                    foreach (var c in custom.Keys) wanted[c] = poor.Where(k => best.TryGetValue(k, out var f) && f.Contains(c)).ToList();
                    Prog.Plan("arm", custom.Keys.Sum(c => wanted[c].Count) - Math.Min(3, custom.Count) * poor.Count);
                    foreach (var c in custom.Keys) yield return c;
                }
            }
            var showing = new Dictionary<string, string>(); double waist = MeshBin.Load(A("lowr.bin")).P.Where((_, i) => i % 3 == 2).Max();
            foreach (var k in ks)
            {
                if (!cost.TryGetValue(k, out var scored)) { Flag(k, "arms", "no arm scores: it gets no arm of its own", skipped: false); continue; }
                bool auto = !Body.Women && C.CustomArms == null;
                var c = auto ? scored.Where(x => !custom.ContainsKey(x.Key)).ToDictionary(x => x.Key, x => x.Value) : scored;
                if (c.Count == 0) continue;
                if (!Body.Women && c.ContainsKey("thinf") && BareBack(MeshBin.Load(TopBin(k)), waist)) c = c.Where(x => x.Key is "cur" or "thinf").ToDictionary(x => x.Key, x => x.Value);
                var pk = pokes[k]; double pmin = c.Keys.Min(x => pk[x]);
                // the least cost; a less poking one instead only when it does not leave far more body missing (Rockstar 8
                // won that way on a short-sleeved jersey and the upper arm was gone)
                var best = c.Keys.OrderBy(x => c[x]).First();
                if (pk[best] > pmin + 1500)
                {
                    var b0 = best;
                    best = c.Keys.Where(x => pk[x] <= pmin + 1500 && c[x] <= c[b0] * 1.25 + 20000).OrderBy(x => c[x]).DefaultIfEmpty(b0).First();
                }
                // the fitted hands arm when it is about as good as an arm with more skin: the score misses specks of covered
                // skin poking through folds (a pixel counts only with its 4 neighbours)
                var hands = new[] { "thinw", "thinwv" }.Where(c.ContainsKey).OrderBy(x => c[x]).FirstOrDefault();
                if (C.HandsOnlyWithin > 0 && hands != null && best is ("thin" or "thinv" or "thinf" or "w4")
                    && c[hands] <= c[best] * (1 + C.HandsOnlyWithin) + 2000 && pk[hands] <= pk[best] + 1500) best = hands;
                // chest skin in the top's own V whenever it does not poke: the score cannot see an empty V when the top's
                // own inside fills the view behind it
                bool vPref = c.ContainsKey("thinv") && best is not ("thinv" or "thinf" or "thinw" or "thinwv") && pk["thinv"] <= pmin + 1500 && c["thinv"] <= c[best] * 1.5 + 20000;
                if (vPref) best = "thinv";
                if (Body.Women)
                {
                    var asIs = c.Keys.Where(x => custom.ContainsKey(x) && c[x] <= c[best] + 2500 && pk[x] <= pk[best] + 800).OrderBy(x => c[x]).FirstOrDefault();
                    if (asIs != null) best = asIs;
                }
                if (auto && !vPref && scored.Keys.Where(custom.ContainsKey).OrderBy(x => scored[x]).FirstOrDefault() is string own
                    && scored[own] <= c[best] && (scored[own] <= c[best] * 0.9 - 2000 || pk[own] <= pk[best] - 1200)) best = own;
                string why = string.Join(", ", scored.OrderBy(x => x.Value).Select(x => $"{x.Key} {x.Value / 1000:F0}k (poke {pk[x.Key] / 1000:F1}k)"));
                if (c.ContainsKey("cur"))
                {
                    // the current arm stays unless the new one is clearly better: far less poking, or far less missing,
                    // or the chest in the V without more poking
                    bool better = best != "cur" && (pk[best] < pk["cur"] * 0.5 - 1000 || scored[best] < c["cur"] * 0.7 - 5000 || (vPref && pk[best] <= pk["cur"] + 1000));
                    if (!better) { Log($"{k} arm: current kept ({why})"); continue; }
                }
                if (auto && custom.ContainsKey(best) && pk[best] > PokeFrom) showing[k] = best;
                res[k] = (best, ArmFile(k, best));
                if (every) known[mesh[k]] = best;
                Log($"{k} arm: {best} ({why})");
            }
            if (showing.Count > 0)
            {
                var files = Catalog.Tops(G).GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.First().File); var textures = Catalog.TorsoTextures(G);
                var poses = BodyPoses(); var made = new List<string>();
                Prog.Left("body", showing.Count);
                foreach (var (k, pick) in showing)
                {
                    Prog.Start("body");
                    var p = pick.Split(':'); var torso = Catalog.Resolve(G, p[1], "uppr", int.Parse(p[2])); string bin = ArmFile(k, "body"), ydd = Path.ChangeExtension(bin, ".ydd");
                    try
                    {
                        var (moved, most) = FitArm.Make(torso, files[k], ydd, 0.004, poses, keepEdges: true, cloth: RepairedCloth(k), coveredEdgesMove: true);
                        if (CustomTorsos.Texture(textures, torso) is string t) SafeFile.WriteAllText(bin + ".tex", t); else File.Delete(bin + ".tex");
                        SaveSkin(SkinMesh.Load(ydd), bin); made.Add(k);
                        Log($"{k} {pick}: {moved} covered skin vertices pushed in (at most {most * 1000:F1} mm)");
                    }
                    catch (Exception e) { Flag(k, "arms", $"its custom torso could not be fitted: {e.Message}", skipped: false); }
                    Prog.Done("body");
                }
                Prog.Plan("arm", made.Count);
                foreach (var (k, hole, poke, _) in Scores("body", groups[0], made, Kj(made, $"keys_body{only}.json"), ArmPoses, ""))
                {
                    var pick = showing[k]; bool better = poke < pokes[k][pick] && hole + 3 * poke <= cost[k][pick];
                    Log($"{k} arm: {(better ? "body" : pick)} (body {(hole + 3 * poke) / 1000:F0}k (poke {poke / 1000:F1}k), {pick} {cost[k][pick] / 1000:F0}k (poke {pokes[k][pick] / 1000:F1}k))");
                    if (!better) continue;
                    res[k] = ("body", ArmFile(k, "body"));
                    if (every) known[mesh[k]] = "body";
                }
            }
            foreach (var k in unsure)
            {
                Flag(k, "arms", "an arm could not be made or scored (see the log): its arm is picked again in the next run", skipped: false);
                if (every) known.Remove(mesh[k]);
            }
            if (every) SafeFile.WriteAllText(knownFile, JsonSerializer.Serialize(known));
            if (Only == null) SafeFile.WriteAllText(Path.Combine(dir, "picks.json"), JsonSerializer.Serialize(res.ToDictionary(x => x.Key, x => x.Value.c), new JsonSerializerOptions { WriteIndented = true }));
            return res;
        }

        /// <summary>Per top the arms that fill its opening about as well as the best one does (within 10 cm2 of skin). The rest is
        /// not scored: a sheet of cloth behind the opening hides their hole from the score, and they won with it.</summary>
        static Dictionary<string, HashSet<string>> Whole(List<string> ks, Dictionary<string, BodyPick.BodyModel> bodyOf, Func<string, Func<string, string>> fileOf, string[] cands)
        {
            var idle = ThinSet.First(p => p.Name == "idle"); var head = MeshBin.Load(A("head.bin")); var res = new System.Collections.Concurrent.ConcurrentDictionary<string, HashSet<string>>();
            Nd.ParallelFor(ks.Count, i =>
            {
                var k = ks[i]; var arms = cands.Select(c => (c, f: fileOf(c)?.Invoke(k))).Where(x => x.f != null && File.Exists(x.f)).ToList();
                var lacks = FitArm.Missing(bodyOf[k].Mesh, MeshBin.Load(TopBin(k)), head, idle, arms.Select(x => MeshBin.Load(x.f)), Solid(k)); double least = lacks.Min();
                res[k] = arms.Where((_, a) => lacks[a] <= least + 0.001).Select(x => x.c).ToHashSet();
            });
            return new(res);
        }

        static bool TorsoBin(string bin, string file)
        {
            bool needed = !File.Exists(bin);
            return (needed || !Noted(bin, SourceNote(file))) && Save(bin, SourceNote(file), needed, f => SaveSkin(SkinMesh.Load(file), f));
        }

        /// <summary>Pack and game torsos whose model changed since the last run are read again. The arms picked so far were
        /// compared with the old one, so they are picked again.</summary>
        static void ReadChangedTorsos(string dir, string knownFile)
        {
            var bins = PackArms().Select(a => a.Split(':')).Where(p => p.Length == 2 && int.TryParse(p[1], out _)).Select(p => (bin: $"cust_{p[0]}_{int.Parse(p[1])}.bin", file: Catalog.Resolve(G, p[0], "uppr", int.Parse(p[1]))))
                .Concat(Enumerable.Range(0, 16).Select(i => (bin: $"game_{i}.bin", file: Catalog.Resolve(G, "", "uppr", i))));
            foreach (var (bin, file) in bins)
                try { if (file != null && File.Exists(Path.Combine(dir, bin)) && TorsoBin(Path.Combine(dir, bin), file)) { File.Delete(knownFile); Log($"{bin[..^4]}: its model changed, every top's arm is picked again"); } }
                catch (Exception e) { Flag("*", "arms", $"torso {bin[5..^4]} not readable: {e.Message}", skipped: false); }
        }

        static Dictionary<string, BodyPick.BodyModel> Bodies(List<string> ks, string dir)
        {
            var usable = new HashSet<string>(PackArms(), StringComparer.OrdinalIgnoreCase);
            var bodies = BodyPick.Find(Catalog.Resolve(G, "", "uppr", 15), Catalog.PackTorsos(G).Where(x => usable.Contains($"{x.coll}:{x.index}")));
            Log($"bodies: {string.Join(", ", bodies.Select(b => b.Name))}");
            foreach (var b in bodies) b.Mesh.Save(Path.Combine(dir, $"ref_{b.Name.Replace(':', '_').Replace(' ', '_')}.bin"));
            var files = Catalog.Tops(G).GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.First().File);
            var poses = BodyPoses();
            var chosen = new System.Collections.Concurrent.ConcurrentDictionary<string, BodyPick.BodyModel>();
            var rows = new System.Collections.Concurrent.ConcurrentDictionary<string, object>();
            Nd.ParallelFor(ks.Count, i =>
            {
                var k = ks[i]; var (body, gameOut, bodyOut) = BodyPick.Choose(bodies, MeshBin.Load(TopBin(k)));
                chosen[k] = body; rows[k] = new { body = body.Name, gameOut = Math.Round(gameOut, 3), bodyOut = Math.Round(bodyOut, 3) };
            });
            Prog.Left("body", ks.Count);
            foreach (var k in ks)
            {
                string ydd = Path.ChangeExtension(ArmFile(k, "body"), ".ydd"), bin = ArmFile(k, "body"); var body = chosen[k];
                var note = $"{body.Name}|{SourceNote(body.Ydd)}{(Repaired(k) ? "|repaired" : "")}|{FitArm.Version}";
                if ((!Need(bin, TopBin(k)) && Noted(bin, note)) || !files.TryGetValue(k, out var top) || top == null) { Prog.Skip("body"); continue; }
                Prog.Start("body");
                try
                {
                    var (moved, most) = FitArm.Make(body.Ydd, top, ydd, 0.004, poses, keepEdges: true, cloth: RepairedCloth(k));
                    if (body.Texture != null) SafeFile.WriteAllText(bin + ".tex", body.Texture); else File.Delete(bin + ".tex");
                    SaveSkin(SkinMesh.Load(ydd), bin); SafeFile.WriteAllText(bin + ".v", note);
                    Log($"{k} body {body.Name}: {moved} covered skin vertices pushed in (at most {most * 1000:F1} mm)");
                }
                catch (Exception e) { Flag(k, "arms", $"its body could not be fitted: {e.Message}", skipped: false); }
                Prog.Done("body");
            }
            SafeFile.WriteAllText(Path.Combine(W, "arms", "bodies.json"), JsonSerializer.Serialize(new SortedDictionary<string, object>(rows, StringComparer.Ordinal), new JsonSerializerOptions { WriteIndented = true }));
            return new(chosen);
        }

        static void Export(List<string> keys, Dictionary<string, Dictionary<string, string>> picks, Dictionary<string, (string c, string f)> arms)
        {
            string ped = G == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
            string Base(string comp, int i) => Catalog.Resolve(G, "", comp, i);
            var locked = string.IsNullOrEmpty(C.Layout) ? null : Layout.Load(C.Layout);
            var prints = string.IsNullOrEmpty(C.Layout) ? new() : TopContents(keys.Concat(arms.Keys).Distinct());
            string IdFor(string group, string kind, string k) => FitSlots.Id(group, kind, prints.TryGetValue(k, out var p) ? p.Print : $"game-{TopId(k)}", TopId(k));
            string[] FilesOf(string k) => prints.TryGetValue(k, out var p) ? p.Files : Array.Empty<string>();
            var sres = Path.Combine(C.Out, C.ShirtResource); var sstream = Path.Combine(sres, "stream");
            if (Directory.Exists(sres)) Directory.Delete(sres, true);
            Directory.CreateDirectory(sstream);
            // shirts: per collection up to 127 tops; T-shirts first, then button-ups (drawable i and i + n), two colours each
            string Ydd(string st, string k) => Path.Combine(W, "export", st, $"{N(k)}.ydd");
            Prog.Left("export", keys.Count * Styles.Length + keys.Count);
            keys = Each(keys, "export", k =>
            {
                foreach (var st in Styles)
                {
                    var o = Ydd(st, k); if (!Need(o, F(st, "shirt", k))) { Prog.Skip("export"); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(o));
                    Prog.Start("export"); Self($"export_{st}_{N(k)}", null, "yddsubexport", Catalog.Resolve(G, TplColl(st), "jbib", int.Parse(Tpl(st))), A($"{TplFile(st)}_s2.map.json"), F(st, "shirt", k), o); Prog.Done("export");
                    if (!File.Exists(o) || new FileInfo(o).Length == 0) throw new Exception($"no drawable written for the {st} shirt");
                }
            });
            var shirtMap = new Dictionary<string, object>();
            var shirts = new FitSlots(locked, G, "shirt", 8, C.ShirtResource, i => Coll(C.ShirtCollection, i), MaxDrawables);
            var spots = new Dictionary<(string k, string st), FitSlots.Spot>();
            var wanted = keys.SelectMany(k => OneShirt(k) ? new[] { (k, st: "t") } : Styles.Select(st => (k, st)).ToArray()).ToList();
            if (shirts.Locked)
            {
                var known = shirts.Known(wanted.Select(w => (IdFor("shirt", Kind(w.st), w.k), FilesOf(w.k))));
                foreach (var w in wanted)
                    if (known.TryGetValue(IdFor("shirt", Kind(w.st), w.k), out var was)) spots[w] = shirts.Keep(IdFor("shirt", Kind(w.st), w.k), was.id, FilesOf(w.k));
                foreach (var w in wanted.Where(w => !spots.ContainsKey(w))) spots[w] = shirts.Append(IdFor("shirt", Kind(w.st), w.k), FilesOf(w.k));
            }
            else
            {
            // collections filled up to MaxDrawables drawables: a top takes 2 (T-shirt and button-up), an optional or T-shirt-only top 1
            var chunks = new List<List<string>>(); { var cur = new List<string>(); int used = 0;
                foreach (var k in keys) { int need = OneShirt(k) ? 1 : Styles.Length; if (used + need > MaxDrawables) { chunks.Add(cur); cur = new(); used = 0; } cur.Add(k); used += need; }
                if (cur.Count > 0) chunks.Add(cur); }
            for (int c = 0; c < chunks.Count; c++)
            {
                var ks = chunks[c]; int n = ks.Count; string coll = Coll(C.ShirtCollection, c);
                int next = n;   // T-shirts take 0..n-1, button-ups follow
                for (int i = 0; i < n; i++)
                {
                    spots[(ks[i], "t")] = shirts.At(IdFor("shirt", "tee", ks[i]), coll, i, FilesOf(ks[i]));
                    if (!OneShirt(ks[i])) foreach (var st in Styles.Skip(1)) spots[(ks[i], st)] = shirts.At(IdFor("shirt", Kind(st), ks[i]), coll, next++, FilesOf(ks[i]));
                }
            }
            }
            int nShirts = 0;
            foreach (var k in keys)
            {
                var e = new Dictionary<string, object> { ["tee"] = new object[] { spots[(k, "t")].Coll, spots[(k, "t")].Index } };
                if (Optional.Contains(k)) e["optional"] = true; else if (!TeeOnly.Contains(k)) foreach (var st in Styles.Skip(1)) e[Kind(st)] = new object[] { spots[(k, st)].Coll, spots[(k, st)].Index };
                shirtMap[k] = e;
            }
            var shirtAt = spots.ToDictionary(x => x.Value, x => x.Key);
            var shirtColls = shirts.Names.Where(n => shirts.Size(n) > 0).ToList();
            foreach (var coll in shirtColls)
            {
                string sb = $"{ped}_{coll}";
                for (int idx = 0; idx < shirts.Size(coll); idx++)
                {
                    string ydd = Path.Combine(sstream, $"{sb}^accs_{idx:000}_u.ydd"), tex = "jt";
                    if (shirtAt.TryGetValue(new(coll, idx), out var w)) { SafeFile.Copy(Ydd(w.st, w.k), ydd, true); tex = w.st == "t" ? "jt" : w.st == "c" ? "jc" : "jb"; nShirts++; }
                    else SafeFile.WriteAllBytes(ydd, EmptyModel.Ydd($"accs_{idx:000}"));
                    SafeFile.Copy(Path.Combine(C.Textures, $"{tex}_white.ytd"), Path.Combine(sstream, $"{sb}^accs_diff_{idx:000}_a_uni.ytd"), true);
                    SafeFile.Copy(Path.Combine(C.Textures, $"{tex}_black.ytd"), Path.Combine(sstream, $"{sb}^accs_diff_{idx:000}_b_uni.ytd"), true);
                }
                SafeFile.WriteAllBytes(Path.Combine(sstream, $"{sb}.ymt"), YmtOf(coll, 8, 'u', "uni", Enumerable.Repeat(2, shirts.Size(coll)).ToArray()));
            }
            Resource(sres, ped, shirtColls);
            // torsos: the fixed ones first, then one drawable per distinct generated mesh; 255 per collection
            var tres = Path.Combine(C.Out, C.TorsoResource); var tstream = Path.Combine(tres, "stream");
            if (Directory.Exists(tres)) Directory.Delete(tres, true);
            Directory.CreateDirectory(tstream);
            var names = new Dictionary<string, string>
            {
                ["w4"] = "hands + wrist", ["r8n"] = "forearms + collar skin (generated)", ["w4n"] = "hands + wrist + collar skin (generated)",
                ["hfu"] = "arms only (no chest skin)", ["hfun"] = "arms + collar skin (generated)",
                ["thin"] = "thin arms (inside slim sleeves)", ["thinn"] = "thin arms + collar skin (generated)",
            };
            var torsos = new FitTorsos(locked, G, C.TorsoResource, i => Coll(C.TorsoCollection, i), MaxDrawables);
            string Made(string hash) => Path.Combine(W, "export", "torso", hash + ".ydd");
            var shapes = string.IsNullOrEmpty(C.Shaped) ? new() : ShapeEdit.Shapes(C.Shaped, G);
            foreach (var s in shapes.Where(s => s.Model == null)) Log($"shaped torso {s.Id}: its model file is missing, {(s.At == null ? "left out" : "its number keeps the last fit's copy or the game's bare arms")}");
            torsos.Hold(shapes, hash => File.Exists(Made(hash)), Base("uppr", 15));
            if (!Body.HasArm8) names["r8"] = "forearms + hands";
            bool game8(string c) => c == "r8" && Body.HasArm8;
            var fixedOnes = names.Keys.Where(c => !c.EndsWith("n") && c != "thin").ToList();   // button-up torsos are per top
            foreach (var c in fixedOnes) torsos.Want(FitSlots.Id("torso", "fixed", c, c), Array.Empty<string>(), A($"torso_{c}.bin"), own: true);
            string TorsoUse(string kind, string k) => IdFor("torso", kind, k);
            string TorsoMesh(string st, string k) => picks[k][st] is var c && c == "gen" ? Path.Combine(W, "torso", st, $"gen_{N(k)}.bin") : c == "in" ? InFile(st, k) : c == "thin" ? ThinFile("t", k) : st != "b" ? null : c == "thinn" ? VThin(k) : VTorso(k, c);
            Prog.Left("thinarm", keys.Count(k => !OneShirt(k) && picks[k].GetValueOrDefault("b") == "thinn"));
            foreach (var k in keys)
                foreach (var st in Styles)
                    if (!(st != "t" && OneShirt(k)) && picks[k][st] != "r8" && TorsoMesh(st, k) is string mesh) torsos.Want(TorsoUse(Kind(st), k), FilesOf(k), mesh);
            Prog.Finish("thinarm");
            foreach (var (k, (c, f)) in arms)
                if (f != null && c != "r8" && c != "cur" && !c.StartsWith("cust:") && !c.StartsWith("game:")) torsos.Want(TorsoUse("arm", k), FilesOf(k), f);
            torsos.Place();
            FitSlots.Spot Fixed(string c) => torsos.Of(FitSlots.Id("torso", "fixed", c, c));
            var torsoMap = new Dictionary<string, object>(); var worn = new Dictionary<FitSlots.Spot, SortedSet<string>>();
            void Wears(FitSlots.Spot spot, string cloth) { if (!worn.TryGetValue(spot, out var l)) worn[spot] = l = new(StringComparer.Ordinal); l.Add(cloth); }
            foreach (var k in keys)
            {
                var m = new Dictionary<string, object>();
                foreach (var (st, kind) in Styles.Select(x => (x, Kind(x))))
                {
                    if (st != "t" && OneShirt(k)) continue;   // optional and T-shirt-only tops
                    var c = picks[k][st];
                    if (game8(c)) { m[kind] = new object[] { "", 8, "Rockstar 8" }; continue; }
                    var spot = TorsoMesh(st, k) == null ? Fixed(c) : torsos.Of(TorsoUse(kind, k)); Wears(spot, Path.Combine(W, "torso", st, $"top_{N(k)}.bin"));
                    m[kind] = new object[] { spot.Coll, spot.Index, c == "gen" ? "generated for this top + shirt" : c == "in" ? "whole body, pushed in under this top + shirt" : c == "thin" ? names[c] + " for this top + shirt" : st == "b" ? names[c].Replace(" (generated)", "") + " + this shirt's V" : names[c] };
                }
                torsoMap[k] = m;
            }
            // the tops' own arms from the arm check (worn with no shirt on)
            var armMap = new Dictionary<string, object>();
            foreach (var (k, (c, f)) in arms)
            {
                if (game8(c)) { armMap[k] = new object[] { "", 8, "Rockstar 8" }; continue; }
                if (c == "cur") continue;
                if (c.StartsWith("game:")) { armMap[k] = new object[] { "", int.Parse(c[5..]), "game torso" }; continue; }
                if (c.StartsWith("cust:")) { var p = c.Split(':'); armMap[k] = new object[] { p[1], int.Parse(p[2]), "custom torso" }; continue; }
                if (f == null && !fixedOnes.Contains(c)) continue;
                var spot = f != null ? torsos.Of(TorsoUse("arm", k)) : Fixed(c); Wears(spot, TopBin(k));
                armMap[k] = new object[] { spot.Coll, spot.Index, c == "thin" ? "thin arms for this top" : c == "thinv" ? "thin arms + chest in the V, for this top" : c == "thinw" ? "hands + wrist, for this top" : c == "thinwv" ? "hands + wrist + neck and chest in the V, for this top" : c == "thinf" ? "thin arms + body, covered skin pushed in, for this top" : c == "body" ? Body.Women ? "whole body, covered skin pushed in, for this top" : "custom torso, covered skin pushed in, for this top" : c == "gen" ? "skin this top shows" : names.GetValueOrDefault(c, c) };
            }
            var torsoColls = torsos.Slots.Names.Where(n => torsos.Slots.Size(n) > 0).ToList();
            torsos.KeepOld(hash => File.Exists(Made(hash)));
            Prog.Left("export", torsoColls.SelectMany(coll => Enumerable.Range(0, torsos.Slots.Size(coll)).Select(i => torsos.At(new(coll, i))))
                .Where(x => x.hash != null && !File.Exists(Made(x.hash)) && !File.Exists(Path.ChangeExtension(x.mesh, ".ydd"))).Select(x => x.hash).Distinct().Count());
            var calm = new Lazy<List<Pose>>(() => Skel.Load(Paths.Yft(G)).FromGameCapture(C.PosesCalm).poses);
            var full = new Lazy<MeshBin>(() => FitArm.Joined(Studio.LoadYdd(Base("uppr", 15), null)));
            string Sleeved(string hash, FitSlots.Spot spot)
            {
                if (!worn.TryGetValue(spot, out var tops)) return Made(hash);
                var solid = tops.Select(SolidBeside).ToList();
                var id = string.Join("|", tops.Concat(solid.Except(tops)).Select(f => Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(f)))).Prepend($"{SleeveCut.Version}|{hash}"));
                var cut = Path.Combine(W, "export", "torso", "cut", Convert.ToHexString(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(id))) + ".ydd");
                if (File.Exists(cut)) { Prog.Skip("sleeve"); return cut; }
                Directory.CreateDirectory(Path.GetDirectoryName(cut)); Prog.Start("sleeve");
                SleeveCut.Make(Made(hash), cut, tops.Select(MeshBin.Load), calm.Value, full.Value, solid.Select(MeshBin.Load).ToList()); Prog.Done("sleeve");
                return cut;
            }
            Prog.Left("sleeve", worn.Count);
            foreach (var coll in torsoColls)
            {
                string tb = $"{ped}_{coll}"; int cnt = torsos.Slots.Size(coll);
                for (int i = 0; i < cnt; i++)
                {
                    var o = Path.Combine(tstream, $"{tb}^uppr_{i:000}_r.ydd");
                    var (hash, bin) = torsos.At(new(coll, i));
                    if (hash == null) SafeFile.WriteAllBytes(o, EmptyModel.Ydd($"uppr_{i:000}"));
                    else
                    {
                        var made = Made(hash);
                        if (!File.Exists(made))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(made));
                            if (File.Exists(Path.ChangeExtension(bin, ".ydd"))) SafeFile.Copy(Path.ChangeExtension(bin, ".ydd"), made, true);
                            else { Prog.Start("export"); Self($"export_torso_{coll}_{i}", null, "yddexport", Base("uppr", 15), bin, made); Prog.Done("export"); }
                            if (File.Exists(bin + ".tex")) SafeFile.Copy(File.ReadAllText(bin + ".tex"), made + ".ytd", true);
                        }
                        if (File.Exists(made)) SafeFile.Copy(Sleeved(hash, new(coll, i)), o, true);
                        if (!File.Exists(o) || new FileInfo(o).Length == 0) throw new Exception($"torso drawable {i} of {coll} was not written ({bin})");
                    }
                    SafeFile.Copy(hash != null && File.Exists(Made(hash) + ".ytd") ? Made(hash) + ".ytd" : Path.Combine(C.Textures, "arm.ytd"), Path.Combine(tstream, $"{tb}^uppr_diff_{i:000}_a_whi.ytd"), true);
                }
                SafeFile.WriteAllBytes(Path.Combine(tstream, $"{tb}.ymt"), YmtOf(coll, 3, 'r', "whi", Enumerable.Repeat(1, cnt).ToArray()));
            }
            Resource(tres, ped, torsoColls);
            if (!string.IsNullOrEmpty(C.Layout))
            {
                var fit = new FitPart(); fit.Take(shirts.Part()); fit.Take(torsos.Slots.Part());
                new Layout { Fit = fit }.Save(Path.Combine(C.Out, "layout.json"));
            }
            if (!string.IsNullOrEmpty(C.Shaped)) ShapeEdit.Placed(C.Shaped, G, shapes);
            var jo = new JsonSerializerOptions { WriteIndented = false };
            SafeFile.WriteAllText(Path.Combine(C.Out, "shirt_map.json"), JsonSerializer.Serialize(shirtMap, jo));
            SafeFile.WriteAllText(Path.Combine(C.Out, "shirt_torso.json"), JsonSerializer.Serialize(torsoMap, jo));
            SafeFile.WriteAllText(Path.Combine(C.Out, "arm_map.json"), JsonSerializer.Serialize(armMap, jo));
            var match = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(C.Out).TrimEnd('\\', '/')), $"match_{G}.json");
            SafeFile.WriteAllText(match + ".tmp", MatchFile.Json(MatchFile.Node(shirtMap), MatchFile.Node(torsoMap), MatchFile.Node(armMap), Empty));
            File.Move(match + ".tmp", match, true);
            Log($"export: {nShirts} shirts ({Optional.Count(keys.Contains)} tops with an optional T-shirt only) in {string.Join(", ", shirtColls)}; {torsos.Count} torsos in {string.Join(", ", torsoColls)} ({torsos.Count - fixedOnes.Count} generated)");
        }

        static string TopId(string key) { var p = key.Split(':'); return $"{p[0]}:{p[1]}:11:{p[2]}"; }

        static Dictionary<string, Contents> TopContents(IEnumerable<string> keys)
        {
            var wanted = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var tops = Catalog.Tops(G).Where(t => t.Custom && t.File != null && wanted.Contains(t.Key)).ToList();
            var found = new System.Collections.Concurrent.ConcurrentDictionary<string, Contents>();
            Nd.ParallelFor(tops.Count, i =>
            {
                var name = Path.GetFileName(tops[i].File);
                var colours = Directory.EnumerateFiles(Path.GetDirectoryName(tops[i].File), $"{name[..(name.IndexOf('^') + 1)]}jbib_diff_{tops[i].Local:000}_*.ytd").OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
                found[tops[i].Key] = Classify.ContentsOf(colours.Prepend(tops[i].File), G);
            });
            return found.ToDictionary(x => x.Key, x => x.Value);
        }

        static byte[] YmtOf(string coll, int component, char lod, string race, int[] colours) => YmtWriter.Collection(C.YmtTemplate, coll, (component, colours, lod, race));

        /// <summary>Shop meta per collection and the fxmanifest of a clothing resource.</summary>
        static void Resource(string dir, string ped, List<string> colls)
        {
            foreach (var coll in colls)
                SafeFile.WriteAllText(Path.Combine(dir, $"{ped}_{coll}.meta"),
$@"<?xml version=""1.0"" encoding=""UTF-8""?>
<ShopPedApparel>
    <pedName>{ped}</pedName>
    <dlcName>{coll}</dlcName>
    <fullDlcName>{ped}_{coll}</fullDlcName>
    <eCharacter>SCR_CHAR_MULTIPLAYER</eCharacter>
    <creatureMetaData></creatureMetaData>
    <pedOutfits>
    </pedOutfits>
    <pedComponents>
    </pedComponents>
    <pedProps>
    </pedProps>
</ShopPedApparel>
");
            var metas = colls.Select(c => $"{ped}_{c}.meta").ToList();
            SafeFile.WriteAllText(Path.Combine(dir, "fxmanifest.lua"),
                "fx_version 'cerulean'\ngame 'gta5'\n-- Generated by ArmFit. Load after every other clothing pack so no existing number moves.\n" +
                "files {\n" + string.Concat(metas.Select(m => $"  '{m}',\n")) + "}\n" +
                string.Concat(metas.Select(m => $"data_file 'SHOP_PED_APPAREL_META_FILE' '{m}'\n")));
        }
    }
}
