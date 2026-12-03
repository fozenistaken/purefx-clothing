namespace ArmFit.Pipe
{
    public static class BodyPick
    {
        public sealed record BodyModel(string Name, string Coll, int Index, string Ydd, string Texture, MeshBin Mesh)
        {
            public bool Game => Coll.Length == 0;
            internal (V3 c, V3 n, double area)[] Skin;
            V3[] points, normals; KdTree tree;
            internal bool Holds(V3 p)
            {
                if (tree == null) { (points, normals) = Surface(Mesh, all: true); tree = new KdTree(points); }
                var (i, d) = tree.Nearest(p); return d < 0.006 && Math.Abs((p - points[i]).Dot(normals[i])) < 0.0007;
            }
        }

        const double Side = 0.19, Low = 0.03, High = 0.44, Loose = 0.012, Better = 0.1;

        static (V3 c, V3 n, double area)[] TorsoSkin(MeshBin m)
        {
            var P = Nd.Pts(m.P); var list = new List<(V3, V3, double)>();
            for (int t = 0; t < m.TC; t++)
            {
                var c = (P[m.T[t * 3]] + P[m.T[t * 3 + 1]] + P[m.T[t * 3 + 2]]) * (1 / 3.0);
                if (Math.Abs(c.X) >= Side || c.Z <= Low || c.Z >= High) continue;
                var n = Nd.FaceNormalRaw(P, m.T, t); double len = n.Len;
                if (len > 1e-12) list.Add((c, n * (1 / len), len / 2));
            }
            return list.ToArray();
        }

        static double On(BodyModel body, IEnumerable<V3> points)
        {
            int on = 0, all = 0; foreach (var p in points) { all++; if (body.Holds(p)) on++; }
            return all == 0 ? 1 : on / (double)all;
        }

        public static bool PieceOf(BodyModel body, MeshBin piece)
        {
            var P = Nd.Pts(piece.P); var used = piece.T.Distinct().Select(i => P[i]).ToArray();
            return On(body, used) >= 0.5 && On(body, TorsoSkin(piece).Select(s => s.c)) >= 0.6;
        }

        static double ArmSkin(MeshBin m)
        {
            var P = Nd.Pts(m.P); double area = 0;
            for (int t = 0; t < m.TC; t++)
            {
                double x = Math.Abs((P[m.T[t * 3]].X + P[m.T[t * 3 + 1]].X + P[m.T[t * 3 + 2]].X) / 3);
                if (x > 0.22 && x < 0.5) area += Nd.FaceNormalRaw(P, m.T, t).Len / 2;
            }
            return area;
        }

        static (V3[] p, V3[] n) Surface(MeshBin m, bool all = false)
        {
            const int Steps = 8;
            var P = Nd.Pts(m.P); var p = new List<V3>(); var n = new List<V3>();
            for (int t = 0; t < m.TC; t++)
            {
                V3 a = P[m.T[t * 3]], b = P[m.T[t * 3 + 1]], c = P[m.T[t * 3 + 2]];
                if (!all && (Math.Abs(a.X) > Side + 0.05 || a.Z < Low - 0.05 || a.Z > High + 0.05)) continue;
                var f = Nd.FaceNormalRaw(P, m.T, t); if (f.Len < 1e-12) continue; f = f * (1 / f.Len);
                for (int i = 0; i <= Steps; i++) for (int j = 0; j <= Steps - i; j++) { p.Add(a + (b - a) * (i / (double)Steps) + (c - a) * (j / (double)Steps)); n.Add(f); }
            }
            return (p.ToArray(), n.ToArray());
        }

        public static List<BodyModel> Find(string gameYdd, IEnumerable<(string coll, int index, string file)> packTorsos)
        {
            MeshBin Load(string f) { var tmp = Path.GetTempFileName(); try { WebExport.Mesh(SkinMesh.Load(f), tmp); return MeshBin.Load(tmp); } finally { File.Delete(tmp); } }
            var game = new BodyModel("game 15", "", 15, gameYdd, null, Load(gameYdd));
            game.Skin = TorsoSkin(game.Mesh);
            var found = new List<BodyModel> { game };
            var (P, N) = Surface(game.Mesh); var tree = new KdTree(P);
            double whole = game.Skin.Sum(s => s.area); var models = new List<(string coll, int index, string file, MeshBin m, (V3 c, V3 n, double area)[] skin, double area)>();
            foreach (var (coll, index, file) in packTorsos)
            {
                MeshBin m; try { m = Load(file); } catch (Exception) { continue; }
                var skin = TorsoSkin(m); double area = skin.Sum(s => s.area);
                if (area >= 0.7 * whole && area <= 1.4 * whole && ArmSkin(m) >= 0.7 * ArmSkin(game.Mesh)) models.Add((coll, index, file, m, skin, area));
            }
            foreach (var (coll, index, file, m, skin, _) in models.OrderByDescending(x => x.area))
            {
                var off = skin.Select(s => { var (i, _) = tree.Nearest(s.c); return (s.c - P[i]).Dot(N[i]); }).OrderBy(x => x).ToArray();
                if (off.Count(x => Math.Abs(x) > 0.002) < 0.25 * off.Length || found.Any(b => On(b, skin.Select(s => s.c)) > 0.8)) continue;
                var name = Path.GetFileName(file); var stem = name[..(name.IndexOf('^') + 1)];
                var texture = Directory.EnumerateFiles(Path.GetDirectoryName(file), $"{stem}uppr_diff_{index:000}_a_*.ytd").FirstOrDefault();
                if (texture != null) found.Add(new BodyModel($"{coll}:{index}", coll, index, file, texture, m) { Skin = skin });
            }
            return found;
        }

        public static (double outside, double gap, double area) Fit(BodyModel body, KdTree cloth, V3[] points)
        {
            double covered = 0, outside = 0; var gaps = new List<double>();
            foreach (var (c, n, area) in body.Skin)
            {
                var (i, d) = cloth.Nearest(c); if (d > 0.04) continue;
                var q = points[i] - c; double s = q.Dot(n); if (Math.Sqrt(Math.Max(0, q.Dot(q) - s * s)) > 0.012) continue;
                covered += area; gaps.Add(s); if (s < -0.001) outside += area;
            }
            if (gaps.Count < 40) return (0, 0, 0);
            gaps.Sort();
            return (outside / covered, gaps[gaps.Count / 2], covered);
        }

        public static (BodyModel body, double gameOutside, double outside) Choose(IReadOnlyList<BodyModel> bodies, MeshBin top)
        {
            var P = Nd.Pts(top.P); var pts = new List<V3>();
            for (int t = 0; t < top.TC; t++)
                foreach (var (u, v) in new[] { (1 / 3.0, 1 / 3.0), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2) })
                    pts.Add(P[top.T[t * 3]] * u + P[top.T[t * 3 + 1]] * v + P[top.T[t * 3 + 2]] * (1 - u - v));
            var points = pts.ToArray(); if (points.Length == 0) return (bodies[0], 0, 0);
            var tree = new KdTree(points);
            var fits = bodies.Select(b => Fit(b, tree, points)).ToList();
            if (fits[0].area < 0.04 || fits[0].gap > Loose) return (bodies[0], fits[0].outside, fits[0].outside);
            double Cost(int i) => fits[i].area == 0 ? 9 : 2 * fits[i].outside + Math.Max(0, -fits[i].gap) / 0.012 + Math.Max(0, fits[i].gap - 0.006) / 0.02;
            int best = Enumerable.Range(0, bodies.Count).OrderBy(Cost).First();
            if (Cost(0) <= Cost(best) + Better) best = 0;
            return (bodies[best], fits[0].outside, fits[best].outside);
        }
    }
}
