using CodeWalker.GameFiles;
using CodeWalker.Utils;

namespace ArmFit.Pipe
{
    public static class ShirtTexture
    {
        /// <summary>A texture with a print: everything above TintEnd has several colours, the rest has a logo in the box (0..1).</summary>
        public sealed record Print(float TintEnd, float Left, float Top, float Right, float Bottom);

        const int Out = 1024, Radius = Out / 24;

        static (float[] light, byte[] alpha, float[] sat) Read(string file)
        {
            var (data, entry) = Studio.ReadResource(file); var y = new YtdFile(); y.Load(data, entry); var t = y.TextureDict.Textures.data_items.First(); var px = DDSIO.GetPixels(t, 0); int n = t.Width * t.Height;
            return (Grow(Enumerable.Range(0, n).Select(i => (0.114f * px[i * 4] + 0.587f * px[i * 4 + 1] + 0.299f * px[i * 4 + 2] + 2) / 257f).ToArray(), t.Width, t.Height), Grow(Enumerable.Range(0, n).Select(i => (float)px[i * 4 + 3]).ToArray(), t.Width, t.Height).Select(v => (byte)Math.Clamp(v, 0, 255)).ToArray(),
                Grow(Enumerable.Range(0, n).Select(i => { float hi = Math.Max(px[i * 4], Math.Max(px[i * 4 + 1], px[i * 4 + 2])), lo = Math.Min(px[i * 4], Math.Min(px[i * 4 + 1], px[i * 4 + 2])); return hi < 1 ? 0 : (hi - lo) / hi; }).ToArray(), t.Width, t.Height));
        }

        static float[] Untinted(float[] light, float[] sat)
        {
            const int Bins = 48; var groups = new List<float>[Bins]; for (int k = 0; k < Bins; k++) groups[k] = new();
            for (int i = 0; i < light.Length; i++) groups[Math.Min(Bins - 1, (int)(sat[i] * Bins))].Add(light[i]);
            var known = Enumerable.Range(0, Bins).Where(k => groups[k].Count > 800).Select(k => { groups[k].Sort(); return (at: k + 0.5f, mid: groups[k][groups[k].Count / 2]); }).ToArray();
            return light.Select((v, i) =>
            {
                float s = sat[i] * Bins; int hi = Array.FindIndex(known, k => k.at >= s); float mid = hi < 0 ? known[^1].mid : hi == 0 ? known[0].mid : known[hi - 1].mid + (known[hi].mid - known[hi - 1].mid) * (s - known[hi - 1].at) / (known[hi].at - known[hi - 1].at);
                return v / mid * 0.85f;
            }).ToArray();
        }

        static float[] Folds(float[] light, float[] smooth) => light.Select((v, i) => MathF.Log(v / smooth[i])).ToArray();

        public static void Make(string outFile, bool black, string name, string source, Print print)
        {
            var (light, alpha, sat) = Read(source); var smooth = Blur(light, Radius); var fold = Folds(light, smooth);
            if (print != null)
            {
                var flat = Folds(Untinted(light, sat), Blur(Untinted(light, sat), Radius));
                float Fade(float v, float from, float to) => Math.Clamp((v - from) / (to - from), 0, 1);
                for (int i = 0; i < fold.Length; i++)
                {
                    float u = i % Out / (float)Out, v = i / Out / (float)Out, soft = 0.02f;
                    float upper = 1 - Fade(v, print.TintEnd - soft, print.TintEnd + soft);
                    float logo = Math.Min(Math.Min(Fade(u, print.Left - soft, print.Left), 1 - Fade(u, print.Right, print.Right + soft)), Math.Min(Fade(v, print.Top - soft, print.Top), 1 - Fade(v, print.Bottom, print.Bottom + soft)));
                    fold[i] = (fold[i] * (1 - upper) + flat[i] * upper) * (1 - logo);
                }
                smooth = Blur(Untinted(light, sat), Radius * 2);
            }
            var sorted = smooth.OrderBy(v => v).ToArray(); float bright = sorted[sorted.Length * 3 / 4]; var shade = smooth.Select(v => MathF.Log(v / bright)).ToArray();
            var rng = new Random(7); var pixels = new byte[Out * Out * 4];
            for (int i = 0; i < Out * Out; i++)
            {
                int x = i % Out, row = i / Out;
                float knit = ((x / 2 + row / 2) % 2 == 0 ? 0.004f : -0.004f) + ((float)rng.NextDouble() - 0.5f) * 0.016f;
                float s = Math.Clamp(shade[i], -0.7f, 0.15f), f = Math.Clamp(fold[i], -1.6f, 0.35f);
                float v = black ? 25 * MathF.Exp(0.6f * s + 2.4f * f + 3f * knit) + 2 : 236 * MathF.Exp(0.22f * s + 0.85f * f + knit);
                for (int c = 0; c < 3; c++) pixels[i * 4 + c] = (byte)Math.Clamp(v + (black ? 0 : c == 0 ? 1 : 0), 4, 250);
                pixels[i * 4 + 3] = alpha[i];
            }
            Write(outFile, name, Out, Out, pixels);
        }

        static float[] Grow(float[] a, int w, int h)
        {
            var o = new float[Out * Out];
            for (int y = 0; y < Out; y++)
                for (int x = 0; x < Out; x++)
                {
                    float fx = Math.Clamp((x + 0.5f) * w / Out - 0.5f, 0, w - 1), fy = Math.Clamp((y + 0.5f) * h / Out - 0.5f, 0, h - 1); int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1); float u = fx - x0, v = fy - y0;
                    o[y * Out + x] = (a[y0 * w + x0] * (1 - u) + a[y0 * w + x1] * u) * (1 - v) + (a[y1 * w + x0] * (1 - u) + a[y1 * w + x1] * u) * v;
                }
            return o;
        }

        static float[] Blur(float[] a, int r)
        {
            for (int pass = 0; pass < 3; pass++)
                foreach (int step in new[] { 1, Out })
                {
                    var o = new float[a.Length]; int across = step == 1 ? Out : 1;
                    for (int line = 0; line < Out; line++)
                    {
                        float sum = 0; int n = 0, start = line * across;
                        for (int k = 0; k <= r; k++) { sum += a[start + k * step]; n++; }
                        for (int k = 0; k < Out; k++)
                        {
                            o[start + k * step] = sum / n;
                            if (k + r + 1 < Out) { sum += a[start + (k + r + 1) * step]; n++; }
                            if (k - r >= 0) { sum -= a[start + (k - r) * step]; n--; }
                        }
                    }
                    a = o;
                }
            return a;
        }

        public static void Write(string file, string name, int width, int height, byte[] top)
        {
            var levels = new List<byte[]> { top };
            for (int w = width / 2, h = height / 2; w >= 1 && h >= 1; w /= 2, h /= 2)
            {
                var prev = levels[^1]; int pw = w * 2; var cur = new byte[w * h * 4];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int c = 0; c < 4; c++)
                    cur[(y * w + x) * 4 + c] = (byte)((prev[((2 * y) * pw + 2 * x) * 4 + c] + prev[((2 * y) * pw + 2 * x + 1) * 4 + c] + prev[((2 * y + 1) * pw + 2 * x) * 4 + c] + prev[((2 * y + 1) * pw + 2 * x + 1) * 4 + c]) / 4);
                levels.Add(cur);
            }
            var dds = new byte[128 + levels.Sum(l => l.Length)];
            void W32(int o, uint x) => BitConverter.GetBytes(x).CopyTo(dds, o);
            W32(0, 0x20534444); W32(4, 124); W32(8, 0x1 | 0x2 | 0x4 | 0x1000 | 0x8 | 0x20000); W32(12, (uint)height); W32(16, (uint)width); W32(20, (uint)(width * 4)); W32(28, (uint)levels.Count);
            W32(76, 32); W32(80, 0x41); W32(88, 32); W32(92, 0x00FF0000); W32(96, 0x0000FF00); W32(100, 0x000000FF); W32(104, 0xFF000000); W32(108, 0x1000 | 0x8 | 0x400000);
            { int off = 128; foreach (var l in levels) { l.CopyTo(dds, off); off += l.Length; } }
            var tex = DDSIO.GetTexture(dds); tex.Name = name; tex.NameHash = JenkHash.GenHash(name);
            var dict = new TextureDictionary(); dict.BuildFromTextureList(new List<Texture> { tex });
            SafeFile.WriteAllBytes(file, new YtdFile { TextureDict = dict }.Save());
        }
    }
}
