using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ArmFit.Pipe
{
    public sealed class Journal
    {
        public sealed class Entry
        {
            public string Id { get; set; }
            public bool Changed { get; set; }
            public long[] N { get; set; } = Array.Empty<long>();
            public string[][] Flags { get; set; } = Array.Empty<string[]>();
            public string[] Text { get; set; } = Array.Empty<string>();
        }

        readonly string dir; readonly object gate = new();
        public bool Resumed { get; }

        /// <summary>The marks of an unfinished run of the same job, or a new journal. `work` is what a run leaves half done:
        /// it goes before a new journal claims it.</summary>
        public Journal(string folder, string key, string work = null)
        {
            dir = folder; var kf = Path.Combine(dir, "key.txt");
            Resumed = File.Exists(kf) && File.ReadAllText(kf) == key;
            if (Resumed)
            {
                foreach (var f in Directory.GetFiles(dir, "*.jsonl"))
                {
                    using var s = new FileStream(f, FileMode.Open, FileAccess.ReadWrite);
                    if (s.Length == 0) continue;
                    s.Seek(-1, SeekOrigin.End);
                    if (s.ReadByte() != '\n') { s.WriteByte((byte)'\n'); s.Flush(true); }
                }
                return;
            }
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            if (work != null) SafeFolder.Delete(work);
            Directory.CreateDirectory(dir); SafeFile.WriteAllText(kf, key);
        }

        public static Journal Open(string folder, string key, string work, string to)
        {
            var j = new Journal(folder, key, work);
            if (!j.Resumed || (j.Passed("swapped") ? Directory.Exists(to) : Directory.Exists(work))) return j;
            j.Close();
            return new Journal(folder, key, work);
        }

        public void Swap(string work, string to)
        {
            SafeFolder.Delete(to);
            Directory.Move(work, to);
            Pass("swapped");
        }

        public IEnumerable<Entry> Lines(string phase)
        {
            var f = Path.Combine(dir, phase + ".jsonl");
            if (!File.Exists(f)) yield break;
            foreach (var line in File.ReadLines(f))
            {
                Entry e = null;
                try { e = JsonSerializer.Deserialize<Entry>(line); } catch (JsonException) { }
                if (e?.Id != null) yield return e;
            }
        }

        public static string Key(string job, IEnumerable<string> inputs)
        {
            var sb = new StringBuilder(job).Append('\n').Append(typeof(Journal).Assembly.ManifestModule.ModuleVersionId).Append('\n');
            foreach (var p in inputs.Where(p => !string.IsNullOrEmpty(p)))
            {
                IEnumerable<string> files = Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase) : File.Exists(p) ? new[] { p } : Enumerable.Empty<string>();
                foreach (var f in files) { var i = new FileInfo(f); sb.Append(f).Append('|').Append(i.Length).Append('|').Append(i.LastWriteTimeUtc.Ticks).Append('\n'); }
            }
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        }

        public bool Passed(string phase) => File.Exists(Path.Combine(dir, phase + ".passed"));

        public void Pass(string phase) => SafeFile.WriteAllText(Path.Combine(dir, phase + ".passed"), "");

        public void Drop(params string[] phases)
        {
            foreach (var p in phases) { File.Delete(Path.Combine(dir, p + ".passed")); File.Delete(Path.Combine(dir, p + ".jsonl")); }
        }

        public Dictionary<string, Entry> Done(string phase)
        {
            var res = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in Lines(phase)) res[e.Id] = e;
            return res;
        }

        public void Record(string phase, Entry e)
        {
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(e) + "\n");
            lock (gate)
            {
                using var s = new FileStream(Path.Combine(dir, phase + ".jsonl"), FileMode.Append, FileAccess.Write);
                s.Write(bytes); s.Flush(true);
            }
        }

        public static void Durable(string file)
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.ReadWrite);
            s.Flush(true);
        }

        public void Close()
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
