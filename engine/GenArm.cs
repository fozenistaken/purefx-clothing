using SharpDX;

namespace ArmFit
{
    /// Level 2: a made-to-measure arm for one top, built from the full bare body (arm 15).
    /// 1. Skin that pokes through the cloth is pushed inward (along the vertex normal, bind pose) by how far it pokes plus a
    ///    small margin; repeated a few rounds because poses differ.
    /// 2. Skin that is never visible in any pose/view (always under the top, head or pants) is removed.
    /// Nothing visible is deleted, so no new holes open.
    static class GenArm
    {
        public sealed class Result
        {
            public SkinMesh Mesh; public int Kept, Total, DroppedHidden, MovedVerts; public float MaxPush; public int[] PokeLeftPerRound;
        }

        static Vector3[] Normals(SkinMesh m)
        {
            var n = new Vector3[m.VertexCount];
            for (int i = 0; i < m.Tri.Length; i += 3)
            {
                int a = m.Tri[i], b = m.Tri[i + 1], c = m.Tri[i + 2];
                var pa = new Vector3(m.P[a * 3], m.P[a * 3 + 1], m.P[a * 3 + 2]);
                var pb = new Vector3(m.P[b * 3], m.P[b * 3 + 1], m.P[b * 3 + 2]);
                var pc = new Vector3(m.P[c * 3], m.P[c * 3 + 1], m.P[c * 3 + 2]);
                var f = Vector3.Cross(pb - pa, pc - pa);   // counter-clockwise front faces: points outward
                n[a] += f; n[b] += f; n[c] += f;
            }
            for (int i = 0; i < n.Length; i++) if (n[i].LengthSquared() > 0) n[i].Normalize();
            return n;
        }

        /// Largest push allowed per vertex: slope x surface distance (Dijkstra over mesh edges, bind pose) to the nearest
        /// skin that shows cleanly, so pushed skin tapers smoothly instead of pinching at sleeve openings.
        static float[] TaperLimits(SkinMesh m, bool[] fixedV, float slope)
        {
            int n = m.VertexCount;
            var adj = new List<(int, float)>[n];
            for (int i = 0; i < n; i++) adj[i] = new List<(int, float)>(6);
            Vector3 Pt(int v) => new Vector3(m.P[v * 3], m.P[v * 3 + 1], m.P[v * 3 + 2]);
            // vertices at the same position (UV seams) are joined with zero length
            var byPos = new Dictionary<(int, int, int), int>();
            for (int v = 0; v < n; v++)
            {
                var k = ((int)Math.Round(m.P[v * 3] * 2000), (int)Math.Round(m.P[v * 3 + 1] * 2000), (int)Math.Round(m.P[v * 3 + 2] * 2000));
                if (byPos.TryGetValue(k, out var u)) { adj[v].Add((u, 0)); adj[u].Add((v, 0)); } else byPos[k] = v;
            }
            for (int i = 0; i < m.Tri.Length; i += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = m.Tri[i + e], b = m.Tri[i + (e + 1) % 3]; float d = Vector3.Distance(Pt(a), Pt(b));
                    adj[a].Add((b, d)); adj[b].Add((a, d));
                }
            var dist = Enumerable.Repeat(float.PositiveInfinity, n).ToArray();
            var pq = new PriorityQueue<int, float>();
            for (int v = 0; v < n; v++) if (fixedV[v]) { dist[v] = 0; pq.Enqueue(v, 0); }
            while (pq.TryDequeue(out var v, out var dv))
            {
                if (dv > dist[v]) continue;
                foreach (var (u, w) in adj[v]) { float nd = dv + w; if (nd < dist[u]) { dist[u] = nd; pq.Enqueue(u, nd); } }
            }
            return dist.Select(d => float.IsInfinity(d) ? float.MaxValue : d * slope).ToArray();
        }

        /// Bones whose skin is never moved: upper arms, elbows, forearms, wrists, hands and fingers (Rockstar's limb shapes
        /// already sit in sleeves; moving them made wrists and sleeve openings look squeezed).
        public static HashSet<int> LimbBones(Skel sk)
        {
            var s = new HashSet<int>();
            foreach (var b in sk.S.Bones.Items)
            {
                var n = b.Name ?? "";
                // hands, fingers and the wrist (forearm roll) never move; upper arm / forearm may move, tapered
                // ARMFIT_ROLLFREE=1: the forearm roll may move (only where it is never seen cleanly: the visible-skin rule
                // keeps visible wrists still), so a forearm inside a tight sleeve can be pushed in
                bool rollFixed = Environment.GetEnvironmentVariable("ARMFIT_ROLLFREE") != "1";
                if (n.Contains("Hand") || n.Contains("Finger") || n.Contains("Wrist") || (rollFixed && n.Contains("ForeArmRoll")))
                    s.Add(b.Index);
            }
            return s;
        }

        public static HashSet<int> Limbs;   // set once per skeleton by the caller

        public static Result Make(Gpu gpu, SkinMesh body, SkinMesh top, SkinMesh ctx, int rounds = 3, float margin = 0.004f, float maxPush = 0.04f, float taperSlope = 0.35f)
        {
            // vertices whose heaviest bone is a limb bone are fixed
            var limbV = new bool[body.VertexCount];
            if (Limbs != null)
                for (int v = 0; v < body.VertexCount; v++)
                {
                    int bi = 0; for (int k = 1; k < 4; k++) if (body.W[v * 4 + k] > body.W[v * 4 + bi]) bi = k;
                    limbV[v] = Limbs.Contains(body.I[v * 4 + bi]);
                }
            // open skin edges (neck, waist, wrist seams) meet the head, legs and hands: never move them, so the push tapers
            // away from them and no gap opens at the seam. Edges are matched by position, so UV seams are not open edges.
            if (Environment.GetEnvironmentVariable("ARMFIT_FIXSEAMS") != "0")
            {
                var key = new int[body.VertexCount]; var byPos = new Dictionary<(int, int, int), int>();
                for (int v = 0; v < key.Length; v++) { var k = ((int)Math.Round(body.P[v * 3] * 2000), (int)Math.Round(body.P[v * 3 + 1] * 2000), (int)Math.Round(body.P[v * 3 + 2] * 2000)); if (!byPos.TryGetValue(k, out var gi)) byPos[k] = gi = byPos.Count; key[v] = gi; }
                var uses = new Dictionary<(int, int), int>();
                for (int i = 0; i < body.Tri.Length; i += 3)
                    for (int e = 0; e < 3; e++) { int a = key[body.Tri[i + e]], b = key[body.Tri[i + (e + 1) % 3]]; var ek = a < b ? (a, b) : (b, a); uses[ek] = uses.GetValueOrDefault(ek) + 1; }
                var openPos = new HashSet<int>();
                foreach (var (ek, n) in uses) if (n == 1) { openPos.Add(ek.Item1); openPos.Add(ek.Item2); }
                for (int v = 0; v < key.Length; v++) if (openPos.Contains(key[v])) limbV[v] = true;
            }
            // buried garment pieces (inside the body in the bind pose, e.g. hidden inner sleeves of a short-sleeve tee) are
            // not cloth the skin must stay under: ignore them, or the forearm is pushed in and exposes them
            if (Environment.GetEnvironmentVariable("ARMFIT_STRIPBURIED") == "1")
            {
                var bv = new Vector3[body.VertexCount]; for (int v = 0; v < bv.Length; v++) bv[v] = new Vector3(body.P[v * 3], body.P[v * 3 + 1], body.P[v * 3 + 2]);
                var bgrid = ShrinkWrap.NewGrid(bv, body.Tri);
                var tn = MeshOps.VertexNormals(top); var buried = new bool[top.VertexCount];
                for (int v = 0; v < top.VertexCount; v++)
                {
                    var p = new Vector3(top.P[v * 3], top.P[v * 3 + 1], top.P[v * 3 + 2]); var n = tn[v];
                    if (n.LengthSquared() < 0.5f) continue;
                    buried[v] = ShrinkWrap.GridHit(bgrid, p + n * 0.001f, n, 0.03f) >= 0;   // body surface just outside this point
                }
                top = MeshOps.Subset(top, i => !(buried[top.Tri[i * 3]] && buried[top.Tri[i * 3 + 1]] && buried[top.Tri[i * 3 + 2]]), top.Name);
            }
            var T = gpu.Render(top);
            var C = gpu.Render(ctx);
            var P = (float[])body.P.Clone();
            var normals = Normals(body);
            var pushed = new float[body.VertexCount];
            var pokeLeft = new List<int>();
            var cur = new SkinMesh { Name = "gen_" + top.Name, P = P, I = body.I, W = body.W, Tri = body.Tri };
            bool[] seen = null;
            // per-vertex vote over every pixel the skin lands on (first round): clean-visible vs covered (hidden or poking).
            // Skin covered in at least 70% of its pixels belongs under the cloth and may be pushed in; the rest never moves.
            var voteClean = new int[body.VertexCount]; var voteCovered = new int[body.VertexCount];
            var cleanVisible = new bool[body.VertexCount];
            float[] taperLimit = null;
            // bind-pose garment test: a ray from 10 cm outside the skin inward along the normal; if the first top surface
            // it meets lies UNDER the skin, the skin sticks out through the garment by that much. The depth tests below only
            // see pokes up to 2 cm (deeper skin looks like legitimately visible skin), so without this
            // tight tops (female chests under closed jackets) stay wrong. Such skin is pushed in (up to 6 cm) and counts as covered.
            var insideTop = new bool[body.VertexCount];
            if (Environment.GetEnvironmentVariable("ARMFIT_BINDRAY") == "1")
            {
                var tv = new Vector3[top.VertexCount]; for (int v = 0; v < tv.Length; v++) tv[v] = new Vector3(top.P[v * 3], top.P[v * 3 + 1], top.P[v * 3 + 2]);
                var grid = ShrinkWrap.NewGrid(tv, top.Tri);
                const float outside = 0.10f, maxIn = 0.06f;
                for (int v = 0; v < body.VertexCount; v++)
                {
                    if (limbV[v]) continue;
                    var p = new Vector3(body.P[v * 3], body.P[v * 3 + 1], body.P[v * 3 + 2]); var n = normals[v];
                    if (n.LengthSquared() < 0.5f) continue;
                    float t1 = ShrinkWrap.GridHit(grid, p + n * outside, -n, outside + maxIn);
                    if (t1 < 0 || t1 <= outside) continue;            // cloth outside the skin here, or no cloth at all
                    float d = Math.Min(maxIn, t1 - outside + margin);
                    insideTop[v] = true; pushed[v] = d;
                    P[v * 3] -= n.X * d; P[v * 3 + 1] -= n.Y * d; P[v * 3 + 2] -= n.Z * d;
                }
            }
            for (int round = 0; round <= rounds; round++)
            {
                var (B, ids) = gpu.RenderWithIds(cur);
                var need = new float[body.VertexCount];
                seen = new bool[body.TriCount];
                int pokePx = 0;
                for (int i = 0; i < ids.Length; i++)
                {
                    uint id = ids[i]; if (id == 0) continue;
                    int tri = (int)id - 1; if (tri >= body.TriCount) continue;
                    float b = B[i], t = T[i], c = C[i];
                    if (b >= Math.Min(t, c))                                // hidden here
                    {
                        if (round == 0 && t <= c) for (int k = 0; k < 3; k++) voteCovered[body.Tri[tri * 3 + k]]++;
                        continue;
                    }
                    seen[tri] = true;
                    if (!float.IsInfinity(t) && b > t - 0.02f)             // pokes through the cloth by (t - b)
                    {
                        pokePx++;
                        float d = (t - b) + margin;   // depth units are metres along the view; the push is along the normal (approximation)
                        for (int k = 0; k < 3; k++) { int v = body.Tri[tri * 3 + k]; if (d > need[v]) need[v] = d; if (round == 0) voteCovered[v]++; }
                    }
                    else if (round == 0)
                        for (int k = 0; k < 3; k++) voteClean[body.Tri[tri * 3 + k]]++;
                }
                if (round == 0)
                {
                    // skin seen clean in at least visFrac of its pixels never moves (an open jacket's chest is visible
                    // only from the front: pushed in, it looks dented)
                    float visFrac = float.TryParse(Environment.GetEnvironmentVariable("ARMFIT_VISFRAC"), System.Globalization.CultureInfo.InvariantCulture, out var vf) ? vf : 0.3f;
                    for (int v = 0; v < cleanVisible.Length; v++)
                    {
                        int tot = voteClean[v] + voteCovered[v];
                        cleanVisible[v] = (tot > 0 && voteClean[v] > visFrac * tot && !insideTop[v]) || limbV[v];
                    }
                    taperLimit = TaperLimits(body, cleanVisible, taperSlope);
                }
                pokeLeft.Add(pokePx);
                if (round == rounds || pokePx == 0) break;
                for (int v = 0; v < need.Length; v++)
                {
                    if (need[v] <= 0 || cleanVisible[v]) continue;
                    float step = Math.Min(need[v], Math.Min(maxPush, taperLimit[v]) - pushed[v]); if (step <= 0) continue;
                    pushed[v] += step;
                    P[v * 3] -= normals[v].X * step; P[v * 3 + 1] -= normals[v].Y * step; P[v * 3 + 2] -= normals[v].Z * step;
                }
            }
            // remove skin never seen in any pose or view (keep one ring around seen skin so edges stay closed)
            var vSeen = new bool[body.VertexCount];
            for (int i = 0; i < body.TriCount; i++) if (seen[i]) for (int k = 0; k < 3; k++) vSeen[body.Tri[i * 3 + k]] = true;
            var tris = new List<int>(); int dropped = 0;
            bool keepAll = Environment.GetEnvironmentVariable("ARMFIT_KEEPHIDDEN") == "1";   // dropping "hidden" skin can leave gaps
            if (keepAll) Array.Fill(seen, true);
            for (int i = 0; i < body.TriCount; i++)
            {
                int a = body.Tri[i * 3], b = body.Tri[i * 3 + 1], c = body.Tri[i * 3 + 2];
                if (seen[i] || vSeen[a] || vSeen[b] || vSeen[c]) { tris.Add(a); tris.Add(b); tris.Add(c); } else dropped++;
            }
            cur.Tri = tris.ToArray();
            // closed tops (long sleeves, hoodies): skin no camera ever sees cleanly in any pose cannot show, but it pokes
            // through where the top is tighter than any arm. Drop it, keeping a band of `band` rings around every vertex
            // that is ever seen cleanly (and the fixed hands / seams), so no cut edge can show at cuffs or collars.
            if (Environment.GetEnvironmentVariable("ARMFIT_CUTCOVERED") == "1")
            {
                int band = int.TryParse(Environment.GetEnvironmentVariable("ARMFIT_CUTBAND"), out var bb) ? bb : 2;
                var key = new int[body.VertexCount]; var byPos = new Dictionary<(int, int, int), int>();
                for (int v = 0; v < key.Length; v++) { var k = ((int)Math.Round(body.P[v * 3] * 2000), (int)Math.Round(body.P[v * 3 + 1] * 2000), (int)Math.Round(body.P[v * 3 + 2] * 2000)); if (!byPos.TryGetValue(k, out var gi)) byPos[k] = gi = byPos.Count; key[v] = gi; }
                var safe = new bool[byPos.Count];
                for (int v = 0; v < key.Length; v++) if ((voteClean[v] > 0 && !insideTop[v]) || limbV[v]) safe[key[v]] = true;
                var adj = new List<int>[byPos.Count]; for (int i = 0; i < adj.Length; i++) adj[i] = new List<int>(6);
                for (int i = 0; i < body.Tri.Length; i += 3) for (int e = 0; e < 3; e++) { int a = key[body.Tri[i + e]], b = key[body.Tri[i + (e + 1) % 3]]; adj[a].Add(b); adj[b].Add(a); }
                for (int r = 0; r < band; r++) { var grow = (bool[])safe.Clone(); for (int v = 0; v < safe.Length; v++) if (safe[v]) foreach (var u in adj[v]) grow[u] = true; safe = grow; }
                var cut = new List<int>(); int cutN = 0;
                for (int i = 0; i < cur.Tri.Length; i += 3)
                {
                    int a = cur.Tri[i], b = cur.Tri[i + 1], c = cur.Tri[i + 2];
                    if (!safe[key[a]] && !safe[key[b]] && !safe[key[c]]) { cutN++; continue; }
                    cut.Add(a); cut.Add(b); cut.Add(c);
                }
                cur.Tri = cut.ToArray(); dropped += cutN;
            }
            return new Result { Mesh = cur, Kept = cur.Tri.Length / 3, Total = body.TriCount, DroppedHidden = dropped,
                MovedVerts = pushed.Count(x => x > 0), MaxPush = pushed.Max(), PokeLeftPerRound = pokeLeft.ToArray() };
        }
    }
}
