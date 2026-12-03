namespace ArmFit.Pipe
{
    /// <summary>The 16-byte header of a GTA resource file (RSC7 = legacy / Gen8, the kind FiveM legacy builds load).
    /// Memory is what the game reserves: the system and graphics page sizes encoded in the header, which is up to ~1.4x
    /// the raw data (whole pages).</summary>
    public static class Rsc
    {
        public const uint Magic7 = 0x37435352;   // "RSC7"

        static long PageSize(uint f)
        {
            long b = 0x200L << (int)(f & 0xF);
            long n = ((f >> 27) & 1) + ((f >> 26) & 1) * 2 + ((f >> 25) & 1) * 4 + ((f >> 24) & 1) * 8 +
                     ((f >> 17) & 0x7F) * 16 + ((f >> 11) & 0x3F) * 32 + ((f >> 7) & 0xF) * 64 + ((f >> 5) & 3) * 128 + ((f >> 4) & 1) * 256;
            return b * n;
        }

        public static bool IsRsc7(byte[] b) => b.Length >= 16 && BitConverter.ToUInt32(b, 0) == Magic7;
        public static int Version(byte[] b) => b.Length >= 8 ? BitConverter.ToInt32(b, 4) : -1;

        /// <summary>System + graphics memory in bytes (0 when not an RSC7 file).</summary>
        public static long Memory(byte[] b) => IsRsc7(b) ? PageSize(BitConverter.ToUInt32(b, 8)) + PageSize(BitConverter.ToUInt32(b, 12)) : 0;

        public static (bool rsc7, long sys, long gfx) Header(string path)
        {
            var h = new byte[16];
            using (var s = File.OpenRead(path)) if (s.Read(h, 0, 16) < 16) return (false, 0, 0);
            if (!IsRsc7(h)) return (false, 0, 0);
            return (true, PageSize(BitConverter.ToUInt32(h, 8)), PageSize(BitConverter.ToUInt32(h, 12)));
        }
    }
}
