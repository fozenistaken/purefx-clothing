namespace ArmFit.Pipe
{
    public static class Tags
    {
        const double LongSleeve = 0.115, ShortSleeve = 0.06, AnySleeve = 0.04, HoodUp = 0.09, HoodDown = 0.12, Open = 0.9, BackCovered = 0.6;
        const float Cropped = 0.05f, Long = -0.2f;

        static readonly Dictionary<string, string> Meaning = new()
        {
            ["hoodie"] = "hoodie", ["hoody"] = "hoodie", ["hoodies"] = "hoodie", ["jacket"] = "jacket", ["coat"] = "coat", ["parka"] = "coat", ["vest"] = "vest", ["gilet"] = "vest",
            ["tee"] = "t-shirt", ["tshirt"] = "t-shirt", ["shirt"] = "shirt", ["sweater"] = "sweater", ["jumper"] = "sweater", ["sweatshirt"] = "sweatshirt", ["crewneck"] = "sweatshirt",
            ["tracksuit"] = "tracksuit", ["jersey"] = "jersey", ["polo"] = "polo", ["tank"] = "tank top", ["tanktop"] = "tank top", ["puffer"] = "puffer", ["bomber"] = "bomber",
            ["blazer"] = "blazer", ["suit"] = "suit", ["dress"] = "dress", ["jeans"] = "jeans", ["denim"] = "denim", ["shorts"] = "shorts", ["cargo"] = "cargo", ["cargos"] = "cargo",
            ["joggers"] = "joggers", ["jogger"] = "joggers", ["sweatpants"] = "sweatpants", ["skirt"] = "skirt", ["leggings"] = "leggings", ["pants"] = "pants", ["trousers"] = "pants",
            ["sneaker"] = "sneakers", ["sneakers"] = "sneakers", ["boots"] = "boots", ["boot"] = "boots", ["heels"] = "heels", ["slides"] = "slides", ["socks"] = "socks",
            ["beanie"] = "beanie", ["cap"] = "cap", ["hat"] = "hat", ["balaclava"] = "balaclava", ["mask"] = "mask", ["durag"] = "durag", ["backpack"] = "backpack", ["bag"] = "bag",
            ["belt"] = "belt", ["chain"] = "chain", ["necklace"] = "necklace", ["watch"] = "watch", ["glasses"] = "glasses", ["sunglasses"] = "glasses", ["earrings"] = "earrings", ["earring"] = "earrings",
            ["gloves"] = "gloves", ["scarf"] = "scarf", ["bikini"] = "bikini", ["bra"] = "bra", ["corset"] = "corset",
        };

        public static List<string> Of(PieceKey key, MeshFacts f, IEnumerable<string> names)
        {
            var tags = new List<string>();
            if (f != null && f.Triangles >= Detect.PlaceholderTriangles && !key.Prop) Measured((int)key.Slot, f, tags);
            tags.AddRange(Read(names).Where(t => !tags.Contains(t)));
            return tags;
        }

        static void Measured(int slot, MeshFacts f, List<string> tags)
        {
            if (slot is not (8 or 11)) return;
            if (f.Of(Body.Torso, Body.Arm) >= 0.3)
            {
                if (f.Forearm >= LongSleeve) tags.Add("long sleeves");
                else if (f.Forearm < ShortSleeve) tags.Add(f.Forearm + f.UpperArm >= AnySleeve ? "short sleeves" : "sleeveless");
            }
            if (slot != 11) return;
            if (f.HoodUp >= HoodUp || f.HoodDown >= HoodDown) tags.Add("hood");
            if (f.OpenFront >= Open && f.RingAverage(24, 30) >= BackCovered) tags.Add("open front");
            if (f.Low >= Cropped) tags.Add("cropped");
            else if (f.Low <= Long) tags.Add("long");
        }

        static IEnumerable<string> Read(IEnumerable<string> names)
        {
            var found = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var n in names)
            {
                var words = JobWords.Words(n);
                foreach (var w in words.Concat(words.Zip(words.Skip(1), (a, b) => a + b)))
                    if (Meaning.TryGetValue(w, out var tag)) found.Add(tag);
            }
            if (found.Contains("t-shirt")) found.Remove("shirt");
            return found;
        }
    }
}
