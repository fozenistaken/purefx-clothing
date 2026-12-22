using System.Text.RegularExpressions;
using System.Xml;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace ArmFit.Pipe
{
    public static class Archives
    {
        public const string Locked = "protected by a password: unpack it yourself and add the folder";
        const long KeepFree = 1L << 30;
        const int CheckEvery = 64 << 20;

        static readonly string[] Extensions = { ".zip", ".rar", ".7z", ".oiv" };
        static readonly Regex NextVolume = new(@"\.part0*([2-9]|[1-9]\d+)\.rar$|\.[rsz]\d{2}$", RegexOptions.IgnoreCase);
        static readonly Regex Numbered = new(@"\.(zip|7z|rar)\.\d{3}$", RegexOptions.IgnoreCase);
        static readonly Regex Device = new(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase);
        static readonly char[] Bad = Path.GetInvalidFileNameChars();

        public static bool Is(string file) => Extensions.Contains(Path.GetExtension(file).ToLowerInvariant());
        public static bool IsNextVolume(string file) => NextVolume.IsMatch(file);
        public static bool IsNumbered(string file) => Numbered.IsMatch(file);

        public static void Unpack(string file, string dir, Func<string, bool> want, Action<string, string> skip)
        {
            Directory.CreateDirectory(dir);
            int found = 0, locked = 0;
            try
            {
                using var archive = ArchiveFactory.OpenArchive(new FileInfo(file));
                var entries = archive.Entries.Where(e => !e.IsDirectory && !string.IsNullOrEmpty(e.Key)).ToList();
                foreach (var e in entries.Where(e => !want(e.Key))) skip(e.Key, "not a clothing file");
                var wanted = entries.Where(e => want(e.Key)).ToList();
                long needed = wanted.Sum(e => Math.Max(0, e.Size));
                if (needed > Free(dir) - KeepFree) { skip("", $"unpacking it needs {needed / 1073741824.0:F1} GB of free space"); return; }

                void Take(IEntry e, Func<Stream> open)
                {
                    if (e.IsEncrypted) { locked++; return; }
                    var to = PathIn(dir, e.Key);
                    if (File.Exists(to)) { skip(e.Key, "twice in the archive: the first one is used"); return; }
                    try { Directory.CreateDirectory(Path.GetDirectoryName(to)); using var from = open(); Copy(from, to); found++; }
                    catch { File.Delete(to); throw; }
                }

                if (archive.Type == ArchiveType.SevenZip || archive.IsSolid)
                {
                    using var reader = archive.ExtractAllEntries();
                    while (reader.MoveToNextEntry())
                        if (!reader.Entry.IsDirectory && !string.IsNullOrEmpty(reader.Entry.Key) && want(reader.Entry.Key)) Take(reader.Entry, reader.OpenEntryStream);
                }
                else foreach (var e in wanted) Take(e, e.OpenEntryStream);
                if (locked > 0) skip("", Locked);
            }
            catch (CryptographicException) { skip("", Locked); }
            catch (MultiVolumeExtractionException) { skip("", "part of a split archive is missing"); }
            catch (DiskFullException) { skip("", "unpacking it would fill the disk"); }
            catch (Exception) { skip("", locked > 0 ? Locked : found > 0 ? "part of the archive is damaged" : "the archive is damaged"); }
        }

        sealed class DiskFullException : Exception { }

        static long Free(string dir) => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace;

        static void Copy(Stream from, string to)
        {
            using var file = new FileStream(to, FileMode.CreateNew, FileAccess.Write);
            var buffer = new byte[1 << 20]; long sinceCheck = CheckEvery;
            for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;)
            {
                if ((sinceCheck += n) > CheckEvery) { if (Free(to) < KeepFree) throw new DiskFullException(); sinceCheck = 0; }
                file.Write(buffer, 0, n);
            }
        }

        /// <summary>Where an entry of an archive goes: always inside `dir`, whatever its name holds.</summary>
        internal static string PathIn(string dir, string name)
        {
            var parts = name.Split('/', '\\').Select(Clean).Where(p => p.Length > 0).ToArray();
            return Path.Combine(parts.Length == 0 ? new[] { dir, "_" } : parts.Prepend(dir).ToArray());
        }

        static string Clean(string part)
        {
            part = new string(part.Select(c => Bad.Contains(c) ? '_' : c).ToArray()).TrimEnd('.', ' ');
            return Device.IsMatch(part) ? "_" + part : part;
        }

        public static string OpenIv(string dir, string work)
        {
            var list = Path.Combine(dir, "assembly.xml");
            if (!File.Exists(list)) return dir;
            var placed = new List<(string file, string target)>();
            try
            {
                var doc = new XmlDocument { XmlResolver = null };
                using (var r = XmlReader.Create(list, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) doc.Load(r);
                foreach (XmlElement add in doc.SelectNodes("//content//add[@source]"))
                {
                    var file = PathIn(Path.Combine(dir, "content"), add.GetAttribute("source"));
                    if (!File.Exists(file)) continue;
                    var archives = add.SelectNodes("ancestor::archive/@path").Cast<XmlAttribute>().Select(a => a.Value.Trim());
                    placed.Add((file, string.Join('/', archives.Append(add.InnerText.Trim()))));
                }
            }
            catch (XmlException) { return dir; }
            if (placed.Count == 0) return dir;
            Directory.CreateDirectory(work);
            foreach (var (file, target) in placed)
            {
                var parts = target.Split('/', '\\');
                if (parts.Length > 1) parts[^1] = InPed(parts[^2], parts[^1]);
                var to = PathIn(work, string.Join('/', parts));
                if (File.Exists(to)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                SafeFile.Copy(file, to);
            }
            return work;
        }

        public static string InPed(string folder, string name) =>
            Regex.IsMatch(folder, "^mp_[mf]_freemode_01", RegexOptions.IgnoreCase) && !name.Contains('^') ? $"{folder}^{name}" : name;
    }
}
