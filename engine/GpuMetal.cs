using System.Runtime.InteropServices;
using System.Text;

namespace ArmFit
{
    /// Metal backend for macOS: rendering and scoring run on the Apple GPU through lib/*Metal.dylib
    /// Used whenever the CPU backend would be, unless ARMFIT_METAL=0 or the library is
    /// missing. The CPU code stays as the reference; the "mtlcheck" command compares the two.
    sealed partial class Gpu
    {
        public static bool DisableMetal = Environment.GetEnvironmentVariable("ARMFIT_METAL") == "0";
        IntPtr mh;
        public bool Mtl => mh != IntPtr.Zero;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr DCreate(int tw, int th, int cols, int tiles, int nViews, float[] views, float x0, float y0, float winW, float winH, int ccw);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DName(IntPtr h, byte[] buf, int len);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DSetPoses(IntPtr h, int n, int nb, float[] m);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DInit(IntPtr h, int n);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DRender(IntPtr h, float[] P, byte[] I, byte[] W, int nv, int[] tri, int nt, int slice, [In, Out] float[] outD, [In, Out] uint[] outId);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DScore(IntPtr h, int judge, int K, int modes, float tau, float eps, float dent, [In, Out] uint[] outp, int outLen);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DTile(IntPtr h, int which, [In, Out] uint[] outp);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DDestroy(IntPtr h);

        static IntPtr lib = IntPtr.Zero; static bool libTried;
        static DCreate mCreate; static DName mName; static DSetPoses mSetPoses; static DInit mInit; static DRender mRender; static DScore mScore; static DTile mTile; static DDestroy mDestroy;

        static string MetalLib()
        {
            var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "lib"));
            return (Directory.Exists(dir) ? Directory.GetFiles(dir, "*Metal.dylib").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault() : null) ?? Path.Combine(dir, "libMetal.dylib");
        }

        static bool LoadLib()
        {
            if (libTried) return lib != IntPtr.Zero;
            libTried = true;
            if (!OperatingSystem.IsMacOS()) return false;
            var path = Environment.GetEnvironmentVariable("ARMFIT_METALLIB") ?? MetalLib();
            if (!NativeLibrary.TryLoad(path, out lib)) { Console.WriteLine($"Metal library not found at {path}; using the CPU backend"); return false; }
            T F<T>(string n) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(lib, n));
            mCreate = F<DCreate>("mg_create"); mName = F<DName>("mg_name"); mSetPoses = F<DSetPoses>("mg_set_poses"); mInit = F<DInit>("mg_init_layers");
            mRender = F<DRender>("mg_render"); mScore = F<DScore>("mg_score"); mTile = F<DTile>("mg_tile"); mDestroy = F<DDestroy>("mg_destroy");
            return true;
        }

        bool MtlCreate()
        {
            if (DisableMetal || !LoadLib()) return false;
            var v = new float[Views.Length * 9];
            for (int i = 0; i < Views.Length; i++)
            {
                var w = Views[i];
                v[i * 9] = w.Right.X; v[i * 9 + 1] = w.Right.Y; v[i * 9 + 2] = w.Right.Z;
                v[i * 9 + 3] = w.Up.X; v[i * 9 + 4] = w.Up.Y; v[i * 9 + 5] = w.Up.Z;
                v[i * 9 + 6] = w.Fwd.X; v[i * 9 + 7] = w.Fwd.Y; v[i * 9 + 8] = w.Fwd.Z;
            }
            mh = mCreate(TileW, TileH, Cols, Views.Length * PoseCount, Views.Length, v, WinX0, WinY0, TileW * PixelSize, TileH * PixelSize, FrontCCW ? 1 : 0);
            if (mh == IntPtr.Zero) return false;
            var buf = new byte[128]; mName(mh, buf, buf.Length);
            Console.WriteLine($"Metal backend ({Encoding.UTF8.GetString(buf).TrimEnd('\0')})  atlas {AtlasW}x{AtlasH}, tile {TileW}x{TileH}");
            return true;
        }

        void MtlSetPoses(IList<Pose> poses)
        {
            int nb = poses[0].Skin.Length; var m = new float[poses.Count * nb * 16];
            for (int p = 0; p < poses.Count; p++) for (int b = 0; b < nb; b++) Array.Copy(poses[p].Skin[b].ToArray(), 0, m, (p * nb + b) * 16, 16);
            mSetPoses(mh, poses.Count, nb, m);
        }

        (float[] depth, uint[] tri) MtlRender(SkinMesh m, bool ids, int slice, bool readBack)
        {
            float[] d = readBack ? new float[AtlasW * AtlasH] : null; uint[] t = ids ? new uint[AtlasW * AtlasH] : null;
            bool has = m != null && m.TriCount > 0;
            mRender(mh, has ? m.P : null, has ? m.I : null, has ? m.W : null, has ? m.VertexCount : 0, has ? m.Tri : null, has ? m.TriCount : 0, slice, d, t);
            if (readBack && !has) Array.Fill(d, INF);
            return (d, t);
        }

        void MtlInitLayers(int slices) => mInit(mh, slices);

        uint[] MtlScore(bool judge, float tau, float eps, float dent)
        {
            var outp = new uint[Modes * (K + 1) * Views.Length * PoseCount * 3];
            mScore(mh, judge ? 1 : 0, K, Modes, tau, eps, dent, outp, outp.Length);
            return outp;
        }

        uint[] MtlTile(int which) { var o = new uint[Views.Length * PoseCount]; mTile(mh, which, o); return o; }

        void MtlDispose() { if (mh != IntPtr.Zero) { mDestroy(mh); mh = IntPtr.Zero; } }
    }
}
