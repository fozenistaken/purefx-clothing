using System.Text.Json;
using System.Text.Json.Nodes;
using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>Torso shaping. `shape mesh` writes a torso's high-detail model as an editable file (bind pose, welded
    /// points, open seams); `shape save` builds the edited model and puts it in the fit's torso collection.</summary>
    public static class ShapeEdit
    {
        public static int Run(string[] args)
        {
            if (args.Length < 3 || !File.Exists(args[2])) return Views.Missing("usage: shape mesh|save <job.json>");
            var job = JsonNode.Parse(File.ReadAllText(args[2])).AsObject();
            return args[1] switch
            {
                "mesh" => Mesh(job),
                "save" => Save(job),
                _ => Views.Missing($"not a shape command: {args[1]}"),
            };
        }

        static string Text(JsonObject j, string name) => j[name]?.GetValue<string>();

        static ProjectGame Game(JsonObject job, string outFile) =>
            ProjectGame.Open(Text(job, "gta"), job["gameBuild"]?.GetValue<int>() ?? 0,
                (job["packs"]?.AsArray() ?? new JsonArray()).Select(x => x.GetValue<string>()), ProjectGame.CacheOf(Path.GetDirectoryName(Path.GetFullPath(outFile))));

        static int Mesh(JsonObject job)
        {
            var outFile = Text(job, "out");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)));
            if (!PieceKey.TryParse(Text(job, "key"), out var key)) return Views.Missing($"not a piece key: {Text(job, "key")}");
            if (key.Comp != "uppr") return Views.Missing($"{key} is not a torso (slot 3)");
            if (Text(job, "shaped") is string shaped && Saved(shaped, key) is JsonObject row)
            {
                SafeFile.Copy(Path.Combine(shaped, Text(row, "edit")), outFile, true);
                Console.WriteLine($"mesh: {outFile}"); Console.WriteLine("done");
                return 0;
            }
            var game = Game(job, outFile);
            var y = new YddFile();
            if (Text(job, "ydd") is string file) { var (fd, fe) = Studio.ReadResource(file); y.Load(fd, fe); }
            else
            {
                var item = game.Find(key);
                if (item == null) return Views.Missing($"{key} is not in the packs or the game");
                var (d, e) = item.Ydd(); y.Load(d, e);
            }
            var names = game.Skeleton(key.Gender).S.Bones.Items.Select(b => b.Name).ToArray();
            SafeFile.WriteAllText(outFile, Export(y, key.ToString(), key.Gender, names).ToJsonString());
            Console.WriteLine($"mesh: {outFile}"); Console.WriteLine("done");
            return 0;
        }

        static JsonObject Saved(string shaped, PieceKey key)
        {
            var file = Path.Combine(shaped, $"shapes_{key.Gender}.json");
            if (!File.Exists(file)) return null;
            return (JsonNode.Parse(File.ReadAllText(file))?["pieces"]?.AsArray() ?? new JsonArray()).OfType<JsonObject>()
                .FirstOrDefault(r => string.Equals(Text(r, "coll"), key.Coll, StringComparison.OrdinalIgnoreCase) && r["index"]?.GetValue<int>() == key.Index && r["pending"] == null);
        }

        static (int, int, int) Grid(Vector3 p) => ((int)MathF.Round(p.X * 5000), (int)MathF.Round(p.Y * 5000), (int)MathF.Round(p.Z * 5000));

        public static IEnumerable<DrawableGeometry> HighParts(YddFile y) =>
            (y.Drawables?.FirstOrDefault()?.DrawableModels?.High ?? Array.Empty<DrawableModel>()).SelectMany(m => m?.Geometries ?? Array.Empty<DrawableGeometry>());

        public static JsonObject Export(YddFile y, string from, char gender, string[] skeleton)
        {
            var p = new JsonArray(); var n = new JsonArray(); var uv = new JsonArray(); var j = new JsonArray(); var w = new JsonArray();
            var src = new JsonArray(); var weld = new JsonArray(); var t = new JsonArray(); var groups = new JsonArray();
            var bones = new List<string>(); var boneOf = new Dictionary<int, int>(); var points = new Dictionary<(int, int, int), int>();
            var welds = new List<int>(); int part = 0, baseV = 0, unfixed = 0;
            foreach (var g in HighParts(y))
            {
                var vd = g.VertexData; var ib = g.IndexBuffer?.Indices;
                if (vd == null || ib == null) { part++; continue; }
                var ids = g.BoneIds ?? Array.Empty<ushort>();
                for (int v = 0; v < vd.VertexCount; v++)
                {
                    var pos = vd.GetVector3(v, 0); var nrm = Studio.Get(vd, v, 3); var tex = Studio.Get(vd, v, 6);
                    p.Add(pos.X); p.Add(pos.Y); p.Add(pos.Z); n.Add(nrm.X); n.Add(nrm.Y); n.Add(nrm.Z); uv.Add(tex.X); uv.Add(tex.Y);
                    var wc = vd.GetColour(v, 1); var ic = vd.GetColour(v, 2);
                    byte[] ws = { wc.R, wc.G, wc.B, wc.A }, isx = { ic.R, ic.G, ic.B, ic.A };
                    if (ws.Sum(x => x) != Full) unfixed++;
                    Fix255(ws);
                    for (int k = 0; k < 4; k++)
                    {
                        int sk = isx[k] < ids.Length ? ids[isx[k]] : isx[k];
                        if (!boneOf.TryGetValue(sk, out var bi)) { bi = bones.Count; boneOf[sk] = bi; bones.Add(sk < skeleton.Length ? skeleton[sk] : $"bone{sk}"); }
                        j.Add(ws[k] == 0 ? 0 : bi); w.Add(ws[k]);
                    }
                    src.Add(part * 65536 + v);
                    var key = Grid(pos); if (!points.TryGetValue(key, out var q)) points[key] = q = points.Count;
                    weld.Add(q); welds.Add(q);
                }
                int first = t.Count / 3;
                for (int k = 0; k + 2 < ib.Length; k += 3)
                    if (ib[k] != ib[k + 1] || ib[k] != ib[k + 2]) { t.Add(baseV + ib[k]); t.Add(baseV + ib[k + 1]); t.Add(baseV + ib[k + 2]); }
                groups.Add(new JsonArray(first, t.Count / 3 - first, part));
                baseV += vd.VertexCount; part++;
            }
            var edges = new Dictionary<(int, int), int>();
            for (int k = 0; k < t.Count; k += 3)
                for (int s = 0; s < 3; s++)
                {
                    int a = welds[t[k + s].GetValue<int>()], b = welds[t[k + (s + 1) % 3].GetValue<int>()]; if (a == b) continue;
                    var e = a < b ? (a, b) : (b, a); edges[e] = edges.GetValueOrDefault(e) + 1;
                }
            var seam = new SortedSet<int>(); foreach (var (e, c) in edges) if (c == 1) { seam.Add(e.Item1); seam.Add(e.Item2); }
            return new JsonObject
            {
                ["version"] = 1, ["gender"] = gender.ToString(), ["from"] = from,
                ["bones"] = new JsonArray(bones.Select(b => (JsonNode)b).ToArray()),
                ["p"] = p, ["n"] = n, ["uv"] = uv, ["j"] = j, ["w"] = w, ["src"] = src,
                ["fresh"] = new JsonArray(Enumerable.Repeat(0, src.Count).Select(x => (JsonNode)x).ToArray()),
                ["weld"] = weld, ["t"] = t, ["seam"] = new JsonArray(seam.Select(x => (JsonNode)x).ToArray()), ["groups"] = groups,
                ["weightsFixed"] = unfixed,
            };
        }

        const int MaxIndices = 60000, MaxVertices = 65535, Full = 255;
        const float LowCut = 0.01f;

        public static string LayoutId(string id) => FitSlots.Id("torso", "shape", id, id);
        static string SlotId(string coll, int index) => $"torso/slot/{coll}:{index}#{coll}:{index}";
        static int Version(string id) => int.TryParse(id[(id.LastIndexOf('#') + 1)..], out var v) ? v : 0;
        static int Number(string coll) { int d = coll.Length; while (d > 0 && char.IsDigit(coll[d - 1])) d--; return d < coll.Length ? int.Parse(coll[d..]) : 0; }
        static string Safe(string id) => string.Concat(id.Select(c => char.IsLetterOrDigit(c) ? c : '_'));

        static string RowsFile(string shaped, char g) => Path.Combine(shaped, $"shapes_{g}.json");
        static JsonArray Rows(string file) => File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file))["pieces"].AsArray() : new JsonArray();
        static void SaveRows(string file, JsonArray rows) =>
            SafeFile.WriteAllText(file, new JsonObject { ["pieces"] = rows.DeepClone() }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        /// <summary>The saved shapes of one body for the fit: each with its number (none while pending) and its model (none when
        /// the file is gone).</summary>
        public static List<FitTorsos.Shape> Shapes(string shaped, char g)
        {
            var list = new List<FitTorsos.Shape>();
            foreach (var row in Rows(RowsFile(shaped, g)).OfType<JsonObject>())
            {
                string ydd = Path.Combine(shaped, Text(row, "ydd")), ytd = Path.Combine(shaped, Text(row, "ytd"));
                if (File.Exists(ytd)) SafeFile.WriteAllText(ydd + ".tex", ytd); else File.Delete(ydd + ".tex");
                bool placed = row["pending"] == null && Text(row, "coll") != null && row["index"] != null;
                list.Add(new() { Id = Text(row, "id"), At = placed ? new(Text(row, "coll"), row["index"].GetValue<int>()) : null, Model = File.Exists(ydd) ? ydd : null });
            }
            return list;
        }

        /// <summary>Writes the numbers the fit gave the shapes into shapes_&lt;g&gt;.json, where the Library reads them.</summary>
        public static void Placed(string shaped, char g, List<FitTorsos.Shape> shapes)
        {
            var file = RowsFile(shaped, g); var rows = Rows(file); bool changed = false;
            foreach (var row in rows.OfType<JsonObject>())
            {
                if (shapes.FirstOrDefault(s => s.Id == Text(row, "id"))?.At is not { } at) continue;
                if (row["pending"] == null && Text(row, "coll") == at.Coll && row["index"]?.GetValue<int>() == at.Index) continue;
                row.Remove("pending"); row["coll"] = at.Coll; row["index"] = at.Index; changed = true;
            }
            if (changed) SaveRows(file, rows);
        }

        static int Save(JsonObject job)
        {
            var shaped = Path.GetFullPath(Text(job, "out")); Directory.CreateDirectory(shaped);
            var editFile = Path.GetFullPath(Text(job, "edit"));
            var edit = JsonNode.Parse(File.ReadAllText(editFile)).AsObject();
            if (!PieceKey.TryParse(Text(job, "top"), out var top)) return Views.Missing($"not a piece key: {Text(job, "top")}");
            if (!PieceKey.TryParse(Text(edit, "from"), out var from) || from.Comp != "uppr") return Views.Missing($"the edit is not of a torso: {Text(edit, "from")}");
            char g = from.Gender;
            var game = Game(job, Path.Combine(shaped, "job.json"));
            var item = game.Find(from);
            if (item == null) return Views.Missing($"{from} is not in the packs or the game");
            var texture = TextureOf(game, item, from);
            if (texture == null) return Views.Missing($"{from} has no skin texture");
            var (d, e) = item.Ydd(); var y = new YddFile(); y.Load(d, e);
            byte[] model;
            try { model = Build(y, edit, game.Skeleton(g).S.Bones.Items.Select(b => b.Name).ToArray()); }
            catch (Exception ex) { return Views.Missing(ex.Message); }

            var rowsFile = RowsFile(shaped, g); var rows = Rows(rowsFile);
            var project = Layout.Load(Text(job, "layout"));
            bool Exported(string id) => project?.Fit?.Pieces.Values.Any(p => p.Files.Contains("use:" + LayoutId(id))) == true;
            var last = rows.OfType<JsonObject>().Where(r => Text(r, "top") == top.ToString()).OrderBy(r => Version(Text(r, "id"))).LastOrDefault();
            bool reuse = last != null && !Exported(Text(last, "id"));
            var row = reuse ? last : new JsonObject { ["id"] = $"{top}#{(last == null ? 1 : Version(Text(last, "id")) + 1)}", ["top"] = top.ToString() };
            if (!reuse) rows.Add(row);
            string id = Text(row, "id"), safe = Safe(id);

            var fitDir = Text(job, "fit"); var fitFile = fitDir == null ? null : Path.Combine(fitDir, "layout.json");
            var fit = Layout.Load(fitFile);
            var spot = reuse && row["pending"] == null && Text(row, "coll") != null ? (Text(row, "coll"), row["index"].GetValue<int>()) : Spot(fit, project, rows, g, id);
            var coll = fit?.Fit?.Collections.FirstOrDefault(c => c.G == g.ToString() && c.Name.Equals(spot.Item1 ?? "", StringComparison.OrdinalIgnoreCase));
            var stream = coll == null ? null : Path.Combine(fitDir, coll.Resource, "stream");
            bool pending = spot.Item1 == null || coll == null || !Directory.Exists(stream) || spot.Item2 >= Full;

            var models = Path.Combine(shaped, "models"); var edits = Path.Combine(shaped, "edits");
            Directory.CreateDirectory(models); Directory.CreateDirectory(edits);
            var yddFile = Path.Combine(models, safe + ".ydd"); var ytdFile = Path.Combine(models, safe + ".ytd"); var keptEdit = Path.Combine(edits, safe + ".json");
            SafeFile.WriteAllBytes(yddFile, model);
            SafeFile.Copy(texture, ytdFile, true);
            SafeFile.WriteAllText(yddFile + ".tex", ytdFile);
            if (!string.Equals(editFile, keptEdit, StringComparison.OrdinalIgnoreCase)) SafeFile.Copy(editFile, keptEdit, true);
            row["from"] = from.ToString(); row["edit"] = $"edits/{safe}.json"; row["ydd"] = $"models/{safe}.ydd"; row["ytd"] = $"models/{safe}.ytd";

            if (pending)
            {
                row.Remove("coll"); row.Remove("index"); row["pending"] = true;
                SaveRows(rowsFile, rows);
                Console.WriteLine($"shape pending: {id}"); Console.WriteLine("done");
                return 0;
            }
            var (name, index) = spot;
            string ped = g == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
            SafeFile.WriteAllBytes(Path.Combine(stream, $"{ped}_{coll.Name}^uppr_{index:000}_r.ydd"), model);
            SafeFile.Copy(texture, Path.Combine(stream, $"{ped}_{coll.Name}^uppr_diff_{index:000}_a_whi.ytd"), true);
            int size = Math.Max(coll.Sizes["3"], index + 1);
            for (int i = coll.Sizes["3"]; i < index; i++)
            {
                var gap = Path.Combine(stream, $"{ped}_{coll.Name}^uppr_{i:000}_r.ydd");
                if (File.Exists(gap)) continue;
                SafeFile.WriteAllBytes(gap, EmptyModel.Ydd($"uppr_{i:000}"));
                SafeFile.Copy(texture, Path.Combine(stream, $"{ped}_{coll.Name}^uppr_diff_{i:000}_a_whi.ytd"), true);
            }
            if (size != coll.Sizes["3"])
            {
                var template = Text(job, "template");
                if (template == null || !File.Exists(template)) return Views.Missing("the job needs \"template\" (the app's template.ymt) to grow the collection");
                SafeFile.WriteAllBytes(Path.Combine(stream, $"{ped}_{coll.Name}.ymt"), YmtWriter.Collection(template, coll.Name, (3, Enumerable.Repeat(1, size).ToArray(), 'r', "whi")));
                coll.Sizes["3"] = size;
            }
            var hash = Convert.ToHexString(System.Security.Cryptography.MD5.HashData(model));
            fit.Fit.Pieces[SlotId(coll.Name, index)] = new Layout.Place { G = g.ToString(), Slot = 3, Collection = coll.Name, Index = index, Resource = coll.Resource, Files = new[] { "mesh:" + hash, "use:" + LayoutId(id) } };
            fit.Save(fitFile);
            row.Remove("pending"); row["coll"] = coll.Name; row["index"] = index;
            SaveRows(rowsFile, rows);
            Console.WriteLine($"shape: {g}:{coll.Name}:3:{index}"); Console.WriteLine("done");
            return 0;
        }

        /// <summary>The next free torso number at the end of the fit's last torso collection: after the fit's own torsos, the
        /// exported ones and earlier shapes. (null, 0) when the fit has no torso collection for this gender.</summary>
        static (string, int) Spot(Layout fit, Layout project, JsonArray rows, char g, string id)
        {
            var colls = fit?.Fit?.Collections.Where(c => c.G == g.ToString() && c.Sizes.ContainsKey("3")).OrderBy(c => Number(c.Name)).ToList();
            if (colls == null || colls.Count == 0) return (null, 0);
            var last = colls[^1].Name;
            bool In(Layout.Place p) => p.G == g.ToString() && p.SlotText == "3" && p.Collection.Equals(last, StringComparison.OrdinalIgnoreCase);
            int size = colls[^1].Sizes["3"];
            foreach (var p in (project?.Fit?.Pieces.Values ?? Enumerable.Empty<Layout.Place>()).Concat(fit.Fit.Pieces.Values)) if (In(p)) size = Math.Max(size, p.Index + 1);
            foreach (var r in rows.OfType<JsonObject>())
                if (Text(r, "id") != id && r["pending"] == null && string.Equals(Text(r, "coll"), last, StringComparison.OrdinalIgnoreCase)) size = Math.Max(size, r["index"].GetValue<int>() + 1);
            return (last, size);
        }

        static string TextureOf(ProjectGame game, ItemRef item, PieceKey key)
        {
            var own = item.Files.Where(f => f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(f).Contains($"_diff_{key.Index:000}_a_", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Contains("_whi", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();
            if (own != null) return own;
            var folder = Pictures.FolderOf(key);
            foreach (var race in new[] { "whi", "uni", "bla", "chi", "lat", "ara", "kor", "pak", "ind" })
                if (game.PathOf(folder, $"uppr_diff_{key.Index:000}_a_{race}.ytd") is string p) return p;
            return null;
        }

        static float[] Floats(JsonNode n) => n.AsArray().Select(x => x.GetValue<float>()).ToArray();
        static int[] Ints(JsonNode n) => n?.AsArray().Select(x => x.GetValue<int>()).ToArray();

        sealed record Chunk(byte[] Bytes, int Count, ushort[] Indices, ushort[] BoneIds, AABB_s Box);

        /// <summary>The edited model: its High parts rebuilt from the edit (every byte of each vertex copied from the
        /// vertex it came from; position, normal, weights and, where they changed, tangents written over); the Medium and
        /// Low levels follow the moves and the cuts. Written through CodeWalker XML; parts over 60000 indices are split.</summary>
        public static byte[] Build(YddFile y, JsonObject edit, string[] skeleton)
        {
            float[] P = Floats(edit["p"]), N = Floats(edit["n"]);
            int[] J = Ints(edit["j"]), W = Ints(edit["w"]), Src = Ints(edit["src"]), T = Ints(edit["t"]);
            int[] Fresh = Ints(edit["fresh"]) ?? new int[Src.Length];
            var boneSk = edit["bones"].AsArray().Select(b => { int i = Array.IndexOf(skeleton, b.GetValue<string>()); return i >= 0 ? i : throw new Exception($"bone {b} is not in the skeleton"); }).ToArray();
            var parts = HighParts(y).ToList();
            var orig = parts.Select(g => (bytes: (byte[])g.VertexData.VertexBytes.Clone(), stride: g.VertexData.VertexStride, flags: g.VertexData.Info.Flags, types: g.VertexData.Info.Types, count: g.VertexData.VertexCount, tris: (ushort[])g.IndexBuffer.Indices.Clone())).ToList();
            Vector3 OrigPos(int s) { var o = orig[s >> 16]; var vd = parts[s >> 16].VertexData; var keep = vd.VertexBytes; vd.VertexBytes = o.bytes; var p = vd.GetVector3(s & 0xFFFF, 0); vd.VertexBytes = keep; return p; }
            Vector3 OrigNormal(int s) { var o = orig[s >> 16]; var vd = parts[s >> 16].VertexData; var keep = vd.VertexBytes; vd.VertexBytes = o.bytes; var n = Studio.Get(vd, s & 0xFFFF, 3); vd.VertexBytes = keep; return new Vector3(n.X, n.Y, n.Z); }

            var trisOf = parts.Select(_ => new List<int>()).ToList();
            foreach (var gr in edit["groups"].AsArray())
            {
                int first = gr[0].GetValue<int>(), count = gr[1].GetValue<int>(), part = gr[2].GetValue<int>();
                if (part < 0 || part >= parts.Count) throw new Exception($"the edit names part {part}; the model has {parts.Count}");
                for (int k = first; k < first + count; k++) trisOf[part].Add(k);
            }

            Chunk Make(int pi, List<int> tris)
            {
                var g = parts[pi]; var vd = g.VertexData; var (_, stride, flags, types, _, _) = orig[pi];
                var map = new Dictionary<int, int>(); var order = new List<int>(); var idx = new List<ushort>();
                foreach (var k in tris) for (int s = 0; s < 3; s++) { int v = T[k * 3 + s]; if (!map.TryGetValue(v, out var i)) { i = map[v] = order.Count; order.Add(v); } idx.Add((ushort)i); }
                if (order.Count == 0) { order.Add(-1); idx.AddRange(new ushort[] { 0, 0, 0 }); }
                var bytes = new byte[order.Count * stride]; var boneIds = new List<ushort>(g.BoneIds ?? Array.Empty<ushort>());
                for (int i = 0; i < order.Count; i++)
                {
                    int v = order[i], s = v < 0 ? 0 : Src[v], sp = s >> 16;
                    var from = orig[sp].stride == stride && orig[sp].flags == flags && orig[sp].types == types ? (orig[sp].bytes, (s & 0xFFFF) * stride) : (orig[pi].bytes, 0);
                    Array.Copy(from.Item1, from.Item2, bytes, i * stride, stride);
                }
                vd.VertexBytes = bytes; vd.VertexCount = order.Count;
                var changed = new bool[order.Count]; var mn = new Vector3(float.MaxValue); var mx = new Vector3(float.MinValue);
                for (int i = 0; i < order.Count; i++)
                {
                    int v = order[i]; if (v < 0) continue;
                    var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]); var n = new Vector3(N[v * 3], N[v * 3 + 1], N[v * 3 + 2]);
                    vd.SetVector3(i, 0, p); Set(vd, i, 3, new Vector4(n, 0));
                    byte[] ws = new byte[4], bi = new byte[4];
                    for (int k = 0; k < 4; k++)
                    {
                        ws[k] = (byte)W[v * 4 + k]; if (ws[k] == 0) continue;
                        int sk = boneSk[J[v * 4 + k]], at = boneIds.IndexOf((ushort)sk);
                        if (at < 0) { if (boneIds.Count >= Full) throw new Exception("a part uses more than 255 bones"); boneIds.Add((ushort)sk); at = boneIds.Count - 1; }
                        bi[k] = (byte)at;
                    }
                    Fix255(ws);
                    vd.SetColour(i, 1, new Color(ws[0], ws[1], ws[2], ws[3])); vd.SetColour(i, 2, new Color(bi[0], bi[1], bi[2], bi[3]));
                    changed[i] = Fresh[v] == 1 || Vector3.Distance(p, OrigPos(Src[v])) > 1e-6f || Vector3.Distance(n, OrigNormal(Src[v])) > 1e-4f;
                    mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
                }
                if (((flags >> 14) & 1) != 0) Tangents(vd, idx, changed);
                return new Chunk(bytes, order.Count, idx.ToArray(), boneIds.ToArray(), new AABB_s { Min = new Vector4(mn, 0), Max = new Vector4(mx, 0) });
            }

            var chunks = new List<List<Chunk>>();
            for (int pi = 0; pi < parts.Count; pi++)
            {
                var list = new List<Chunk>(); var cur = new List<int>(); var seen = new HashSet<int>();
                foreach (var k in trisOf[pi])
                {
                    int add = 0; for (int s = 0; s < 3; s++) if (!seen.Contains(T[k * 3 + s])) add++;
                    if (cur.Count > 0 && ((cur.Count + 1) * 3 > MaxIndices || seen.Count + add > MaxVertices)) { list.Add(Make(pi, cur)); cur = new(); seen.Clear(); }
                    cur.Add(k); for (int s = 0; s < 3; s++) seen.Add(T[k * 3 + s]);
                }
                list.Add(Make(pi, cur));
                chunks.Add(list);
            }

            Lower(y, orig, P, Src, Fresh, T, OrigPos);

            void Use(int pi, Chunk c)
            {
                var g = parts[pi]; var vd = g.VertexData;
                vd.VertexBytes = c.Bytes; vd.VertexCount = c.Count;
                g.VertexBuffer.Data1 = vd; g.VertexBuffer.Data2 = vd; g.VertexBuffer.VertexCount = (uint)c.Count;
                g.IndexBuffer.Indices = c.Indices; g.IndexBuffer.IndicesCount = (uint)c.Indices.Length;
                g.BoneIds = c.BoneIds; g.BoneIdsCount = (ushort)c.BoneIds.Length; g.AABB = c.Box;
            }
            var dr = y.Drawables[0];
            var tmp = Path.Combine(Path.GetTempPath(), "purefx-shape-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            try
            {
                for (int pi = 0; pi < parts.Count; pi++) Use(pi, chunks[pi][0]);
                dr.BuildAllModels(); dr.BuildVertexDecls();
                var doc = new System.Xml.XmlDocument(); doc.LoadXml(YddXml.GetXml(y, tmp));
                const string Path0 = "/DrawableDictionary/Item[1]/DrawableModelsHigh/Item/Geometries/Item";
                var nodes = doc.SelectNodes(Path0).Cast<System.Xml.XmlNode>().ToList();
                if (nodes.Count != parts.Count) throw new Exception($"the model's XML has {nodes.Count} high parts, expected {parts.Count}");
                for (int pi = 0; pi < parts.Count; pi++)
                {
                    var after = nodes[pi];
                    foreach (var c in chunks[pi].Skip(1))
                    {
                        Use(pi, c); dr.BuildAllModels(); dr.BuildVertexDecls();
                        var other = new System.Xml.XmlDocument(); other.LoadXml(YddXml.GetXml(y, tmp));
                        var node = doc.ImportNode(other.SelectNodes(Path0)[pi], true);
                        after.ParentNode.InsertAfter(node, after); after = node;
                    }
                }
                var outBytes = XmlYdd.GetYdd(doc, tmp).Save();
                var copy = (byte[])outBytes.Clone(); var be = RpfFile.CreateResourceFileEntry(ref copy, 0);
                var back = new YddFile(); back.Load(ResourceBuilder.Decompress(copy), be);
                foreach (var g in HighParts(back))
                    if (g.IndexBuffer.Indices.Length > MaxIndices || g.VertexData.VertexCount > MaxVertices) throw new Exception("a saved part is over the game's limit");
                return outBytes;
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        /// <summary>Medium and Low levels: each vertex moves like the 3 nearest High points (weighted by 1 / distance);
        /// triangles near a High triangle the edit removed are dropped.</summary>
        static void Lower(YddFile y, List<(byte[] bytes, int stride, uint flags, VertexDeclarationTypes types, int count, ushort[] tris)> orig, float[] P, int[] Src, int[] Fresh, int[] T, Func<int, Vector3> origPos)
        {
            var moves = new Dictionary<(int, int, int), (Vector3 at, Vector3 by)>();
            for (int v = 0; v < Src.Length; v++)
            {
                if (Fresh[v] == 1) continue;
                var at = origPos(Src[v]); var by = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) - at;
                moves[Grid(at)] = (at, by);
            }
            var pts = moves.Values.ToArray(); bool anyMove = pts.Any(m => m.by.LengthSquared() > 1e-12f);
            var present = new HashSet<(int, int, int)>();
            for (int k = 0; k + 2 < T.Length; k += 3)
            {
                var a = new[] { Src[T[k]], Src[T[k + 1]], Src[T[k + 2]] }; Array.Sort(a); present.Add((a[0], a[1], a[2]));
            }
            var gone = new List<Vector3>();
            for (int pi = 0; pi < orig.Count; pi++)
                for (int k = 0; k + 2 < orig[pi].tris.Length; k += 3)
                {
                    var a = new[] { pi * 65536 + orig[pi].tris[k], pi * 65536 + orig[pi].tris[k + 1], pi * 65536 + orig[pi].tris[k + 2] }; Array.Sort(a);
                    if (!present.Contains((a[0], a[1], a[2]))) gone.Add((origPos(a[0]) + origPos(a[1]) + origPos(a[2])) / 3);
                }
            var dr = y.Drawables[0]; var levels = new[] { dr.DrawableModels?.Med, dr.DrawableModels?.Low };
            foreach (var models in levels)
                foreach (var g in (models ?? Array.Empty<DrawableModel>()).SelectMany(m => m?.Geometries ?? Array.Empty<DrawableGeometry>()))
                {
                    var vd = g.VertexData; if (vd == null) continue;
                    if (anyMove)
                        for (int v = 0; v < vd.VertexCount; v++)
                        {
                            var p = vd.GetVector3(v, 0);
                            var near = pts.Select(m => (m, d: Vector3.Distance(m.at, p))).OrderBy(x => x.d).Take(3).ToArray();
                            if (near.Length == 0) continue;
                            if (near[0].d < 1e-6f) { vd.SetVector3(v, 0, p + near[0].m.by); continue; }
                            Vector3 sum = Vector3.Zero; float wsum = 0; foreach (var (m, dd) in near) { sum += m.by / dd; wsum += 1 / dd; }
                            vd.SetVector3(v, 0, p + sum / wsum);
                        }
                    if (gone.Count == 0) continue;
                    var ib = g.IndexBuffer.Indices; var keep = new List<ushort>(ib.Length);
                    for (int k = 0; k + 2 < ib.Length; k += 3)
                    {
                        var c = (vd.GetVector3(ib[k], 0) + vd.GetVector3(ib[k + 1], 0) + vd.GetVector3(ib[k + 2], 0)) / 3;
                        if (gone.Any(x => Vector3.DistanceSquared(x, c) < LowCut * LowCut)) continue;
                        keep.Add(ib[k]); keep.Add(ib[k + 1]); keep.Add(ib[k + 2]);
                    }
                    if (keep.Count == 0) keep.AddRange(new ushort[] { 0, 0, 0 });
                    g.IndexBuffer.Indices = keep.ToArray(); g.IndexBuffer.IndicesCount = (uint)keep.Count;
                }
        }

        static void Tangents(VertexData vd, List<ushort> idx, bool[] changed)
        {
            int n = vd.VertexCount; var tan = new Vector3[n]; var bit = new Vector3[n];
            for (int k = 0; k + 2 < idx.Count; k += 3)
            {
                int a = idx[k], b = idx[k + 1], c = idx[k + 2];
                if (!changed[a] && !changed[b] && !changed[c]) continue;
                var pa = vd.GetVector3(a, 0); var e1 = vd.GetVector3(b, 0) - pa; var e2 = vd.GetVector3(c, 0) - pa;
                var ua = Studio.Get(vd, a, 6); var ub = Studio.Get(vd, b, 6); var uc = Studio.Get(vd, c, 6);
                float s1 = ub.X - ua.X, t1 = ub.Y - ua.Y, s2 = uc.X - ua.X, t2 = uc.Y - ua.Y, r = s1 * t2 - s2 * t1;
                if (MathF.Abs(r) < 1e-12f) continue;
                var sd = (e1 * t2 - e2 * t1) / r; var td = (e2 * s1 - e1 * s2) / r;
                foreach (var v in new[] { a, b, c }) { tan[v] += sd; bit[v] += td; }
            }
            for (int v = 0; v < n; v++)
            {
                if (!changed[v] || tan[v].LengthSquared() < 1e-20f) continue;
                var nn = Studio.Get(vd, v, 3); var nv = new Vector3(nn.X, nn.Y, nn.Z);
                var t = tan[v] - nv * Vector3.Dot(nv, tan[v]); if (t.LengthSquared() < 1e-20f) continue; t.Normalize();
                float w = Vector3.Dot(Vector3.Cross(nv, t), bit[v]) < 0 ? -1 : 1;
                Set(vd, v, 14, new Vector4(t, w));
            }
        }

        static void Set(VertexData vd, int v, int c, Vector4 x)
        {
            switch (vd.Info.GetComponentType(c))
            {
                case VertexComponentType.Float3: vd.SetVector3(v, c, new Vector3(x.X, x.Y, x.Z)); break;
                case VertexComponentType.Float4: vd.SetVector4(v, c, x); break;
                default: throw new Exception($"vertex part {c} has type {vd.Info.GetComponentType(c)}, which shaping can't write yet");
            }
        }

        static void Fix255(byte[] ws)
        {
            int sum = ws.Sum(x => x); if (sum == 255 || sum == 0) { if (sum == 0) ws[0] = 255; return; }
            int big = Array.IndexOf(ws, ws.Max()); ws[big] = (byte)Math.Clamp(ws[big] + 255 - sum, 0, 255);
        }

    }
}
