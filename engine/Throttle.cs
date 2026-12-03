using System.Diagnostics;

namespace ArmFit
{
    /// Keeps the machine usable. One setting, the load (0.05 .. 1, default 0.7), limits the whole engine:
    ///  - cores: the process (and every child process it starts) runs on that share of the cores;
    ///  - duty: after each unit of work it sleeps so CPU and GPU are busy at most that share of the time;
    ///  - below-normal priority, so the user's own programs always come first.
    /// Set by ARMFIT_LOAD (ARMFIT_DUTY is the older name) or by the pipeline config ("load"); child processes inherit it.
    static class Throttle
    {
        public static double Load { get; private set; } = Parse(Environment.GetEnvironmentVariable("ARMFIT_LOAD") ?? Environment.GetEnvironmentVariable("ARMFIT_DUTY")) ?? 0.7;
        static readonly Stopwatch sw = Stopwatch.StartNew();
        /// Worker threads for parallel loops.
        public static int Workers => Math.Max(1, (int)Math.Floor(Environment.ProcessorCount * Load));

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
            if (print) Console.WriteLine($"throttle: load {Load:P0}, below-normal priority, {Workers} of {Environment.ProcessorCount} cores");
        }

        /// Call between work units: sleeps so that busy time / total time stays at Load.
        public static void Pace()
        {
            double busy = sw.Elapsed.TotalMilliseconds;
            if (Load < 1) Thread.Sleep((int)Math.Min(5000, busy * (1 - Load) / Load));
            sw.Restart();
        }
    }
}
