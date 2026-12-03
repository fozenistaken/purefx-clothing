using System.Text;
using System.Xml;

namespace ArmFit
{
    static class SafeFile
    {
        static int count;

        static void Replace(string path, Action<string> write)
        {
            string temp = $"{path}.{Environment.ProcessId}.{Interlocked.Increment(ref count)}.tmp";
            try { write(temp); File.Move(temp, path, true); }
            catch { File.Delete(temp); throw; }
        }

        public static void WriteAllBytes(string path, byte[] bytes) => Replace(path, t => File.WriteAllBytes(t, bytes));
        public static void WriteAllText(string path, string text) => Replace(path, t => File.WriteAllText(t, text));
        public static void WriteAllLines(string path, IEnumerable<string> lines) => Replace(path, t => File.WriteAllLines(t, lines));
        public static void AppendAllText(string path, string text) => WriteAllText(path, (File.Exists(path) ? File.ReadAllText(path) : "") + text);
        public static void Save(XmlDocument doc, string path) => Replace(path, doc.Save);

        public static void Copy(string from, string to, bool overwrite = false)
        {
            if (!overwrite && File.Exists(to)) throw new IOException($"{to} exists already");
            Replace(to, t => File.Copy(from, t));
        }
    }
}
