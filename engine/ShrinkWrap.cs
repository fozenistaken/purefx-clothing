using SharpDX;

namespace ArmFit
{
    /// Radial shrink-wrap: for every skin vertex, cast a ray from the body's centre line (its bone's axis)
    /// outward through the vertex. If the ray meets cloth before it reaches the skin, the skin is outside the cloth there:
    /// move the vertex inward along the ray until it sits `margin` under the outermost cloth. No cloth on the ray = the
    /// skin is uncovered and never moves. Checked in every pose; the largest needed move wins. The top is never changed.
    static class ShrinkWrap
    {
        public sealed class Result { public SkinMesh Mesh; public int Moved; public float MaxMove; }

        static Vector3 Skin(float[] P, byte[] I, byte[] W, int v, Matrix[] M)
        {
            var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            var s = Vector3.Zero; float ws = 0;
            for (int k = 0; k < 4; k++) { float w = W[v * 4 + k]; if (w == 0) continue; s += Vector3.TransformCoordinate(p, M[I[v * 4 + k]]) * w; ws += w; }
            return ws > 0 ? s / ws : p;
        }

        /// Uniform grid of the posed top's triangles for ray queries.
        sealed class Grid
        {
            readonly Vector3 lo; readonly float cell; readonly int nx, ny, nz; readonly List<int>[] cells; readonly Vector3[] V; readonly int[] T;
            public Grid(Vector3[] verts, int[] tris, float cellSize)
            {
                V = verts; T = tris; cell = cellSize;
                lo = new Vector3(float.MaxValue); var hi = new Vector3(float.MinValue);
                foreach (var v in verts) { lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
                lo -= new Vector3(0.01f); hi += new Vector3(0.01f);
                nx = Math.Max(1, (int)Math.Ceiling((hi.X - lo.X) / cell)); ny = Math.Max(1, (int)Math.Ceiling((hi.Y - lo.Y) / cell)); nz = Math.Max(1, (int)Math.Ceiling((hi.Z - lo.Z) / cell));
                cells = new List<int>[nx * ny * nz];
                for (int t = 0; t < tris.Length / 3; t++)
                {
                    var a = V[T[t * 3]]; var b = V[T[t * 3 + 1]]; var c = V[T[t * 3 + 2]];
                    var mn = Vector3.Min(a, Vector3.Min(b, c)); var mx = Vector3.Max(a, Vector3.Max(b, c));
                    int x0 = Cx(mn.X, lo.X, nx), x1 = Cx(mx.X, lo.X, nx), y0 = Cx(mn.Y, lo.Y, ny), y1 = Cx(mx.Y, lo.Y, ny), z0 = Cx(mn.Z, lo.Z, nz), z1 = Cx(mx.Z, lo.Z, nz);
                    for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++)
                        (cells[(z * ny + y) * nx + x] ??= new List<int>()).Add(t);
                }
            }
            int Cx(float v, float l, int n) => Math.Clamp((int)((v - l) / cell), 0, n - 1);

            /// Largest ray parameter in [0, maxT] where the ray hits the mesh (outermost hit), or -1. first = smallest instead.
            public float Outermost(Vector3 o, Vector3 d, float maxT, bool first = false)
            {
                float best = first ? float.MaxValue : -1; var seen = new HashSet<int>();
                int steps = (int)Math.Ceiling(maxT / (cell * 0.5f)) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    var p = o + d * Math.Min(maxT, s * cell * 0.5f);
                    int x = (int)((p.X - lo.X) / cell), y = (int)((p.Y - lo.Y) / cell), z = (int)((p.Z - lo.Z) / cell);
                    if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz) continue;
                    var list = cells[(z * ny + y) * nx + x]; if (list == null) continue;
                    foreach (var t in list)
                    {
                        if (!seen.Add(t)) continue;
                        var ray = new Ray(o, d);
                        if (ray.Intersects(ref V[T[t * 3]], ref V[T[t * 3 + 1]], ref V[T[t * 3 + 2]], out float dist) && dist >= 0 && dist <= maxT && (first ? dist < best : dist > best)) best = dist;
                    }
                }
                return first && best == float.MaxValue ? -1 : best;
            }
        }

        /// Centre line for a vertex: the segment of its heaviest bone towards that bone's longest child (bind or posed).
        static (Vector3 a, Vector3 b) Axis(Skel sk, int bone, Matrix[] anim)
        {
            var bones = sk.S.Bones.Items;
            Vector3 a = anim[bone].TranslationVector, b = a; float len = 0;
            foreach (var c in bones) if (c.Parent?.Index == bone && c.Translation.Length() > len) { len = c.Translation.Length(); b = anim[c.Index].TranslationVector; }
            if (len < 0.02f && bones[bone].Parent != null) { b = a; a = anim[bones[bone].Parent.Index].TranslationVector; }
            return (a, b);
        }

        static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a; float l2 = ab.LengthSquared(); if (l2 < 1e-8f) return a;
            float t = Math.Clamp(Vector3.Dot(p - a, ab) / l2, 0, 1); return a + ab * t;
        }

        /// Removes skin triangles that are never visible in any pose or view with this top on (always under the cloth,
        /// head or pants), keeping one ring of neighbours around visible skin so its edges stay closed.
        public static SkinMesh DropHidden(Gpu gpu, SkinMesh m, SkinMesh top, SkinMesh ctx, out int dropped)
        {
            var T = gpu.Render(top); var C = gpu.Render(ctx);
            var (B, ids) = gpu.RenderWithIds(m);
            var seen = new bool[m.TriCount];
            for (int i = 0; i < ids.Length; i++)
            {
                uint id = ids[i]; if (id == 0) continue; int tri = (int)id - 1; if (tri >= seen.Length) continue;
                if (B[i] < Math.Min(T[i], C[i])) seen[tri] = true;
            }
            var vSeen = new bool[m.VertexCount];
            for (int i = 0; i < seen.Length; i++) if (seen[i]) for (int k = 0; k < 3; k++) vSeen[m.Tri[i * 3 + k]] = true;
            var tris = new List<int>(); dropped = 0;
            for (int i = 0; i < seen.Length; i++)
            {
                int a = m.Tri[i * 3], b = m.Tri[i * 3 + 1], c = m.Tri[i * 3 + 2];
                if (seen[i] || vSeen[a] || vSeen[b] || vSeen[c]) { tris.Add(a); tris.Add(b); tris.Add(c); } else dropped++;
            }
            return new SkinMesh { Name = m.Name, P = m.P, I = m.I, W = m.W, Tri = tris.ToArray() };
        }

        public static Result Make(Skel sk, List<Pose> poses, SkinMesh body, SkinMesh top, HashSet<int> fixedBones, float margin = 0.004f, float lookPast = 0.10f, float moveCap = 0.06f)
        {
            int n = body.VertexCount;
            var bindInv = sk.S.Bones.Items.Select(b => b.BindTransformInv).ToArray();
            var need = new float[n];   // largest inward move (metres) over all poses
            int[] dom = new int[n];
            for (int v = 0; v < n; v++) { int bi = 0; for (int k = 1; k < 4; k++) if (body.W[v * 4 + k] > body.W[v * 4 + bi]) bi = k; dom[v] = body.I[v * 4 + bi]; }
            foreach (var pose in poses)
            {
                // posed bone transforms (anim = inverse(bindInv) * skin)
                var anim = new Matrix[pose.Skin.Length];
                for (int b = 0; b < anim.Length; b++) anim[b] = Matrix.Invert(bindInv[b]) * pose.Skin[b];
                var tv = new Vector3[top.VertexCount];
                for (int v = 0; v < tv.Length; v++) tv[v] = Skin(top.P, top.I, top.W, v, pose.Skin);
                var grid = new Grid(tv, top.Tri, 0.03f);
                var axes = new Dictionary<int, (Vector3, Vector3)>();
                for (int v = 0; v < n; v++)
                {
                    if (fixedBones.Contains(dom[v])) continue;
                    if (!axes.TryGetValue(dom[v], out var ax)) axes[dom[v]] = ax = Axis(sk, dom[v], anim);
                    var p = Skin(body.P, body.I, body.W, v, pose.Skin);
                    var c = Closest(p, ax.Item1, ax.Item2);
                    var d = p - c; float r = d.Length(); if (r < 1e-4f) continue; d /= r;
                    float hit = grid.Outermost(c, d, r + lookPast);
                    if (hit < 0) continue;                         // no cloth on this ray: uncovered skin, never moved
                    float move = r - (hit - margin);               // positive = skin outside (or too close to) the cloth
                    if (move > moveCap) continue;                  // a ray that far off hit another part of the garment
                    if (move > need[v]) need[v] = move;
                }
            }
            // apply in the bind pose along the bind-pose ray
            var bindAnim = sk.S.Bones.Items.Select(b => Matrix.Invert(b.BindTransformInv)).ToArray();
            var P = (float[])body.P.Clone(); int moved = 0; float maxMove = 0;
            for (int v = 0; v < n; v++)
            {
                if (need[v] <= 0) continue;
                var ax = Axis(sk, dom[v], bindAnim);
                var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
                var c = Closest(p, ax.Item1, ax.Item2); var d = p - c; float r = d.Length(); if (r < 1e-4f) continue; d /= r;
                float m = Math.Min(need[v], r * 0.9f);             // never through the centre line
                p -= d * m; P[v * 3] = p.X; P[v * 3 + 1] = p.Y; P[v * 3 + 2] = p.Z;
                moved++; maxMove = Math.Max(maxMove, m);
            }
            return new Result { Mesh = new SkinMesh { Name = "wrap_" + top.Name, P = P, I = body.I, W = body.W, Tri = body.Tri }, Moved = moved, MaxMove = maxMove };
        }

        public static object NewGrid(Vector3[] v, int[] t) => new Grid(v, t, 0.03f);
        public static float GridHit(object g, Vector3 o, Vector3 d, float maxT) => ((Grid)g).Outermost(o, d, maxT, first: true);

        // ---------------- variants for the method bake-off ----------------
        public enum RayMode { Radial, Normal }
        public sealed class NeedResult { public float[] Need; public float[] PoseShare; public Vector3[] Dir; public float[] Radius; public Vector3[] Center; public SkinMesh Body; public HashSet<int> Fixed; public int[] Dom; }

        /// How far each skin vertex must move inward (bind pose) so it sits under the cloth in every pose, plus the share
        /// of poses that needed a move and the bind-pose direction to move along.
        public static NeedResult Need(Skel sk, List<Pose> poses, SkinMesh body, SkinMesh top, HashSet<int> fixedBones, RayMode mode,
            float margin = 0.004f, float lookPast = 0.10f, float moveCap = 0.06f)
        {
            int n = body.VertexCount;
            var bindInv = sk.S.Bones.Items.Select(b => b.BindTransformInv).ToArray();
            var need = new float[n]; var hits = new int[n]; var dom = new int[n];
            for (int v = 0; v < n; v++) dom[v] = MeshOps.Dom(body, v);
            var bindN = MeshOps.VertexNormals(body);
            foreach (var pose in poses)
            {
                var anim = new Matrix[pose.Skin.Length];
                for (int b = 0; b < anim.Length; b++) anim[b] = Matrix.Invert(bindInv[b]) * pose.Skin[b];
                var tv = new Vector3[top.VertexCount];
                for (int v = 0; v < tv.Length; v++) tv[v] = Skin(top.P, top.I, top.W, v, pose.Skin);
                var grid = new Grid(tv, top.Tri, 0.03f);
                var axes = new Dictionary<int, (Vector3, Vector3)>();
                for (int v = 0; v < n; v++)
                {
                    if (fixedBones.Contains(dom[v])) continue;
                    var p = Skin(body.P, body.I, body.W, v, pose.Skin);
                    float move;
                    if (mode == RayMode.Radial)
                    {
                        if (!axes.TryGetValue(dom[v], out var ax)) axes[dom[v]] = ax = Axis(sk, dom[v], anim);
                        var c = Closest(p, ax.Item1, ax.Item2); var d = p - c; float r = d.Length(); if (r < 1e-4f) continue; d /= r;
                        float hit = grid.Outermost(c, d, r + lookPast); if (hit < 0) continue;
                        move = r - (hit - margin);
                    }
                    else
                    {
                        var nn = Vector3.Normalize(Vector3.TransformNormal(bindN[v], pose.Skin[dom[v]]));
                        var o = p + nn * lookPast;
                        float hit = grid.Outermost(o, -nn, lookPast + 0.03f, first: true); if (hit < 0) continue;
                        move = hit - lookPast + margin;                       // cloth at or inside the skin: move in
                    }
                    if (move <= 0 || move > moveCap) continue;
                    hits[v]++; if (move > need[v]) need[v] = move;
                }
            }
            var bindAnim = sk.S.Bones.Items.Select(b => Matrix.Invert(b.BindTransformInv)).ToArray();
            var dir = new Vector3[n]; var rad = new float[n]; var cen = new Vector3[n];
            for (int v = 0; v < n; v++)
            {
                var p = new Vector3(body.P[v * 3], body.P[v * 3 + 1], body.P[v * 3 + 2]);
                var ax = Axis(sk, dom[v], bindAnim); var c = Closest(p, ax.Item1, ax.Item2); var d = p - c; float r = d.Length();
                cen[v] = c; rad[v] = r;
                dir[v] = mode == RayMode.Radial ? (r > 1e-4f ? d / r : bindN[v]) : bindN[v];
            }
            return new NeedResult { Need = need, PoseShare = hits.Select(h => h / (float)poses.Count).ToArray(), Dir = dir, Radius = rad, Center = cen, Body = body, Fixed = fixedBones, Dom = dom };
        }

        /// Applies a NeedResult. smooth: iterations of neighbour max-averaging; voteWeighted: scale moves by the share of
        /// poses that needed them; uniform = 1: instead shrink all non-fixed skin toward its centre line by one factor.
        public static SkinMesh Apply(SkinMesh body, NeedResult r, int smooth, bool voteWeighted, int uniform)
        {
            int n = body.VertexCount; var need = (float[])r.Need.Clone();
            if (smooth > 0)
            {
                var adj = new List<int>[n]; for (int i = 0; i < n; i++) adj[i] = new List<int>();
                for (int i = 0; i < body.Tri.Length; i += 3) for (int e = 0; e < 3; e++) { int a = body.Tri[i + e], b = body.Tri[i + (e + 1) % 3]; adj[a].Add(b); adj[b].Add(a); }
                for (int it = 0; it < smooth; it++)
                {
                    var nx = (float[])need.Clone();
                    for (int v = 0; v < n; v++) if (adj[v].Count > 0 && !r.Fixed.Contains(r.Dom[v])) nx[v] = Math.Max(need[v], adj[v].Average(u => need[u]) * 0.9f);
                    need = nx;
                }
            }
            var P = (float[])body.P.Clone();
            if (uniform == 1)
            {
                float s = 0; for (int v = 0; v < n; v++) if (need[v] > 0 && r.Radius[v] > 0.01f) s = Math.Max(s, need[v] / r.Radius[v]);
                s = Math.Min(s, 0.15f);
                for (int v = 0; v < n; v++)
                {
                    if (r.Fixed.Contains(r.Dom[v])) continue;
                    var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]); p = r.Center[v] + (p - r.Center[v]) * (1 - s);
                    P[v * 3] = p.X; P[v * 3 + 1] = p.Y; P[v * 3 + 2] = p.Z;
                }
            }
            else
                for (int v = 0; v < n; v++)
                {
                    float m = need[v] * (voteWeighted ? r.PoseShare[v] : 1); if (m <= 0) continue;
                    m = Math.Min(m, r.Radius[v] * 0.9f + 0.001f);
                    P[v * 3] -= r.Dir[v].X * m; P[v * 3 + 1] -= r.Dir[v].Y * m; P[v * 3 + 2] -= r.Dir[v].Z * m;
                }
            return new SkinMesh { Name = "wrap", P = P, I = body.I, W = body.W, Tri = body.Tri };
        }
    }
}
