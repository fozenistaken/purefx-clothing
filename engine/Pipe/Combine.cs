using System.Text.Json;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>Merges clothing collections into as few as possible. FiveM servers stream a limited number of .ymt
    /// collections; each collection holds at most 255 drawables per component and 255 props per slot (one-byte index).
    /// Collections of a ped are merged in load order and only with their neighbours, so every item keeps its drawable
    /// number in game (saved outfits stay right) as long as the combined resource starts where the first pack started.
    /// Every reference is renamed and renumbered: stream file names, the .ymt, the shop meta, alternate variations and
    /// first-person alternates.</summary>
    public static class Combine
    {
        public sealed class Options
        {
            public string OutName = "purefx_clothes";
            public int MaxPerCollection = 255;
            public int MaxAlternatesPerCollection = 512;   // the game ignores switches beyond this per collection
            // every collection's slot block (its tops, its hairs, its arms, ...) packed on its own into the fewest
            // collections, largest blocks first: far fewer collections, but drawable numbers change (only for a server
            // whose saved outfits are reset, or that saves collection names)
            public bool PerSlot;
            public Layout Locked;
            public Dictionary<PieceKey, Contents> Prints;
            public bool Resume;
            public int Copied;
        }

        /// <summary>Old collection -> new collection and the offset of each component / prop slot inside it.</summary>
        public sealed class Placement
        {
            public string NewName; public Dictionary<string, int> Offset = new();
            public Dictionary<string, string> NameOf = new();   // per slot when packed per slot
            public Dictionary<(string prefix, int index), (string name, int index)> Pieces;
            public (string name, int index)? At(string prefix, int index) =>
                Pieces != null ? (Pieces.TryGetValue((prefix, index), out var x) ? x : null) : Offset.TryGetValue(prefix, out var o) ? (Name(prefix), index + o) : null;
            public string Name(string prefix) => NameOf.TryGetValue(prefix, out var n) ? n : NewName;
        }

        static readonly string[] CompType = { "PV_COMP_HEAD", "PV_COMP_BERD", "PV_COMP_HAIR", "PV_COMP_UPPR", "PV_COMP_LOWR", "PV_COMP_HAND", "PV_COMP_FEET", "PV_COMP_TEEF", "PV_COMP_ACCS", "PV_COMP_TASK", "PV_COMP_DECL", "PV_COMP_JBIB" };

        /// <summary>Source file -> its copy in the combined resource (from the last Run).</summary>
        public static readonly Dictionary<string, string> Copies = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Writes the combined resource to outDir. Returns old collection name -> placement.</summary>
        public static Dictionary<string, Placement> Run(List<PackResource> res, string outDir, Options o, Action<string, string> flag)
        {
            var colls = res.SelectMany(r => r.Collections).Where(c => c.Ymt != null).ToList();
            var alternates = res.SelectMany(r => r.Alternates).ToList();
            // switches per target collection (alternates are counted where they apply)
            var switches = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // ped|collection -> switches
            foreach (var a in alternates)
            {
                var d = new XmlDocument(); d.Load(a);
                foreach (XmlElement ped in d.SelectNodes("//peds/Item"))
                    foreach (XmlElement s in ped.SelectNodes("switches/Item"))
                    { var n = s["dlcNameHash"]?.InnerText.Trim(); if (n != null) { var k = Collection.KeyOf(ped["name"]?.InnerText.Trim() ?? "", n); switches[k] = switches.GetValueOrDefault(k) + 1; } }
            }

            // plan: per ped, neighbours merged while every slot fits
            var place = new Dictionary<string, Placement>(StringComparer.OrdinalIgnoreCase);
            var chunks = new List<(string ped, string name, List<Collection> colls)>();
            var blocks = new Dictionary<string, List<(Collection c, string k)>>(StringComparer.OrdinalIgnoreCase);   // chunk name -> its slot blocks
            LockedCombine locked = null;
            if (o.Locked != null)
            {
                locked = new LockedCombine(colls, o.Locked, o.Prints, o, flag);
                place = locked.Place; chunks = locked.Chunks;
                Console.WriteLine($"locked layout: {locked.Kept} pieces keep their place, {locked.Added} added at the end, {locked.Empty} empty places kept");
            }
            else if (o.PerSlot)
                foreach (var ped in colls.Select(c => c.Ped).Distinct())
                {
                    string g = Body(ped);
                    var used = new List<Collection>();
                    foreach (var c in colls.Where(c => c.Ped == ped))
                        if (place.ContainsKey(c.Key)) flag(c.Name, "collection name used twice for one ped: the second copy is left out");
                        else { place[c.Key] = new Placement(); used.Add(c); }
                    int Count(Collection c, string k) => c.Drawables.TryGetValue(k, out var n0) ? n0 : c.Props.GetValueOrDefault(k);
                    var tots = new List<Dictionary<string, int>>();
                    var keys = used.SelectMany(c => c.Drawables.Keys.Concat(c.Props.Keys)).Distinct().ToList();
                    foreach (var k in keys)
                        foreach (var c in used.Where(c => Count(c, k) > 0).OrderByDescending(c => Count(c, k)))
                        {
                            int n = Count(c, k);
                            int t = tots.FindIndex(x => x.GetValueOrDefault(k) + n <= o.MaxPerCollection);
                            if (t < 0)
                            {
                                tots.Add(new()); t = tots.Count - 1;
                                var nm = $"{o.OutName}_{g}{t + 1}"; chunks.Add((ped, nm, new List<Collection>())); blocks[nm] = new();
                            }
                            var name = $"{o.OutName}_{g}{t + 1}";
                            var pl = place[c.Key]; pl.Offset[k] = tots[t].GetValueOrDefault(k); pl.NameOf[k] = name; pl.NewName ??= name;
                            tots[t][k] = pl.Offset[k] + n;
                            blocks[name].Add((c, k));
                            var ch = chunks.First(x => x.name == name); if (!ch.colls.Contains(c)) ch.colls.Add(c);
                        }
                }
            else
            foreach (var ped in colls.Select(c => c.Ped).Distinct())
            {
                string g = Body(ped);
                List<Collection> cur = null; Dictionary<string, int> tot = null; int alt = 0;
                foreach (var c in colls.Where(c => c.Ped == ped))
                {
                    var need = c.Drawables.Concat(c.Props).ToList();
                    int calt = switches.GetValueOrDefault(c.Key);
                    bool fits = cur != null && need.All(kv => tot.GetValueOrDefault(kv.Key) + kv.Value <= o.MaxPerCollection) && alt + calt <= o.MaxAlternatesPerCollection;
                    if (!fits)
                    {
                        cur = new List<Collection>(); tot = new Dictionary<string, int>(); alt = 0;
                        chunks.Add((ped, $"{o.OutName}_{g}{chunks.Count(x => x.ped == ped) + 1}", cur));
                    }
                    var p = new Placement { NewName = chunks[^1].name };
                    foreach (var (k, v) in need) { p.Offset[k] = tot.GetValueOrDefault(k); tot[k] = p.Offset[k] + v; }
                    alt += calt; cur.Add(c);
                    if (place.ContainsKey(c.Key)) flag(c.Name, "collection name used twice for one ped: the second copy is left out");
                    else { place[c.Key] = p; if (!blocks.ContainsKey(p.NewName)) blocks[p.NewName] = new(); foreach (var (k, _) in need) blocks[p.NewName].Add((c, k)); }
                }
            }

            var read = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var creatures = Creatures(res, place, read, flag);
            string CreatureOf(string ped, string name) => creatures.TryGetValue(Body(ped), out var cr) && cr.Users.Contains(name) ? CreatureMeta.NameOf(Body(ped), o.OutName) : "";

            if (!o.Resume && Directory.Exists(outDir)) Directory.Delete(outDir, true);
            var stream = Path.Combine(outDir, "stream"); Directory.CreateDirectory(stream);
            var metas = new List<string>(); var written = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (body, cr) in creatures.Where(x => x.Value.Users.Count > 0))
            {
                var n = CreatureMeta.NameOf(body, o.OutName) + ".ymt";
                SafeFile.WriteAllBytes(Path.Combine(stream, n), CreatureMeta.Write(cr.Entries)); written[n] = n;
            }
            foreach (var (ped, name, cs) in chunks)
            {
                var ymt = locked != null ? locked.Ymt(ped, name, flag) : MergeYmt(cs, name, place, blocks[name], flag);
                SafeFile.WriteAllBytes(Path.Combine(stream, $"{ped}_{name}.ymt"), ymt);
                locked?.WriteEmpty(ped, name, stream, o.Resume);
                if (cs.Count == 0) { var bare = Import.Meta(ped, name); SafeFile.Save(bare, Path.Combine(outDir, $"{ped}_{name}.meta")); metas.Add($"{ped}_{name}.meta"); continue; }
                var meta = MergeMeta(cs, ped, name, place, CreatureOf(ped, name));
                var mf = $"{ped}_{name}.meta"; SafeFile.Save(meta, Path.Combine(outDir, mf)); metas.Add(mf);
                foreach (var c in cs)
                {
                    if (!place.TryGetValue(c.Key, out var p)) continue;
                    foreach (var f in c.Files)
                    {
                        var n = Path.GetFileName(f); int caret = n.IndexOf('^'); if (caret < 0) continue;
                        var rest = n[(caret + 1)..]; var parsed = Packs.Parse(rest);
                        if (parsed == null) { flag(c.Name, $"{n}: no drawable number in the name, left out"); continue; }
                        var (prefix, index, at) = parsed.Value;
                        if (p.At(prefix, index) is not { } to || to.name != name) continue;   // not in the .ymt, or gone to another collection
                        bool prop = prefix.StartsWith("p_");
                        string nn = $"{(prop ? $"{ped}_p_{name}" : $"{ped}_{name}")}^{rest[..at]}{to.index:000}{rest[(at + 3)..]}";
                        if (written.TryGetValue(nn, out var other)) { flag(c.Name, $"{n} and {other} both become {nn}: second left out"); continue; }
                        written[nn] = n;
                        Copy(f, Path.Combine(stream, nn), o); Copies[f] = Path.Combine(stream, nn);
                    }
                }
            }
            // data files that refer to collections: renamed and renumbered
            var alts = new List<string>();
            for (int i = 0; i < alternates.Count; i++)
            {
                var d = new XmlDocument(); d.PreserveWhitespace = true; d.Load(alternates[i]);
                foreach (XmlElement it in d.SelectNodes("//*[dlcNameHash]"))
                {
                    // the ped this entry is for: the nearest peds/Item ancestor's <name>
                    XmlNode a = it.ParentNode; while (a != null && !(a is XmlElement ae && ae.Name == "Item" && ae.ParentNode?.Name == "peds")) a = a.ParentNode;
                    var pedName = (a as XmlElement)?["name"]?.InnerText.Trim() ?? "";
                    var dn = it["dlcNameHash"]; if (!place.TryGetValue(Collection.KeyOf(pedName, dn.InnerText.Trim()), out var p)) continue;
                    int comp = int.Parse(it["component"].GetAttribute("value"));
                    var idx = it["index"]; string pre = Packs.CompPrefix[comp];
                    if (p.At(pre, int.Parse(idx.GetAttribute("value"))) is not { } to) { if (p.Pieces == null) dn.InnerText = p.Name(pre); continue; }
                    dn.InnerText = to.name;
                    idx.SetAttribute("value", to.index.ToString());
                }
                var f = $"alternates_{i + 1}.meta"; SafeFile.Save(d, Path.Combine(outDir, f)); alts.Add(f);
            }
            var fps = new List<string>(); int fpi = 0;
            foreach (var fp in res.SelectMany(r => r.FirstPerson))
            {
                var d = new XmlDocument(); d.PreserveWhitespace = true; d.Load(fp);
                foreach (XmlElement an in d.SelectNodes("//assetName"))
                {
                    var v = an.InnerText.Trim(); int sl = v.IndexOf('/'); if (sl < 0) continue;
                    var full = v[..sl]; var c = colls.FirstOrDefault(x => x.Full.Equals(full, StringComparison.OrdinalIgnoreCase));
                    if (c == null || !place.TryGetValue(c.Key, out var p)) continue;
                    var parsed = Packs.Parse(v[(sl + 1)..]); if (parsed == null) continue;
                    var (prefix, index, at) = parsed.Value; var rest = v[(sl + 1)..];
                    var to = p.At(prefix, index) ?? (p.Name(prefix), index);
                    an.InnerText = $"{c.Ped}_{to.name}/{rest[..at]}{to.index:000}{rest[(at + 3)..]}";
                }
                var f = $"first_person_{++fpi}.meta"; SafeFile.Save(d, Path.Combine(outDir, f)); fps.Add(f);
            }
            // streamed files that belong to no collection (models, maps): carried over as they are
            foreach (var f in res.SelectMany(r => r.OtherFiles))
            {
                var n = Path.GetFileName(f);
                if (n.EndsWith(".ymt", StringComparison.OrdinalIgnoreCase) && colls.Any(c => n.Equals(c.Full + ".ymt", StringComparison.OrdinalIgnoreCase))) continue;
                // base-ped overrides (mp_m_freemode_01^head_000_r.ydd: no collection in the name) replace the game's own
                // body parts for everyone (and can crash players): not carried over
                if (System.Text.RegularExpressions.Regex.IsMatch(n, @"^mp_[mf]_freemode_01(_p)?\^", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                { flag("*", $"{n} replaces the game's own ped part (no collection): left out (such a file can crash players)"); continue; }
                if (n.StartsWith("mp_creaturemetadata", StringComparison.OrdinalIgnoreCase))
                { if (!read.Contains(f)) flag("*", $"{n} is creature metadata that no collection names: left out"); continue; }
                if (written.ContainsKey(n)) { flag("*", $"{n} exists twice, second left out"); continue; }
                written[n] = n; Copy(f, Path.Combine(stream, n), o);
                flag("*", $"{n} is not clothing of any collection: copied as it is");
            }
            foreach (var r in res)
            {
                if (r.HasScripts) flag(r.Name, "has scripts: they are not part of the combined resource (keep the original resource for them, without its clothing)");
                foreach (var d in r.OtherData) flag(r.Name, $"data_file {d} is not carried over");
            }
            SafeFile.WriteAllText(Path.Combine(outDir, "fxmanifest.lua"),
                "fx_version 'cerulean'\ngame 'gta5'\n" +
                $"-- Combined by PureFX from: {string.Join(", ", res.Select(r => r.Name))}\n" +
                "-- Start it where the first of those packs started (and remove them) so every item keeps its number.\n" +
                "files {\n" + string.Concat(metas.Concat(alts).Concat(fps).Select(m => $"  '{m}',\n")) + "}\n" +
                string.Concat(metas.Select(m => $"data_file 'SHOP_PED_APPAREL_META_FILE' '{m}'\n")) +
                string.Concat(alts.Select(m => $"data_file 'ALTERNATE_VARIATIONS_FILE' '{m}'\n")) +
                string.Concat(fps.Select(m => $"data_file 'PED_FIRST_PERSON_ALTERNATE_DATA' '{m}'\n")));
            foreach (var g in chunks.GroupBy(c => c.ped))
                flag("*", $"{g.Key}: {g.Count()} collection(s) in the combined resource (from {colls.Count(c => c.Ped == g.Key)}){(creatures.TryGetValue(Body(g.Key), out var cr) && cr.Users.Count > 0 ? ", plus one creature metadata file (hair cuts and heels), which counts like a collection" : "")}. Count every add-on clothing collection the server loads: more than ten per body can crash players");
            object Pieces(Placement p) => p.Pieces?.GroupBy(x => x.Key.prefix).ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Key.index.ToString(), x => new object[] { x.Value.name, x.Value.index }));
            var map = place.ToDictionary(kv => kv.Key, kv => new { collection = kv.Value.NewName, offsets = kv.Value.Offset, collections = kv.Value.NameOf, pieces = Pieces(kv.Value) });   // key: ped|old collection
            SafeFile.WriteAllText(Path.Combine(outDir, "combine_map.json"), JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true }));
            return place;
        }

        static string Body(string ped) => ped.StartsWith("mp_f") ? "f" : ped.StartsWith("mp_m") ? "m" : ped;

        static void Copy(string from, string to, Options o)
        {
            if (o.Resume && File.Exists(to)) return;
            SafeFile.Copy(from, to); o.Copied++;
        }

        sealed class Creature { public readonly List<CreatureMeta.Entry> Entries = new(); public readonly HashSet<string> Users = new(StringComparer.OrdinalIgnoreCase); }

        /// <summary>Every pack's creature metadata in one file per body (the game counts such a file like a collection),
        /// each entry moved to its piece's number in the combined collection. Users are the combined collections that hold
        /// those pieces; only they name the file.</summary>
        static Dictionary<string, Creature> Creatures(List<PackResource> res, Dictionary<string, Placement> place, HashSet<string> read, Action<string, string> flag)
        {
            var by = new Dictionary<string, Creature>(StringComparer.OrdinalIgnoreCase); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in res)
                foreach (var c in r.Collections.Where(c => c.Ymt != null && place.ContainsKey(c.Key) && seen.Add(c.Key)))
                {
                    var name = c.Meta?.DocumentElement?["creatureMetaData"]?.InnerText.Trim();
                    var file = string.IsNullOrEmpty(name) ? null : r.OtherFiles.FirstOrDefault(f => Path.GetFileName(f).Equals(name + ".ymt", StringComparison.OrdinalIgnoreCase));
                    if (file == null) continue;
                    read.Add(file);
                    List<CreatureMeta.Entry> entries;
                    try { entries = CreatureMeta.Read(file, m => flag(c.Name, m)); }
                    catch (Exception e) { flag(c.Name, $"{Path.GetFileName(file)} cannot be read ({e.Message}): its hats keep the hair whole and its heels lift nothing"); continue; }
                    if (!by.TryGetValue(Body(c.Ped), out var mine)) by[Body(c.Ped)] = mine = new Creature();
                    foreach (var e in entries)
                    {
                        (string name, int index)? to = null;
                        if (e.Index >= 0)
                        {
                            if (e.Prefix == null) { flag(c.Name, $"{Path.GetFileName(file)}: an entry names slot {e.Slot}{(e.Prop ? " (prop)" : "")}, which is not known: left out"); continue; }
                            if ((to = place[c.Key].At(e.Prefix, e.Index)) == null) continue;
                        }
                        var moved = to == null ? e : e with { Index = to.Value.index };
                        var same = mine.Entries.FirstOrDefault(m => m.Place == moved.Place);
                        if (same == null) mine.Entries.Add(moved);
                        else if (same != moved) flag(c.Name, $"{Path.GetFileName(file)}: {e.Prefix ?? "a general entry"} {moved.Index} is set differently in another pack: the first is kept");
                        if (to != null) mine.Users.Add(to.Value.name);
                    }
                }
            return by;
        }

        /// <summary>One .ymt holding the given collections one after another (CodeWalker XML, converted back).</summary>
        static byte[] MergeYmt(List<Collection> cs, string name, Dictionary<string, Placement> place, List<(Collection c, string k)> bl, Action<string, string> flag)
        {
            var doc = new XmlDocument(); doc.AppendChild(doc.CreateXmlDeclaration("1.0", "UTF-8", null));
            var root = doc.CreateElement("CPedVariationInfo"); root.SetAttribute("name", name); doc.AppendChild(root);
            var first = cs[0].Ymt.DocumentElement;
            foreach (var b in new[] { "bHasTexVariations", "bHasDrawblVariations", "bHasLowLODs", "bIsSuperLOD" })
            {
                var e = (XmlElement)doc.ImportNode(first[b], true);
                if (cs.Any(c => c.Ymt.DocumentElement[b]?.GetAttribute("value") == "true")) e.SetAttribute("value", "true");
                root.AppendChild(e);
            }
            var present = Enumerable.Range(0, 12).Where(k => bl.Any(b => b.k == Packs.CompPrefix[k])).ToList();
            List<Collection> Of(string k) => bl.Where(b => b.k == k).OrderBy(b => place[b.c.Key].Offset[k]).Select(b => b.c).ToList();
            var avail = Enumerable.Repeat("255", 12).ToArray(); for (int s = 0; s < present.Count; s++) avail[present[s]] = s.ToString();
            Text(doc, root, "availComp", string.Join(" ", avail));
            var comps = Arr(doc, root, "aComponentData3", "CPVComponentData");
            foreach (var k in present)
            {
                var item = doc.CreateElement("Item"); comps.AppendChild(item);
                var nat = doc.CreateElement("numAvailTex"); item.AppendChild(nat);
                var draws = Arr(doc, item, "aDrawblData3", "CPVDrawblData"); int texSum = 0;
                foreach (var c in Of(Packs.CompPrefix[k]))
                {
                    var src = Comp(c, k); if (src == null) continue;
                    foreach (XmlElement d in src["aDrawblData3"].ChildNodes.OfType<XmlElement>())
                    { draws.AppendChild(doc.ImportNode(d, true)); texSum += d["aTexData"].ChildNodes.OfType<XmlElement>().Count(); }
                }
                nat.SetAttribute("value", (texSum & 0xFF).ToString());
            }
            if (cs.Any(c => c.Ymt.DocumentElement["aSelectionSets"]?.ChildNodes.OfType<XmlElement>().Any() == true))
                flag(name, "a merged collection has selection sets: they are dropped (rare; check the pack)");
            Arr(doc, root, "aSelectionSets", "CPedSelectionSet");
            var infos = Arr(doc, root, "compInfos", "CComponentInfo");
            foreach (var k in present)
                foreach (var c in Of(Packs.CompPrefix[k]))
                {
                    if (!c.Drawables.TryGetValue(Packs.CompPrefix[k], out _)) continue;
                    int off = place[c.Key].Offset[Packs.CompPrefix[k]];
                    var list = c.Ymt.DocumentElement["compInfos"].ChildNodes.OfType<XmlElement>()
                        .Where(x => x["pedXml_compIdx"].GetAttribute("value") == k.ToString())
                        .OrderBy(x => int.Parse(x["pedXml_drawblIdx"].GetAttribute("value")));
                    foreach (var x in list)
                    {
                        var n = (XmlElement)doc.ImportNode(x, true);
                        n["pedXml_drawblIdx"].SetAttribute("value", (int.Parse(x["pedXml_drawblIdx"].GetAttribute("value")) + off).ToString());
                        infos.AppendChild(n);
                    }
                }
            // props: anchors in id order; each anchor's props one collection after another
            var pi = doc.CreateElement("propInfo"); root.AppendChild(pi);
            var npr = doc.CreateElement("numAvailProps"); pi.AppendChild(npr);
            var pmeta = Arr(doc, pi, "aPropMetaData", "CPedPropMetaData"); var anchors = Arr(doc, pi, "aAnchors", "CAnchorProps");
            // anchor ids: ANCHOR_HEAD = 0, ANCHOR_EYES = 1, ... (the order of Packs.AnchorOfProp)
            var anchorList = Packs.AnchorOfProp.Values.ToList();
            XmlElement Anchor(Collection c, int aid) => c.Ymt.DocumentElement["propInfo"]?["aAnchors"]?.ChildNodes.OfType<XmlElement>()
                .FirstOrDefault(a => anchorList.IndexOf(a["anchor"].InnerText.Trim()) == aid);
            var anchorIds = bl.Where(b => b.k.StartsWith("p_")).Select(b => anchorList.IndexOf(Packs.AnchorOfProp.GetValueOrDefault(b.k) ?? "")).Where(a => a >= 0).Distinct().OrderBy(a => a).ToList();
            int count = 0;
            foreach (var aid in anchorIds)
            {
                // the anchor's prop list (one texture count per prop) decides how many numbers each collection takes, as
                // in game; a few packs list more props there than they have metadata for, those slots stay empty
                var texCounts = new List<string>(); string anchorName = null; int pidBase = 0;
                var slotKey = Packs.PropOfAnchor(anchorList[aid]);
                foreach (var c in Of(slotKey))
                {
                    var anc = Anchor(c, aid); if (anc == null) continue;
                    if (pidBase != place[c.Key].Offset[slotKey]) flag($"{c.Name}:{slotKey}", $"prop numbers start at {pidBase}, planned {place[c.Key].Offset[slotKey]}: the .ymt lists fewer props than it has entries");
                    anchorName ??= anc["anchor"].InnerText.Trim();
                    var tc = anc["props"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    var ms = PropMeta(c).Where(m => int.Parse(m["anchorId"].GetAttribute("value")) == aid).OrderBy(m => int.Parse(m["propId"].GetAttribute("value"))).ToList();
                    int span = Math.Max(tc.Length, ms.Count == 0 ? 0 : ms.Max(m => int.Parse(m["propId"].GetAttribute("value"))) + 1);
                    if (ms.Count != tc.Length) flag($"{c.Name}:{Packs.PropOfAnchor(anchorName)}", $"the .ymt lists {tc.Length} props on {anchorName} but has {ms.Count} prop entries: kept as it is");
                    foreach (var m in ms)
                    {
                        var n = (XmlElement)doc.ImportNode(m, true);
                        n["propId"].SetAttribute("value", (pidBase + int.Parse(m["propId"].GetAttribute("value"))).ToString()); pmeta.AppendChild(n); count++;
                    }
                    for (int i = 0; i < span; i++) texCounts.Add(i < tc.Length ? tc[i] : "1");
                    pidBase += span;
                }
                var ai = doc.CreateElement("Item"); anchors.AppendChild(ai);
                Text(doc, ai, "props", string.Join(" ", texCounts)); Text(doc, ai, "anchor", anchorName ?? Packs.AnchorOfProp.Values.ElementAt(aid));
            }
            npr.SetAttribute("value", (count & 0xFF).ToString());
            Text(doc, root, "dlcName", $"hash_{JenkHash.GenHash(name.ToLowerInvariant()):X8}");
            return XmlMeta.GetData(doc, MetaFormat.RSC, "");
        }

        internal static XmlElement Comp(Collection c, int k)
        {
            var avail = c.Ymt.DocumentElement["availComp"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            if (k >= avail.Length || avail[k] == 255) return null;
            return c.Ymt.DocumentElement["aComponentData3"].ChildNodes.OfType<XmlElement>().ElementAtOrDefault(avail[k]);
        }

        internal static IEnumerable<XmlElement> PropMeta(Collection c) =>
            c.Ymt.DocumentElement["propInfo"]?["aPropMetaData"]?.ChildNodes.OfType<XmlElement>() ?? Enumerable.Empty<XmlElement>();

        /// <summary>Shop meta of the merged collection: every shop entry kept, its drawable / prop numbers moved.</summary>
        static XmlDocument MergeMeta(List<Collection> cs, string ped, string name, Dictionary<string, Placement> place, string creature)
        {
            var doc = new XmlDocument(); doc.AppendChild(doc.CreateXmlDeclaration("1.0", "UTF-8", null));
            var root = doc.CreateElement("ShopPedApparel"); doc.AppendChild(root);
            var f = cs[0].Meta.DocumentElement;
            Text(doc, root, "pedName", ped); Text(doc, root, "dlcName", name); Text(doc, root, "fullDlcName", $"{ped}_{name}");
            Text(doc, root, "eCharacter", f["eCharacter"]?.InnerText ?? "SCR_CHAR_MULTIPLAYER");
            Text(doc, root, "creatureMetaData", creature);
            foreach (var list in new[] { "pedOutfits", "pedComponents", "pedProps" })
            {
                var dst = doc.CreateElement(list); root.AppendChild(dst);
                foreach (var c in cs)
                {
                    if (!place.TryGetValue(c.Key, out var p)) continue;
                    foreach (XmlElement it in c.Meta.DocumentElement[list]?.ChildNodes.OfType<XmlElement>() ?? Enumerable.Empty<XmlElement>())
                    {
                        // per slot: an entry goes with its slot's block; outfits name several slots and are left out
                        int ci = list == "pedComponents" ? Array.IndexOf(CompType, it["eCompType"]?.InnerText.Trim()) : -1;
                        string slot = list == "pedComponents" ? (ci >= 0 ? Packs.CompPrefix[ci] : null) : list == "pedProps" ? Packs.PropOfAnchor(it["eAnchorPoint"]?.InnerText.Trim() ?? "") : null;
                        int local = int.TryParse((it["localDrawableIndex"] ?? it["localPropIndex"] ?? it["drawableIndex"] ?? it["propIndex"])?.GetAttribute("value"), out var lv) ? lv : 0;
                        var to = slot == null ? null : p.At(slot, local);
                        if (p.NameOf.Count > 0 || p.Pieces != null)
                        {
                            if (list == "pedOutfits") continue;
                            if (to == null || to.Value.name != name) continue;
                        }
                        int off = to == null ? 0 : to.Value.index - local;
                        var n = (XmlElement)doc.ImportNode(it, true);
                        if (list == "pedComponents" && n["eCompType"] != null)
                        {
                            foreach (var fld in new[] { "localDrawableIndex", "drawableIndex" }) Shift(n[fld], off);
                        }
                        if (list == "pedProps" && n["eAnchorPoint"] != null)
                        {
                            foreach (var fld in new[] { "localPropIndex", "propIndex" }) Shift(n[fld], off);
                        }
                        dst.AppendChild(n);
                    }
                }
            }
            return doc;
        }

        static void Shift(XmlElement e, int off) { if (e != null && int.TryParse(e.GetAttribute("value"), out var v)) e.SetAttribute("value", (v + off).ToString()); }
        static void Text(XmlDocument d, XmlElement p, string n, string t) { var e = d.CreateElement(n); e.InnerText = t; p.AppendChild(e); }
        static XmlElement Arr(XmlDocument d, XmlElement p, string n, string type) { var e = d.CreateElement(n); e.SetAttribute("itemType", type); p.AppendChild(e); return e; }
    }
}
