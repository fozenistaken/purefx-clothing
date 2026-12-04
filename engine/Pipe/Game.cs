using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>Read-only access to the freemode ped files inside the user's GTA V install (base game, updates and DLC
    /// packs), picking the copy the game itself loads: a later DLC in dlclist.xml beats an earlier one, update patches beat
    /// the pack they patch, and a "mods" folder is never used. Nothing is ever written to the game folder.</summary>
    public sealed class GameFiles
    {
        RpfManager rpf;
        readonly List<string> dlcList = new();
        /// <summary>"folder/file" (lower case, folder = ped folder such as mp_m_freemode_01_male_heist) -> best entry.</summary>
        readonly Dictionary<string, (double prio, RpfFileEntry e)> best = new();
        public readonly List<string> Errors = new();
        /// <summary>DLC packs in the game's load order (dlclist.xml).</summary>
        public IReadOnlyList<string> DlcList => dlcList;
        /// <summary>Ped folder -> the DLC pack that brings it ("base" for the base game).</summary>
        readonly Dictionary<string, string> folderPack = new();
        public string PackOf(string folder) => folderPack.GetValueOrDefault(folder.ToLowerInvariant(), "base");
        /// <summary>Every copy of every file: priority, path, size, entry and the DLC pack it comes from.</summary>
        public readonly Dictionary<string, List<(double prio, string path, long size, RpfFileEntry e, string pack)>> Copies = new();

        /// <summary>The game as a FiveM server on this game build sees it (sv_enforceGameBuild): files from DLC packs of
        /// later builds are left out, and where a later pack replaced a file, the older copy is used again.
        /// Returns the build whose content is used.</summary>
        public (int build, string name) SetBuild(int build)
        {
            var allowed = GameBuilds.Packs(dlcList, build, PackOrder);
            best.Clear();
            foreach (var (key, cl) in Copies)
                foreach (var c in cl)
                    if ((allowed == null || allowed(c.pack)) && (!best.TryGetValue(key, out var b) || c.prio > b.prio)) best[key] = (c.prio, c.e);
            return GameBuilds.Resolve(build);
        }

        /// <summary>DLC pack of a path inside the game folder: dlcpacks\X\... and update patches dlc_patch\X\... belong
        /// to X; everything else is the base game.</summary>
        static string PackOfPath(string path)
        {
            var m = Regex.Match(path.ToLowerInvariant(), @"(?:dlcpacks|dlc_patch)\\([^\\]+)\\");
            return m.Success ? m.Groups[1].Value : "base";
        }

        GameFiles(RpfManager r) { rpf = r; }

        public static GameFiles Open(string gtaFolder)
        {
            gtaFolder = gtaFolder.TrimEnd('\\', '/');
            if (!File.Exists(Path.Combine(gtaFolder, "GTA5.exe")) && !File.Exists(Path.Combine(gtaFolder, "GTA5_Enhanced.exe")))
                throw new Exception($"no GTA V install in {gtaFolder} (GTA5.exe not found)");
            GTA5Keys.LoadFromPath(gtaFolder, false, null);
            var r = new RpfManager();
            var g = new GameFiles(r);
            r.Init(gtaFolder, false, _ => { }, e => { lock (g.Errors) g.Errors.Add(e); }, false, false);
            g.LoadDlcList(); g.LoadPackOrders();
            foreach (var f in r.AllRpfs)
            {
                if (f.AllEntries == null) continue;
                foreach (var e in f.AllEntries)
                {
                    if (e is not RpfFileEntry fe || fe.Parent == null) continue;
                    string folder = fe.Parent.Name.ToLowerInvariant();
                    if (!folder.StartsWith("mp_m_freemode_01") && !folder.StartsWith("mp_f_freemode_01")) continue;
                    var prio = g.PriorityOf(fe.Path);
                    if (prio < 0) continue;
                    string key = folder + "/" + fe.Name.ToLowerInvariant();
                    if (!g.Copies.TryGetValue(key, out var cl)) g.Copies[key] = cl = new();
                    cl.Add((prio, fe.Path, fe.FileSize, fe, PackOfPath(fe.Path)));
                    if (!g.best.TryGetValue(key, out var b) || prio > b.prio) g.best[key] = (prio, fe);
                }
            }
            // a folder belongs to the earliest pack that has files in it (later packs only patch it); the game's own
            // freemode folders are the base game whatever patches them
            foreach (var (key, cl) in g.Copies)
            {
                string folder = key[..key.IndexOf('/')];
                if (folder == "mp_m_freemode_01" || folder == "mp_f_freemode_01" || folder == "mp_m_freemode_01_p" || folder == "mp_f_freemode_01_p") continue;
                foreach (var c in cl)
                {
                    if (c.pack == "base") continue;
                    // patch packs (patchdayNng, mppatchesng) only replace files of earlier content; prefer a content pack
                    bool patch = IsPatch(c.pack), curPatch = g.folderPack.TryGetValue(folder, out var cp) && IsPatch(cp);
                    if (cp != null && patch && !curPatch) continue;
                    if (cp != null && !patch && curPatch) { g.folderPack[folder] = c.pack; continue; }
                    int i = g.dlcList.IndexOf(c.pack);
                    if (!g.folderPack.TryGetValue(folder, out var cur)) { g.folderPack[folder] = c.pack; continue; }
                    int j = g.dlcList.IndexOf(cur);
                    if (i >= 0 && (j < 0 || i < j)) g.folderPack[folder] = c.pack;
                }
            }
            return g;
        }

        public void KeepOnlyClothing()
        {
            rpf = null;
            var seen = new HashSet<RpfFile>();
            foreach (var c in Copies.Values.SelectMany(l => l))
                for (var f = c.e.File; f != null && seen.Add(f); f = f.Parent) { f.AllEntries = null; f.Root = null; f.Children = null; }
        }

        /// <summary>File names in one ped folder (e.g. "mp_m_freemode_01" for the base game).</summary>
        public IEnumerable<string> Files(string folder)
        {
            string f = folder.ToLowerInvariant() + "/";
            return best.Keys.Where(k => k.StartsWith(f, StringComparison.Ordinal)).Select(k => k[f.Length..]);
        }

        /// <summary>Any file of the game by its name (outside the clothing folders too, e.g. the ped skeleton .yft): the
        /// copy the game loads (highest priority).</summary>
        public (byte[] data, RpfFileEntry entry) FindByName(string name)
        {
            RpfFileEntry bestE = null; double bestP = double.MinValue;
            foreach (var f in rpf.AllRpfs)
            {
                if (f.AllEntries == null) continue;
                foreach (var e in f.AllEntries)
                    if (e is RpfFileEntry fe && fe.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    {
                        var p = PriorityOf(fe.Path); if (p < 0) continue;
                        if (p > bestP) { bestP = p; bestE = fe; }
                    }
            }
            return bestE == null ? (null, null) : (bestE.File.ExtractFile(bestE), bestE);
        }

        /// <summary>Every file the game can load (mods folder left out), with its load priority and DLC pack.</summary>
        public IEnumerable<(RpfFileEntry e, double prio, string pack)> AllFiles()
        {
            foreach (var f in rpf.AllRpfs)
            {
                if (f.AllEntries == null) continue;
                foreach (var e in f.AllEntries)
                    if (e is RpfFileEntry fe && PriorityOf(fe.Path) is var p && p >= 0) yield return (fe, p, PackOfPath(fe.Path));
            }
        }

        public System.Xml.XmlDocument Xml(RpfFileEntry e) => rpf.GetFileXml(e.Path);

        public IEnumerable<string> Folders() => best.Keys.Select(k => k[..k.IndexOf('/')]).Distinct();

        public bool Has(string folder, string file) => best.ContainsKey(folder.ToLowerInvariant() + "/" + file.ToLowerInvariant());

        /// <summary>Uncompressed resource data and its entry, ready for YddFile / YtdFile.Load.</summary>
        public (byte[] data, RpfFileEntry entry) Load(string folder, string file)
        {
            if (!best.TryGetValue(folder.ToLowerInvariant() + "/" + file.ToLowerInvariant(), out var b)) return (null, null);
            return (b.e.File.ExtractFile(b.e), b.e);
        }

        /// <summary>DLC pack -> its "order" in setup2.xml: the game mounts packs (and registers their clothing collections)
        /// in this order, not in dlclist order.</summary>
        public readonly Dictionary<string, int> PackOrder = new();

        public static bool IsPatch(string pack) => pack.StartsWith("patch") || pack == "mppatchesng" || pack.EndsWith("_g9ec") || pack == "mpg9ec";

        void LoadPackOrders()
        {
            foreach (var f in rpf.AllRpfs)
            {
                if (f.AllEntries == null) continue;
                foreach (var e in f.AllEntries)
                {
                    if (e is not RpfFileEntry fe || !fe.Name.Equals("setup2.xml", StringComparison.OrdinalIgnoreCase)) continue;
                    var m = Regex.Match(fe.Path.ToLowerInvariant(), @"dlcpacks\\([^\\]+)\\dlc\.rpf\\setup2\.xml$");
                    if (!m.Success || PriorityOf(fe.Path) < 0) continue;
                    try
                    {
                        var xml = rpf.GetFileXml(fe.Path);
                        var o = xml?.SelectSingleNode("//order")?.Attributes?["value"]?.Value;
                        if (int.TryParse(o, out var n)) PackOrder[m.Groups[1].Value] = n;
                    }
                    catch (Exception ex) { Errors.Add($"setup2 {fe.Path}: {ex.Message}"); }
                }
            }
        }

        void LoadDlcList()
        {
            foreach (var c in new[] { "update\\update2.rpf\\common\\data\\dlclist.xml", "update\\update.rpf\\common\\data\\dlclist.xml" })
            {
                try
                {
                    var xml = rpf.GetFileXml(c);
                    if (xml?.DocumentElement == null) continue;
                    foreach (System.Xml.XmlNode n in xml.SelectNodes("//Paths/Item"))
                    {
                        var m = Regex.Match(n.InnerText.Trim(), @"dlcpacks:?[\\/]+([^\\/]+)", RegexOptions.IgnoreCase);   // "dlcpacks:/mpX/" and "platform:/dlcPacks/mpBeach/"
                        if (m.Success) dlcList.Add(m.Groups[1].Value.ToLowerInvariant());
                    }
                    return;
                }
                catch (Exception ex) { Errors.Add($"dlclist {c}: {ex.Message}"); }
            }
            Errors.Add("dlclist.xml not found: DLC order falls back to folder order");
        }

        /// <summary>Load priority of a path inside the game folder; negative = never used (mods folder).</summary>
        double PriorityOf(string path)
        {
            string p = path.Replace('/', '\\').ToLowerInvariant();
            if (p.StartsWith("mods\\")) return -1;
            // DLC packs live in update\x64\dlcpacks and inside the x64<letter>.rpf archives (x64w.rpf\dlcpacks\mpbeach)
            var m = Regex.Match(p, @"^(?:update\\x64|x64[a-z]\.rpf)\\dlcpacks\\([^\\]+)\\");
            if (m.Success) { int i = dlcList.IndexOf(m.Groups[1].Value); return i < 0 ? 500 : 1000 + i * 10; }
            m = Regex.Match(p, @"^update\\(update\d*)\.rpf\\dlc_patch\\([^\\]+)\\");
            if (m.Success)
            {
                int upd = m.Groups[1].Value == "update" ? 1 : int.Parse(m.Groups[1].Value[6..]);
                int i = dlcList.IndexOf(m.Groups[2].Value);
                return i < 0 ? 600 + upd : 1000 + i * 10 + 4 + upd;
            }
            m = Regex.Match(p, @"^update\\(update\d*)\.rpf\\");
            if (m.Success) return 100 * (m.Groups[1].Value == "update" ? 1 : int.Parse(m.Groups[1].Value[6..]));
            return 0;
        }
    }
}
