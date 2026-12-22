using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public sealed class ProjectGame
    {
        readonly string gta, cache; readonly int build;
        readonly Dictionary<char, List<ItemRef>> packItems = new();
        readonly List<string> packs;
        GameFiles game;
        static readonly string Temp = $".{Environment.ProcessId}.tmp";

        ProjectGame(string gta, int build, IEnumerable<string> packs, string cache) { this.gta = gta; this.build = build; this.packs = packs.Where(Directory.Exists).ToList(); this.cache = cache; }

        public static ProjectGame Open(string gta, int build, IEnumerable<string> packs, string cacheDir) => new(gta, build, packs, Folder(cacheDir, gta, build));

        public static string Folder(string cacheDir, string gta, int build)
        {
            var exe = new[] { "GTA5.exe", "GTA5_Enhanced.exe" }.Select(f => new FileInfo(Path.Combine(gta ?? "", f))).FirstOrDefault(f => f.Exists);
            var id = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes($"{gta}|{exe?.Length}|{exe?.LastWriteTimeUtc.Ticks}"));
            return Path.Combine(cacheDir, $"game-{build}-{Convert.ToHexString(id)[..8].ToLowerInvariant()}");
        }

        public static string CacheOf(string insideOutput) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(insideOutput).TrimEnd('\\', '/')), "_cache");

        GameFiles Game
        {
            get
            {
                if (game != null) return game;
                if (string.IsNullOrEmpty(gta)) throw new Exception("the GTA V folder is not set");
                game = GameFiles.Open(gta);
                if (build > 0) game.SetBuild(build);
                return game;
            }
        }

        List<string> Names(string folder)
        {
            var list = Path.Combine(Archives.PathIn(cache, folder), "_files.txt");
            if (File.Exists(list)) return File.ReadAllLines(list).ToList();
            var names = Game.Files(folder).OrderBy(n => n, StringComparer.Ordinal).ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(list));
            SafeFile.WriteAllLines(list + Temp, names);
            File.Move(list + Temp, list, true);
            return names;
        }

        static (byte[] data, RpfFileEntry e) Cached(string path, Func<(byte[] data, RpfFileEntry e)> load)
        {
            if (!File.Exists(path))
            {
                var (d, e) = load();
                if (d == null) return (null, null);
                Extract.Write(path + Temp, d, e);
                File.Move(path + Temp, path, true);
            }
            return Studio.ReadResource(path);
        }

        public (byte[] data, RpfFileEntry e) Load(string folder, string file)
        {
            folder = folder.ToLowerInvariant(); file = file.ToLowerInvariant();
            return Names(folder).Contains(file) ? Cached(Archives.PathIn(cache, $"{folder}/{file}"), () => Game.Load(folder, file)) : (null, null);
        }

        public string PathOf(string folder, string file) => Load(folder, file).data == null ? null : Archives.PathIn(cache, $"{folder}/{file}".ToLowerInvariant());

        public Skel Skeleton(char g)
        {
            string yft = Paths.Ped(g) + ".yft";
            var (d, e) = Cached(Path.Combine(cache, yft), () => Game.FindByName(yft));
            return d == null ? throw new Exception($"{yft} not found in the game") : Skel.Load(d, e);
        }

        public YcdFile Clips(string dict)
        {
            string file = dict.ToLowerInvariant() + ".ycd";
            var (d, e) = Cached(Archives.PathIn(cache, $"anims/{file}"), () => Game.FindByName(file));
            if (d == null) return null;
            var y = new YcdFile(); y.Load(d, e);
            return y;
        }

        public ItemRef Find(PieceKey key)
        {
            if (!packItems.TryGetValue(key.Gender, out var items)) packItems[key.Gender] = items = Pictures.FromFolders(packs, key.Gender);
            var found = items.FirstOrDefault(i => Is(i, key));
            if (found != null || string.IsNullOrEmpty(gta)) return found;
            string folder = Pictures.FolderOf(key);
            return Pictures.InFolder(key.Gender, folder, key.Coll, Names(folder), Load).FirstOrDefault(i => Is(i, key));
        }

        static bool Is(ItemRef i, PieceKey k) => i.Comp == k.Comp && i.Index == k.Index && i.Coll.Equals(k.Coll, StringComparison.OrdinalIgnoreCase);
    }
}
