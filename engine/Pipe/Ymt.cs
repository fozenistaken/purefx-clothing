using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>Writes the .ymt (CPedVariationInfo) of an add-on collection holding N drawables of one component, each
    /// copied from a plain drawable of a template collection (same flags as a pack the game already loads). Built as
    /// CodeWalker XML and converted with CodeWalker.</summary>
    public static class YmtWriter
    {
        /// <param name="texCounts">textures per drawable (arms: 1 each; shirts: the colours)</param>
        public static byte[] Build(string templateYmt, string collection, int component, int[] texCounts) =>
            Build(templateYmt, collection, new[] { (component, texCounts) });

        public static byte[] Collection(string templateYmt, string collection, params (int component, int[] colours, char lod, string race)[] parts)
        {
            var used = parts.Where(p => p.colours.Length > 0).ToArray();
            return used.All(p => Fits(templateYmt, p.component))
                ? Build(templateYmt, collection, used.Select(p => (p.component, p.colours)).ToArray())
                : YmtAdd.Build(collection, used.SelectMany(p => p.colours.Select(n => new YmtPiece(Packs.CompPrefix[p.component], p.lod, Enumerable.Repeat(p.race, n).ToList()))).ToList());
        }

        public static bool Fits(string templateYmt, int component)
        {
            if (string.IsNullOrEmpty(templateYmt) || !File.Exists(templateYmt)) return false;
            var ty = new YmtFile(); ty.Load(File.ReadAllBytes(templateYmt));
            var tdoc = new XmlDocument(); tdoc.LoadXml(MetaXml.GetXml(ty, out _));
            try { Plain(tdoc.DocumentElement, component); return true; } catch (Exception) { return false; }
        }

        /// <summary>Several components in one collection (e.g. undershirts and the gloves-with-chest-V arms), so no new
        /// collection is needed (a male add-on collection more than ten can crash players).</summary>
        public static byte[] Build(string templateYmt, string collection, (int component, int[] texCounts)[] parts)
        {
            parts = parts.Where(p => p.texCounts.Length > 0).OrderBy(p => p.component).ToArray();
            if (parts.Length == 0) throw new ArgumentException("no drawables");
            var ty = new YmtFile(); ty.Load(File.ReadAllBytes(templateYmt));
            var tdoc = new XmlDocument(); tdoc.LoadXml(MetaXml.GetXml(ty, out _));
            var troot = tdoc.DocumentElement;
            var doc = new XmlDocument(); doc.AppendChild(doc.CreateXmlDeclaration("1.0", "UTF-8", null));
            var root = doc.CreateElement("CPedVariationInfo"); root.SetAttribute("name", collection); doc.AppendChild(root);
            foreach (var n in new[] { "bHasTexVariations", "bHasDrawblVariations", "bHasLowLODs", "bIsSuperLOD" }) root.AppendChild(doc.ImportNode(troot[n], true));
            var av = Enumerable.Repeat("255", 12).ToArray(); for (int i = 0; i < parts.Length; i++) av[parts[i].component] = i.ToString();
            Add(doc, root, "availComp", string.Join(" ", av));
            var comps = Arr(doc, root, "aComponentData3", "CPVComponentData");
            var infoItems = new List<XmlElement>();
            foreach (var (component, texCounts) in parts)
            {
                if (texCounts.Length > 255) throw new ArgumentException("at most 255 drawables of a component per collection");
                var (td, ttex, tci) = Plain(troot, component);
                var ci = doc.CreateElement("Item"); comps.AppendChild(ci);
                AddV(doc, ci, "numAvailTex", (texCounts.Sum() & 0xFF).ToString());
                var draws = Arr(doc, ci, "aDrawblData3", "CPVDrawblData");
                foreach (int n in texCounts)
                {
                    var d = doc.CreateElement("Item"); draws.AppendChild(d);
                    AddV(doc, d, "propMask", Val(td["propMask"])); AddV(doc, d, "numAlternatives", "0");
                    var tex = Arr(doc, d, "aTexData", "CPVTextureData");
                    for (int k = 0; k < n; k++)
                    {
                        var t = doc.CreateElement("Item"); tex.AppendChild(t);
                        if (component == 3) { AddV(doc, t, "texId", Val(ttex["texId"])); AddV(doc, t, "distribution", Val(ttex["distribution"])); }
                        else { AddV(doc, t, "texId", "0"); AddV(doc, t, "distribution", "255"); }
                    }
                    var cl = doc.CreateElement("clothData"); d.AppendChild(cl); var oc = doc.CreateElement("ownsCloth"); oc.SetAttribute("value", "false"); cl.AppendChild(oc);
                }
                for (int i = 0; i < texCounts.Length; i++)
                {
                    var it = (XmlElement)doc.ImportNode(tci, true);
                    it["pedXml_compIdx"].SetAttribute("value", component.ToString()); it["pedXml_drawblIdx"].SetAttribute("value", i.ToString());
                    infoItems.Add(it);
                }
            }
            Arr(doc, root, "aSelectionSets", "CPedSelectionSet");
            var infos = Arr(doc, root, "compInfos", "CComponentInfo"); foreach (var it in infoItems) infos.AppendChild(it);
            var pi = doc.CreateElement("propInfo"); root.AppendChild(pi);
            AddV(doc, pi, "numAvailProps", "0"); Arr(doc, pi, "aPropMetaData", "CPedPropMetaData"); Arr(doc, pi, "aAnchors", "CAnchorProps");
            Add(doc, root, "dlcName", $"hash_{JenkHash.GenHash(collection.ToLowerInvariant()):X8}");
            return XmlMeta.GetData(doc, MetaFormat.RSC, "");
        }

        /// <summary>The template's plain drawable of a component: its data, first texture and component info.</summary>
        static (XmlElement td, XmlElement ttex, XmlElement tci) Plain(XmlElement troot, int component)
        {
            var avail = troot["availComp"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            if (avail[component] == 255) throw new Exception($"template has no component {component}");
            var tcomp = troot["aComponentData3"].ChildNodes.OfType<XmlElement>().ElementAt(avail[component]);
            var tdraws = tcomp["aDrawblData3"].ChildNodes.OfType<XmlElement>().ToList();
            int ti = -1;
            for (int i = 0; i < tdraws.Count && ti < 0; i++)
            {
                var d = tdraws[i]; var tex = d["aTexData"].ChildNodes.OfType<XmlElement>().ToList();
                bool plain = Val(d["numAlternatives"]) == "0" && d["clothData"]["ownsCloth"].GetAttribute("value") == "false";
                if (component == 3) { if (i == 0 && plain && tex.Count == 1) ti = 0; else break; }
                else if (plain && tex.All(t => Val(t["texId"]) == "0")) ti = i;
            }
            if (ti < 0) throw new Exception("template has no plain drawable for component " + component);
            var td = tdraws[ti];
            var tci = troot["compInfos"].ChildNodes.OfType<XmlElement>().FirstOrDefault(x => Val(x["pedXml_compIdx"]) == component.ToString() && Val(x["pedXml_drawblIdx"]) == ti.ToString())
                ?? throw new Exception("template has no component info for its drawable");
            return (td, td["aTexData"].ChildNodes.OfType<XmlElement>().First(), tci);
        }

        static string Val(XmlElement e) => e.GetAttribute("value");
        static void Add(XmlDocument d, XmlElement p, string n, string text) { var e = d.CreateElement(n); e.InnerText = text; p.AppendChild(e); }
        static void AddV(XmlDocument d, XmlElement p, string n, string v) { var e = d.CreateElement(n); e.SetAttribute("value", v); p.AppendChild(e); }
        static XmlElement Arr(XmlDocument d, XmlElement p, string n, string type) { var e = d.CreateElement(n); e.SetAttribute("itemType", type); p.AppendChild(e); return e; }
    }
}
