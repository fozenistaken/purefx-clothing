using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>`problemzip <job.json>`: one zip with everything needed to fix a broken piece: its model and every colour
    /// texture (found the way the 3D view finds them), its pack's collection files, a short info file and the app's notes
    /// (Problems flags, log, versions, system check). Paths inside are relative to the pack; text is cleaned of drive
    /// paths, the Windows user name and e-mail addresses.</summary>
    public static class ProblemZip
    {
        static readonly string[] Races = { "uni", "whi", "bla", "chi", "lat", "ara", "kor", "pak", "ind" };
        // a drive or network (\\server\share) path, spaces included, up to a quote or the end of the line
        static readonly Regex DrivePath = new(@"(?:\b[A-Za-z]:|(?:\\){2,}[^\\/\s""']+)[\\/][^""'\r\n<>|*?]*"), Email = new(@"[\w.+-]+@[\w-]+\.[\w.-]+");

        public static int Run(string[] args)
        {
            if (args.Length < 2 || !File.Exists(args[1])) return Views.Missing("usage: problemzip <job.json>");
            var job = JsonNode.Parse(File.ReadAllText(args[1])).AsObject();
            string Text(string n) => job[n]?.GetValue<string>();
            if (!PieceKey.TryParse(Text("key"), out var key)) return Views.Missing($"not a piece key: {Text("key")}");
            var outFile = Path.GetFullPath(Text("out"));
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            var packs = (job["packs"]?.AsArray() ?? new JsonArray()).Select(x => Path.GetFullPath(x.GetValue<string>())).Where(Directory.Exists).ToList();
            var game = ProjectGame.Open(Text("gta"), job["gameBuild"]?.GetValue<int>() ?? 0, packs, ProjectGame.CacheOf(Path.GetDirectoryName(outFile)));
            var item = game.Find(key);
            if (item == null) return Views.Missing($"{key} is not in the packs or the game");

            var files = new List<(string name, byte[] bytes)>();
            string pack = item.Files.Count > 0 ? packs.FirstOrDefault(p => item.Files[0].StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) : null;
            string Inside(string f) => pack == null ? Path.GetFileName(f) : Path.GetRelativePath(pack, f).Replace('\\', '/');
            if (item.Files.Count > 0)
            {
                foreach (var f in item.Files.Where(File.Exists)) files.Add(("piece/" + Inside(f), File.ReadAllBytes(f)));
                string ped = Paths.Ped(key.Gender);
                foreach (var pattern in new[] { $"{ped}_{key.Coll}.ymt", $"{ped}_{key.Coll}.meta" })
                    foreach (var f in Directory.EnumerateFiles(pack ?? Path.GetDirectoryName(item.Files[0]), pattern, SearchOption.AllDirectories).Take(1))
                        files.Add(("pack/" + Inside(f), File.ReadAllBytes(f)));
            }
            else
            {
                var (d, e) = item.Ydd();
                if (d != null) files.Add(($"piece/{key.Comp}_{key.Index:000}.ydd", e is RpfResourceFileEntry re ? ResourceBuilder.AddResourceHeader(re, ResourceBuilder.Compress(d)) : d));
                var folder = Pictures.FolderOf(key);
                foreach (var (letter, _) in item.Colours)
                    foreach (var name in key.Prop ? new[] { $"{key.Comp}_diff_{key.Index:000}_{letter}.ytd" } : Races.Select(r => $"{key.Comp}_diff_{key.Index:000}_{letter}_{r}.ytd"))
                        if (game.PathOf(folder, name) is string p) { files.Add(("piece/" + name, File.ReadAllBytes(p))); break; }
            }
            if (!files.Any(f => f.name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))) return Views.Missing($"{key} has no model file");

            var info = new JsonObject
            {
                ["key"] = key.ToString(), ["gender"] = key.Gender.ToString(), ["slot"] = key.SlotText, ["number"] = key.Index, ["collection"] = key.Coll,
                ["from"] = item.Files.Count > 0 ? "pack" : "game", ["pack"] = pack == null ? null : Path.GetFileName(pack),
                ["files"] = new JsonArray(files.Select(f => (JsonNode)new JsonObject { ["name"] = f.name, ["bytes"] = f.bytes.Length }).ToArray()),
                ["engine"] = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(),
            };
            var texts = new List<(string name, string text)> { ("info.json", info.ToJsonString(new JsonSerializerOptions { WriteIndented = true })) };
            foreach (var (name, value) in job["texts"]?.AsObject() ?? new JsonObject())
                if (value != null && Path.GetFileName(name) == name) texts.Add((name, value is JsonValue v && v.TryGetValue<string>(out var s) ? s : value.ToJsonString(new JsonSerializerOptions { WriteIndented = true })));

            var temp = outFile + $".{Environment.ProcessId}.tmp";
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var (name, bytes) in files) { using var s = zip.CreateEntry(name, CompressionLevel.Optimal).Open(); s.Write(bytes); }
                foreach (var (name, text) in texts) { using var w = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open()); w.Write(Clean(text)); }
            }
            File.Move(temp, outFile, true);
            Console.WriteLine($"problem zip: {outFile}");
            Console.WriteLine($"size: {new FileInfo(outFile).Length}");
            Console.WriteLine("done");
            return 0;
        }

        /// <summary>Text with every drive path cut to its file name, and no Windows user name or e-mail address.</summary>
        public static string Clean(string text)
        {
            text = DrivePath.Replace(text, m => "<path>/" + m.Value.TrimEnd('\\', '/', ' ').Split('\\', '/').Last());
            text = Email.Replace(text, "<email>");
            var user = Environment.UserName;
            if (user.Length > 1) text = Regex.Replace(text, Regex.Escape(user), "<user>", RegexOptions.IgnoreCase);
            return text;
        }
    }
}
