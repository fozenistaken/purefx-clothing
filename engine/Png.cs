using System.IO.Compression;

namespace ArmFit
{
    static class Png
    {
        static readonly uint[] Crc = Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; return c; }).ToArray();

        public static void Write(string path, int w, int h, byte[] rgb)
        {
            using var fs = File.Create(path);
            fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var ihdr = new byte[13];
            Be(ihdr, 0, (uint)w); Be(ihdr, 4, (uint)h); ihdr[8] = 8; ihdr[9] = 2;
            Chunk(fs, "IHDR", ihdr);
            using var ms = new MemoryStream();
            using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true))
            {
                var row = new byte[w * 3 + 1];
                for (int y = 0; y < h; y++) { row[0] = 0; System.Buffer.BlockCopy(rgb, y * w * 3, row, 1, w * 3); z.Write(row); }
            }
            Chunk(fs, "IDAT", ms.ToArray());
            Chunk(fs, "IEND", Array.Empty<byte>());
        }

        static void Be(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

        static void Chunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4]; Be(len, 0, (uint)data.Length); s.Write(len);
            var t = System.Text.Encoding.ASCII.GetBytes(type); s.Write(t); s.Write(data);
            uint c = 0xFFFFFFFF;
            foreach (var b in t) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8);
            foreach (var b in data) c = Crc[(c ^ b) & 0xFF] ^ (c >> 8);
            var cb = new byte[4]; Be(cb, 0, ~c); s.Write(cb);
        }
    }
}
