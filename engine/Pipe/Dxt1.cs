using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>A DXT5 or DXT3 texture that uses no alpha, made DXT1 without decoding it. The second half of each 16-byte
    /// block is the same 8-byte colour block DXT1 uses. DXT5 and DXT3 always decode it with four colours; DXT1 does so
    /// only when c0 > c1. So a block with c0 &lt; c1 gets its endpoints swapped and every index flipped (0 and 1, 2 and 3
    /// trade places: the same four colours), and a block with c0 == c1 (all four colours equal) gets index 0 everywhere.
    /// A texture qualifies only when every texel of every level it keeps has alpha 255, and the result is kept only
    /// when every level decodes to exactly the original's pixels.</summary>
    public static class Dxt1
    {
        const string NotWholeBlocks = "levels not stored as whole blocks (a side not a multiple of 4, or levels under 4 x 4)";

        /// <summary>The levels from `first` on as DXT1 data, or null with the reason; `levels` is how many levels the
        /// result has from level 0. A texture whose levels are whole blocks except those under 4 x 4 drops those (Rockstar's
        /// own chains end at 4 x 4); any other keeps its level count.</summary>
        public static byte[] From(Texture t, int first, out int levels, out string why)
        {
            levels = t.Levels;
            var r = Make(t, first, levels, out why);
            if (r != null || why != NotWholeBlocks) return r;
            int whole = 0; while (whole < t.Levels && Math.Min(t.Width >> whole, t.Height >> whole) >= 4) whole++;
            if (whole == t.Levels || whole <= first) return null;
            levels = whole;
            return Make(t, first, levels, out why);
        }

        static byte[] Make(Texture t, int first, int levels, out string why)
        {
            why = null;
            if (t.Format is not (TextureFormat.D3DFMT_DXT5 or TextureFormat.D3DFMT_DXT3)) { why = "not DXT5 or DXT3"; return null; }
            bool dxt5 = t.Format == TextureFormat.D3DFMT_DXT5;
            var src = t.Data?.FullData; if (src == null) { why = "no data"; return null; }
            // CodeWalker reads level l as Stride x Height / 4^l bytes; only where that is every level's whole blocks do all
            // readers agree where each level starts (sides that are multiples of 4 down to 4 x 4, as in Rockstar's files)
            long quarter = (long)Fixes.Stride(t.Format, t.Width, t.Height) * t.Height;
            for (int l = 0; l < levels; l++, quarter /= 4)
                if (Blocks(t, l) * 16L != quarter) { why = NotWholeBlocks; return null; }
            int at = 0; for (int l = 0; l < first; l++) at += Blocks(t, l) * 16;
            int total = 0; for (int l = first; l < levels; l++) total += Blocks(t, l);
            if (at + total * 16 > src.Length) { why = "data shorter than its levels"; return null; }
            var dst = new byte[total * 8];
            for (int b = 0; b < total; b++)
            {
                int s = at + b * 16, d = b * 8;
                if (!(dxt5 ? Opaque5(src, s) : Opaque3(src, s))) { why = "uses its alpha"; return null; }
                int c0 = src[s + 8] | src[s + 9] << 8, c1 = src[s + 10] | src[s + 11] << 8;
                uint idx = (uint)(src[s + 12] | src[s + 13] << 8 | src[s + 14] << 16 | src[s + 15] << 24);
                if (c0 < c1) { (c0, c1) = (c1, c0); idx ^= 0x55555555; }
                else if (c0 == c1) idx = 0;
                dst[d] = (byte)c0; dst[d + 1] = (byte)(c0 >> 8); dst[d + 2] = (byte)c1; dst[d + 3] = (byte)(c1 >> 8);
                dst[d + 4] = (byte)idx; dst[d + 5] = (byte)(idx >> 8); dst[d + 6] = (byte)(idx >> 16); dst[d + 7] = (byte)(idx >> 24);
            }
            var dec = new BCnEncoder.Decoder.BcDecoder();
            for (int l = first, sa = at, da = 0; l < levels; l++)
            {
                int n = Blocks(t, l), bw = BlocksWide(t, l) * 4, bh = n / BlocksWide(t, l) * 4;
                var a = dec.DecodeRaw(src[sa..(sa + n * 16)], bw, bh, dxt5 ? BCnEncoder.Shared.CompressionFormat.Bc3 : BCnEncoder.Shared.CompressionFormat.Bc2);
                var c = dec.DecodeRaw(dst[da..(da + n * 8)], bw, bh, BCnEncoder.Shared.CompressionFormat.Bc1WithAlpha);
                for (int i = 0; i < a.Length; i++)
                    if (a[i].r != c[i].r || a[i].g != c[i].g || a[i].b != c[i].b || a[i].a != c[i].a) { why = $"level {l} decodes differently"; return null; }
                sa += n * 16; da += n * 8;
            }
            return dst;
        }

        static int BlocksWide(Texture t, int l) => Math.Max(1, (Math.Max(1, t.Width >> l) + 3) / 4);
        static int Blocks(Texture t, int l) => BlocksWide(t, l) * Math.Max(1, (Math.Max(1, t.Height >> l) + 3) / 4);

        static bool Opaque3(byte[] b, int s) { for (int i = 0; i < 8; i++) if (b[s + i] != 0xFF) return false; return true; }

        /// <summary>Every one of the 16 alpha indices names a value that is 255 in any decoder: an endpoint that is 255, a
        /// value between two endpoints that are both 255, or the fixed 255 of the six-value mode.</summary>
        static bool Opaque5(byte[] b, int s)
        {
            int a0 = b[s], a1 = b[s + 1];
            ulong bits = 0; for (int i = 0; i < 6; i++) bits |= (ulong)b[s + 2 + i] << (8 * i);
            for (int p = 0; p < 16; p++)
            {
                int k = (int)(bits >> (3 * p)) & 7;
                bool ok = a0 > a1
                    ? k == 0 ? a0 == 255 : k == 1 && a1 == 255
                    : k == 7 || (k == 0 ? a0 == 255 : k == 1 ? a1 == 255 : k != 6 && a0 == 255 && a1 == 255);
                if (!ok) return false;
            }
            return true;
        }
    }
}
