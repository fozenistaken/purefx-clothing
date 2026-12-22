using System.Security.Cryptography;

namespace ArmFit.Pipe
{
    public sealed class FitTorsos
    {
        sealed record Use(string Id, string[] Files, string Mesh, string Hash, bool Own);

        /// <summary>A torso shaped in the Library. At: its number, null until it has one. Model: null when the file is gone.</summary>
        public sealed class Shape { public string Id; public FitSlots.Spot At; public string Model; }

        const string MeshMark = "mesh:", UseMark = "use:", ShapeUse = "torso/shape/";

        public readonly FitSlots Slots;
        readonly List<Use> uses = new();
        readonly Dictionary<string, FitSlots.Spot> spotOf = new();
        readonly Dictionary<FitSlots.Spot, (string hash, string mesh)> content = new();
        readonly char gender; readonly int max;
        readonly List<Shape> pending = new(); readonly Queue<FitSlots.Spot> gaps = new();

        public int Count => content.Count;

        public FitTorsos(Layout locked, char gender, string resource, Func<int, string> nameOf, int max)
        {
            this.gender = gender; this.max = max;
            Slots = new FitSlots(locked, gender, "torso", 3, resource, nameOf, max);
        }

        public void Want(string id, string[] files, string mesh, bool own = false) =>
            uses.Add(new(id, files, mesh, Convert.ToHexString(MD5.HashData(File.ReadAllBytes(mesh))), own));

        static string Marked(Layout.Place p, string mark) => p.Files.FirstOrDefault(f => f.StartsWith(mark, StringComparison.Ordinal))?[mark.Length..];
        static string SlotId(string coll, int index) => $"torso/slot/{coll}:{index}#{coll}:{index}";

        /// <summary>Shaped torsos take their numbers before Place gives the fit's own torsos theirs: the exported number first,
        /// else the saved one; a shape without one gets the next free number in Place. A number whose model is gone keeps the
        /// model the last fit made of it (haveModel), else `bare`, so it never turns into an empty arm.</summary>
        public void Hold(List<Shape> shapes, Func<string, bool> haveModel, string bare)
        {
            var exported = new Dictionary<string, Layout.Place>(); var start = Slots.Names.ToDictionary(n => n, Slots.Size);
            foreach (var (_, p) in Slots.Old) if (Marked(p, UseMark) is string use && use.StartsWith(ShapeUse, StringComparison.Ordinal)) exported.TryAdd(use, p);
            var taken = Slots.Old.Select(o => new FitSlots.Spot(o.place.Collection, o.place.Index)).ToHashSet();
            void Put(string use, FitSlots.Spot at, string model, string made)
            {
                var hash = model == null && made != null && haveModel(made) ? made : Convert.ToHexString(MD5.HashData(File.ReadAllBytes(model ??= bare)));
                content[Slots.At(SlotId(at.Coll, at.Index), at.Coll, at.Index, new[] { MeshMark + hash, UseMark + use })] = (hash, model);
            }
            foreach (var s in shapes)
            {
                exported.Remove(ShapeEdit.LayoutId(s.Id), out var p);
                if (p != null) s.At = new(p.Collection, p.Index);
                else if (s.At != null && (taken.Contains(s.At) || content.ContainsKey(s.At) || s.At.Index >= max)) s.At = null;
                if (s.At != null) Put(ShapeEdit.LayoutId(s.Id), s.At, s.Model, p == null ? null : Marked(p, MeshMark));
                else if (s.Model != null) pending.Add(s);
            }
            foreach (var (use, p) in exported) Put(use, new(p.Collection, p.Index), null, Marked(p, MeshMark));
            foreach (var coll in Slots.Names)
                for (int i = start.GetValueOrDefault(coll); i < Slots.Size(coll); i++)
                    if (!content.ContainsKey(new(coll, i))) gaps.Enqueue(new(coll, i));
        }

        public void Place()
        {
            var owners = new Layout(); var slotOf = new Dictionary<string, Layout.Place>(); var held = new Dictionary<string, List<Layout.Place>>();
            foreach (var (_, p) in Slots.Old)
            {
                if (Marked(p, UseMark) is string use && !slotOf.ContainsKey(use))
                {
                    slotOf[use] = p;
                    owners.Pieces[use] = new Layout.Place { G = p.G, Slot = p.Slot, Collection = p.Collection, Index = p.Index, Files = p.Files.Skip(2).ToArray() };
                }
                if (Marked(p, MeshMark) is string hash) { if (!held.TryGetValue(hash, out var l)) held[hash] = l = new(); l.Add(p); }
            }
            var known = Layout.Match(owners, uses.Select(u => (u.Id, gender.ToString(), "3", u.Files))).ToDictionary(m => m.Key, m => slotOf[m.Value]);
            var byHash = new Dictionary<string, FitSlots.Spot>();

            bool Free(Layout.Place p) => !content.ContainsKey(new(p.Collection, p.Index));
            void Set(Use u, string coll, int index)
            {
                var s = Slots.At(SlotId(coll, index), coll, index, u.Files.Prepend(UseMark + u.Id).Prepend(MeshMark + u.Hash).ToArray());
                spotOf[u.Id] = s; content[s] = (u.Hash, u.Mesh);
                if (!u.Own) byHash.TryAdd(u.Hash, s);
            }

            foreach (var u in uses)
                if (known.TryGetValue(u.Id, out var p) && Marked(p, MeshMark) == u.Hash && Free(p)) Set(u, p.Collection, p.Index);
            foreach (var u in uses.Where(u => !u.Own && !spotOf.ContainsKey(u.Id)))
                if (byHash.TryGetValue(u.Hash, out var s)) spotOf[u.Id] = s;
                else if (held.TryGetValue(u.Hash, out var l) && l.FirstOrDefault(Free) is { } p) Set(u, p.Collection, p.Index);
            foreach (var u in uses.Where(u => !spotOf.ContainsKey(u.Id)))
                if (!u.Own && byHash.TryGetValue(u.Hash, out var s)) spotOf[u.Id] = s;
                else if (known.TryGetValue(u.Id, out var p) && Free(p)) Set(u, p.Collection, p.Index);
                else if (gaps.TryDequeue(out var gap)) Set(u, gap.Coll, gap.Index);
                else { var (coll, index) = Slots.Next(); Set(u, coll, index); }
            foreach (var s in pending)
            {
                var (coll, index) = Slots.Next(); var hash = Convert.ToHexString(MD5.HashData(File.ReadAllBytes(s.Model)));
                s.At = Slots.At(SlotId(coll, index), coll, index, new[] { MeshMark + hash, UseMark + ShapeEdit.LayoutId(s.Id) }); content[s.At] = (hash, s.Model);
            }
        }

        public void KeepOld(Func<string, bool> haveModel)
        {
            foreach (var (id, p) in Slots.Old.ToList())
            {
                var spot = new FitSlots.Spot(p.Collection, p.Index);
                if (!Free(spot) || Marked(p, MeshMark) is not string hash || !haveModel(hash)) continue;
                Slots.At(id, p.Collection, p.Index, p.Files);
                content[spot] = (hash, null);
            }
            bool Free(FitSlots.Spot s) => !content.ContainsKey(s);
        }

        public static void Check(string jobFile)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(jobFile));
            string Text(string name) => doc.RootElement.GetProperty(name).GetString();
            var t = new FitTorsos(Layout.Load(Text("layout")), 'm', "torsos", i => $"arms_m{i + 1}", doc.RootElement.GetProperty("max").GetInt32());
            var kept = doc.RootElement.GetProperty("kept").EnumerateArray().Select(x => x.GetString()).ToHashSet();
            var uses = doc.RootElement.GetProperty("uses").EnumerateArray().Select(u => (id: u.GetProperty("id").GetString(), files: u.GetProperty("files").EnumerateArray().Select(f => f.GetString()).ToArray(), mesh: u.GetProperty("mesh").GetString())).ToList();
            string Maybe(string name) => doc.RootElement.TryGetProperty(name, out var v) ? v.GetString() : null;
            var shapes = Maybe("shaped") is string shaped ? ShapeEdit.Shapes(shaped, 'm') : new();
            t.Hold(shapes, hash => kept.Contains(hash), Maybe("bare"));
            foreach (var u in uses) t.Want(FitSlots.Id("torso", "tee", u.id, u.id), u.files, u.mesh);
            t.Place();
            t.KeepOld(hash => kept.Contains(hash));
            var fit = new FitPart(); fit.Take(t.Slots.Part());
            new Layout { Fit = fit }.Save(Text("out"));
            if (Maybe("shaped") is string folder) ShapeEdit.Placed(folder, 'm', shapes);
            SafeFile.WriteAllText(Text("out") + ".spots.json", System.Text.Json.JsonSerializer.Serialize(uses.ToDictionary(u => u.id, u => { var s = t.Of(FitSlots.Id("torso", "tee", u.id, u.id)); return $"{s.Coll}:{s.Index}"; })));
        }

        public FitSlots.Spot Of(string id) => spotOf[id];
        public (string hash, string mesh) At(FitSlots.Spot s) => content.GetValueOrDefault(s);
    }
}
