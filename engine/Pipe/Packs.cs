using System.Text.RegularExpressions;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>One clothing collection of a pack: its shop meta, its .ymt (drawables, colours, props) and its streamed
    /// files. Components are keyed by file prefix (jbib, lowr, ...) and props by slot (p_head, p_eyes, ...).</summary>
    public sealed class Collection
    {
        public string Resource, Ped, Name;           // Name = dlcName (the collection name scripts use)
        public string MetaPath, YmtPath;
        public XmlDocument Ymt;                       // CodeWalker XML of the .ymt
        public XmlDocument Meta;                      // the shop meta
        /// <summary>prefix -> drawable count (from the .ymt)</summary>
        public Dictionary<string, int> Drawables = new();
        /// <summary>prefix -> colours per drawable</summary>
        public Dictionary<string, int[]> Colours = new();
        /// <summary>prop slot -> prop count (from the .ymt)</summary>
        public Dictionary<string, int> Props = new();
        /// <summary>prop slot -> colours per prop (the anchor's texture count list)</summary>
        public Dictionary<string, int[]> PropColours = new();
        public List<string> Files = new();            // streamed files of this collection (components and props)
        public string Full => $"{Ped}_{Name}";
        /// <summary>Unique key: a male and a female collection may share a name.</summary>
        public string Key => $"{Ped}|{Name}".ToLowerInvariant();
        public static string KeyOf(string ped, string name) => $"{ped}|{name}".ToLowerInvariant();
        public string PropFull => $"{Ped}_p_{Name}";
    }

    /// <summary>A FiveM resource as read for optimising: its collections and the data files that refer to them.</summary>
    public sealed class PackResource
    {
        public string Dir, Name;
        public List<Collection> Collections = new();
        public List<string> Alternates = new();       // ALTERNATE_VARIATIONS_FILE paths
        public List<string> FirstPerson = new();      // PED_FIRST_PERSON_ALTERNATE_DATA paths
        public List<string> OtherData = new();        // other data_file lines (not carried over)
        public List<string> OtherFiles = new();       // streamed files that belong to no collection
        public bool HasScripts;
        public List<string> Parts = new();            // folders of its `<name>_partN` resources, in number order
        /// <summary>Its files and its parts' files, each with its path inside the resource. A part's own manifest is left
        /// out: making parts writes a new one.</summary>
        public IEnumerable<(string file, string inside)> Files() => Packs.FilesOf(Dir).Select(f => (f, Path.GetRelativePath(Dir, f)))
            .Concat(Parts.SelectMany(p => Packs.FilesOf(p).Select(f => (f, inside: Path.GetRelativePath(p, f))).Where(x => !Packs.IsManifest(x.inside)))).DistinctBy(x => x.Item2, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Reads clothing packs (FiveM resources) and checks them.</summary>
    public static class Packs
    {
        // GTA component ids and prop anchors by file prefix
        public static readonly string[] CompPrefix = { "head", "berd", "hair", "uppr", "lowr", "hand", "feet", "teef", "accs", "task", "decl", "jbib" };
        public static readonly Dictionary<string, string> AnchorOfProp = new()
        {
            ["p_head"] = "ANCHOR_HEAD", ["p_eyes"] = "ANCHOR_EYES", ["p_ears"] = "ANCHOR_EARS", ["p_mouth"] = "ANCHOR_MOUTH",
            ["p_lhand"] = "ANCHOR_LEFT_HAND", ["p_rhand"] = "ANCHOR_RIGHT_HAND", ["p_lwrist"] = "ANCHOR_LEFT_WRIST", ["p_rwrist"] = "ANCHOR_RIGHT_WRIST",
            ["p_hip"] = "ANCHOR_HIP", ["p_lfoot"] = "ANCHOR_LEFT_FOOT", ["p_rfoot"] = "ANCHOR_RIGHT_FOOT", ["p_ph_l_hand"] = "ANCHOR_PH_L_HAND", ["p_ph_r_hand"] = "ANCHOR_PH_R_HAND",
        };
        public static string PropOfAnchor(string anchor) => AnchorOfProp.FirstOrDefault(kv => kv.Value == anchor).Key;

        static readonly Regex DataFile = new(@"data_file\s*\(?\s*['""]([A-Z_]+)['""]\s*,?\s*['""]([^'""]+)['""]", RegexOptions.IgnoreCase);

        /// <summary>Resources in the given folders, in order (a folder holding several resources: by name).</summary>
        public static List<PackResource> Read(IEnumerable<string> folders, Action<string, string> flag)
        {
            var list = new List<PackResource>();
            foreach (var folder in folders)
            {
                if (!Directory.Exists(folder)) { flag(folder, "folder not found"); continue; }
                var mans = Directory.EnumerateFiles(folder, "fxmanifest.lua", SearchOption.AllDirectories)
                    .Concat(Directory.EnumerateFiles(folder, "__resource.lua", SearchOption.AllDirectories))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                if (mans.Count == 0) { flag(folder, "no fxmanifest.lua: not a FiveM resource, left out"); continue; }
                if (mans.Count > 1) flag(folder, $"holds {mans.Count} resources: taken in name order (list them one by one in the server's ensure order)");
                foreach (var man in mans) list.Add(ReadResource(man, flag));
            }
            // parcels: `<pack>_partN` resources stream more files of `<pack>`'s collections (no metas of their own); their
            // files join those collections, and the part is no resource of its own here
            foreach (var part in list.Where(x => Parcel.PartName(x.Name) != null).OrderBy(x => Parcel.PartName(x.Name).Value.number).ToList())
            {
                var main = list.FirstOrDefault(x => x.Name.Equals(Parcel.PartName(part.Name).Value.of, StringComparison.OrdinalIgnoreCase));
                if (main == null || part.Collections.Count > 0) continue;
                var mine = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in main.Collections)
                {
                    string key = $"{c.Full}^".ToLowerInvariant(), pkey = $"{c.PropFull}^".ToLowerInvariant();
                    var files = part.OtherFiles.Where(f => { var n = Path.GetFileName(f).ToLowerInvariant(); return n.StartsWith(key) || n.StartsWith(pkey); }).ToList();
                    c.Files.AddRange(files); mine.UnionWith(files);
                }
                main.OtherFiles.AddRange(part.OtherFiles.Where(f => !mine.Contains(f)));
                if (part.HasScripts || part.OtherData.Count + part.Alternates.Count + part.FirstPerson.Count > 0) flag(part.Name, $"is read as a part of {main.Name}: its scripts and data files are not carried over");
                main.Parts.Add(part.Dir);
                list.Remove(part);
            }
            return list;
        }

        static PackResource ReadResource(string manifest, Action<string, string> flag)
        {
            var dir = Path.GetDirectoryName(manifest);
            var r = new PackResource { Dir = dir, Name = Path.GetFileName(dir) };
            var text = File.ReadAllText(manifest);
            r.HasScripts = Regex.IsMatch(text, @"^\s*(client_script|server_script|shared_script|ui_page)s?\b", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            var files = FilesOf(dir).ToList();
            if (Directory.Exists(Path.Combine(dir, EnhancedFolder)))
                flag(r.Name, Directory.Exists(Path.Combine(dir, "stream"))
                    ? "its stream_enhanced folder (GTA V Enhanced copies) is not read: an Enhanced export makes it again from stream"
                    : "holds only GTA V Enhanced files (stream_enhanced): add it with Add clothing in the Library, which converts them");
            foreach (Match m in DataFile.Matches(text))
            {
                string type = m.Groups[1].Value.ToUpperInvariant(), path = Path.Combine(dir, m.Groups[2].Value.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path)) { flag(r.Name, $"data_file {type} {m.Groups[2].Value}: file not found"); continue; }
                switch (type)
                {
                    case "SHOP_PED_APPAREL_META_FILE": var c = ReadCollection(r, path, files, flag); if (c != null) r.Collections.Add(c); break;
                    case "ALTERNATE_VARIATIONS_FILE": r.Alternates.Add(path); break;
                    case "PED_FIRST_PERSON_ALTERNATE_DATA": r.FirstPerson.Add(path); break;
                    default: r.OtherData.Add($"{type} {m.Groups[2].Value}"); break;
                }
            }
            var mine = new HashSet<string>(r.Collections.SelectMany(c => c.Files), StringComparer.OrdinalIgnoreCase);
            foreach (var f in files.Where(f => IsStream(f) && !mine.Contains(f))) r.OtherFiles.Add(f);
            return r;
        }

        public const string EnhancedFolder = "stream_enhanced";

        /// <summary>The files of a resource folder PureFX works on: everything but its stream_enhanced folder, whose GTA V
        /// Enhanced copies are made again from stream on an Enhanced export.</summary>
        public static IEnumerable<string> FilesOf(string dir) => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Where(f => !InEnhanced(dir, f));

        public static bool IsManifest(string file) => file.Equals("fxmanifest.lua", StringComparison.OrdinalIgnoreCase) || file.Equals("__resource.lua", StringComparison.OrdinalIgnoreCase);

        /// <summary>A pack's alternates or first-person file; null and a flag when it is not readable XML.</summary>
        public static XmlDocument ReadData(PackResource r, string file, Action<string, string> flag)
        {
            var d = new XmlDocument { PreserveWhitespace = true };
            try { d.Load(file); return d; }
            catch (XmlException e) { flag(r.Name, $"{Path.GetFileName(file)}: not readable ({e.Message}), left out: the pack's other files are used"); return null; }
        }

        /// <summary>The component and drawable number an alternates entry names; null when it names none.</summary>
        public static (int comp, int index)? Names(XmlElement entry) =>
            int.TryParse(entry["component"]?.GetAttribute("value"), out int comp) && comp >= 0 && comp < CompPrefix.Length && int.TryParse(entry["index"]?.GetAttribute("value"), out int index) ? (comp, index) : null;

        public static bool InEnhanced(string dir, string file) =>
            Path.GetRelativePath(dir, file).Split(Path.DirectorySeparatorChar).SkipLast(1).Any(p => p.Equals(EnhancedFolder, StringComparison.OrdinalIgnoreCase));

        static bool IsStream(string f)
        {
            var e = Path.GetExtension(f).ToLowerInvariant();
            return e is ".ydd" or ".ytd" or ".yft" or ".ydr" or ".ymt" or ".yld" or ".ycd" or ".ybn" or ".ymap" or ".ytyp";
        }

        static Collection ReadCollection(PackResource r, string metaPath, List<string> files, Action<string, string> flag)
        {
            var meta = new XmlDocument(); meta.PreserveWhitespace = false;
            try { meta.Load(metaPath); } catch (Exception e) { flag(r.Name, $"{Path.GetFileName(metaPath)}: not readable XML ({e.Message})"); return null; }
            var ped = meta.DocumentElement?["pedName"]?.InnerText.Trim(); var dlc = meta.DocumentElement?["dlcName"]?.InnerText.Trim();
            if (string.IsNullOrEmpty(ped) || string.IsNullOrEmpty(dlc)) { flag(r.Name, $"{Path.GetFileName(metaPath)}: no pedName or dlcName"); return null; }
            var c = new Collection { Resource = r.Name, Ped = ped.ToLowerInvariant(), Name = dlc, MetaPath = metaPath, Meta = meta };
            string key = $"{c.Full}^".ToLowerInvariant(), pkey = $"{c.PropFull}^".ToLowerInvariant();
            c.YmtPath = files.FirstOrDefault(f => Path.GetFileName(f).Equals(c.Full + ".ymt", StringComparison.OrdinalIgnoreCase));
            c.Files = files.Where(f => { var n = Path.GetFileName(f).ToLowerInvariant(); return n.StartsWith(key) || n.StartsWith(pkey); }).ToList();
            if (c.YmtPath == null) { flag(c.Name, $"no {c.Full}.ymt in {r.Name}: the game ignores this collection"); return c; }
            try { ReadYmt(c, flag); }
            catch (Exception e) { flag(c.Name, $"{Path.GetFileName(c.YmtPath)} not readable: {e.Message}"); c.Ymt = null; }
            return c;
        }

        internal static void ReadYmt(Collection c, Action<string, string> flag)
        {
            c.Ymt = YmtXml(c.YmtPath);
            var root = c.Ymt.DocumentElement;
            var avail = root["availComp"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            var comps = root["aComponentData3"].ChildNodes.OfType<XmlElement>().ToList();
            for (int k = 0; k < 12 && k < avail.Length; k++)
            {
                if (avail[k] == 255 || avail[k] >= comps.Count) continue;
                var draws = comps[avail[k]]["aDrawblData3"].ChildNodes.OfType<XmlElement>().ToList();
                c.Drawables[CompPrefix[k]] = draws.Count;
                c.Colours[CompPrefix[k]] = draws.Select(d => d["aTexData"].ChildNodes.OfType<XmlElement>().Count()).ToArray();
            }
            foreach (var a in root["propInfo"]?["aAnchors"]?.ChildNodes.OfType<XmlElement>() ?? Enumerable.Empty<XmlElement>())
            {
                var slot = PropOfAnchor(a["anchor"].InnerText.Trim());
                var n = a["props"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
                if (slot == null) { flag(c.Name, $"prop anchor {a["anchor"].InnerText} not known"); continue; }
                c.Props[slot] = n;
                c.PropColours[slot] = a["props"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var v) ? v : 1).ToArray();
            }
        }

        /// <summary>CodeWalker XML of a .ymt in any of its forms: resource (clothing collections), RBF or PSO (creature
        /// metadata).</summary>
        public static XmlDocument YmtXml(string path)
        {
            var data = File.ReadAllBytes(path); var y = new YmtFile();
            if (data.Length >= 4 && BitConverter.ToUInt32(data, 0) == Rsc.Magic7) y.Load(data);
            else y.Load(data, new RpfBinaryFileEntry { Name = Path.GetFileName(path) });
            var x = new XmlDocument(); x.LoadXml(MetaXml.GetXml(y, out _));
            return x;
        }

        /// <summary>Drawables per component prefix and props per slot, as a .ymt lists them.</summary>
        public static Dictionary<string, int> YmtCounts(string ymtPath)
        {
            var root = YmtXml(ymtPath).DocumentElement;
            var r = new Dictionary<string, int>();
            var avail = root["availComp"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            var comps = root["aComponentData3"].ChildNodes.OfType<XmlElement>().ToList();
            for (int k = 0; k < 12 && k < avail.Length; k++)
                if (avail[k] != 255 && avail[k] < comps.Count) r[CompPrefix[k]] = comps[avail[k]]["aDrawblData3"].ChildNodes.OfType<XmlElement>().Count();
            foreach (var a in root["propInfo"]?["aAnchors"]?.ChildNodes.OfType<XmlElement>() ?? Enumerable.Empty<XmlElement>())
            {
                var slot = PropOfAnchor(a["anchor"].InnerText.Trim());
                if (slot != null) r[slot] = a["props"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
            }
            return r;
        }

        /// <summary>File name parts after "^": prefix (jbib / p_head), drawable number, the rest (jbib_005_u.ydd ->
        /// jbib, 5; jbib_diff_005_a_uni.ytd -> jbib, 5; p_head_diff_002_b.ytd -> p_head, 2).</summary>
        public static (string prefix, int index, int at)? Parse(string afterCaret)
        {
            var parts = afterCaret.Split('_');
            for (int i = 1; i < parts.Length; i++)
                if (parts[i].Length >= 3 && parts[i][..3].All(char.IsDigit) && (parts[i].Length == 3 || parts[i][3] == '.'))
                {
                    string prefix = afterCaret.StartsWith("p_", StringComparison.OrdinalIgnoreCase) ? (parts[0] + "_" + parts[1]).ToLowerInvariant() : parts[0].ToLowerInvariant();
                    int at = string.Join("_", parts.Take(i)).Length + 1;
                    return (prefix, int.Parse(parts[i][..3]), at);
                }
            return null;
        }

        /// <summary>Checks a collection's files against its .ymt: missing models and colours, files nothing uses.</summary>
        public static void Check(Collection c, Action<string, string> flag)
        {
            if (c.Ymt == null) return;
            var names = new HashSet<string>(c.Files.Select(f => Path.GetFileName(f).ToLowerInvariant()));
            string Pre(string prefix) => (prefix.StartsWith("p_") ? c.PropFull : c.Full).ToLowerInvariant() + "^";
            foreach (var (prefix, n) in c.Drawables)
                for (int i = 0; i < n; i++)
                {
                    string p = Pre(prefix);
                    if (!names.Any(x => x.StartsWith($"{p}{prefix}_{i:000}_") && x.EndsWith(".ydd"))) flag($"{c.Name}:{prefix}:{i}", "no model file (.ydd): the slot shows nothing in game");
                    int cols = c.Colours[prefix][i];
                    for (int t = 0; t < cols && t < 26; t++)
                        if (!names.Any(x => x.StartsWith($"{p}{prefix}_diff_{i:000}_{(char)('a' + t)}"))) { flag($"{c.Name}:{prefix}:{i}", $"colour {(char)('a' + t)} has no texture file (the .ymt lists {cols} colours)"); break; }
                }
            foreach (var (slot, n) in c.Props)
                for (int i = 0; i < n; i++)
                    if (!names.Contains($"{Pre(slot)}{slot}_{i:000}.ydd")) flag($"{c.Name}:{slot}:{i}", "no prop model file (.ydd)");
            foreach (var f in c.Files)
            {
                var n = Path.GetFileName(f); int caret = n.IndexOf('^'); if (caret < 0) continue;
                var p = Parse(n[(caret + 1)..]);
                if (p == null) continue;
                int count = p.Value.prefix.StartsWith("p_") ? c.Props.GetValueOrDefault(p.Value.prefix) : c.Drawables.GetValueOrDefault(p.Value.prefix);
                if (p.Value.index >= count) flag($"{c.Name}:{p.Value.prefix}:{p.Value.index}", $"{n}: the .ymt has no such drawable, the game never loads this file");
            }
        }
    }
}
