using System.Text.RegularExpressions;

namespace ArmFit.Pipe
{
    /// <summary>
    /// Parcels a big clothing resource into parts a server starts in time: one very big resource can run past txAdmin's start
    /// limit, while several smaller resources start one after another. Part 1 keeps the resource's
    /// name and everything that is not a streamed model or texture (fxmanifest, shop metas, alternates, the collection
    /// .ymt files, scripts); the models and textures that do not fit go, in name order, to stream-only resources
    /// &lt;name&gt;_part2, &lt;name&gt;_part3, ... Streamed files are found by name from any started resource, so every item
    /// keeps its number. Ensure the parts in order, right after part 1.
    /// </summary>
    public static class Parcel
    {
        static readonly HashSet<string> Movable = new(StringComparer.OrdinalIgnoreCase) { ".ydd", ".ytd", ".yft", ".ydr" };

        public static long Size(string dir) => Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;

        /// <summary>How many parts a resource of `bytes` needs at `partBytes` each (1 = leave it whole).</summary>
        public static int PartsFor(long bytes, long partBytes) => partBytes <= 0 || bytes <= partBytes ? 1 : (int)Math.Ceiling(bytes / (double)partBytes);

        static readonly Regex Part = new(@"^(.+)_part(\d+)$", RegexOptions.IgnoreCase);

        /// <summary>A part's resource and number (`tops_part2` -> tops, 2); null for any other name.</summary>
        public static (string of, int number)? PartName(string name) => Part.Match(name) is { Success: true } m && int.TryParse(m.Groups[2].Value, out int n) ? (m.Groups[1].Value, n) : null;

        /// <summary>The part folders beside a resource folder.</summary>
        public static List<string> PartsOf(string dir)
        {
            var name = Path.GetFileName(dir); var parent = Path.GetDirectoryName(dir);
            return !Directory.Exists(parent) ? new() : Directory.GetDirectories(parent, name + "_part*").Where(d => PartName(Path.GetFileName(d)) is { } p && p.of.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        /// <summary>Removes a resource an earlier run made, with its parts.</summary>
        public static void Clear(string dir)
        {
            foreach (var d in PartsOf(dir).Append(dir)) SafeFolder.Delete(d);
        }

        public static void Join(string dir)
        {
            // parts from an earlier run go back into the resource first (their files are its files)
            foreach (var old in PartsOf(dir.TrimEnd('\\', '/')))
            {
                var os = Path.Combine(old, "stream");
                if (Directory.Exists(os))
                    foreach (var f in Directory.GetFiles(os, "*", SearchOption.AllDirectories))
                    {
                        var t = Path.Combine(dir, "stream", Path.GetRelativePath(os, f));
                        Directory.CreateDirectory(Path.GetDirectoryName(t));
                        File.Move(f, t, true);
                    }
                SafeFolder.Delete(old);
            }
        }

        /// <summary>Splits `dir` into parts of at most `partBytes` (as far as single files allow). Returns the resource folders
        /// in the order the server must start them: `dir` first, then its parts. Parts left from an earlier run are
        /// removed first.</summary>
        public static List<string> Split(string dir, long partBytes, Action<string, string> flag, IReadOnlyDictionary<string, List<string>> locked = null)
        {
            var name = Path.GetFileName(dir.TrimEnd('\\', '/')); var parent = Path.GetDirectoryName(dir.TrimEnd('\\', '/'));
            Join(dir);
            var made = new List<string> { dir };
            long total = Size(dir);
            if (partBytes <= 0 || (total <= partBytes && !(locked?.Keys.Any(k => k != "1") == true))) return made;
            var stream = Path.Combine(dir, "stream");
            if (!Directory.Exists(stream)) { flag(name, $"{total / 1073741824.0:F1} GB but no stream folder: left whole"); return made; }

            var all = Directory.GetFiles(stream, "*", SearchOption.AllDirectories);
            var move = all.Where(f => Movable.Contains(Path.GetExtension(f))).OrderBy(f => Path.GetRelativePath(stream, f), StringComparer.OrdinalIgnoreCase).ToList();
            long fixedBytes = total - move.Sum(f => new FileInfo(f).Length);
            // part 1 keeps what it must, plus models and textures up to the part size; then new parts, in name order
            var parts = new List<List<string>> { new() }; long run = fixedBytes;
            if (locked != null) parts = Kept(stream, move, fixedBytes, partBytes, locked);
            else foreach (var f in move)
            {
                long s = new FileInfo(f).Length;
                if (run + s > partBytes && (parts[^1].Count > 0 || parts.Count == 1)) { parts.Add(new()); run = 0; }
                parts[^1].Add(f); run += s;
            }
            if (parts[0].Count == 0 && fixedBytes > partBytes) flag(name, $"{fixedBytes / 1073741824.0:F1} GB of files that must stay in the first part (metas, .ymt, scripts): over the part size");
            for (int p = 1; p < parts.Count; p++)
            {
                if (parts[p].Count == 0) continue;
                var to = Path.Combine(parent, $"{name}_part{p + 1}");
                foreach (var f in parts[p])
                {
                    var t = Path.Combine(to, "stream", Path.GetRelativePath(stream, f));
                    Directory.CreateDirectory(Path.GetDirectoryName(t));
                    File.Move(f, t);
                }
                SafeFile.WriteAllText(Path.Combine(to, "fxmanifest.lua"),
                    "fx_version 'cerulean'\ngame 'gta5'\n\n" +
                    $"-- Part {p + 1} of {parts.Count} of {name} (PureFX): models and textures only, streamed by name.\n" +
                    $"-- Ensure {name} first, then {name}_part2 to {name}_part{parts.Count} in order.\n");
                made.Add(to);
            }
            var sizes = made.Select(d => $"{Path.GetFileName(d)} {Size(d) / 1073741824.0:F1} GB");
            Console.WriteLine($"parcel {name}: {total / 1073741824.0:F1} GB -> {string.Join(", ", sizes)}");
            flag(name, $"parcelled: {total / 1073741824.0:F1} GB in {made.Count} resources ({string.Join(", ", sizes)}); ensure them in this order");
            return made;
        }

        static List<List<string>> Kept(string stream, List<string> move, long fixedBytes, long partBytes, IReadOnlyDictionary<string, List<string>> locked)
        {
            var partOf = locked.SelectMany(p => p.Value.Select(f => (f, part: int.Parse(p.Key)))).GroupBy(x => x.f, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First().part, StringComparer.OrdinalIgnoreCase);
            var parts = Enumerable.Range(0, partOf.Values.DefaultIfEmpty(1).Max()).Select(_ => new List<string>()).ToList();
            var fresh = new List<string>();
            foreach (var f in move)
                if (partOf.TryGetValue(NameIn(stream, f), out var part)) parts[part - 1].Add(f); else fresh.Add(f);
            long run = parts[^1].Sum(f => new FileInfo(f).Length) + (parts.Count == 1 ? fixedBytes : 0);
            foreach (var f in fresh)
            {
                long s = new FileInfo(f).Length;
                if (run + s > partBytes && (parts[^1].Count > 0 || parts.Count == 1)) { parts.Add(new()); run = 0; }
                parts[^1].Add(f); run += s;
            }
            return parts;
        }

        static string NameIn(string stream, string file) => Path.GetRelativePath(stream, file).Replace('\\', '/');

        public static Dictionary<string, SortedDictionary<string, List<string>>> Parts(IEnumerable<string> folders)
        {
            var result = new Dictionary<string, SortedDictionary<string, List<string>>>();
            var all = folders.Select(f => f.TrimEnd('\\', '/')).ToList(); var names = all.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in all)
            {
                var name = Path.GetFileName(dir); string part = "1";
                if (PartName(name) is { } p && names.Contains(p.of)) { name = p.of; part = p.number.ToString(); }
                var stream = Path.Combine(dir, "stream");
                if (!Directory.Exists(stream)) continue;
                if (!result.TryGetValue(name, out var parts)) result[name] = parts = new();
                parts[part] = Directory.EnumerateFiles(stream, "*", SearchOption.AllDirectories).Where(f => Movable.Contains(Path.GetExtension(f))).Select(f => NameIn(stream, f)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            }
            return result;
        }

        /// <summary>`parcel &lt;resources.txt&gt; &lt;partGB&gt;`: parcels every resource the list names and rewrites the list in
        /// start order.</summary>
        public static int Run(string[] args)
        {
            var listFile = args[1]; double gb = double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
            var flags = new List<Dictionary<string, string>>();
            var outList = new List<string>();
            // one spelling per folder (lists mix / and \): part entries of an earlier run are then recognised as parts
            var list = File.ReadAllLines(listFile).Select(x => x.Trim().TrimEnd('\\', '/')).Where(x => x.Length > 0).Select(x => Path.GetFullPath(x).TrimEnd('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            // parts listed by an earlier run belong to their resource (Split takes them back)
            bool IsPart(string d) => PartName(d) is { } p && list.Contains(p.of, StringComparer.OrdinalIgnoreCase);
            foreach (var d in list.Where(d => !IsPart(d) && Directory.Exists(d)))
                outList.AddRange(Split(d, (long)(gb * 1073741824), (k, r) => flags.Add(new() { ["key"] = k, ["reason"] = r })));
            SafeFile.WriteAllLines(listFile, outList);
            foreach (var f in flags) Console.WriteLine($"flag {f["key"]}: {f["reason"]}");
            Console.WriteLine($"parcel: {outList.Count} resources, start order in {listFile}");
            return 0;
        }
    }
}
