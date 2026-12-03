using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArmFit.Pipe
{
    public sealed record Contents(string Print, string[] Files);

    public sealed class Layout
    {
        public sealed class Place
        {
            [JsonPropertyName("g")] public string G { get; set; }
            [JsonPropertyName("slot")] public object Slot { get; set; }
            [JsonPropertyName("collection")] public string Collection { get; set; }
            [JsonPropertyName("index")] public int Index { get; set; }
            [JsonPropertyName("resource")] public string Resource { get; set; }
            [JsonPropertyName("files")] public string[] Files { get; set; } = Array.Empty<string>();
            [JsonPropertyName("left"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Left { get; set; }
            [JsonPropertyName("empty"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Empty { get; set; }

            [JsonIgnore] public string SlotText => Slot?.ToString();
            [JsonIgnore] public string Comp => PieceKey.PrefixOf(SlotText);
            public bool Shares(string[] files) => Files != null && files != null && Files.Intersect(files).Any();
            public bool Same(Place o) => G == o.G && SlotText == o.SlotText && Index == o.Index && string.Equals(Collection, o.Collection, StringComparison.OrdinalIgnoreCase);
        }

        public sealed class Coll
        {
            [JsonPropertyName("g")] public string G { get; set; }
            [JsonPropertyName("name")] public string Name { get; set; }
            [JsonPropertyName("resource")] public string Resource { get; set; }
            [JsonPropertyName("sizes")] public SortedDictionary<string, int> Sizes { get; set; } = new(StringComparer.Ordinal);
        }

        [JsonPropertyName("version")] public int Version { get; set; } = 1;
        [JsonPropertyName("gameBuild")] public int GameBuild { get; set; }
        [JsonPropertyName("resources")] public List<string> Resources { get; set; } = new();
        [JsonPropertyName("collections")] public List<Coll> Collections { get; set; } = new();
        [JsonPropertyName("parts")] public Dictionary<string, SortedDictionary<string, List<string>>> Parts { get; set; } = new();
        [JsonPropertyName("pieces")] public SortedDictionary<string, Place> Pieces { get; set; } = new(StringComparer.Ordinal);

        [JsonPropertyName("fit"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public FitPart Fit { get; set; }

        Layout Whole()
        {
            if (Fit == null) return this;
            var all = new Layout { GameBuild = GameBuild, Resources = Resources, Collections = Collections.Concat(Fit.Collections).ToList() };
            foreach (var (id, p) in Pieces.Concat(Fit.Pieces)) all.Pieces[id] = p;
            return all;
        }

        public static Layout Load(string file) => file != null && File.Exists(file) ? JsonSerializer.Deserialize<Layout>(File.ReadAllText(file)) : null;

        public void Save(string file) => SafeFile.WriteAllText(file, JsonSerializer.Serialize(this, new JsonSerializerOptions(Detect.Json) { WriteIndented = true }));

        public static string Hash(string file) => Convert.ToHexString(SHA1.HashData(File.ReadAllBytes(file))).ToLowerInvariant();

        public static string Id(string print, PieceKey key) => $"{print}#{key}";
        public static string MadeId(string print, PieceKey key, string comp) => $"{Id(print, key)}>{Array.IndexOf(Packs.CompPrefix, comp)}";
        public static bool IsMade(string id) => id.Contains('>');
        public static string PrintOf(string id) => id[..id.IndexOf('#')];
        static string KeyOf(string id) => id[id.IndexOf('#')..];
        static bool IsFit(string id) => PrintOf(id).Contains('/');
        public static PieceKey KeyOfMade(string id) => PieceKey.TryParse(KeyOf(BaseOf(id))[1..], out var k) ? k : null;
        static string BaseOf(string made) => made[..made.IndexOf('>')];

        public ILookup<string, Place> MadeByBase()
        {
            var byKey = Pieces.Keys.Where(id => !IsMade(id) && !IsFit(id)).GroupBy(KeyOf).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First());
            return Pieces.Where(p => IsMade(p.Key)).ToLookup(p => Pieces.ContainsKey(BaseOf(p.Key)) ? BaseOf(p.Key) : byKey.GetValueOrDefault(KeyOf(BaseOf(p.Key)), BaseOf(p.Key)), p => p.Value);
        }

        public static Place Active(Place own, IEnumerable<Place> made) => made.FirstOrDefault(p => !p.Empty && !p.Left) ?? (own.Empty ? null : own);

        public Place Add(string id, PieceKey at, string resource, string[] files) => Pieces[id] = new Place { G = at.Gender.ToString(), Slot = at.Slot, Collection = at.Coll, Index = at.Index, Resource = resource, Files = files };

        public string FindMade(string id, string[] files) => Pieces.ContainsKey(id) ? id : Pieces.Where(p => IsMade(p.Key) && KeyOf(p.Key) == KeyOf(id) && p.Value.Shares(files)).Select(p => p.Key).FirstOrDefault();

        public static Dictionary<string, string> Match(Layout old, IEnumerable<(string id, string g, string slot, string[] files)> now)
        {
            var result = new Dictionary<string, string>(); var left = new List<(string id, string g, string slot, string[] files)>(); var taken = new HashSet<string>();
            bool Fits(string oldId, string g, string slot) => old.Pieces.TryGetValue(oldId, out var p) && p.G == g && p.SlotText == slot;
            foreach (var n in now)
                if (Fits(n.id, n.g, n.slot)) { result[n.id] = n.id; taken.Add(n.id); } else left.Add(n);
            var free = old.Pieces.Keys.Where(k => !taken.Contains(k) && !IsMade(k) && PrintOf(k) != Missing).GroupBy(PrintOf).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var n in left.Where(n => !IsMade(n.id)).OrderBy(n => n.id, StringComparer.Ordinal))
            {
                if (!free.TryGetValue(PrintOf(n.id), out var ids)) continue;
                var id = ids.FirstOrDefault(i => Fits(i, n.g, n.slot));
                if (id != null) { result[n.id] = id; ids.Remove(id); }
            }
            var byKey = free.Values.SelectMany(v => v).GroupBy(KeyOf).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var n in left.Where(n => IsMade(n.id)))
                if (old.FindMade(n.id, n.files) is string made && taken.Add(made)) result[n.id] = made;
            foreach (var n in left.Where(n => !result.ContainsKey(n.id) && byKey.ContainsKey(KeyOf(n.id))))
                if (byKey[KeyOf(n.id)].FirstOrDefault(i => Fits(i, n.g, n.slot) && old.Pieces[i].Shares(n.files)) is string changed) { result[n.id] = changed; byKey[KeyOf(n.id)].Remove(changed); }
            return result;
        }

        public const string Missing = "none";

        public static Dictionary<PieceKey, Contents> Prints(IEnumerable<string> packs)
        {
            var found = new System.Collections.Concurrent.ConcurrentDictionary<PieceKey, Contents>();
            foreach (char g in "mf")
            {
                var items = Pictures.FromFolders(packs, g).GroupBy(PieceKey.Of).Select(x => x.First()).ToList();
                Nd.ParallelFor(items.Count, i => found[PieceKey.Of(items[i])] = Classify.ContentsOf(items[i]));
            }
            return found.ToDictionary(x => x.Key with { Coll = x.Key.Coll.ToLowerInvariant() }, x => x.Value);
        }

        static readonly Contents Nothing = new(Missing, Array.Empty<string>());
        public static Contents ContentsOf(Dictionary<PieceKey, Contents> prints, PieceKey key) => prints.GetValueOrDefault(key with { Coll = key.Coll.ToLowerInvariant() }, Nothing);
        public static string IdOf(Dictionary<PieceKey, Contents> prints, PieceKey key) => Id(ContentsOf(prints, key).Print, key);

        public void ReadCollections(IEnumerable<string> resourceFolders)
        {
            Collections = new();
            foreach (var r in Packs.Read(resourceFolders, (_, _) => { }))
                foreach (var c in r.Collections.Where(c => c.Ymt != null))
                {
                    var made = new Coll { G = c.Ped[3].ToString(), Name = c.Name, Resource = r.Name };
                    foreach (var (prefix, n) in c.Drawables.Concat(c.Props)) made.Sizes[new PieceKey(c.Ped[3], c.Name, prefix, 0).SlotText] = n;
                    Collections.Add(made);
                }
        }

        public static int Diff(string[] args)
        {
            var job = JsonSerializer.Deserialize<DiffJob>(File.ReadAllText(args[1]), Views.Json);
            if (!File.Exists(job.New)) return Views.Missing($"not found: {job.New}");
            if (job.Id != null && !MigrationId.IsMatch(job.Id)) return Views.Missing($"not a migration id (yyyyMMdd-HHmmss): {job.Id}");
            var now = Load(job.New).Whole(); var old = Load(job.Old)?.Whole();
            var moves = new List<object>(); var slotMoves = new List<object>(); var missing = new List<string>(); var emptied = new List<string>(); var replaced = new List<object>(); int added = now.Pieces.Count, shifted = 0;
            if (old != null)
            {
                var match = Match(old, now.Pieces.Select(p => (p.Key, p.Value.G, p.Value.SlotText, p.Value.Files)));
                added -= match.Count;
                missing = old.Pieces.Keys.Except(match.Values).Where(k => !Kept(now, old.Pieces[k])).ToList();
                var before = Starts(old); var after = Starts(now);
                var oldMade = old.MadeByBase(); var nowMade = now.MadeByBase(); var handled = new HashSet<Place>();
                void Move(Place a, Place b)
                {
                    if (!handled.Add(a) || a.Same(b)) return;
                    if (a.SlotText == b.SlotText) moves.Add(new { g = a.G, slot = a.Slot, from = new object[] { a.Collection, a.Index }, to = new object[] { b.Collection, b.Index } });
                    else slotMoves.Add(new { g = a.G, slot = a.Slot, from = new object[] { a.Collection, a.Index }, toSlot = b.Slot, to = new object[] { b.Collection, b.Index } });
                }
                foreach (var (id, from) in match.Where(m => !IsMade(m.Key) && !IsFit(m.Key)).OrderBy(m => m.Value, StringComparer.Ordinal))
                {
                    var was = Active(old.Pieces[from], oldMade[from]); var goes = Active(now.Pieces[id], nowMade[id]);
                    if (goes == null) continue;
                    if (was != null && !was.Same(goes)) Move(was, goes);
                    if (!old.Pieces[from].Same(now.Pieces[id]) && (oldMade[from].Any() || nowMade[id].Any())) Move(old.Pieces[from], goes);
                }
                foreach (var (id, from) in match.OrderBy(m => m.Value, StringComparer.Ordinal))
                {
                    var a = old.Pieces[from]; var b = now.Pieces[id];
                    if (b.Empty && !a.Empty && !handled.Contains(a)) emptied.Add(id);
                    if (a.Same(b) && PrintOf(id) != PrintOf(from) && !IsFit(id) && !IsMade(id))
                        replaced.Add(new { oldFingerprint = PrintOf(from), newFingerprint = PrintOf(id), g = b.G, slot = b.Slot, collection = b.Collection, index = b.Index, key = KeyOf(id)[1..] });
                    if (!a.Same(b)) Move(a, b);
                    else if (before.GetValueOrDefault((a.G, a.Collection.ToLowerInvariant(), a.SlotText), -1) != after.GetValueOrDefault((b.G, b.Collection.ToLowerInvariant(), b.SlotText), -1)) shifted++;
                }
            }
            Directory.CreateDirectory(job.Out);
            string migration = null;
            if (moves.Count + slotMoves.Count > 0)
            {
                var id = job.Id ?? DateTime.Now.ToString("yyyyMMdd-HHmmss");
                migration = Path.Combine(job.Out, "migrations", $"{id}.json");
                Directory.CreateDirectory(Path.GetDirectoryName(migration));
                var file = new Dictionary<string, object> { ["id"] = id, ["from"] = Hash(job.Old), ["moves"] = moves };
                if (slotMoves.Count > 0) file["slotMoves"] = slotMoves;
                SafeFile.WriteAllText(migration, JsonSerializer.Serialize(file, new JsonSerializerOptions(Detect.Json) { WriteIndented = true }));
            }
            var index = WriteIndex(Path.Combine(job.Out, "migrations"), job.Migrations, migration);
            bool buildChanged = old != null && old.GameBuild != now.GameBuild;
            SafeFile.WriteAllText(Path.Combine(job.Out, "layout_diff.json"), JsonSerializer.Serialize(new { version = 1, first = old == null, moves, slotMoves, replaced, emptied, missing, added, shifted, gameBuildChanged = buildChanged, migration, index }, new JsonSerializerOptions(Detect.Json) { WriteIndented = true }));
            Console.WriteLine($"layoutdiff: {moves.Count + slotMoves.Count} pieces move, {added} new, {replaced.Count} updated, {emptied.Count} now empty, {missing.Count} gone, {shifted} change their game-wide number{(buildChanged ? "; the game build changed" : "")}");
            Console.WriteLine("done");
            return 0;
        }

        public sealed class DiffJob { public string Old { get; set; } public string New { get; set; } public string Out { get; set; } public string Id { get; set; } public string Migrations { get; set; } }

        static readonly System.Text.RegularExpressions.Regex MigrationId = new(@"^\d{8}-\d{6}$");

        static string WriteIndex(string folder, string live, string fresh)
        {
            var from = string.IsNullOrEmpty(live) ? folder : live;
            var ids = (Directory.Exists(from) ? Directory.EnumerateFiles(from, "*.json") : Array.Empty<string>()).Append(fresh).Where(f => f != null)
                .Select(Path.GetFileNameWithoutExtension).Where(i => MigrationId.IsMatch(i)).Distinct().OrderBy(i => i, StringComparer.Ordinal).ToList();
            var file = Path.Combine(folder, "index.json");
            if (ids.Count == 0 && !File.Exists(file)) return null;
            Directory.CreateDirectory(folder);
            SafeFile.WriteAllText(file, JsonSerializer.Serialize(ids));
            return file;
        }

        static bool Kept(Layout now, Place p) => now.Collections.Any(c => c.G == p.G && c.Name.Equals(p.Collection, StringComparison.OrdinalIgnoreCase) && c.Sizes.GetValueOrDefault(p.SlotText) > p.Index);

        static Dictionary<(string, string, string), int> Starts(Layout l)
        {
            var starts = new Dictionary<(string, string, string), int>(); var total = new Dictionary<(string, string), int>();
            foreach (var c in l.Collections)
                foreach (var (slot, size) in c.Sizes)
                {
                    starts[(c.G, c.Name.ToLowerInvariant(), slot)] = total.GetValueOrDefault((c.G, slot));
                    total[(c.G, slot)] = total.GetValueOrDefault((c.G, slot)) + size;
                }
            return starts;
        }
    }
}
