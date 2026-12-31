using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>
    /// Cuts the arm's skin deep inside a sleeve, as the game's own arms for sleeved tops do. A fitted arm follows its sleeve
    /// in the poses it was fitted to; when the upper arm twists and its roll bone does not (a stumble, a ragdoll), the skin
    /// turns out through the cloth. Skin that is not there cannot.
    /// </summary>
    public static class SleeveCut
    {
        /// <summary>Goes up when the cut changes: exported arms are cut again.</summary>
        public const string Version = "1";

        /// <summary>How far the skin goes on inside a sleeve, a glove or a hem (metres).</summary>
        const double Inside = 0.06;
        /// <summary>The smallest patch of seen skin that counts as bare (m2).</summary>
        const double Patch = 0.0002;
        const double OnArm = 0.1;
        static readonly V3[] Views = (from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 } where x != 0 || y != 0 || z != 0 select new V3(x, y, z).Norm()).ToArray();

        /// <summary>What all the tops hide.</summary>
        public static bool[] Hidden(MeshBin arm, IEnumerable<MeshBin> tops, IReadOnlyList<Pose> poses)
        {
            bool[] gone = null;
            foreach (var top in tops) { var h = Hidden(arm, top, poses); gone = gone == null ? h : gone.Zip(h, (a, b) => a && b).ToArray(); if (!gone.Contains(true)) break; }
            return gone;
        }

        /// <summary>Per vertex true where the skin goes: on the arm, and further than Inside from skin that is bare in a pose.
        /// Skin with cloth up to 3 cm behind it pokes through and is not bare, nor is a patch smaller than Patch.</summary>
        static bool[] Hidden(MeshBin arm, MeshBin top, IReadOnlyList<Pose> poses)
        {
            var P = Nd.Pts(arm.P); var weld = new Welded(P, arm.T).Inv; var skin = FitArm.AsGeo(arm, true); var cloth = FitArm.AsGeo(top, false); var bare = new HashSet<int>();
            var all = Enumerable.Range(0, arm.TC).Select(t => new[] { arm.T[t * 3], arm.T[t * 3 + 1], arm.T[t * 3 + 2] }).ToArray();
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
            var shown = Enumerable.Range(0, arm.VC).Where(v => bare.Contains(weld[v])).Select(v => P[v]).ToArray(); var gone = new bool[arm.VC];
            Nd.ParallelFor(arm.VC, v => gone[v] = FitArm.ArmShare(arm, v) >= OnArm && !shown.Any(q => (q - P[v]).Len < Inside));
            return gone;
        }

        /// <summary>The cut on an arm model, every level of detail. An arm several tops wear loses only what all of them hide.
        /// Returns the triangles dropped from the finest level and their number before.</summary>
        public static (int dropped, int of) Make(string armPath, string outPath, IEnumerable<MeshBin> tops, IReadOnlyList<Pose> poses)
        {
            var arm = FitArm.Joined(Studio.LoadYdd(armPath, null));
            return Apply(armPath, outPath, arm, Hidden(arm, tops, poses));
        }

        static (int dropped, int of) Apply(string armPath, string outPath, MeshBin arm, bool[] gone)
        {
            var P = Nd.Pts(arm.P); var used = arm.T.Distinct().ToArray();
            var (d, e) = Studio.ReadResource(armPath); var y = new YddFile(); y.Load(d, e); int dropped = 0, of = 0;
            foreach (var dr in y.Drawables)
            {
                var finest = dr.DrawableModels.High;
                foreach (var m in dr.AllModels) foreach (var g in m.Geometries)
                {
                    var vd = g.VertexData; var cut = new bool[vd.VertexCount];
                    Nd.ParallelFor(vd.VertexCount, v => { var p = vd.GetVector3(v, 0); var at = new V3(p.X, p.Y, p.Z); cut[v] = gone[used.MinBy(u => (P[u] - at).Len)]; });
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
