using System.Text.Json;
using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public static partial class Import
    {
        public sealed record Waiting(string Key, string Kind, string Into, string From, int Textures, List<ColourOf> Colours, int IntoTextures, List<ColourOf> IntoColours);
        public sealed record Merged(string Key, string OldFingerprint, string Fingerprint);

        sealed class Held { public Loose Piece; public string Kind, Into; public Loose IntoPiece; }
        sealed record More(PieceKey Key, List<Colour> Colours, string From);
        sealed record There(string Reason, PieceKey Key, HashSet<string> Colours);

        const string WaitingName = "waiting", WaitingFile = "waiting.json";

        static readonly Dictionary<string, string> hashes = new();
        static string Hash(string file) => hashes.TryGetValue(file, out var h) ? h : hashes[file] = Layout.Hash(file);

        static List<Waiting> ReadWaiting(string dir)
        {
            var file = string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, WaitingFile);
            return file != null && File.Exists(file) ? JsonSerializer.Deserialize<List<Waiting>>(File.ReadAllText(file), Views.Json) : new();
        }

        static List<ItemRef> Items(string dir) => Directory.Exists(dir) ? "mf".SelectMany(g => Pictures.FromFolders(new[] { dir }, g)).ToList() : new();

        static ItemRef Find(IEnumerable<ItemRef> items, string key) => items.FirstOrDefault(i => PieceKey.Of(i).ToString().Equals(key, StringComparison.OrdinalIgnoreCase));

        static List<Loose> Once(Config C, List<Loose> loose, List<Collection> whole, List<ItemRef> old, Dictionary<(string, string), string> from, List<Held> held, List<More> more)
        {
            var there = new Dictionary<(char, string), List<There>>();
            var sizes = loose.Select(l => new FileInfo(l.Model.Path).Length).ToHashSet();
            void Known(char g, string model, IEnumerable<string> textures, string reason, PieceKey key)
            {
                if (!File.Exists(model) || !sizes.Contains(new FileInfo(model).Length)) return;
                if (!there.TryGetValue((g, Hash(model)), out var list)) there[(g, Hash(model))] = list = new();
                list.Add(new There(reason, key, textures.Select(Hash).ToHashSet()));
            }
            foreach (var i in old.Where(i => i.Files.Count > 0)) Known(i.Gender, i.Files[0], i.Files.Skip(1), $"already added as {PieceKey.Of(i)}", PieceKey.Of(i));
            foreach (var c in whole)
            {
                var parts = c.Files.Select(f => (f, p: Read(Bare(f).Name))).ToList();
                foreach (var m in parts.Where(x => x.p.Model)) Known(c.Ped[3], m.f, parts.Where(x => !x.p.Model && x.p.Comp == m.p.Comp && x.p.Index == m.p.Index).Select(x => x.f), $"same model and colours as {from[(c.Ped, c.Name)]}", null);
            }

            var list = new List<Loose>();
            foreach (var group in loose.GroupBy(l => (l.Gender, l.Part.Comp, l.Part.Lod, Model: Hash(l.Model.Path))))
            {
                var known = there.GetValueOrDefault((group.Key.Gender, group.Key.Model)) ?? new();
                var mine = known.Where(k => k.Key == null).ToList(); var added = known.Where(k => k.Key != null && k.Key.Comp == group.Key.Comp).ToList();
                Loose piece = null; var colours = new HashSet<string>(); var seen = new List<(string From, HashSet<string> Colours)>();
                foreach (var l in group)
                {
                    var own = l.Colours.Select(c => Hash(c.File)).ToHashSet();
                    bool seenBefore = C.Unclear is "m" or "f" && !l.Answered;
                    if (mine.FirstOrDefault(k => own.IsSubsetOf(k.Colours)) is { } shipped) { Skip(l.Model.From, shipped.Reason); continue; }
                    var copy = seen.FirstOrDefault(x => own.IsSubsetOf(x.Colours)).From ?? (C.Variants != "separate" && own.IsSubsetOf(colours) ? seen[0].From : null);
                    if (copy != null) { Skip(l.Model.From, $"same model and colours as {copy}"); continue; }
                    seen.Add((l.Model.From, own));

                    var same = added.FirstOrDefault(k => C.Variants == "separate" && !seenBefore ? k.Colours.SetEquals(own) : own.IsSubsetOf(k.Colours));
                    string at = same?.Key.ToString(), reason = same?.Reason;
                    if (at == null && C.Known != null && C.Known.TryGetValue(Classify.Fingerprint(l.Colours.Select(c => c.File).Prepend(l.Model.Path), l.Gender), out at)) reason = $"same model and colours as {at}";
                    if (at != null)
                    {
                        if (seenBefore || C.Duplicates == "skip") { Skip(l.Model.From, reason); continue; }
                        foreach (var h in own) colours.Add(h);
                        if (C.Duplicates == "ask") held.Add(new Held { Piece = l, Kind = "same", Into = at });
                        else { changed.Add(new Changed(l.Model.From, $"the same as {at}: added again")); list.Add(l); }
                        continue;
                    }

                    var target = piece == null ? added.FirstOrDefault() : null;
                    if (piece == null && target == null)
                    {
                        foreach (var h in own) colours.Add(h);
                        list.Add(piece = new Loose { Model = l.Model, Part = l.Part, Gender = l.Gender, Colours = Letter(l.Colours.DistinctBy(c => Hash(c.File))) });
                        continue;
                    }
                    var have = target?.Colours ?? colours;
                    var fresh = l.Colours.Where(c => !have.Contains(Hash(c.File)) && !colours.Contains(Hash(c.File))).DistinctBy(c => Hash(c.File)).ToList();
                    string name = target?.Key.ToString() ?? piece.Model.From;
                    if (C.Variants == "ask") held.Add(new Held { Piece = l, Kind = "variant", Into = target?.Key.ToString(), IntoPiece = piece });
                    else if (C.Variants == "separate")
                    {
                        changed.Add(new Changed(l.Model.From, $"same model as {name}: kept as its own piece"));
                        list.Add(l);
                    }
                    else if (target != null)
                    {
                        more.Add(new More(target.Key, fresh, l.Model.From));
                    }
                    else if (piece.Colours.Count + fresh.Count <= MaxColours)
                    {
                        piece.Colours = Letter(piece.Colours.Concat(fresh));
                        Joined(l.Model.From, name, fresh.Count);
                    }
                    else
                    {
                        colours.Clear();
                        list.Add(piece = new Loose { Model = l.Model, Part = l.Part, Gender = l.Gender, Colours = Letter(fresh) });
                    }
                    foreach (var h in own) colours.Add(h);
                }
            }
            loosePieces.AddRange(list.Select(l => l.Model.From));
            return list;
        }

        static void Joined(string from, string into, int count) => changed.Add(new Changed(from, $"same model as {into}: its {count} colour{(count == 1 ? "" : "s")} went into that piece"));

        static XmlElement Textures(Collection c, PieceKey key) => key.Prop
            ? Combine.PropMeta(c).FirstOrDefault(m => m["anchorId"].GetAttribute("value") == key.SlotText[1..] && m["propId"].GetAttribute("value") == key.Index.ToString())?["texData"]
            : Combine.Comp(c, Array.IndexOf(Packs.CompPrefix, key.Comp))?["aDrawblData3"].ChildNodes.OfType<XmlElement>().ElementAtOrDefault(key.Index)?["aTexData"];

        static bool AddColours(List<PackResource> old, More m, string work)
        {
            var c = old.SelectMany(r => r.Collections).FirstOrDefault(x => x.Ped[3] == m.Key.Gender && x.Name.Equals(m.Key.Coll, StringComparison.OrdinalIgnoreCase));
            var list = c == null ? null : Textures(c, m.Key);
            int n = list?.ChildNodes.OfType<XmlElement>().Count() ?? 0;
            if (n == 0 || n + m.Colours.Count > MaxColours) return false;
            var last = list.ChildNodes.OfType<XmlElement>().Last(); var dir = NewFolder(work, "more");
            for (int i = 0; i < m.Colours.Count; i++)
            {
                var item = (XmlElement)last.CloneNode(true);
                item["texId"].SetAttribute("value", (m.Key.Prop ? n + i : YmtAdd.RaceId.GetValueOrDefault(m.Colours[i].Race ?? "uni")).ToString());
                list.AppendChild(item);
                var to = Path.Combine(dir, $"{c.Ped}{(m.Key.Prop ? "_p" : "")}_{c.Name}^{m.Key.Comp}_diff_{m.Key.Index:000}_{(char)('a' + n + i)}{(m.Key.Prop ? "" : "_" + m.Colours[i].Race)}.ytd");
                SafeFile.Copy(m.Colours[i].File, to);
                c.Files.Add(to);
            }
            if (m.Key.Prop)
            {
                var anchor = c.Ymt.DocumentElement["propInfo"]["aAnchors"].ChildNodes.OfType<XmlElement>().First(a => a["anchor"].InnerText.Trim() == Packs.AnchorOfProp[m.Key.Comp]);
                var counts = anchor["props"].InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                counts[m.Key.Index] = (n + m.Colours.Count).ToString();
                anchor["props"].InnerText = string.Join(" ", counts);
            }
            return true;
        }

        static void WriteWaiting(List<Held> held, Dictionary<Loose, string> keys, string into, string dir, string work)
        {
            var at = new Dictionary<(string ped, string coll, string comp, int index), Loose>();
            var res = LooseResource(held.Select(h => h.Piece).ToList(), Path.Combine(work, "held"), at);
            var temp = Path.Combine(work, "heldout");
            var place = Combine.Run(res, temp, new Combine.Options { OutName = WaitingName }, (_, _) => { });
            File.Delete(Path.Combine(temp, "combine_map.json"));
            Swap(temp, dir);
            var items = Items(dir); var now = Items(into); var rows = new List<Waiting>();
            foreach (var ((ped, coll, comp, index), l) in at)
            {
                var p = place[Collection.KeyOf(ped, coll)];
                var key = new PieceKey(ped[3], p.Name(comp), comp, index + p.Offset[comp]).ToString();
                var h = held.First(x => x.Piece == l); string target = h.Into ?? keys[h.IntoPiece];
                var it = Find(items, key); var to = Find(now, target);
                rows.Add(new Waiting(key, h.Kind, target, l.Model.From, it.Files.Count - 1, Classify.ColoursOf(it), to == null ? 0 : to.Files.Count - 1, to == null ? new() : Classify.ColoursOf(to)));
            }
            SafeFile.WriteAllText(Path.Combine(dir, WaitingFile), JsonSerializer.Serialize(rows.OrderBy(r => r.From, StringComparer.OrdinalIgnoreCase), new JsonSerializerOptions(Detect.Json) { WriteIndented = true }));
        }

        static (List<Loose>, List<More>) Answered(Config C, string into)
        {
            var loose = new List<Loose>(); var more = new List<More>(); var items = Items(C.Pending); var now = Items(into);
            foreach (var row in ReadWaiting(C.Pending))
            {
                string answer = C.Answers.GetValueOrDefault(row.Key) ?? "skip";
                var it = Find(items, row.Key);
                var name = Path.GetFileName(it.Files[0]); var part = Read(Bare(it.Files[0]).Name) ?? throw new Exception($"{name} is not a clothing model");
                var colours = Letter(it.Files.Skip(1).Select(f => new Colour(f, "", Read(Bare(f).Name).Race)));
                var piece = new Loose { Model = new Source(it.Files[0], row.From, C.Pending), Part = part, Gender = it.Gender, Colours = colours };
                if (answer == "skip") Skip(row.From, $"you chose to skip it: the same as {row.Into}");
                else if (answer == "merge" && Find(now, row.Into) is { } to)
                {
                    var have = to.Files.Skip(1).Select(Hash).ToHashSet();
                    models[row.From] = piece;
                    more.Add(new More(PieceKey.Of(to), colours.Where(c => !have.Contains(Hash(c.File))).ToList(), row.From));
                }
                else
                {
                    changed.Add(new Changed(row.From, answer == "add" ? $"the same as {row.Into}: added again" : $"same model as {row.Into}: kept as its own piece"));
                    loose.Add(piece);
                }
            }
            loosePieces.AddRange(loose.Select(l => l.Model.From));
            return (loose, more);
        }

        static List<Loose> AddMore(List<PackResource> old, List<More> more, Func<More, Loose> whole, string work, HashSet<string> merged)
        {
            var left = new List<Loose>();
            foreach (var m in more)
            {
                if (m.Colours.Count == 0) { Skip(m.From, $"already added as {m.Key}"); continue; }
                if (AddColours(old, m, work)) { Joined(m.From, m.Key.ToString(), m.Colours.Count); merged.Add(m.Key.ToString()); continue; }
                changed.Add(new Changed(m.From, $"same model as {m.Key}: no room for its colours there, so it is its own piece"));
                left.Add(whole(m));
            }
            return left;
        }
    }
}
