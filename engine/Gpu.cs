using SharpDX;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using System.Runtime.InteropServices;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;

namespace ArmFit
{
    /// Orthographic camera: looks along Fwd, image x = Right, image y = Up. Window in metres, centred on Center.
    struct View
    {
        public Vector3 Right, Up, Fwd;
        public string Name;
        public static View Around(float azimuthDeg, float elevationDeg, string name)
        {
            // Ped faces -Y. Azimuth 0 = camera in front of the ped looking at its chest (+Y direction).
            float az = MathUtil.DegreesToRadians(azimuthDeg), el = MathUtil.DegreesToRadians(elevationDeg);
            var camPos = new Vector3((float)(Math.Sin(az) * Math.Cos(el)), (float)(-Math.Cos(az) * Math.Cos(el)), (float)Math.Sin(el));
            var fwd = -Vector3.Normalize(camPos);
            var right = Vector3.Normalize(Vector3.Cross(fwd, Vector3.UnitZ));
            if (right.LengthSquared() < 1e-6) right = Vector3.UnitX;
            var up = Vector3.Cross(right, fwd);
            return new View { Right = right, Up = up, Fwd = fwd, Name = name };
        }
    }

    /// Renders skinned meshes into a depth atlas (one tile per pose x view). Depth = distance along view direction, metres.
    /// Empty pixels = +inf. Back faces culled (GTA ped shaders are single sided).
    sealed partial class Gpu : IDisposable
    {
        public readonly int TileW, TileH, Cols, Rows;
        public readonly float PixelSize, WinX0, WinY0;
        public int AtlasW => TileW * Cols;
        public int AtlasH => TileH * Rows;
        /// Largest texture side of Direct3D 11 and Metal: more tiles go into more columns.
        const int MaxSide = 16384;
        public readonly View[] Views;
        public readonly int PoseCount;

        Device dev; DeviceContext ctx;
        Texture2D rt, ds, staging; RenderTargetView rtv; DepthStencilView dsv;
        VertexShader vs; PixelShader ps; InputLayout layout; Buffer cb, boneBuf; ShaderResourceView boneSrv;
        RasterizerState rsBack, rsNone;

        [StructLayout(LayoutKind.Sequential)]
        struct CB { public Vector4 Right, Up, Fwd, Win; public int BoneOffset, p0, p1, p2; }

        const string Hlsl = @"
cbuffer C : register(b0) { float4 gRight; float4 gUp; float4 gFwd; float4 gWin; int gBoneOffset; int3 pad; };
StructuredBuffer<float4x4> gBones : register(t0);
struct VIn { float3 pos : POSITION; uint4 idx : BLENDINDICES; float4 w : BLENDWEIGHT; };
struct VOut { float4 pos : SV_Position; float depth : DEPTH; };
VOut VS(VIn i) {
    float4 p = float4(i.pos, 1);
    float3 s = mul(p, gBones[gBoneOffset + i.idx.x]).xyz * i.w.x + mul(p, gBones[gBoneOffset + i.idx.y]).xyz * i.w.y
             + mul(p, gBones[gBoneOffset + i.idx.z]).xyz * i.w.z + mul(p, gBones[gBoneOffset + i.idx.w]).xyz * i.w.w;
    float sw = i.w.x + i.w.y + i.w.z + i.w.w; s /= max(sw, 1e-4);
    float x = dot(s, gRight.xyz), y = dot(s, gUp.xyz), d = dot(s, gFwd.xyz);
    VOut o;
    o.pos = float4((x - gWin.x) / gWin.z * 2 - 1, (y - gWin.y) / gWin.w * 2 - 1, saturate(d * 0.2 + 0.5), 1);
    o.depth = d;
    return o;
}
float PS(VOut i) : SV_Target { return i.depth; }
uint PSID(VOut i, uint prim : SV_PrimitiveID) : SV_Target { return prim + 1; }
";

        public Gpu(View[] views, int poseCount, float pixelSize, float winX0, float winY0, float winW, float winH, int cols)
        {
            Views = views; PoseCount = poseCount; PixelSize = pixelSize; WinX0 = winX0; WinY0 = winY0;
            TileW = (int)Math.Round(winW / pixelSize); TileH = (int)Math.Round(winH / pixelSize);
            int tiles = views.Length * poseCount, maxRows = MaxSide / TileH;
            Cols = Math.Min(Math.Max(cols, (tiles + maxRows - 1) / maxRows), tiles); Rows = (tiles + Cols - 1) / Cols;
            if (AtlasW > MaxSide) throw new InvalidOperationException($"{tiles} tiles of {TileW}x{TileH} px do not fit a {MaxSide} px texture");
            if (Cpu) { if (!MtlCreate()) Console.WriteLine($"CPU backend ({Environment.ProcessorCount} threads)  atlas {AtlasW}x{AtlasH}, tile {TileW}x{TileH}"); return; }

            dev = new Device(DriverType.Hardware, DeviceCreationFlags.None, FeatureLevel.Level_11_0);
            ctx = dev.ImmediateContext;
            // lowest GPU scheduling priority, so games and the desktop go first
            // -7 starved the work completely whenever an overlay or browser rendered constantly; the duty cycle and
            // small dispatches keep the desktop responsive instead. ARMFIT_GPUPRIO overrides (-7..7).
            int prio = int.TryParse(Environment.GetEnvironmentVariable("ARMFIT_GPUPRIO"), out var pr) ? pr : 0;
            try { using var dxgi = dev.QueryInterface<SharpDX.DXGI.Device>(); dxgi.GPUThreadPriority = prio; } catch { }
            Console.WriteLine("GPU: " + new Factory1().GetAdapter1(0).Description1.Description + $"  atlas {AtlasW}x{AtlasH}, tile {TileW}x{TileH}");

            rt = new Texture2D(dev, new Texture2DDescription { Width = AtlasW, Height = AtlasH, MipLevels = 1, ArraySize = 1, Format = Format.R32_Float, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget });
            staging = new Texture2D(dev, new Texture2DDescription { Width = AtlasW, Height = AtlasH, MipLevels = 1, ArraySize = 1, Format = Format.R32_Float, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Staging, CpuAccessFlags = CpuAccessFlags.Read });
            ds = new Texture2D(dev, new Texture2DDescription { Width = AtlasW, Height = AtlasH, MipLevels = 1, ArraySize = 1, Format = Format.D32_Float, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.DepthStencil });
            rtv = new RenderTargetView(dev, rt); dsv = new DepthStencilView(dev, ds);

            using (var vsb = ShaderBytecode.Compile(Hlsl, "VS", "vs_5_0"))
            {
                vs = new VertexShader(dev, vsb);
                layout = new InputLayout(dev, vsb, new[] {
                    new InputElement("POSITION", 0, Format.R32G32B32_Float, 0, 0),
                    new InputElement("BLENDINDICES", 0, Format.R8G8B8A8_UInt, 0, 1),
                    new InputElement("BLENDWEIGHT", 0, Format.R8G8B8A8_UNorm, 0, 2) });
            }
            using (var psb = ShaderBytecode.Compile(Hlsl, "PS", "ps_5_0")) ps = new PixelShader(dev, psb);
            cb = new Buffer(dev, Utilities.SizeOf<CB>(), ResourceUsage.Default, BindFlags.ConstantBuffer, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
            rsBack = new RasterizerState(dev, new RasterizerStateDescription { FillMode = FillMode.Solid, CullMode = CullMode.Back, IsFrontCounterClockwise = FrontCCW, IsDepthClipEnabled = true });
            rsNone = new RasterizerState(dev, new RasterizerStateDescription { FillMode = FillMode.Solid, CullMode = CullMode.None, IsDepthClipEnabled = true });
        }

        // GTA ped meshes: front faces are counter-clockwise here (checked visually: front-only undershirt panels show from the front).
        public bool UseOldKernel;
        public static bool FrontCCW = Environment.GetEnvironmentVariable("ARMFIT_CW") != "1";
        public bool Cull = true;

        public void SetPoses(IList<Pose> poses)
        {
            if (Cpu) { CpuSetPoses(poses); return; }
            if (poses.Count != PoseCount) throw new ArgumentException("pose count");
            int nb = poses[0].Skin.Length;
            var data = new Matrix[poses.Count * nb];
            for (int p = 0; p < poses.Count; p++) for (int b = 0; b < nb; b++) { var m = poses[p].Skin[b]; m.Transpose(); data[p * nb + b] = m; }
            boneSrv?.Dispose(); boneBuf?.Dispose();
            boneBuf = Buffer.Create(dev, BindFlags.ShaderResource, data, 0, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, Utilities.SizeOf<Matrix>());
            boneSrv = new ShaderResourceView(dev, boneBuf);
            bonesPerPose = nb;
        }
        int bonesPerPose;

        public (int x, int y) TileOrigin(int pose, int view) { int t = pose * Views.Length + view; return ((t % Cols) * TileW, (t / Cols) * TileH); }

        /// Renders a mesh in every pose and view; returns the atlas depth (row-major AtlasW x AtlasH).
        PixelShader psId; Texture2D rtId, stagingId; RenderTargetView rtvId;

        /// Renders the mesh and returns, per atlas pixel, its depth and the front-most triangle index + 1 (0 = empty).
        public (float[] depth, uint[] tri) RenderWithIds(SkinMesh m)
        {
            if (Cpu) return CpuRender(m, true);
            var depth = Render(m);
            if (psId == null)
            {
                using (var psb = ShaderBytecode.Compile(Hlsl, "PSID", "ps_5_0")) psId = new PixelShader(dev, psb);
                rtId = new Texture2D(dev, new Texture2DDescription { Width = AtlasW, Height = AtlasH, MipLevels = 1, ArraySize = 1, Format = Format.R32_UInt, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget });
                stagingId = new Texture2D(dev, new Texture2DDescription { Width = AtlasW, Height = AtlasH, MipLevels = 1, ArraySize = 1, Format = Format.R32_UInt, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Staging, CpuAccessFlags = CpuAccessFlags.Read });
                rtvId = new RenderTargetView(dev, rtId);
            }
            var keepRtv = rtv; var keepPs = ps;
            rtv = rtvId; ps = psId; clearTo = 0;
            Draw(m);
            rtv = keepRtv; ps = keepPs; clearTo = float.PositiveInfinity;
            ctx.CopyResource(rtId, stagingId);
            var box = ctx.MapSubresource(stagingId, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
            var raw = new int[AtlasW * AtlasH];
            for (int y = 0; y < AtlasH; y++) Marshal.Copy(box.DataPointer + y * box.RowPitch, raw, y * AtlasW, AtlasW);
            ctx.UnmapSubresource(stagingId, 0);
            var ids = new uint[raw.Length]; System.Buffer.BlockCopy(raw, 0, ids, 0, raw.Length * sizeof(int));
            return (depth, ids);
        }
        float clearTo = float.PositiveInfinity;

        public float[] Render(SkinMesh m)
        {
            if (Cpu) return CpuRender(m, false).depth;
            Draw(m);
            ctx.CopyResource(rt, staging);
            var box = ctx.MapSubresource(staging, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
            // one 32-bit float per pixel; each row of the staging copy is RowPitch bytes long
            var outp = new float[AtlasW * AtlasH];
            for (int y = 0; y < AtlasH; y++) Marshal.Copy(box.DataPointer + y * box.RowPitch, outp, y * AtlasW, AtlasW);
            ctx.UnmapSubresource(staging, 0);
            return outp;
        }

        void Draw(SkinMesh m)
        {
            ctx.ClearRenderTargetView(rtv, new SharpDX.Mathematics.Interop.RawColor4(clearTo, 0, 0, 0));
            ctx.ClearDepthStencilView(dsv, DepthStencilClearFlags.Depth, 1f, 0);
            if (m != null && m.TriCount > 0)
            {
                using var vbP = Buffer.Create(dev, BindFlags.VertexBuffer, m.P);
                using var vbI = Buffer.Create(dev, BindFlags.VertexBuffer, m.I);
                using var vbW = Buffer.Create(dev, BindFlags.VertexBuffer, m.W);
                using var ib = Buffer.Create(dev, BindFlags.IndexBuffer, m.Tri);
                ctx.InputAssembler.InputLayout = layout;
                ctx.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList;
                ctx.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(vbP, 12, 0), new VertexBufferBinding(vbI, 4, 0), new VertexBufferBinding(vbW, 4, 0));
                ctx.InputAssembler.SetIndexBuffer(ib, Format.R32_UInt, 0);
                ctx.VertexShader.Set(vs); ctx.VertexShader.SetConstantBuffer(0, cb); ctx.VertexShader.SetShaderResource(0, boneSrv);
                ctx.PixelShader.Set(ps);
                ctx.Rasterizer.State = Cull ? rsBack : rsNone;
                ctx.OutputMerger.SetTargets(dsv, rtv);
                float winW = TileW * PixelSize, winH = TileH * PixelSize;
                for (int p = 0; p < PoseCount; p++)
                for (int v = 0; v < Views.Length; v++)
                {
                    var (ox, oy) = TileOrigin(p, v);
                    ctx.Rasterizer.SetViewport(new Viewport(ox, oy, TileW, TileH, 0, 1));
                    var c = new CB { Right = new Vector4(Views[v].Right, 0), Up = new Vector4(Views[v].Up, 0), Fwd = new Vector4(Views[v].Fwd, 0), Win = new Vector4(WinX0, WinY0, winW, winH), BoneOffset = p * bonesPerPose };
                    ctx.UpdateSubresource(ref c, cb);
                    ctx.DrawIndexed(m.Tri.Length, 0, 0);
                }
            }
        }

        // ---------- layer array + compute scoring ----------
        Texture2D layers; ShaderResourceView layersSrv; ComputeShader cs; Buffer cnt, cntStage, ccb; UnorderedAccessView cntUav;
        public int Slices;
        public const int SB = 0, SCtx = 1, STop = 2, SUForced = 3, SUTee = 4, SUSleeve = 5, SChest = 6, SArm0 = 7;
        public const int Modes = 4; // 0 top alone, 1 top + forced undershirt, 2 top + plain tee, 3 top + sleeved shirt

        [StructLayout(LayoutKind.Sequential)]
        struct CCB { public int K, TileW, TileH, Cols, Tiles, AtlasW, AtlasH, Slice; public float Tau, Eps, Dent, pad2; }

        const string Cs = @"
Texture2DArray<float> L : register(t0);
RWStructuredBuffer<uint> C : register(u0);
cbuffer P : register(b0) { int K; int TileW; int TileH; int Cols; int Tiles; int AtlasW; int AtlasH; int Slice; float Tau; float Eps; float Dent; float pad2; };
static const float INF = 1e30;
float U(int2 p, int mode) { return mode == 0 ? INF : L.Load(int4(p, 2 + mode, 0)); }
// metric 0 = hole, 1 = poke, 2 = arm visible, for arm k (k == K means reference body skin visible)
bool Px(int2 p, int mode, int k, int metric) {
    float b = L.Load(int4(p, 0, 0)), c = L.Load(int4(p, 1, 0)), t = L.Load(int4(p, 2, 0));
    float tm = min(t, U(p, mode));
    float occ = min(tm, c);
    if (k == K) return metric == 0 && b < occ;            // reference skin pixel
    float a = L.Load(int4(p, 7 + k, 0));
    if (metric == 0) { float r = min(b, occ); return b < occ && min(a, occ) > r + Tau; }
    if (metric == 1) return tm < INF && a < tm - Eps && a > tm - 0.02 && a < c;   // arm just outside the cloth surface
    return a < occ;
}
[numthreads(64, 1, 1)]
void CS(uint3 id : SV_DispatchThreadID) {
    // thread = one tile-row strip for one (mode, arm)
    int strips = AtlasH * Cols;
    if ((int)id.x >= strips) return;
    int row = id.x / Cols, col = id.x % Cols;
    int ty = row / TileH, ly = row % TileH;
    int tile = ty * Cols + col;
    if (tile >= Tiles) return;
    int mk = Slice; int mode = mk / (K + 1); int k = mk % (K + 1);
    uint n0 = 0, n1 = 0, n2 = 0;
    int x0 = col * TileW;
    for (int lx = 0; lx < TileW; lx++) {
        int2 p = int2(x0 + lx, row);
        bool interior = lx > 0 && lx < TileW - 1 && ly > 0 && ly < TileH - 1;
        // holes and pokes count only if the 4 neighbours agree (drops 1-pixel seams along silhouettes)
        if (Px(p, mode, k, 0) && interior && Px(p + int2(1,0), mode, k, 0) && Px(p - int2(1,0), mode, k, 0) && Px(p + int2(0,1), mode, k, 0) && Px(p - int2(0,1), mode, k, 0)) n0++;
        if (k < K) {
            if (Px(p, mode, k, 1) && interior && Px(p + int2(1,0), mode, k, 1) && Px(p - int2(1,0), mode, k, 1) && Px(p + int2(0,1), mode, k, 1) && Px(p - int2(0,1), mode, k, 1)) n1++;
            if (Px(p, mode, k, 2)) n2++;
        }
    }
    int b = ((mode * (K + 1) + k) * Tiles + tile) * 3;
    if (n0) InterlockedAdd(C[b], n0);
    if (n1) InterlockedAdd(C[b + 1], n1);
    if (n2) InterlockedAdd(C[b + 2], n2);
}
// ---- fast scoring: pass 1 writes per-pixel bit masks for every arm of one mode (Slice = mode) ----
RWTexture2D<uint2> Mask : register(u1);
[numthreads(8, 8, 1)]
void CSM(uint3 id : SV_DispatchThreadID) {
    if ((int)id.x >= AtlasW || (int)id.y >= AtlasH) return;
    int2 p = int2(id.xy); int mode = Slice;
    float b = L.Load(int4(p, 0, 0)), c = L.Load(int4(p, 1, 0)), t = L.Load(int4(p, 2, 0));
    float tm = min(t, U(p, mode)), occ = min(tm, c), r = min(b, occ);
    bool refB = b < occ;
    uint hole = refB ? (1u << K) : 0u, poke = 0, vis = 0;
    for (int k = 0; k < K; k++) {
        float a = L.Load(int4(p, 7 + k, 0));
        // hole: skin should show here but something deeper shows. With Dent > 0, visible skin that is only recessed
        // (at most Dent behind the full body) is a dent, not a hole.
        bool dentOnly = Dent > 0 && a < occ && a <= r + Dent;
        if (refB && min(a, occ) > r + Tau && !dentOnly) hole |= 1u << k;
        if (tm < INF && a < tm - Eps && a > tm - 0.02 && a < c) poke |= 1u << k;
        if (a < occ) vis |= 1u << k;
    }
    Mask[p] = uint2(hole | (poke << 16), vis);
}
// ---- judge (Slice = 0): per arm k, bits: gap (something deeper than the body surface shows and it is not cloth),
//      poke (skin just outside the cloth), dent (visible skin more than Dent behind the real body surface) ----
[numthreads(8, 8, 1)]
void CSJ(uint3 id : SV_DispatchThreadID) {
    if ((int)id.x >= AtlasW || (int)id.y >= AtlasH) return;
    int2 p = int2(id.xy);
    float b = L.Load(int4(p, 0, 0)), c = L.Load(int4(p, 1, 0)), t = L.Load(int4(p, 2, 0));
    uint gap = 0, poke = 0, dent = 0;
    for (int k = 0; k < K; k++) {
        float a = L.Load(int4(p, 7 + k, 0));
        float f = min(a, min(t, c));
        bool clothFront = t <= a && t <= c && t < INF;
        bool skinFront = a < t && a <= c;
        if (b < INF && f > b + Tau && !clothFront && !(skinFront && a <= b + 0.06)) gap |= 1u << k;
        if (t < INF && a < t - Eps && a > t - 0.02 && a < c) poke |= 1u << k;
        if (skinFront && b < INF && a > b + Dent && a <= b + 0.06) dent |= 1u << k;
    }
    Mask[p] = uint2(gap | (poke << 16), dent);
}
// ---- pass 2: erode holes/pokes (pixel and its 4 neighbours inside the tile), count per tile in group memory ----
groupshared uint G[4 * 3 * 16];
[numthreads(16, 16, 1)]
void CSE(uint3 id : SV_DispatchThreadID, uint3 gid : SV_GroupID, uint gi : SV_GroupIndex) {
    for (uint i = gi; i < 192; i += 256) G[i] = 0;
    GroupMemoryBarrierWithGroupSync();
    int2 p = int2(id.xy);
    int2 g0 = int2(gid.xy) * 16;
    int tbx = g0.x / TileW, tby = g0.y / TileH;
    if (p.x < AtlasW && p.y < AtlasH) {
        int tx = p.x / TileW, ty = p.y / TileH, lx = p.x % TileW, ly = p.y % TileH;
        int slot = (tx - tbx) + 2 * (ty - tby);
        uint2 m = Mask[p];
        uint e = 0;
        if (lx > 0 && ly > 0 && lx < TileW - 1 && ly < TileH - 1)
            e = m.x & Mask[p + int2(1, 0)].x & Mask[p - int2(1, 0)].x & Mask[p + int2(0, 1)].x & Mask[p - int2(0, 1)].x;
        uint hole = e & 0xFFFF, poke = e >> 16, vis = m.y;
        for (int k = 0; k <= K; k++) {
            if (hole & (1u << k)) InterlockedAdd(G[(slot * 3 + 0) * 16 + k], 1);
            if (poke & (1u << k)) InterlockedAdd(G[(slot * 3 + 1) * 16 + k], 1);
            if (vis & (1u << k)) InterlockedAdd(G[(slot * 3 + 2) * 16 + k], 1);
        }
    }
    GroupMemoryBarrierWithGroupSync();
    if (gi < 192) {
        uint n = G[gi];
        if (n) {
            int k = gi % 16, metric = (gi / 16) % 3, slot = gi / 48;
            int tx = tbx + (slot & 1), ty = tby + (slot >> 1);
            int tile = ty * Cols + tx;
            if (k <= K && tx < Cols && tile < Tiles) InterlockedAdd(C[((Slice * (K + 1) + k) * Tiles + tile) * 3 + metric], n);
        }
    }
}
// ---- fast per-pixel tile counters for the undershirt and chest checks (Slice: 0 = undershirt poke, 1 = chest) ----
bool UPokeAt(int2 p) {
    float t = L.Load(int4(p, 2, 0)), u = L.Load(int4(p, 4, 0)), c = L.Load(int4(p, 1, 0)), b = L.Load(int4(p, 0, 0));
    return t < INF && t < b && u < t - Eps && u > t - 0.02 && u < c;
}
groupshared uint G4[4];
[numthreads(16, 16, 1)]
void CST(uint3 id : SV_DispatchThreadID, uint3 gid : SV_GroupID, uint gi : SV_GroupIndex) {
    if (gi < 4) G4[gi] = 0;
    GroupMemoryBarrierWithGroupSync();
    int2 p = int2(id.xy); int2 g0 = int2(gid.xy) * 16;
    int tbx = g0.x / TileW, tby = g0.y / TileH;
    if (p.x < AtlasW && p.y < AtlasH) {
        int tx = p.x / TileW, ty = p.y / TileH, lx = p.x % TileW, ly = p.y % TileH;
        bool hit;
        if (Slice == 0) hit = lx > 0 && ly > 0 && lx < TileW - 1 && ly < TileH - 1 && UPokeAt(p) && UPokeAt(p + int2(1,0)) && UPokeAt(p - int2(1,0)) && UPokeAt(p + int2(0,1)) && UPokeAt(p - int2(0,1));
        else { float ch = L.Load(int4(p, 6, 0)), b = L.Load(int4(p, 0, 0)), t = L.Load(int4(p, 2, 0)), c = L.Load(int4(p, 1, 0)); hit = ch < INF && ch <= b + 0.001 && ch < t && ch < c; }
        if (hit) InterlockedAdd(G4[(tx - tbx) + 2 * (ty - tby)], 1);
    }
    GroupMemoryBarrierWithGroupSync();
    if (gi < 4 && G4[gi]) {
        int tx = tbx + (gi & 1), ty = tby + (gi >> 1), tile = ty * Cols + tx;
        if (tx < Cols && tile < Tiles) InterlockedAdd(C[tile], G4[gi]);
    }
}
// judge counting: like CSE, but the dent bits (m.y) are eroded too
[numthreads(16, 16, 1)]
void CSE2(uint3 id : SV_DispatchThreadID, uint3 gid : SV_GroupID, uint gi : SV_GroupIndex) {
    for (uint i = gi; i < 192; i += 256) G[i] = 0;
    GroupMemoryBarrierWithGroupSync();
    int2 p = int2(id.xy); int2 g0 = int2(gid.xy) * 16;
    int tbx = g0.x / TileW, tby = g0.y / TileH;
    if (p.x < AtlasW && p.y < AtlasH) {
        int tx = p.x / TileW, ty = p.y / TileH, lx = p.x % TileW, ly = p.y % TileH;
        int slot = (tx - tbx) + 2 * (ty - tby);
        if (lx > 0 && ly > 0 && lx < TileW - 1 && ly < TileH - 1) {
            uint2 m = Mask[p] & Mask[p + int2(1, 0)] & Mask[p - int2(1, 0)] & Mask[p + int2(0, 1)] & Mask[p - int2(0, 1)];
            uint gap = m.x & 0xFFFF, poke = m.x >> 16, dent = m.y;
            for (int k = 0; k < K; k++) {
                if (gap & (1u << k)) InterlockedAdd(G[(slot * 3 + 0) * 16 + k], 1);
                if (poke & (1u << k)) InterlockedAdd(G[(slot * 3 + 1) * 16 + k], 1);
                if (dent & (1u << k)) InterlockedAdd(G[(slot * 3 + 2) * 16 + k], 1);
            }
        }
    }
    GroupMemoryBarrierWithGroupSync();
    if (gi < 192) {
        uint n = G[gi];
        if (n) {
            int k = gi % 16, metric = (gi / 16) % 3, slot = gi / 48;
            int tx = tbx + (slot & 1), ty = tby + (slot >> 1), tile = ty * Cols + tx;
            if (k < K && tx < Cols && tile < Tiles) InterlockedAdd(C[((0 * (K + 1) + k) * Tiles + tile) * 3 + metric], n);
        }
    }
}
// undershirt (slice 4) showing just outside the top (slice 2): the undershirt pokes through the top. One count per tile.
// chest skin (slice 6: the bare body's upper-torso triangles) visible with the top worn alone
[numthreads(64, 1, 1)]
void CSC(uint3 id : SV_DispatchThreadID) {
    int strips = AtlasH * Cols;
    if ((int)id.x >= strips) return;
    int row = id.x / Cols, col = id.x % Cols;
    int ty = row / TileH; int tile = ty * Cols + col;
    if (tile >= Tiles) return;
    uint n = 0; int x0 = col * TileW;
    for (int lx = 0; lx < TileW; lx++) {
        int2 p = int2(x0 + lx, row);
        float ch = L.Load(int4(p, 6, 0)), b = L.Load(int4(p, 0, 0)), t = L.Load(int4(p, 2, 0)), c = L.Load(int4(p, 1, 0));
        if (ch < INF && ch <= b + 0.001 && ch < t && ch < c) n++;
    }
    if (n) InterlockedAdd(C[tile], n);
}
// Only where the top covers the body (top in front of the bare body): inside an opening a visible undershirt is intended.
bool UPoke(int2 p) {
    float t = L.Load(int4(p, 2, 0)), u = L.Load(int4(p, 4, 0)), c = L.Load(int4(p, 1, 0)), b = L.Load(int4(p, 0, 0));
    return t < INF && t < b && u < t - Eps && u > t - 0.02 && u < c;
}
[numthreads(64, 1, 1)]
void CSU(uint3 id : SV_DispatchThreadID) {
    int strips = AtlasH * Cols;
    if ((int)id.x >= strips) return;
    int row = id.x / Cols, col = id.x % Cols;
    int ty = row / TileH, ly = row % TileH;
    int tile = ty * Cols + col;
    if (tile >= Tiles) return;
    uint n = 0; int x0 = col * TileW;
    for (int lx = 1; lx < TileW - 1; lx++) {
        int2 p = int2(x0 + lx, row);
        if (ly > 0 && ly < TileH - 1 && UPoke(p) && UPoke(p + int2(1,0)) && UPoke(p - int2(1,0)) && UPoke(p + int2(0,1)) && UPoke(p - int2(0,1))) n++;
    }
    if (n) InterlockedAdd(C[tile], n);
}
";
        ComputeShader csU; Buffer cntU, cntUStage; UnorderedAccessView cntUUav;
        ComputeShader csM, csE; Texture2D maskTex; UnorderedAccessView maskUav;

        ComputeShader csT;
        /// Visible chest-skin pixels per tile with the top worn alone.
        public uint[] ScoreChest() => Cpu ? CpuTile(1) : RunFast(1);

        /// Fast per-pixel tile counter (0 = undershirt poke, 1 = chest skin).
        uint[] RunFast(int which)
        {
            int tiles = Views.Length * PoseCount;
            if (csT == null)
            {
                using (var b = ShaderBytecode.Compile(Cs, "CST", "cs_5_0", ShaderFlags.OptimizationLevel3)) csT = new ComputeShader(dev, b);
                if (cntU == null)
                {
                    cntU = new Buffer(dev, tiles * 4, ResourceUsage.Default, BindFlags.UnorderedAccess, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4);
                    cntUStage = new Buffer(dev, tiles * 4, ResourceUsage.Staging, BindFlags.None, CpuAccessFlags.Read, ResourceOptionFlags.None, 4);
                    cntUUav = new UnorderedAccessView(dev, cntU);
                }
            }
            ctx.ClearUnorderedAccessView(cntUUav, new SharpDX.Mathematics.Interop.RawInt4(0, 0, 0, 0));
            var c = new CCB { K = K, TileW = TileW, TileH = TileH, Cols = Cols, Tiles = tiles, AtlasW = AtlasW, AtlasH = AtlasH, Slice = which, Tau = 0.02f, Eps = 0.002f };
            ctx.UpdateSubresource(ref c, ccb);
            ctx.OutputMerger.SetTargets((DepthStencilView)null, (RenderTargetView)null);
            ctx.ComputeShader.Set(csT); ctx.ComputeShader.SetShaderResource(0, layersSrv); ctx.ComputeShader.SetUnorderedAccessView(0, cntUUav); ctx.ComputeShader.SetConstantBuffer(0, ccb);
            ctx.Dispatch((AtlasW + 15) / 16, (AtlasH + 15) / 16, 1);
            ctx.ComputeShader.SetShaderResource(0, null); ctx.ComputeShader.SetUnorderedAccessView(0, null);
            ctx.CopyResource(cntU, cntUStage);
            var box = ctx.MapSubresource(cntUStage, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
            var outp = new uint[tiles];
            unsafe { fixed (uint* d = outp) System.Buffer.MemoryCopy((void*)box.DataPointer, d, tiles * 4, tiles * 4); }
            ctx.UnmapSubresource(cntUStage, 0);
            return outp;
        }

        uint[] RunTileShader(ComputeShader shader)
        {
            int tiles = Views.Length * PoseCount;
            ctx.ClearUnorderedAccessView(cntUUav, new SharpDX.Mathematics.Interop.RawInt4(0, 0, 0, 0));
            var c = new CCB { K = K, TileW = TileW, TileH = TileH, Cols = Cols, Tiles = tiles, AtlasW = AtlasW, AtlasH = AtlasH, Tau = 0.02f, Eps = 0.002f };
            ctx.UpdateSubresource(ref c, ccb);
            ctx.OutputMerger.SetTargets((DepthStencilView)null, (RenderTargetView)null);
            ctx.ComputeShader.Set(shader); ctx.ComputeShader.SetShaderResource(0, layersSrv); ctx.ComputeShader.SetUnorderedAccessView(0, cntUUav); ctx.ComputeShader.SetConstantBuffer(0, ccb);
            ctx.Dispatch((AtlasH * Cols + 63) / 64, 1, 1);
            ctx.ComputeShader.SetShaderResource(0, null); ctx.ComputeShader.SetUnorderedAccessView(0, null);
            ctx.CopyResource(cntU, cntUStage);
            var box = ctx.MapSubresource(cntUStage, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
            var outp = new uint[tiles];
            unsafe { fixed (uint* d = outp) System.Buffer.MemoryCopy((void*)box.DataPointer, d, tiles * 4, tiles * 4); }
            ctx.UnmapSubresource(cntUStage, 0);
            return outp;
        }

        /// Undershirt-through-top poke count per tile (pose * views + view), for whatever is in the tee slice.
        public uint[] ScoreUnder() => Cpu ? CpuTile(0) : RunFast(0);

        public uint[] ScoreUnderOld(float eps = 0.002f)
        {
            int tiles = Views.Length * PoseCount;
            if (csU == null)
            {
                using (var b = ShaderBytecode.Compile(Cs, "CSU", "cs_5_0", ShaderFlags.OptimizationLevel3)) csU = new ComputeShader(dev, b);
                cntU = new Buffer(dev, tiles * 4, ResourceUsage.Default, BindFlags.UnorderedAccess, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4);
                cntUStage = new Buffer(dev, tiles * 4, ResourceUsage.Staging, BindFlags.None, CpuAccessFlags.Read, ResourceOptionFlags.None, 4);
                cntUUav = new UnorderedAccessView(dev, cntU);
            }
            ctx.ClearUnorderedAccessView(cntUUav, new SharpDX.Mathematics.Interop.RawInt4(0, 0, 0, 0));
            var c = new CCB { K = K, TileW = TileW, TileH = TileH, Cols = Cols, Tiles = tiles, AtlasW = AtlasW, AtlasH = AtlasH, Tau = 0.02f, Eps = eps };
            ctx.UpdateSubresource(ref c, ccb);
            ctx.OutputMerger.SetTargets((DepthStencilView)null, (RenderTargetView)null);
            ctx.ComputeShader.Set(csU); ctx.ComputeShader.SetShaderResource(0, layersSrv); ctx.ComputeShader.SetUnorderedAccessView(0, cntUUav); ctx.ComputeShader.SetConstantBuffer(0, ccb);
            ctx.Dispatch((AtlasH * Cols + 63) / 64, 1, 1);
            ctx.ComputeShader.SetShaderResource(0, null); ctx.ComputeShader.SetUnorderedAccessView(0, null);
            ctx.CopyResource(cntU, cntUStage);
            var box = ctx.MapSubresource(cntUStage, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
            var outp = new uint[tiles];
            unsafe { fixed (uint* d = outp) System.Buffer.MemoryCopy((void*)box.DataPointer, d, tiles * 4, tiles * 4); }
            ctx.UnmapSubresource(cntUStage, 0);
            return outp;
        }
        int K;
        public void InitLayers(int armCount)
        {
            if (Cpu) { K = armCount; Slices = SArm0 + armCount; cpuLayers = new float[Slices][]; if (Mtl) MtlInitLayers(Slices); return; }
            K = armCount; Slices = SArm0 + armCount;
            layers = new Texture2D(dev, new Texture2DDescription { Width = AtlasW, Height = AtlasH, MipLevels = 1, ArraySize = Slices, Format = Format.R32_Float, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource });
            layersSrv = new ShaderResourceView(dev, layers);
            using (var b = ShaderBytecode.Compile(Cs, "CS", "cs_5_0", ShaderFlags.OptimizationLevel3)) cs = new ComputeShader(dev, b);
            int n = Modes * (K + 1) * Views.Length * PoseCount * 3;
            cnt = new Buffer(dev, n * 4, ResourceUsage.Default, BindFlags.UnorderedAccess, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4);
            cntStage = new Buffer(dev, n * 4, ResourceUsage.Staging, BindFlags.None, CpuAccessFlags.Read, ResourceOptionFlags.None, 4);
            cntUav = new UnorderedAccessView(dev, cnt);
            ccb = new Buffer(dev, Utilities.SizeOf<CCB>(), ResourceUsage.Default, BindFlags.ConstantBuffer, CpuAccessFlags.None, ResourceOptionFlags.None, 0);
        }

        /// Render a mesh (or nothing) into a layer slice, without reading it back.
        public void RenderToSlice(SkinMesh m, int slice)
        {
            if (Cpu) { if (Mtl) MtlRender(m, false, slice, false); else cpuLayers[slice] = CpuRender(m, false).depth; return; }
            Draw(m);
            ctx.CopySubresourceRegion(rt, 0, null, layers, slice);
        }

        /// Counts[mode, k, tile, metric]; k == K is the reference skin count.
        ComputeShader csJ;
        /// Judge: counts[k, tile, metric] with metric 0 = gap, 1 = poke (both eroded), 2 = dent (eroded too). Uses mode slot 0.
        public uint[] Judge(float dent = 0.015f)
        {
            if (Cpu) return CpuScore(true, 0.02f, 0.002f, dent);
            if (csJ == null) using (var b = ShaderBytecode.Compile(Cs, "CSJ", "cs_5_0", ShaderFlags.OptimizationLevel3)) csJ = new ComputeShader(dev, b);
            Score(0.02f, 0.002f, dent);   // makes sure the mask texture and counters exist
            int tiles = Views.Length * PoseCount, n = Modes * (K + 1) * tiles * 3;
            ctx.ClearUnorderedAccessView(cntUav, new SharpDX.Mathematics.Interop.RawInt4(0, 0, 0, 0));
            var c = new CCB { K = K, TileW = TileW, TileH = TileH, Cols = Cols, Tiles = tiles, AtlasW = AtlasW, AtlasH = AtlasH, Slice = 0, Tau = 0.02f, Eps = 0.002f, Dent = dent };
            ctx.UpdateSubresource(ref c, ccb);
            ctx.OutputMerger.SetTargets((DepthStencilView)null, (RenderTargetView)null);
            ctx.ComputeShader.SetShaderResource(0, layersSrv); ctx.ComputeShader.SetUnorderedAccessView(0, cntUav); ctx.ComputeShader.SetUnorderedAccessView(1, maskUav); ctx.ComputeShader.SetConstantBuffer(0, ccb);
            ctx.ComputeShader.Set(csJ); ctx.Dispatch((AtlasW + 7) / 8, (AtlasH + 7) / 8, 1);
            ctx.ComputeShader.Set(csE2 ??= MakeCS("CSE2")); ctx.Dispatch((AtlasW + 15) / 16, (AtlasH + 15) / 16, 1);
            ctx.ComputeShader.SetShaderResource(0, null); ctx.ComputeShader.SetUnorderedAccessView(0, null); ctx.ComputeShader.SetUnorderedAccessView(1, null);
            ctx.CopyResource(cnt, cntStage);
            var box = ctx.MapSubresource(cntStage, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
            var outp = new uint[n];
            unsafe { fixed (uint* d = outp) System.Buffer.MemoryCopy((void*)box.DataPointer, d, n * 4, n * 4); }
            ctx.UnmapSubresource(cntStage, 0);
            return outp;
        }
        ComputeShader csE2;
        ComputeShader MakeCS(string entry) { using var b = ShaderBytecode.Compile(Cs, entry, "cs_5_0", ShaderFlags.OptimizationLevel3); return new ComputeShader(dev, b); }

        public uint[] Score(float tau = 0.02f, float eps = 0.002f, float dent = 0f)
        {
            if (Cpu) return CpuScore(false, tau, eps, dent);
            ctx.ClearUnorderedAccessView(cntUav, new SharpDX.Mathematics.Interop.RawInt4(0, 0, 0, 0));
            var c = new CCB { K = K, TileW = TileW, TileH = TileH, Cols = Cols, Tiles = Views.Length * PoseCount, AtlasW = AtlasW, AtlasH = AtlasH, Tau = tau, Eps = eps, Dent = dent };
            ctx.UpdateSubresource(ref c, ccb);
            ctx.OutputMerger.SetTargets((DepthStencilView)null, (RenderTargetView)null);
            ctx.ComputeShader.Set(cs); ctx.ComputeShader.SetShaderResource(0, layersSrv); ctx.ComputeShader.SetUnorderedAccessView(0, cntUav); ctx.ComputeShader.SetConstantBuffer(0, ccb);
            if (UseOldKernel)
            {
                for (int mk = 0; mk < Modes * (K + 1); mk++) { c.Slice = mk; ctx.UpdateSubresource(ref c, ccb); ctx.Dispatch((AtlasH * Cols + 63) / 64, 1, 1); ctx.Flush(); }
                goto read;
            }
            if (csM == null)
            {
                using (var b = ShaderBytecode.Compile(Cs, "CSM", "cs_5_0", ShaderFlags.OptimizationLevel3)) csM = new ComputeShader(dev, b);
                using (var b = ShaderBytecode.Compile(Cs, "CSE", "cs_5_0", ShaderFlags.OptimizationLevel3)) csE = new ComputeShader(dev, b);
                maskTex = new Texture2D(dev, new Texture2DDescription { Width = AtlasW, Height = AtlasH, MipLevels = 1, ArraySize = 1, Format = Format.R32G32_UInt, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.UnorderedAccess });
                maskUav = new UnorderedAccessView(dev, maskTex);
            }
            if (K > 15) throw new InvalidOperationException("at most 15 arms per pass");
            ctx.ComputeShader.SetUnorderedAccessView(1, maskUav);
            // two passes per mode (masks, then erode + count), with a flush between modes so the desktop gets GPU time
            for (int mode = 0; mode < Modes; mode++)
            {
                c.Slice = mode; ctx.UpdateSubresource(ref c, ccb);
                ctx.ComputeShader.Set(csM);
                ctx.Dispatch((AtlasW + 7) / 8, (AtlasH + 7) / 8, 1);
                ctx.ComputeShader.Set(csE);
                ctx.Dispatch((AtlasW + 15) / 16, (AtlasH + 15) / 16, 1);
                ctx.Flush();
            }
            ctx.ComputeShader.SetUnorderedAccessView(1, null);
        read:
            ctx.ComputeShader.SetShaderResource(0, null); ctx.ComputeShader.SetUnorderedAccessView(0, null);
            ctx.CopyResource(cnt, cntStage);
            var box = ctx.MapSubresource(cntStage, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
            int n = Modes * (K + 1) * Views.Length * PoseCount * 3;
            var outp = new uint[n];
            unsafe { fixed (uint* d = outp) System.Buffer.MemoryCopy((void*)box.DataPointer, d, n * 4, n * 4); }
            ctx.UnmapSubresource(staging == null ? cntStage : cntStage, 0);
            return outp;
        }

        public void Dispose()
        {
            if (Cpu) { MtlDispose(); return; }
            foreach (var d in new IDisposable[] { layersSrv, layers, cs, cntUav, cnt, cntStage, ccb, csU, csT, cntUUav, cntU, cntUStage, csM, csE, maskUav, maskTex, psId, rtvId, rtId, stagingId, csJ, csE2 }) d?.Dispose();
            foreach (var d in new IDisposable[] { boneSrv, boneBuf, cb, layout, vs, ps, rsBack, rsNone, rtv, dsv, rt, ds, staging, ctx, dev }) d?.Dispose();
        }
    }
}
