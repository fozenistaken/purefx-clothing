using SharpDX;

namespace ArmFit
{
    /// CPU backend (used on macOS, or anywhere with ARMFIT_CPU=1): same atlas layout, same rasterisation rules
    /// (orthographic, counter-clockwise front faces, nearest depth wins) and the same scoring rules as the GPU shaders.
    sealed partial class Gpu
    {
        public readonly bool Cpu = !OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("ARMFIT_CPU") == "1";
        Matrix[][] cpuPoses;
        float[][] cpuLayers;
        const float INF = float.PositiveInfinity;

        void CpuSetPoses(IList<Pose> poses) { if (Mtl) { MtlSetPoses(poses); return; } cpuPoses = poses.Select(p => p.Skin).ToArray(); }

        (float[] depth, uint[] tri) CpuRender(SkinMesh m, bool ids)
        {
            if (Mtl) return MtlRender(m, ids, -1, true);
            var depth = new float[AtlasW * AtlasH]; Array.Fill(depth, INF);
            uint[] tri = ids ? new uint[AtlasW * AtlasH] : null;
            if (m == null || m.TriCount == 0) return (depth, tri);
            int n = m.VertexCount, V = Views.Length;
            // skin once per pose
            var skinned = new Vector3[cpuPoses.Length][];
            Parallel.For(0, cpuPoses.Length, p =>
            {
                var M = cpuPoses[p]; var o = new Vector3[n];
                for (int v = 0; v < n; v++)
                {
                    var pos = new Vector3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
                    Vector3 s = Vector3.Zero; float ws = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        float w = m.W[v * 4 + k]; if (w == 0) continue;
                        s += Vector3.TransformCoordinate(pos, M[m.I[v * 4 + k]]) * (w / 255f); ws += w / 255f;
                    }
                    o[v] = s / Math.Max(ws, 1e-4f);
                }
                skinned[p] = o;
            });
            float winH = TileH * PixelSize;
            Parallel.For(0, cpuPoses.Length * V, tile =>
            {
                int p = tile / V, vi = tile % V; var view = Views[vi];
                var (ox, oy) = TileOrigin(p, vi);
                var sv = skinned[p];
                var sx = new float[n]; var sy = new float[n]; var sd = new float[n];
                for (int v = 0; v < n; v++)
                {
                    sx[v] = (Vector3.Dot(sv[v], view.Right) - WinX0) / PixelSize;
                    sy[v] = TileH - (Vector3.Dot(sv[v], view.Up) - WinY0) / PixelSize;
                    sd[v] = Vector3.Dot(sv[v], view.Fwd);
                }
                for (int t = 0; t < m.TriCount; t++)
                {
                    int a = m.Tri[t * 3], b = m.Tri[t * 3 + 1], c = m.Tri[t * 3 + 2];
                    float x0 = sx[a], y0 = sy[a], x1 = sx[b], y1 = sy[b], x2 = sx[c], y2 = sy[c];
                    float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                    if (area == 0) continue;
                    bool ccw = area < 0;                     // counter-clockwise on a y-down render target
                    if (FrontCCW ? !ccw : ccw) continue;     // back face
                    int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2)))), maxX = Math.Min(TileW - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
                    int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2)))), maxY = Math.Min(TileH - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
                    if (minX > maxX || minY > maxY) continue;
                    float inv = 1f / area;
                    for (int py = minY; py <= maxY; py++)
                    {
                        float cy = py + 0.5f; int row = (oy + py) * AtlasW + ox;
                        for (int px = minX; px <= maxX; px++)
                        {
                            float cx = px + 0.5f;
                            float w0 = ((x1 - cx) * (y2 - cy) - (x2 - cx) * (y1 - cy)) * inv;
                            float w1 = ((x2 - cx) * (y0 - cy) - (x0 - cx) * (y2 - cy)) * inv;
                            float w2 = 1 - w0 - w1;
                            if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                            float d = w0 * sd[a] + w1 * sd[b] + w2 * sd[c];
                            int i = row + px;
                            if (d < depth[i]) { depth[i] = d; if (tri != null) tri[i] = (uint)t + 1; }
                        }
                    }
                }
            });
            return (depth, tri);
        }

        float L(int slice, int i) { var a = cpuLayers[slice]; return a == null ? INF : a[i]; }

        /// Same counters as the GPU: Score (judge=false) or Judge (judge=true).
        uint[] CpuScore(bool judge, float tau, float eps, float dent)
        {
            if (Mtl) return MtlScore(judge, tau, eps, dent);
            int tiles = Views.Length * PoseCount, K1 = K + 1;
            var outp = new uint[Modes * K1 * tiles * 3];
            int modes = judge ? 1 : Modes;
            Parallel.For(0, tiles * modes, job =>
            {
                int tile = job % tiles, mode = job / tiles;
                int ox = (tile % Cols) * TileW, oy = (tile / Cols) * TileH;
                var m0 = new uint[TileW * TileH]; var m1 = new uint[TileW * TileH];
                for (int ly = 0; ly < TileH; ly++)
                    for (int lx = 0; lx < TileW; lx++)
                    {
                        int i = (oy + ly) * AtlasW + ox + lx;
                        float b = L(SB, i), c = L(SCtx, i), t = L(STop, i);
                        uint x = 0, y = 0;
                        if (judge)
                        {
                            for (int k = 0; k < K; k++)
                            {
                                float a = L(SArm0 + k, i), f = Math.Min(a, Math.Min(t, c));
                                bool clothFront = t <= a && t <= c && t < INF, skinFront = a < t && a <= c;
                                if (b < INF && f > b + tau && !clothFront && !(skinFront && a <= b + 0.06f)) x |= 1u << k;
                                if (t < INF && a < t - eps && a > t - 0.02f && a < c) x |= 1u << (16 + k);
                                if (skinFront && b < INF && a > b + dent && a <= b + 0.06f) y |= 1u << k;
                            }
                        }
                        else
                        {
                            float u = mode == 0 ? INF : L(2 + mode, i);
                            float tm = Math.Min(t, u), occ = Math.Min(tm, c), r = Math.Min(b, occ);
                            bool refB = b < occ;
                            if (refB) x |= 1u << K;
                            for (int k = 0; k < K; k++)
                            {
                                float a = L(SArm0 + k, i);
                                bool dentOnly = dent > 0 && a < occ && a <= r + dent;
                                if (refB && Math.Min(a, occ) > r + tau && !dentOnly) x |= 1u << k;
                                if (tm < INF && a < tm - eps && a > tm - 0.02f && a < c) x |= 1u << (16 + k);
                                if (a < occ) y |= 1u << k;
                            }
                        }
                        m0[ly * TileW + lx] = x; m1[ly * TileW + lx] = y;
                    }
                var cnt = new int[K1 * 3];
                for (int ly = 0; ly < TileH; ly++)
                    for (int lx = 0; lx < TileW; lx++)
                    {
                        int j = ly * TileW + lx;
                        bool interior = lx > 0 && ly > 0 && lx < TileW - 1 && ly < TileH - 1;
                        uint e = interior ? m0[j] & m0[j + 1] & m0[j - 1] & m0[j + TileW] & m0[j - TileW] : 0;
                        uint yv = judge ? (interior ? m1[j] & m1[j + 1] & m1[j - 1] & m1[j + TileW] & m1[j - TileW] : 0) : m1[j];
                        int kmax = judge ? K - 1 : K;
                        for (int k = 0; k <= kmax; k++)
                        {
                            if ((e & (1u << k)) != 0) cnt[k * 3]++;
                            if ((e & (1u << (16 + k))) != 0) cnt[k * 3 + 1]++;
                            if ((yv & (1u << k)) != 0) cnt[k * 3 + 2]++;
                        }
                    }
                for (int k = 0; k < K1; k++)
                    for (int metric = 0; metric < 3; metric++)
                        outp[((mode * K1 + k) * tiles + tile) * 3 + metric] = (uint)cnt[k * 3 + metric];
            });
            return outp;
        }

        /// which 0: undershirt poke (eroded); 1: visible chest skin. One count per tile.
        uint[] CpuTile(int which)
        {
            if (Mtl) return MtlTile(which);
            int tiles = Views.Length * PoseCount; var outp = new uint[tiles];
            bool UP(int i)
            {
                float t = L(STop, i), u = L(SUTee, i), c = L(SCtx, i), b = L(SB, i);
                return t < INF && t < b && u < t - 0.002f && u > t - 0.02f && u < c;
            }
            Parallel.For(0, tiles, tile =>
            {
                int ox = (tile % Cols) * TileW, oy = (tile / Cols) * TileH; uint n = 0;
                for (int ly = 0; ly < TileH; ly++)
                    for (int lx = 0; lx < TileW; lx++)
                    {
                        int i = (oy + ly) * AtlasW + ox + lx;
                        if (which == 0)
                        {
                            if (lx > 0 && ly > 0 && lx < TileW - 1 && ly < TileH - 1 && UP(i) && UP(i + 1) && UP(i - 1) && UP(i + AtlasW) && UP(i - AtlasW)) n++;
                        }
                        else
                        {
                            float ch = L(SChest, i), b = L(SB, i), t = L(STop, i), c = L(SCtx, i);
                            if (ch < INF && ch <= b + 0.001f && ch < t && ch < c) n++;
                        }
                    }
                outp[tile] = n;
            });
            return outp;
        }
    }
}
