namespace ArmFit
{
    static class Pause
    {
        static readonly string file = Environment.GetEnvironmentVariable("ARMFIT_PAUSE");
        static readonly object gate = new();
        static int waiting;

        public static void Point()
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
            lock (gate) if (waiting++ == 0) Console.WriteLine("paused");
            while (File.Exists(file)) Thread.Sleep(500);
            lock (gate) if (--waiting == 0) Console.WriteLine("resumed");
        }
    }
}
