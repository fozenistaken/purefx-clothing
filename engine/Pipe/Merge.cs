using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    /// <summary>
    /// Add-only merge of clothing packs into the packs a server already runs. The server's packs ("base") are never
    /// renumbered: saved outfits, wardrobes and item lists store drawable numbers, and removing or moving one item shifts
    /// every later number. Items of the other packs ("add") are compared with the server's items:
    /// - duplicate: same model and every colour looks the same -> left out;
    /// - colours: same model, some colours the server item lacks -> those colours go onto the server item (after its last
    ///   colour, so no colour letter changes), or become a new item;
    /// - similar: a model close to a server model (same vertex count within 2 %, same size within 5 mm) -> added, marked
    ///   for a look;
    /// - new: added.
    /// `merge plan &lt;merge.json&gt;` writes &lt;out&gt;/merge_plan.json with a default action per item and small colour
    /// pictures; the user can change any action (skip / colours / newonly / new) before `merge apply &lt;merge.json&gt;`.
    /// </summary>
    public static partial class Merge
    {
        internal const double SameMean = 4, SameTile = 14;

        public sealed class Config
        {
            public List<string> Base { get; set; } = new();   // the server's packs in ensure order
            public List<string> Add { get; set; } = new();    // packs whose new items are added, in order
            public string Out { get; set; }
            public double Load { get; set; } = 0.7;
            // two colours count as the same picture when, compared at 64 x 64, the average difference is at most
            // ColourMean and no 8 x 8 tile differs by more than ColourTile (0-255 per channel): compression changes a
            // picture a little everywhere, a different design changes some tile a lot
            public double ColourMean { get; set; } = SameMean;
            public double ColourTile { get; set; } = SameTile;
            public string OutName { get; set; } = "purefx_added";
            // the server resource whose last collection (per body) takes the added items; default: the last server pack
            public string AppendTo { get; set; }
            public int MaxCollections { get; set; } = 10;
            // optional: server collections to fill in this order instead of the end of the append-to pack
            public List<string> AppendCollections { get; set; }
            // the loose model match: an item without an exact model twin matches one in the same slot whose vertex count is
            // within 5 % and whose 1 cm cells overlap this much (0..1; 0 = off). The same model exported again (other
            // packs re-save it) differs by tiny amounts that break the exact fingerprint. Example: 0.8
            public double LooseModel { get; set; } = 0;
        }

        public sealed class PlanColour { public string L { get; set; } public string Match { get; set; } public string Pic { get; set; } public double Diff { get; set; } }
        public sealed class PlanItem
        {
            public string Key { get; set; }        // ped|collection|prefix|index of the add pack's item
            public string Resource { get; set; }
            public string Kind { get; set; }       // duplicate | colours | similar | new | broken
            public string Match { get; set; }      // the server item (or an item added before) it was compared with
            public int MatchColours { get; set; }
            public List<string> MatchPics { get; set; } = new();
            public List<PlanColour> Colours { get; set; } = new();
            public string Action { get; set; }     // skip | colours | newonly | new
            public string Note { get; set; }
        }
        public sealed class Plan
        {
            public List<string> Base { get; set; } = new();
            public List<string> Add { get; set; } = new();
            public Dictionary<string, int> Kinds { get; set; } = new();
            public List<PlanItem> Items { get; set; } = new();
        }

        internal sealed class Item
        {
            public Collection C; public PackResource R; public string Prefix; public int Index; public bool Prop; public bool FromBase;
            public List<string> Models = new();                 // main model files (one per skin-tone variant), not alternates
            public SortedDictionary<char, string> Tex = new();  // colour letter -> texture file used to compare / show it
            public int ColourCount;
            public string Geo; public int Verts; public float[] Box; public string Error;
            public HashSet<(int, int, int)> Vox = new();   // 1 cm cells holding a vertex (the loose model match)
            public Dictionary<char, byte[]> Sig = new();
            public bool[] Mask;                                 // texture area the model uses (64 x 64)
            public string Key => $"{C.Ped}|{C.Name}|{Prefix}|{Index}".ToLowerInvariant();
        }

        static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        public static int Run(string[] args)
        {
            var C = JsonSerializer.Deserialize<Config>(File.ReadAllText(args[2]), Json);
            Throttle.Set(C.Load);
            Directory.CreateDirectory(C.Out);
            return args[1] switch
            {
                "plan" => MakePlan(C),
                "apply" => Apply(C),
                _ => throw new Exception("merge plan|apply <merge.json>"),
            };
        }

        static int MakePlan(Config C)
        {
            var flags = new ConcurrentBag<Dictionary<string, string>>();
            void Flag(string k, string r) => flags.Add(new() { ["key"] = k, ["reason"] = r });
            var prog = new Progress(C.Out); prog.Stage("reading");
            var baseRes = Packs.Read(C.Base, Flag); var addRes = Packs.Read(C.Add, Flag);
            var baseItems = baseRes.SelectMany(r => r.Collections.Where(c => c.Ymt != null).SelectMany(c => Items(r, c, true))).ToList();
            var addItems = addRes.SelectMany(r => r.Collections.Where(c => c.Ymt != null).SelectMany(c => Items(r, c, false))).ToList();
            Console.WriteLine($"merge plan: {baseItems.Count} server items in {baseRes.Count} resources, {addItems.Count} items to add from {addRes.Count} resources");

            // model fingerprints for everything (the slow part: every model is opened once)
            var all = baseItems.Concat(addItems).ToList();
            prog.Plan("model", all.Count); prog.Stage("reading models");
            Nd.ParallelFor(all.Count, i =>
            {
                prog.Start("model");
                try { Fingerprint(all[i]); } catch (Exception e) { all[i].Error = e.Message; }
                prog.Done("model");
            });

            // colour pictures: only where a model matches (the rest needs no colour comparison)
            var byGeo = baseItems.Where(b => b.Geo != null).GroupBy(b => (b.C.Ped, b.Prefix, b.Geo)).ToDictionary(g => g.Key, g => g.ToList());
            var needSig = new HashSet<Item>();
            foreach (var a in addItems.Where(a => a.Geo != null))
                if (byGeo.TryGetValue((a.C.Ped, a.Prefix, a.Geo), out var ms)) { needSig.Add(a); foreach (var m in ms) needSig.Add(m); }
            // add items can match each other too (the same item in two add packs)
            foreach (var g in addItems.Where(a => a.Geo != null).GroupBy(a => (a.C.Ped, a.Prefix, a.Geo)).Where(g => g.Count() > 1)) foreach (var a in g) needSig.Add(a);
            // loose twins of add items that have no exact one (Config.LooseModel)
            var loose = new Dictionary<Item, Item>();
            if (C.LooseModel > 0)
            {
                var exact = new HashSet<Item>(needSig);
                var pool = baseItems.Where(b => b.Geo != null).GroupBy(b => (b.C.Ped, b.Prefix)).ToDictionary(g => g.Key, g => g.ToList());
                foreach (var a in addItems.Where(a => a.Geo != null && !exact.Contains(a)))
                {
                    if (!pool.TryGetValue((a.C.Ped, a.Prefix), out var lst)) continue;
                    Item best = null; double bj = C.LooseModel;
                    foreach (var b in lst)
                    {
                        if (b.Verts == 0 || Math.Abs(a.Verts - b.Verts) > 0.05 * Math.Max(a.Verts, b.Verts)) continue;
                        double j = Jaccard(a.Vox, b.Vox); if (j >= bj) { bj = j; best = b; }
                    }
                    if (best != null) { loose[a] = best; needSig.Add(a); needSig.Add(best); }
                }
                Console.WriteLine($"loose model matches: {loose.Count}");
            }
            var sigList = needSig.ToList();
            prog.Plan("colour", sigList.Count); prog.Stage("comparing colours");
            Nd.ParallelFor(sigList.Count, i => { prog.Start("colour"); Signatures(sigList[i]); prog.Done("colour"); });

            var plan = new Plan { Base = C.Base, Add = C.Add };
            var picDir = Path.Combine(C.Out, "merge_pics"); Directory.CreateDirectory(picDir);
            var added = new Dictionary<(string, string, string), List<Item>>();   // add items kept so far, by model
            var similar = baseItems.Where(b => b.Geo != null).GroupBy(b => (b.C.Ped, b.Prefix)).ToDictionary(g => g.Key, g => g.ToList());
            var pics = new List<(Item item, char l, string file)>();
            foreach (var a in addItems)
            {
                var p = new PlanItem { Key = a.Key, Resource = a.R.Name };
                plan.Items.Add(p);
                if (a.Geo == null)
                {
                    p.Kind = "broken"; p.Action = "skip"; p.Note = (a.Error ?? "no model file") + ": nothing to show in game";
                    foreach (var (l, f) in a.Tex) p.Colours.Add(new PlanColour { L = l.ToString() });
                    continue;
                }
                var cands = new List<Item>();
                if (byGeo.TryGetValue((a.C.Ped, a.Prefix, a.Geo), out var bm)) cands.AddRange(bm);
                if (added.TryGetValue((a.C.Ped, a.Prefix, a.Geo), out var am)) cands.AddRange(am);
                if (cands.Count == 0 && loose.TryGetValue(a, out var lm)) { cands.Add(lm); p.Note = $"the same model by shape ({Jaccard(a.Vox, lm.Vox):F2} of its 1 cm cells), not by exact vertices"; }
                Item best = null; Dictionary<char, (char l, double d)> bestMap = null; int bestHits = -1;
                foreach (var m in cands)
                {
                    var map = new Dictionary<char, (char, double)>();
                    foreach (var (l, sa) in a.Sig)
                    {
                        (char l, double d) hit = ('\0', double.MaxValue);
                        foreach (var (ml, sb) in m.Sig)
                        {
                            var (mean, tile) = Diff(sa, sb, a.Mask);
                            if (mean <= C.ColourMean && tile <= C.ColourTile && mean < hit.d) hit = (ml, mean);
                        }
                        if (hit.l != '\0') map[l] = hit;
                    }
                    if (map.Count > bestHits) { best = m; bestMap = map; bestHits = map.Count; }
                }
                foreach (var l in a.Tex.Keys)
                {
                    var pc = new PlanColour { L = l.ToString() };
                    if (bestMap != null && bestMap.TryGetValue(l, out var h)) { pc.Match = h.l.ToString(); pc.Diff = Math.Round(h.d, 2); }
                    p.Colours.Add(pc);
                }
                if (best != null)
                {
                    p.Match = best.Key; p.MatchColours = best.ColourCount;
                    int fresh = p.Colours.Count(c => c.Match == null);
                    if (fresh == 0 && a.ColourCount > 0) { p.Kind = "duplicate"; p.Action = "skip"; }
                    else
                    {
                        p.Kind = "colours";
                        // onto the server item when its colours plus the new ones still fit (a..z); an item added earlier
                        // in this merge is not edited: the new colours become their own item
                        p.Action = best.FromBase && best.ColourCount + fresh <= 26 ? "colours" : "newonly";
                        if (best.FromBase && best.ColourCount + fresh > 26) p.Note = $"{best.ColourCount} + {fresh} colours would pass the game's 26 (a..z)";
                        foreach (var (l, f) in a.Tex) pics.Add((a, l, f));
                        foreach (var (l, f) in best.Tex) pics.Add((best, l, f));
                        p.MatchPics = best.Tex.Keys.Select(l => PicName(best, l)).ToList();
                    }
                }
                else
                {
                    var near = similar.TryGetValue((a.C.Ped, a.Prefix), out var sl) ? sl.Where(b => Near(a, b)).OrderBy(b => Math.Abs(b.Verts - a.Verts)).FirstOrDefault() : null;
                    p.Kind = near != null ? "similar" : "new"; p.Action = "new";
                    if (near != null)
                    {
                        p.Match = near.Key; p.MatchColours = near.ColourCount; p.Note = $"{a.Verts} vertices against {near.Verts}: maybe the same item exported again";
                        foreach (var (l, f) in a.Tex) pics.Add((a, l, f));
                        foreach (var (l, f) in near.Tex) pics.Add((near, l, f));
                        p.MatchPics = near.Tex.Keys.Select(l => PicName(near, l)).ToList();
                    }
                }
                if (p.Action != "skip")
                {
                    if (!added.TryGetValue((a.C.Ped, a.Prefix, a.Geo), out var list)) added[(a.C.Ped, a.Prefix, a.Geo)] = list = new();
                    list.Add(a);
                }
                foreach (var pc in p.Colours) if (pics.Any(x => x.item == a && x.l.ToString() == pc.L)) pc.Pic = PicName(a, pc.L[0]);
            }
            // review pictures (colour textures, small)
            var picList = pics.GroupBy(x => PicName(x.item, x.l)).Select(g => g.First()).ToList();
            prog.Plan("picture", picList.Count); prog.Stage("pictures for review");
            Nd.ParallelFor(picList.Count, i =>
            {
                prog.Start("picture");
                var (it, l, f) = picList[i];
                try
                {
                    var t = Load(f, 160);
                    if (t != null)
                    {
                        int w = t.W, h = t.H; double s = 160.0 / Math.Max(w, h); int nw = Math.Max(1, (int)(w * s)), nh = Math.Max(1, (int)(h * s));
                        var px = Fixes.Resample(t.Px, w, h, nw, nh);
                        var rgba = new byte[px.Length]; for (int k = 0; k < px.Length; k += 4) { rgba[k] = px[k + 2]; rgba[k + 1] = px[k + 1]; rgba[k + 2] = px[k]; rgba[k + 3] = 255; }
                        Studio.SaveWebp(Path.Combine(picDir, PicName(it, l)), rgba, nw, nh, 80);
                    }
                }
                catch (Exception e) { Flag(it.Key, $"colour {l}: no picture ({e.Message})"); }
                prog.Done("picture");
            });

            plan.Kinds = plan.Items.GroupBy(i => i.Kind).ToDictionary(g => g.Key, g => g.Count());
            SafeFile.WriteAllText(Path.Combine(C.Out, "merge_plan.json"), JsonSerializer.Serialize(plan, Json));
            SafeFile.WriteAllText(Path.Combine(C.Out, "flags.json"), JsonSerializer.Serialize(flags.ToList(), Json));
            prog.Stage("done");
            Console.WriteLine($"merge plan: {string.Join(", ", plan.Kinds.Select(k => $"{k.Value} {k.Key}"))}; actions: {string.Join(", ", plan.Items.GroupBy(i => i.Action).Select(g => $"{g.Count()} {g.Key}"))}");
            Console.WriteLine($"plan in {Path.Combine(C.Out, "merge_plan.json")}");
            return 0;
        }

        static string PicName(Item it, char l) => Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(it.Key + "|" + l)))[..16].ToLowerInvariant() + ".webp";

        /// <summary>Every drawable and prop of a collection, with its main models and one texture file per colour.</summary>
        internal static List<Item> Items(PackResource r, Collection c, bool fromBase)
        {
            var byItem = new Dictionary<(string, int), List<string>>();
            foreach (var f in c.Files)
            {
                var n = Path.GetFileName(f); int k = n.IndexOf('^'); if (k < 0) continue;
                var p = Packs.Parse(n[(k + 1)..]); if (p == null) continue;
                var key = (p.Value.prefix, p.Value.index);
                if (!byItem.TryGetValue(key, out var l)) byItem[key] = l = new();
                l.Add(f);
            }
            var list = new List<Item>();
            void One(string prefix, int i, bool prop, int colours)
            {
                var it = new Item { C = c, R = r, Prefix = prefix, Index = i, Prop = prop, FromBase = fromBase, ColourCount = colours };
                var files = byItem.GetValueOrDefault((prefix, i)) ?? new();
                // main models: jbib_005_u.ydd / jbib_005_r.ydd (not the alternates jbib_005_u_1.ydd), props p_head_005.ydd
                var main = new Regex(prop ? $@"\^{Regex.Escape(prefix)}_{i:000}\.ydd$" : $@"\^{Regex.Escape(prefix)}_{i:000}_[a-z]\.ydd$", RegexOptions.IgnoreCase);
                it.Models = files.Where(f => main.IsMatch(Path.GetFileName(f)))
                    .OrderBy(f => Path.GetFileName(f)[(Path.GetFileName(f).IndexOf('^') + 1)..], StringComparer.OrdinalIgnoreCase).ToList();
                var rx = new Regex(prop ? $@"\^{Regex.Escape(prefix)}_diff_{i:000}_([a-z])\.ytd$" : $@"\^{Regex.Escape(prefix)}_diff_{i:000}_([a-z])_([a-z]+)\.ytd$", RegexOptions.IgnoreCase);
                foreach (var g in files.Select(f => (f, m: rx.Match(Path.GetFileName(f)))).Where(x => x.m.Success).GroupBy(x => char.ToLowerInvariant(x.m.Groups[1].Value[0])))
                    it.Tex[g.Key] = g.OrderBy(x => prop ? 0 : Pictures.RacePref(x.m.Groups[2].Value)).First().f;
                list.Add(it);
            }
            foreach (var (prefix, n) in c.Drawables) for (int i = 0; i < n; i++) One(prefix, i, false, c.Colours[prefix][i]);
            foreach (var (slot, n) in c.Props) for (int i = 0; i < n; i++) One(slot, i, true, c.PropColours.TryGetValue(slot, out var pc) && i < pc.Length ? pc[i] : 1);
            return list;
        }

        /// <summary>Model fingerprint: the set of vertex positions (0.5 mm grid) of every main model's high detail, so
        /// a model re-saved, compressed or split into parts (vertices copied into two parts) still matches.</summary>
        internal static void Fingerprint(Item it)
        {
            if (it.Models.Count == 0) { it.Error = "no model file"; return; }
            using var sha = SHA1.Create(); var all = new List<byte>(); int verts = 0;
            float[] box = { float.MaxValue, float.MaxValue, float.MaxValue, float.MinValue, float.MinValue, float.MinValue };
            foreach (var m in it.Models)
            {
                var (d, e) = Studio.ReadResource(m); var y = new YddFile(); y.Load(d, e);
                var set = new HashSet<(long, long, long)>();
                // the triangles too, each as its three corner positions: a model cut down by dropping triangles (a torso
                // with or without collar skin keeps every vertex of the arm) is another model
                var tris = new HashSet<(long, long, long, long, long, long, long, long, long)>();
                foreach (var dr in y.Drawables ?? Array.Empty<Drawable>())
                    foreach (var model in dr?.DrawableModels?.High ?? Array.Empty<DrawableModel>())
                        foreach (var g in model?.Geometries ?? Array.Empty<DrawableGeometry>())
                        {
                            var vd = g?.VertexData; if (vd == null) continue;
                            UvMask(it, vd, g.IndexBuffer?.Indices);
                            var ib = g.IndexBuffer?.Indices;
                            if (ib != null)
                                for (int t = 0; t + 2 < ib.Length; t += 3)
                                {
                                    (long, long, long) Q(int v) { var q = vd.GetVector3(v, 0); return ((long)Math.Round(q.X * 2000), (long)Math.Round(q.Y * 2000), (long)Math.Round(q.Z * 2000)); }
                                    var c3 = new[] { Q(ib[t]), Q(ib[t + 1]), Q(ib[t + 2]) }.OrderBy(c => c).ToArray();
                                    tris.Add((c3[0].Item1, c3[0].Item2, c3[0].Item3, c3[1].Item1, c3[1].Item2, c3[1].Item3, c3[2].Item1, c3[2].Item2, c3[2].Item3));
                                }
                            for (int v = 0; v < vd.VertexCount; v++)
                            {
                                var p = vd.GetVector3(v, 0);
                                it.Vox.Add(((int)MathF.Floor(p.X * 100), (int)MathF.Floor(p.Y * 100), (int)MathF.Floor(p.Z * 100)));
                                set.Add(((long)Math.Round(p.X * 2000), (long)Math.Round(p.Y * 2000), (long)Math.Round(p.Z * 2000)));
                                box[0] = Math.Min(box[0], p.X); box[1] = Math.Min(box[1], p.Y); box[2] = Math.Min(box[2], p.Z);
                                box[3] = Math.Max(box[3], p.X); box[4] = Math.Max(box[4], p.Y); box[5] = Math.Max(box[5], p.Z);
                            }
                        }
                verts += set.Count;
                // the skin-tone suffix (u / r) is part of the model's identity
                var n = Path.GetFileName(m); all.AddRange(System.Text.Encoding.ASCII.GetBytes(n[^6..].ToLowerInvariant()));
                foreach (var (x, yy, z) in set.OrderBy(t => t)) { all.AddRange(BitConverter.GetBytes(x)); all.AddRange(BitConverter.GetBytes(yy)); all.AddRange(BitConverter.GetBytes(z)); }
                all.AddRange(BitConverter.GetBytes(tris.Count));
                foreach (var tr in tris.OrderBy(t => t))
                    foreach (var x9 in new[] { tr.Item1, tr.Item2, tr.Item3, tr.Item4, tr.Item5, tr.Item6, tr.Item7, tr.Item8, tr.Item9 }) all.AddRange(BitConverter.GetBytes(x9));
            }
            if (verts == 0) { it.Error = "model has no vertices"; return; }
            it.Geo = Convert.ToHexString(sha.ComputeHash(all.ToArray())); it.Verts = verts; it.Box = box;
        }

        static double Jaccard(HashSet<(int, int, int)> a, HashSet<(int, int, int)> b)
        {
            if (a.Count == 0 || b.Count == 0) return 0;
            var (s, l) = a.Count < b.Count ? (a, b) : (b, a); int inter = 0; foreach (var x in s) if (l.Contains(x)) inter++;
            return (double)inter / (a.Count + b.Count - inter);
        }

        static bool Near(Item a, Item b) =>
            b.Verts > 0 && Math.Abs(a.Verts - b.Verts) <= 0.02 * Math.Max(a.Verts, b.Verts) && a.Box != null && b.Box != null &&
            Enumerable.Range(0, 6).All(k => Math.Abs(a.Box[k] - b.Box[k]) <= 0.005f);

        static Tex Load(string ytd, int max)
        {
            try { return Pictures.LoadYtd(ytd, max); }
            catch
            {
                // odd-sized textures CodeWalker can't decode: the full level through the engine's own decoder
                var (d, e) = Studio.ReadResource(ytd); var y = new YtdFile(); y.Load(d, e);
                var t = Pictures.ColourTexture(y);
                return t == null ? null : new Tex { W = t.Width, H = t.Height, Px = Fixes.Pixels(t) };
            }
        }

        const int S = 64;
        internal static void Signatures(Item it)
        {
            foreach (var (l, f) in it.Tex)
                try
                {
                    var t = Load(f, S * 2); if (t == null) continue;
                    // halve in 2 x 2 steps first: a texture without mips taken from 2048 to 64 in one bilinear step is
                    // noise, and the same design with mips then looks different
                    byte[] px = t.Px; int w = t.W, h = t.H;
                    while (w >= 2 * S && h >= 2 * S) { px = Half(px, w, h); w >>= 1; h >>= 1; }
                    it.Sig[l] = Fixes.Resample(px, w, h, S, S);
                }
                catch { }
        }

        const int FullSize = 512, FullBlock = 16;
        const double FullDiff = 10;

        internal static byte[] FullPicture(string ytd)
        {
            var t = Load(ytd, FullSize * 2); if (t == null) return null;
            byte[] px = t.Px; int w = t.W, h = t.H;
            while (w >= 2 * FullSize && h >= 2 * FullSize) { px = Half(px, w, h); w >>= 1; h >>= 1; }
            return Fixes.Resample(px, w, h, FullSize, FullSize);
        }

        internal static bool SameAtFullSize(byte[] a, byte[] b, bool[] mask)
        {
            int cell = FullSize / S;
            for (int by = 0; by < FullSize; by += FullBlock)
                for (int bx = 0; bx < FullSize; bx += FullBlock)
                {
                    double sum = 0; int n = 0;
                    for (int y = by; y < by + FullBlock; y++)
                        for (int x = bx; x < bx + FullBlock; x++)
                        {
                            if (mask != null && !mask[y / cell * S + x / cell]) continue;
                            int o = (y * FullSize + x) * 4; double vis = Math.Max(a[o + 3], b[o + 3]) / 255.0; n++;
                            sum += vis * (Math.Abs(a[o] - b[o]) + Math.Abs(a[o + 1] - b[o + 1]) + Math.Abs(a[o + 2] - b[o + 2])) / 3;
                        }
                    if (n >= 64 && sum / n > FullDiff) return false;
                }
            return true;
        }

        static byte[] Half(byte[] p, int w, int h)
        {
            int nw = w >> 1, nh = h >> 1; var o = new byte[nw * nh * 4];
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                    for (int c = 0; c < 4; c++)
                        o[(y * nw + x) * 4 + c] = (byte)((p[((y * 2) * w + x * 2) * 4 + c] + p[((y * 2) * w + x * 2 + 1) * 4 + c] + p[((y * 2 + 1) * w + x * 2) * 4 + c] + p[((y * 2 + 1) * w + x * 2 + 1) * 4 + c] + 2) / 4);
            return o;
        }

        /// <summary>Marks the texture area a part's triangles cover (64 x 64, one texel of margin): the rest of a
        /// texture is never seen in game, and packs fill it with anything (white in one, black in another).</summary>
        static void UvMask(Item it, VertexData vd, ushort[] ind)
        {
            if (ind == null) return;
            it.Mask ??= new bool[S * S];
            try
            {
                for (int t = 0; t + 2 < ind.Length; t += 3)
                {
                    var a = vd.GetVector2(ind[t], 6); var b = vd.GetVector2(ind[t + 1], 6); var c = vd.GetVector2(ind[t + 2], 6);
                    float fx = MathF.Floor((a.X + b.X + c.X) / 3), fy = MathF.Floor((a.Y + b.Y + c.Y) / 3);
                    float ax = (a.X - fx) * S, ay = (a.Y - fy) * S, bx = (b.X - fx) * S, by = (b.Y - fy) * S, cx = (c.X - fx) * S, cy = (c.Y - fy) * S;
                    int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(ax, MathF.Min(bx, cx))) - 1), x1 = Math.Min(S - 1, (int)MathF.Ceiling(MathF.Max(ax, MathF.Max(bx, cx))) + 1);
                    int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(ay, MathF.Min(by, cy))) - 1), y1 = Math.Min(S - 1, (int)MathF.Ceiling(MathF.Max(ay, MathF.Max(by, cy))) + 1);
                    float d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            bool hit = false;
                            // the texel or any of its 8 neighbours' centres inside the triangle (one texel of margin)
                            for (int oy = -1; oy <= 1 && !hit; oy++)
                                for (int ox = -1; ox <= 1 && !hit; ox++)
                                {
                                    float px = x + 0.5f + ox, py = y + 0.5f + oy;
                                    if (MathF.Abs(d) < 1e-9f) { hit = MathF.Abs(px - ax) < 1.5f && MathF.Abs(py - ay) < 1.5f; continue; }
                                    float l1 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / d, l2 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / d;
                                    hit = l1 >= 0 && l2 >= 0 && l1 + l2 <= 1;
                                }
                            if (hit) it.Mask[y * S + x] = true;
                        }
                }
            }
            catch { }   // a part without texture coordinates: no mask from it
        }

        /// <summary>(average difference, largest 8 x 8 tile difference) of two 64 x 64 BGRA pictures, 0-255.</summary>
        internal static (double mean, double tile) Diff(byte[] a, byte[] b, bool[] mask = null)
        {
            if (mask != null && mask.Count(m => m) < 16) mask = null;   // too little known: compare everything
            double sum = 0, worst = 0; int used = 0;
            for (int ty = 0; ty < S / 8; ty++)
                for (int tx = 0; tx < S / 8; tx++)
                {
                    double ts = 0; int n = 0;
                    for (int y = ty * 8; y < ty * 8 + 8; y++)
                        for (int x = tx * 8; x < tx * 8 + 8; x++)
                        {
                            if (mask != null && !mask[y * S + x]) continue;
                            int o = (y * S + x) * 4; n++;
                            // colour counts where either picture is opaque (transparent areas hold any colour: white in
                            // one pack, black in another); the opacity itself is compared too
                            double vis = Math.Max(a[o + 3], b[o + 3]) / 255.0;
                            ts += vis * (Math.Abs(a[o] - b[o]) + Math.Abs(a[o + 1] - b[o + 1]) + Math.Abs(a[o + 2] - b[o + 2])) + Math.Abs(a[o + 3] - b[o + 3]);
                        }
                    if (n == 0) continue;
                    sum += ts; used += n;
                    if (n >= 8) worst = Math.Max(worst, ts / (n * 3));
                }
            return (used == 0 ? 0 : sum / (used * 3), worst);
        }
    }
}
