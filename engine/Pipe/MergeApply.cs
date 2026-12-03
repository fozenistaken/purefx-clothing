using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public static partial class Merge
    {
        /// <summary>A collection that receives items: a server collection (its resource copied to the output first) or a
        /// new collection in the merge's own resource, started after every server pack.</summary>
        sealed class Target
        {
            public string Ped, Name, Dir; public bool New;
            public XmlDocument Ymt, Meta; public string YmtFile, MetaFile;
            public Dictionary<string, int> Count = new(StringComparer.OrdinalIgnoreCase);   // drawables / props now
            public bool Changed;
            public string Full => $"{Ped}_{Name}";
        }

        static readonly string[] CompType = { "PV_COMP_HEAD", "PV_COMP_BERD", "PV_COMP_HAIR", "PV_COMP_UPPR", "PV_COMP_LOWR", "PV_COMP_HAND", "PV_COMP_FEET", "PV_COMP_TEEF", "PV_COMP_ACCS", "PV_COMP_TASK", "PV_COMP_DECL", "PV_COMP_JBIB" };
        static readonly List<string> AnchorOrder = Packs.AnchorOfProp.Values.ToList();

        static int Apply(Config C)
        {
            var report = new List<string>(); void Say(string s) { report.Add(s); Console.WriteLine(s); }
            var flags = new List<Dictionary<string, string>>(); void Flag(string k, string r) { lock (flags) flags.Add(new() { ["key"] = k, ["reason"] = r }); }
            var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(Path.Combine(C.Out, "merge_plan.json")), Json);
            var act = plan.Items.ToDictionary(i => i.Key, i => i, StringComparer.OrdinalIgnoreCase);
            var baseRes = Packs.Read(C.Base, Flag); var addRes = Packs.Read(C.Add, Flag);
            var baseItems = baseRes.SelectMany(r => r.Collections.Where(c => c.Ymt != null).SelectMany(c => Items(r, c, true))).ToDictionary(i => i.Key, StringComparer.OrdinalIgnoreCase);
            var addItems = addRes.SelectMany(r => r.Collections.Where(c => c.Ymt != null).SelectMany(c => Items(r, c, false))).ToList();
            var addFiles = addRes.SelectMany(r => r.Collections).ToDictionary(c => c.Key, c => c, StringComparer.OrdinalIgnoreCase);
            var outRoot = Path.Combine(C.Out, "merged");
            if (Directory.Exists(outRoot)) Directory.Delete(outRoot, true);
            Directory.CreateDirectory(outRoot);

            // where new items go: the last collection of the append-to resource, for every component no later server
            // collection uses (appending there shifts no number); anything else into a new collection after all packs
            var appendTo = baseRes.LastOrDefault(r => r.Name.Equals(C.AppendTo ?? "", StringComparison.OrdinalIgnoreCase)) ?? baseRes.LastOrDefault(r => r.Collections.Count > 0);
            var order = baseRes.SelectMany(r => r.Collections.Where(c => c.Ymt != null)).ToList();
            var copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // base resource name -> output copy
            string CopyOf(PackResource r)
            {
                if (copies.TryGetValue(r.Name, out var d)) return d;
                d = Path.Combine(outRoot, r.Name); copies[r.Name] = d;
                foreach (var f in Packs.FilesOf(r.Dir))
                {
                    var t = Path.Combine(d, Path.GetRelativePath(r.Dir, f)); Directory.CreateDirectory(Path.GetDirectoryName(t)); SafeFile.Copy(f, t);
                }
                Console.WriteLine($"copied {r.Name}");
                return d;
            }
            var targets = new Dictionary<string, Target>(StringComparer.OrdinalIgnoreCase);   // ped|collection -> target
            Target ServerTarget(Collection c)
            {
                if (targets.TryGetValue(c.Key, out var t)) return t;
                var r = baseRes.First(x => x.Collections.Contains(c)); var d = CopyOf(r);
                t = new Target { Ped = c.Ped, Name = c.Name, Dir = d, Ymt = (XmlDocument)c.Ymt.Clone(), Meta = (XmlDocument)c.Meta.Clone(),
                    YmtFile = Path.Combine(d, Path.GetRelativePath(r.Dir, c.YmtPath)), MetaFile = Path.Combine(d, Path.GetRelativePath(r.Dir, c.MetaPath)) };
                foreach (var (k, v) in c.Drawables) t.Count[k] = v; foreach (var (k, v) in c.Props) t.Count[k] = v;
                return targets[c.Key] = t;
            }
            var newDir = Path.Combine(outRoot, C.OutName); var newColls = new List<Target>();
            Target NewTarget(string ped, string prefix)
            {
                var t = newColls.LastOrDefault(x => x.Ped == ped && x.Count.GetValueOrDefault(prefix) < 255);
                if (t != null) return t;
                string g = ped.StartsWith("mp_f") ? "f" : "m";
                var name = $"{C.OutName}_{g}{newColls.Count(x => x.Ped == ped) + 1}";
                var tpl = addFiles.Values.First(c => c.Ped == ped && c.Ymt != null);
                t = new Target { Ped = ped, Name = name, Dir = newDir, New = true, Ymt = EmptyYmt(tpl.Ymt, name), Meta = EmptyMeta(ped, name),
                    YmtFile = Path.Combine(newDir, "stream", $"{ped}_{name}.ymt"), MetaFile = Path.Combine(newDir, $"{ped}_{name}.meta") };
                newColls.Add(t); targets[Collection.KeyOf(ped, name)] = t;
                return t;
            }
            Target Place(string ped, string prefix)
            {
                // a given fill order: these server collections in turn while they have room (handless arms: the end of
                // purefx_arms_m3, then purefx_shirts_m1 and m2, which hold no arms and load last)
                if (C.AppendCollections?.Count > 0)
                {
                    foreach (var name in C.AppendCollections)
                    {
                        var c = order.FirstOrDefault(x => x.Ped == ped && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                        if (c == null) continue;
                        var t = ServerTarget(c); if (t.Count.GetValueOrDefault(prefix) < 255) return t;
                    }
                    return NewTarget(ped, prefix);
                }
                var last = appendTo?.Collections.LastOrDefault(c => c.Ped == ped && c.Ymt != null);
                if (last != null)
                {
                    int at = order.IndexOf(last);
                    bool later = order.Skip(at + 1).Any(c => c.Ped == ped && (c.Drawables.GetValueOrDefault(prefix) > 0 || c.Props.GetValueOrDefault(prefix) > 0));
                    var t = ServerTarget(last);
                    if (!later && t.Count.GetValueOrDefault(prefix) < 255) return t;
                }
                return NewTarget(ped, prefix);
            }

            // every add item -> where it lives after the merge (for alternates and first-person data), and its letters
            var where = new Dictionary<string, (Target t, string coll, int index, Dictionary<char, char> letters)>(StringComparer.OrdinalIgnoreCase);
            var copyJobs = new List<(string from, string to)>();
            var appended = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // add items that became their own item
            int nAppended = 0, nColours = 0, nSkipped = 0, coloursAdded = 0;
            var baseColourNow = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in addItems)
            {
                if (!act.TryGetValue(a.Key, out var p)) { Flag(a.Key, "not in the plan (packs changed since planning?): left out"); continue; }
                var kitColl = addFiles[a.C.Key];
                var matched = p.Colours.Where(c => c.Match != null).ToDictionary(c => c.L[0], c => c.Match[0]);
                Item m = p.Match != null && baseItems.TryGetValue(p.Match, out var mm) ? mm : null;
                switch (p.Action)
                {
                    case "skip":
                        nSkipped++;
                        if (m != null) where[a.Key] = (null, m.C.Name, m.Index, matched);
                        // the same as an item added earlier in this merge: it points there
                        else if (p.Match != null && where.TryGetValue(p.Match, out var twin)) where[a.Key] = twin;
                        break;
                    case "colours" when m != null:
                    {
                        var fresh = a.Tex.Keys.Where(l => !matched.ContainsKey(l)).ToList();
                        int now = baseColourNow.TryGetValue(m.Key, out var cn) ? cn : m.ColourCount;
                        if (now + fresh.Count > 26) { Flag(a.Key, $"colours: {now} + {fresh.Count} would pass 26, added as a new item instead"); goto case "newonly"; }
                        var t = ServerTarget(m.C);
                        var letters = new Dictionary<char, char>(matched);
                        foreach (var l in fresh) letters[l] = (char)('a' + now++);
                        baseColourNow[m.Key] = now;
                        AddColours(t, m, a, kitColl, fresh);
                        foreach (var l in fresh) foreach (var f in TexFiles(a, l)) copyJobs.Add((f, Path.Combine(t.Dir, "stream", Rename(f, m.Prop ? $"{m.C.Ped}_p_{m.C.Name}" : m.C.Full, m.Index, letters[l]))));
                        where[a.Key] = (t, m.C.Name, m.Index, letters); nColours++; coloursAdded += fresh.Count; t.Changed = true;
                        break;
                    }
                    case "newonly":
                    case "new":
                    case "colours":
                    {
                        var keep = (p.Action == "newonly" ? a.Tex.Keys.Where(l => !matched.ContainsKey(l)) : a.Tex.Keys).OrderBy(l => l).ToList();
                        if (a.Tex.Count > 0 && keep.Count == 0) { nSkipped++; break; }
                        var t = Place(a.C.Ped, a.Prefix);
                        int idx = t.Count.GetValueOrDefault(a.Prefix); t.Count[a.Prefix] = idx + 1;
                        var letters = new Dictionary<char, char>(); for (int i = 0; i < keep.Count; i++) letters[keep[i]] = (char)('a' + i);
                        if (a.Prop) AppendProp(t, a, kitColl, idx, keep); else AppendDrawable(t, a, kitColl, idx, keep);
                        string full = a.Prop ? $"{t.Ped}_p_{t.Name}" : t.Full;
                        foreach (var f in ItemFiles(a))
                        {
                            bool tex = f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase);
                            char l = tex ? LetterOf(f) : '\0';
                            if (tex && !letters.ContainsKey(l)) continue;
                            copyJobs.Add((f, Path.Combine(t.Dir, "stream", Rename(f, full, idx, tex ? letters[l] : '\0'))));
                        }
                        where[a.Key] = (t, t.Name, idx, letters); nAppended++; t.Changed = true; appended.Add(a.Key);
                        break;
                    }
                }
            }
            Directory.CreateDirectory(Path.Combine(newDir, "stream"));
            foreach (var (from, to) in copyJobs)
            {
                if (File.Exists(to)) { Flag(Path.GetFileName(to), "already exists in the output: not overwritten (two items mapped to one name)"); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(to)); SafeFile.Copy(from, to);
            }

            // alternates and first-person data of the added items, renamed to where the items now live
            var extraFiles = new Dictionary<string, List<(string type, string file)>>(StringComparer.OrdinalIgnoreCase);   // resource dir -> data files
            string MapKey(string ped, string coll, int comp, int index, bool prop)
            {
                var c = addFiles.Values.FirstOrDefault(x => x.Ped.Equals(ped, StringComparison.OrdinalIgnoreCase) && x.Name.Equals(coll, StringComparison.OrdinalIgnoreCase));
                if (c == null) return null;
                return $"{c.Ped}|{c.Name}|{(prop ? Packs.AnchorOfProp.Keys.ElementAt(comp) : Packs.CompPrefix[comp])}|{index}".ToLowerInvariant();
            }
            foreach (var r in addRes)
                foreach (var alt in r.Alternates)
                {
                    var d = new XmlDocument(); d.Load(alt);
                    var perTarget = new Dictionary<string, XmlDocument>(StringComparer.OrdinalIgnoreCase);
                    foreach (XmlElement ped in d.SelectNodes("//peds/Item"))
                    {
                        var pedName = ped["name"]?.InnerText.Trim() ?? "";
                        foreach (XmlElement sw in ped.SelectNodes("switches/Item").OfType<XmlElement>().ToList())
                        {
                            var k = MapKey(pedName, sw["dlcNameHash"]?.InnerText.Trim() ?? "", int.Parse(sw["component"].GetAttribute("value")), int.Parse(sw["index"].GetAttribute("value")), false);
                            // only switches of items that were added as their own item: a skipped or colour-merged item uses
                            // the server item's own switches
                            if (k == null || !appended.Contains(k)) continue;
                            var w = where[k];
                            var n = (XmlElement)sw.Clone();
                            n["dlcNameHash"].InnerText = w.coll; n["index"].SetAttribute("value", w.index.ToString());
                            foreach (XmlElement s in n.SelectNodes("sourceAssets/Item").OfType<XmlElement>().ToList())
                            {
                                var sk = MapKey(pedName, s["dlcNameHash"]?.InnerText.Trim() ?? "", int.Parse(s["component"].GetAttribute("value")), int.Parse(s["index"].GetAttribute("value")), false);
                                if (sk == null) continue;   // the game's own items or another pack's: kept as they are
                                if (where.TryGetValue(sk, out var sw2)) { s["dlcNameHash"].InnerText = sw2.coll; s["index"].SetAttribute("value", sw2.index.ToString()); }
                                else s.ParentNode.RemoveChild(s);
                            }
                            if (!perTarget.TryGetValue(w.t.Dir, out var od))
                            {
                                od = new XmlDocument(); od.LoadXml("<?xml version=\"1.0\" encoding=\"UTF-8\"?><CAlternateVariations><peds/></CAlternateVariations>"); perTarget[w.t.Dir] = od;
                            }
                            var peds = od.SelectSingleNode("//peds");
                            var pe = peds.ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x["name"]?.InnerText == pedName);
                            if (pe == null) { pe = od.CreateElement("Item"); var nm = od.CreateElement("name"); nm.InnerText = pedName; pe.AppendChild(nm); pe.AppendChild(od.CreateElement("switches")); peds.AppendChild(pe); }
                            pe["switches"].AppendChild(od.ImportNode(n, true));
                        }
                    }
                    foreach (var (dir, od) in perTarget)
                    {
                        if (!extraFiles.TryGetValue(dir, out var l)) extraFiles[dir] = l = new();
                        var name = $"merge_alternates_{l.Count + 1}.meta"; SafeFile.Save(od, Path.Combine(dir, name)); l.Add(("ALTERNATE_VARIATIONS_FILE", name));
                    }
                }
            foreach (var r in addRes)
                foreach (var fp in r.FirstPerson)
                {
                    var d = new XmlDocument(); d.PreserveWhitespace = true; d.Load(fp);
                    var keepFor = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    foreach (XmlElement an in d.SelectNodes("//assetName").OfType<XmlElement>().ToList())
                    {
                        var v = an.InnerText.Trim(); int sl = v.IndexOf('/'); var it = an.ParentNode as XmlElement;
                        var c = sl < 0 ? null : addFiles.Values.FirstOrDefault(x => x.Full.Equals(v[..sl], StringComparison.OrdinalIgnoreCase));
                        var pr = c == null ? null : Packs.Parse(v[(sl + 1)..]);
                        string k = pr == null ? null : $"{c.Ped}|{c.Name}|{pr.Value.prefix}|{pr.Value.index}".ToLowerInvariant();
                        if (k == null || !appended.Contains(k)) { it?.ParentNode?.RemoveChild(it); continue; }
                        var w = where[k];
                        var rest = v[(sl + 1)..];
                        an.InnerText = $"{c.Ped}_{w.coll}/{rest[..pr.Value.at]}{w.index:000}{rest[(pr.Value.at + 3)..]}";
                        keepFor[w.t.Dir] = keepFor.GetValueOrDefault(w.t.Dir) + 1;
                    }
                    if (keepFor.Count == 0) continue;
                    if (keepFor.Count > 1) Flag(r.Name, "first-person data covers items that went to different resources: written to the first only");
                    var dir = keepFor.Keys.First();
                    if (!extraFiles.TryGetValue(dir, out var l)) extraFiles[dir] = l = new();
                    var name = $"merge_first_person_{l.Count + 1}.meta"; SafeFile.Save(d, Path.Combine(dir, name)); l.Add(("PED_FIRST_PERSON_ALTERNATE_DATA", name));
                }

            // write the changed collections
            foreach (var t in targets.Values.Where(t => t.Changed))
            {
                FixCounts(t.Ymt);
                Directory.CreateDirectory(Path.GetDirectoryName(t.YmtFile));
                SafeFile.WriteAllBytes(t.YmtFile, XmlMeta.GetData(t.Ymt, MetaFormat.RSC, ""));
                t.Meta.Save(t.MetaFile);
            }
            foreach (var (dir, list) in extraFiles.Where(x => x.Key != newDir))
                SafeFile.AppendAllText(Path.Combine(dir, "fxmanifest.lua"), "\n-- added by PureFX merge (items of other packs appended at the end)\n" +
                    "files {\n" + string.Concat(list.Select(x => $"  '{x.file}',\n")) + "}\n" + string.Concat(list.Select(x => $"data_file '{x.type}' '{x.file}'\n")));
            var newUsed = newColls.Where(t => t.Changed).ToList();
            if (newUsed.Count > 0)
            {
                var metas = newUsed.Select(t => Path.GetFileName(t.MetaFile)).ToList();
                var ex = extraFiles.GetValueOrDefault(newDir) ?? new();
                SafeFile.WriteAllText(Path.Combine(newDir, "fxmanifest.lua"),
                    "fx_version 'cerulean'\ngame 'gta5'\n-- Items added by PureFX merge that could not go into the last server collection. Start it after every clothing pack.\n" +
                    "files {\n" + string.Concat(metas.Concat(ex.Select(x => x.file)).Select(m => $"  '{m}',\n")) + "}\n" +
                    string.Concat(metas.Select(m => $"data_file 'SHOP_PED_APPAREL_META_FILE' '{m}'\n")) + string.Concat(ex.Select(x => $"data_file '{x.type}' '{x.file}'\n")));
            }
            else if (Directory.Exists(newDir)) Directory.Delete(newDir, true);

            // start order: the server's packs (changed ones from the output), then the merge's own resource
            var start = baseRes.Select(r => copies.TryGetValue(r.Name, out var d) ? d : r.Dir).ToList();
            if (newUsed.Count > 0) start.Add(newDir);
            SafeFile.WriteAllLines(Path.Combine(outRoot, "packs.txt"), start);

            // proof: every server file still there with the same bytes (only the changed .ymt, shop meta and fxmanifest
            // differ), every server item keeps its number and colours, the output passes the pack check
            int same = 0, bad = 0;
            foreach (var (name, d) in copies)
            {
                var r = baseRes.First(x => x.Name == name);
                var changed = new HashSet<string>(targets.Values.Where(t => t.Changed && t.Dir == d).SelectMany(t => new[] { t.YmtFile, t.MetaFile }).Append(Path.Combine(d, "fxmanifest.lua")), StringComparer.OrdinalIgnoreCase);
                foreach (var f in Packs.FilesOf(r.Dir))
                {
                    var o = Path.Combine(d, Path.GetRelativePath(r.Dir, f));
                    if (changed.Contains(o)) continue;
                    if (File.Exists(o) && Hash(o) == Hash(f)) same++; else { bad++; Flag(Path.GetFileName(f), "server file changed or missing after the merge"); }
                }
            }
            var outRes = Packs.Read(start, Flag);
            foreach (var oc in outRes.SelectMany(r => r.Collections)) Packs.Check(oc, Flag);
            foreach (var bc in order)
            {
                var oc = outRes.SelectMany(r => r.Collections).FirstOrDefault(c => c.Key == bc.Key);
                if (oc == null) { bad++; Flag(bc.Name, "server collection missing after the merge"); continue; }
                foreach (var (k, n) in bc.Drawables)
                {
                    if (oc.Drawables.GetValueOrDefault(k) < n) { bad++; Flag($"{bc.Name}:{k}", "server drawables lost"); continue; }
                    for (int i = 0; i < n; i++) if (oc.Colours[k][i] < bc.Colours[k][i]) { bad++; Flag($"{bc.Name}:{k}:{i}", "server colours lost"); }
                }
                foreach (var (k, n) in bc.Props) if (oc.Props.GetValueOrDefault(k) < n) { bad++; Flag($"{bc.Name}:{k}", "server props lost"); }
            }
            foreach (var g in outRes.SelectMany(r => r.Collections).GroupBy(c => c.Ped))
                if (g.Count() > C.MaxCollections) Flag("*", $"{g.Key}: {g.Count()} add-on collections after the merge, over the limit of {C.MaxCollections} (more can crash players)");
            Say($"merge: {nAppended} items added ({targets.Values.Count(t => t.Changed && !t.New)} server collection(s) extended, {newUsed.Count} new collection(s)), {coloursAdded} colours added to {nColours} server items, {nSkipped} left out");
            Say($"proof: {same} server files byte for byte the same, {bad} problems; start order in {Path.Combine(outRoot, "packs.txt")}");
            // where every item of the added packs is now (collection, number, its colour letters there): appended items,
            // colour-merged ones and left-out duplicates (their server twin), for data that names items (wardrobe maps)
            var placed = where.ToDictionary(kv => kv.Key, kv => new { coll = kv.Value.coll, index = kv.Value.index, appended = appended.Contains(kv.Key),
                letters = kv.Value.letters.ToDictionary(x => x.Key.ToString(), x => x.Value.ToString()) });
            SafeFile.WriteAllText(Path.Combine(C.Out, "merge_report.json"), JsonSerializer.Serialize(new { report, start, flags, placed }, Json));
            return bad > 0 ? 2 : 0;
        }

        static string Hash(string f) { using var s = File.OpenRead(f); return Convert.ToHexString(SHA1.HashData(s)); }

        static IEnumerable<string> ItemFiles(Item a) => a.C.Files.Where(f =>
        {
            var n = Path.GetFileName(f); int k = n.IndexOf('^'); var p = k < 0 ? null : Packs.Parse(n[(k + 1)..]);
            return p != null && p.Value.prefix == a.Prefix && p.Value.index == a.Index;
        });

        static IEnumerable<string> TexFiles(Item a, char l) => ItemFiles(a).Where(f => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) && LetterOf(f) == l);

        /// <summary>The colour letter of a texture file (jbib_diff_005_c_uni.ytd -> c).</summary>
        static char LetterOf(string f)
        {
            var n = Path.GetFileName(f); var rest = n[(n.IndexOf('^') + 1)..]; var p = Packs.Parse(rest).Value;
            int i = p.at + 3; return i + 1 < rest.Length && rest[i] == '_' ? char.ToLowerInvariant(rest[i + 1]) : '\0';
        }

        /// <summary>A file of an item under its new collection, number and (textures) colour letter.</summary>
        static string Rename(string f, string full, int index, char letter)
        {
            var n = Path.GetFileName(f); var rest = n[(n.IndexOf('^') + 1)..]; var (_, _, at) = Packs.Parse(rest).Value;
            var tail = rest[(at + 3)..];
            if (letter != '\0' && tail.Length >= 2 && tail[0] == '_') tail = "_" + letter + tail[2..];
            return $"{full}^{rest[..at]}{index:000}{tail}";
        }

        static XmlElement CompData(XmlDocument y, int k, bool create)
        {
            var root = y.DocumentElement;
            var avail = root["availComp"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            var arr = root["aComponentData3"]; var items = arr.ChildNodes.OfType<XmlElement>().ToList();
            if (avail[k] != 255) return items[avail[k]];
            if (!create) return null;
            // a component the collection did not have: inserted in component order, the index list rebuilt
            var item = y.CreateElement("Item"); var nat = y.CreateElement("numAvailTex"); nat.SetAttribute("value", "0"); item.AppendChild(nat);
            var dd = y.CreateElement("aDrawblData3"); dd.SetAttribute("itemType", "CPVDrawblData"); item.AppendChild(dd);
            var present = Enumerable.Range(0, 12).Where(c => avail[c] != 255).ToList();
            int pos = present.Count(c => c < k);
            if (pos < items.Count) arr.InsertBefore(item, items[pos]); else arr.AppendChild(item);
            present.Add(k); present.Sort();
            var av = Enumerable.Repeat("255", 12).ToArray(); for (int s = 0; s < present.Count; s++) av[present[s]] = s.ToString();
            root["availComp"].InnerText = string.Join(" ", av);
            return item;
        }

        static void AppendDrawable(Target t, Item a, Collection kit, int idx, List<char> keep)
        {
            int k = Array.IndexOf(Packs.CompPrefix, a.Prefix);
            var src = CompData(kit.Ymt, k, false)["aDrawblData3"].ChildNodes.OfType<XmlElement>().ElementAt(a.Index);
            var n = (XmlElement)t.Ymt.ImportNode(src, true);
            var tex = n["aTexData"]; var texItems = tex.ChildNodes.OfType<XmlElement>().ToList();
            foreach (var x in texItems) tex.RemoveChild(x);
            for (int i = 0; i < texItems.Count; i++) if (keep.Contains((char)('a' + i))) tex.AppendChild(texItems[i]);
            if (keep.Count == 0 && texItems.Count > 0) tex.AppendChild(texItems[0]);
            CompData(t.Ymt, k, true)["aDrawblData3"].AppendChild(n);
            // component info: the item's own, renumbered; placed after the last info of its component
            var info = kit.Ymt.DocumentElement["compInfos"].ChildNodes.OfType<XmlElement>()
                .FirstOrDefault(x => x["pedXml_compIdx"].GetAttribute("value") == k.ToString() && x["pedXml_drawblIdx"].GetAttribute("value") == a.Index.ToString());
            if (info != null)
            {
                var ni = (XmlElement)t.Ymt.ImportNode(info, true); ni["pedXml_drawblIdx"].SetAttribute("value", idx.ToString());
                var infos = t.Ymt.DocumentElement["compInfos"];
                var after = infos.ChildNodes.OfType<XmlElement>().LastOrDefault(x => int.Parse(x["pedXml_compIdx"].GetAttribute("value")) <= k);
                if (after != null) infos.InsertAfter(ni, after); else infos.PrependChild(ni);
            }
            ShopEntries(t, kit, "pedComponents", a, idx);
        }

        static void AddColours(Target t, Item m, Item a, Collection kit, List<char> fresh)
        {
            if (m.Prop)
            {
                var (anchor, meta) = PropNodes(t.Ymt, m.Prefix, m.Index);
                var counts = anchor["props"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToList();
                counts[m.Index] = (int.Parse(counts[m.Index]) + fresh.Count).ToString(); anchor["props"].InnerText = string.Join(" ", counts);
                var td = meta?["texData"]; var last = td?.ChildNodes.OfType<XmlElement>().LastOrDefault();
                if (last != null) foreach (var _ in fresh) td.AppendChild(last.Clone());
                return;
            }
            int k = Array.IndexOf(Packs.CompPrefix, m.Prefix);
            var d = CompData(t.Ymt, k, false)["aDrawblData3"].ChildNodes.OfType<XmlElement>().ElementAt(m.Index);
            var srcTex = CompData(kit.Ymt, k, false)["aDrawblData3"].ChildNodes.OfType<XmlElement>().ElementAt(a.Index)["aTexData"].ChildNodes.OfType<XmlElement>().ToList();
            var own = d["aTexData"].ChildNodes.OfType<XmlElement>().LastOrDefault();
            foreach (var l in fresh)
            {
                int i = l - 'a';
                // the kit's own texture entry for that colour (texId = skin-tone use), else a copy of the server item's last
                var src = i < srcTex.Count ? (XmlElement)t.Ymt.ImportNode(srcTex[i], true) : (XmlElement)own.Clone();
                d["aTexData"].AppendChild(src);
            }
        }

        static (XmlElement anchor, XmlElement meta) PropNodes(XmlDocument y, string slot, int index)
        {
            var pi = y.DocumentElement["propInfo"]; var anchorName = Packs.AnchorOfProp[slot]; int aid = AnchorOrder.IndexOf(anchorName);
            var anchor = pi["aAnchors"].ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x["anchor"].InnerText.Trim() == anchorName);
            var meta = pi["aPropMetaData"].ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x["anchorId"].GetAttribute("value") == aid.ToString() && x["propId"].GetAttribute("value") == index.ToString());
            return (anchor, meta);
        }

        static void AppendProp(Target t, Item a, Collection kit, int idx, List<char> keep)
        {
            var (kanchor, kmeta) = PropNodes(kit.Ymt, a.Prefix, a.Index);
            var pi = t.Ymt.DocumentElement["propInfo"]; var anchorName = Packs.AnchorOfProp[a.Prefix]; int aid = AnchorOrder.IndexOf(anchorName);
            var anchors = pi["aAnchors"];
            var anchor = anchors.ChildNodes.OfType<XmlElement>().FirstOrDefault(x => x["anchor"].InnerText.Trim() == anchorName);
            if (anchor == null)
            {
                anchor = t.Ymt.CreateElement("Item"); var pr = t.Ymt.CreateElement("props"); anchor.AppendChild(pr); var an = t.Ymt.CreateElement("anchor"); an.InnerText = anchorName; anchor.AppendChild(an);
                var after = anchors.ChildNodes.OfType<XmlElement>().LastOrDefault(x => AnchorOrder.IndexOf(x["anchor"].InnerText.Trim()) < aid);
                if (after != null) anchors.InsertAfter(anchor, after); else anchors.PrependChild(anchor);
            }
            var counts = anchor["props"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToList();
            while (counts.Count < idx) counts.Add("1");
            counts.Add(Math.Max(1, keep.Count).ToString()); anchor["props"].InnerText = string.Join(" ", counts);
            if (kmeta != null)
            {
                var n = (XmlElement)t.Ymt.ImportNode(kmeta, true); n["propId"].SetAttribute("value", idx.ToString());
                var td = n["texData"];
                if (td != null)
                {
                    var items = td.ChildNodes.OfType<XmlElement>().ToList(); foreach (var x in items) td.RemoveChild(x);
                    for (int i = 0; i < items.Count; i++) if (keep.Contains((char)('a' + i))) td.AppendChild(items[i]);
                    if (td.ChildNodes.Count == 0 && items.Count > 0) td.AppendChild(items[0]);
                }
                pi["aPropMetaData"].AppendChild(n);
            }
            ShopEntries(t, kit, "pedProps", a, idx);
        }

        /// <summary>Shop meta entries of an added item, renumbered (most packs have none).</summary>
        static void ShopEntries(Target t, Collection kit, string list, Item a, int idx)
        {
            var src = kit.Meta?.DocumentElement?[list]; if (src == null) return;
            var dst = t.Meta.DocumentElement[list]; if (dst == null) { dst = t.Meta.CreateElement(list); t.Meta.DocumentElement.AppendChild(dst); }
            foreach (XmlElement it in src.ChildNodes.OfType<XmlElement>())
            {
                bool mine = list == "pedComponents"
                    ? it["eCompType"]?.InnerText.Trim() == CompType[Array.IndexOf(Packs.CompPrefix, a.Prefix)] && it["localDrawableIndex"]?.GetAttribute("value") == a.Index.ToString()
                    : it["eAnchorPoint"]?.InnerText.Trim() == Packs.AnchorOfProp[a.Prefix] && it["localPropIndex"]?.GetAttribute("value") == a.Index.ToString();
                if (!mine) continue;
                var n = (XmlElement)t.Meta.ImportNode(it, true); int delta = idx - a.Index;
                foreach (var fld in list == "pedComponents" ? new[] { "localDrawableIndex", "drawableIndex" } : new[] { "localPropIndex", "propIndex" })
                    if (n[fld] != null && int.TryParse(n[fld].GetAttribute("value"), out var v)) n[fld].SetAttribute("value", (v + delta).ToString());
                dst.AppendChild(n);
            }
        }

        /// <summary>numAvailTex per component and numAvailProps, recounted after items were added.</summary>
        static void FixCounts(XmlDocument y)
        {
            var root = y.DocumentElement;
            foreach (XmlElement c in root["aComponentData3"].ChildNodes.OfType<XmlElement>())
                c["numAvailTex"].SetAttribute("value", (c["aDrawblData3"].ChildNodes.OfType<XmlElement>().Sum(d => d["aTexData"].ChildNodes.OfType<XmlElement>().Count()) & 0xFF).ToString());
            var pi = root["propInfo"];
            if (pi?["numAvailProps"] != null) pi["numAvailProps"].SetAttribute("value", (pi["aPropMetaData"].ChildNodes.OfType<XmlElement>().Count() & 0xFF).ToString());
        }

        static XmlDocument EmptyYmt(XmlDocument template, string name)
        {
            var y = (XmlDocument)template.Clone(); var root = y.DocumentElement; root.SetAttribute("name", name);
            root["availComp"].InnerText = string.Join(" ", Enumerable.Repeat("255", 12));
            foreach (var n in new[] { "aComponentData3", "aSelectionSets", "compInfos" }) root[n]?.RemoveAll();
            root["aComponentData3"].SetAttribute("itemType", "CPVComponentData"); root["aSelectionSets"]?.SetAttribute("itemType", "CPedSelectionSet"); root["compInfos"].SetAttribute("itemType", "CComponentInfo");
            var pi = root["propInfo"];
            pi["aPropMetaData"].RemoveAll(); pi["aPropMetaData"].SetAttribute("itemType", "CPedPropMetaData");
            pi["aAnchors"].RemoveAll(); pi["aAnchors"].SetAttribute("itemType", "CAnchorProps");
            pi["numAvailProps"].SetAttribute("value", "0");
            root["dlcName"].InnerText = $"hash_{JenkHash.GenHash(name.ToLowerInvariant()):X8}";
            return y;
        }

        static XmlDocument EmptyMeta(string ped, string name)
        {
            var d = new XmlDocument();
            d.LoadXml($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><ShopPedApparel><pedName>{ped}</pedName><dlcName>{name}</dlcName><fullDlcName>{ped}_{name}</fullDlcName><eCharacter>SCR_CHAR_MULTIPLAYER</eCharacter><creatureMetaData></creatureMetaData><pedOutfits/><pedComponents/><pedProps/></ShopPedApparel>");
            return d;
        }
    }
}
