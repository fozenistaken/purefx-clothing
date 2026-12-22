using System.Diagnostics;

namespace ArmFit
{
    /// Keeps the machine usable. One setting, the load (0.05 .. 1, default 0.7), limits the whole engine:
    ///  - cores: the process (and every child process it starts) runs on that share of the machine's cores;
    ///  - duty (Pace): work that the core share does not limit, such as GPU rendering, sleeps after each unit so it is
    ///    busy at most that share of the time;
    ///  - below-normal priority, so the user's own programs always come first.
    /// Set by ARMFIT_LOAD (ARMFIT_DUTY is the older name) or by the pipeline config ("load"); child processes inherit it.
    static class Throttle
    {
        public static double Load { get; private set; } = Parse(Environment.GetEnvironmentVariable("ARMFIT_LOAD") ?? Environment.GetEnvironmentVariable("ARMFIT_DUTY")) ?? 0.7;
        static readonly Stopwatch sw = Stopwatch.StartNew();

        /// The machine's logical cores. A child process starts on its parent's share of the cores only, so ARMFIT_CORES
        /// passes the machine's count on and every process takes its share of the whole machine.
        public static readonly int Cores = MachineCores();

        /// Worker threads for parallel loops.
        public static int Workers => Math.Max(1, (int)Math.Floor(Cores * Load));

        static int MachineCores()
        {
            if (!(int.TryParse(Environment.GetEnvironmentVariable("ARMFIT_CORES"), out var n) && n > 0))
            {
                n = Environment.ProcessorCount;
                Environment.SetEnvironmentVariable("ARMFIT_CORES", n.ToString());
            }
            return n;
        }

        static double? Parse(string s) => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? Math.Clamp(d, 0.05, 1) : null;

        public static void Init() => Apply(true);

        /// Changes the load at run time (pipeline config); child processes started afterwards get the same limit.
        public static void Set(double load)
        {
            Load = Math.Clamp(load, 0.05, 1);
            Environment.SetEnvironmentVariable("ARMFIT_LOAD", Load.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Apply(false);
        }

        static void Apply(bool print)
        {
            var p = Process.GetCurrentProcess();
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            try { p.ProcessorAffinity = (IntPtr)((1L << Workers) - 1); } catch { }   // Windows and Linux; macOS has no affinity (duty and threads still apply)
            // macOS has no affinity, and Parallel.For without a limit uses every core: that overloads the machine. Capping the thread pool keeps every parallel loop of this process to `Workers` threads.
            ThreadPool.GetMaxThreads(out _, out int io);
            ThreadPool.SetMinThreads(1, 1);
            ThreadPool.SetMaxThreads(Math.Max(2, Workers), Math.Max(2, io));
            if (print) Console.WriteLine($"throttle: load {Load * 100:F0}%, below-normal priority, {Workers} of {Cores} cores");
        }

        /// Call between units of work the core share does not limit (GPU rendering): sleeps so that busy time / total
        /// time stays at Load. CPU work needs no call: it already runs on the load's share of the cores.
        public static void Pace()
        {
            double busy = sw.Elapsed.TotalMilliseconds;
            if (Load < 1) Thread.Sleep((int)Math.Min(5000, busy * (1 - Load) / Load));
            Pause.Point();
            sw.Restart();
        }
    }
}
