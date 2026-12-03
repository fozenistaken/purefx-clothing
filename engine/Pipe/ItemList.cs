using System.Text.Json.Nodes;

namespace ArmFit.Pipe
{
    public static class ItemList
    {
        sealed record Pictures(SortedDictionary<int, string> Files, int Global);

        static readonly HashSet<string> NotItems = new() { "uppr", "accs", "head" };

        public sealed record Piece(PieceKey Key, PieceKey PictureKey, PieceKey SourceKey, IEnumerable<int> Textures, bool Moved, PieceKey AliasOf = null);

        public static void Write(IEnumerable<string> pictureFiles, IReadOnlyCollection<Piece> pieces, Func<PieceKey, bool> isGame, IDictionary<string, JsonObject> data, Func<PieceKey, bool> hidden, string outDir)
        {
            var pictures = new Dictionary<PieceKey, Pictures>(); var order = new List<PieceKey>();
            foreach (var row in pictureFiles.SelectMany(f => JsonNode.Parse(File.ReadAllText(f)).AsArray()))
            {
                var key = new PieceKey(row["gender"].GetValue<string>()[0], row["collection"].GetValue<string>(), row["component"].GetValue<string>(), row["drawable"].GetValue<int>());
                if (!pictures.TryGetValue(Lower(key), out var p)) { pictures[Lower(key)] = p = new(new(), row["global"]?.GetValue<int>() ?? -1); order.Add(key); }
                p.Files[row["texture"]?.GetValue<int>() ?? 0] = row["file"].GetValue<string>();
            }
            var edits = new Dictionary<string, JsonObject>(data, StringComparer.OrdinalIgnoreCase);
            var lists = new Dictionary<char, JsonArray>(); int without = 0;

            string Id(PieceKey k) => $"{k.Gender}_{(k.Coll.Length == 0 ? "base" : k.Coll)}_{k.SlotText}_{k.Index}".ToLowerInvariant();

            void Add(PieceKey key, Pictures shown, IEnumerable<int> textures, bool moved, PieceKey alias = null)
            {
                if (alias == null && NotItems.Contains(key.Comp)) return;
                var edit = alias == null ? edits.GetValueOrDefault(key.ToString()) : null;
                if (Is(edit, "removed")) return;
                string coll = key.Coll == "base" ? "" : key.Coll;
                var o = new JsonObject
                {
                    ["key"] = key.ToString(), ["id"] = Id(key), ["g"] = key.Gender.ToString(),
                    ["slot"] = key.Prop ? key.SlotText : int.Parse(key.SlotText), ["collection"] = coll, ["index"] = key.Index, ["component"] = key.Comp,
                };
                if (shown.Global >= 0 && !moved) o["global"] = shown.Global;
                foreach (var field in new[] { "label", "item" }) if (edit?[field] is JsonNode n) o[field] = n.DeepClone();
                if (alias != null || Is(edit, "hidden") || hidden(key)) o["hidden"] = true;
                if (alias != null) { o["aliasOf"] = Id(alias); o["aliasKey"] = alias.ToString(); }
                var colours = new JsonArray();
                foreach (var t in textures.Distinct().OrderBy(t => t))
                {
                    var colour = edit?["colours"]?[t.ToString()] as JsonObject;
                    if (Is(colour, "removed")) continue;
                    var c = new JsonObject { ["texture"] = t };
                    if (shown.Files.TryGetValue(t, out var file)) c["picture"] = file;
                    if (Is(colour, "hidden")) c["hidden"] = true;
                    colours.Add(c);
                }
                o["colours"] = colours;
                if (!lists.TryGetValue(key.Gender, out var list)) lists[key.Gender] = list = new();
                list.Add(o);
            }

            foreach (var p in pieces)
            {
                if ((pictures.GetValueOrDefault(Lower(p.PictureKey)) ?? (p.SourceKey == null ? null : pictures.GetValueOrDefault(Lower(p.SourceKey)))) is { } shown) Add(p.Key, shown, p.Textures, p.Moved, p.AliasOf);
                else if (p.AliasOf != null) Add(p.Key, new(new(), -1), p.Textures, p.Moved, p.AliasOf);
                else if (!NotItems.Contains(p.Key.Comp)) without++;
            }
            foreach (var key in order.Where(isGame)) Add(key, pictures[Lower(key)], pictures[Lower(key)].Files.Keys, false);
            foreach (var (g, list) in lists) SafeFile.WriteAllText(Path.Combine(outDir, $"items_{g}.json"), new JsonObject { ["version"] = 1, ["pieces"] = list }.ToJsonString(Detect.Json));
            if (without > 0) Console.WriteLine($"note: {without} pieces have no picture and get no item");
        }

        static bool Is(JsonObject o, string field) => o?[field] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

        public static PieceKey Lower(PieceKey k) => k with { Coll = k.Coll.ToLowerInvariant() };
    }
}
