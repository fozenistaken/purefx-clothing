using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArmFit.Pipe
{
    public sealed class Trail
    {
        readonly Dictionary<string, JsonElement> combined = new(StringComparer.OrdinalIgnoreCase), merged = new(StringComparer.OrdinalIgnoreCase);

        public Trail(IEnumerable<string> combineMaps, IEnumerable<string> mergeReports)
        {
            foreach (var f in combineMaps.Where(File.Exists)) foreach (var p in JsonDocument.Parse(File.ReadAllText(f)).RootElement.EnumerateObject()) combined[p.Name] = p.Value;
            foreach (var f in mergeReports.Where(File.Exists)) foreach (var p in JsonDocument.Parse(File.ReadAllText(f)).RootElement.GetProperty("placed").EnumerateObject()) merged[p.Name] = p.Value;
        }

        public bool Combines => combined.Count > 0;

        public PieceKey Combined(PieceKey key)
        {
            if (!combined.TryGetValue(Collection.KeyOf(Paths.Ped(key.Gender), key.Coll), out var m)) return null;
            if (m.TryGetProperty("pieces", out var pieces) && pieces.ValueKind == JsonValueKind.Object)
                return pieces.TryGetProperty(key.Comp, out var slot) && slot.TryGetProperty(key.Index.ToString(), out var to) ? key with { Coll = to[0].GetString(), Index = to[1].GetInt32() } : null;
            if (!m.GetProperty("offsets").TryGetProperty(key.Comp, out var off)) return null;
            return key with { Coll = m.GetProperty("collections").TryGetProperty(key.Comp, out var c) ? c.GetString() : m.GetProperty("collection").GetString(), Index = key.Index + off.GetInt32() };
        }

        public PieceKey End(PieceKey key)
        {
            if (merged.TryGetValue($"{Paths.Ped(key.Gender)}|{key.Coll}|{key.Comp}|{key.Index}", out var p)) key = key with { Coll = p.GetProperty("coll").GetString(), Index = p.GetProperty("index").GetInt32() };
            return Combined(key) ?? key;
        }
    }

    public static class ScriptFiles
    {
        public static string Coll(string name) => name is "base" or "" or null ? "" : name.ToLowerInvariant();

        static void Write(string file, JsonNode data) => SafeFile.WriteAllText(file, data.ToJsonString(Detect.Json));

        public static void Gloves(string mapFile, Trail trail, string outDir, char gender = 'm')
        {
            if (mapFile == null || !File.Exists(mapFile)) return;
            var rows = new SortedDictionary<(string c, int l), bool>();
            foreach (var r in JsonNode.Parse(File.ReadAllText(mapFile)).AsArray())
            {
                var key = trail.End(new PieceKey(gender, r["coll"].GetValue<string>(), "decl", r["i"].GetValue<int>()));
                var id = (Coll(key.Coll), key.Index);
                rows[id] = rows.GetValueOrDefault(id) || r["keepHands"] is JsonValue k && (k.TryGetValue<bool>(out var b) ? b : k.TryGetValue<int>(out var n) && n != 0);
            }
            Write(Path.Combine(outDir, $"gloves_{gender}.json"), new JsonArray(rows.Select(r =>
            {
                var o = new JsonObject { ["c"] = r.Key.c, ["l"] = r.Key.l };
                if (r.Value) o["k"] = 1;
                return (JsonNode)o;
            }).ToArray()));
        }

        public static void Match(string file, char gender, string outDir, Func<PieceKey, PieceKey> number, IEnumerable<PieceKey> waiting)
        {
            var d = file == null ? new JsonObject() : JsonNode.Parse(File.ReadAllText(file)).AsObject();
            PieceKey Parse(string id, string comp)
            {
                int colon = id.LastIndexOf(':');
                return number(new PieceKey(gender, colon <= 0 ? "base" : id[..colon], comp, int.Parse(id[(colon + 1)..])));
            }
            JsonArray Pair(JsonNode n, string comp)
            {
                if (n is not JsonArray a) return null;
                var coll = a[0].GetValue<string>();
                return number(new PieceKey(gender, coll.Length == 0 ? "base" : coll, comp, a[1].GetValue<int>())) is { } k ? new JsonArray(k.Coll is "base" ? "" : k.Coll, k.Index) : null;
            }
            var tops = new JsonObject(); int left = 0;
            foreach (var (id, e) in d["tops"]?.AsObject() ?? new())
            {
                if (Parse(id, "jbib") is not { } top) { left++; continue; }
                var o = new JsonObject();
                foreach (var (field, value) in e.AsObject())
                    if (field is "a" or "ta" or "ba" or "ca") { if (Pair(value, "uppr") is { } p) o[field] = p; }
                    else if (field == "s")
                    {
                        var shirts = new JsonObject(value.AsObject().Select(s => KeyValuePair.Create(s.Key, (JsonNode)Pair(s.Value, "accs"))).Where(s => s.Value != null));
                        if (shirts.Count > 0) o["s"] = shirts;
                    }
                    else o[field] = value.DeepClone();
                if (!o.ContainsKey("s")) o.Remove("o");
                if (o.Count > 0) tops[$"{Coll(top.Coll)}:{top.Index}"] = o;
            }
            var hide = new JsonObject();
            foreach (var (part, list) in d["hide"]?.AsObject() ?? new())
                hide[part] = new JsonArray(list.AsArray().Select(x => Parse(x.GetValue<string>(), PieceKey.PrefixOf(part))).Where(k => k != null).Select(k => (JsonNode)$"{Coll(k.Coll)}:{k.Index}").ToArray());
            var data = new JsonObject { ["tops"] = tops, ["hide"] = hide };
            var later = waiting.Select(number).Where(k => k != null).GroupBy(k => k.SlotText)
                .ToDictionary(g => g.Key, g => g.Select(k => $"{Coll(k.Coll)}:{k.Index}").Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList());
            if (later.Count > 0) data["waiting"] = new JsonObject(later.Select(p => KeyValuePair.Create(p.Key, (JsonNode)new JsonArray(p.Value.Select(x => (JsonNode)x).ToArray()))));
            Write(Path.Combine(outDir, $"match_{gender}.json"), data);
            if (left > 0) Console.WriteLine($"note: match_{gender}.json: {left} tops are not in the exported packs and were left out");
        }

        public static void Handless(string listFile, Trail trail, string outDir, char gender = 'm')
        {
            if (listFile == null || !File.Exists(listFile)) return;
            var o = new JsonObject();
            foreach (var r in JsonNode.Parse(File.ReadAllText(listFile)).AsArray())
            {
                var coll = r["coll"].GetValue<string>();
                var arm = trail.End(new PieceKey(gender, coll.Length == 0 ? "base" : coll, "uppr", r["li"].GetValue<int>()));
                var copy = trail.End(new PieceKey(gender, r["kcoll"].GetValue<string>(), "uppr", r["ki"].GetValue<int>()));
                o[$"{Coll(arm.Coll)}:{arm.Index}"] = new JsonArray(Coll(copy.Coll), copy.Index);
            }
            Write(Path.Combine(outDir, $"handless_{gender}.json"), o);
        }

        public static void Gear(string classifyDir, char gender, string outDir, Func<PieceKey, (PieceKey key, JsonObject edits, ItemRef item)?> exported, IEnumerable<PieceKey> marked)
        {
            var file = classifyDir == null ? null : Path.Combine(classifyDir, $"classify_{gender}.json");
            if (file == null || !File.Exists(file)) return;
            var found = JsonNode.Parse(File.ReadAllText(file))["pieces"].AsArray()
                .Where(p => p["pack"]?.GetValue<string>() != "game" && p["slot"] is JsonValue s && s.TryGetValue<int>(out var n) && n == 8 && p["finds"].AsArray().Any(f => f["kind"].GetValue<string>() == "job"))
                .Select(p => PieceKey.TryParse(p["key"].GetValue<string>(), out var k) ? k : null).Where(k => k != null);
            var rows = new SortedDictionary<(string c, int l), bool>();
            foreach (var source in found.Concat(marked.Where(k => k.Gender == gender)).Distinct())
            {
                if (exported(source) is not { } e || e.key.Comp != "accs" || e.item == null) continue;
                string job = Text(e.edits, "job"), answer = e.edits?["answers"] is JsonObject a ? Text(a, "job") : null;
                bool mine = job is { Length: > 0 } && job != "none" || answer == "yes";
                if (!mine && answer == "no" || e.edits?["removed"] is JsonValue r && r.TryGetValue<bool>(out var gone) && gone || IsShirt(e.item)) continue;
                rows[(Coll(e.key.Coll), e.key.Index)] = mine;
            }
            Write(Path.Combine(outDir, $"gear_{gender}.json"), new JsonArray(rows.Select(r =>
            {
                var o = new JsonObject { ["c"] = r.Key.c, ["l"] = r.Key.l };
                if (r.Value) o["job"] = true;
                return (JsonNode)o;
            }).ToArray()));
        }

        static string Text(JsonObject o, string field) => o?[field] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

        static bool IsShirt(ItemRef i)
        {
            try { var (d, e) = i.Ydd(); return MeshFacts.Of(d, e).RingAverage(24, 30) >= 0.75; }
            catch (Exception) { return false; }
        }
    }
}
