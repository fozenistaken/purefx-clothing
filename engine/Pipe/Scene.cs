using System.Text.Json;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public static class Scene
    {
        public sealed class Worn { public string Key { get; set; } public int Texture { get; set; } public bool Repair { get; set; } }

        public sealed class Config
        {
            public string Gender { get; set; } = "m";
            public string Gta { get; set; }
            public int GameBuild { get; set; }
            public List<string> Packs { get; set; } = new();
            public string Poses { get; set; }
            public string Pose { get; set; } = "idle";
            public List<Worn> Wear { get; set; } = new();
            public string Fill { get; set; } = "default";
            public bool Animated { get; set; }
            public List<string> Anims { get; set; } = new();
            public string Out { get; set; }
        }

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), Views.Json);
            char g = char.ToLowerInvariant(C.Gender[0]);
            var sceneDir = Path.GetDirectoryName(Path.GetFullPath(C.Out));
            var game = ProjectGame.Open(C.Gta, C.GameBuild, C.Packs, ProjectGame.CacheOf(sceneDir));

            var wear = new Dictionary<string, (PieceKey key, int texture)>(); var repair = new HashSet<string>();
            foreach (var w in C.Wear)
            {
                if (!PieceKey.TryParse(w.Key, out var k)) return Views.Missing($"not a piece key: {w.Key}");
                if (k.Gender != g) return Views.Missing($"{k} is not for this ped");
                wear[k.SlotText] = (k, w.Texture); if (w.Repair) repair.Add(k.SlotText);
            }
            var unknown = C.Anims.FirstOrDefault(a => !Rig.Known(g).ContainsKey(a));
            if (C.Animated && unknown != null) return Views.Missing($"not an animation: {unknown} (known: {string.Join(", ", Rig.Known(g).Keys)})");
            var asked = wear.Keys.ToHashSet();
            void Fill(string slot, string coll, int index) { if (!wear.ContainsKey(slot)) wear[slot] = (new PieceKey(g, coll, PieceKey.PrefixOf(slot), index), 0); }
            Fill("0", "base", 0);
            if (C.Fill == "default")
            {
                foreach (var slot in new[] { "2", "4", "6", "11" }) Fill(slot, "base", 0);
                var (arm, shirt) = Auto(Path.Combine(Path.GetDirectoryName(sceneDir), "fit", $"match_{g}.json"), wear["11"].key, wear.ContainsKey("8"), asked.Contains("11") ? 15 : 0);
                if (shirt != null) Fill("8", shirt.Value.coll, shirt.Value.index);
                Fill("3", arm.coll, arm.index);
            }

            var sk = game.Skeleton(g);
            var pose = PictureRun.PoseOf(sk, C.Poses, C.Pose);
            var parts = new List<GlbPart>();
            var rig = C.Animated ? Animations(game, sk, pose, g, C.Anims) : null;
            foreach (var (slot, (key, texture)) in wear.OrderBy(w => w.Key.Length).ThenBy(w => w.Key, StringComparer.Ordinal))
            {
                var it = game.Find(key);
                if (it == null && !asked.Contains(slot)) continue;
                if (it == null) return Views.Missing($"{key} is not in the packs or the game");
                var colour = it.Colours.FirstOrDefault(c => c.letter[0] - 'a' == texture);
                if (colour.tex == null && asked.Contains(slot) && it.Colours.Count > 0) return Views.Missing($"{key} has no colour {texture}");
                var (d, e) = it.Ydd();
                List<Geo> geos;
                if (repair.Contains(slot))
                {
                    var y = new YddFile(); y.Load(d, e);
                    Rerig.Fix(y, Rerig.Body(game.PathOf(Paths.Ped(g), "uppr_015_r.ydd"), game.PathOf(Paths.Ped(g), $"lowr_{(g == 'm' ? "014" : "015")}_r.ydd")));
                    geos = Studio.Geometries(y, colour.tex?.Invoke());
                }
                else geos = Studio.LoadYdd(d, e, colour.tex?.Invoke());
                if (slot == "0") Pictures.NeutralFace(geos, sk);
                if (rig != null) foreach (var geo in geos) { if (key.Prop) rig.SkinProp(geo, it.Comp); else rig.Skin(geo); }
                else if (key.Prop) Pictures.PoseProp(geos, it.Comp, sk, pose); else Studio.Pose(geos, pose);
                foreach (var geo in geos) parts.Add(new GlbPart($"{slot}|{key}", geo));
            }
            Glb.Write(C.Out, parts, rig);
            Console.WriteLine($"scene: {C.Out}");
            Console.WriteLine("done");
            return 0;
        }

        static Rig Animations(ProjectGame game, Skel sk, Pose pose, char g, List<string> names)
        {
            var rig = new Rig(sk, pose); var known = Rig.Known(g);
            var loaded = new Dictionary<string, CodeWalker.GameFiles.YcdFile>();
            CodeWalker.GameFiles.YcdFile Dict(string d) => loaded.TryGetValue(d, out var y) ? y : loaded[d] = game.Clips(d);
            var idle = known["idle"];
            foreach (var name in names.Distinct())
            {
                var (dict, clip) = known[name];
                string problem = Dict(dict) == null ? "not in the game" : Dict(idle.dict) == null ? $"{idle.dict} is not in the game" : rig.Add(name, Dict(dict), clip, Dict(idle.dict), idle.clip);
                if (problem == null) rig.Clips[name] = $"{dict}/{clip}"; else Console.WriteLine($"note: animation {name} left out ({dict}/{clip}: {problem})");
            }
            return rig;
        }

        static ((string coll, int index) arm, (string coll, int index)? shirt) Auto(string matchFile, PieceKey top, bool ownShirt, int noMatch)
        {
            (string, int) arm = ("base", noMatch); (string, int)? shirt = null;
            if (!File.Exists(matchFile)) return (arm, null);
            using var doc = JsonDocument.Parse(File.ReadAllText(matchFile));
            string id = $"{(top.Coll == "base" ? "" : top.Coll.ToLowerInvariant())}:{top.Index}";
            if (!doc.RootElement.GetProperty("tops").TryGetProperty(id, out var t)) return (arm, null);
            (string, int)? Pick(string name) => t.TryGetProperty(name, out var p) ? Pair(p) : null;
            bool optional = t.TryGetProperty("o", out var o) && o.ValueKind == JsonValueKind.Number && o.GetInt32() == 1;
            if (!ownShirt && !optional && t.TryGetProperty("s", out var s) && s.TryGetProperty("t", out var tee)) shirt = Pair(tee);
            return ((shirt != null ? Pick("ta") : null) ?? Pick("a") ?? arm, shirt);
        }

        static (string, int) Pair(JsonElement p) => (p[0].GetString() is { Length: > 0 } c ? c : "base", p[1].GetInt32());
    }
}
