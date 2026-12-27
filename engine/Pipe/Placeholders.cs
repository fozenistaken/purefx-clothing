using System.Text.Json;

namespace ArmFit.Pipe
{
    /// <summary>Colours of the game's own clothing that hold a checkered placeholder instead of a design. The list is the
    /// in-game script's (lists/placeholders.json): body, slot, "collection:number" -> colours, or true for all of them.</summary>
    public static class Placeholders
    {
        static readonly Lazy<JsonDocument> List = new(() =>
        {
            using var s = typeof(Placeholders).Assembly.GetManifestResourceStream("placeholders.json");
            return JsonDocument.Parse(s);
        });

        /// <summary>Takes the placeholders out of a game piece's colours. The picture named "a" stands for the piece in the
        /// menu, so where that colour is a placeholder it shows the first real one.</summary>
        public static void Drop(ItemRef i)
        {
            var k = PieceKey.Of(i);
            if (!List.Value.RootElement.GetProperty(k.Gender.ToString()).TryGetProperty(k.SlotText, out var slot)) return;
            string coll = k.Coll == "base" ? "" : k.Coll.ToLowerInvariant();
            if (!slot.TryGetProperty($"{coll}:{k.Index}", out var bad) || bad.ValueKind != JsonValueKind.Array) return;
            var letters = bad.EnumerateArray().Select(t => ((char)('a' + t.GetInt32())).ToString()).ToHashSet();
            var real = i.Colours.Where(c => !letters.Contains(c.letter)).ToList();
            if (real.Count == 0) return;
            if (letters.Contains("a")) real.Insert(0, ("a", real[0].tex));
            i.Colours = real;
        }
    }
}
