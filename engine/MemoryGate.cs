using CodeWalker.GameFiles;

namespace ArmFit
{
    sealed class MemoryGate
    {
        const long Smallest = 400L << 20, Largest = 2000L << 20, GamePiece = 64L << 20;
        const int ShareOfMemory = 10, ModelFactor = 6, TextureFactor = 14, PauseMs = 1000;
        static readonly long Budget = Math.Clamp(Limit("PUREFX_MEMORY_MB") ?? GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / ShareOfMemory, Smallest, Largest);
        static readonly MemoryGate models = new(), textures = new();
        static long lastClean;
        long used;

        static long? Limit(string name) => long.TryParse(Environment.GetEnvironmentVariable(name), out var mb) ? mb << 20 : null;

        public static Entry Game() => models.Enter(GamePiece);
        public static Entry Model(string path) => models.Enter(Unpacked(path) * ModelFactor);
        public static Entry Texture(string path) => textures.Enter(Unpacked(path) * TextureFactor);

        Entry Enter(long weight)
        {
            lock (this)
            {
                while (used > 0 && used + weight > Budget / 2) Monitor.Wait(this);
                used += weight;
            }
            return new Entry(this, weight);
        }

        static long Unpacked(string path)
        {
            using var r = new BinaryReader(File.OpenRead(path));
            if (r.BaseStream.Length < 16 || r.ReadUInt32() != 0x37435352) return r.BaseStream.Length;
            r.ReadUInt32();
            return (long)RpfResourceFileEntry.GetSizeFromFlags(r.ReadUInt32()) + RpfResourceFileEntry.GetSizeFromFlags(r.ReadUInt32());
        }

        public readonly struct Entry(MemoryGate gate, long weight) : IDisposable
        {
            public void Dispose()
            {
                lock (gate) { gate.used -= weight; Monitor.PulseAll(gate); }
                long now = Environment.TickCount64, last = Interlocked.Read(ref lastClean);
                if (now - last < PauseMs || Environment.WorkingSet < Smallest + Budget || Interlocked.CompareExchange(ref lastClean, now, last) != last) return;
                GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            }
        }
    }
}
