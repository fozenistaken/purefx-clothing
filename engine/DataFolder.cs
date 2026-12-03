namespace ArmFit
{
    static class DataFolder
    {
        public static string Of(string name) => System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "data", name));

        public static string CalmPoses(char gender) => Of(gender == 'm' ? "poses_m_calm.json" : "poses_f.json");

        public static readonly string DebugDir = Environment.GetEnvironmentVariable("PUREFX_DEBUG");
    }
}
