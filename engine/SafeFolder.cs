namespace ArmFit
{
    /// <summary>Folder paths compared by where they really are, and output folders deleted without touching anything a
    /// link in them points to.</summary>
    static class SafeFolder
    {
        /// <summary>`other` is `folder` or lies in it. Both are full paths without a slash at the end.</summary>
        public static bool Inside(string folder, string other) =>
            other.Equals(folder, StringComparison.OrdinalIgnoreCase) || other.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        /// <summary>One folder is, holds or lies in the other, links followed.</summary>
        public static bool Overlap(string a, string b)
        {
            string x = Real(a), y = Real(b);
            return Inside(x, y) || Inside(y, x);
        }

        /// <summary>The full path with every junction and symbolic link in it resolved.</summary>
        public static string Real(string path)
        {
            var full = Path.GetFullPath(path); var at = Path.GetPathRoot(full);
            foreach (var part in full[at.Length..].Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries))
            {
                at = Path.Combine(at, part);
                if (Directory.Exists(at) && new DirectoryInfo(at).ResolveLinkTarget(true) is { } target) at = Real(target.FullName);
            }
            return at.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        /// <summary>Deletes a folder with everything in it, read-only files too. A link is removed, never what it points
        /// to.</summary>
        public static void Delete(string dir)
        {
            if (new DirectoryInfo(dir).LinkTarget != null) { Directory.Delete(dir); return; }
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir)) Delete(d);
            foreach (var f in Directory.GetFiles(dir)) SafeFile.Delete(f);
            Directory.Delete(dir);
        }

        /// <summary>Deletes the work folders `before`&lt;process id&gt;`after` in `dir` whose process is gone.</summary>
        public static void DeleteAbandoned(string dir, string before, string after = "")
        {
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir, $"{before}*{after}"))
            {
                if (!int.TryParse(Path.GetFileName(d)[before.Length..^after.Length], out int id)) continue;
                try { System.Diagnostics.Process.GetProcessById(id).Dispose(); }
                catch (ArgumentException) { Delete(d); }
            }
        }
    }
}
