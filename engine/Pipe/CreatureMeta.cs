using System.Globalization;
using System.Security;
using System.Text;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>Creature metadata (mp_creaturemetadata_*.ymt), named by a collection's shop meta: which hats cut the hair
    /// and which shoes lift the ped. An entry names a slot and a drawable number of the collection that names the file;
    /// how far it cuts or lifts is that piece's expressionMods value in the collection's .ymt (0 = nothing).</summary>
    public static class CreatureMeta
    {
        /// <summary>Slot is the component id, or for a prop its anchor id (ANCHOR_HEAD = 0). Index -1 is a general entry
        /// that names no piece.</summary>
        public sealed record Entry(bool Prop, int Slot, int Index, int Expression, string Tracks, string Ids, string Types, string Components)
        {
            public (bool, int, int, int) Place => (Prop, Slot, Index, Expression);
            public string Prefix => Prop ? Packs.PropOfAnchor(Anchors.ElementAtOrDefault(Slot) ?? "") : Packs.CompPrefix.ElementAtOrDefault(Slot);
        }

        static readonly List<string> Anchors = Packs.AnchorOfProp.Values.ToList();

        public static string NameOf(string body, string outName) => $"mp_creaturemetadata_{body}_{outName}";

        public static List<Entry> Read(string file, Action<string> flag)
        {
            var root = Packs.YmtXml(file).DocumentElement;
            if (root?["shaderVariableComponents"]?.ChildNodes.OfType<XmlElement>().Any() == true)
                flag($"{Path.GetFileName(file)}: its shader settings are not carried over (rare)");
            var list = new List<Entry>();
            foreach (var (prop, items, id) in new[] { (true, "pedPropExpressions", "pedProp"), (false, "pedCompExpressions", "pedComp") })
                foreach (var e in root?[items]?.ChildNodes.OfType<XmlElement>() ?? Enumerable.Empty<XmlElement>())
                    list.Add(new Entry(prop, Number(e[id + "ID"]), Number(e[id + "VarIndex"]), Number(e[id + "ExpressionIndex"]),
                        Values(e["tracks"]), Values(e["ids"]), Values(e["types"]), Values(e["components"])));
            return list;
        }

        public static byte[] Write(IEnumerable<Entry> entries)
        {
            var sb = new StringBuilder("<CCreatureMetaData>");
            foreach (var (prop, items, id) in new[] { (false, "pedCompExpressions", "pedComp"), (true, "pedPropExpressions", "pedProp") })
            {
                sb.Append($"<{items}>");
                foreach (var e in entries.Where(e => e.Prop == prop).OrderBy(e => e.Slot).ThenBy(e => e.Index).ThenBy(e => e.Expression))
                    sb.Append($"<Item><{id}ID value=\"{Hex(e.Slot)}\" /><{id}VarIndex value=\"{Hex(e.Index)}\" /><{id}ExpressionIndex value=\"{Hex(e.Expression)}\" />")
                      .Append(Array("tracks", "char_array", e.Tracks)).Append(Array("ids", "short_array", e.Ids))
                      .Append(Array("types", "char_array", e.Types)).Append(Array("components", "char_array", e.Components)).Append("</Item>");
                sb.Append($"</{items}>");
            }
            sb.Append("</CCreatureMetaData>");
            var doc = new XmlDocument(); doc.LoadXml(sb.ToString());
            return XmlRbf.GetRbf(doc).Save();
        }

        static string Array(string name, string content, string values) =>
            string.IsNullOrEmpty(values) ? "" : $"<{name} content=\"{content}\">{SecurityElement.Escape(values)}</{name}>";

        static string Hex(int v) => $"0x{(uint)v:X}";

        static string Values(XmlElement e) => e == null ? "" : string.Join(" ", e.InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        static int Number(XmlElement e)
        {
            var v = e?.GetAttribute("value").Trim() ?? "";
            if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && uint.TryParse(v[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex)) return unchecked((int)hex);
            if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole)) return unchecked((int)whole);
            if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return unchecked((int)(long)Math.Round(d));
            throw new FormatException($"{e?.Name ?? "a number"} has no readable value");
        }
    }
}
