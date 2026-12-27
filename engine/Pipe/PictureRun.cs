using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArmFit.Pipe
{
    /// <summary>`purefx-engine pictures &lt;pictures.json&gt; [--force]`: a studio picture of every clothing item in every colour.
    /// Pictures already there are kept (a stopped run continues where it was) unless --force.
    /// Writes &lt;out&gt;/&lt;m|f&gt;/&lt;collection&gt;/&lt;comp&gt;_&lt;nnn&gt;_&lt;colour&gt;.webp, &lt;out&gt;/pictures.json (one entry per
    /// picture), &lt;out&gt;/picture_flags.json (items with no picture and pictures worth a look) and progress.json.</summary>
    public static class PictureRun
    {
        public sealed class Config
        {
            public string Gender { get; set; } = "m";
            public string Gta { get; set; }                  // GTA V folder: mannequin parts, and the game's own clothing when Vanilla
            public List<string> Packs { get; set; } = new(); // pack folders (FiveM resources or their stream folders)
            public bool Vanilla { get; set; }                // also every item of the game itself
            public bool Gloves { get; set; }                 // the packs are shirt resources: only their glove layers (decals slot), listed in glove_pictures_<g>.json
            public int GameBuild { get; set; }               // FiveM game build (sv_enforceGameBuild) the game items are for; 0 = the installed game
            public string Poses { get; set; }                // game-captured calm poses (the "idle" pose is used)
            public string Out { get; set; }
            public int Size { get; set; } = 512;             // picture width and height in pixels
            public int Ssaa { get; set; } = 3;               // samples per pixel along each axis (3 = 9 samples)
            public int Quality { get; set; } = 100;          // WebP quality; 100 = lossless
            public string Colours { get; set; } = "all";     // all | first
            public List<string> Kinds { get; set; }          // component prefixes to photograph (null = all known kinds)
            public string Only { get; set; }                 // regex on the item key (m:coll:comp:index)
            public double Load { get; set; } = 0.7;
            public Dictionary<string, string> Mannequin { get; set; }   // part -> file in the game's base ped folder
            public List<string> Pick { get; set; }           // only these colours: "<item key>:<letter>"; the run then leaves the step's lists and progress alone
        }

        static readonly Dictionary<char, Dictionary<string, string>> DefaultMannequin = new()
        {
            ['m'] = new() { ["head"] = "head_000_r.ydd", ["teeth"] = "teef_000_u.ydd", ["torso"] = "uppr_015_r.ydd", ["legs"] = "lowr_014_r.ydd", ["shorts"] = "lowr_012_r.ydd" },
            ['f'] = new() { ["head"] = "head_000_r.ydd", ["teeth"] = "teef_000_u.ydd", ["torso"] = "uppr_015_r.ydd", ["legs"] = "lowr_015_r.ydd", ["shorts"] = "lowr_014_r.ydd" },
        };

        public static Pose PoseOf(Skel sk, string poses, string name) =>
            sk.FromGameCapture(poses).poses.FirstOrDefault(p => p.Name == name) ?? throw new Exception($"no '{name}' pose in {poses}");

        /// <summary>The photographer with its mannequin. Mannequin parts: "file" in the base ped folder or "folder/file"
        /// anywhere in the game; a part's own colour texture: lowr_014_r.ydd -> lowr_diff_014_a_whi.ytd (or _uni).</summary>
        public static Pictures Taker(char g, Skel sk, Pose pose, Func<string, string, (byte[] data, CodeWalker.GameFiles.RpfFileEntry e)> load, Dictionary<string, string> mannequin = null)
        {
            string ped = Paths.Ped(g);
            var man = mannequin ?? DefaultMannequin[g];
            (string folder, string file) Where(string p)
            {
                if (!man.TryGetValue(p, out var f) || f == null) return (null, null);
                int sl = f.LastIndexOf('/'); return sl < 0 ? (ped, f) : (f[..sl], f[(sl + 1)..]);
            }
            Tex PartTex(string p)
            {
                var (fo, f) = Where(p); if (f == null || f.Length < 8) return null;
                foreach (var race in new[] { "whi", "uni" })
                {
                    var (d, e) = load(fo, $"{f[..4]}_diff_{f.Substring(5, 3)}_a_{race}.ytd");
                    if (d != null) return Pictures.LoadYtd(d, e);
                }
                return null;
            }
            return new Pictures(sk, pose, p => { var (fo, f) = Where(p); return f == null ? (null, null) : load(fo, f); }, PartTex);
        }

        public static int Run(string[] args)
        {
            var opt = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), opt);
            bool force = args.Contains("--force");
            Throttle.Set(C.Load);
            char g = char.ToLowerInvariant(C.Gender[0]);
            if (C.Out == null) throw new Exception("config: out (output folder) is missing");
            Directory.CreateDirectory(C.Out);
            var progDir = C.Pick != null ? Path.Combine(C.Out, "_pick") : C.Out;
            Directory.CreateDirectory(progDir);
            var prog = new Progress(progDir);
            prog.Stage("loading");

            GameFiles game = C.Gta != null ? GameFiles.Open(C.Gta) : null;
            if (game == null) throw new Exception("config: gta (the GTA V folder) is needed for the mannequin");
            var sk = Skel.Load(Paths.Yft(g));
            var taker = Taker(g, sk, PoseOf(sk, C.Poses, "idle"), game.Load, C.Mannequin);

            var items = new List<ItemRef>();
            if (C.GameBuild > 0) { var (b, name) = game.SetBuild(C.GameBuild); Console.WriteLine($"game as on build {b} ({name})"); }
            var orderNotes = new List<string>();
            // pack items are numbered after the game's own on this build, in the order the packs are listed (= ensure order)
            if (C.Packs.Count > 0) items.AddRange(Pictures.FromFolders(C.Packs, g, Pictures.GameCounts(game, g), orderNotes));
            if (C.Vanilla)
            {
                var own = Pictures.FromGame(game, g);
                foreach (var i in own) Placeholders.Drop(i);
                items.AddRange(own);
            }
            if (C.Gloves) items = items.Where(i => i.Comp == "decl").ToList();
            var only = C.Only == null ? null : new System.Text.RegularExpressions.Regex(C.Only, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var flags = new List<Dictionary<string, string>>();
            void Flag(string key, string reason, bool skipped) => flags.Add(new() { ["key"] = key, ["reason"] = reason, ["result"] = skipped ? "no picture" : "note" });
            foreach (var n in orderNotes) Flag("*", n, false);
            items = items.Where(i => (C.Kinds == null || C.Kinds.Contains(i.Comp)) && (only == null || only.IsMatch(i.Key))).ToList();
            // arms come with tops (only asked for as gloves: kinds ["uppr"]); faces are not clothing
            items = items.Where(i => (i.Comp != "uppr" || C.Kinds?.Contains("uppr") == true) && i.Comp != "head").ToList();
            foreach (var i in items.Where(i => !Pictures.Kinds.ContainsKey(i.Comp))) Flag(i.Key, $"no picture setup for '{i.Comp}' items yet", true);
            items = items.Where(i => Pictures.Kinds.ContainsKey(i.Comp)).ToList();
            if (C.Pick != null)
            {
                var want = C.Pick.Where(p => p.LastIndexOf(':') > 0).ToLookup(p => p[..p.LastIndexOf(':')], p => p[(p.LastIndexOf(':') + 1)..], StringComparer.OrdinalIgnoreCase);
                items = items.Where(i => want.Contains(i.Key)).ToList();
                foreach (var i in items) i.Colours = i.Colours.Where(c => want[i.Key].Contains(c.letter, StringComparer.OrdinalIgnoreCase)).ToList();
            }
            else if (C.Colours == "first") foreach (var i in items) if (i.Colours.Count > 1) i.Colours.RemoveRange(1, i.Colours.Count - 1);
            Console.WriteLine($"pictures: {items.Count} items, {items.Sum(i => i.Colours.Count)} colours");

            var shot = new Shot { Size = C.Size, Ssaa = C.Ssaa };
            string File_(ItemRef it, string letter) => Path.Combine(C.Out, it.Gender.ToString(), it.Coll, $"{it.Comp}_{it.Index:000}_{letter}.webp");
            var manifest = new List<object>();
            prog.Plan("picture", items.Sum(i => i.Colours.Count));
            prog.Stage("pictures");
            foreach (var it in items)
            {
                var todo = force ? it.Colours : it.Colours.Where(c => !File.Exists(File_(it, c.letter))).ToList();
                foreach (var c in it.Colours.Except(todo)) { prog.Skip("picture"); manifest.Add(Entry(it, c.letter)); }
                if (todo.Count == 0) continue;
                var job = new ItemRef { Gender = it.Gender, Coll = it.Coll, Comp = it.Comp, Index = it.Index, Ydd = it.Ydd, Colours = todo };
                prog.Start("picture");
                Pictures.Result res;
                try { res = taker.Take(job, shot, C.Gloves ? Pictures.GloveLayer : null); }
                catch (Exception e) { res = new Pictures.Result { Skipped = "failed: " + e.Message }; }
                if (res.Skipped != null) { Flag(it.Key, res.Skipped, true); prog.Done("picture", todo.Count); continue; }
                foreach (var n in res.Notes) Flag(it.Key, n, false);
                foreach (var (letter, px) in res.Pictures)
                {
                    Studio.SaveWebp(File_(it, letter), px, C.Size, C.Size, C.Quality);
                    manifest.Add(Entry(it, letter));
                    prog.Done("picture");
                }
                if (res.Pictures.Count < todo.Count) prog.Done("picture", todo.Count - res.Pictures.Count);
                Throttle.Pace();
            }
            object Entry(ItemRef it, string letter) => new
            {
                key = it.Key, gender = it.Gender.ToString(), collection = it.Coll, component = it.Comp, drawable = it.Index, global = it.Global, pack = it.Pack,
                colour = letter, texture = letter[0] - 'a', file = Path.GetRelativePath(C.Out, File_(it, letter)).Replace('\\', '/'),
            };
            var jo = new JsonSerializerOptions { WriteIndented = true };
            if (C.Pick == null)
            {
                SafeFile.WriteAllText(Path.Combine(C.Out, C.Gloves ? $"glove_pictures_{g}.json" : "pictures.json"), JsonSerializer.Serialize(manifest, jo));
                SafeFile.WriteAllText(Path.Combine(C.Out, C.Gloves ? $"glove_picture_flags_{g}.json" : "picture_flags.json"), JsonSerializer.Serialize(flags, jo));
            }
            prog.Stage("done");
            Console.WriteLine($"pictures: {manifest.Count} pictures, {flags.Count(f => f["result"] == "no picture")} items without a picture, {flags.Count(f => f["result"] == "note")} notes");
            return 0;
        }
    }
}
