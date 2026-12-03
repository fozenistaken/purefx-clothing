using System.Text;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public sealed record YmtPiece(string Comp, char Lod, List<string> Races);

    public static class YmtAdd
    {
        internal static readonly Dictionary<string, int> RaceId = new(StringComparer.OrdinalIgnoreCase) { ["uni"] = 0, ["whi"] = 1, ["bla"] = 2, ["chi"] = 3, ["lat"] = 4, ["ara"] = 5, ["kor"] = 8, ["pak"] = 10 };

        public static string Drawable(YmtPiece p) =>
            $"<Item><propMask value=\"{1 | (p.Lod == 'r' ? 0x10 : p.Lod == 'm' ? 0x20 : 0)}\" /><numAlternatives value=\"0\" /><aTexData itemType=\"CPVTextureData\">" +
            string.Concat(p.Races.Select(r => $"<Item><texId value=\"{RaceId.GetValueOrDefault(r ?? "uni")}\" /><distribution value=\"255\" /></Item>")) +
            "</aTexData><clothData><ownsCloth value=\"false\" /></clothData></Item>";

        public static string CompInfo(int comp, int index) =>
            "<Item><pedXml_audioID>none</pedXml_audioID><pedXml_audioID2 /><pedXml_expressionMods>0 0 0 0 0</pedXml_expressionMods><flags value=\"0\" />" +
            "<inclusions>0</inclusions><exclusions>0</exclusions><pedXml_vfxComps>PV_COMP_HEAD</pedXml_vfxComps><pedXml_flags value=\"0\" />" +
            $"<pedXml_compIdx value=\"{comp}\" /><pedXml_drawblIdx value=\"{index}\" /></Item>";

        public static string PropMeta(int anchor, int index, int colours) =>
            "<Item><audioId /><expressionMods>0 0 0 0 0</expressionMods><texData itemType=\"CPedPropTexData\">" +
            string.Concat(Enumerable.Range(0, colours).Select(i => "<Item><inclusions>0</inclusions><exclusions>0</exclusions>" +
                $"<texId value=\"{i}\" /><inclusionId value=\"0\" /><exclusionId value=\"0\" /><distribution value=\"255\" /></Item>")) +
            $"</texData><renderFlags /><propFlags value=\"0\" /><flags value=\"0\" /><anchorId value=\"{anchor}\" /><propId value=\"{index}\" /><stickyness value=\"0\" /></Item>";

        public static byte[] Build(string collection, IReadOnlyList<YmtPiece> pieces)
        {
            var comps = Enumerable.Range(0, 12).Select(k => pieces.Where(p => p.Comp == Packs.CompPrefix[k]).ToList()).ToList();
            var present = Enumerable.Range(0, 12).Where(k => comps[k].Count > 0).ToList();
            var slots = Packs.AnchorOfProp.Keys.ToList();
            var props = Enumerable.Range(0, slots.Count).Select(a => pieces.Where(p => p.Comp == slots[a]).ToList()).ToList();
            if (comps.Concat(props).Any(l => l.Count > 255)) throw new Exception($"{collection}: more than 255 pieces in one slot");
            var avail = Enumerable.Range(0, 12).Select(k => present.Contains(k) ? present.IndexOf(k) : 255);
            var sb = new StringBuilder();
            sb.Append($"<CPedVariationInfo name=\"{collection}\"><bHasTexVariations value=\"true\" /><bHasDrawblVariations value=\"true\" /><bHasLowLODs value=\"false\" /><bIsSuperLOD value=\"false\" />");
            sb.Append($"<availComp>{string.Join(" ", avail)}</availComp><aComponentData3 itemType=\"CPVComponentData\">");
            foreach (var k in present)
                sb.Append($"<Item><numAvailTex value=\"{comps[k].Sum(p => p.Races.Count) & 0xFF}\" /><aDrawblData3 itemType=\"CPVDrawblData\">{string.Concat(comps[k].Select(Drawable))}</aDrawblData3></Item>");
            sb.Append("</aComponentData3><aSelectionSets itemType=\"CPedSelectionSet\" /><compInfos itemType=\"CComponentInfo\">");
            foreach (var k in present) for (int i = 0; i < comps[k].Count; i++) sb.Append(CompInfo(k, i));
            sb.Append($"</compInfos><propInfo><numAvailProps value=\"{props.Sum(l => l.Count) & 0xFF}\" /><aPropMetaData itemType=\"CPedPropMetaData\">");
            for (int a = 0; a < slots.Count; a++) for (int i = 0; i < props[a].Count; i++) sb.Append(PropMeta(a, i, props[a][i].Races.Count));
            sb.Append("</aPropMetaData><aAnchors itemType=\"CAnchorProps\">");
            for (int a = 0; a < slots.Count; a++)
                if (props[a].Count > 0) sb.Append($"<Item><props>{string.Join(" ", props[a].Select(p => p.Races.Count))}</props><anchor>{Packs.AnchorOfProp[slots[a]]}</anchor></Item>");
            sb.Append($"</aAnchors></propInfo><dlcName>hash_{JenkHash.GenHash(collection.ToLowerInvariant()):X8}</dlcName></CPedVariationInfo>");
            var doc = new XmlDocument(); doc.LoadXml(sb.ToString());
            return XmlMeta.GetData(doc, MetaFormat.RSC, "");
        }
    }
}
