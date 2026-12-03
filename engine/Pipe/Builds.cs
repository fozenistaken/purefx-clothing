namespace ArmFit.Pipe
{
    /// <summary>FiveM game builds (sv_enforceGameBuild) and the game content each one has. A build has every DLC pack
    /// that comes before the first pack of the next build in the game's own load order (dlclist.xml): the patch packs
    /// of an update (mp2024_01_g9ec, patch2024_01) sit right after it, so they come along.
    /// Build list from docs.fivem.net (server commands, sv_enforceGameBuild); the first pack of
    /// each build is the one that update added to dlclist.xml.</summary>
    public static class GameBuilds
    {
        public static readonly (int build, string name, string firstPack)[] List =
        {
            (1, "base game without DLC", null),
            (1604, "Arena War", "mpchristmas2018"),
            (2060, "Los Santos Summer Special", "mpvinewood"),   // with The Diamond Casino and its heist
            (2189, "Cayo Perico Heist", "mpheist4"),
            (2372, "Los Santos Tuners", "mptuner"),
            (2545, "The Contract", "mpsecurity"),
            (2612, "(expanded and enhanced patch)", "mpg9ec"),
            (2699, "The Criminal Enterprises", "mpsum2"),
            (2802, "Los Santos Drug Wars", "mpchristmas3"),
            (2944, "San Andreas Mercenaries", "mp2023_01"),
            (3095, "The Chop Shop", "mp2023_02"),
            (3258, "Bottom Dollar Bounties", "mp2024_01"),
            (3407, "Agents of Sabotage", "mp2024_02"),
            (3570, "Money Fronts", "mp2025_01"),
            (3751, "A Safehouse in the Hills", "mp2025_02"),
            (3889, "The Kortz Center Heist", "mp2026_01"),
        };

        /// <summary>The known build at or below the asked one (a server on 3600 plays 3570's content).</summary>
        public static (int build, string name) Resolve(int build)
        {
            var b = List.Where(x => x.build <= build).DefaultIfEmpty(List[0]).Last();
            return (b.build, b.name);
        }

        /// <summary>Which DLC packs a build has. dlcList = the installed game's load order. Packs of builds newer than
        /// the installed game are simply absent. Returns null when the build has everything installed.</summary>
        public static Func<string, bool> Packs(IReadOnlyList<string> dlcList, int build, IReadOnlyDictionary<string, int> packOrder = null)
        {
            var (b, _) = Resolve(build);
            if (b == 1) return pack => pack == "base";
            var next = List.FirstOrDefault(x => x.build > b);
            if (next.firstPack == null) return null;                     // the newest known build: everything
            int cut = IndexOf(dlcList, next.firstPack);
            if (cut < 0) return null;                                    // the installed game is older than the next build
            var allowed = new HashSet<string>(dlcList.Take(cut));
            // a few packs load without a dlclist entry (mpxmas_604490, Festive Surprise 2015): they belong to the build
            // when their setup2 order is no later than the newest content pack the build has
            int maxOrder = packOrder == null ? -1 : allowed.Where(p => !GameFiles.IsPatch(p) && packOrder.ContainsKey(p)).Select(p => packOrder[p]).DefaultIfEmpty(-1).Max();
            var inList = new HashSet<string>(dlcList);
            return pack => pack == "base" || allowed.Contains(pack)
                || (!inList.Contains(pack) && packOrder != null && packOrder.TryGetValue(pack, out var o) && !GameFiles.IsPatch(pack) && o <= maxOrder);
        }

        static int IndexOf(IReadOnlyList<string> l, string s) { for (int i = 0; i < l.Count; i++) if (l[i] == s) return i; return -1; }
    }
}
