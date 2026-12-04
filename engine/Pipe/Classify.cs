using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public static class Classify
    {
        public sealed class Config
        {
            public List<string> Genders { get; set; } = new() { "m", "f" };
            public string Gta { get; set; }
            public int GameBuild { get; set; }
            public List<string> Packs { get; set; } = new();
            public string Out { get; set; }
            public double Load { get; set; } = 0.7;
        }

        public sealed class Piece
        {
            public string Key { get; set; }
            public string Fingerprint { get; set; }
            public string Pack { get; set; }
            public object Slot { get; set; }
            public int Global { get; set; }
            public int Textures { get; set; }
            public string Picture { get; set; }
            public List<ColourOf> Colours { get; set; } = new();
            public List<string> Tags { get; set; } = new();
            public List<Find> Finds { get; set; } = new();
        }

        sealed class Seen
        {
            public ItemRef Item; public PieceKey Key; public Piece Out; public int Order; public (int triangles, double area) Size;
            public List<string> TextureNames = new(); public MeshFacts Facts; public Merge.Item Same;
        }

        sealed class GameFact { public List<Find> Finds { get; set; } = new(); public List<ColourOf> Colours { get; set; } = new(); public List<string> Tags { get; set; } = new(); }

        const int ColourSize = 256, CacheVersion = 2;

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), Views.Json);
            Throttle.Set(C.Load);
            Directory.CreateDirectory(C.Out);
            var prog = new Progress(C.Out);
            prog.Plan("piece", 1); prog.Stage("classify");
            GameFiles game = null;
            if (string.IsNullOrEmpty(C.Gta)) Console.WriteLine("note: no GTA V folder: the game's own clothing is not listed and pieces have no number");
            else { game = GameFiles.Open(C.Gta); if (C.GameBuild > 0) game.SetBuild(C.GameBuild); game.KeepOnlyClothing(); }
            var work = C.Genders.Select(g => (g: g.ToLowerInvariant()[0], pack: PackPieces(C, g.ToLowerInvariant()[0], game), own: game == null ? new() : Pictures.FromGame(game, g.ToLowerInvariant()[0]))).ToList();
            prog.Plan("piece", work.Sum(w => w.pack.Count + w.own.Count) - 1);
            prog.Start("piece");
            foreach (var (g, pack, own) in work)
            {
                var looks = new Looks(Path.Combine(C.Out, "_classify", $"pieces_{g}.jsonl"));
                Nd.ParallelFor(pack.Count, i => { looks.Look(pack[i]); prog.Done("piece"); });
                looks.Keep();
                Jobs(pack); Duplicates(pack);
                var pieces = pack.Select(p => p.Out).Concat(GamePieces(C, g, own, prog)).ToList();
                var file = Path.Combine(C.Out, $"classify_{g}.json");
                var sorted = pieces.OrderBy(p => p.Slot is int n ? n : 100 + int.Parse(((string)p.Slot)[1..])).ThenBy(p => p.Global).ThenBy(p => p.Key, StringComparer.Ordinal);
                SafeFile.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new { version = 1, pieces = sorted }, Detect.Json));
                File.Move(file + ".tmp", file, true);
                Console.WriteLine($"classify {g}: {pieces.Count} pieces; " + string.Join(", ", pieces.SelectMany(p => p.Finds).GroupBy(f => f.Kind).OrderBy(x => x.Key).Select(x => $"{x.Count()} {x.Key}")));
            }
            prog.Stage("done");
            Console.WriteLine("done");
            return 0;
        }

        static List<Seen> PackPieces(Config C, char g, GameFiles game)
        {
            var packs = C.Packs.Where(Directory.Exists).ToList();
            foreach (var p in C.Packs.Except(packs)) Console.WriteLine($"note: pack folder not found: {p}");
            var order = Pictures.LoadOrder(packs, g).Select(c => c.ToLowerInvariant()).ToList();
            var pictures = new PictureFinder(Path.GetDirectoryName(Path.GetFullPath(C.Out).TrimEnd('\\', '/')), g);
            return Pictures.FromFolders(packs, g, game == null ? null : Pictures.GameCounts(game, g)).GroupBy(PieceKey.Of).Select(same => same.First()).Select(i =>
            {
                var k = PieceKey.Of(i); int at = order.IndexOf(i.Coll.ToLowerInvariant());
                return new Seen
                {
                    Item = i, Key = k, Order = at < 0 ? int.MaxValue : at,
                    Out = new Piece { Key = k.ToString(), Pack = PackName(i, packs), Slot = k.Slot, Global = i.Global, Textures = i.Colours.Count, Picture = pictures.Of(k) },
                };
            }).ToList();
        }

        static string PackName(ItemRef i, List<string> packs)
        {
            var folder = packs.FirstOrDefault(p => Path.GetFullPath(i.Files[0]).StartsWith(Path.GetFullPath(p).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            return Regex.Replace(Path.GetFileName((folder ?? "").TrimEnd('\\', '/')), @"_part\d+$", "", RegexOptions.IgnoreCase);
        }

        static bool Look(Seen s, List<string> notes)
        {
            bool whole = true;
            var hash = new StringBuilder();
            try
            {
                using var room = MemoryGate.Model(s.Item.Files[0]);
                var model = File.ReadAllBytes(s.Item.Files[0]);
                hash.Append(Sha(model));
                List<Geo> geos = null;
                try
                {
                    var y = new YddFile(); var (d, e) = Resource(model); y.Load(d, e);
                    geos = Studio.Geometries(y, null, body: true);
                    s.TextureNames = MeshFacts.Names(y);
                    s.Facts = MeshFacts.Of(geos, s.TextureNames);
                    s.Size = (s.Facts.Triangles, Math.Round(s.Facts.Area, 3));
                    s.Out.Finds.AddRange(Detect.Shape(s.Key, s.Facts, false));
                }
                catch (Exception ex) { notes.Add($"note: {s.Key}: the model cannot be read ({ex.Message})"); }
                foreach (var f in s.Item.Files.Skip(1))
                {
                    using var more = MemoryGate.Texture(f);
                    var bytes = File.ReadAllBytes(f);
                    hash.Append(Sha(bytes));
                    try { Colour(s, geos, bytes, s.Item.Colours[s.Item.Files.IndexOf(f) - 1].letter[0] - 'a'); }
                    catch (Exception ex) { notes.Add($"note: {s.Key}: {Path.GetFileName(f)} cannot be read ({ex.Message})"); }
                }
            }
            catch (IOException ex) { notes.Add($"note: {s.Key}: {ex.Message}"); whole = false; }
            s.Out.Fingerprint = Print(hash.ToString(), s.Key.Gender);
            s.Out.Tags = Tags.Of(s.Key, s.Facts, s.TextureNames.Concat(new[] { s.Key.Coll, s.Out.Pack, Path.GetFileNameWithoutExtension(s.Item.Files[0]) }));
            return whole;
        }

        sealed class Looked
        {
            public string Id { get; set; }
            public string Fingerprint { get; set; }
            public List<Find> Finds { get; set; } = new();
            public List<ColourOf> Colours { get; set; } = new();
            public List<string> Tags { get; set; } = new();
            public List<string> TextureNames { get; set; } = new();
            public int Triangles { get; set; }
            public double Area { get; set; }
            public List<string> Notes { get; set; } = new();
        }

        sealed class Looks
        {
            static readonly Guid Build = typeof(Classify).Assembly.ManifestModule.ModuleVersionId;
            readonly string file; readonly object gate = new();
            readonly Dictionary<string, Looked> old = new();
            readonly ConcurrentDictionary<string, Looked> now = new();

            public Looks(string file)
            {
                this.file = file;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                if (!File.Exists(file)) return;
                foreach (var line in File.ReadLines(file))
                {
                    Looked l = null;
                    try { l = JsonSerializer.Deserialize<Looked>(line, Views.Json); } catch (JsonException) { }
                    if (l?.Id != null) old[l.Id] = l;
                }
            }

            public void Look(Seen s)
            {
                var id = Id(s);
                if (old.TryGetValue(id, out var l))
                {
                    s.Out.Fingerprint = l.Fingerprint; s.Out.Finds = new(l.Finds); s.Out.Colours = new(l.Colours); s.Out.Tags = new(l.Tags);
                    s.TextureNames = new(l.TextureNames); s.Size = (l.Triangles, l.Area);
                }
                else
                {
                    var notes = new List<string>();
                    bool whole = Classify.Look(s, notes);
                    l = new Looked { Id = id, Fingerprint = s.Out.Fingerprint, Finds = new(s.Out.Finds), Colours = new(s.Out.Colours), Tags = new(s.Out.Tags), TextureNames = new(s.TextureNames), Triangles = s.Size.triangles, Area = s.Size.area, Notes = notes };
                    if (whole)
                    {
                        var line = JsonSerializer.Serialize(l, Detect.Json) + "\n";
                        lock (gate) File.AppendAllText(file, line);
                    }
                }
                foreach (var n in l.Notes) Console.WriteLine(n);
                now[id] = l;
            }

            public void Keep() => SafeFile.WriteAllLines(file, now.Values.OrderBy(l => l.Id, StringComparer.Ordinal).Select(l => JsonSerializer.Serialize(l, Detect.Json)));

            static string Id(Seen s)
            {
                var sb = new StringBuilder($"{CacheVersion}|{Build}|{s.Key}|{s.Out.Pack}|{string.Concat(s.Item.Colours.Select(c => c.letter))}");
                foreach (var f in s.Item.Files) { var i = new FileInfo(f); sb.Append('|').Append(f).Append('|').Append(i.Exists ? i.Length : -1).Append('|').Append(i.Exists ? i.LastWriteTimeUtc.Ticks : 0); }
                return Sha(Encoding.UTF8.GetBytes(sb.ToString()));
            }
        }

        static void Colour(Seen s, List<Geo> geos, byte[] bytes, int texture)
        {
            var y = new YtdFile(); var (d, e) = Resource(bytes); y.Load(d, e);
            foreach (var t in y.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()) if (!string.IsNullOrEmpty(t?.Name) && !s.TextureNames.Contains(t.Name)) s.TextureNames.Add(t.Name);
            if (geos != null && Pictures.ColourTexture(y) is Texture main && MainColour.Of(geos, Tex.From(main, ColourSize), texture) is ColourOf c) s.Out.Colours.Add(c);
        }

        internal static List<ColourOf> ColoursOf(ItemRef i)
        {
            var seen = new Seen { Key = PieceKey.Of(i), Item = i, Out = new Piece() };
            try
            {
                var y = new YddFile(); var (d, e) = Resource(File.ReadAllBytes(i.Files[0])); y.Load(d, e);
                var geos = Studio.Geometries(y, null, body: true);
                foreach (var f in i.Files.Skip(1)) Colour(seen, geos, File.ReadAllBytes(f), i.Colours[i.Files.IndexOf(f) - 1].letter[0] - 'a');
            }
            catch (Exception ex) { Console.WriteLine($"note: {seen.Key}: its colours cannot be read ({ex.Message})"); }
            return seen.Out.Colours;
        }

        static (byte[], RpfFileEntry) Resource(byte[] bytes)
        {
            var b = bytes; var e = RpfFile.CreateResourceFileEntry(ref b, 0);
            return (ResourceBuilder.Decompress(b), e);
        }

        static string Sha(byte[] b) => Convert.ToHexString(SHA1.HashData(b)).ToLowerInvariant();

        static string Print(string shas, char gender) => Sha(Encoding.ASCII.GetBytes(shas + gender));

        public static string Fingerprint(ItemRef i) => Fingerprint(i.Files, i.Gender);

        public static string Fingerprint(IEnumerable<string> files, char gender) => Print(string.Concat(Shas(files)), gender);

        public static Contents ContentsOf(ItemRef i) => ContentsOf(i.Files, i.Gender);

        public static Contents ContentsOf(IEnumerable<string> files, char gender) { var shas = Shas(files); return new(Print(string.Concat(shas), gender), shas.Select(s => s[..12]).ToArray()); }

        static List<string> Shas(IEnumerable<string> files) => files.Select(f => Sha(File.ReadAllBytes(f))).ToList();

        static void Jobs(List<Seen> pack)
        {
            var found = JobWords.Spread(pack.Select(s => (s.Key, s.TextureNames, JobWords.Direct(
                s.TextureNames.Select(t => ("texture", t)).Prepend(("collection", s.Key.Coll)).Prepend(("pack", s.Out.Pack))))).ToList());
            foreach (var s in pack)
                if (found.TryGetValue(s.Key, out var hit)) s.Out.Finds.Add(Detect.One("job", "job", hit.Job, hit.Reason, hit.Confidence));
        }

        static void Duplicates(List<Seen> pack)
        {
            bool Wrong(Seen s) => s.Out.Finds.Any(f => f.Kind == "wrongSlot");
            var usable = pack.Where(s => s.Out.Textures > 0 && s.Size.triangles > 0 && !s.Out.Finds.Any(f => f.Kind == "empty"))
                .GroupBy(s => (s.Key.Prop, s.Size)).Where(g => g.Count() > 1).SelectMany(g => g).ToList();
            Nd.ParallelFor(usable.Count, i =>
            {
                var s = usable[i];
                s.Same = new Merge.Item { Prefix = s.Key.Comp, Index = s.Key.Index, Prop = s.Key.Prop, ColourCount = s.Out.Textures, Models = { s.Item.Files[0] } };
                for (int c = 0; c < s.Item.Colours.Count; c++) s.Same.Tex[s.Item.Colours[c].letter[0]] = s.Item.Files[c + 1];
                try { using var room = MemoryGate.Model(s.Item.Files[0]); Merge.Fingerprint(s.Same); } catch { }
                s.Same.Vox.Clear();
            });
            var groups = usable.Where(s => s.Same.Geo != null).GroupBy(s => (s.Key.Prop, s.Same.Geo)).Where(g => g.Count() > 1).ToList();
            Nd.ParallelFor(groups.Count, gi =>
            {
                var group = groups[gi].OrderBy(s => Wrong(s) ? 1 : 0).ThenBy(s => s.Order).ThenBy(s => s.Key.SlotText).ThenBy(s => s.Key.Index).ToList();
                foreach (var s in group) Merge.Signatures(s.Same);
                for (int i = 1; i < group.Count; i++)
                {
                    var match = group.Take(i).Where(o => Covers(o.Same, group[i].Same)).OrderBy(o => o.Key.Comp == group[i].Key.Comp ? 0 : 1).FirstOrDefault();
                    if (match == null) continue;
                    bool same = match.Key.Comp == group[i].Key.Comp;
                    group[i].Out.Finds.Add(Detect.One("duplicate", "sameAs", match.Out.Key, "same model and textures" + (same ? "" : $", in slot {match.Key.SlotText}"), same ? 1.0 : 0.9));
                }
                foreach (var s in group) s.Same.Sig.Clear();
            });
        }

        static bool Covers(Merge.Item kept, Merge.Item other)
        {
            if (other.Sig.Count == 0 || other.Sig.Count != other.Tex.Count) return false;
            var pairs = new List<(char mine, List<char> likely)>();
            foreach (var (letter, a) in other.Sig)
            {
                var likely = kept.Sig.Select(k => (k.Key, d: Merge.Diff(a, k.Value, other.Mask))).Where(x => x.d.mean <= Merge.SameMean && x.d.tile <= Merge.SameTile).OrderBy(x => x.d.mean).Select(x => x.Key).ToList();
                if (likely.Count == 0) return false;
                pairs.Add((letter, likely));
            }
            return pairs.All(p =>
            {
                if (p.likely.Any(l => new FileInfo(kept.Tex[l]).Length == new FileInfo(other.Tex[p.mine]).Length && File.ReadAllBytes(kept.Tex[l]).AsSpan().SequenceEqual(File.ReadAllBytes(other.Tex[p.mine])))) return true;
                var mine = Merge.FullPicture(other.Tex[p.mine]);
                return mine != null && p.likely.Any(l => Merge.FullPicture(kept.Tex[l]) is byte[] theirs && Merge.SameAtFullSize(mine, theirs, other.Mask));
            });
        }

        static IEnumerable<Piece> GamePieces(Config C, char g, List<ItemRef> own, Progress prog)
        {
            if (own.Count == 0) return Array.Empty<Piece>();
            var cacheFile = Path.Combine(ProjectGame.Folder(ProjectGame.CacheOf(C.Out), C.Gta, C.GameBuild), $"classify_{CacheVersion}_{g}.json");
            var cache = File.Exists(cacheFile) ? JsonSerializer.Deserialize<ConcurrentDictionary<string, GameFact>>(File.ReadAllText(cacheFile), Views.Json) : new();
            var items = own.GroupBy(PieceKey.Of).Select(same => same.First()).ToList();
            var pieces = new Piece[items.Count];
            Nd.ParallelFor(items.Count, i =>
            {
                var it = items[i]; var k = PieceKey.Of(it);
                var id = Sha(Encoding.UTF8.GetBytes($"{it.Pack}|{k}|{string.Concat(it.Colours.Select(c => c.letter))}"));
                var fact = cache.GetOrAdd(id, _ => GameLook(it, k));
                pieces[i] = new Piece { Key = k.ToString(), Fingerprint = id, Pack = "game", Slot = k.Slot, Global = it.Global, Textures = it.Colours.Count, Colours = fact.Colours, Tags = fact.Tags, Finds = fact.Finds };
                prog.Done("piece");
            });
            Directory.CreateDirectory(Path.GetDirectoryName(cacheFile));
            SafeFile.WriteAllText(cacheFile, JsonSerializer.Serialize(cache, Detect.Json));
            return pieces;
        }

        static GameFact GameLook(ItemRef it, PieceKey k)
        {
            var fact = new GameFact();
            try
            {
                using var room = MemoryGate.Game();
                var (d, e) = it.Ydd();
                if (d == null) return fact;
                var y = new YddFile(); y.Load(d, e);
                var geos = Studio.Geometries(y, null, body: true);
                var facts = MeshFacts.Of(geos, new());
                fact.Finds = Detect.Shape(k, facts, true);
                fact.Tags = Tags.Of(k, facts, MeshFacts.Names(y));
                foreach (var (letter, tex) in it.Colours)
                    if (tex() is Tex t && MainColour.Of(geos, t, letter[0] - 'a') is ColourOf c) fact.Colours.Add(c);
            }
            catch (Exception ex) { Console.WriteLine($"note: {k}: cannot be read ({ex.Message})"); }
            return fact;
        }

        sealed class PictureFinder
        {
            readonly string root; readonly Trail trail;

            public PictureFinder(string output, char gender)
            {
                root = Path.Combine(output, "pictures", gender.ToString());
                var optimised = Path.Combine(output, "optimised");
                trail = new Trail(Directory.Exists(optimised) ? Directory.EnumerateFiles(optimised, "combine_map.json", SearchOption.AllDirectories) : Array.Empty<string>(), Array.Empty<string>());
            }

            public string Of(PieceKey k)
            {
                var at = trail.Combined(k) ?? k;
                var file = Path.Combine(root, at.Coll, $"{k.Comp}_{at.Index:000}_a.webp");
                return File.Exists(file) ? file : null;
            }
        }
    }
}
