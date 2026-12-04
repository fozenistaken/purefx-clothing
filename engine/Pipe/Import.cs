using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public static partial class Import
    {
        public sealed class Config
        {
            public List<string> Sources { get; set; } = new();
            public string Into { get; set; }
            public string Gender { get; set; } = "auto";
            public string Unclear { get; set; }
            public string Duplicates { get; set; } = "skip";
            public string Variants { get; set; } = "merge";
            public string Pending { get; set; }
            public Dictionary<string, string> Known { get; set; }
            public Dictionary<string, string> Answers { get; set; }
            public double Load { get; set; } = 0.7;
        }

        public sealed record Added(string Key, string Fingerprint, object Slot, string From);
        public sealed record Skipped(string From, string Reason);
        public sealed record Changed(string From, string Done);
        public sealed record Problem(string Key, string Reason);

        sealed record Source(string Path, string From, string Release);
        sealed record Named(string Name, char? Gender, string Coll);
        sealed record Part(bool Model, string Comp, int Index, char Lod, string Letter, string Race, bool Alternate);
        sealed record Colour(string File, string Letter, string Race);
        sealed class Loose { public Source Model; public Part Part; public char Gender; public List<Colour> Colours; public bool Answered; }

        const string OutName = "added";
        const string CharacterReason = "singleplayer character version", TextureReason = "only a texture for a game piece: it does not bring its own model";
        const string UnclearReason = "male or female is not clear";
        const int MaxColours = 26, MaxPerSlot = 255, MaxDepth = 5;

        static readonly string[] Quiet = { ".meta", ".lua", ".xml", ".ymt", ".ytd", ".ydd", ".json", ".yld" };
        const string EscrowReason = "locked by FiveM escrow: only its seller can unlock it", BrokenReason = "not a GTA model or texture file, or a damaged one";
        static readonly Regex Character = new(@"^(franklin|michael|trevor|player_(zero|one|two)(_p)?)(\^.*)?$", RegexOptions.IgnoreCase);
        static readonly Regex SinglePlayer = new(@"^(sp|single ?player|story ?mode)$", RegexOptions.IgnoreCase);
        static readonly Regex OtherPed = new(@"^([agsu]_[mf]_[myo]_\w+)$|^(?!mp_[mf]_freemode_01)([a-z]\w*)\^", RegexOptions.IgnoreCase);
        static readonly Regex Female = new(@"female|famele|kad[iı]n|women|woman|girl|mp_f|(?<![a-z])f(?![a-z])", RegexOptions.IgnoreCase);
        static readonly Regex Male = new(@"(?<![a-z])(male|men|man|erkek|guy|boy)(?![a-z])|mp_m", RegexOptions.IgnoreCase);
        static readonly Regex Prefixed = new(@"^mp_([mf])_freemode_01(?:_(p_)?([a-z0-9_]+?))?\^(.+)$", RegexOptions.IgnoreCase);
        static readonly Regex CollectionList = new(@"^mp_([mf])_freemode_01_(.+)\.ymt$", RegexOptions.IgnoreCase);
        static readonly string Comps = string.Join("|", Packs.CompPrefix);
        static readonly Regex CompModel = new($@"^({Comps})_(\d{{3}})_([urm])(_\d+)?\.ydd$"), CompTexture = new($@"^({Comps})_diff_(\d{{3}})_([a-z])_([a-z]{{3}})\.ytd$");
        static readonly Regex PropModel = new(@"^(p_[a-z]+)_(\d{3})(_\d+)?\.ydd$"), PropTexture = new(@"^(p_[a-z]+)_diff_(\d{3})_([a-z])(?:_([a-z]{3}))?\.ytd$");

        static List<Skipped> skipped;
        static List<Changed> changed;
        static List<string> loosePieces;
        static readonly Dictionary<string, Loose> models = new();
        static int unpacked;

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), Views.Json);
            Throttle.Set(C.Load);
            foreach (var s in C.Sources) if (!File.Exists(s) && !Directory.Exists(s)) return Views.Missing($"not found: {s}");
            skipped = new(); changed = new(); loosePieces = new(); models.Clear(); hashes.Clear(); unpacked = 0;
            string into = Path.GetFullPath(C.Into).TrimEnd('\\', '/');
            if (Directory.Exists(into) && !File.Exists(Path.Combine(into, "import_report.json")) && Directory.EnumerateFileSystemEntries(into).Any())
                return Views.Missing($"{into} holds other files: pick an empty folder");
            if ((C.Duplicates == "ask" || C.Variants == "ask" || C.Answers != null) && string.IsNullOrEmpty(C.Pending)) return Views.Missing("no folder for the pieces that wait for an answer");
            if (C.Answers == null && ReadWaiting(C.Pending).Count > 0) return Views.Missing("pieces from the last time still wait for an answer");
            RemoveLeftovers(Path.GetDirectoryName(into));
            string work = Path.Combine(Path.GetDirectoryName(into), $"_import-{Environment.ProcessId}");
            Directory.CreateDirectory(work);
            try
            {
                var prog = new Progress(work);
                prog.Plan("read", C.Sources.Count); prog.Plan("pack", 1); prog.Plan("check", 1); prog.Stage("import"); prog.Start("read");
                var files = new List<Source>();
                foreach (var s in C.Sources) { Collect(s, work, files); prog.Done("read"); }
                prog.Start("pack");
                var last = C.Unclear is "m" or "f" || C.Answers != null ? Last(into) : null;
                var merged = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var oldPrints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var added = Build(C, files, into, work, merged, oldPrints);
                prog.Done("pack");
                prog.Start("check");
                var (problems, fixable) = Check(added.Select(a => a.Key).Concat(merged), into);
                if (last != null) { problems.AddRange(last.Problems.Where(p => !merged.Contains(p.Key))); fixable += last.Fixable; }
                if (last != null && C.Answers != null) { skipped.AddRange(last.Skipped); changed.AddRange(last.Changed); loosePieces.AddRange(last.AsNew); }
                if (C.Answers != null && Directory.Exists(C.Pending)) Directory.Delete(C.Pending, true);
                var joined = merged.Select(k => new Merged(k, oldPrints.GetValueOrDefault(k), Classify.Fingerprint(Find(Items(into), k)))).ToList();
                prog.Done("check");
                var report = new
                {
                    added, skipped = skipped.OrderBy(s => s.From, StringComparer.OrdinalIgnoreCase), changed = changed.OrderBy(c => c.From, StringComparer.OrdinalIgnoreCase),
                    problems = problems.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Reason, StringComparer.Ordinal), fixable,
                    merged = joined, waiting = ReadWaiting(C.Pending).Count,
                    asNew = loosePieces.OrderBy(f => f, StringComparer.OrdinalIgnoreCase),
                };
                Directory.CreateDirectory(into);
                SafeFile.WriteAllText(Path.Combine(into, "import_report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions(Detect.Json) { WriteIndented = true }));
                prog.Stage("done");
                Console.WriteLine($"import: {added.Count} pieces added, {changed.Count} files converted, {skipped.Count} files skipped, {fixable} files for Optimise to fix");
                Console.WriteLine("done");
                return 0;
            }
            finally { Directory.Delete(work, true); }
        }

        static void RemoveLeftovers(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir, "_import-*"))
            {
                if (!int.TryParse(Path.GetFileName(d)["_import-".Length..], out int id)) continue;
                try { System.Diagnostics.Process.GetProcessById(id).Dispose(); }
                catch (ArgumentException) { Directory.Delete(d, true); }
            }
        }

        sealed class Report { public List<Problem> Problems { get; set; } = new(); public List<Skipped> Skipped { get; set; } = new(); public List<Changed> Changed { get; set; } = new(); public List<string> AsNew { get; set; } = new(); public int Fixable { get; set; } }

        static Report Last(string into)
        {
            var file = Path.Combine(into, "import_report.json");
            return File.Exists(file) ? JsonSerializer.Deserialize<Report>(File.ReadAllText(file), Views.Json) : null;
        }

        static (List<Problem> problems, int fixable) Check(IEnumerable<string> pieces, string into)
        {
            var keys = pieces.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (keys.Count == 0) return (new(), 0);
            var mine = new List<(Collection c, string file, string key)>();
            foreach (var c in Packs.Read(new[] { into }, (_, _) => { }).SelectMany(r => r.Collections))
                foreach (var f in c.Files)
                {
                    var name = Path.GetFileName(f);
                    if (Packs.Parse(name[(name.IndexOf('^') + 1)..]) is not { } part) continue;
                    var key = new PieceKey(c.Ped[3], c.Name, part.prefix, part.index).ToString();
                    if (keys.Contains(key)) mine.Add((c, f, key));
                }
            var found = new System.Collections.Concurrent.ConcurrentBag<Problem>();
            var rules = new Optimise.Config();
            Nd.ParallelFor(mine.Count, i =>
            {
                var (c, f, key) = mine[i];
                try { Optimise.CheckFile(c, f, rules, (_, reason) => found.Add(new Problem(key, $"{Path.GetFileName(f)}: {reason}"))); }
                catch (Exception) { found.Add(new Problem(key, $"{Path.GetFileName(f)}: the file cannot be read")); }
            });
            return (found.ToList(), mine.Count(m => Optimise.WillFix(m.file)));
        }

        static void Skip(string from, string reason) => skipped.Add(new Skipped(from, reason));

        static string NewFolder(string work, string kind) => Directory.CreateDirectory(Path.Combine(work, $"{kind}{unpacked++}")).FullName;

        static void Collect(string source, string work, List<Source> files)
        {
            source = Path.GetFullPath(source).TrimEnd('\\', '/');
            string parent = Path.GetDirectoryName(source) ?? source;
            if (File.Exists(source)) Take(source, Path.Combine(Path.GetFileName(parent), Path.GetFileName(source)), parent, work, files, 0);
            else Folder(source, Path.GetFileName(source), work, files, 0);
        }

        static void Folder(string folder, string from, string work, List<Source> files, int depth)
        {
            var told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var r = Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar);
                int at = Array.FindIndex(r, p => p.Equals(Packs.EnhancedFolder, StringComparison.OrdinalIgnoreCase));
                if (at >= 0 && at < r.Length - 1 && Directory.Exists(Path.Combine(r[..at].Prepend(folder).Append("stream").ToArray())))
                {
                    var copy = Path.Combine(r[..(at + 1)].Prepend(from).ToArray());
                    if (told.Add(copy)) Skip(copy, "GTA V Enhanced copy of the stream folder beside it: the stream folder is used");
                    continue;
                }
                string release = r.Length > 2 ? Path.Combine(folder, r[0], r[1]) : r.Length == 2 ? Path.Combine(folder, r[0]) : folder;
                Take(f, Path.Combine(r.Prepend(from).ToArray()), release, work, files, depth);
            }
        }

        static bool Wanted(string name)
        {
            var ext = Path.GetExtension(name).ToLowerInvariant();
            return Quiet.Contains(ext) || ext is ".rpf" or ".dds" || Archives.Is(name) || Archives.IsNextVolume(name) || Archives.IsNumbered(name) || Hidden(name);
        }

        static bool Hidden(string name) => Path.GetFileName(name).StartsWith("._") || name.Contains("__MACOSX", StringComparison.OrdinalIgnoreCase);

        static bool PictureOfXml(string file)
        {
            var folder = Path.GetDirectoryName(file);
            return File.Exists(folder + ".ydd.xml") || File.Exists(folder + ".ytd.xml");
        }

        static void Take(string file, string from, string release, string work, List<Source> files, int depth)
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (Hidden(from) || Archives.IsNextVolume(file) || ext == ".dds" && PictureOfXml(file)) return;
            if (Archives.IsNumbered(file)) Skip(from, "a split archive: join its parts first");
            else if (Archives.Is(file)) Archive(file, from, work, files, depth);
            else if (ext == ".rpf") Unpack(file, from, work, files);
            else if (Legacy.XmlName(file) is { } name) Make(from, work, name, "XML export converted", () => Legacy.FromXml(file), to => files.Add(new Source(to, from, release)));
            else if (!Quiet.Contains(ext)) Skip(from, "not a clothing file");
            else if (ext is ".ydd" or ".ytd") Model(file, from, release, work, files);
            else files.Add(new Source(file, from, release));
        }

        static void Archive(string file, string from, string work, List<Source> files, int depth)
        {
            if (depth == MaxDepth) { Skip(from, "archives inside archives, too many levels deep"); return; }
            var dir = NewFolder(work, "archive");
            Archives.Unpack(file, dir, Wanted, (inside, reason) => Skip(inside == "" ? from : Path.Combine(from, inside.Replace('/', Path.DirectorySeparatorChar)), reason));
            if (file.StartsWith(work + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) File.Delete(file);
            if (file.EndsWith(".oiv", StringComparison.OrdinalIgnoreCase)) dir = Archives.OpenIv(dir, Path.Combine(work, $"package{unpacked++}"));
            Folder(dir, from, work, files, depth + 1);
        }

        static void Model(string file, string from, string release, string work, List<Source> files)
        {
            var state = Legacy.State(file);
            if (state == FileState.Escrow) Skip(from, EscrowReason);
            else if (state == FileState.Enhanced) Make(from, work, Path.GetFileName(file), "GTA V Enhanced file converted", () => Legacy.FromEnhanced(file, work), to => files.Add(new Source(to, from, release)));
            else files.Add(new Source(file, from, release));
        }

        static void Make(string from, string work, string name, string done, Func<byte[]> make, Action<string> use)
        {
            var to = Path.Combine(NewFolder(work, "made"), name);
            try { SafeFile.WriteAllBytes(to, make()); }
            catch (Exception e) { Skip(from, $"could not be converted ({e.Message})"); return; }
            changed.Add(new Changed(from, done));
            use(to);
        }

        static void Unpack(string file, string from, string work, List<Source> files)
        {
            var dir = NewFolder(work, "rpf");
            int found = 0;
            try
            {
                var rpf = new RpfFile(file, Path.GetFileName(file));
                string error = null;
                rpf.ScanStructure(_ => { }, e => error ??= e);
                void Walk(RpfFile r)
                {
                    foreach (var e in r.AllEntries?.OfType<RpfFileEntry>() ?? Enumerable.Empty<RpfFileEntry>())
                    {
                        if (!Quiet.Contains(Path.GetExtension(e.NameLower)) || e.NameLower.EndsWith(".xml")) continue;
                        var data = r.ExtractFile(e);
                        if (data == null) continue;
                        string folder = e.Parent?.NameLower ?? "", name = e.Name;
                        name = Archives.InPed(folder, name);
                        var to = Path.Combine(dir, (found++).ToString(), name);
                        Extract.Write(to, data, e);
                        string inside = from + Path.DirectorySeparatorChar + e.Path;
                        if (e.NameLower.EndsWith(".ydd") || e.NameLower.EndsWith(".ytd")) Model(to, inside, file, work, files);
                        else files.Add(new Source(to, inside, file));
                    }
                    foreach (var child in r.Children ?? new()) Walk(child);
                }
                Walk(rpf);
                if (found == 0) Skip(from, error != null ? "the archive is encrypted or damaged" : "no clothing inside");
            }
            catch (Exception) { if (found == 0) Skip(from, "the archive is encrypted or damaged"); else Skip(from, "part of the archive could not be read"); }
        }

        static Named Bare(string file)
        {
            var n = Regex.Replace(Path.GetFileName(file), @"\s*\(\d+\)(?=\.[a-z]+$)", "", RegexOptions.IgnoreCase);
            n = Regex.Replace(Regex.Replace(n, @"\s+", ""), @"^(.*\^)?decal_", "$1decl_", RegexOptions.IgnoreCase);
            var m = Prefixed.Match(n);
            if (!m.Success) return new Named(n.ToLowerInvariant(), null, null);
            var coll = m.Groups[3].Success ? m.Groups[3].Value.ToLowerInvariant() : null;
            return new Named(m.Groups[4].Value.ToLowerInvariant(), char.ToLowerInvariant(m.Groups[1].Value[0]), coll == "p" ? null : coll);
        }

        static Part Read(string name)
        {
            Match m;
            if ((m = CompModel.Match(name)).Success) return new Part(true, m.Groups[1].Value, int.Parse(m.Groups[2].Value), m.Groups[3].Value[0], null, null, m.Groups[4].Success);
            if ((m = CompTexture.Match(name)).Success) return new Part(false, m.Groups[1].Value, int.Parse(m.Groups[2].Value), 'u', m.Groups[3].Value, m.Groups[4].Value, false);
            if ((m = PropModel.Match(name)).Success && Packs.AnchorOfProp.ContainsKey(m.Groups[1].Value)) return new Part(true, m.Groups[1].Value, int.Parse(m.Groups[2].Value), 'u', null, null, m.Groups[3].Success);
            if ((m = PropTexture.Match(name)).Success && Packs.AnchorOfProp.ContainsKey(m.Groups[1].Value)) return new Part(false, m.Groups[1].Value, int.Parse(m.Groups[2].Value), 'u', m.Groups[3].Value, "uni", false);
            return null;
        }

        static List<Added> Build(Config C, List<Source> files, string into, string work, HashSet<string> merged, Dictionary<string, string> oldPrints)
        {
            var old = new List<PackResource>(); var oldItems = new List<ItemRef>();
            if (File.Exists(Path.Combine(into, "fxmanifest.lua")))
            {
                old = Packs.Read(new[] { into }, (k, r) => throw new Exception($"the added pack is damaged: {k}: {r}"));
                oldItems = Items(into);
            }
            var have = new Dictionary<string, string>();
            foreach (var i in oldItems) { var print = Classify.Fingerprint(i); have[print] = oldPrints[PieceKey.Of(i).ToString()] = print; }
            var from = new Dictionary<(string ped, string coll), string>(); var held = new List<Held>(); var more = new List<More>();
            List<Collection> whole = new(); List<Loose> loose; var creatures = new List<string>();
            if (C.Answers != null) (loose, more) = Answered(C, into);
            else
            {
                var used = new HashSet<string>();
                whole = Collections(C, files, used, have, from, creatures, work);
                var pieces = LoosePieces(files.Where(f => !used.Contains(f.Path)).ToList(), C.Gender, C.Unclear);
                loose = pieces.Count == 0 ? pieces : Once(C, pieces, whole, oldItems, from, held, more);
                foreach (var m in more) models[m.From] = pieces.First(x => x.Model.From == m.From);
            }
            loose.AddRange(AddMore(old, more, m => models[m.From], work, merged));

            var fresh = new List<PackResource>();
            if (whole.Count > 0) fresh.Add(new PackResource { Name = "dropped", Dir = work, Collections = whole, OtherFiles = creatures });
            var looseAt = new Dictionary<(string ped, string coll, string comp, int index), Loose>();
            if (loose.Count > 0) fresh.AddRange(LooseResource(loose, Path.Combine(work, "loose"), looseAt));
            var added = new List<Added>(); var keys = new Dictionary<Loose, string>();
            if (fresh.Count > 0 || merged.Count > 0) Combined(old, fresh, looseAt, from, into, work, added, keys);
            if (held.Count > 0) WriteWaiting(held, keys, into, C.Pending, work);
            return added;
        }

        static void Combined(List<PackResource> old, List<PackResource> fresh, Dictionary<(string ped, string coll, string comp, int index), Loose> looseAt, Dictionary<(string ped, string coll), string> from, string into, string work, List<Added> added, Dictionary<Loose, string> keys)
        {
            var temp = Path.Combine(work, "out");
            var place = Combine.Run(old.Concat(fresh).ToList(), temp, new Combine.Options { OutName = OutName }, (_, _) => { });
            foreach (var c in old.SelectMany(r => r.Collections))
            {
                var p = place[c.Key];
                if (!p.NewName.Equals(c.Name, StringComparison.OrdinalIgnoreCase) || p.Offset.Values.Any(o => o != 0)) throw new Exception($"{c.Name} would be renumbered: nothing was changed");
            }
            File.Delete(Path.Combine(temp, "combine_map.json"));
            Swap(temp, into);

            var now = Items(into).GroupBy(i => PieceKey.Of(i).ToString(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (var c in fresh.SelectMany(r => r.Collections))
                foreach (var (comp, count) in c.Drawables.Concat(c.Props))
                    for (int i = 0; i < count; i++)
                    {
                        var p = place[c.Key];
                        var key = new PieceKey(c.Ped[3], p.Name(comp), comp, i + p.Offset[comp]);
                        string origin = looseAt.TryGetValue((c.Ped, c.Name, comp, i), out var l) ? l.Model.From : $"{from.GetValueOrDefault((c.Ped, c.Name))} {comp} {i}";
                        if (l != null) keys[l] = key.ToString();
                        if (now.TryGetValue(key.ToString(), out var item)) added.Add(new Added(key.ToString(), Classify.Fingerprint(item), key.Slot, origin));
                        else Skip(origin, "the collection lists this piece, but its model file is missing");
                    }
        }

        static void Swap(string temp, string into)
        {
            var old = into + ".old";
            if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Directory.Exists(into)) Directory.Move(into, old);
            try { Directory.Move(temp, into); }
            catch { if (Directory.Exists(old)) Directory.Move(old, into); throw; }
            if (Directory.Exists(old)) Directory.Delete(old, true);
        }

        static List<Collection> Collections(Config C, List<Source> files, HashSet<string> used, Dictionary<string, string> have, Dictionary<(string, string), string> from, List<string> creatures, string work)
        {
            var list = new List<Collection>(); var lists = new HashSet<string>(); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var taken = new Dictionary<string, string>();
            var found = new List<Source>(); var origin = new Dictionary<Collection, (string coll, string release)>();
            var byColl = files.Select(f => (f, b: Bare(f.Path))).Where(x => x.b.Coll != null && x.f.Path.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) | x.f.Path.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
                .GroupBy(x => (x.b.Gender, x.b.Coll, x.f.Release)).ToDictionary(g => g.Key, g => g.Select(x => x.f).ToList());
            foreach (var f in files.Where(f => f.Path.EndsWith(".ymt", StringComparison.OrdinalIgnoreCase)))
            {
                used.Add(f.Path);
                if (Path.GetFileName(f.Path).Contains("creaturemetadata", StringComparison.OrdinalIgnoreCase)) { found.Add(f); continue; }
                var m = CollectionList.Match(Regex.Replace(Path.GetFileName(f.Path), @"^mp_[mf]_freemode_01[^^]*\^", ""));
                if (!m.Success) { Skip(f.From, "its name is not <ped>_<collection>.ymt"); continue; }
                char g = char.ToLowerInvariant(m.Groups[1].Value[0]); string coll = m.Groups[2].Value.ToLowerInvariant(), ped = Paths.Ped(g);
                var mine = byColl.Where(b => b.Key.Gender == g && b.Key.Coll == coll).OrderByDescending(b => b.Key.Release == f.Release).Select(b => b.Value).FirstOrDefault() ?? new();
                foreach (var x in mine) used.Add(x.Path);
                if (!lists.Add(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(File.ReadAllBytes(f.Path))))) { Skip(f.From, "the same collection was already taken from another folder"); continue; }
                foreach (var x in mine.Where(x => Read(Bare(x.Path).Name)?.Alternate == true)) Skip(x.From, "alternate model (_1, _2): not carried over");
                var c = new Collection
                {
                    Ped = ped, Name = coll, Resource = "dropped", YmtPath = f.Path, Meta = Meta(ped, coll),
                    Files = mine.Where(x => Read(Bare(x.Path).Name)?.Alternate == false).Select(x => x.Path).ToList(),
                };
                while (!names.Add(c.Key)) c.Name += "_2";
                try { Packs.ReadYmt(c, (_, _) => { }); }
                catch (Exception e) { Skip(f.From, $"the clothing list cannot be read ({e.Message})"); continue; }
                if (c.Files.Count == 0) { Skip(f.From, "no models next to this clothing list that can be read"); continue; }
                var prints = Prints(c, g);
                if (prints.Count > 0 && prints.All(have.ContainsKey)) 
                {
                    if (C.Duplicates != "add" || C.Unclear is "m" or "f") { Skip(f.From, "every piece of this collection is already added"); continue; }
                    changed.Add(new Changed(f.From, "every piece of this collection was already added: added again"));
                }
                if (prints.Count > 0 && prints.All(taken.ContainsKey)) { Skip(f.From, $"every piece of it comes with {taken[prints[0]]} too"); continue; }
                foreach (var x in prints) taken.TryAdd(x, f.From);
                from[(ped, c.Name)] = f.From;
                origin[c] = (coll, f.Release);
                list.Add(c);
            }
            Creatures(files, found, list, origin, creatures, work);
            foreach (var x in files.Where(f => !used.Contains(f.Path) && (f.Path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) || f.Path.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)
                || f.Path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || f.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))) used.Add(x.Path);
            return list;
        }

        /// <summary>Creature metadata (hair cuts, heels) goes with the collections whose shop meta names it, copied under a
        /// name of the collection's own so two mods with the same file name stay apart.</summary>
        static void Creatures(List<Source> files, List<Source> found, List<Collection> list, Dictionary<Collection, (string coll, string release)> origin, List<string> creatures, string work)
        {
            if (found.Count == 0) return;
            var shops = new List<(string ped, string dlc, string creature, string release)>();
            foreach (var f in files.Where(f => f.Path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)))
            {
                var d = new XmlDocument();
                try { d.Load(f.Path); } catch (XmlException) { continue; }
                var r = d.DocumentElement;
                if (r?.Name == "ShopPedApparel") shops.Add((r["pedName"]?.InnerText.Trim() ?? "", r["dlcName"]?.InnerText.Trim() ?? "", r["creatureMetaData"]?.InnerText.Trim() ?? "", f.Release));
            }
            var carried = new HashSet<Source>();
            foreach (var c in list)
            {
                var (coll, release) = origin[c];
                var name = shops.Where(s => s.ped.Equals(c.Ped, StringComparison.OrdinalIgnoreCase) && s.dlc.Equals(coll, StringComparison.OrdinalIgnoreCase)).OrderByDescending(s => s.release == release).Select(s => s.creature).FirstOrDefault();
                var file = string.IsNullOrEmpty(name) ? null : found.Where(x => Path.GetFileName(x.Path).Equals(name + ".ymt", StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Release == release).FirstOrDefault();
                if (file == null) continue;
                var own = CreatureMeta.NameOf(c.Ped[3].ToString(), c.Name);
                var to = Path.Combine(work, "creature", own + ".ymt");
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                SafeFile.Copy(file.Path, to);
                c.Meta.DocumentElement["creatureMetaData"].InnerText = own;
                creatures.Add(to); carried.Add(file);
            }
            foreach (var x in found.Where(x => !carried.Contains(x))) Skip(x.From, "creature metadata (hair cuts, heels) that no added collection names: not carried over");
        }

        static List<string> Prints(Collection c, char g)
        {
            var parts = c.Files.Select(f => (f, p: Read(Bare(f).Name))).ToList();
            return parts.Where(x => x.p.Model).Select(m => Classify.Fingerprint(new[] { m.f }.Concat(parts.Where(x => !x.p.Model && x.p.Comp == m.p.Comp && x.p.Index == m.p.Index)
                .GroupBy(x => x.p.Letter).OrderBy(x => x.Key).Select(x => x.OrderBy(t => Pictures.RacePref(t.p.Race)).First().f)), g)).ToList();
        }

        internal static XmlDocument Meta(string ped, string coll)
        {
            var d = new XmlDocument();
            d.LoadXml($"<ShopPedApparel><pedName>{ped}</pedName><dlcName>{coll}</dlcName><fullDlcName>{ped}_{coll}</fullDlcName><eCharacter>SCR_CHAR_MULTIPLAYER{(ped[3] == 'f' ? "_F" : "")}</eCharacter><creatureMetaData /><pedOutfits /><pedComponents /><pedProps /></ShopPedApparel>");
            return d;
        }

        static int SharedFolders(string a, string b) =>
            Path.GetDirectoryName(a).Split(Path.DirectorySeparatorChar).Zip(Path.GetDirectoryName(b).Split(Path.DirectorySeparatorChar)).TakeWhile(p => p.First.Equals(p.Second, StringComparison.OrdinalIgnoreCase)).Count();

        static List<Colour> Letters(IEnumerable<(Source f, Part p)> textures)
        {
            var first = textures.OrderBy(t => t.f.Path, StringComparer.OrdinalIgnoreCase).GroupBy(t => t.p.Letter).OrderBy(g => g.Key).Select(g => g.OrderBy(t => Pictures.RacePref(t.p.Race)).First()).Take(MaxColours);
            return first.Select((t, i) => new Colour(t.f.Path, ((char)('a' + i)).ToString(), t.p.Race)).ToList();
        }

        static string[] Folders(string from) => (Path.GetDirectoryName(from) ?? "").Split(Path.DirectorySeparatorChar).Select(s => s.Trim()).ToArray();

        static string NotFreemode(Source f)
        {
            var parts = f.From.Split(Path.DirectorySeparatorChar).Select(s => s.Trim()).ToArray();
            if (parts.Any(Character.IsMatch)) return CharacterReason;
            var other = parts[..^1].Append(Path.GetFileName(f.Path)).Select(s => OtherPed.Match(s)).FirstOrDefault(m => m.Success);
            return other == null ? null : $"made for another character ({(other.Groups[1].Success ? other.Groups[1] : other.Groups[2]).Value.ToLowerInvariant()})";
        }

        static bool OtherVersionOf(Source f, Part p, List<(Source f, Named b, Part p)> read)
        {
            var parts = Folders(f.From); int at = Array.FindIndex(parts, SinglePlayer.IsMatch);
            if (at < 0) return false;
            string root = string.Concat(parts.Take(at).Select(x => x + Path.DirectorySeparatorChar));
            return read.Any(x => x.p is { Model: true } && x.p.Comp == p.Comp && x.f.From.StartsWith(root, StringComparison.OrdinalIgnoreCase) && !Folders(x.f.From).Any(SinglePlayer.IsMatch));
        }

        static List<(Source f, Part p)> Nearby(Source f, Part p, Named b, char g, List<(Source f, Named b, Part p)> textures, HashSet<string> modelFolders)
        {
            var dir = Path.GetDirectoryName(f.From);
            for (int up = 0; up < 3 && !string.IsNullOrEmpty(dir); up++, dir = Path.GetDirectoryName(dir))
            {
                var found = textures.Where(t => t.p.Comp == p.Comp && t.p.Index == p.Index && t.b.Coll == b.Coll && (t.b.Gender ?? g) == g
                    && t.f.From.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && !modelFolders.Contains($"{Path.GetDirectoryName(t.f.From)}|{p.Comp}".ToLowerInvariant())).Select(t => (t.f, t.p)).ToList();
                if (found.Count > 0) return found;
                if (Archives.Is(dir) || dir.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)) break;
            }
            return new();
        }

        static List<Colour> Letter(IEnumerable<Colour> colours) => colours.Select((c, i) => c with { Letter = ((char)('a' + i)).ToString() }).ToList();

        static List<Colour> EveryFolder(IEnumerable<(Source f, Part p)> textures) =>
            Letter(textures.OrderBy(t => t.f.From, StringComparer.OrdinalIgnoreCase).GroupBy(t => (Path.GetDirectoryName(t.f.From), t.p.Letter)).Select(g => g.OrderBy(t => Pictures.RacePref(t.p.Race)).First())
                .Select(t => new Colour(t.f.Path, "", t.p.Race)).Take(MaxColours));

        static List<Loose> LoosePieces(List<Source> files, string gender, string unclear)
        {
            var read = new List<(Source f, Named b, Part p)>();
            foreach (var f in files)
            {
                if (NotFreemode(f) is { } reason) { Skip(f.From, reason); continue; }
                var b = Bare(f.Path);
                read.Add((f, b, Read(b.Name)));
            }
            var modelFolders = read.Where(x => x.p is { Model: true }).Select(x => $"{Path.GetDirectoryName(x.f.From)}|{x.p.Comp}".ToLowerInvariant()).ToHashSet();
            foreach (var x in read.Where(x => x.p is { Model: false } && Legacy.State(x.f.Path) == FileState.Broken)) Skip(x.f.From, BrokenReason);
            var textures = read.Where(x => x.p is { Model: false } && Legacy.State(x.f.Path) != FileState.Broken).ToList();
            var usedTextures = new HashSet<string>(); var unclearFrom = new HashSet<string>(); var list = new List<Loose>(); var orphans = new List<(Source f, Part p, char g)>();
            foreach (var x in read.Where(x => x.p == null && !x.f.Path.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))) Skip(x.f.From, "not a clothing model name");

            void Add(Source f, Part p, char g, List<Colour> colours)
            {
                foreach (var c in colours) usedTextures.Add(c.File);
                list.Add(new Loose { Model = f, Part = p, Gender = g, Colours = colours, Answered = unclearFrom.Contains(f.From) });
            }

            foreach (var (f, b, p) in read.Where(x => x.p is { Model: true }))
            {
                if (p.Alternate) { Skip(f.From, "alternate model (_1, _2): not carried over"); continue; }
                if (OtherVersionOf(f, p, read)) { Skip(f.From, "singleplayer version: the other version of it is used"); continue; }
                char? g = b.Gender ?? (gender is "m" or "f" ? gender[0] : Female.IsMatch(f.From) ? 'f' : Male.IsMatch(f.From) ? 'm' : unclear is "m" or "f" ? unclear[0] : null);
                if (b.Gender == null && gender is not ("m" or "f") && !Female.IsMatch(f.From) && !Male.IsMatch(f.From)) unclearFrom.Add(f.From);
                if (g == null) { Skip(f.From, UnclearReason); continue; }
                if (Legacy.State(f.Path) == FileState.Broken) { Skip(f.From, BrokenReason); continue; }
                var mine = textures.Where(t => t.f.Release == f.Release && t.p.Comp == p.Comp && t.p.Index == p.Index && t.b.Coll == b.Coll && (t.b.Gender ?? g) == g).ToList();
                if (mine.Count == 0 && Nearby(f, p, b, g.Value, textures, modelFolders) is { Count: > 0 } nearby) { Add(f, p, g.Value, EveryFolder(nearby)); foreach (var t in nearby) usedTextures.Add(t.f.Path); continue; }
                if (mine.Count == 0) { orphans.Add((f, p, g.Value)); continue; }
                int near = mine.Max(t => SharedFolders(t.f.From, f.From));
                Add(f, p, g.Value, Letters(mine.Where(t => SharedFolders(t.f.From, f.From) == near).Select(t => (t.f, t.p))));
            }

            foreach (var group in orphans.GroupBy(o => (o.f.Release, o.p.Comp, o.g)))
            {
                var sets = textures.Where(t => t.f.Release == group.Key.Release && t.p.Comp == group.Key.Comp).GroupBy(t => t.p.Index).Where(s => s.All(t => !usedTextures.Contains(t.f.Path))).OrderBy(s => s.Key).Select(s => s.ToList()).ToList();
                var models = group.OrderBy(o => o.p.Index).ToList();
                for (int i = 0; i < models.Count; i++)
                {
                    List<(Source f, Named b, Part p)> set = null;
                    if (sets.Count == models.Count) set = sets[i];
                    else if (sets.Count > 0)
                    {
                        var score = sets.Select(s => s.Max(t => SharedFolders(t.f.From, models[i].f.From))).ToList();
                        var nearest = sets.Where((_, n) => score[n] == score.Max()).ToList();
                        if (nearest.Count == 1) set = nearest[0];
                    }
                    if (set == null) Skip(models[i].f.From, "no textures found for it");
                    else Add(models[i].f, models[i].p, models[i].g, Letters(set.Select(t => (t.f, t.p))));
                }
            }
            foreach (var t in textures.Where(t => !usedTextures.Contains(t.f.Path))) Skip(t.f.From, read.Any(x => x.p is { Model: true } && x.p.Comp == t.p.Comp) ? "a texture without a model that was added" : TextureReason);
            foreach (var x in read.Where(x => x.p == null && x.f.Path.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))) Skip(x.f.From, "not a clothing texture name");
            return list;
        }

        static List<PackResource> LooseResource(List<Loose> loose, string dir, Dictionary<(string, string, string, int), Loose> at)
        {
            var stream = Path.Combine(dir, "stream"); Directory.CreateDirectory(stream);
            var metas = new List<string>();
            foreach (var g in loose.GroupBy(l => l.Gender))
            {
                string ped = Paths.Ped(g.Key); var counts = new Dictionary<string, int>(); var pieces = new SortedDictionary<int, List<YmtPiece>>();
                foreach (var l in g.OrderBy(l => l.Model.From, StringComparer.OrdinalIgnoreCase))
                {
                    int n = counts.GetValueOrDefault(l.Part.Comp); counts[l.Part.Comp] = n + 1;
                    int part = n / MaxPerSlot + 1, index = n % MaxPerSlot; bool prop = l.Part.Comp.StartsWith("p_"); string coll = $"loose{part}";
                    if (!pieces.TryGetValue(part, out var list)) pieces[part] = list = new();
                    list.Add(new YmtPiece(l.Part.Comp, l.Part.Lod, l.Colours.Select(c => c.Race).ToList()));
                    string stem = Path.Combine(stream, $"{ped}{(prop ? "_p" : "")}_{coll}^{l.Part.Comp}");
                    SafeFile.Copy(l.Model.Path, $"{stem}_{index:000}{(prop ? "" : "_" + l.Part.Lod)}.ydd");
                    foreach (var c in l.Colours) SafeFile.Copy(c.File, $"{stem}_diff_{index:000}_{c.Letter}{(prop ? "" : "_" + c.Race)}.ytd");
                    at[(ped, coll, l.Part.Comp, index)] = l;
                }
                foreach (var (part, list) in pieces)
                {
                    string coll = $"loose{part}";
                    SafeFile.WriteAllBytes(Path.Combine(stream, $"{ped}_{coll}.ymt"), YmtAdd.Build(coll, list));
                    metas.Add($"{ped}_{coll}.meta"); SafeFile.Save(Meta(ped, coll), Path.Combine(dir, metas[^1]));
                }
            }
            SafeFile.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), string.Concat(metas.Select(m => $"data_file 'SHOP_PED_APPAREL_META_FILE' '{m}'\n")));
            return Packs.Read(new[] { dir }, (k, r) => throw new Exception($"{k}: {r}"));
        }
    }
}
