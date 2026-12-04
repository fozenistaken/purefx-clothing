using System.Text;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public sealed class LockedCombine
    {
        sealed record Source(Collection C, string Prefix, int Index);

        readonly Dictionary<(string ped, string name), SortedDictionary<string, List<Source>>> slots = new();
        public readonly Dictionary<string, Combine.Placement> Place = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<(string ped, string name, List<Collection> colls)> Chunks = new();
        public int Kept, Added, Empty;

        public LockedCombine(List<Collection> input, Layout layout, Dictionary<PieceKey, Contents> prints, Combine.Options o, Action<string, string> flag)
        {
            var colls = new List<Collection>();
            foreach (var c in input)
                if (Place.ContainsKey(c.Key)) flag(c.Name, "collection name used twice for one ped: the second copy is left out");
                else { Place[c.Key] = new Combine.Placement { Pieces = new() }; colls.Add(c); }

            var pieces = colls.SelectMany(c => c.Drawables.Concat(c.Props).SelectMany(d => Enumerable.Range(0, d.Value).Select(i => new Source(c, d.Key, i)))).ToList();
            PieceKey Key(Source s) => new(s.C.Ped[3], s.C.Name, s.Prefix, s.Index);
            var ids = pieces.ToDictionary(s => s, s => Layout.IdOf(prints, Key(s)));
            var match = Layout.Match(layout, pieces.Select(s => (ids[s], Key(s).Gender.ToString(), Key(s).SlotText, Layout.ContentsOf(prints, Key(s)).Files)));

            foreach (var c in layout.Collections) Open(Paths.Ped(c.G[0]), c.Name, colls);
            foreach (var p in layout.Pieces.Values)
            {
                var list = SlotOf(Paths.Ped(p.G[0]), p.Collection, p.Comp, colls);
                while (list.Count <= p.Index) list.Add(null);
            }
            foreach (var s in pieces.Where(s => match.ContainsKey(ids[s])))
            {
                var at = layout.Pieces[match[ids[s]]];
                Put(s, Paths.Ped(at.G[0]), Find(Paths.Ped(at.G[0]), at.Collection), at.Index);
                Kept++;
            }
            foreach (var s in pieces.Where(s => !match.ContainsKey(ids[s])))
            {
                string ped = s.C.Ped, name = NameFor(ped, s.Prefix, o);
                var list = SlotOf(ped, name, s.Prefix, colls);
                list.Add(null);
                Put(s, ped, name, list.Count - 1);
                Added++;
            }
            Empty = slots.Values.SelectMany(v => v.Values).Sum(l => l.Count(x => x == null));
            foreach (var pl in Place.Values) pl.NewName = pl.Pieces.Values.Select(x => x.name).FirstOrDefault() ?? Chunks.FirstOrDefault().name;
        }

        string Find(string ped, string name) => slots.Keys.First(k => k.ped == ped && k.name.Equals(name, StringComparison.OrdinalIgnoreCase)).name;

        void Open(string ped, string name, List<Collection> colls)
        {
            if (slots.Keys.Any(k => k.ped == ped && k.name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
            slots[(ped, name)] = new(StringComparer.Ordinal);
            Chunks.Add((ped, name, colls.Where(c => c.Ped == ped).ToList()));
        }

        List<Source> SlotOf(string ped, string name, string prefix, List<Collection> colls)
        {
            Open(ped, name, colls);
            var all = slots[(ped, Find(ped, name))];
            return all.TryGetValue(prefix, out var l) ? l : all[prefix] = new();
        }

        void Put(Source s, string ped, string name, int index)
        {
            slots[(ped, name)][s.Prefix][index] = s;
            Place[s.C.Key].Pieces[(s.Prefix, s.Index)] = (name, index);
        }

        string NameFor(string ped, string prefix, Combine.Options o)
        {
            int Count(string name) => slots[(ped, name)].TryGetValue(prefix, out var l) ? l.Count : 0;
            var mine = Chunks.Where(c => c.ped == ped).Select(c => c.name).ToList();
            int last = mine.FindLastIndex(n => Count(n) > 0);
            var free = mine.Skip(Math.Max(0, last)).FirstOrDefault(n => Count(n) < o.MaxPerCollection);
            if (free != null) return free;
            for (int i = 1; ; i++)
            {
                var name = $"{o.OutName}_{ped[3]}{i}";
                if (!mine.Contains(name, StringComparer.OrdinalIgnoreCase)) return name;
            }
        }

        internal static YmtPiece EmptyPiece(string prefix) => new(prefix, 'u', new() { "uni" });

        public byte[] Ymt(string ped, string name, Action<string, string> flag)
        {
            var mine = slots[(ped, name)];
            var used = mine.Values.SelectMany(l => l).Where(s => s != null).Select(s => s.C).Distinct().ToList();
            bool Any(string field) => used.Any(c => c.Ymt.DocumentElement[field]?.GetAttribute("value") == "true");
            if (used.Any(c => c.Ymt.DocumentElement["aSelectionSets"]?.ChildNodes.OfType<XmlElement>().Any() == true)) flag(name, "a merged collection has selection sets: they are dropped (rare; check the pack)");
            var comps = Enumerable.Range(0, 12).Where(k => mine.ContainsKey(Packs.CompPrefix[k]) && mine[Packs.CompPrefix[k]].Count > 0).ToList();
            var sb = new StringBuilder();
            sb.Append($"<CPedVariationInfo name=\"{name}\"><bHasTexVariations value=\"true\" /><bHasDrawblVariations value=\"true\" /><bHasLowLODs value=\"{(Any("bHasLowLODs") ? "true" : "false")}\" /><bIsSuperLOD value=\"{(Any("bIsSuperLOD") ? "true" : "false")}\" />");
            sb.Append($"<availComp>{string.Join(" ", Enumerable.Range(0, 12).Select(k => comps.Contains(k) ? comps.IndexOf(k) : 255))}</availComp><aComponentData3 itemType=\"CPVComponentData\">");
            foreach (var k in comps)
            {
                var draws = mine[Packs.CompPrefix[k]].Select(s => s == null ? YmtAdd.Drawable(EmptyPiece(Packs.CompPrefix[k])) : Combine.Comp(s.C, k)["aDrawblData3"].ChildNodes.OfType<XmlElement>().ElementAt(s.Index).OuterXml).ToList();
                int colours = draws.Sum(d => { var x = new XmlDocument(); x.LoadXml(d); return x.DocumentElement["aTexData"].ChildNodes.OfType<XmlElement>().Count(); });
                sb.Append($"<Item><numAvailTex value=\"{colours & 0xFF}\" /><aDrawblData3 itemType=\"CPVDrawblData\">{string.Concat(draws)}</aDrawblData3></Item>");
            }
            sb.Append("</aComponentData3><aSelectionSets itemType=\"CPedSelectionSet\" /><compInfos itemType=\"CComponentInfo\">");
            foreach (var k in comps)
                for (int i = 0; i < mine[Packs.CompPrefix[k]].Count; i++)
                {
                    var s = mine[Packs.CompPrefix[k]][i];
                    var infos = s?.C.Ymt.DocumentElement["compInfos"].ChildNodes.OfType<XmlElement>()
                        .Where(x => x["pedXml_compIdx"].GetAttribute("value") == k.ToString() && x["pedXml_drawblIdx"].GetAttribute("value") == s.Index.ToString()).ToList();
                    if (infos == null || infos.Count == 0) sb.Append(YmtAdd.CompInfo(k, i));
                    else foreach (var info in infos) { var n = (XmlElement)info.CloneNode(true); n["pedXml_drawblIdx"].SetAttribute("value", i.ToString()); sb.Append(n.OuterXml); }
                }
            var anchors = Packs.AnchorOfProp.Keys.ToList();
            var metas = new StringBuilder(); var lists = new StringBuilder(); int count = 0;
            for (int a = 0; a < anchors.Count; a++)
            {
                if (!mine.TryGetValue(anchors[a], out var list) || list.Count == 0) continue;
                var colours = new List<string>();
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if (s == null) { metas.Append(YmtAdd.PropMeta(a, i, 1)); colours.Add("1"); count++; continue; }
                    var lists0 = s.C.PropColours[s.Prefix];
                    colours.Add((s.Index < lists0.Length ? lists0[s.Index] : 1).ToString());
                    foreach (var m in Combine.PropMeta(s.C).Where(m => m["anchorId"].GetAttribute("value") == a.ToString() && m["propId"].GetAttribute("value") == s.Index.ToString()))
                    { var n = (XmlElement)m.CloneNode(true); n["propId"].SetAttribute("value", i.ToString()); metas.Append(n.OuterXml); count++; }
                }
                lists.Append($"<Item><props>{string.Join(" ", colours)}</props><anchor>{Packs.AnchorOfProp[anchors[a]]}</anchor></Item>");
            }
            sb.Append($"</compInfos><propInfo><numAvailProps value=\"{count & 0xFF}\" /><aPropMetaData itemType=\"CPedPropMetaData\">{metas}</aPropMetaData><aAnchors itemType=\"CAnchorProps\">{lists}</aAnchors></propInfo>");
            sb.Append($"<dlcName>hash_{JenkHash.GenHash(name.ToLowerInvariant()):X8}</dlcName></CPedVariationInfo>");
            var doc = new XmlDocument(); doc.LoadXml(sb.ToString());
            return XmlMeta.GetData(doc, MetaFormat.RSC, "");
        }

        public void WriteEmpty(string ped, string name, string stream, bool keep)
        {
            foreach (var (prefix, list) in slots[(ped, name)])
                for (int i = 0; i < list.Count; i++)
                    if (list[i] == null) EmptyFiles(Path.Combine(stream, $"{ped}{(prefix.StartsWith("p_") ? "_p" : "")}_{name}^{prefix}"), prefix, i, keep);
        }

        internal static void EmptyFiles(string stem, string prefix, int index, bool keep = false)
        {
            bool prop = prefix.StartsWith("p_");
            string ydd = $"{stem}_{index:000}{(prop ? "" : "_u")}.ydd", ytd = $"{stem}_diff_{index:000}_a{(prop ? "" : "_uni")}.ytd";
            if (!(keep && File.Exists(ydd))) SafeFile.WriteAllBytes(ydd, EmptyModel.Ydd($"{prefix}_{index:000}"));
            if (!(keep && File.Exists(ytd))) SafeFile.WriteAllBytes(ytd, EmptyModel.Ytd());
        }
    }

    public static class EmptyModel
    {
        public static byte[] Ydd(string name)
        {
            var corner = new[] { (0f, 0f), (0.001f, 0f), (0f, 0.001f) }.Select(c => new PedVertex { P = new SharpDX.Vector3(c.Item1, 0, c.Item2), N = SharpDX.Vector3.UnitY }).ToList();
            return PedModel.Ydd(name, "empty", corner, new[] { 0, 1, 2 });
        }

        public static byte[] Ytd() => PedModel.Ytd("empty", Enumerable.Repeat((byte)128, 64).ToArray(), 4, 4);
    }
}
