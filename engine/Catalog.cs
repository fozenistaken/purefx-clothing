using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArmFit
{
    sealed class TopRec
    {
        public char G; public string Coll; public int Local; public int Global;
        public int? RockArm; public int? Forced8; public string ForcedNote;
        public string File; public string ForcedFile; public bool Custom;
        public string Key => $"{G}:{(Coll == "" ? "base" : Coll)}:{Local}";
    }

    static class Catalog
    {
        public static readonly string Bundle = Environment.GetEnvironmentVariable("ARMFIT_BUNDLE") ?? DataFolder.Of("bundle");
        static readonly string[] CustomPrefixes = Environment.GetEnvironmentVariable("ARMFIT_PREFIXES")?.Split(',') ?? Array.Empty<string>();
        // pack collections: from `extract` (bundle/custom_<g>.txt, the collections the user's packs bring); without
        // those lists, the prefixes in ARMFIT_PREFIXES
        static HashSet<string> customColls;
        static HashSet<string> CustomColls
        {
            get
            {
                if (customColls != null) return customColls;
                customColls = new(StringComparer.OrdinalIgnoreCase);
                foreach (var g in new[] { "m", "f" })
                {
                    var f = Path.Combine(Bundle, $"custom_{g}.txt");
                    if (File.Exists(f)) foreach (var l in File.ReadAllLines(f)) if (l.Trim().Length > 0) customColls.Add(l.Trim());
                }
                return customColls;
            }
        }
        public static bool IsCustom(string coll) => CustomColls.Count > 0 ? CustomColls.Contains(coll) : CustomPrefixes.Any(p => coll.StartsWith(p, StringComparison.OrdinalIgnoreCase));

        static Dictionary<string, List<string>> customIndex;
        static List<string> packRoots;
        static List<string> PackRoots
        {
            get
            {
                if (packRoots != null) return packRoots;
                var roots = new List<string>();
                if (Directory.Exists(Path.Combine(Bundle, "custom_ydd"))) roots.Add(Path.Combine(Bundle, "custom_ydd"));
                var pl = Path.Combine(Bundle, "packs.txt");
                if (File.Exists(pl)) roots.AddRange(File.ReadAllLines(pl).Where(Directory.Exists));
                return packRoots = roots;
            }
        }

        public static ILookup<string, string> TorsoTextures(char g) => PackRoots.SelectMany(r => Directory.EnumerateFiles(r, $"{Paths.Ped(g)}_*^uppr_diff_*_a_*.ytd", SearchOption.AllDirectories))
            .ToLookup(f => { var n = Path.GetFileName(f); int at = n.IndexOf('^'); return n[..(at + 1)] + n[(at + 1)..].Split('_')[2]; }, StringComparer.OrdinalIgnoreCase);
        static List<string> CustomFiles(string ped, string coll, string comp, int local)
        {
            if (customIndex == null)
            {
                customIndex = new(StringComparer.OrdinalIgnoreCase);
                // the pack models: copied into bundle/custom_ydd, or read where the packs are (bundle/packs.txt
                // from `extract`)
                foreach (var f in PackRoots.SelectMany(r => Directory.EnumerateFiles(r, "*.ydd", SearchOption.AllDirectories)))
                {
                    var m = Regex.Match(Path.GetFileName(f), @"^(.+)\^(\w{4})_(\d{3})_");
                    if (!m.Success) continue;
                    var key = $"{m.Groups[1].Value}|{m.Groups[2].Value}|{int.Parse(m.Groups[3].Value)}";
                    if (!customIndex.TryGetValue(key, out var l)) customIndex[key] = l = new();
                    l.Add(f);
                }
            }
            return customIndex.TryGetValue($"{ped}_{coll}|{comp}|{local}", out var r) ? r : new();
        }

        public static IEnumerable<(string coll, int index, string file)> PackTorsos(char g)
        {
            CustomFiles(Paths.Ped(g), "", "uppr", 0);
            string head = Paths.Ped(g) + "_";
            return customIndex.Where(x => x.Key.StartsWith(head, StringComparison.OrdinalIgnoreCase) && x.Key.Contains("|uppr|"))
                .Select(x => { var p = x.Key.Split('|'); return (p[0][head.Length..], int.Parse(p[2]), x.Value.OrderByDescending(f => new FileInfo(f).Length).First()); })
                .OrderBy(x => x.Item1, StringComparer.Ordinal).ThenBy(x => x.Item2);
        }

        public static string Resolve(char g, string coll, string comp, int local)
        {
            List<string> hits;
            if (IsCustom(coll)) hits = CustomFiles(Paths.Ped(g), coll, comp, local);
            else
            {
                string folder = coll == "" ? "base" : $"{Paths.Ped(g)}_{coll.ToLowerInvariant()}";
                string dir = Path.Combine(Paths.Rock, Paths.Gender(g), folder);
                hits = Directory.Exists(dir) ? Directory.GetFiles(dir, $"{comp}_{local:000}_*.ydd").ToList() : new();
            }
            // The game draws the main drawable (<comp>_<nnn>_<u|r>.ydd). Files with a number after it (_1, _2) are alternates
            // that the game swaps in only for certain outfit combinations (pedalternatevariations), never when the top is set
            // alone. Newer packs ship a 4-point placeholder as the main drawable of such alternate-only tops: setting that top
            // in game draws nothing new (the previous top stays on the ped), so it is not a top. ARMFIT_ALTBIGGEST=1 takes the biggest file instead.
            if (!IsCustom(coll) && Environment.GetEnvironmentVariable("ARMFIT_ALTBIGGEST") != "1")
            {
                var main = hits.FirstOrDefault(f => Regex.IsMatch(Path.GetFileName(f), $@"^{comp}_{local:000}_[a-z]\.ydd$", RegexOptions.IgnoreCase));
                return main != null && new FileInfo(main).Length >= 2000 ? main : null;
            }
            return hits.OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
        }

        static Dictionary<string, (string coll, int local)> forced;
        static Dictionary<string, (string coll, int local)> Forced => forced ??= File.ReadAllLines(Environment.GetEnvironmentVariable("ARMFIT_FORCED") ?? DataFolder.Of("forced_game.txt"))
            .Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('|'))
            .ToDictionary(p => $"{p[0]}|{p[1]}|{p[2]}", p => (p[3], int.Parse(p[4])));

        public static List<TopRec> Tops(char g)
        {
            using var scan = JsonDocument.Parse(File.ReadAllText(Path.Combine(Bundle, "scan", $"scan_{g}.json")));
            using var under = JsonDocument.Parse(File.ReadAllText(Path.Combine(Bundle, "scan", $"under_{g}.json")));
            var ud = under.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("d").GetInt32(), x => (coll: x.GetProperty("coll").GetString(), local: x.GetProperty("localIndex").GetInt32()));
            int rockMaxUnder = ud.Where(kv => !IsCustom(kv.Value.coll)).Max(kv => kv.Key);
            var list = new List<TopRec>();
            foreach (var t in scan.RootElement.GetProperty("tops").EnumerateArray())
            {
                var r = new TopRec { G = g, Coll = t.GetProperty("coll").GetString(), Local = t.GetProperty("localIndex").GetInt32(), Global = t.GetProperty("top").GetInt32() };
                r.Custom = IsCustom(r.Coll);
                if (t.TryGetProperty("arm", out var arm)) r.RockArm = arm.GetInt32();
                // forced undershirts come from the in-game reading (forced_game.txt), not the scan's enum numbers
                if (Forced.TryGetValue($"{g}|{r.Coll}|{r.Local}", out var fu))
                {
                    r.ForcedFile = Resolve(g, fu.coll, "accs", fu.local);
                    r.ForcedNote = $"{(fu.coll == "" ? "base" : fu.coll)}:{fu.local}";
                }
                r.File = Resolve(g, r.Coll, "jbib", r.Local);
                list.Add(r);
            }
            return list;
        }
    }
}
