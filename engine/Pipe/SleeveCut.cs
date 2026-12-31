using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>
    /// Finishes the arm for the tops that wear it. The skin deep inside a sleeve goes, as on the game's own arms for sleeved
    /// tops: a fitted arm follows its sleeve in the poses it was fitted to, and when the upper arm twists without its roll bone
    /// (a stumble, a ragdoll) that skin turns out through the cloth. The skin that stays inside the hem gets the arm's own size
    /// back where the cloth leaves room: a thinned arm looks torn off to a camera that looks up into a loose sleeve.
    /// </summary>
    public static class SleeveCut
    {
        /// <summary>Goes up when the result changes: exported arms are finished again.</summary>
        public const string Version = "1";

        /// <summary>How far the skin goes on inside a sleeve, a glove or a hem (metres).</summary>
        const double Inside = 0.03;
        /// <summary>The smallest patch of seen skin that counts as bare (m2).</summary>
        const double Patch = 0.0002;
        const double OnArm = 0.1;
        static readonly V3[] Views = (from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 } where x != 0 || y != 0 || z != 0 select new V3(x, y, z).Norm()).ToArray();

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
                        seen[v] = over.Hit(p, -n, 0.03) > 0.03 && Views.Any(d => d.Dot(n) > 0.1 && double.IsInfinity(over.Hit(p + n * 0.001, d, 2)));
                    });
                    bare.UnionWith(FitArm.BareArm(all.Where(c => c.All(v => seen[v])).ToArray(), weld, c => (P[c[1]] - P[c[0]]).Cross(P[c[2]] - P[c[0]]).Len / 2, Patch));
                }
            }
            return arm.T.Distinct().Where(v => bare.Contains(weld[v])).Select(v => P[v]).ToArray();
        }

        /// <summary>Per vertex how far it lies from the bare skin, up to `most`.</summary>
        static double[] Depth(MeshBin arm, V3[] bare, double most)
        {
            var P = Nd.Pts(arm.P); var deep = new double[arm.VC];
            Nd.ParallelFor(arm.VC, v => { double d = most * most; foreach (var q in bare) { var x = q - P[v]; d = Math.Min(d, x.Dot(x)); } deep[v] = Math.Sqrt(d); });
            return deep;
        }

        /// <summary>Per vertex true where the skin goes: on the arm, and further than Inside from bare skin.</summary>
        public static bool[] Hidden(MeshBin arm, IEnumerable<MeshBin> tops, IReadOnlyList<Pose> poses)
        {
            var deep = Depth(arm, Bare(arm, tops, poses), 1);
            return Enumerable.Range(0, arm.VC).Select(v => FitArm.ArmShare(arm, v) >= OnArm && deep[v] >= Inside).ToArray();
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
