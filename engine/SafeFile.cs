using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32.SafeHandles;

namespace ArmFit
{
    static class SafeFile
    {
        static int count;

        static void Replace(string path, Action<string> write)
        {
            string temp = $"{path}.{Environment.ProcessId}.{Interlocked.Increment(ref count)}.tmp";
            try { write(temp); if (ReadOnly(path)) Delete(path); File.Move(temp, path, true); }
            catch { File.Delete(temp); throw; }
        }

        public static void WriteAllBytes(string path, byte[] bytes) => Replace(path, t => File.WriteAllBytes(t, bytes));
        public static void WriteAllText(string path, string text) => Replace(path, t => File.WriteAllText(t, text));
        public static void WriteAllLines(string path, IEnumerable<string> lines) => Replace(path, t => File.WriteAllLines(t, lines));
        public static void AppendAllText(string path, string text) => WriteAllText(path, (File.Exists(path) ? File.ReadAllText(path) : "") + text);
        public static void Save(XmlDocument doc, string path) => Replace(path, doc.Save);

        /// <summary>A copy of its own, never read-only.</summary>
        public static void Copy(string from, string to, bool overwrite = false)
        {
            if (!overwrite && File.Exists(to)) throw new IOException($"{to} exists already");
            Replace(to, t =>
            {
                File.Copy(from, t);
                if (ReadOnly(t)) File.SetAttributes(t, File.GetAttributes(t) & ~FileAttributes.ReadOnly);
            });
        }

        /// <summary>Deletes the half-written files of a run that was stopped.</summary>
        public static void DeleteLeftovers(string dir)
        {
            var own = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var f in Directory.EnumerateFiles(dir, "*.tmp", own).Where(f => Regex.IsMatch(f, @"\.\d+\.\d+\.tmp$")).ToList()) Delete(f);
        }

        public static bool ReadOnly(string path) => File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0;

        /// <summary>Deletes a file, read-only or not. The names of a hard-linked file share their attributes, so a read-only
        /// file is deleted as it is: the other name can be a pack's own file.</summary>
        public static void Delete(string path)
        {
            if (!OperatingSystem.IsWindows() || !ReadOnly(path)) { File.Delete(path); return; }
            if (WithoutHardLinks(path)) { File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly); File.Delete(path); return; }
            var full = Path.GetFullPath(path);
            using var file = CreateFile(full[1] == ':' ? @"\\?\" + full : full, DeleteAccess, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, OpenReparsePoint, IntPtr.Zero);
            uint how = DeleteName | IgnoreReadOnly;
            if (file.IsInvalid || !SetFileInformationByHandle(file, DispositionEx, ref how, sizeof(uint)))
                throw new IOException($"{path} is read-only and cannot be deleted: {new Win32Exception().Message}");
        }

        static bool WithoutHardLinks(string path) => Path.GetPathRoot(Path.GetFullPath(path)) is { Length: 3 } drive && new DriveInfo(drive).DriveFormat.Contains("FAT", StringComparison.OrdinalIgnoreCase);

        const uint DeleteAccess = 0x00010000, OpenReparsePoint = 0x00200000, DeleteName = 0x1, IgnoreReadOnly = 0x10;
        const int DispositionEx = 21;

        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref uint value, uint size);
    }
}
