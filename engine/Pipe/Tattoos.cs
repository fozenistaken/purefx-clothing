using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>The list of tattoos and other ped decorations the server's game has, read from the user's own GTA V
    /// install and from add-on folders: every PedDecorationCollection file (multiplayer_overlays.xml, the DLC packs'
    /// &lt;pack&gt;_overlays.xml) gives the decoration names, zones and genders, and shop_tattoo.meta files add the game's text
    /// label and shop cost. Nothing from the game is shipped: the list is made on the server owner's machine.</summary>
    public static class Tattoos
    {
        public sealed class Config
        {
            public string Gta { get; set; }
            public int GameBuild { get; set; }
            public List<string> Folders { get; set; } = new();
            public string Out { get; set; }
        }

        public sealed record Entry(string collection, string name, uint hash, string zone, string type, string gender, string label, int cost);

        static readonly Regex Collection = new(@"^(?<name>[^\\/]*overlays[^\\/]*)\.xml$", RegexOptions.IgnoreCase);
        static readonly Regex Shop = new(@"^shop_tattoo[^\\/]*\.meta$", RegexOptions.IgnoreCase);
        static readonly string[] Skip = { "singleplayer_overlays", "facial_overlays" };
        static readonly Dictionary<string, string> Genders = new(StringComparer.OrdinalIgnoreCase) { ["GENDER_MALE"] = "m", ["GENDER_FEMALE"] = "f", ["GENDER_DONTCARE"] = "" };

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), Views.Json);
            foreach (var f in C.Folders) if (!Directory.Exists(f)) return Views.Missing($"folder not found: {f}");
            Write(C.Gta, C.GameBuild, C.Folders, C.Out);
            Console.WriteLine("done");
            return 0;
        }

        /// <summary>Writes tattoos.json from the game (when <paramref name="gta"/> is set) and the add-on folders.</summary>
        public static void Write(string gta, int build, IEnumerable<string> folders, string outFile)
        {
            var files = new List<(string name, Func<XmlDocument> xml)>();
            if (!string.IsNullOrEmpty(gta)) files.AddRange(FromGame(gta, build));
            foreach (var folder in folders.Where(Directory.Exists))
                foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    if (Collection.IsMatch(Path.GetFileName(f)) || Shop.IsMatch(Path.GetFileName(f))) { var path = f; files.Add((Path.GetFileName(f), () => Load(path))); }
            var list = Read(files, out var notes);
            foreach (var n in notes) Console.WriteLine("note: " + n);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)));
            SafeFile.WriteAllText(outFile, JsonSerializer.Serialize(new { version = 1, build, tattoos = list }));
            Console.WriteLine($"tattoos: {list.Count} decorations ({list.Count(e => e.type == "tattoo")} tattoos) in {list.Select(e => e.collection).Distinct().Count()} collections");
        }

        static XmlDocument Load(string path)
        {
            var d = new XmlDocument();
            d.Load(path);
            return d;
        }

        /// <summary>The copy of each collection and shop file the game loads on this build: per pack the highest priority
        /// (update patches beat the pack), packs of later builds left out.</summary>
        static IEnumerable<(string name, Func<XmlDocument> xml)> FromGame(string gta, int build)
        {
            var g = GameFiles.Open(gta);
            var allowed = build > 0 ? GameBuilds.Packs(g.DlcList, build, g.PackOrder) : null;
            return g.AllFiles()
                .Where(x => (Collection.IsMatch(x.e.Name) || Shop.IsMatch(x.e.Name)) && (allowed == null || x.pack == "base" || allowed(x.pack)))
                .GroupBy(x => (x.pack, x.e.Name.ToLowerInvariant()))
                .Select(grp => grp.OrderByDescending(x => x.prio).First())
                .OrderBy(x => x.prio).ThenBy(x => x.e.Path, StringComparer.OrdinalIgnoreCase)
                .Select(x => (x.e.Name, (Func<XmlDocument>)(() => g.Xml(x.e))))
                .ToList();
        }

        /// <summary>Decorations of every collection file, in file order; shop files add label and cost to the decoration
        /// they name. A name seen again in the same collection replaces the earlier one (a later pack or patch).</summary>
        public static List<Entry> Read(IEnumerable<(string name, Func<XmlDocument> xml)> files, out List<string> notes)
        {
            notes = new();
            var byKey = new Dictionary<(string, string), Entry>();
            var order = new List<(string, string)>();
            var shop = new List<XmlElement>();
            foreach (var (name, xml) in files)
            {
                XmlDocument doc;
                try { doc = xml(); }
                catch (Exception ex) { notes.Add($"{name} cannot be read: {ex.Message}"); continue; }
                if (doc?.DocumentElement == null) { notes.Add($"{name} is empty"); continue; }
                if (Shop.IsMatch(name)) { shop.AddRange(doc.SelectNodes("//TattooShopItems/Item").OfType<XmlElement>()); continue; }
                if (doc.DocumentElement.Name != "PedDecorationCollection") continue;
                string coll = Collection.Match(name).Groups["name"].Value.ToLowerInvariant();
                if (Skip.Contains(coll)) continue;
                foreach (var item in doc.SelectNodes("/PedDecorationCollection/presets/Item").OfType<XmlElement>())
                {
                    string preset = item["nameHash"]?.InnerText.Trim();
                    if (string.IsNullOrEmpty(preset)) continue;
                    string gender = Genders.GetValueOrDefault(item["gender"]?.InnerText.Trim() ?? "", "");
                    string type = (item["type"]?.InnerText.Trim() ?? "").ToLowerInvariant();
                    if (type.StartsWith("type_")) type = type[5..];
                    var e = new Entry(coll, preset, JenkHash.GenHash(preset.ToLowerInvariant()), item["zone"]?.InnerText.Trim() ?? "", type, gender, null, 0);
                    var key = (coll, preset.ToLowerInvariant());
                    if (!byKey.ContainsKey(key)) order.Add(key);
                    byKey[key] = e;
                }
            }
            foreach (var s in shop)
            {
                string coll = s["collection"]?.InnerText.Trim().ToLowerInvariant(), preset = s["preset"]?.InnerText.Trim().ToLowerInvariant();
                if (coll == null || preset == null || !byKey.TryGetValue((coll, preset), out var e)) continue;
                int.TryParse(s["cost"]?.GetAttribute("value"), out int cost);
                byKey[(coll, preset)] = e with { label = s["textLabel"]?.InnerText.Trim() is { Length: > 0 } l ? l : e.label, cost = cost };
            }
            return order.Select(k => byKey[k]).ToList();
        }
    }
}
