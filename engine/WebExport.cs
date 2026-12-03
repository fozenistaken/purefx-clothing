using System.Text;
using System.Text.Json;

namespace ArmFit
{
    /// Exports meshes and poses for the browser viewer.
    /// mesh .bin: uint32 vcount, uint32 icount, float32 pos[3v], uint8 boneIdx[4v], uint8 weight[4v], uint32 tri[icount]
    /// poses_<g>.json: { bones, poses: [{ name, group, frames: [ [12 floats per bone]... ] }] }  (row-vector skin matrices, rows 1-3 xyz + row 4 xyz)
    static class WebExport
    {
        public static void Mesh(SkinMesh m, string path)
        {
            using var w = new BinaryWriter(File.Create(path));
            w.Write((uint)m.VertexCount); w.Write((uint)m.Tri.Length);
            foreach (var f in m.P) w.Write(f);
            w.Write(m.I); w.Write(m.W);
            foreach (var t in m.Tri) w.Write((uint)t);
        }

        public static SkinMesh LoadMesh(string path)
        {
            using var r = new BinaryReader(File.OpenRead(path));
            int vc = (int)r.ReadUInt32(), ic = (int)r.ReadUInt32();
            var m = new SkinMesh { Name = Path.GetFileNameWithoutExtension(path), P = new float[vc * 3] };
            for (int i = 0; i < vc * 3; i++) m.P[i] = r.ReadSingle();
            m.I = r.ReadBytes(vc * 4); m.W = r.ReadBytes(vc * 4);
            m.Tri = new int[ic]; for (int i = 0; i < ic; i++) m.Tri[i] = (int)r.ReadUInt32();
            return m;
        }

        static float[] Pack(Pose p)
        {
            var o = new float[p.Skin.Length * 12];
            for (int b = 0; b < p.Skin.Length; b++)
            {
                var m = p.Skin[b]; int i = b * 12;
                o[i] = m.M11; o[i + 1] = m.M12; o[i + 2] = m.M13;
                o[i + 3] = m.M21; o[i + 4] = m.M22; o[i + 5] = m.M23;
                o[i + 6] = m.M31; o[i + 7] = m.M32; o[i + 8] = m.M33;
                o[i + 9] = m.M41; o[i + 10] = m.M42; o[i + 11] = m.M43;
            }
            return o;
        }

        public static void Run(char g, string outDir, string capture, string reviewData, string tee, string sleeve)
        {
            Directory.CreateDirectory(Path.Combine(outDir, "mesh"));
            var sk = Skel.Load(Paths.Yft(g));
            var (cap, _) = sk.FromGameCapture(capture);
            var poses = new List<object>();
            // animated cycles evaluated from the clips (exact match with the game for plain clips)
            var gen = Preview.Ycd(g == 'm' ? "move_m@generic" : "move_f@generic");
            var mp = Preview.Ycd(g == 'm' ? "move_m@multiplayer" : "move_f@multiplayer");
            void Cycle(string name, YcdLike src, string clip, int frames)
            {
                var fr = new List<float[]>();
                for (int i = 0; i < frames; i++) fr.Add(Pack(sk.FromClip(src.Y, clip, i / (float)frames)));
                poses.Add(new { name, group = "motion", frames = fr });
            }
            Cycle("walk", new YcdLike(g == 'm' ? gen : mp), "walk", 32);
            Cycle("run", new YcdLike(mp), "run", 24);
            Cycle("sprint", new YcdLike(gen), "sprint", 20);
            foreach (var p in cap) poses.Add(new { name = p.Name, group = "game", frames = new List<float[]> { Pack(p) } });
            poses.Add(new { name = "bind", group = "game", frames = new List<float[]> { Pack(sk.BindPose()) } });
            SafeFile.WriteAllText(Path.Combine(outDir, $"poses_{g}.json"), JsonSerializer.Serialize(new { bones = sk.Count, poses }));

            // context + arms + undershirts
            Mesh(SkinMesh.Load(Paths.Part(g, "head_000_r.ydd")), Path.Combine(outDir, "mesh", $"{g}_head.bin"));
            Mesh(SkinMesh.Load(Paths.Part(g, "lowr_000_r.ydd")), Path.Combine(outDir, "mesh", $"{g}_legs.bin"));
            Mesh(SkinMesh.Load(Paths.Part(g, "feet_001_u.ydd")), Path.Combine(outDir, "mesh", $"{g}_feet.bin"));
            var teeList = tee.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            for (int ti = 0; ti < teeList.Length; ti++) Mesh(SkinMesh.Load(teeList[ti]), Path.Combine(outDir, "mesh", $"{g}_tee{ti}.bin"));
            Mesh(SkinMesh.Load(teeList[0]), Path.Combine(outDir, "mesh", $"{g}_tee.bin"));
            Mesh(SkinMesh.Load(sleeve), Path.Combine(outDir, "mesh", $"{g}_sleeve.bin"));
            for (int n = 0; n <= 15; n++)
            {
                var f = Catalog.Resolve(g, "", "uppr", n); if (f == null) continue;
                var m = SkinMesh.Load(f); if (m.IsEmpty) continue;
                Mesh(m, Path.Combine(outDir, "mesh", $"{g}_arm{n}.bin"));
            }
            // tops in the review set (and their forced undershirts)
            using var doc = JsonDocument.Parse(File.ReadAllText(reviewData));
            var tops = Catalog.Tops(g);
            int k = 0;
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (e.GetProperty("gender").GetString() != g.ToString()) continue;
                string coll = e.GetProperty("collection").GetString(); int local = e.GetProperty("localIndex").GetInt32();
                var t = tops.First(x => (x.Coll == "" ? "base" : x.Coll) == coll && x.Local == local);
                string name = t.Key.Replace(":", "_");
                Mesh(SkinMesh.Load(t.File), Path.Combine(outDir, "mesh", $"top_{name}.bin"));
                if (t.ForcedFile != null) Mesh(SkinMesh.Load(t.ForcedFile), Path.Combine(outDir, "mesh", $"forced_{name}.bin"));
                k++;
            }
            Console.WriteLine($"{g}: {poses.Count} poses, {k} tops exported to {outDir}");
        }

        sealed class YcdLike { public CodeWalker.GameFiles.YcdFile Y; public YcdLike(CodeWalker.GameFiles.YcdFile y) { Y = y; } }
    }
}
