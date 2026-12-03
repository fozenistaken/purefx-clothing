using SharpDX;

namespace ArmFit
{
    /// Fixes a top where skin still shows through it: cloth over poking skin is pushed outward (along the cloth's own
    /// vertex normal, bind pose) by how far the skin pokes plus a margin. The push spreads smoothly to nearby cloth
    /// (falls off with surface distance) so the garment bulges gently instead of growing spikes, and vertices sharing a
    /// position (UV seams) always move together so no crack opens. Repeated a few rounds because poses differ.
    static class FixTop
    {
        public sealed class Result { public SkinMesh Mesh; public int MovedVerts; public float MaxPush; public int[] PokePerRound; }

        public static Result Make(Gpu gpu, SkinMesh top, SkinMesh arm, SkinMesh ctx, int rounds = 3, float margin = 0.004f, float maxPush = 0.03f, float falloff = 0.5f)
        {
            int n = top.VertexCount;
            var P = (float[])top.P.Clone();
            var cur = new SkinMesh { Name = "fixed_" + top.Name, P = P, I = top.I, W = top.W, Tri = top.Tri, Area = top.Area };
            var A = gpu.Render(arm); var C = gpu.Render(ctx);
            // position groups (seams) and adjacency with edge lengths
            var group = new int[n]; var byPos = new Dictionary<(int, int, int), int>();
            for (int v = 0; v < n; v++)
            {
                var k = ((int)Math.Round(P[v * 3] * 2000), (int)Math.Round(P[v * 3 + 1] * 2000), (int)Math.Round(P[v * 3 + 2] * 2000));
                if (!byPos.TryGetValue(k, out var gi)) byPos[k] = gi = byPos.Count;
                group[v] = gi;
            }
            int G = byPos.Count;
            var adj = new List<(int, float)>[G]; for (int i = 0; i < G; i++) adj[i] = new List<(int, float)>(6);
            Vector3 Pt(int v) => new Vector3(top.P[v * 3], top.P[v * 3 + 1], top.P[v * 3 + 2]);
            for (int i = 0; i < top.Tri.Length; i += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = top.Tri[i + e], b = top.Tri[i + (e + 1) % 3]; float d = Vector3.Distance(Pt(a), Pt(b));
                    adj[group[a]].Add((group[b], d)); adj[group[b]].Add((group[a], d));
                }
            // outward normal per group (counter-clockwise front faces)
            var nrm = new Vector3[G];
            for (int i = 0; i < top.Tri.Length; i += 3)
            {
                var f = Vector3.Cross(Pt(top.Tri[i + 1]) - Pt(top.Tri[i]), Pt(top.Tri[i + 2]) - Pt(top.Tri[i]));
                for (int k = 0; k < 3; k++) nrm[group[top.Tri[i + k]]] += f;
            }
            for (int i = 0; i < G; i++) if (nrm[i].LengthSquared() > 0) nrm[i].Normalize();
            var pushed = new float[G]; var deltaG = new float[G]; var pokes = new List<int>();
            for (int round = 0; round <= rounds; round++)
            {
                var (T, ids) = gpu.RenderWithIds(cur);
                var need = new float[G]; int pokePx = 0;
                for (int i = 0; i < ids.Length; i++)
                {
                    uint id = ids[i]; if (id == 0) continue;
                    float t = T[i], a = A[i];
                    // skin just in front of the cloth (and not hidden by head/pants): the cloth here must come out
                    if (a < t - 0.002f && a > t - 0.02f && a < C[i])
                    {
                        pokePx++;
                        int tri = (int)id - 1; float d = (t - a) + margin;
                        for (int k = 0; k < 3; k++) { int g = group[top.Tri[tri * 3 + k]]; if (d > need[g]) need[g] = d; }
                    }
                }
                pokes.Add(pokePx);
                if (round == rounds || pokePx == 0) break;
                // spread: each group gets max over sources of (need - falloff * surface distance)
                var val = new float[G]; var pq = new PriorityQueue<int, float>();
                for (int g = 0; g < G; g++) if (need[g] > 0) { val[g] = need[g]; pq.Enqueue(g, -need[g]); }
                while (pq.TryDequeue(out var g, out var negv))
                {
                    if (-negv < val[g]) continue;
                    foreach (var (u, w) in adj[g]) { float nv = val[g] - falloff * w; if (nv > val[u]) { val[u] = nv; pq.Enqueue(u, -nv); } }
                }
                // one push per position group, so seam vertices move together
                for (int g = 0; g < G; g++) { float target = Math.Min(Math.Max(pushed[g], val[g]), maxPush); deltaG[g] = target - pushed[g]; pushed[g] = target; }
                for (int v = 0; v < n; v++)
                {
                    float d = deltaG[group[v]]; if (d <= 0) continue;
                    var nv = nrm[group[v]];
                    P[v * 3] += nv.X * d; P[v * 3 + 1] += nv.Y * d; P[v * 3 + 2] += nv.Z * d;
                }
            }
            return new Result { Mesh = cur, MovedVerts = Enumerable.Range(0, n).Count(v => pushed[group[v]] > 0), MaxPush = pushed.Length > 0 ? pushed.Max() : 0, PokePerRound = pokes.ToArray() };
        }
    }
}
