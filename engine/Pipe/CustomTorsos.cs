using System.Security.Cryptography;
using System.Text.Json;

namespace ArmFit.Pipe
{
    public static class CustomTorsos
    {
        public sealed record Row(string Key, string Left, double Skin, double Hands);

        const double SameBody = 0.02, SkinShare = 0.8;

        sealed class Model { public string Key, File, Points; public float[] P; public int Triangles; public double Area; }

        public static List<Row> Find(char g, IEnumerable<(string coll, int index, string file)> torsos, string cache = null)
        {
            var list = torsos.Select(t => (key: $"{t.coll}:{t.index}", t.file)).ToList();
            var dir = Path.Combine(Paths.Rock, Paths.Gender(g));
            var gameFiles = Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "uppr_*.ydd", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToList() : new();
            string stamp = Convert.ToHexString(MD5.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', list.Select(t => t.key + "|" + t.file).Concat(gameFiles)
                .Select(l => { var f = new FileInfo(l.Split('|')[^1]); return $"{l}|{f.Length}|{f.LastWriteTimeUtc.Ticks}"; })))));
            if (cache != null && File.Exists(cache))
            {
                using var d = JsonDocument.Parse(File.ReadAllText(cache));
                if (d.RootElement.GetProperty("stamp").GetString() == stamp) return d.RootElement.GetProperty("rows").Deserialize<List<Row>>();
            }
            var game = new HashSet<string>();
            Nd.ParallelFor(gameFiles.Count, i => { if (Load(gameFiles[i], gameFiles[i]) is Model m) lock (game) game.Add(m.Points); });
            var models = new Model[list.Count]; var left = new string[list.Count];
            Nd.ParallelFor(list.Count, i =>
            {
                models[i] = Load(list[i].key, list[i].file);
                left[i] = models[i] == null ? "not readable or empty" : game.Contains(models[i].Points) ? "a game arm, or an arm fitted from one" : null;
            });
            foreach (var same in Enumerable.Range(0, list.Count).Where(i => left[i] == null).GroupBy(i => models[i].Points))
            {
                var kept = new List<int>();
                foreach (var i in same.OrderByDescending(i => models[i].Triangles).ThenBy(i => Math.Round(models[i].Area, 6)).ThenBy(i => i))
                    if (kept.FirstOrDefault(k => Close(models[k].P, models[i].P), -1) is var other && other >= 0) left[i] = $"a fitted copy of {models[other].Key}";
                    else kept.Add(i);
            }
            var skin = new (double all, double hands)[list.Count]; var textures = Catalog.TorsoTextures(g);
            Nd.ParallelFor(list.Count, i =>
            {
                if (left[i] != null) return;
                try { if (Skin(list[i].file, textures) is { } s) { skin[i] = s; if (s.all < SkinShare || s.hands < SkinShare) left[i] = "gloves or cloth on it"; } else left[i] = "no texture"; }
                catch (Exception e) { left[i] = "its texture cannot be read: " + e.Message; }
            });
            var rows = list.Select((t, i) => new Row(t.key, left[i], Math.Round(skin[i].all, 3), Math.Round(skin[i].hands, 3))).ToList();
            if (cache != null) { Directory.CreateDirectory(Path.GetDirectoryName(cache)); SafeFile.WriteAllText(cache, JsonSerializer.Serialize(new { stamp, rows })); }
            return rows;
        }

        static Model Load(string key, string file)
        {
            try
            {
                using var room = MemoryGate.Model(file);
                var m = SkinMesh.Load(file); if (m.IsEmpty) return null;
                return new Model { Key = key, File = file, P = m.P, Triangles = m.TriCount, Area = m.Area, Points = Convert.ToHexString(MD5.HashData(m.I.Concat(m.W).ToArray())) };
            }
            catch (Exception) { return null; }
        }

        static bool Close(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > SameBody) return false;
            return true;
        }

        static bool Hand(int bone) => bone is (>= 42 and <= 64) or (>= 71 and <= 93);

        public static string Texture(ILookup<string, string> textures, string file)
        {
            var name = Path.GetFileName(file); int at = name.IndexOf('^');
            return textures[name[..(at + 1)] + name[(at + 1)..].Split('_')[1]].OrderBy(f => f.EndsWith("_whi.ytd", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(f => f, StringComparer.Ordinal).FirstOrDefault();
        }

        static (double all, double hands)? Skin(string file, ILookup<string, string> textures)
        {
            var texture = Texture(textures, file);
            if (texture == null) return null;
            var tex = Pictures.LoadYtd(texture, 512); double all = 0, skin = 0, hands = 0, bare = 0;
            foreach (var geo in Studio.LoadYdd(file, null, body: true))
                for (int t = 0; t + 2 < geo.T.Length; t += 3)
                {
                    int a = geo.T[t], b = geo.T[t + 1], c = geo.T[t + 2];
                    SharpDX.Vector3 P(int v) => new(geo.P[v * 3], geo.P[v * 3 + 1], geo.P[v * 3 + 2]);
                    double area = SharpDX.Vector3.Cross(P(b) - P(a), P(c) - P(a)).Length() / 2;
                    var s = tex.Sample((geo.UV[a * 2] + geo.UV[b * 2] + geo.UV[c * 2]) / 3, (geo.UV[a * 2 + 1] + geo.UV[b * 2 + 1] + geo.UV[c * 2 + 1]) / 3);
                    bool isSkin = Pictures.SkinTone(s); all += area; if (isSkin) skin += area;
                    int most = 0; for (int w = 1; w < 4; w++) if (geo.BW[a * 4 + w] > geo.BW[a * 4 + most]) most = w;
                    if (Hand(geo.BI[a * 4 + most])) { hands += area; if (isSkin) bare += area; }
                }
            return all == 0 ? null : (skin / all, hands == 0 ? 1 : bare / hands);
        }
    }
}
