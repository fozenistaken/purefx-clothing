using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>An arm kept at its own size under a tight top: the skin the top covers is moved in along its normals until
    /// the cloth lies `clear` metres over it, measured in the rest pose and every captured game pose (the worst one
    /// decides). A compression tee's sleeve hugs a normal arm; measured in the rest pose only, the skin still came through
    /// the back of the sleeve with the arms down.</summary>
    public static class FitArm
    {
        /// <summary>Goes up when Make moves the skin differently: fitted torsos of an earlier version are made again.</summary>
        public const string Version = "3";

        public static (int moved, float most) Make(string armPath, string topPath, string outPath, double clear, IReadOnlyList<Pose> poses, bool keepEdges = false, MeshBin cloth = null, bool coveredEdgesMove = false)
        {
            var arm = Studio.LoadYdd(armPath, null); var top = cloth == null ? Studio.LoadYdd(topPath, null) : new List<Geo> { AsGeo(cloth, false) };
            var need = Needs(arm, top, clear, poses, keepEdges, coveredEdgesMove);
            if (keepEdges && !coveredEdgesMove) DrawIslandsIn(arm, top, clear, poses, need);
            if (keepEdges) KeepOpening(arm, top, poses, need);
            // into the arm model, every level of detail, by rest position (copies of one vertex move together)
            var (d, e) = Studio.ReadResource(armPath); var yd = new YddFile(); yd.Load(d, e);
            int moved = 0; float most = 0;
            foreach (var dr in yd.Drawables) foreach (var m in dr.AllModels) foreach (var g in m.Geometries)
            {
                var vd = g.VertexData; if (GloveLayer.Off((uint)vd.Info.Flags, (ulong)vd.Info.Types, 3) < 0) continue;
                for (int v = 0; v < vd.VertexCount; v++)
                {
                    var p = vd.GetVector3(v, 0); if (!need.TryGetValue(RK(p.X, p.Y, p.Z), out var down)) continue;
                    var n = vd.GetVector3(v, 3); if (n.LengthSquared() < 1e-6f) continue; n.Normalize();
                    down = Math.Min(down, coveredEdgesMove ? 0.03f : Far); vd.SetVector3(v, 0, p - n * down); moved++; most = Math.Max(most, down);
                }
            }
            SafeFile.WriteAllBytes(outPath, yd.Save());
            return (moved, most);
        }

        /// <summary>The same fit on a torso mesh (bind pose, skeleton bone indices) against a cloth mesh; the skin moves in
        /// along the mesh's own outward normals; where free is below 1 (seen skin) the move is held to 4 mm, and to nothing
        /// inside the top's opening (null = all).</summary>
        public static MeshBin Push(MeshBin arm, MeshBin cloth, double clear, IReadOnlyList<Pose> poses, double[] free, bool[] opening, out int moved, out float most)
        {
            var ag = AsGeo(arm, true); var need = Needs(new List<Geo> { ag }, new List<Geo> { AsGeo(cloth, false) }, clear, poses, true, true);
            return MoveIn(arm, ag, need, free, opening, out moved, out most);
        }

        static MeshBin MoveIn(MeshBin arm, Geo at, Dictionary<(int, int, int), float> need, double[] free, bool[] opening, out int moved, out float most)
        {
            var outP = (double[])arm.P.Clone(); moved = 0; most = 0;
            for (int v = 0; v < arm.VC; v++)
            {
                if (!need.TryGetValue(RK(at.P[v * 3], at.P[v * 3 + 1], at.P[v * 3 + 2]), out var down)) continue;
                if (free != null) down = Held(down, free[v], opening[v]);
                if (down <= 1e-5f) continue;
                down = Math.Min(down, 0.03f); for (int k = 0; k < 3; k++) outP[v * 3 + k] -= at.N[v * 3 + k] * down; moved++; most = Math.Max(most, down);
            }
            return new MeshBin { VC = arm.VC, P = outP, I = arm.I, W = arm.W, T = arm.T };
        }

        /// <summary>Skin seen through an opening moves at most 4 mm: enough to stay inside a cuff that clips the arm when
        /// running, too little to open a gap inside the hem. The body's skin in the opening does not move.</summary>
        static float Held(float down, double free, bool opening) => (float)(free * down + (1 - free) * (opening ? 0 : Math.Min(down, 0.004)));

        /// <summary>Takes the skin of the top's opening (in idle) out of `need`. Skin that moves in can open a view on skin the
        /// cloth hid, so it is looked at again after the move, up to three rounds. Other seen skin still moves: on a torso that
        /// pokes through its top it is a poke.</summary>
        static void KeepOpening(List<Geo> arm, List<Geo> top, IReadOnlyList<Pose> poses, Dictionary<(int, int, int), float> need)
        {
            var idle = poses.FirstOrDefault(p => p.Name == "idle"); if (idle == null) return;
            var skin = Joined(arm); var cloth = Joined(top); var at = AsGeo(skin, true); var opening = new bool[skin.VC]; var free = Enumerable.Repeat(1.0, skin.VC).ToArray(); var now = skin;
            for (int round = 0; round < 3; round++)
            {
                Free(now, cloth, idle, out var more); int known = opening.Count(x => x); for (int v = 0; v < skin.VC; v++) opening[v] |= more[v];
                if (opening.Count(x => x) == known) break;
                free = Away(skin, opening); now = MoveIn(skin, at, need, free, opening, out _, out _);
            }
            var held = new Dictionary<(int, int, int), float>();
            for (int v = 0; v < skin.VC; v++)
            {
                var key = RK(at.P[v * 3], at.P[v * 3 + 1], at.P[v * 3 + 2]); if (!need.TryGetValue(key, out var down)) continue;
                down = (float)free[v] * down; held[key] = held.TryGetValue(key, out var other) ? Math.Min(other, down) : down;
            }
            foreach (var (key, down) in held) need[key] = down;
        }

        /// <summary>A chest can lie further outside a closed top than the fit looks. Such skin shows as an island in the cloth:
        /// seen in idle, apart from the neckline and the arms, cloth behind most of it. There the fit looks up to Far.</summary>
        static void DrawIslandsIn(List<Geo> arm, List<Geo> top, double clear, IReadOnlyList<Pose> poses, Dictionary<(int, int, int), float> need)
        {
            var idle = poses.FirstOrDefault(p => p.Name == "idle"); if (idle == null) return;
            var skin = Joined(arm); var cloth = Joined(top); var at = AsGeo(skin, true); var cg = AsGeo(cloth, false); Studio.Pose(new[] { at }, idle); Studio.Pose(new[] { cg }, idle);
            var over = new RayMesh(new MeshBin { VC = cloth.VC, P = cg.PP.Select(x => (double)x).ToArray(), I = cloth.I, W = cloth.W, T = cloth.T });
            V3 At(float[] a, int v) => new(a[v * 3], a[v * 3 + 1], a[v * 3 + 2]);
            var P = Nd.Pts(skin.P); var weld = new Welded(P, skin.T).Inv; double height = skin.T.Max(v => P[v].Z);
            var seen = new bool[skin.VC]; var backed = new bool[skin.VC];
            Nd.ParallelFor(skin.VC, v =>
            {
                V3 p = At(at.PP, v), n = At(at.PN, v).Norm(); if (!Seen(p - n * 0.0005, n, over)) return;
                seen[v] = true; backed[v] = !double.IsInfinity(over.Hit(p, -n, Far));
            });
            var near = new Dictionary<int, List<int>>();
            for (int t = 0; t < skin.TC; t++) for (int s = 0; s < 3; s++) { int a = skin.T[t * 3 + s], b = skin.T[t * 3 + (s + 1) % 3]; if (seen[a] && seen[b]) { Link(weld[a], b); Link(weld[b], a); } }
            void Link(int from, int to) { if (!near.TryGetValue(from, out var l)) near[from] = l = new(); l.Add(to); }
            var island = new bool[skin.VC]; var done = new HashSet<int>();
            foreach (int first in skin.T.Distinct().Where(v => seen[v]))
            {
                if (!done.Add(weld[first])) continue;
                var part = new List<int> { first };
                for (int k = 0; k < part.Count; k++) if (near.TryGetValue(weld[part[k]], out var l)) foreach (int v in l) if (done.Add(weld[v])) part.Add(v);
                if (part.Any(v => P[v].Z > height - 0.15 || ArmShare(skin, v) >= 0.1) || part.Count(v => backed[v]) * 2 <= part.Count) continue;
                foreach (int v in part) island[v] = true;
            }
            if (!island.Any(x => x)) return;
            var deep = Needs(arm, top, clear, poses, true, false, Far); var apart = Away(skin, island);
            for (int v = 0; v < skin.VC; v++)
            {
                var key = RK(at.P[v * 3], at.P[v * 3 + 1], at.P[v * 3 + 2]); if (apart[v] >= 1 || !deep.TryGetValue(key, out var down)) continue;
                need[key] = Math.Max(need.GetValueOrDefault(key), (float)(1 - apart[v]) * down);
            }
        }

        internal static MeshBin Joined(List<Geo> parts)
        {
            var m = new MeshBin { VC = parts.Sum(g => g.VC), P = parts.SelectMany(g => g.P).Select(x => (double)x).ToArray(), I = parts.SelectMany(g => g.BI).ToArray(), W = parts.SelectMany(g => g.BW).ToArray() };
            int first = 0; var tris = new List<int>(); foreach (var g in parts) { tris.AddRange(g.T.Select(v => v + first)); first += g.VC; }
            m.T = tris.ToArray(); return m;
        }

        /// <summary>A thin arm for a top: ThinArm in the bind pose, then Push over the poses. Skin seen through the top's
        /// openings in idle keeps its size (Free). Thinning can open a gap inside a loose hem and show skin the cuff hid on
        /// the full arm, so the seen skin is looked for again on the thin arm and kept too, up to three rounds.</summary>
        public static MeshBin Thin(MeshBin arm, MeshBin top, IReadOnlyList<Pose> poses, out string info, double margin = 0.006)
        {
            var idle = poses.First(p => p.Name == "idle"); var free = Free(arm, top, idle, out var opening);
            for (int round = 1; ; round++)
            {
                var thin = ThinArm.Make(arm, top, out info, margin, free: free);
                var o = Push(thin, top, 0.004, poses, free, opening, out var moved, out var most);
                var now = Free(o, top, idle, out var more); int kept = 0;
                for (int v = 0; v < free.Length; v++) { opening[v] |= more[v]; if (now[v] < free[v] - 0.05) { free[v] = now[v]; kept++; } }
                info += $"; {moved} vertices pushed in for the poses (at most {most * 1000:F1} mm)";
                if (kept == 0 || round == 3) { info += $"; skin seen through openings kept in {round} round{(round > 1 ? "s" : "")}"; return o; }
            }
        }

        /// <summary>Per vertex, how far (0..1) the skin may move: 0 where it is seen in the pose through an opening of the
        /// cloth (looked at level and from 40 degrees above, as people stand around), rising to 1 at 1.5 cm from such skin,
        /// so no gap opens inside a sleeve's hem. Skin lying outside the cloth (a poke) does not count as seen.</summary>
        public static double[] Free(MeshBin arm, MeshBin cloth, Pose pose, out bool[] opening, List<(V3 at, V3 n, double area)> shown = null)
        {
            var ag = AsGeo(arm, true); var cg = AsGeo(cloth, false); Studio.Pose(new[] { ag }, pose); Studio.Pose(new[] { cg }, pose);
            var rm = new RayMesh(new MeshBin { VC = cloth.VC, P = cg.PP.Select(x => (double)x).ToArray(), I = cloth.I, W = cloth.W, T = cloth.T });
            var dirs = new List<V3>();
            foreach (var up in new[] { 0.0, 40.0 })
                for (int a = 0; a < 360; a += 45)
                { double r = a * Math.PI / 180, e = up * Math.PI / 180; dirs.Add(new V3(Math.Cos(r) * Math.Cos(e), Math.Sin(r) * Math.Cos(e), Math.Sin(e))); }
            var used = new bool[arm.VC]; foreach (var v in arm.T) used[v] = true;
            var seen = new bool[arm.VC];
            Nd.ParallelFor(arm.VC, v =>
            {
                if (!used[v]) return;
                var p = new V3(ag.PP[v * 3], ag.PP[v * 3 + 1], ag.PP[v * 3 + 2]); var n = new V3(ag.PN[v * 3], ag.PN[v * 3 + 1], ag.PN[v * 3 + 2]);
                if (!double.IsInfinity(rm.Hit(p, -n, 0.03))) return;
                foreach (var d in dirs) if (d.Dot(n) > 0.1 && double.IsInfinity(rm.Hit(p + n * 0.001, d, 2))) { seen[v] = true; return; }
            });
            opening = Opening(arm, ag, rm, seen, shown); for (int v = 0; v < arm.VC; v++) seen[v] |= opening[v];
            return Away(arm, seen);
        }

        /// <summary>Per vertex 0 on the kept skin, rising to 1 at 1.5 cm from it.</summary>
        static double[] Away(MeshBin arm, bool[] kept)
        {
            var at = Enumerable.Range(0, arm.VC).Where(v => kept[v]).Select(v => new V3(arm.P[v * 3], arm.P[v * 3 + 1], arm.P[v * 3 + 2])).ToArray();
            var free = new double[arm.VC];
            Nd.ParallelFor(arm.VC, v =>
            {
                var p = new V3(arm.P[v * 3], arm.P[v * 3 + 1], arm.P[v * 3 + 2]); double near = double.MaxValue;
                foreach (var q in at) { var d = q - p; near = Math.Min(near, d.Dot(d)); }
                free[v] = Math.Clamp(Math.Sqrt(near) / 0.015, 0, 1);
            });
            return free;
        }

        /// <summary>The body's skin a game camera sees in the top's opening (level up to 75 degrees above). The body's
        /// triangles are large, one can show its middle with every corner under a lapel, so they are looked at in points across
        /// them. An opening is reached from the neck or a bare arm over open skin; what shows elsewhere is skin poking through.
        /// Cloth tucked into the skin along the opening's edge is made that way: the skin over it, up to the neck or within 3 cm
        /// of the open skin, belongs to the opening. A patch larger than the open skin is a tight top under the skin, and one
        /// at an arm that is not bare is the fold of an armpit: both are pokes. When 500 cm2 of open skin or
        /// more has cloth up to 6 cm behind a fifth of it as well, the top is closed and the whole chest lies outside it. Many
        /// tops close their opening with a sheet of cloth behind the skin (Sheet deep or more, from the neck, off the arms): all
        /// the skin over it is the opening. A dress with bare shoulders has such a sheet under the upper arms too: there the
        /// triangles that show half or more, with the sheet at least half of Sheet behind them, belong to the opening with all
        /// their corners. Cloth within half a millimetre of the skin covers it.</summary>
        static bool[] Opening(MeshBin arm, Geo posed, RayMesh cloth, bool[] seen, List<(V3 at, V3 n, double area)> shown = null)
        {
            V3 At(float[] a, int v) => new(a[v * 3], a[v * 3 + 1], a[v * 3 + 2]);
            var P = Nd.Pts(arm.P); var weld = new Welded(P, arm.T).Inv;
            double Size(int[] c) => (P[c[1]] - P[c[0]]).Cross(P[c[2]] - P[c[0]]).Len / 2;
            var onArm = Enumerable.Range(0, arm.VC).Select(v => ArmShare(arm, v) >= 0.4).ToArray();
            var all = Enumerable.Range(0, arm.TC).Select(t => new[] { arm.T[t * 3], arm.T[t * 3 + 1], arm.T[t * 3 + 2] }).ToArray();
            var body = all.Where(c => c.Any(v => !onArm[v])).ToArray(); var bareArm = BareArm(all.Where(c => c.All(v => onArm[v] && seen[v])).ToArray(), weld, Size);
            var bare = new List<(V3 at, V3 n)>[body.Length]; var tucked = new List<(V3 at, V3 n, double deep)>[body.Length];
            Nd.ParallelFor(body.Length, i =>
            {
                bare[i] = new(); tucked[i] = new();
                foreach (var w in Across)
                {
                    V3 p = default, n = default; for (int k = 0; k < 3; k++) { p += At(posed.PP, body[i][k]) * w[k]; n += At(posed.PN, body[i][k]) * w[k]; }
                    n = n.Norm(); if (!Seen(p - n * 0.0005, n, cloth)) continue;
                    double deep = cloth.Hit(p, -n, 0.03); if (double.IsInfinity(deep)) bare[i].Add((p, n)); else tucked[i].Add((p, n, deep));
                }
            });
            double Area(int i, int shown) => Size(body[i]) * shown / Across.Length;
            double top = arm.T.Max(v => P[v].Z); bool Neck(int v) => P[v].Z > top - 0.05 && Math.Abs(P[v].X) < 0.1;
            var around = Enumerable.Range(0, body.Length).SelectMany(i => body[i].Select(v => (i, at: weld[v]))).ToLookup(x => x.at, x => x.i);
            var reached = new bool[body.Length]; var next = new Queue<int>();
            void Reach(int i) { if (!reached[i] && bare[i].Count > 0) { reached[i] = true; next.Enqueue(i); } }
            for (int i = 0; i < body.Length; i++) if (body[i].Any(v => onArm[v] ? bareArm.Contains(weld[v]) : Neck(v))) Reach(i);
            while (next.TryDequeue(out int i)) foreach (int v in body[i]) foreach (int j in around[weld[v]]) Reach(j);
            var open = Enumerable.Range(0, body.Length).Where(i => reached[i]).ToArray(); var skin = open.SelectMany(i => bare[i]).ToArray(); double size = open.Sum(i => Area(i, bare[i].Count));
            var done = new bool[body.Length]; var edge = new bool[body.Length]; var poke = new bool[body.Length]; var shoulder = new bool[body.Length];
            for (int first = 0; first < body.Length; first++)
            {
                if (done[first] || tucked[first].Count == 0) continue;
                var patch = new List<int> { first }; done[first] = true;
                for (int k = 0; k < patch.Count; k++) foreach (int v in body[patch[k]]) foreach (int j in around[weld[v]]) if (!done[j] && tucked[j].Count > 0) { done[j] = true; patch.Add(j); }
                var arms = patch.SelectMany(i => body[i]).Where(v => ArmShare(arm, v) >= 0.1).ToArray();
                bool neckline = patch.Any(i => body[i].Any(Neck)); var deep = patch.SelectMany(i => tucked[i]).Select(x => x.deep).Order().ToArray();
                bool sheet = neckline && deep[deep.Length / 2] >= Sheet, touches = patch.Any(i => body[i].Any(v => around[weld[v]].Any(j => reached[j]))); double under = patch.Sum(i => Area(i, tucked[i].Count));
                if (sheet && arms.Length * 20 <= patch.Count) { foreach (int i in patch) edge[i] = true; continue; }
                if (sheet && touches && under <= size) { foreach (int i in patch) if ((bare[i].Count + tucked[i].Count) * 2 >= Across.Length && tucked[i].Average(x => x.deep) >= Sheet / 2) edge[i] = shoulder[i] = true; continue; }
                if (size > 0.05 && under > size && skin.Count(x => cloth.Hit(x.at, -x.n, 0.06) <= 0.06) * 5 > skin.Length) return new bool[arm.VC];
                if (!touches || under > size || arms.Length > 0 && !arms.Any(v => bareArm.Contains(weld[v]))) { foreach (int i in patch) poke[i] = true; continue; }
                Nd.ParallelFor(patch.Count, k => { int i = patch[k]; edge[i] = neckline && body[i].Any(v => P[v].Z > top - 0.15) || tucked[i].Any(p => skin.Any(q => (q.at - p.at).Len < 0.03)); });
            }
            var opening = new bool[arm.VC];
            for (int i = 0; i < body.Length; i++) if (reached[i] && !poke[i] || edge[i])
            {
                foreach (int v in body[i]) if (!onArm[v] || shoulder[i]) opening[v] = true;
                if (shown == null) continue;
                if (reached[i]) shown.AddRange(bare[i].Select(x => (x.at, x.n, Area(i, 1)))); if (edge[i]) shown.AddRange(tucked[i].Select(x => (x.at, x.n, Area(i, 1))));
            }
            return opening;
        }

        /// <summary>Per arm the skin (m2) that `body` shows in the top's opening, not hidden by the head, and the arm has not
        /// within a centimetre of it. The arm score can't see it: a sheet of cloth behind the opening hides the hole. `solid`
        /// is the cloth without its see-through parts: skin behind those counts too, up to Under below its place, because a
        /// fitted body is pressed in there.</summary>
        public static double[] Missing(MeshBin body, MeshBin cloth, MeshBin head, Pose pose, IEnumerable<MeshBin> arms, MeshBin solid = null)
        {
            RayMesh Posed(MeshBin m) { var g = AsGeo(m, false); Studio.Pose(new[] { g }, pose); return new RayMesh(new MeshBin { VC = m.VC, P = g.PP.Select(x => (double)x).ToArray(), I = m.I, W = m.W, T = m.T }); }
            var shown = new List<(V3 at, V3 n, double area)>(); Free(body, cloth, pose, out _, shown); var face = Posed(head); var top = Posed(cloth);
            var open = shown.Where(x => Seen(x.at - x.n * 0.0005, x.n, face, top)).ToArray(); var behind = solid == null ? open[..0] : Behind(body, pose, face, top, Posed(solid));
            return arms.Select(arm =>
            {
                var skin = Posed(arm); double Lacks((V3 at, V3 n, double area)[] of, double deep) => of.Where(x => skin.Hit(x.at + x.n * 0.01, -x.n, 0.01 + deep) > 0.01 + deep).Sum(x => x.area);
                return Lacks(open, 0.01) + Lacks(behind, Under);
            }).ToArray();
        }

        /// <summary>The corners of bare arms: seen arm skin in pieces of at least `least` (m2). A fold of the sleeve deep inside
        /// the arm shows skin too, a few square centimetres of it.</summary>
        internal static HashSet<int> BareArm(int[][] shown, int[] weld, Func<int[], double> size, double least = 0.015)
        {
            var bare = new HashSet<int>(); var around = Enumerable.Range(0, shown.Length).SelectMany(i => shown[i].Select(v => (i, at: weld[v]))).ToLookup(x => x.at, x => x.i); var done = new bool[shown.Length];
            for (int first = 0; first < shown.Length; first++)
            {
                if (done[first]) continue; var piece = new List<int> { first }; done[first] = true;
                for (int k = 0; k < piece.Count; k++) foreach (int v in shown[piece[k]]) foreach (int j in around[weld[v]]) if (!done[j]) { done[j] = true; piece.Add(j); }
                if (piece.Sum(i => size(shown[i])) >= least) bare.UnionWith(piece.SelectMany(i => shown[i]).Select(v => weld[v]));
            }
            return bare;
        }

        /// <summary>The opening's vertices in the bind pose, no arm bare.</summary>
        public static int[] Opening(MeshBin arm, MeshBin cloth)
        {
            var posed = AsGeo(arm, true); posed.PP = posed.P; posed.PN = posed.N;
            var opening = Opening(arm, posed, new RayMesh(cloth), new bool[arm.VC]); return Enumerable.Range(0, arm.VC).Where(v => opening[v]).ToArray();
        }

        /// <summary>The body's skin that shows only through see-through cloth.</summary>
        static (V3 at, V3 n, double area)[] Behind(MeshBin body, Pose pose, RayMesh face, RayMesh top, RayMesh solid)
        {
            var g = AsGeo(body, true); Studio.Pose(new[] { g }, pose); V3 At(float[] a, int v) => new(a[v * 3], a[v * 3 + 1], a[v * 3 + 2]);
            var found = new (V3 at, V3 n, double area)[body.TC];
            Nd.ParallelFor(body.TC, t =>
            {
                V3 a = At(g.PP, body.T[t * 3]), b = At(g.PP, body.T[t * 3 + 1]), c = At(g.PP, body.T[t * 3 + 2]), p = (a + b + c) * (1 / 3.0), n = (At(g.PN, body.T[t * 3]) + At(g.PN, body.T[t * 3 + 1]) + At(g.PN, body.T[t * 3 + 2])).Norm();
                if (!Seen(p - n * 0.0005, n, face, top) && Seen(p - n * 0.0005, n, face, solid)) found[t] = (p, n, (b - a).Cross(c - a).Len / 2);
            });
            return found.Where(x => x.area > 0).ToArray();
        }

        const double Sheet = 0.009;
        const double Under = 0.04;
        const float Far = 0.05f;
        static readonly V3[] Views = (from up in new[] { 0.0, 25.0, 50.0, 75.0 } from a in Enumerable.Range(0, 16) let r = a * Math.PI / 8 let e = up * Math.PI / 180 select new V3(Math.Cos(r) * Math.Cos(e), Math.Sin(r) * Math.Cos(e), Math.Sin(e))).ToArray();
        static bool Seen(V3 p, V3 n, params RayMesh[] behind) => Views.Any(d => d.Dot(n) > 0.1 && behind.All(m => double.IsInfinity(m.Hit(p, d, 2))));
        static readonly double[][] Across = { new[] { 1 / 3.0, 1 / 3.0, 1 / 3.0 }, new[] { 0.8, 0.1, 0.1 }, new[] { 0.1, 0.8, 0.1 }, new[] { 0.1, 0.1, 0.8 }, new[] { 0.45, 0.45, 0.1 }, new[] { 0.45, 0.1, 0.45 }, new[] { 0.1, 0.45, 0.45 } };

        /// <summary>How much of a vertex follows the arm (upper arm to hand), 0..1.</summary>
        internal static double ArmShare(MeshBin m, int v)
        {
            double s = 0; for (int k = 0; k < 4; k++) if (m.I[v * 4 + k] is >= 40 and <= 66 or >= 69 and <= 96) s += m.W[v * 4 + k];
            return s / 255;
        }

        internal static Geo AsGeo(MeshBin m, bool normals)
        {
            var g = new Geo { P = m.P.Select(x => (float)x).ToArray(), N = new float[m.VC * 3], BI = m.I, BW = m.W, T = m.T };
            if (!normals) return g;
            var P = Nd.Pts(m.P); var N = Nd.VertexNormals(P, m.T);
            V3 mean = default; foreach (var p in P) mean += p; mean = mean * (1.0 / P.Length);
            double sgn = 0; for (int v = 0; v < P.Length; v++) sgn += N[v].Dot(P[v] - mean);
            for (int v = 0; v < P.Length; v++) { var n = sgn < 0 ? -N[v] : N[v]; g.N[v * 3] = (float)n.X; g.N[v * 3 + 1] = (float)n.Y; g.N[v * 3 + 2] = (float)n.Z; }
            return g;
        }

        static (int, int, int) RK(float x, float y, float z) => ((int)MathF.Round(x * 5000), (int)MathF.Round(y * 5000), (int)MathF.Round(z * 5000));

        /// <summary>Rest position -> how far in that skin must move.</summary>
        static Dictionary<(int, int, int), float> Needs(List<Geo> arm, List<Geo> top, double clear, IReadOnlyList<Pose> poses, bool keepEdges, bool coveredEdgesMove, float reach = 0.025f)
        {
            var need = new Dictionary<(int, int, int), float>();
            var under = new HashSet<(int, int, int)>(); 
            foreach (var pose in new Pose[] { null }.Concat(poses))
            {
                if (pose != null) { Studio.Pose(arm, pose); Studio.Pose(top, pose); }
                Vector3 V(Geo g, int v, bool nrm = false) { var a = pose == null ? (nrm ? g.N : g.P) : (nrm ? g.PN : g.PP); return new Vector3(a[v * 3], a[v * 3 + 1], a[v * 3 + 2]); }
                var tris = new List<(Vector3 a, Vector3 b, Vector3 c)>();
                foreach (var g in top) for (int k = 0; k + 2 < g.T.Length; k += 3) tris.Add((V(g, g.T[k]), V(g, g.T[k + 1]), V(g, g.T[k + 2])));
                const float Cell = 0.02f;
                (int, int, int) GK(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));
                var grid = new Dictionary<(int, int, int), List<int>>();
                for (int t = 0; t < tris.Count; t++)
                {
                    var (a, b, c) = tris[t]; var lo = GK(Vector3.Min(a, Vector3.Min(b, c))); var hi = GK(Vector3.Max(a, Vector3.Max(b, c)));
                    for (int x = lo.Item1; x <= hi.Item1; x++) for (int y = lo.Item2; y <= hi.Item2; y++) for (int z = lo.Item3; z <= hi.Item3; z++)
                    { if (!grid.TryGetValue((x, y, z), out var l)) grid[(x, y, z)] = l = new(); l.Add(t); }
                }
                foreach (var g in arm)
                    for (int v = 0; v < g.VC; v++)
                    {
                        var p = V(g, v); var n = V(g, v, true); if (n.LengthSquared() < 1e-12f) continue; n.Normalize();
                        // the cloth along this skin's normal: the nearest crossing of the line within 2.5 cm either way
                        float best = float.NaN; var seen = new HashSet<int>(); bool covered = false;
                        foreach (var ahead in keepEdges && pose == null ? new[] { 0f, 0.03f, 0.06f } : new[] { 0f })
                        {
                            var (cx, cy, cz) = GK(p + n * ahead);
                            for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                                if (grid.TryGetValue((cx + i, cy + j, cz + k), out var l))
                                    foreach (var t in l)
                                    {
                                        if (!seen.Add(t)) continue;
                                        var (a, b, c) = tris[t];
                                        var e1 = b - a; var e2 = c - a; var h = Vector3.Cross(n, e2); float det = Vector3.Dot(e1, h); if (MathF.Abs(det) < 1e-12f) continue;
                                        if (keepEdges && Vector3.Dot(Vector3.Cross(e1, e2), n) <= 0) continue;
                                        float f = 1 / det; var sv = p - a; float u = f * Vector3.Dot(sv, h); if (u < 0 || u > 1) continue;
                                        var qv = Vector3.Cross(sv, e1); float w = f * Vector3.Dot(n, qv); if (w < 0 || u + w > 1) continue;
                                        float tt = f * Vector3.Dot(e2, qv); if (tt >= -reach && tt <= 0.08f) covered = true;
                                        if (tt < -reach || tt > 0.025f) continue;
                                        if (float.IsNaN(best) || MathF.Abs(tt) < MathF.Abs(best)) best = tt;
                                    }
                        }
                        if (pose == null && covered) under.Add(RK(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]));
                        if (float.IsNaN(best)) continue;
                        var key = RK(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]); if (keepEdges && !under.Contains(key)) continue;
                        if (best >= clear) continue;
                        float down = (float)clear - best;
                        if (!need.TryGetValue(key, out var old) || old < down) need[key] = down;
                    }
            }
            if (keepEdges)
            {
                var edges = new Dictionary<((int, int, int), (int, int, int)), int>(); var at = new Dictionary<(int, int, int), Vector3>();
                foreach (var g in arm)
                    for (int k = 0; k + 2 < g.T.Length; k += 3)
                        for (int s = 0; s < 3; s++)
                        {
                            int a = g.T[k + s], b = g.T[k + (s + 1) % 3];
                            var ka = RK(g.P[a * 3], g.P[a * 3 + 1], g.P[a * 3 + 2]); var kb = RK(g.P[b * 3], g.P[b * 3 + 1], g.P[b * 3 + 2]);
                            at[ka] = new Vector3(g.P[a * 3], g.P[a * 3 + 1], g.P[a * 3 + 2]); at[kb] = new Vector3(g.P[b * 3], g.P[b * 3 + 1], g.P[b * 3 + 2]);
                            var key = ka.CompareTo(kb) < 0 ? (ka, kb) : (kb, ka); edges[key] = edges.GetValueOrDefault(key) + 1;
                        }
                var next = edges.Keys.SelectMany(x => new[] { (a: x.Item1, b: x.Item2), (a: x.Item2, b: x.Item1) }).ToLookup(x => x.a, x => x.b);
                for (int round = 0; round < 4; round++)
                {
                    var was = new Dictionary<(int, int, int), float>(need);
                    foreach (var key in under)
                    {
                        float sum = 0; int count = 0; foreach (var o in next[key]) { sum += was.GetValueOrDefault(o); count++; }
                        if (count > 0 && sum / count > was.GetValueOrDefault(key)) need[key] = sum / count;
                    }
                }
                foreach (var g in arm)
                    for (int v = 0; v < g.VC; v++)
                    {
                        int hand = 0; for (int k = 0; k < 4; k++) if (g.BI[v * 4 + k] is >= 42 and <= 64 or >= 71 and <= 93) hand += g.BW[v * 4 + k];
                        var key = RK(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]);
                        if (hand > 0 && need.TryGetValue(key, out var push)) need[key] = push * Math.Clamp(1 - hand / 128f, 0, 1);
                    }
                var open = edges.Where(x => x.Value == 1).SelectMany(x => new[] { x.Key.Item1, x.Key.Item2 }).Distinct().Where(x => !coveredEdgesMove || !under.Contains(x)).Select(x => at[x]).ToArray();
                foreach (var key in need.Keys.ToList())
                {
                    if (!at.TryGetValue(key, out var p)) continue;
                    float near = float.MaxValue; foreach (var o in open) near = Math.Min(near, Vector3.DistanceSquared(p, o));
                    need[key] *= Math.Clamp(MathF.Sqrt(near) / 0.02f, 0, 1);
                }
            }
            return need;
        }
    }
}
