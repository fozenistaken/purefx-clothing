using System.Runtime.InteropServices;
using System.Text.Json;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;

namespace ArmFit
{
    static class SysCheck
    {
        public static void Run()
        {
            var problems = new List<string>();
            var version = Environment.OSVersion.Version;
            bool windows = OperatingSystem.IsWindows();
            string os = windows ? $"Windows {(version.Build >= 22000 ? 11 : 10)} {version.Build}" : RuntimeInformation.OSDescription;
            bool x64 = RuntimeInformation.OSArchitecture == Architecture.X64;
            if (!windows || version.Major < 10) problems.Add("PureFX needs Windows 10 or newer.");
            if (!x64) problems.Add("PureFX needs a 64-bit processor (x64).");

            var (d3d11, featureLevel, gpu) = windows ? Direct3D() : (false, "", "");
            if (!d3d11) problems.Add("This PC's graphics card does not support DirectX 11, which PureFX needs to render clothing.");

            var freeGB = new SortedDictionary<string, long>();
            foreach (var drive in DriveInfo.GetDrives())
                if (drive.IsReady && drive.DriveType is DriveType.Fixed or DriveType.Removable)
                    freeGB[drive.Name.TrimEnd('\\', '/', ':')] = drive.AvailableFreeSpace / (1L << 30);

            Console.WriteLine(JsonSerializer.Serialize(new { ok = problems.Count == 0, os, x64, gpu, d3d11, featureLevel, freeGB, problems }));
        }

        static (bool ok, string featureLevel, string gpu) Direct3D()
        {
            foreach (var levels in new[] { new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 }, new[] { FeatureLevel.Level_11_0 } })
            {
                try
                {
                    using var device = new Device(DriverType.Hardware, DeviceCreationFlags.None, levels);
                    using var dxgi = device.QueryInterface<SharpDX.DXGI.Device>();
                    return (true, device.FeatureLevel.ToString().Replace("Level_", ""), dxgi.Adapter.Description.Description);
                }
                catch (Exception) { }
            }
            return (false, "", FirstAdapterName());
        }

        static string FirstAdapterName()
        {
            try { return new SharpDX.DXGI.Factory1().GetAdapter1(0).Description1.Description; }
            catch (Exception) { return ""; }
        }
    }
}
