using System.Text.Json.Serialization;

namespace ArmFit.Pipe
{
    public sealed class FitPart
    {
        [JsonPropertyName("collections")] public List<Layout.Coll> Collections { get; set; } = new();
        [JsonPropertyName("pieces")] public SortedDictionary<string, Layout.Place> Pieces { get; set; } = new(StringComparer.Ordinal);

        static string Group(string id) => id[..id.IndexOf('/')];

        public void Take(FitPart fresh)
        {
            var parts = fresh.Pieces.Select(p => (Group(p.Key), p.Value.G)).ToHashSet();
            foreach (var id in Pieces.Where(p => parts.Contains((Group(p.Key), p.Value.G))).Select(p => p.Key).ToList()) Pieces.Remove(id);
            foreach (var (id, p) in fresh.Pieces) Pieces[id] = p;
            foreach (var c in fresh.Collections)
            {
                var mine = Collections.FirstOrDefault(x => x.G == c.G && x.Name.Equals(c.Name, StringComparison.OrdinalIgnoreCase));
                if (mine == null) Collections.Add(mine = new Layout.Coll { G = c.G, Name = c.Name });
                mine.Resource = c.Resource;
                foreach (var (slot, n) in c.Sizes) mine.Sizes[slot] = n;
            }
        }
    }

    public sealed class FitSlots
    {
        public sealed record Spot(string Coll, int Index);

        readonly string g, resource; readonly int slot, max; readonly Func<int, string> nameOf;
        readonly Layout old = new();
        readonly Dictionary<string, Layout.Place> live = new();
        public readonly List<string> Names = new();
        readonly Dictionary<string, int> size = new(StringComparer.OrdinalIgnoreCase);

        public bool Locked => old.Pieces.Count > 0;

        public FitSlots(Layout locked, char gender, string group, int slot, string resource, Func<int, string> nameOf, int max, IEnumerable<string> names = null)
        {
            g = gender.ToString(); this.slot = slot; this.resource = resource; this.nameOf = nameOf; this.max = max;
            foreach (var (id, p) in locked?.Fit?.Pieces ?? new()) if (p.G == g && id.StartsWith(group + "/", StringComparison.Ordinal)) old.Pieces[id] = p;
            foreach (var c in locked?.Fit?.Collections ?? new())
                if (c.G == g && resource.Equals(c.Resource, StringComparison.OrdinalIgnoreCase) && c.Sizes.TryGetValue(slot.ToString(), out var n)) { Open(c.Name); size[c.Name] = n; }
            foreach (var p in old.Pieces.Values) { Open(p.Collection); size[p.Collection] = Math.Max(size[p.Collection], p.Index + 1); }
            foreach (var n in names ?? Array.Empty<string>()) Open(n);
        }

        public static string Id(string group, string kind, string print, string key) => $"{group}/{kind}/{print}#{kind}/{key}";

        void Open(string name) { if (size.TryAdd(name, 0)) Names.Add(name); }

        public int Size(string coll) => size.GetValueOrDefault(coll);

        public Dictionary<string, (string id, Layout.Place place)> Known(IEnumerable<(string id, string[] files)> pieces) =>
            Layout.Match(old, pieces.Select(p => (p.id, g, slot.ToString(), p.files))).ToDictionary(m => m.Key, m => (m.Value, old.Pieces[m.Value]));

        public IEnumerable<(string id, Layout.Place place)> Old => old.Pieces.Select(p => (p.Key, p.Value));

        public Spot Keep(string id, string oldId, string[] files)
        {
            var p = old.Pieces[oldId];
            return Put(id, p.Collection, p.Index, files);
        }

        public Spot Append(string id, string[] files)
        {
            var (coll, index) = Next();
            return Put(id, coll, index, files);
        }

        public (string coll, int index) Next()
        {
            var name = Names.Skip(Math.Max(0, Names.FindLastIndex(n => size[n] > 0))).FirstOrDefault(n => size[n] < max);
            for (int i = 0; name == null; i++) if (!size.ContainsKey(nameOf(i))) name = nameOf(i);
            Open(name);
            return (name, size[name]);
        }

        public Spot At(string id, string coll, int index, string[] files) { Open(coll); return Put(id, coll, index, files); }

        Spot Put(string id, string coll, int index, string[] files)
        {
            size[coll] = Math.Max(size[coll], index + 1);
            live[id] = new Layout.Place { G = g, Slot = slot, Collection = coll, Index = index, Resource = resource, Files = files };
            return new Spot(coll, index);
        }

        public FitPart Part()
        {
            var part = new FitPart();
            foreach (var n in Names.Where(n => size[n] > 0)) { var c = new Layout.Coll { G = g, Name = n, Resource = resource }; c.Sizes[slot.ToString()] = size[n]; part.Collections.Add(c); }
            foreach (var (id, p) in live) part.Pieces[id] = p;
            var taken = live.Values.Select(p => (p.Collection.ToLowerInvariant(), p.Index)).ToHashSet();
            foreach (var (id, p) in old.Pieces)
                if (taken.Add((p.Collection.ToLowerInvariant(), p.Index)))
                    part.Pieces.TryAdd(id, new Layout.Place { G = p.G, Slot = p.Slot, Collection = p.Collection, Index = p.Index, Resource = p.Resource, Files = p.Files, Empty = true });
            return part;
        }
    }
}
