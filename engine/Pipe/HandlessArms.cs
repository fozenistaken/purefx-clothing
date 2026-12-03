using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public static class HandlessArms
    {
        const int HandTriangles = 100, BareArm = 15;

        public static JsonArray List(GameFiles game, char gender, string matchFile, string glovesFile, string libraryFile, IEnumerable<string> folders, double cut)
        {
            string ped = Paths.Ped(gender);
            Regex model = new($@"^{ped}_(.+)\^uppr_(\d{{3}})_[ur]\.ydd$", RegexOptions.IgnoreCase), texture = new($@"^{ped}_(.+)\^uppr_diff_(\d{{3}})_[a-z]_\w+\.ytd$", RegexOptions.IgnoreCase);
            var wanted = new SortedSet<(string coll, int li)> { ("", BareArm) };
            void Want(string coll, int li) => wanted.Add((coll is "base" ? "" : coll.ToLowerInvariant(), li));
            foreach (var (_, top) in JsonNode.Parse(File.ReadAllText(matchFile))["tops"]?.AsObject() ?? new())
                foreach (var field in new[] { "a", "ta", "ba", "ca" })
                    if (top[field] is JsonArray pair) Want(pair[0].GetValue<string>(), pair[1].GetValue<int>());
            if (glovesFile != null)
                foreach (var row in JsonNode.Parse(File.ReadAllText(glovesFile)).AsArray())
                    if (row["b"] is JsonValue b) Want("", b.GetValue<int>());
            if (libraryFile != null)
                foreach (var text in Chosen(JsonNode.Parse(File.ReadAllText(libraryFile))["pieces"]))
                    if (PieceKey.TryParse(text, out var k) && k.Gender == gender && k.Comp == "uppr") Want(k.Coll, k.Index);

            var models = new Dictionary<(string, int), string>(); var textures = new Dictionary<(string, int), List<string>>();
            foreach (var f in folders.SelectMany(d => Directory.EnumerateFiles(d, "*.y?d", SearchOption.AllDirectories)))
            {
                var name = Path.GetFileName(f);
                if (model.Match(name) is { Success: true } m) models[(m.Groups[1].Value.ToLowerInvariant(), int.Parse(m.Groups[2].Value))] = f;
                else if (texture.Match(name) is { Success: true } t)
                {
                    var id = (t.Groups[1].Value.ToLowerInvariant(), int.Parse(t.Groups[2].Value));
                    if (!textures.TryGetValue(id, out var list)) textures[id] = list = new();
                    list.Add(f);
                }
            }
            var arms = new JsonArray(); int handless = 0;
            foreach (var arm in wanted)
            {
                var (coll, li) = arm; models.TryGetValue(arm, out var file);
                var (data, entry) = file != null ? Studio.ReadResource(file) : Game(game, ped, coll, li);
                if (data == null) { Console.WriteLine($"note: arm {(coll == "" ? "game" : coll)}:{li} was not found and is left out"); continue; }
                if (Hands(data, entry, cut) < HandTriangles) { handless++; continue; }
                var o = new JsonObject { ["coll"] = coll, ["li"] = li };
                if (file != null) { o["ydd"] = file; o["ytds"] = new JsonArray((textures.GetValueOrDefault(arm) ?? new()).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Select(f => (JsonNode)f).ToArray()); }
                arms.Add(o);
            }
            Console.WriteLine($"handless: {wanted.Count} arms are used, {handless} of them have no hands");
            return arms;
        }

        static IEnumerable<string> Chosen(JsonNode n)
        {
            if (n is not JsonObject o) yield break;
            foreach (var (name, value) in o)
                if (name == "arm" && value is JsonValue v && v.TryGetValue<string>(out var s)) yield return s;
                else foreach (var inner in Chosen(value)) yield return inner;
        }

        public static string Folder(GameFiles game, string ped, string coll) =>
            game.Folders().FirstOrDefault(f => f.Equals(coll == "" ? ped : $"{ped}_{coll}", StringComparison.OrdinalIgnoreCase));

        static (byte[] data, RpfFileEntry entry) Game(GameFiles game, string ped, string coll, int li)
        {
            if (Folder(game, ped, coll) is not string folder) return (null, null);
            var r = game.Load(folder, $"uppr_{li:000}_r.ydd");
            return r.data != null ? r : game.Load(folder, $"uppr_{li:000}_u.ydd");
        }

        static int Hands(byte[] data, RpfFileEntry entry, double cut)
        {
            var y = new YddFile(); y.Load(data, entry); int n = 0;
            foreach (var g in (y.Drawables ?? Array.Empty<Drawable>()).SelectMany(d => d?.AllModels ?? Array.Empty<DrawableModel>()).SelectMany(m => m?.Geometries ?? Array.Empty<DrawableGeometry>()))
            {
                if (g?.VertexData == null || g.IndexBuffer?.Indices is not { } ib) continue;
                for (int t = 0; t + 2 < ib.Length; t += 3) if (WristCut.Below(g.VertexData, ib[t], ib[t + 1], ib[t + 2], cut)) n++;
            }
            return n;
        }
    }
}
