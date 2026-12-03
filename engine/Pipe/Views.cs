using System.Globalization;
using System.Text.Json;

namespace ArmFit.Pipe
{
    public static class Views
    {
        public sealed class Config
        {
            public string Gender { get; set; }
            public string Gta { get; set; }
            public int GameBuild { get; set; }
            public List<string> Packs { get; set; } = new();
            public string Poses { get; set; }
            public string Key { get; set; }
            public int Texture { get; set; }
            public List<double> Yaws { get; set; } = new() { 0, 180, 90, 45 };
            public int Size { get; set; } = 768;
            public string Out { get; set; }
        }

        public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[1]), Json);
            if (!PieceKey.TryParse(C.Key, out var key)) return Missing($"not a piece key: {C.Key}");
            var game = ProjectGame.Open(C.Gta, C.GameBuild, C.Packs, ProjectGame.CacheOf(C.Out));
            var it = game.Find(key);
            if (it == null) return Missing($"{key} is not in the packs or the game");
            var colour = it.Colours.FirstOrDefault(c => c.letter[0] - 'a' == C.Texture);
            if (colour.tex == null) return Missing($"{key} has no colour {C.Texture}");
            if (!Pictures.Kinds.ContainsKey(it.Comp)) return Missing($"no picture setup for '{it.Comp}' pieces");

            var dir = Path.Combine(C.Out, key.ToString().Replace(':', '_'));
            string FileOf(double yaw) => Path.Combine(dir, $"t{C.Texture}_y{yaw.ToString(CultureInfo.InvariantCulture)}.webp");
            Pictures taker = null;
            var shot = new Shot { Size = C.Size, Ssaa = 2 };
            foreach (var yaw in C.Yaws)
            {
                var file = FileOf(yaw);
                if (!File.Exists(file))
                {
                    if (taker == null)
                    {
                        var sk = game.Skeleton(key.Gender);
                        taker = PictureRun.Taker(key.Gender, sk, PictureRun.PoseOf(sk, C.Poses, "idle"), game.Load);
                        it.Colours = new() { colour };
                    }
                    var res = taker.Take(it, shot, it.Comp == "uppr" ? Pictures.Arms : null, yaw);
                    if (res.Skipped != null || res.Pictures.Count == 0) return Missing(res.Skipped ?? res.Notes.FirstOrDefault() ?? "no picture");
                    string temp = $"{file}.{Environment.ProcessId}.tmp";
                    Studio.SaveWebp(temp, res.Pictures[0].rgba, C.Size, C.Size, 90);
                    File.Move(temp, file, true);
                }
                Console.WriteLine($"view: {yaw.ToString(CultureInfo.InvariantCulture)} {file}");
            }
            Console.WriteLine("done");
            return 0;
        }

        public static int Missing(string reason) { Console.WriteLine("error: " + reason); return 3; }
    }
}
