using System.Text.Json;

namespace ArmFit.Pipe
{
    public sealed record PieceKey(char Gender, string Coll, string Comp, int Index)
    {
        static readonly string[] Anchors = Packs.AnchorOfProp.Keys.ToArray();

        public bool Prop => Comp.StartsWith("p_");
        public string SlotText => Prop ? $"p{Array.IndexOf(Anchors, Comp)}" : Array.IndexOf(Packs.CompPrefix, Comp).ToString();
        public object Slot => Prop ? SlotText : Array.IndexOf(Packs.CompPrefix, Comp);

        public override string ToString() => $"{Gender}:{Coll}:{SlotText}:{Index}";

        public static PieceKey Of(ItemRef i) => new(i.Gender, i.Coll, i.Comp, i.Index);

        public static string PrefixOf(string slot)
        {
            bool prop = slot.StartsWith('p');
            var list = prop ? Anchors : Packs.CompPrefix;
            return int.TryParse(prop ? slot[1..] : slot, out var n) && n >= 0 && n < list.Length ? list[n] : null;
        }

        public static bool TryParse(string text, out PieceKey key)
        {
            key = null;
            var p = (text ?? "").Split(':');
            if (p.Length != 4 || p[0].Length != 1 || PrefixOf(p[2]) is not string comp) return false;
            char g = char.ToLowerInvariant(p[0][0]);
            if (g is not ('m' or 'f') || !int.TryParse(p[3], out var index) || index < 0) return false;
            key = new PieceKey(g, p[1].Length == 0 ? "base" : p[1], comp, index);
            return true;
        }

        public static void Check(IEnumerable<string> texts)
        {
            foreach (var t in texts)
                Console.WriteLine(TryParse(t, out var k)
                    ? JsonSerializer.Serialize(new { key = k.ToString(), gender = k.Gender.ToString(), coll = k.Coll, comp = k.Comp, slot = k.Slot, index = k.Index })
                    : JsonSerializer.Serialize(new { error = $"not a piece key: {t}" }));
        }
    }
}
