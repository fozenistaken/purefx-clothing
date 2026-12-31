using System.Text.RegularExpressions;

namespace ArmFit.Pipe
{
    /// <summary>
    /// Mesh, lace and sheer cloth. Skin behind it shows, so it hides nothing; skin still has to stay under it.
    /// </summary>
    public static class SeeThrough
    {
        /// <summary>Goes up when Solid cuts differently: the tops are looked at again.</summary>
        public const string Version = "1";

        /// <summary>The share of the cloth that is left where it counts as see-through.</summary>
        const double Shown = 0.9;
        /// <summary>The cloth looked at together, as a share of the texture's width: wider than the holes of a lace.</summary>
        const int Across = 128;

        static readonly (float a, float b)[] Points = { (1 / 3f, 1 / 3f), (0.8f, 0.1f), (0.1f, 0.8f), (0.1f, 0.1f), (0.45f, 0.45f), (0.45f, 0.1f), (0.1f, 0.45f) };

        /// <summary>The colour textures beside a top's model (stream files and the game's own names).</summary>
        public static List<string> Textures(string ydd)
        {
            var m = Regex.Match(Path.GetFileName(ydd), @"^(.*\^)?([a-z]{4})_(\d{3})_[a-z]\.ydd$", RegexOptions.IgnoreCase);
            return m.Success ? Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(ydd)), $"{m.Groups[1].Value}{m.Groups[2].Value}_diff_{m.Groups[3].Value}_*.ytd").Order(StringComparer.Ordinal).ToList() : new();
        }

        /// <summary>The top without the cloth that is see-through in any colour, or null when it has none.</summary>
        public static MeshBin Solid(MeshBin top, string ydd, IEnumerable<string> textures)
        {
            var parts = Studio.LoadYdd(ydd, null).Where(g => g.AlphaShader && g.UV != null).ToList(); if (parts.Count == 0) return null;
            var gone = new HashSet<(long, long, long)>();
            void Look(Geo g, Func<double, double, double> cover)
            {
                for (int t = 0; t + 2 < g.T.Length; t += 3)
                {
                    int a = g.T[t], b = g.T[t + 1], c = g.T[t + 2];
                    double left = Points.Average(p => cover(g.UV[a * 2] * p.a + g.UV[b * 2] * p.b + g.UV[c * 2] * (1 - p.a - p.b), g.UV[a * 2 + 1] * p.a + g.UV[b * 2 + 1] * p.b + g.UV[c * 2 + 1] * (1 - p.a - p.b)));
                    if (left < Shown) gone.Add(Key(v => g.P[v], a, b, c));
                }
            }
            foreach (var g in parts.Where(g => !g.UsesVariant)) if (Cover(g.Diffuse) is { } own) Look(g, own);
            if (parts.Any(g => g.UsesVariant))
                foreach (var file in textures) if (Pictures.LoadYtd(file, 1024) is { } tex && Cover(tex) is { } cover) foreach (var g in parts.Where(g => g.UsesVariant)) Look(g, cover);
            if (gone.Count == 0) return null;
            var kept = Enumerable.Range(0, top.TC).Where(t => !gone.Contains(Key(v => top.P[v], top.T[t * 3], top.T[t * 3 + 1], top.T[t * 3 + 2]))).SelectMany(t => new[] { top.T[t * 3], top.T[t * 3 + 1], top.T[t * 3 + 2] }).ToArray();
            return kept.Length == top.T.Length ? null : top.WithTris(kept);
        }

        static (long, long, long) Key(Func<int, double> at, int a, int b, int c)
        {
            long Corner(int v) => HashCode.Combine(Math.Round(at(v * 3) * 1e4), Math.Round(at(v * 3 + 1) * 1e4), Math.Round(at(v * 3 + 2) * 1e4));
            var k = new[] { Corner(a), Corner(b), Corner(c) }; Array.Sort(k); return (k[0], k[1], k[2]);
        }

        /// <summary>How much cloth a texture leaves around a point (0..1), or null when it is solid everywhere.</summary>
        static Func<double, double, double> Cover(Tex t)
        {
            if (t == null) return null;
            int w = t.W, h = t.H, r = Math.Max(1, w / Across / 2); bool solid = true; var sum = new long[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                long row = 0;
                for (int x = 0; x < w; x++) { int a = t.Px[(y * w + x) * 4 + 3]; solid &= a >= Shown * 255; row += a; sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + row; }
            }
            if (solid) return null;
            return (u, v) =>
            {
                int x = (int)((u - Math.Floor(u)) * w), y = (int)((v - Math.Floor(v)) * h), x0 = Math.Max(0, x - r), y0 = Math.Max(0, y - r), x1 = Math.Min(w, x + r + 1), y1 = Math.Min(h, y + r + 1);
                return (sum[y1 * (w + 1) + x1] - sum[y0 * (w + 1) + x1] - sum[y1 * (w + 1) + x0] + sum[y0 * (w + 1) + x0]) / 255.0 / ((x1 - x0) * (y1 - y0));
            };
        }
    }
}
