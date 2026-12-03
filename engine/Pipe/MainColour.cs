namespace ArmFit.Pipe
{
    public sealed record ColourOf(int Texture, string Main, string Name);

    public static class MainColour
    {
        static readonly string[] Names = { "black", "white", "grey", "red", "orange", "yellow", "green", "blue", "purple", "pink", "brown", "beige" };

        const double Light = 1.9;
        static readonly byte[] Lit = Enumerable.Range(0, 256).Select(i =>
        {
            double s = i / 255.0, lin = s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4), lit = 1 - Math.Exp(-Light * lin);
            return (byte)Math.Round(255 * (lit <= 0.0031308 ? 12.92 * lit : 1.055 * Math.Pow(lit, 1 / 2.4) - 0.055));
        }).ToArray();

        public static ColourOf Of(List<Geo> geos, Tex tex, int texture)
        {
            var weight = new double[Names.Length]; var sum = new double[Names.Length, 3];
            foreach (var g in geos)
                for (int t = 0; t + 2 < g.T.Length; t += 3)
                {
                    int a = g.T[t], b = g.T[t + 1], c = g.T[t + 2];
                    var (r, gr, bl, alpha) = Pixel(tex, (g.UV[a * 2] + g.UV[b * 2] + g.UV[c * 2]) / 3, (g.UV[a * 2 + 1] + g.UV[b * 2 + 1] + g.UV[c * 2 + 1]) / 3);
                    if (alpha < 128 && tex.HasAlpha) continue;
                    double area = Area(g, a, b, c);
                    int n = Array.IndexOf(Names, NameOf(r, gr, bl));
                    weight[n] += area; sum[n, 0] += area * r; sum[n, 1] += area * gr; sum[n, 2] += area * bl;
                }
            int best = Array.IndexOf(weight, weight.Max());
            if (weight[best] <= 0) return null;
            int C(int i) => (int)Math.Round(sum[best, i] / weight[best]);
            return new ColourOf(texture, $"#{C(0):x2}{C(1):x2}{C(2):x2}", Names[best]);
        }

        static (byte r, byte g, byte b, byte a) Pixel(Tex t, float u, float v)
        {
            int x = Math.Clamp((int)((u - MathF.Floor(u)) * t.W), 0, t.W - 1), y = Math.Clamp((int)((v - MathF.Floor(v)) * t.H), 0, t.H - 1), i = (y * t.W + x) * 4;
            return (Lit[t.Px[i + 2]], Lit[t.Px[i + 1]], Lit[t.Px[i]], t.Px[i + 3]);
        }

        static double Area(Geo g, int a, int b, int c)
        {
            double ux = g.P[b * 3] - g.P[a * 3], uy = g.P[b * 3 + 1] - g.P[a * 3 + 1], uz = g.P[b * 3 + 2] - g.P[a * 3 + 2];
            double vx = g.P[c * 3] - g.P[a * 3], vy = g.P[c * 3 + 1] - g.P[a * 3 + 1], vz = g.P[c * 3 + 2] - g.P[a * 3 + 2];
            double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
            return Math.Sqrt(x * x + y * y + z * z) / 2;
        }

        public static string NameOf(int r, int g, int b)
        {
            double max = Math.Max(r, Math.Max(g, b)) / 255.0, min = Math.Min(r, Math.Min(g, b)) / 255.0, d = max - min, s = max > 0 ? d / max : 0;
            if (max < (s < 0.35 ? 0.24 : 0.18)) return "black";
            if (s < 0.13 || d < 0.05) return max > 0.76 ? "white" : max < 0.27 ? "black" : "grey";
            double R = r / 255.0, G = g / 255.0, B = b / 255.0;
            double h = 60 * (max == R ? ((G - B) / d + 6) % 6 : max == G ? (B - R) / d + 2 : (R - G) / d + 4);
            if (h >= 345 || h < 14) return s < 0.5 && max > 0.6 ? "pink" : max < 0.3 ? "brown" : "red";
            if (h < 44) return s < 0.42 && max > 0.6 ? "beige" : max < 0.6 ? "brown" : "orange";
            if (h < 70) return s < 0.4 ? (max > 0.55 ? "beige" : "brown") : max < 0.45 ? "green" : "yellow";
            if (h < 168) return "green";
            if (h < 256) return "blue";
            if (h < 292) return "purple";
            return max < 0.45 ? "purple" : "pink";
        }
    }
}
