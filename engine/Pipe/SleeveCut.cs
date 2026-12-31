using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>
    /// Finishes the arm for the tops that wear it. The skin deep inside a sleeve goes, as on the game's own arms for sleeved
    /// tops: a fitted arm follows its sleeve in the poses it was fitted to, and when the upper arm twists without its roll bone
    /// (a stumble, a ragdoll) that skin turns out through the cloth. The skin that stays inside the hem gets the arm's own size
    /// back where the cloth leaves room: a thinned arm looks torn off to a camera that looks up into a loose sleeve.
    /// Elsewhere on the body only the skin that comes through a top goes, as at the armpits of a jacket.
    /// </summary>
    public static class SleeveCut
    {
        /// <summary>Goes up when the result changes: exported arms are finished again.</summary>
        public const string Version = "2";

        /// <summary>How far the skin goes on inside a sleeve, a glove or a hem (metres).</summary>
        const double Inside = 0.03;
        /// <summary>The smallest patch of seen skin that counts as bare (m2).</summary>
        const double Patch = 0.0002;
        /// <summary>The smallest opening (m2). A smaller patch of skin without cloth close behind it is the edge of skin that comes through.</summary>
        const double Opening = 0.003;
        /// <summary>Half the width of a neckline (metres); the armpits lie outside it.</summary>
        const double Collar = 0.12;
        const double OnArm = 0.1;
        static readonly V3[] Views = (from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 } where x != 0 || y != 0 || z != 0 select new V3(x, y, z).Norm()).ToArray();

        static bool Seen(RayMesh cloth, V3 p, V3 n) => Views.Any(d => d.Dot(n) > 0.1 && double.IsInfinity(cloth.Hit(p + n * 0.001, d, 2)));

        /// <summary>The skin that is bare in a pose under one of the tops. Skin with cloth up to 3 cm behind it pokes through and
        /// is not bare, nor is a patch smaller than Patch.</summary>
        static V3[] Bare(MeshBin arm, IEnumerable<MeshBin> tops, IReadOnlyList<Pose> poses)
        {
            var P = Nd.Pts(arm.P); var weld = new Welded(P, arm.T).Inv; var skin = FitArm.AsGeo(arm, true); var bare = new HashSet<int>();
            var all = Enumerable.Range(0, arm.TC).Select(t => new[] { arm.T[t * 3], arm.T[t * 3 + 1], arm.T[t * 3 + 2] }).ToArray();
            foreach (var top in tops)
            {
                var cloth = FitArm.AsGeo(top, false);
                foreach (var pose in poses)
                {
                    Studio.Pose(new[] { skin }, pose); Studio.Pose(new[] { cloth }, pose); var seen = new bool[arm.VC];
                    var over = new RayMesh(new MeshBin { VC = top.VC, P = cloth.PP.Select(x => (double)x).ToArray(), I = top.I, W = top.W, T = top.T });
                    Nd.ParallelFor(arm.VC, v =>
                    {
                        V3 p = new(skin.PP[v * 3], skin.PP[v * 3 + 1], skin.PP[v * 3 + 2]), n = new(skin.PN[v * 3], skin.PN[v * 3 + 1], skin.PN[v * 3 + 2]);
                        seen[v] = over.Hit(p, -n, 0.03) > 0.03 && Seen(over, p, n);
                    });
                    bare.UnionWith(FitArm.BareArm(all.Where(c => c.All(v => seen[v])).ToArray(), weld, c => (P[c[1]] - P[c[0]]).Cross(P[c[2]] - P[c[0]]).Len / 2, Patch));
                }
            }
            return arm.T.Distinct().Where(v => bare.Contains(weld[v])).Select(v => P[v]).ToArray();
        }

        /// <summary>Per vertex true where the skin goes because it comes through a top in one of the poses: that skin and what lies
        /// within Inside of it, but nothing that close to skin an opening shows, nor at the neckline and the waist, where a top only shows a sliver.
        /// Skin that is `gone` already is left out.</summary>
        static bool[] Through(MeshBin arm, IReadOnlyList<MeshBin> tops, IReadOnlyList<Pose> poses, double[] deep, bool[] gone)
        {
            var P = Nd.Pts(arm.P); var weld = new Welded(P, arm.T).Inv; var skin = FitArm.AsGeo(arm, true); int[] Corners(int t) => new[] { arm.T[t * 3], arm.T[t * 3 + 1], arm.T[t * 3 + 2] };
            var left = Enumerable.Range(0, arm.TC).Where(t => Corners(t).Any(v => !gone[v])).ToArray();
            V3[] Points(IEnumerable<int> which) => which.SelectMany(Corners).Distinct().Select(v => P[v]).ToArray();

            // an opening can be narrower than the triangles behind it: each is looked at in its corners, its middle and along its edges
            (V3 p, V3 n)[] Spots(int t)
            {
                V3 At(float[] a, int v) => new(a[v * 3], a[v * 3 + 1], a[v * 3 + 2]);
                var v = Corners(t); V3 a = At(skin.PP, v[0]), b = At(skin.PP, v[1]), c = At(skin.PP, v[2]), n = (b - a).Cross(c - a).Norm(); if (n.Dot(At(skin.PN, v[0])) < 0) n = n * -1;
                return new[] { (a + b + c) * (1 / 3.0), a, b, c, (a + b) * 0.5, (b + c) * 0.5, (c + a) * 0.5 }.Select(x => (x, n)).ToArray();
            }
            void Posed(Action<RayMesh> look)
            {
                foreach (var top in tops)
                {
                    var cloth = FitArm.AsGeo(top, false);
                    foreach (var pose in poses)
                    {
                        Studio.Pose(new[] { skin }, pose); Studio.Pose(new[] { cloth }, pose);
                        look(new RayMesh(new MeshBin { VC = top.VC, P = cloth.PP.Select(x => (double)x).ToArray(), I = top.I, W = top.W, T = top.T }));
                    }
                }
            }

            var through = new bool[arm.TC];
            Posed(over => Nd.ParallelFor(left.Length, i => { int t = left[i]; if (!through[t]) through[t] = Spots(t).Any(s => over.Hit(s.p, -s.n, 0.03) <= 0.03 && Seen(over, s.p, s.n)); }));
            var near = Depth(arm, Points(left.Where(t => through[t])), 1); double neck = arm.T.Max(v => P[v].Z) - 0.15, waist = arm.T.Min(v => P[v].Z) + 0.05;
            var goes = Enumerable.Range(0, arm.VC).Select(v => !gone[v] && near[v] < Inside && deep[v] >= Inside && P[v].Z > waist && (P[v].Z < neck || Math.Abs(P[v].X) > Collar)).ToArray();
            if (!goes.Any(x => x)) return goes;

            var beside = Depth(arm, Enumerable.Range(0, arm.VC).Where(v => goes[v]).Select(v => P[v]).ToArray(), 1); var around = left.Where(t => Corners(t).Any(v => beside[v] < 0.08)).ToArray(); var open = new bool[arm.TC];
            Posed(over =>
            {
                var shown = new double[arm.TC];
                Nd.ParallelFor(around.Length, i => { int t = around[i]; var v = Corners(t); shown[t] = Spots(t).Count(s => over.Hit(s.p, -s.n, 0.03) > 0.03 && Seen(over, s.p, s.n)) / 7.0 * (P[v[1]] - P[v[0]]).Cross(P[v[2]] - P[v[0]]).Len / 2; });
                var patch = Enumerable.Range(0, weld.Length).ToArray(); int Of(int t) => Root(weld[arm.T[t * 3]]); int Root(int x) { while (patch[x] != x) x = patch[x] = patch[patch[x]]; return x; }
                var bare = around.Where(t => shown[t] > 0).ToArray(); var size = new double[weld.Length];
                foreach (int t in bare) foreach (int v in Corners(t)) patch[Root(weld[v])] = Of(t);
                foreach (int t in bare) size[Of(t)] += shown[t];
                foreach (int t in bare) if (size[Of(t)] >= Opening) open[t] = true;
            });
            var wide = Depth(arm, Points(around.Where(t => open[t])), 1);
            return goes.Select((x, v) => x && wide[v] >= 0.01).ToArray();
        }

        /// <summary>Per vertex how far it lies from the bare skin, up to `most`.</summary>
        static double[] Depth(MeshBin arm, V3[] bare, double most)
        {
            var P = Nd.Pts(arm.P); var deep = new double[arm.VC];
            Nd.ParallelFor(arm.VC, v => { double d = most * most; foreach (var q in bare) { var x = q - P[v]; d = Math.Min(d, x.Dot(x)); } deep[v] = Math.Sqrt(d); });
            return deep;
        }

        /// <summary>Per vertex true where the skin goes: on the arm and further than Inside from bare skin, or through a top.</summary>
        public static bool[] Hidden(MeshBin arm, IEnumerable<MeshBin> tops, IReadOnlyList<Pose> poses)
        {
            var worn = tops.ToList(); var deep = Depth(arm, Bare(arm, worn, poses), 1); var gone = Enumerable.Range(0, arm.VC).Select(v => FitArm.ArmShare(arm, v) >= OnArm && deep[v] >= Inside).ToArray();
            var through = Through(arm, worn, poses, deep, gone); return gone.Select((x, v) => x || through[v]).ToArray();
        }

        /// <summary>The arm with the size of `full` (the same vertices, not fitted) as deep as its skin stays, then pressed in
        /// where a top touches it. The shoulder keeps its fit.</summary>
        public static MeshBin Filled(MeshBin arm, MeshBin full, IReadOnlyList<MeshBin> tops, IReadOnlyList<Pose> poses, IReadOnlyList<MeshBin> solid = null)
        {
            var bare = Bare(arm, solid ?? tops, poses); var deep = Depth(arm, bare, 1); var grown = new double[arm.VC]; var P = (double[])arm.P.Clone();
            for (int v = 0; v < arm.VC; v++)
            {
                double back = Math.Clamp((Inside + 0.04 - deep[v]) / 0.02, 0, 1) * Math.Clamp((FitArm.ArmShare(arm, v) - 0.7) / 0.25, 0, 1);
                for (int k = 0; k < 3; k++) { double d = back * (full.P[v * 3 + k] - arm.P[v * 3 + k]); P[v * 3 + k] += d; grown[v] += d * d; }
            }
            if (grown.Max() < 1e-6) return arm;
            var now = new MeshBin { VC = arm.VC, P = P, I = arm.I, W = arm.W, T = arm.T }; var free = Depth(now, bare, 0.015).Select(d => d / 0.015).ToArray();
            foreach (var top in tops) now = FitArm.Push(now, top, 0.004, poses, free, new bool[arm.VC], out _, out _);
            // only what grew may be pressed in again: the rest was fitted already
            for (int v = 0; v < arm.VC; v++) if (grown[v] < 1e-8) for (int k = 0; k < 3; k++) now.P[v * 3 + k] = arm.P[v * 3 + k];
            return now;
        }

        /// <summary>The finished arm model, every level of detail. An arm several tops wear loses only what all of them hide.
        /// `full` is the arm the fit started from; null, or an arm with other vertices, leaves the size alone. `solid` holds the
        /// tops without their see-through cloth, which hides no skin.
        /// Returns the triangles dropped from the finest level and their number before.</summary>
        public static (int dropped, int of) Make(string armPath, string outPath, IEnumerable<MeshBin> tops, IReadOnlyList<Pose> poses, MeshBin full = null, IReadOnlyList<MeshBin> solid = null)
        {
            var arm = FitArm.Joined(Studio.LoadYdd(armPath, null)); var worn = tops.ToList();
            var now = full != null && full.VC == arm.VC && full.W.AsSpan().SequenceEqual(arm.W) ? Filled(arm, full, worn, poses, solid) : arm;
            return Apply(armPath, outPath, arm, now, Hidden(now, solid ?? worn, poses));
        }

        static (int dropped, int of) Apply(string armPath, string outPath, MeshBin arm, MeshBin now, bool[] gone)
        {
            var P = Nd.Pts(arm.P); var to = Nd.Pts(now.P); var used = arm.T.Distinct().ToArray();
            var (d, e) = Studio.ReadResource(armPath); var y = new YddFile(); y.Load(d, e); int dropped = 0, of = 0;
            foreach (var dr in y.Drawables)
            {
                var finest = dr.DrawableModels.High;
                foreach (var m in dr.AllModels) foreach (var g in m.Geometries)
                {
                    var vd = g.VertexData; var cut = new bool[vd.VertexCount]; var move = new V3[vd.VertexCount];
                    Nd.ParallelFor(vd.VertexCount, v => { var p = vd.GetVector3(v, 0); var at = new V3(p.X, p.Y, p.Z); int u = used.MinBy(u => (P[u] - at).Len); cut[v] = gone[u]; move[v] = to[u] - P[u]; });
                    for (int v = 0; v < move.Length; v++) if (move[v].Len > 1e-6) vd.SetVector3(v, 0, vd.GetVector3(v, 0) + new SharpDX.Vector3((float)move[v].X, (float)move[v].Y, (float)move[v].Z));
                    var ib = g.IndexBuffer.Indices; var keep = new List<ushort>();
                    for (int k = 0; k + 2 < ib.Length; k += 3) if (!(cut[ib[k]] && cut[ib[k + 1]] && cut[ib[k + 2]])) { keep.Add(ib[k]); keep.Add(ib[k + 1]); keep.Add(ib[k + 2]); }
                    if (finest != null && finest.Contains(m)) { of += ib.Length / 3; dropped += (ib.Length - keep.Count) / 3; }
                    if (keep.Count == ib.Length) continue;
                    if (keep.Count == 0) keep.AddRange(new ushort[] { 0, 0, 0 });
                    g.IndexBuffer.SetIndices(keep.ToArray());
                }
            }
            SafeFile.WriteAllBytes(outPath, y.Save());
            return (dropped, of);
        }
    }
}
