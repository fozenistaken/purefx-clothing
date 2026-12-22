using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public static class Apply
    {
        public sealed class LegFiles { public string Ydd { get; set; } public string Ytd { get; set; } }

        public sealed class Config
        {
            public string Library { get; set; }
            public List<string> Packs { get; set; } = new();
            public List<string> Sources { get; set; }
            public bool Link { get; set; }
            public string Classify { get; set; }
            public string Gloves { get; set; }
            public string Handless { get; set; }
            public string GlovesF { get; set; }
            public string HandlessF { get; set; }
            public List<string> Merges { get; set; } = new();
            public string Layout { get; set; }
            public string Base { get; set; }
            public List<string> Layouts { get; set; } = new();
            public List<string> Match { get; set; } = new();
            public List<string> Waiting { get; set; } = new();
            public List<string> Pictures { get; set; } = new();
            public List<string> Maps { get; set; } = new();
            public string Gta { get; set; }
            public int GameBuild { get; set; }
            public string Out { get; set; }
            public LegFiles Legs { get; set; }
            public List<string> Body { get; set; }
            public double Load { get; set; } = 0.7;
        }

        sealed record Change(string Kind, string OldKey, string NewKey, string Fingerprint);
        sealed record Skipped(string Key, string Fingerprint, string Reason);
        sealed record Target(Collection C, int Index);

        const int MaxPerSlot = 255;
        const long Reserve = 1L << 30;
        static readonly Regex ModelLetter = new(@"_([urm])\.ydd$", RegexOptions.IgnoreCase), TextureRace = new(@"_([a-z])_([a-z]{3})\.ytd$", RegexOptions.IgnoreCase);
        static readonly string[] KeyFields = { "arm", "shirt" };
        static readonly string[] DataFields = { "hidden", "removed", "job", "price", "label", "item", "colours", "arm", "shirt" };

        sealed class Job
        {
            public Config C;
            public List<Change> Changes = new(); public List<Skipped> Skips = new(); public SortedDictionary<string, JsonObject> Data = new(StringComparer.Ordinal);
            public List<Collection> Collections; public Dictionary<char, List<ItemRef>> Pieces = new(), Source = new();
            public Layout Locked, Now; public Dictionary<(string coll, string comp), int> Given; public Dictionary<PieceKey, ItemRef> MadeFrom = new(); public HashSet<string> Left = new(); public HashSet<PieceKey> LeftKeys = new(), Removed = new(); public List<(string id, PieceKey at, string[] files)> Made = new(); public HashSet<(string coll, string comp, int index)> Filled = new();
            public Trail Trail; public Dictionary<PieceKey, (PieceKey key, JsonObject edits)> Edited = new();
            public List<(string from, string to)> Folders = new(); public Dictionary<string, XmlDocument> Before = new();
            public Dictionary<char, MeshBin> Bodies = new(); public HashSet<Collection> Touched = new(); public Dictionary<ItemRef, Contents> Prints = new();
        }

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), Views.Json);
            Throttle.Set(C.Load);
            if (!File.Exists(C.Library)) return Views.Missing($"not found: {C.Library}");
            foreach (var p in C.Packs) if (!Directory.Exists(p)) return Views.Missing($"pack folder not found: {p}");
            foreach (var f in C.Match) if (!File.Exists(f) || !MatchName.IsMatch(Path.GetFileName(f))) return Views.Missing($"not a match_<g>.json: {f}");
            foreach (var f in C.Pictures) if (!File.Exists(f)) return Views.Missing($"not found: {f}");
            string outDir = Path.GetFullPath(C.Out).TrimEnd('\\', '/');
            foreach (var p in C.Packs.Select(p => Path.GetFullPath(p).TrimEnd('\\', '/')))
                if (SafeFolder.Overlap(p, outDir)) return Views.Missing($"the output folder and the pack {p} must not be inside each other");

            if (!File.Exists(Path.Combine(outDir, "progress.json")) && Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any(f => !Path.GetFileName(f).StartsWith("progress.json.tmp")))
                return Views.Missing($"{outDir} holds other files: pick an empty folder");
            Directory.CreateDirectory(outDir);
            var prog = new Progress(outDir);
            var edits = JsonNode.Parse(File.ReadAllText(C.Library))["pieces"]?.AsObject() ?? new JsonObject();
            prog.Plan("pack", C.Packs.Count); prog.Plan("read", C.Packs.Count + 4); prog.Plan("edit", edits.Count); prog.Plan("ymt", C.Packs.Count);
            prog.Plan("files", 1); prog.Stage("apply"); prog.Start("pack");
            var j = new Journal(Path.Combine(outDir, "_resume"), Journal.Key(File.ReadAllText(args[1]), C.Packs.Append(C.Library)));
            // the copies are this job's own, and unedited, only between these two marks
            bool resume = j.Passed("cleared") && !j.Passed("edit");
            SafeFile.DeleteLeftovers(outDir);
            if (Room(C.Packs, outDir, C.Link, resume) is string full) return Views.Missing(full);
            if (!resume)
            {
                j.Drop("cleared");
                foreach (var p in C.Packs) SafeFolder.Delete(Path.Combine(outDir, Path.GetFileName(Path.GetFullPath(p).TrimEnd('\\', '/'))));
                j.Drop("edit"); j.Pass("cleared");
            }
            var J = new Job { C = C };
            foreach (var p in C.Packs) { J.Folders.Add((Path.GetFullPath(p).TrimEnd('\\', '/'), LinkPack(p, outDir, J, resume, out var copied))); if (copied) prog.Done("pack"); else prog.Skip("pack"); }
            j.Pass("edit");
            prog.Start("read");
            J.Collections = J.Folders.SelectMany(f => { var r = Packs.Read(new[] { f.to }, (_, _) => { }); prog.Done("read"); return r; })
                .SelectMany(r => r.Collections).Where(c => c.Ymt != null).ToList();
            foreach (var c in J.Collections) J.Before[c.Key] = (XmlDocument)c.Ymt.Clone();
            foreach (char g in "mf")
            {
                J.Pieces[g] = Pictures.FromFolders(J.Folders.Select(f => f.to), g); prog.Done("read");
                J.Source[g] = Pictures.FromFolders((C.Sources ?? C.Packs).Where(Directory.Exists), g); prog.Done("read");
            }
            J.Trail = new Trail(C.Maps, C.Merges);
            J.Locked = Layout.Load(C.Layout); J.Now = Layout.Load(C.Base); J.Given = GivenOut(J.Locked);

            prog.Start("edit");
            var wishes = Wishes(J, edits).OrderBy(w => w.Text, StringComparer.Ordinal).ToList(); prog.Left("edit", wishes.Count);
            foreach (var w in wishes) { Edit(J, w); prog.Done("edit"); }
            KeepLeftPlaces(J);
            prog.Left("ymt", J.Touched.Count); prog.Start("ymt");
            foreach (var c in J.Touched) { WriteYmt(J, c); prog.Done("ymt"); }
            prog.Start("files");

            foreach (var n in new[] { "gear", "gloves", "handless", "match", "items" }) foreach (char g in "mf") File.Delete(Path.Combine(outDir, $"{n}_{g}.json"));
            ScriptFiles.Gloves(C.Gloves, J.Trail, outDir);
            ScriptFiles.Handless(C.Handless, J.Trail, outDir);
            ScriptFiles.Gloves(C.GlovesF, J.Trail, outDir, 'f');
            ScriptFiles.Handless(C.HandlessF, J.Trail, outDir, 'f');
            var markedJobs = J.Edited.Where(e => e.Value.edits["job"] != null).Select(e => e.Key).ToList();
            foreach (char g in "mf") ScriptFiles.Gear(C.Classify, g, outDir, source => ForGear(J, source), markedJobs);

            var matchOf = C.Match.GroupBy(f => MatchName.Match(Path.GetFileName(f)).Groups[1].Value[0]).ToDictionary(g => g.Key, g => g.Last());
            var waiting = C.Waiting.Select(k => PieceKey.TryParse(k, out var p) ? p : null).Where(p => p != null).ToList();
            foreach (char g in "mf")
                if (matchOf.ContainsKey(g) || waiting.Any(w => w.Gender == g)) ScriptFiles.Match(matchOf.GetValueOrDefault(g), g, outDir, Numbers(J), waiting.Where(w => w.Gender == g));
            var layout = string.IsNullOrEmpty(C.Layout) ? null : WriteLayout(J, outDir);
            if (C.Pictures.Count > 0) WriteItems(J, layout, outDir);
            if (!string.IsNullOrEmpty(C.Gta)) Tattoos.Write(C.Gta, C.GameBuild, C.Packs, Path.Combine(outDir, "tattoos.json"));
            Save(Path.Combine(outDir, "apply_report.json"), new { version = 1, changes = J.Changes, skipped = J.Skips });
            Save(Path.Combine(outDir, "script_data.json"), new { version = 1, pieces = J.Data });
            prog.Done("files");
            prog.Stage("done");
            j.Close();
            Console.WriteLine($"apply: {J.Changes.Count} changes, {J.Skips.Count} skipped");
            Console.WriteLine("done");
            return 0;
        }

        static string Room(List<string> packs, string outDir, bool link, bool resume)
        {
            long copied = 0;
            foreach (var p in packs)
            {
                var to = Path.Combine(outDir, Path.GetFileName(Path.GetFullPath(p).TrimEnd('\\', '/')));
                var files = Packs.FilesOf(p).Where(f => !(resume && Same(Path.Combine(to, Path.GetRelativePath(p, f)), f))).ToList();
                var probe = Path.Combine(outDir, "_link_probe");
                SafeFile.Delete(probe);
                bool linked = link && files.FirstOrDefault(f => !SafeFile.ReadOnly(f)) is string one && Link(probe, one);
                copied += files.Where(f => !linked || SafeFile.ReadOnly(f)).Sum(f => new FileInfo(f).Length);
                SafeFile.Delete(probe);
            }
            long free = new DriveInfo(Path.GetPathRoot(outDir)).AvailableFreeSpace;
            if (link && copied > 0) Console.WriteLine($"note: read-only files, and files on another drive than the output folder, cannot be linked: {copied / 1073741824.0:F1} GB are copied");
            return copied + Reserve > free ? $"not enough space: {(copied + Reserve) / 1073741824.0:F1} GB are needed on {Path.GetPathRoot(outDir)}, {free / 1073741824.0:F1} GB are free" : null;
        }

        /// <summary>A hard link in place of a copy. Not for a read-only file: its names share the attribute, so the output
        /// could not be edited without unprotecting the pack's own file.</summary>
        static bool Link(string to, string from) => OperatingSystem.IsWindows() && !SafeFile.ReadOnly(from) && CreateHardLink(to, from, IntPtr.Zero);

        static void Save(string file, object o) => SafeFile.WriteAllText(file, JsonSerializer.Serialize(o, new JsonSerializerOptions(Detect.Json) { WriteIndented = true }));

        static bool Same(string copy, string source)
        {
            var a = new FileInfo(copy); var b = new FileInfo(source);
            return a.Exists && a.Length == b.Length && a.LastWriteTimeUtc == b.LastWriteTimeUtc;
        }

        static string LinkPack(string pack, string outDir, Job J, bool resume, out bool copied)
        {
            copied = false;
            var name = Path.GetFileName(Path.GetFullPath(pack).TrimEnd('\\', '/'));
            var to = Path.Combine(outDir, name);
            if (J.Folders.Any(f => f.to.Equals(to, StringComparison.OrdinalIgnoreCase))) throw new Exception($"two packs are named {name}: rename one");
            foreach (var f in Packs.FilesOf(pack))
            {
                var t = Path.Combine(to, Path.GetRelativePath(pack, f));
                if (resume && Same(t, f)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(t));
                if (resume) SafeFile.Delete(t);
                if (!(J.C.Link && Link(t, f))) SafeFile.Copy(f, t);
                copied = true;
            }
            return to;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string newFile, string existingFile, IntPtr security);

        sealed record Wish(string Print, string Text, JsonObject Edits, PieceKey Source, ItemRef Item, string Problem);

        static IEnumerable<Wish> Wishes(Job J, JsonObject library)
        {
            foreach (var (print, node) in library)
            {
                var e = node.AsObject();
                var asked = new List<(string key, JsonObject edits)> { (e["key"]?.GetValue<string>(), e) };
                foreach (var (key, edits) in e["copies"]?.AsObject() ?? new JsonObject()) asked.Add((key, edits.AsObject()));
                var exact = asked.Select(a => PieceKey.TryParse(a.key, out var k) ? SourceAt(J, k, print) : null).ToList();
                for (int i = 0; i < asked.Count; i++)
                {
                    var (text, edits) = asked[i];
                    if (!PieceKey.TryParse(text, out var key)) { yield return new(print, text, edits, null, null, "not a piece key"); continue; }
                    var source = exact[i]; string problem = null;
                    if (source == null && !IsGame(J, key))
                    {
                        var left = SamePieces(J, key.Gender, print).Where(p => !exact.Contains(p)).ToList();
                        if (left.Count == 1 && exact.Count(x => x == null) == 1) source = left[0];
                        else problem = left.Count > 1 ? $"{left.Count} identical copies exist and none is at this key" : "the piece is not in the packs";
                    }
                    yield return new(print, text, edits, source == null ? null : PieceKey.Of(source), source == null ? null : Exported(J, PieceKey.Of(source)), problem);
                }
            }
        }

        static ItemRef SourceAt(Job J, PieceKey k, string print) =>
            J.Source[k.Gender].FirstOrDefault(i => i.Comp == k.Comp && i.Index == k.Index && i.Coll.Equals(k.Coll, StringComparison.OrdinalIgnoreCase)) is ItemRef i && Print(J, i) == print ? i
            : J.Trail.Combines && J.C.Sources == null && MovedTo(J, k) is PieceKey ? new ItemRef { Gender = k.Gender, Coll = k.Coll, Comp = k.Comp, Index = k.Index } : null;

        static Contents ContentsOf(Job J, ItemRef i) => J.Prints.TryGetValue(i, out var p) ? p : J.Prints[i] = Classify.ContentsOf(i);
        static string Print(Job J, ItemRef i) => ContentsOf(J, i).Print;
        static string[] FilesAt(Job J, PieceKey k) => J.Source[k.Gender].FirstOrDefault(i => i.Comp == k.Comp && i.Index == k.Index && i.Coll.Equals(k.Coll, StringComparison.OrdinalIgnoreCase)) is ItemRef i ? ContentsOf(J, i).Files : Array.Empty<string>();

        static IEnumerable<ItemRef> SamePieces(Job J, char gender, string print) => J.Source[gender].Where(i => Print(J, i) == print);

        static PieceKey MovedTo(Job J, PieceKey key) => J.Trail.Combined(key);

        static (PieceKey, JsonObject, ItemRef)? ForGear(Job J, PieceKey source)
        {
            var item = Exported(J, source);
            if (item == null) return null;
            return J.Edited.TryGetValue(source, out var e) ? (e.key, e.edits, item) : (PieceKey.Of(item), null, item);
        }

        static ItemRef Exported(Job J, PieceKey source)
        {
            var key = MovedTo(J, source) ?? source;
            return J.Pieces[key.Gender].FirstOrDefault(i => i.Comp == key.Comp && i.Index == key.Index && i.Coll.Equals(key.Coll, StringComparison.OrdinalIgnoreCase));
        }

        static void Edit(Job J, Wish w)
        {
            var (print, text, e, from, item, problem) = w;
            if (problem != null || !PieceKey.TryParse(text, out var key)) { J.Skips.Add(new(text, print, problem)); return; }
            bool Yes(string field) => e[field] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
            var data = new JsonObject();
            foreach (var f in DataFields)
                if (e[f] is JsonNode n && !(n is JsonValue v && ((v.TryGetValue<bool>(out var b) && !b) || (v.TryGetValue<string>(out var s) && s == "auto")))) data[f] = n.DeepClone();

            if (item == null)
            {
                if (!IsGame(J, key)) J.Skips.Add(new(text, print, "the piece is not in the exported packs"));
                else if (data.Count > 0) { AddData(J, key.ToString(), data); J.Changes.Add(new("data", key.ToString(), key.ToString(), print)); }
                return;
            }
            foreach (var field in KeyFields)
            {
                if (!PieceKey.TryParse(data[field] is JsonValue kv && kv.TryGetValue<string>(out var chosen) ? chosen : null, out var source)) continue;
                var now = MovedTo(J, source) ?? source;
                if (Exported(J, source) != null || IsGame(J, now)) data[field] = now.ToString();
                else { data.Remove(field); J.Skips.Add(new(text, print, $"the chosen {field} {source} is not in the exported packs")); }
            }
            var at = PieceKey.Of(item);
            J.Edited[from] = (at, e);
            if (Yes("removed"))
            {
                Empty(item); J.Removed.Add(Lower(from));
                data["removed"] = true; data["hidden"] = true;
                J.Changes.Add(new("removed", text, at.ToString(), print));
                AddData(J, at.ToString(), data);
                return;
            }
            if (Yes("repair"))
                try
                {
                    SafeFile.WriteAllBytes(item.Files[0], Rerig.File(item.Files[0], BodyOf(J, at.Gender)));
                    J.Changes.Add(new("repaired", text, at.ToString(), print));
                }
                catch (Exception ex) { J.Skips.Add(new(text, print, $"its movement could not be repaired ({ex.Message})")); }
            int? slot = e["slot"] is JsonValue sv && sv.TryGetValue<int>(out var n2) ? n2 : null;
            bool move = slot != null && !at.Prop && slot != (int)at.Slot, legs = Yes("addLegs");
            if (!at.Prop && (move || legs))
            {
                string comp = move ? PieceKey.PrefixOf(slot.ToString()) : at.Comp;
                if (comp == null) { J.Skips.Add(new(text, print, $"there is no slot {slot}")); return; }
                if (Append(J, item, Layout.MadeId(print, from, comp), FilesAt(J, from), comp, legs, out var newKey, out var gotLegs) is string reason) { J.Skips.Add(new(text, print, reason)); return; }
                J.Changes.Add(new(move ? "moved" : "legs", text, newKey.ToString(), print));
                if (move && gotLegs) J.Changes.Add(new("legs", text, newKey.ToString(), print));
                AddData(J, at.ToString(), new JsonObject { ["hidden"] = true });
                AddData(J, newKey.ToString(), data);
                J.Edited[from] = (newKey, e);
                return;
            }
            if (data.Count == 0) return;
            AddData(J, at.ToString(), data);
            J.Changes.Add(new(data.Count == 1 && data["hidden"] != null ? "hidden" : "data", text, at.ToString(), print));
        }

        static void AddData(Job J, string key, JsonObject data) { if (data.Count > 0) J.Data[key] = data; }

        static readonly System.Text.RegularExpressions.Regex MatchName = new(@"^match_([mf])\.json$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        static PieceKey Lower(PieceKey k) => k with { Coll = k.Coll.ToLowerInvariant() };

        static Func<PieceKey, PieceKey> Numbers(Job J)
        {
            var exported = J.Pieces.Values.SelectMany(l => l).Select(PieceKey.Of).GroupBy(Lower).ToDictionary(g => g.Key, g => g.First());
            var ours = J.Pieces.Values.Concat(J.Source.Values).SelectMany(l => l).Select(i => (i.Gender, i.Coll.ToLowerInvariant())).ToHashSet();
            var moved = J.Edited.GroupBy(e => Lower(e.Key)).ToDictionary(g => g.Key, g => g.First().Value.key);
            return source =>
            {
                var key = moved.GetValueOrDefault(Lower(source)) ?? J.Trail.End(source);
                if (key.Comp != source.Comp) return null;
                if (exported.TryGetValue(Lower(key), out var at)) return at;
                if (ours.Contains((key.Gender, key.Coll.ToLowerInvariant()))) return null;
                return key.Comp is "uppr" or "accs" || IsGame(J, key) ? key : null;
            };
        }

        static void WriteItems(Job J, Layout layout, string outDir)
        {
            var sourceOf = J.Source.Values.SelectMany(l => l).Select(PieceKey.Of).GroupBy(k => Lower(MovedTo(J, k) ?? k)).ToDictionary(g => g.Key, g => g.First());
            var empty = (layout?.Pieces.Values ?? Enumerable.Empty<Layout.Place>()).Where(p => p.Empty && p.Comp != null).Select(p => Lower(new PieceKey(p.G[0], p.Collection, p.Comp, p.Index))).ToHashSet();
            var gone = J.LeftKeys.Select(Lower).Concat(J.MadeFrom.Values.Select(i => Lower(PieceKey.Of(i))).Concat(J.MadeFrom.Keys.Select(Lower))).ToHashSet();
            IEnumerable<int> Colours(ItemRef i) => i.Colours.Select(c => c.letter[0] - 'a');
            ItemList.Piece Row(PieceKey key, ItemRef i, bool moved) => new(key, PieceKey.Of(i), sourceOf.GetValueOrDefault(Lower(PieceKey.Of(i))), Colours(i), moved);
            var pieces = J.Pieces.Values.SelectMany(l => l).Where(i => Lower(PieceKey.Of(i)) is var k && !gone.Contains(k) && !empty.Contains(k)).Select(i => Row(PieceKey.Of(i), i, false))
                .Concat(J.MadeFrom.Select(m => Row(m.Key, m.Value, true))).Concat(Aliases(J, layout, Row)).ToList();
            var hide = new HashSet<string>();
            foreach (var f in "mf".Select(g => Path.Combine(outDir, $"match_{g}.json")).Where(File.Exists))
            {
                var m = JsonNode.Parse(File.ReadAllText(f));
                foreach (var field in new[] { "hide", "waiting" })
                    foreach (var (part, list) in m[field]?.AsObject() ?? new())
                        foreach (var id in list.AsArray()) hide.Add($"{f[^6]}:{part}:{id}");
            }
            var ours = J.Pieces.Values.Concat(J.Source.Values).SelectMany(l => l).Select(i => (i.Gender, i.Coll.ToLowerInvariant())).ToHashSet();
            ItemList.Write(J.C.Pictures, pieces, k => IsGame(J, k) && !ours.Contains((k.Gender, k.Coll.ToLowerInvariant())), J.Data, k => hide.Contains($"{k.Gender}:{k.SlotText}:{ScriptFiles.Coll(k.Coll)}:{k.Index}"), outDir);
        }

        static void KeepLeftPlaces(Job J)
        {
            if (J.Locked == null) return;
            var used = J.Made.Select(m => J.Locked.FindMade(m.id, m.files)).Where(id => id != null).ToHashSet();
            foreach (var (id, p) in J.Locked.Pieces.Where(x => Layout.IsMade(x.Key) && !used.Contains(x.Key)).ToList())
            {
                if (Layout.KeyOfMade(id) is not { } key) continue;
                var mine = J.Source[key.Gender].Where(i => Print(J, i) == Layout.PrintOf(id) || (Lower(PieceKey.Of(i)) == Lower(key) && p.Shares(ContentsOf(J, i).Files))).ToList();
                var source = mine.FirstOrDefault(i => Lower(PieceKey.Of(i)) == Lower(key)) ?? mine.FirstOrDefault();
                if (source == null || J.Removed.Contains(Lower(PieceKey.Of(source))) || Exported(J, PieceKey.Of(source)) is not { } item) continue;
                string now = Layout.MadeId(Print(J, source), PieceKey.Of(source), p.Comp); var files = ContentsOf(J, source).Files;
                if (Reserved(J, now, files, key.Gender, p.Comp) == null) continue;
                if (Append(J, item, now, files, p.Comp, item.Comp == "lowr", out var at, out _) is string reason) { Console.WriteLine($"note: {p.Collection} {p.SlotText}:{p.Index} stays empty: {reason}"); continue; }
                J.Left.Add(now); J.LeftKeys.Add(at); J.MadeFrom.Remove(at);
                AddData(J, at.ToString(), new JsonObject { ["hidden"] = true });
            }
        }

        static IEnumerable<ItemList.Piece> Aliases(Job J, Layout layout, Func<PieceKey, ItemRef, bool, ItemList.Piece> row)
        {
            if (layout == null || J.Locked == null) yield break;
            PieceKey Key(Layout.Place p) => new(p.G[0], p.Collection, p.Comp, p.Index);
            var live = J.Locked.Pieces.Values.Where(p => p.Comp != null).Select(p => Lower(Key(p))).ToHashSet();
            var items = J.Pieces.Values.SelectMany(l => l).GroupBy(i => Lower(PieceKey.Of(i))).ToDictionary(g => g.Key, g => g.First());
            foreach (var made in layout.MadeByBase())
            {
                if (!layout.Pieces.TryGetValue(made.Key, out var own) || Layout.Active(own, made) is not { } active || !items.TryGetValue(Lower(Key(own)), out var item)) continue;
                foreach (var p in made.Prepend(own).Where(p => !p.Same(active) && live.Contains(Lower(Key(p)))))
                    yield return row(Key(p), item, p != own) with { AliasOf = Key(active) };
            }
        }

        static bool IsGame(Job J, PieceKey k) => !J.Collections.Any(c => c.Name.Equals(k.Coll, StringComparison.OrdinalIgnoreCase)) && (k.Coll == "base" || k.Coll.StartsWith("mp_") || k.Coll.StartsWith("male_") || k.Coll.StartsWith("female_"));

        static void Empty(ItemRef item)
        {
            string name = Path.GetFileNameWithoutExtension(item.Files[0]); name = name[(name.IndexOf('^') + 1)..];
            SafeFile.WriteAllBytes(item.Files[0], EmptyModel.Ydd(name));
            foreach (var f in item.Files.Skip(1)) SafeFile.WriteAllBytes(f, EmptyModel.Ytd());
        }

        static Layout WriteLayout(Job J, string outDir)
        {
            var layout = J.Now ?? new Layout();
            if (J.Now == null)
            {
                foreach (char g in "mf")
                    foreach (var i in J.Source[g])
                        if (Exported(J, PieceKey.Of(i)) is ItemRef at) layout.Add(Layout.Id(Print(J, i), PieceKey.Of(i)), PieceKey.Of(at), ResourceOf(J, PieceKey.Of(at)), ContentsOf(J, i).Files);
                layout.GameBuild = J.C.GameBuild; layout.Resources = J.Folders.Select(f => Path.GetFileName(f.to)).ToList();
            }
            foreach (var (id, p) in J.Locked?.Pieces.ToList() ?? new()) if (Layout.IsMade(id) && layout.Pieces.TryAdd(id, p)) p.Empty = true;
            foreach (var (id, at, files) in J.Made)
            {
                if (J.Locked?.FindMade(id, files) is string was && was != id) layout.Pieces.Remove(was);
                layout.Add(id, at, ResourceOf(J, at), files).Left = J.Left.Contains(id);
            }
            layout.ReadCollections(J.Folders.Select(f => f.to)); layout.Parts = Parcel.Parts(J.Folders.Select(f => f.to));
            layout.Fit ??= J.Locked?.Fit;
            foreach (var part in J.C.Layouts.Select(Layout.Load).Where(l => l?.Fit != null)) (layout.Fit ??= new()).Take(part.Fit);
            layout.Save(Path.Combine(outDir, "layout.json"));
            return layout;
        }

        static string ResourceOf(Job J, PieceKey at) => J.Collections.FirstOrDefault(c => c.Ped == Paths.Ped(at.Gender) && c.Name.Equals(at.Coll, StringComparison.OrdinalIgnoreCase))?.Resource;

        /// <summary>The place the last export gave this piece, also past the end of the collection (Append fills the gap).
        /// None when a piece of this run or the pack's own piece is there.</summary>
        static Target Reserved(Job J, string id, string[] files, char gender, string comp)
        {
            if (J.Locked?.FindMade(id, files) is not string was || J.Locked.Pieces[was] is not { } p || p.Comp != comp || p.G != gender.ToString()) return null;
            var c = J.Collections.FirstOrDefault(c => c.Ped == Paths.Ped(gender) && c.Name.Equals(p.Collection, StringComparison.OrdinalIgnoreCase));
            return c != null && p.Index < MaxPerSlot && !Held(J, new PieceKey(gender, c.Name, comp, p.Index)) ? new Target(c, p.Index) : null;
        }

        static bool Held(Job J, PieceKey at) => J.Made.Any(m => Lower(m.at) == Lower(at))
            || J.Pieces[at.Gender].FirstOrDefault(i => i.Comp == at.Comp && Lower(PieceKey.Of(i)) == Lower(at)) is { } piece && !IsEmpty(piece)
                && J.Source[at.Gender].Any(i => i.Comp == at.Comp && Lower(MovedTo(J, PieceKey.Of(i)) ?? PieceKey.Of(i)) == Lower(at));

        static bool IsEmpty(ItemRef i)
        {
            var (d, e) = i.Ydd();
            try { return MeshFacts.Of(d, e).Triangles < Detect.PlaceholderTriangles; } catch (Exception) { return false; }
        }

        /// <summary>The first number after every piece of the last collection that has the slot, and after every number the
        /// last export gave out there.</summary>
        static Target Free(Job J, char gender, string comp)
        {
            var mine = J.Collections.Where(c => c.Ped == Paths.Ped(gender)).ToList();
            int Next(Collection c) => Math.Max(c.Drawables.GetValueOrDefault(comp), J.Given.GetValueOrDefault((c.Key, comp)));
            int last = mine.FindLastIndex(c => Next(c) > 0);
            var c = mine.Skip(Math.Max(0, last)).FirstOrDefault(c => Next(c) < MaxPerSlot);
            return c == null ? null : new Target(c, Next(c));
        }

        static Dictionary<(string coll, string comp), int> GivenOut(Layout locked) =>
            locked?.Pieces.Values.Where(p => p.Comp != null).GroupBy(p => (Collection.KeyOf(Paths.Ped(p.G[0]), p.Collection), p.Comp)).ToDictionary(g => g.Key, g => g.Max(p => p.Index) + 1) ?? new();

        static string Append(Job J, ItemRef item, string madeId, string[] files, string comp, bool legs, out PieceKey newKey, out bool gotLegs)
        {
            newKey = null; gotLegs = false; bool withLegs = false;
            var target = Reserved(J, madeId, files, item.Gender, comp) ?? Free(J, item.Gender, comp);
            if (target == null) return $"no collection has room for another piece in slot {Array.IndexOf(Packs.CompPrefix, comp)}";
            if (comp == "lowr")
            {
                var (d, e) = item.Ydd();
                try { withLegs = legs || Detect.Legless(MeshFacts.Of(d, e)); } catch (Exception ex) { return $"the model cannot be read ({ex.Message})"; }
            }
            string stream = Path.GetDirectoryName(target.C.YmtPath), stem = Path.Combine(stream, $"{target.C.Full}^{comp}");
            bool fill = target.Index < target.C.Drawables.GetValueOrDefault(comp);
            if (fill) foreach (var f in J.Folders.SelectMany(p => Directory.EnumerateFiles(p.to, $"{target.C.Full}^{comp}_*{target.Index:000}_*", SearchOption.AllDirectories)).ToList()) File.Delete(f);
            char lod = withLegs ? 'u' : ModelLetter.Match(item.Files[0]) is { Success: true } m ? char.ToLowerInvariant(m.Groups[1].Value[0]) : 'u';
            string model = $"{stem}_{target.Index:000}_{lod}.ydd";
            var textures = item.Files.Skip(1).Select((f, i) => (from: f, race: withLegs ? "uni" : TextureRace.Match(f) is { Success: true } r ? r.Groups[2].Value.ToLowerInvariant() : "uni", letter: (char)('a' + i)))
                .Select(t => (t.from, t.race, to: $"{stem}_diff_{target.Index:000}_{t.letter}_{t.race}.ytd")).ToList();
            if (withLegs)
            {
                try
                {
                    var (ydd, ytd) = LegsOf(J, item.Gender);
                    LegMerge.Run(item.Files[0], ydd, ytd, model, textures.Select(t => (t.from, t.to)).ToList(), onlyBelowHem: true);
                }
                catch (Exception ex)
                {
                    foreach (var f in textures.Select(t => t.to).Append(model)) File.Delete(f);
                    if (fill) LockedCombine.EmptyFiles(stem, comp, target.Index);
                    return $"the legs could not be added ({ex.Message})";
                }
            }
            else
            {
                SafeFile.Copy(item.Files[0], model);
                foreach (var t in textures) SafeFile.Copy(t.from, t.to);
            }
            var piece = new YmtPiece(comp, lod, textures.Select(t => t.race).ToList());
            if (fill) { FillYmt(target.C, comp, target.Index, piece); J.Filled.Add((target.C.Key, comp, target.Index)); }
            else
            {
                for (int i = target.C.Drawables.GetValueOrDefault(comp); i < target.Index; i++) { AddToYmt(target.C, comp, LockedCombine.EmptyPiece(comp)); LockedCombine.EmptyFiles(stem, comp, i); }
                AddToYmt(target.C, comp, piece); target.C.Drawables[comp] = target.Index + 1;
            }
            J.Touched.Add(target.C); gotLegs = withLegs;
            newKey = new PieceKey(item.Gender, target.C.Name, comp, target.Index);
            J.Made.Add((madeId, newKey, files)); J.MadeFrom[newKey] = item;
            return null;
        }

        static (string ydd, string ytd) LegsOf(Job J, char gender)
        {
            if (J.C.Legs != null) return (J.C.Legs.Ydd, J.C.Legs.Ytd);
            var game = ProjectGame.Open(J.C.Gta, J.C.GameBuild, Array.Empty<string>(), ProjectGame.CacheOf(J.C.Out));
            string ped = Paths.Ped(gender), n = gender == 'm' ? "014" : "015";
            return (game.PathOf(ped, $"lowr_{n}_r.ydd") ?? throw new Exception("the game has no bare legs"), game.PathOf(ped, $"lowr_diff_{n}_a_whi.ytd") ?? throw new Exception("the game has no skin for the legs"));
        }

        static MeshBin BodyOf(Job J, char gender)
        {
            if (J.Bodies.TryGetValue(gender, out var b)) return b;
            if (J.C.Body != null) return J.Bodies[gender] = Rerig.Body(J.C.Body.ToArray());
            var game = ProjectGame.Open(J.C.Gta, J.C.GameBuild, Array.Empty<string>(), ProjectGame.CacheOf(J.C.Out));
            return J.Bodies[gender] = Rerig.Body(game.PathOf(Paths.Ped(gender), "uppr_015_r.ydd") ?? throw new Exception("the game has no bare body"), LegsOf(J, gender).ydd);
        }

        internal static void AddToYmt(Collection c, string comp, YmtPiece piece)
        {
            var root = c.Ymt.DocumentElement; int k = Array.IndexOf(Packs.CompPrefix, comp);
            var avail = root["availComp"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            var comps = root["aComponentData3"];
            XmlElement Make(string xml) { var d = new XmlDocument(); d.LoadXml(xml); return (XmlElement)c.Ymt.ImportNode(d.DocumentElement, true); }
            if (avail[k] == 255)
            {
                int at = avail.Take(k).Count(a => a != 255);
                var fresh = Make("<Item><numAvailTex value=\"0\" /><aDrawblData3 itemType=\"CPVDrawblData\" /></Item>");
                var items = comps.ChildNodes.OfType<XmlElement>().ToList();
                if (at < items.Count) comps.InsertBefore(fresh, items[at]); else comps.AppendChild(fresh);
                for (int i = 0; i < avail.Length; i++) if (avail[i] != 255 && avail[i] >= at) avail[i]++;
                avail[k] = at;
                root["availComp"].InnerText = string.Join(" ", avail);
            }
            var data = comps.ChildNodes.OfType<XmlElement>().ElementAt(avail[k]); var list = data["aDrawblData3"];
            int index = list.ChildNodes.OfType<XmlElement>().Count();
            list.AppendChild(Make(YmtAdd.Drawable(piece)));
            data["numAvailTex"].SetAttribute("value", (list.ChildNodes.OfType<XmlElement>().Sum(d => d["aTexData"].ChildNodes.OfType<XmlElement>().Count()) & 0xFF).ToString());
            var infos = root["compInfos"]; var info = Make(YmtAdd.CompInfo(k, index));
            var after = infos.ChildNodes.OfType<XmlElement>().LastOrDefault(x => int.Parse(x["pedXml_compIdx"].GetAttribute("value")) <= k);
            if (after != null) infos.InsertAfter(info, after); else infos.PrependChild(info);
        }

        static void FillYmt(Collection c, string comp, int index, YmtPiece piece)
        {
            var root = c.Ymt.DocumentElement; int k = Array.IndexOf(Packs.CompPrefix, comp);
            var data = Combine.Comp(c, k); var list = data["aDrawblData3"];
            var d = new XmlDocument(); d.LoadXml(YmtAdd.Drawable(piece));
            list.ReplaceChild(c.Ymt.ImportNode(d.DocumentElement, true), list.ChildNodes.OfType<XmlElement>().ElementAt(index));
            data["numAvailTex"].SetAttribute("value", (list.ChildNodes.OfType<XmlElement>().Sum(x => x["aTexData"].ChildNodes.OfType<XmlElement>().Count()) & 0xFF).ToString());
        }

        static void WriteYmt(Job J, Collection c)
        {
            var bytes = XmlMeta.GetData(c.Ymt, MetaFormat.RSC, "");
            var y = new YmtFile(); y.Load(bytes);
            var now = new XmlDocument(); now.LoadXml(MetaXml.GetXml(y, out _));
            var was = J.Before[c.Key].DocumentElement;
            for (int k = 0; k < 12; k++)
            {
                var old = Drawables(was, k); var cur = Drawables(now.DocumentElement, k);
                if (cur.Count < old.Count || Enumerable.Range(0, old.Count).Any(i => old[i] != cur[i] && !J.Filled.Contains((c.Key, Packs.CompPrefix[k], i)))) throw new Exception($"{c.Name}: existing pieces of slot {k} would change; nothing was written");
                if (cur.Count != c.Drawables.GetValueOrDefault(Packs.CompPrefix[k])) throw new Exception($"{c.Name}: slot {k} has {cur.Count} pieces, {c.Drawables.GetValueOrDefault(Packs.CompPrefix[k])} expected");
            }
            if (was["propInfo"]?.InnerXml != now.DocumentElement["propInfo"]?.InnerXml) throw new Exception($"{c.Name}: existing props would change; nothing was written");
            SafeFile.WriteAllBytes(c.YmtPath, bytes);
        }

        static List<string> Drawables(XmlElement root, int k)
        {
            var avail = root["availComp"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            return avail[k] == 255 ? new() : root["aComponentData3"].ChildNodes.OfType<XmlElement>().ElementAt(avail[k])["aDrawblData3"].ChildNodes.OfType<XmlElement>().Select(d => d.InnerXml).ToList();
        }
    }
}
