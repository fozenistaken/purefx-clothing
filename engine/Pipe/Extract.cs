using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>
    /// `purefx-engine extract &lt;extract.json&gt;`: everything the shirts-and-arms pipeline (`run`) reads, made from the
    /// user's own GTA V install and clothing packs (nothing of Rockstar ships with the app). Writes one data folder:
    ///   rock/&lt;male|female&gt;/base|&lt;ped folder&gt;/  the game's arms, tops and undershirts (uppr, jbib, accs), as the game
    ///                                          loads them on the chosen build, plus the ped skeleton (.yft)
    ///   parts/&lt;ped&gt;/                          the base head, legs and feet the fitting stands the tops on
    ///   bundle/scan/scan_&lt;g&gt;.json, under_&lt;g&gt;.json  every top and undershirt with the drawable number scripts use
    ///                                          (game items first, then the packs in server order)
    ///   bundle/packs.txt, custom_&lt;g&gt;.txt       the pack folders and their collections (the "custom" tops)
    ///   tex_&lt;g&gt;/                              shirt textures (Rockstar's T-shirt and button-up, white and black), the
    ///                                          arm skin, and a collection template (.ymt) from the first pack
    ///   forced_game.txt                        Rockstar tops with a forced undershirt (shipped list, read in game)
    ///   anims/move_jump.ycd                    the game's jump, for the arm check's jump frames (the other poses are
    ///                                          captured ones)
    /// Then `run` takes { "data": "&lt;this folder&gt;", "textures": "&lt;data&gt;/tex_&lt;g&gt;", "ymtTemplate": ".../template.ymt" }.
    /// </summary>
    public static class Extract
    {
        public sealed class Config
        {
            public string Gta { get; set; }
            public List<string> Packs { get; set; } = new();
            public int GameBuild { get; set; }
            public string Genders { get; set; } = "mf";
            public string Out { get; set; }
            public string Forced { get; set; }     // forced_game.txt shipped with the app (optional)
            public double? Load { get; set; }
        }

        static readonly Regex Clothing = new(@"^(uppr|jbib|accs)_\d{3}_[a-z](_\d+)?\.ydd$", RegexOptions.IgnoreCase);

        internal static void Write(string path, byte[] data, RpfFileEntry e)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var raw = e is RpfResourceFileEntry re ? ResourceBuilder.AddResourceHeader(re, ResourceBuilder.Compress(data)) : data;
            SafeFile.WriteAllBytes(path, raw);
        }

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (C.Load is double load) Throttle.Set(load);
            if (string.IsNullOrEmpty(C.Gta) || string.IsNullOrEmpty(C.Out)) throw new Exception("extract: gta and out are needed");
            var sw = Stopwatch.StartNew();
            Directory.CreateDirectory(C.Out);
            Console.WriteLine("progress: reading 0%");
            var game = GameFiles.Open(C.Gta);
            if (C.GameBuild > 0) { var (b, name) = game.SetBuild(C.GameBuild); Console.WriteLine($"game build {b} ({name})"); }
            var packs = (C.Packs ?? new()).Where(Directory.Exists).ToList();
            SafeFile.WriteAllLines(Path.Combine(C.Out, "bundle", "packs.txt").Also(p => Directory.CreateDirectory(Path.GetDirectoryName(p))), packs);
            Directory.CreateDirectory(Path.Combine(C.Out, "anims"));
            var (jump, je) = game.FindByName("move_jump.ycd");
            if (jump != null) Write(Path.Combine(C.Out, "anims", "move_jump.ycd"), jump, je);
            var genders = (C.Genders ?? "mf").Where(c => c == 'm' || c == 'f').Distinct().ToList();
            int gi = 0;
            foreach (var g in genders)
            {
                string ped = Paths.Ped(g), gen = Paths.Gender(g);
                // 1. the game's arms, tops and undershirts
                var folders = game.Folders().Where(f => (f == ped || f.StartsWith(ped + "_")) && f != ped + "_p" && !f.StartsWith(ped + "_p_")).OrderBy(f => f).ToList();
                int nFiles = 0, fi = 0; var looked = Path.Combine(C.Out, "rock", gen, "see-through.v"); bool look = !File.Exists(looked) || File.ReadAllText(looked) != SeeThrough.Version;
                // the colours of a top whose shader can leave cloth out: the fit reads from them where skin shows through
                void Colours(string folder, string dir, string top)
                {
                    if (!top.StartsWith("jbib_", StringComparison.OrdinalIgnoreCase) || !Studio.LoadYdd(Archives.PathIn(dir, top), null).Any(x => x.AlphaShader && x.UsesVariant)) return;
                    foreach (var t in game.Files(folder).Where(t => t.StartsWith($"jbib_diff_{top.Split('_')[1]}_", StringComparison.OrdinalIgnoreCase) && t.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)))
                    { var to = Archives.PathIn(dir, t); if (!File.Exists(to) && game.Load(folder, t) is { data: not null } x) Write(to, x.data, x.entry); }
                }
                foreach (var folder in folders)
                {
                    string dir = Archives.PathIn(Path.Combine(C.Out, "rock", gen), folder == ped ? "base" : folder);
                    foreach (var f in game.Files(folder).Where(f => Clothing.IsMatch(f)))
                    {
                        string to = Archives.PathIn(dir, f);
                        bool there = File.Exists(to);
                        if (!there) { var (d, e) = game.Load(folder, f); if (d == null) continue; Write(to, d, e); }
                        nFiles++; if (!there || look) Colours(folder, dir, f);
                    }
                    fi++;
                    Console.WriteLine($"progress: game clothing {(gi * 100 + fi * 60 / Math.Max(1, folders.Count)) / genders.Count}%");
                }
                SafeFile.WriteAllText(looked, SeeThrough.Version);
                // the skeleton: not in a clothing folder; the copy the game loads (highest priority)
                var yft = game.FindByName(ped + ".yft");
                if (yft.data != null) Write(Path.Combine(C.Out, "rock", gen, "base", ped + ".yft"), yft.data, yft.entry);
                else throw new Exception($"{ped}.yft not found in the game");
                // 2. base parts
                foreach (var f in new[] { "head_000_r.ydd", "lowr_000_r.ydd", "feet_001_u.ydd", "uppr_000_r.ydd", "uppr_008_r.ydd", "uppr_015_r.ydd" })
                {
                    var (d, e) = game.Load(ped, f); if (d == null) continue;
                    Write(Path.Combine(C.Out, "parts", ped, f), d, e);
                }
                // 3. every top and undershirt with its number: the game's on this build, then the packs in server order
                var items = Pictures.FromGame(game, g);
                if (packs.Count > 0) items.AddRange(Pictures.FromFolders(packs, g, Pictures.GameCounts(game, g)));
                var gameColls = new HashSet<string>(Pictures.FromGame(game, g).Select(i => i.Coll), StringComparer.OrdinalIgnoreCase);
                string Coll(ItemRef i) => i.Coll == "base" ? "" : i.Coll;
                var tops = items.Where(i => i.Comp == "jbib" && i.Global >= 0).OrderBy(i => i.Global)
                    .Select(i => new Dictionary<string, object> { ["coll"] = Coll(i), ["localIndex"] = i.Index, ["top"] = i.Global }).ToList();
                var under = items.Where(i => i.Comp == "accs" && i.Global >= 0).OrderBy(i => i.Global)
                    .Select(i => new Dictionary<string, object> { ["coll"] = Coll(i), ["localIndex"] = i.Index, ["d"] = i.Global, ["textures"] = i.Colours.Count }).ToList();
                var scanDir = Path.Combine(C.Out, "bundle", "scan"); Directory.CreateDirectory(scanDir);
                SafeFile.WriteAllText(Path.Combine(scanDir, $"scan_{g}.json"), JsonSerializer.Serialize(new { tops, arms = Array.Empty<object>() }));
                SafeFile.WriteAllText(Path.Combine(scanDir, $"under_{g}.json"), JsonSerializer.Serialize(under));
                var custom = items.Where(i => !gameColls.Contains(i.Coll)).Select(i => i.Coll).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c).ToList();
                SafeFile.WriteAllLines(Path.Combine(C.Out, "bundle", $"custom_{g}.txt"), custom);
                // 4. shirt textures: Rockstar's T-shirt (top 0) and button-up (top 12), as plain white and black; the arm skin
                var tex = Path.Combine(C.Out, $"tex_{g}"); Directory.CreateDirectory(tex);
                void Shirt(string coll, string top, string letter, string code, ShirtTexture.Print print = null)
                {
                    var src = $"jbib_diff_{top}_{letter}_uni.ytd"; var (d, e) = game.Load(coll.Length > 0 ? $"{ped}_{coll}" : ped, src); if (d == null) { Console.WriteLine($"note: {src} missing, no {code} textures"); return; }
                    var file = Path.Combine(tex, "_" + src); Write(file, d, e);
                    foreach (var colour in new[] { "white", "black" }) ShirtTexture.Make(Path.Combine(tex, $"{code}_{colour}.ytd"), colour == "black", $"purefx_{code}_{colour}", file, print);
                    File.Delete(file);
                }
                var body = BodyFacts.Of(g);
                Shirt(body.TeeColl, body.Tee, body.TeeWhite, "jt");
                Shirt(body.ButtonUpColl, body.ButtonUp, body.ButtonUpWhite, "jb");
                if (body.Crop != null) Shirt(body.CropColl, body.Crop, body.CropWhite, "jc", body.CropPrint);
                { var (d, e) = game.Load(ped, "uppr_diff_015_a_whi.ytd"); if (d != null) Write(Path.Combine(tex, "arm.ytd"), d, e); }
                // the template .ymt: the first pack's collection of this ped (flags the game accepts for new collections)
                var ymt = packs.SelectMany(p => Directory.EnumerateFiles(p, ped + "_*.ymt", SearchOption.AllDirectories)).FirstOrDefault();
                if (ymt != null) SafeFile.Copy(ymt, Path.Combine(tex, "template.ymt"), true);
                else Console.WriteLine($"note: no {ped} .ymt in the packs: point ymtTemplate at one");
                Console.WriteLine($"{g}: {nFiles} game files, {tops.Count} tops ({tops.Count(t => custom.Contains((string)t["coll"], StringComparer.OrdinalIgnoreCase))} from packs), {under.Count} undershirts, {custom.Count} pack collections");
                gi++;
                Console.WriteLine($"progress: game clothing {gi * 100 / genders.Count}%");
            }
            var forced = Path.Combine(C.Out, "forced_game.txt");
            if (!string.IsNullOrEmpty(C.Forced) && File.Exists(C.Forced)) SafeFile.Copy(C.Forced, forced, true);
            else if (!File.Exists(forced)) SafeFile.WriteAllText(forced, "# gender|top collection|top local|undershirt collection|undershirt local\n");
            Console.WriteLine($"extract done: {C.Out} ({sw.Elapsed:mm\\:ss})");
            return 0;
        }

        static T Also<T>(this T x, Action<T> a) { a(x); return x; }
    }
}
