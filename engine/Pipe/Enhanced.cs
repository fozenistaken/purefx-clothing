using System.Text.Json;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>`gen9 &lt;job.json&gt;`: a copy of a finished server folder for GTA V Enhanced (never tested in game). In each
    /// resource the models and textures of `stream` are converted to the Enhanced format into `stream_enhanced`, the rest
    /// of `stream` moves there unchanged, and every other file is copied byte for byte. A file that would break the game
    /// is left out and listed in enhanced_report.json.</summary>
    public static class Enhanced
    {
        public sealed class Config
        {
            public string From { get; set; }
            public string Out { get; set; }
            public double Load { get; set; } = 0.7;
        }

        const string Report = "enhanced_report.json", Stream = "stream", StreamEnhanced = "stream_enhanced";
        const int MaxParts = 127;
        const long Reserve = 1L << 30;
        static readonly Dictionary<string, (int legacy, int enhanced)> Versions = new(StringComparer.OrdinalIgnoreCase)
        {
            [".ydd"] = (165, 159), [".ydr"] = (165, 159), [".ytd"] = (13, 5), [".yft"] = (162, 171), [".ypt"] = (68, 71),
        };

        sealed class Problem(string reason) : Exception(reason);
        record Note(string file, string reason);
        record Fixed(string file, string done);

        public static int Run(string[] args)
        {
            if (args.Length < 2 || !File.Exists(args[1])) return Views.Missing("usage: gen9 <job.json>");
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (string.IsNullOrEmpty(C.From) || !Directory.Exists(C.From)) return Views.Missing($"not found: {C.From}");
            if (string.IsNullOrEmpty(C.Out)) return Views.Missing("no out folder");
            string from = Path.GetFullPath(C.From).TrimEnd('\\', '/'), outDir = Path.GetFullPath(C.Out).TrimEnd('\\', '/');
            if (Inside(from, outDir) || Inside(outDir, from)) return Views.Missing("the Enhanced folder must be outside the server folder");
            if (Directory.Exists(outDir) && !File.Exists(Path.Combine(outDir, Report)) && Directory.EnumerateFileSystemEntries(outDir).Any())
                return Views.Missing($"{outDir} holds other files: pick an empty folder");
            long need = Parcel.Size(from) + Reserve, free = new DriveInfo(Path.GetPathRoot(outDir)).AvailableFreeSpace;
            if (need > free) return Views.Missing($"not enough space: {need / 1073741824.0:F1} GB are needed on {Path.GetPathRoot(outDir)}, {free / 1073741824.0:F1} GB are free");
            Throttle.Set(C.Load);

            var temp = $"{outDir}.{Environment.ProcessId}.tmp";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            var problems = new List<Note>(); var notes = new List<Note>(); var fixes = new List<Fixed>();
            int converted = 0, copied = 0, done = 0, shown = -1;
            var jobs = Plan(from, notes);
            void Step()
            {
                int p = (int)(100L * Interlocked.Increment(ref done) / Math.Max(1, jobs.Count));
                lock (jobs) if (p > shown) { shown = p; Console.WriteLine($"progress: enhanced {p}%"); }
            }
            bool was = RpfManager.IsGen9;
            try
            {
                RpfManager.IsGen9 = true;
                GameFileCache.EnsureShadersGen9ConversionData();
                Nd.ParallelFor(jobs.Count, i =>
                {
                    var (source, target, convert) = jobs[i];
                    string name = Rel(from, source), to = Path.Combine(temp, target);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    try
                    {
                        if (!convert) { SafeFile.Copy(source, to); Interlocked.Increment(ref copied); }
                        else
                        {
                            var (bytes, made, fix) = Convert(source);
                            SafeFile.WriteAllBytes(to, bytes);
                            if (made) Interlocked.Increment(ref converted); else Interlocked.Increment(ref copied);
                            lock (fixes) fixes.AddRange(fix.Select(f => new Fixed(name, f)));
                            if (Rsc.Memory(bytes) > 16L << 20) lock (notes) notes.Add(new Note(name, $"takes {Rsc.Memory(bytes) / 1048576.0:F1} MiB of memory: over 16 MiB, players may freeze while it loads"));
                        }
                    }
                    catch (Exception e)
                    {
                        File.Delete(to);
                        lock (problems) problems.Add(new Note(name, e is Problem ? e.Message : $"could not be converted ({e.Message}): left out"));
                    }
                    Step();
                });
            }
            finally { RpfManager.IsGen9 = was; }
            if (jobs.Count == 0) Console.WriteLine("progress: enhanced 100%");

            var report = new
            {
                converted, copied, ymt = Directory.EnumerateFiles(temp, "*.ymt", SearchOption.AllDirectories).Count(), problems = problems.OrderBy(p => p.file, StringComparer.Ordinal).ToList(),
                @fixed = fixes.OrderBy(f => f.file, StringComparer.Ordinal).ThenBy(f => f.done, StringComparer.Ordinal).ToList(),
                notes = notes.OrderBy(n => n.file, StringComparer.Ordinal).ToList(),
            };
            SafeFile.WriteAllText(Path.Combine(temp, Report), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.Move(temp, outDir);
            Console.WriteLine($"enhanced: {converted} files converted, {copied} copied, {problems.Count} left out, {fixes.Count} fixed: {outDir}");
            return 0;
        }

        static bool Inside(string folder, string other) => other.Equals(folder, StringComparison.OrdinalIgnoreCase) || other.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        static string Rel(string from, string file) => Path.GetRelativePath(from, file).Replace('\\', '/');

        /// <summary>Every file of the server folder: where it goes and whether it is converted. A resource that has both
        /// folders gets its stream_enhanced made again from stream (its old one may hold other names or numbers).</summary>
        static List<(string source, string target, bool convert)> Plan(string from, List<Note> notes)
        {
            var jobs = new List<(string, string, bool)>(); var stale = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var parts = Path.GetRelativePath(from, f).Split(Path.DirectorySeparatorChar);
                int at = Array.FindIndex(parts, p => p.Equals(Stream, StringComparison.OrdinalIgnoreCase) || p.Equals(StreamEnhanced, StringComparison.OrdinalIgnoreCase));
                if (at < 0 || at == parts.Length - 1) { jobs.Add((f, Path.Combine(parts), false)); continue; }
                var resource = Path.Combine(parts[..at]);
                if (parts[at].Equals(StreamEnhanced, StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(from, resource, Stream)))
                {
                    if (stale.Add(resource)) notes.Add(new Note(resource.Replace('\\', '/'), "its stream_enhanced folder is made again from stream"));
                    continue;
                }
                parts[at] = StreamEnhanced;
                jobs.Add((f, Path.Combine(parts), Versions.ContainsKey(Path.GetExtension(f))));
            }
            return jobs;
        }

        /// <summary>One model or texture file in the Enhanced format; `made` is false when it was Enhanced already.</summary>
        static (byte[] bytes, bool made, List<string> fixes) Convert(string file)
        {
            var raw = File.ReadAllBytes(file); var ext = Path.GetExtension(file).ToLowerInvariant(); var fixes = new List<string>();
            if (raw.Length >= 4 && BitConverter.ToUInt32(raw, 0) == 0x50415846) throw new Problem("locked by FiveM escrow: it cannot be converted; its creator's Enhanced version is on the Cfx Portal");
            if (!Rsc.IsRsc7(raw)) throw new Problem("not a GTA resource file (broken): left out");
            var (legacy, enhanced) = Versions[ext]; int v = Rsc.Version(raw);
            if (v == enhanced) return (raw, false, fixes);
            if (v != legacy) throw new Problem($"unknown file version {v}: left out");
            using var room = ext == ".ytd" ? MemoryGate.Texture(file) : MemoryGate.Model(file);
            switch (ext)
            {
                case ".ydd":
                {
                    var y = new YddFile(); y.Load(raw);
                    var drawables = y.Drawables ?? Array.Empty<Drawable>();
                    foreach (var d in drawables) Check(d, fixes);
                    var shape = Shape(drawables);
                    var bytes = y.Save();
                    var back = new YddFile(); back.Load(bytes);
                    Same(shape, Shape(back.Drawables ?? Array.Empty<Drawable>()));
                    return (bytes, true, fixes);
                }
                case ".ydr":
                {
                    var y = new YdrFile(); y.Load(raw);
                    Check(y.Drawable, fixes);
                    var shape = Shape(new[] { y.Drawable });
                    var bytes = y.Save();
                    var back = new YdrFile(); back.Load(bytes);
                    Same(shape, Shape(new[] { back.Drawable }));
                    return (bytes, true, fixes);
                }
                case ".ytd":
                {
                    var y = new YtdFile(); y.Load(raw);
                    var textures = y.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
                    foreach (var t in textures) RenderTarget(t, fixes);
                    var shape = Shape(textures);
                    var bytes = y.Save();
                    var back = new YtdFile(); back.Load(bytes);
                    Same(shape, Shape(back.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()));
                    return (bytes, true, fixes);
                }
                default:
                    return (CodeWalker.Core.Utils.Gen9Converter.TryConvert(raw, ext) ?? throw new Problem("could not be converted: left out"), true, fixes);
            }
        }

        static void Check(DrawableBase d, List<string> fixes)
        {
            if (d == null) return;
            foreach (var s in d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>())
                if (!GameFileCache.ShadersGen9ConversionData.ContainsKey(s.Name))
                    throw new Problem($"shader {s.Name} has no Enhanced version in CodeWalker's list: the converted model would lose its settings, so it is left out");
            foreach (var m in d.AllModels ?? Array.Empty<DrawableModel>())
                if ((m?.Geometries?.Length ?? 0) > MaxParts)
                    throw new Problem($"a model with {m.Geometries.Length} parts (more than {MaxParts}): GTA V Enhanced crashes on it, so it is left out (split the model)");
            foreach (var t in d.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()) RenderTarget(t, fixes);
        }

        /// <summary>GTA V Enhanced crashes on a script_rt_ texture that is not plain RGBA8 without mipmaps (Sollumz docs,
        /// seen on vehicles): such a texture is made plain RGBA8 at its full size.</summary>
        static void RenderTarget(Texture t, List<string> fixes)
        {
            if (!(t?.Name ?? "").StartsWith("script_rt_", StringComparison.OrdinalIgnoreCase)) return;
            if (t.Format == TextureFormat.D3DFMT_A8R8G8B8 && t.Levels == 1) return;
            var px = Fixes.Pixels(t);
            t.Format = TextureFormat.D3DFMT_A8R8G8B8; t.Levels = 1; t.Stride = (ushort)(t.Width * 4); t.Data.FullData = px;
            fixes.Add($"texture {t.Name}: made RGBA8 without mipmaps, which GTA V Enhanced needs for script_rt_ textures");
        }

        static string Shape(IEnumerable<DrawableBase> drawables) => string.Join(";", drawables.Select(d => d == null ? "-" : string.Join(",",
            (d.AllModels ?? Array.Empty<DrawableModel>()).Select(m => string.Join("+", (m?.Geometries ?? Array.Empty<DrawableGeometry>()).Select(g => $"{g?.VertexData?.VertexCount ?? 0}/{g?.IndexBuffer?.IndicesCount ?? 0}"))))
            + "|" + Shape(d.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>())));

        static string Shape(IEnumerable<Texture> textures) => string.Join(",", textures.Select(t => $"{t?.Name}:{t?.Width}x{t?.Height}x{t?.Levels}"));

        static void Same(string before, string after)
        {
            if (before != after) throw new Problem("the converted file does not read back the same (parts, vertices or textures differ): left out");
        }
    }
}
