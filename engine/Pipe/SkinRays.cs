using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>The skin triangles of one or more arm models (high detail, bind pose) in a grid, for "how far out along this
    /// normal does any of their skin reach". Skin vertices alone were too sparse on the upper arm and elbow: cloth between
    /// them was taken as clear and the skin came through.</summary>
    internal sealed class SkinRays
    {
        const float Cell = 0.02f;
        readonly List<(Vector3 a, Vector3 b, Vector3 c, Vector3 n, int arm)> tris = new();
        readonly Dictionary<(int, int, int), List<int>> grid = new();
        static (int, int, int) K(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));

        public SkinRays(IEnumerable<YddFile> arms, bool handsOnly = true)
        {
            var seen = new HashSet<(int, int, int, int, int, int)>(); int armNo = -1;
            foreach (var y in arms)
            {
                // arms without hands (the swap's copies) are open tubes at the wrist: a ray from inside the opening met the
                // far wall from within and read as skin over the point (30 mm pushes); they match an arm with hands anyway
                if (handsOnly && !HasHand(y)) continue;
                armNo++;
                foreach (var m in y.Drawables?[0]?.DrawableModels?.High ?? Array.Empty<DrawableModel>())
                    foreach (var g in m.Geometries ?? Array.Empty<DrawableGeometry>())
                    {
                        var vd = g?.VertexData; var ib = g?.IndexBuffer?.Indices; if (vd == null || ib == null) continue;
                        for (int t = 0; t + 2 < ib.Length; t += 3)
                        {
                            var a = vd.GetVector3(ib[t], 0); var b = vd.GetVector3(ib[t + 1], 0); var c = vd.GetVector3(ib[t + 2], 0);
                            var n = Vector3.Cross(b - a, c - a); if (n.LengthSquared() < 1e-14f) continue; n.Normalize();
                            var ctr = (a + b + c) / 3f;
                            if (!seen.Add(((int)MathF.Round(ctr.X * 2000), (int)MathF.Round(ctr.Y * 2000), (int)MathF.Round(ctr.Z * 2000), (int)MathF.Round(n.X * 20), (int)MathF.Round(n.Y * 20), (int)MathF.Round(n.Z * 20)))) continue;
                            int id = tris.Count; tris.Add((a, b, c, n, armNo));
                            var lo = K(Vector3.Min(a, Vector3.Min(b, c))); var hi = K(Vector3.Max(a, Vector3.Max(b, c)));
                            for (int x = lo.Item1; x <= hi.Item1; x++) for (int yy = lo.Item2; yy <= hi.Item2; yy++) for (int z = lo.Item3; z <= hi.Item3; z++)
                            { if (!grid.TryGetValue((x, yy, z), out var l)) grid[(x, yy, z)] = l = new(); l.Add(id); }
                        }
                    }
            }
        }

        static bool HasHand(YddFile y)
        {
            foreach (var m in y.Drawables?[0]?.DrawableModels?.High ?? Array.Empty<DrawableModel>())
                foreach (var g in m.Geometries ?? Array.Empty<DrawableGeometry>())
                {
                    var vd = g?.VertexData; var ib = g?.IndexBuffer?.Indices; if (vd == null || ib == null) continue;
                    for (int t = 0; t + 2 < ib.Length; t += 3)
                        if (WristCut.Height((vd.GetVector3(ib[t], 0) + vd.GetVector3(ib[t + 1], 0) + vd.GetVector3(ib[t + 2], 0)) / 3f) < -0.04) return true;
                }
            return false;
        }

        /// <summary>The crossing of the line p + t·n (t from -`back` to `reach`) nearest to p, whichever way the surface faces
        /// (a single layer of cloth); NaN when none.</summary>
        public float Nearest(Vector3 p, Vector3 n, float back, float reach)
        {
            float best = float.NaN; var visited = new HashSet<int>();
            int steps = (int)MathF.Ceiling((reach + back) / (Cell * 0.5f)) + 1;
            for (int s = 0; s <= steps; s++)
            {
                var q = p + n * (-back + (reach + back) * s / steps);
                if (!grid.TryGetValue(K(q), out var l)) continue;
                foreach (var id in l)
                {
                    if (!visited.Add(id)) continue;
                    var (a, b, c, tn, _) = tris[id];
                    var e1 = b - a; var e2 = c - a; var h = Vector3.Cross(n, e2); float det = Vector3.Dot(e1, h); if (MathF.Abs(det) < 1e-12f) continue;
                    float f = 1 / det; var sv = p - a; float u = f * Vector3.Dot(sv, h); if (u < 0 || u > 1) continue;
                    var qv = Vector3.Cross(sv, e1); float v = f * Vector3.Dot(n, qv); if (v < 0 || u + v > 1) continue;
                    float t = f * Vector3.Dot(e2, qv); if (t < -back || t > reach) continue;
                    if (float.IsNaN(best) || MathF.Abs(t) < MathF.Abs(best)) best = t;
                }
            }
            return best;
        }

        /// <summary>How far p must move out along n to lie over the skin of every arm: per arm, the first skin the ray
        /// p + t·n (t from -`back` to `reach`) crosses, when that is the way out of the arm (p lies inside it, or within
        /// `back` over it); the most of these. Skin further along (a thumb in front of the wrist) does not count.
        /// NegativeInfinity when p lies inside no arm.</summary>
        public float Out(Vector3 p, Vector3 n, float back, float reach)
        {
            var first = new Dictionary<int, (float t, bool exit)>(); var visited = new HashSet<int>();
            int steps = (int)MathF.Ceiling((reach + back) / (Cell * 0.5f)) + 1;
            for (int s = 0; s <= steps; s++)
            {
                var q = p + n * (-back + (reach + back) * s / steps);
                if (!grid.TryGetValue(K(q), out var l)) continue;
                foreach (var id in l)
                {
                    if (!visited.Add(id)) continue;
                    var (a, b, c, tn, arm) = tris[id]; float facing = Vector3.Dot(tn, n); if (MathF.Abs(facing) < 0.05f) continue;
                    // Moller-Trumbore
                    var e1 = b - a; var e2 = c - a; var h = Vector3.Cross(n, e2); float det = Vector3.Dot(e1, h); if (MathF.Abs(det) < 1e-12f) continue;
                    float f = 1 / det; var sv = p - a; float u = f * Vector3.Dot(sv, h); if (u < 0 || u > 1) continue;
                    var qv = Vector3.Cross(sv, e1); float v = f * Vector3.Dot(n, qv); if (v < 0 || u + v > 1) continue;
                    float t = f * Vector3.Dot(e2, qv); if (t < -back || t > reach) continue;
                    if (!first.TryGetValue(arm, out var fr) || t < fr.t) first[arm] = (t, facing > 0);
                }
            }
            float best = float.NegativeInfinity;
            foreach (var (t, exit) in first.Values) if (exit && t > best) best = t;
            return best;
        }
    }
}
