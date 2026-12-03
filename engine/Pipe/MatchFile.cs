using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArmFit.Pipe
{
    public static class MatchFile
    {
        public static string Json(JsonObject shirts, JsonObject torsos, JsonObject arms, IEnumerable<string> emptyTops)
        {
            var tops = new JsonObject();
            foreach (var key in shirts.Concat(torsos).Concat(arms).Select(x => x.Key).Distinct().OrderBy(k => k, StringComparer.Ordinal))
            {
                var e = new JsonObject();
                if (arms[key] is JsonArray own) e["a"] = Pair(own);
                if (shirts[key] is JsonObject shirt)
                {
                    var s = new JsonObject { ["t"] = Pair(shirt["tee"]) };
                    if (shirt["bu"] != null) s["b"] = Pair(shirt["bu"]);
                    if (shirt["crop"] != null) s["c"] = Pair(shirt["crop"]);
                    e["s"] = s;
                    if (shirt["optional"]?.GetValue<bool>() == true) e["o"] = 1;
                }
                if (torsos[key] is JsonObject torso)
                {
                    if (torso["tee"] != null) e["ta"] = Pair(torso["tee"]);
                    if (torso["bu"] != null) e["ba"] = Pair(torso["bu"]);
                    if (torso["crop"] != null) e["ca"] = Pair(torso["crop"]);
                    if (e["a"] == null && torso["tee"] != null) e["a"] = Pair(torso["tee"]);
                }
                if (e.Count > 0) tops[Id(key)] = e;
            }
            var hide = new JsonObject { ["11"] = new JsonArray(emptyTops.Select(k => (JsonNode)Id(k)).ToArray()) };
            return new JsonObject { ["tops"] = tops, ["hide"] = hide }.ToJsonString(Detect.Json);
        }

        static JsonArray Pair(JsonNode n) => new(n[0].GetValue<string>(), n[1].GetValue<int>());

        static string Id(string topKey)
        {
            var p = topKey.Split(':');
            return $"{(p[1] is "base" ? "" : p[1].ToLowerInvariant())}:{p[^1]}";
        }

        public static JsonObject Node(object o) => JsonSerializer.SerializeToNode(o).AsObject();

        public static void Check(string folder, string file)
        {
            JsonObject Load(string f) => File.Exists(Path.Combine(folder, f)) ? JsonNode.Parse(File.ReadAllText(Path.Combine(folder, f))).AsObject() : new();
            SafeFile.WriteAllText(file, Json(Load("shirt_map.json"), Load("shirt_torso.json"), Load("arm_map.json"), new[] { "m:base:40" }));
        }
    }
}
