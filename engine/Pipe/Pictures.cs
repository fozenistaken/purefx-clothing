using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    /// <summary>One clothing item and its colours, from a pack folder or from the game.</summary>
    public sealed class ItemRef
    {
        public char Gender;          // m | f
        public string Coll;          // collection ("base" = the game's own freemode set)
        public string Comp;          // file prefix: jbib, lowr, feet, ...; props: p_head, p_eyes, p_lwrist, ...
        public int Index;            // drawable number inside the collection
        public Func<(byte[] data, RpfFileEntry e)> Ydd;
        public List<(string letter, Func<Tex> tex)> Colours = new();
        public List<string> Files = new();
        public string Key => $"{Gender}:{Coll}:{Comp}:{Index}";
        /// <summary>Game items: the drawable number scripts use (SetPedComponentVariation / SetPedPropIndex) on the chosen
        /// game build; -1 when not known (pack items get theirs when the server's load order is known).</summary>
        public int Global = -1;
        public string Pack;          // game DLC pack the item comes from ("base" for the base game)
        /// <summary>Other clothing worn with it in the picture (e.g. the generated undershirt): ydd + its colour.</summary>
        public List<(string ydd, Func<Tex> tex)> With = new();
    }

    /// <summary>Item pictures in a simulated studio: the item on a grey mannequin in the idle pose, with the mannequin cut
    /// to the part of the body the item belongs to (a top shows the neck down to its hem, no head, no legs; pants show the
    /// waist down; shoes show the legs from under the knee).</summary>
    public sealed class Pictures
    {
        // skeleton bone tags
        const ushort Head = 31086, Neck = 39317, Spine3 = 24818, Pelvis = 11816, LCalf = 63931, RCalf = 36864, LUpperArm = 45509, RUpperArm = 40269, LForeArm = 61163, RForeArm = 28252, LHand = 18905, RHand = 57005;

        /// <summary>How a kind of item is photographed: which mannequin parts carry it, where they are cut, the camera.
        /// HemCut: the body ends at the item's own hem. NoArms: the mannequin's arms are left out.</summary>
        public sealed record Kind(string Name, string[] Body, Func<Func<ushort, Vector3>, (float lo, float hi)> Clip,
            double Yaw = 0, double Pitch = 8, bool ItemOnly = false, double Margin = 0.06, bool HemCut = false, bool NoArms = false, bool Bust = false, bool OneGlove = false, bool Layer = false);

        /// <summary>Freemode component file prefix -> kind. Mannequin parts: "head", "torso" (bare chest and arms),
        /// "legs" (bare legs).</summary>
        public static readonly Dictionary<string, Kind> Kinds = new()
        {
            // upper-body clothes: the mannequin from the neck down to the knees, in plain grey shorts
            ["jbib"] = new("top", new[] { "head", "torso", "shorts" }, J => (Knee(J), NeckCut(J))),
            ["accs"] = new("undershirt", new[] { "head", "torso", "shorts" }, J => (Knee(J), NeckCut(J))),
            ["task"] = new("vest", new[] { "head", "torso", "shorts" }, J => (Knee(J), NeckCut(J))),
            ["decl"] = new("decal", new[] { "head", "torso" }, J => (-9, NeckCut(J)), ItemOnly: true, Margin: 0.2),   // logos: framed on the logo
            ["teef"] = new("accessory", new[] { "head", "torso" }, J => (J(Pelvis).Z + 0.1f, NeckCut(J)), Bust: true),
            ["hand"] = new("bag", new[] { "head", "torso", "shorts" }, J => (Knee(J), NeckCut(J)), Yaw: 160),
            // gloves are arm models (component 3): the model alone, cut to the band of the hands (arms hang down at the hips)
            // only the glove is drawn: the triangles of one hand
            ["uppr"] = new("gloves", Array.Empty<string>(), J => (-9, 9), Yaw: GloveYaw, Pitch: 10, ItemOnly: true, Margin: 0.08, OneGlove: true),
            ["lowr"] = new("pants", new[] { "torso" }, J => (-9, J(Pelvis).Z + 0.12f), NoArms: true),   // pants carry their own feet
            ["feet"] = new("shoes", new[] { "legs" }, J => (-9, Math.Max(J(LCalf).Z, J(RCalf).Z) - 0.07f)),
            ["berd"] = new("mask", new[] { "head", "torso" }, J => (J(Neck).Z - 0.06f, 9), Bust: true),
            ["hair"] = new("hair", new[] { "head", "torso" }, J => (J(Neck).Z - 0.06f, 9), Yaw: 25, Bust: true),
            // props (hang on one bone, see PropBone)
            ["p_head"] = new("hat", new[] { "head", "torso" }, J => (J(Neck).Z - 0.06f, 9), Yaw: 20, Bust: true),
            ["p_eyes"] = new("glasses", new[] { "head", "torso" }, J => (J(Neck).Z - 0.02f, 9), Yaw: 20, Bust: true),
            ["p_ears"] = new("earrings", new[] { "head", "torso" }, J => (J(Neck).Z - 0.02f, 9), Yaw: 70, Bust: true),
            ["p_mouth"] = new("mouth", new[] { "head", "torso" }, J => (J(Neck).Z - 0.02f, 9), Yaw: 20, Bust: true),
            ["p_lwrist"] = new("watch", new[] { "torso" }, J => (-9, 9), Yaw: 60, ItemOnly: true, Margin: 0.25),
            ["p_rwrist"] = new("bracelet", new[] { "torso" }, J => (-9, 9), Yaw: -60, ItemOnly: true, Margin: 0.25),
        };

        /// <summary>A glove layer of the shirt resource: worn over any arm, so its painted skin and its cuff are part of it.</summary>
        public static readonly Kind GloveLayer = Kinds["uppr"] with { Layer = true };

        const float LogoArea = 0.12f, AnkleCut = -0.88f, SmallItem = 0.12f, BehindBody = 0.1f, BeforeBody = -0.03f, OneSide = 0.1f, EarDistance = 0.045f;
        const float ChestDrop = 0.1f;
        const double OnHead = 0.05;   // square metres of cloth above the chin; every game top without a hood has under 0.02

        static Kind KindFor(string comp, Kind kind, List<Geo> item)
        {
            if (comp is not ("accs" or "task" or "decl" or "hand" or "teef")) return kind;
            var f = MeshFacts.Of(item, new());
            float minX = float.MaxValue, maxX = float.MinValue, inner = float.MaxValue; double sumX = 0, sumY = 0; int n = 0;
            foreach (var g in item)
                foreach (int v in g.T)
                {
                    float x = g.P[v * 3];
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); inner = Math.Min(inner, Math.Abs(x));
                    sumX += x; sumY += g.P[v * 3 + 1]; n++;
                }
            double midX = sumX / n, midY = sumY / n; float low = f.Low, high = f.High;
            if (f.Of(Body.Head, Body.Neck) >= 0.5 && f.Of(Body.Head) >= 0.3) return Kinds[inner > EarDistance ? "p_ears" : "p_head"];
            if (Detect.CoversHipsAndLegs(f)) return new Kind("pants", new[] { "torso", "legs" }, J => (Knee(J), J(Pelvis).Z + 0.12f), NoArms: true);
            if (f.Of(Body.Calf, Body.Foot) >= 0.6) return new Kind("shoes", new[] { "legs" }, J => (Math.Max(low - 0.02f, AnkleCut), Math.Max(high + 0.08f, Math.Max(J(LCalf).Z, J(RCalf).Z) - 0.07f)));
            if (f.Of(Body.Thigh, Body.Calf) >= 0.5) return new Kind("thigh", new[] { "torso", "shorts" }, J => (Knee(J), J(Pelvis).Z + 0.25f), NoArms: true);
            if (f.Of(Body.Arm, Body.Hand) >= 0.6)
                return new Kind("arm", new[] { "torso", "shorts" }, J => (Knee(J), NeckCut(J)), Yaw: midX > OneSide ? 60 : midX < -OneSide ? -60 : 0, ItemOnly: true, Margin: 0.25);
            var whole = new Kind("body", new[] { "head", "torso", "shorts" }, J => (Knee(J), NeckCut(J)), Yaw: midY > BehindBody ? 160 : 0);
            if (comp == "decl") return f.Area >= LogoArea ? whole : kind with { Body = whole.Body, Clip = whole.Clip };
            if (comp == "hand") return midY < BeforeBody ? whole with { Yaw = 0 } : kind;
            if (comp == "teef") return low < 0.05f ? whole : kind;
            return Math.Max(maxX - minX, high - low) < SmallItem ? whole with { ItemOnly = true, Margin = 0.36 } : kind;
        }

        void CloseWaist(List<Geo> item, List<Geo> geos, Shot s, Func<ushort, Vector3> J)
        {
            float Top(IEnumerable<Geo> l) => l.Max(g => g.T.Max(v => g.PP[v * 3 + 2]));
            var chest = Part("torso").Select(NoArms).Where(g => g.T.Length > 0).ToList();
            if (chest.Count == 0 || Top(item) > chest.Min(g => g.T.Min(v => g.PP[v * 3 + 2])) + 0.03f) return;
            const int NB = Shot.HemBins;
            var waist = Enumerable.Repeat(float.MinValue, NB).ToArray();
            var sp = J(Spine3); s.HemCx = sp.X; s.HemCy = sp.Y;
            foreach (var g in item) foreach (int v in g.T) { int b = s.HemBin(g.PP[v * 3], g.PP[v * 3 + 1]); waist[b] = Math.Max(waist[b], g.PP[v * 3 + 2]); }
            float lowest = waist.Where(w => w > float.MinValue).Min();
            s.Hem = Enumerable.Range(0, NB).Select(b => (waist[b] > float.MinValue ? Math.Min(waist[b], Math.Min(waist[(b + 1) % NB] > float.MinValue ? waist[(b + 1) % NB] : waist[b], waist[(b + NB - 1) % NB] > float.MinValue ? waist[(b + NB - 1) % NB] : waist[b])) : lowest) - 0.03f).ToArray();
            geos.AddRange(Part("legs"));
        }

        public static readonly Kind Arms = new("arms", new[] { "shorts" }, J => (Knee(J), NeckCut(J)));

        /// <summary>Bone a prop slot hangs on (skeleton tag): head, eyes, ears and mouth on the head; watches and bracelets on
        /// the forearm roll bones (RB_L_ForeArmRoll / RB_R_ForeArmRoll; checked by eye: the strap closes round the wrist).</summary>
        internal static ushort PropBone(string comp)
        {
            var env = Environment.GetEnvironmentVariable("ARMFIT_PROPBONE_" + comp.ToUpperInvariant());
            if (ushort.TryParse(env, out var t)) return t;
            return comp switch { "p_lwrist" => 61007, "p_rwrist" => 43810, "p_lhand" => 18905, "p_rhand" => 57005, "p_hip" => Pelvis, "p_lfoot" => 14201, "p_rfoot" => 52301, _ => Head };
        }

        /// <summary>Where the mannequin's legs end: under the knee (the calf bones start at the knees).</summary>
        static float Knee(Func<ushort, Vector3> J) => Math.Max(J(LCalf).Z, J(RCalf).Z) - 0.12f;   // a little below: legs show under knee-length shorts

        /// <summary>Halfway up the neck.</summary>
        static float NeckCut(Func<ushort, Vector3> J) => (J(Neck).Z + J(Head).Z) / 2;

        readonly Skel sk; readonly Pose pose; readonly bool[] arm;
        readonly Func<string, (byte[] data, RpfFileEntry e)> part;
        readonly Func<string, Tex> partTex;   // a part's own texture (the shorts: tells their cloth from the skin)
        readonly Dictionary<string, List<Geo>> parts = new();

        /// <summary>sk + pose: skeleton and the pose to photograph in; part: mannequin part name -> its ydd (null = none).</summary>
        public Pictures(Skel sk, Pose pose, Func<string, (byte[] data, RpfFileEntry e)> part, Func<string, Tex> partTex = null)
        {
            this.sk = sk; this.pose = pose; this.part = part; this.partTex = partTex;
            arm = new bool[256];
            foreach (var b in sk.S.Bones.Items)
            {
                string n = b.Name ?? "";
                if (b.Index < 256 && (n.Contains("UpperArm") || n.Contains("Forearm") || n.Contains("ForeArm") || n.Contains("ArmRoll") || n.Contains("Hand") || n.Contains("Finger") || n.Contains("Elbow") || n.Contains("Wrist")))
                    arm[b.Index] = true;
            }
        }

        /// <summary>Component prefix of a file name such as "mp_m_freemode_01_x^jbib_012_u.ydd" or "jbib_diff_012_a_uni.ytd".</summary>
        public static string Comp(string file)
        {
            var n = Path.GetFileName(file); int c = n.IndexOf('^'); if (c >= 0) n = n[(c + 1)..];
            if (n.StartsWith("p_", StringComparison.OrdinalIgnoreCase)) { int u = n.IndexOf('_', 2); return (u > 0 ? n[..u] : n).ToLowerInvariant(); }
            return n.Length >= 4 ? n[..4].ToLowerInvariant() : n;
        }

        /// <summary>The captured idle pose moves the face (jaw, lips, brows): the mouth hangs open. A neutral face has every
        /// facial bone follow the head bone instead.</summary>
        public static void NeutralFace(List<Geo> head, Skel sk)
        {
            if (!sk.TagToIndex.TryGetValue(Head, out var hb)) return;
            var face = sk.S.Bones.Items.Where(b => b.Index < 256 && ((b.Name ?? "").StartsWith("FB_") || (b.Name ?? "").StartsWith("FACIAL"))).Select(b => b.Index).ToHashSet();
            foreach (var g in head) for (int i = 0; i < g.BI.Length; i++) if (face.Contains(g.BI[i])) g.BI[i] = (byte)hb;
        }

        /// <summary>A prop is rigid: it follows its bone (posed bone transform = bind transform x skin transform).</summary>
        public static void PoseProp(List<Geo> geos, string comp, Skel sk, Pose pose)
        {
            int bi = sk.TagToIndex.TryGetValue(PropBone(comp), out var x) ? x : 0;
            Studio.PoseRigid(geos, Matrix.Invert(sk.S.Bones.Items[bi].BindTransformInv) * pose.Skin[bi]);
        }

        /// <summary>A mannequin part, posed, with its arm triangles marked (loaded once).</summary>
        List<Geo> Part(string name)
        {
            if (parts.TryGetValue(name, out var l)) return l;
            l = new List<Geo>();
            var (d, e) = part(name);
            if (d != null)
            {
                l = Studio.LoadYdd(d, e, null, body: true);
                if (name == "head") NeutralFace(l, sk);
                Studio.Pose(l, pose);
                foreach (var g in l)
                {
                    g.ArmTri = new bool[g.T.Length / 3];
                    for (int t = 0; t < g.ArmTri.Length; t++) g.ArmTri[t] = arm[Dom(g, g.T[t * 3])] && arm[Dom(g, g.T[t * 3 + 1])] && arm[Dom(g, g.T[t * 3 + 2])];
                    // bare grey skin detail (nipples, ribs) looks uncanny: smooth like a shop mannequin's chest
                    // smoothing the legs or shorts bloats them at the hips: chest only
                    if (name == "torso") Mannequin.SmoothSkin(g, SkinSmooth);
                    if (name == "shorts" || name == "legs") Mannequin.SmoothNormals(g);
                    if (name == "shorts")
                    {
                        // the shorts' cloth keeps its own texture detail (folds, seams) in grey; their legs are mannequin skin
                        var tex = partTex?.Invoke(name);
                        g.ClothAbove = ShortsHem(g, tex); g.Diffuse = tex;
                        if (tex != null)
                        {
                            double sum = 0; int cnt = 0;
                            for (int v = 0; v < g.VC; v++) if (g.PP[v * 3 + 2] >= g.ClothAbove) { var c = tex.Sample(g.UV[v * 2], g.UV[v * 2 + 1]); sum += 0.2126 * c.X + 0.7152 * c.Y + 0.0722 * c.Z; cnt++; }
                            g.MeanLum = cnt > 0 ? (float)Math.Max(1e-3, sum / cnt) : 1;
                        }
                    }
                }
            }
            if (name == "head" && l.Count > 0)
            {
                l = Mannequin.Head(l);   // no teeth or tongue: they showed as a pale band between the lips
                // the face keeps its true surface (shrinking wrecks lips and eyelids); the neck shrinks like the body it meets
                float zh = sk.TagToIndex.TryGetValue(Head, out var hi) ? pose.Joint[hi].Z : 0.65f;
                foreach (var g in l) { g.InsetW = new float[g.VC]; for (int v = 0; v < g.VC; v++) g.InsetW[v] = Math.Clamp((zh - 0.02f - g.PP[v * 3 + 2]) / 0.05f, 0, 1); }
            }
            return parts[name] = l;
        }

        /// <summary>Rounds of skin smoothing on the mannequin's chest and legs (0 = the game's body as it is).</summary>
        public int SkinSmooth = int.TryParse(Environment.GetEnvironmentVariable("ARMFIT_SKINSMOOTH"), out var ss) ? ss : 60;

        /// <summary>Height of the shorts' leg openings: the lowest vertices whose texture is clearly not skin (skin tone:
        /// red over green over blue in moderate steps; bright red prints and yellow cloth are not skin). Colour alone can't
        /// paint the shorts (prints count as skin), so everything above this height is drawn as one plain cloth.</summary>
        static float ShortsHem(Geo g, Tex t)
        {
            if (t == null) return float.MaxValue;
            var cloth = new List<float>();
            for (int v = 0; v < g.VC; v++)
            {
                var c = t.Sample(g.UV[v * 2], g.UV[v * 2 + 1]);
                if (!SkinTone(c)) cloth.Add(g.PP[v * 3 + 2]);
            }
            if (cloth.Count < 20) return float.MaxValue;
            cloth.Sort();
            return cloth[cloth.Count / 50];   // 2nd percentile: a stray print texel low on the leg does not move it
        }

        public static bool SkinTone(SharpDX.Vector4 c) => c.X > 0.02f && c.Y / c.X > 0.25f && c.Y / c.X < 0.85f && c.Z / c.X > 0.12f && c.Z / c.X < 0.7f && c.Z <= c.Y;

        /// <summary>The same mannequin part without its arms.</summary>
        static Geo NoArms(Geo g)
        {
            var t = new List<int>();
            for (int i = 0; i < g.ArmTri.Length; i++) if (!g.ArmTri[i]) { t.Add(g.T[i * 3]); t.Add(g.T[i * 3 + 1]); t.Add(g.T[i * 3 + 2]); }
            return new Geo { P = g.P, N = g.N, UV = g.UV, BI = g.BI, BW = g.BW, PP = g.PP, PN = g.PN, T = t.ToArray(), ArmTri = new bool[t.Count / 3], Body = true };
        }

        /// <summary>Result of photographing one item.</summary>
        public sealed class Result
        {
            public List<(string letter, byte[] rgba)> Pictures = new();
            public List<string> Notes = new();   // problems worth a look (the pictures are still made)
            public string Skipped;               // set when no picture could be made
        }

        /// <summary>Photographs an item in all its colours (each colour: the drawable's colour texture swapped).</summary>
        public Result Take(ItemRef it, Shot s, Kind kind = null, double? yaw = null)
        {
            var res = new Result();
            var given = kind;
            kind ??= Kinds.GetValueOrDefault(it.Comp);
            if (kind == null) { res.Skipped = $"no picture setup for '{it.Comp}' items yet"; return res; }
            if (it.Colours.Count == 0) { res.Skipped = "no colour textures found"; return res; }
            var (d, e) = it.Ydd();
            if (d == null) { res.Skipped = "drawable could not be read"; return res; }
            Tex first = it.Colours[0].tex();
            var item = Studio.LoadYdd(d, e, first, hair: it.Comp == "hair");
            // ARMFIT_SHOT_RAW=1: the item as it is (diagnostic renders of glove layers, whose cuff is not skin to trim);
            // ARMFIT_SHOT_RAW=left: its left arm only, untrimmed, as glove layers are pictured
            var raw = Environment.GetEnvironmentVariable("ARMFIT_SHOT_RAW");
            bool layer = kind.Layer || raw == "left", right = false;
            if (kind.OneGlove && layer)
            {
                var left = item.Select(LeftSide).Where(g => g != null).ToList();
                right = left.Count == 0;   // a glove for the right hand only is seen from that side
                if (!right) item = left;
            }
            if (kind.OneGlove && raw != "1" && !layer) { item = item.Select(LeftHand).Where(g => g != null).ToList(); if (item.Count == 0) { res.Skipped = "no hand in the arm model"; return res; } }
            // worn-with items keep their own texture (the colour loop below only swaps the item's own colour slot)
            foreach (var (wy, wt) in it.With) { var w = Studio.LoadYdd(wy, wt()); foreach (var g in w) g.UsesVariant = false; item.AddRange(w); }
            int tris = item.Sum(g => g.T.Length / 3);
            if (tris >= 8) kind = given ?? KindFor(it.Comp, kind, item);
            if (tris < 8) { res.Skipped = $"placeholder drawable ({tris} triangles): the game shows nothing new for it"; return res; }
            if (first != null && Math.Max(first.W, first.H) <= 64) res.Notes.Add($"colour {it.Colours[0].letter} texture is only {first.W}x{first.H} (a placeholder?)");
            if (it.Comp.StartsWith("p_")) PoseProp(item, it.Comp, sk, pose);
            else Studio.Pose(item, pose);
            var geos = new List<Geo>(item);
            foreach (var p in kind.Body) geos.AddRange(kind.NoArms && p == "torso" ? Part(p).Select(NoArms) : Part(p));

            Vector3 J(ushort tag) => sk.TagToIndex.TryGetValue(tag, out var i) ? pose.Joint[i] : Vector3.Zero;
            var (lo, hi) = kind.Clip(J);
            // a raised hood or a built-in mask is worn on the mannequin's head, not on nothing
            if (given == null && it.Comp is ("jbib" or "accs" or "task") && kind.Body.Contains("head") && MeshFacts.Of(item, new()).HoodUp >= OnHead) hi = 9;
            s.ChestTop = given == null && it.Comp is ("jbib" or "accs") ? J(Neck).Z - ChestDrop : float.MinValue;
            s.Hem = null; s.KeepArmsBelow = false; s.ArmsLo = -9; s.SideCut = 0;
            if (it.Comp == "lowr" && given == null) CloseWaist(item, geos, s, J);
            if (kind.Bust)
            {
                // bust form: straight cuts through the shoulders (dropping the arm triangles left jagged stumps)
                s.SideCx = J(Spine3).X;
                s.SideCut = Math.Min(Math.Abs(J(LUpperArm).X - s.SideCx), Math.Abs(J(RUpperArm).X - s.SideCx)) - 0.01f;
            }
            if (kind.HemCut)
            {
                // the mannequin's body ends at the item's hem, measured in each direction round the body (a shirt's hem
                // is higher at the front than at the sides); its arms and hands stay
                const int NB = Shot.HemBins;
                var sp = J(Spine3); s.HemCx = sp.X; s.HemCy = sp.Y;
                var low = Enumerable.Repeat(float.MaxValue, NB).ToArray(); var high = Enumerable.Repeat(float.MinValue, NB).ToArray();
                foreach (var g in item)
                    for (int v = 0; v < g.VC; v++)
                        if (!arm[Dom(g, v)])
                        {
                            int b = s.HemBin(g.PP[v * 3], g.PP[v * 3 + 1]); float z = g.PP[v * 3 + 2];
                            low[b] = Math.Min(low[b], z); high[b] = Math.Max(high[b], z);
                        }
                s.Hem = new float[NB];
                // a garment covers the body all round (at least 15 cm high in nearly every direction): its hem follows the
                // cloth in each direction; straps, sashes and harnesses get one flat cut at their lowest point instead
                bool garment = Enumerable.Range(0, NB).Count(b => high[b] - low[b] >= 0.15f) >= NB - 3;
                float lowest = low.Min();
                for (int b = 0; b < NB; b++)
                {
                    float m = Math.Min(low[b], Math.Min(low[(b + NB - 1) % NB], low[(b + 1) % NB]));
                    s.Hem[b] = (garment && m < float.MaxValue ? m : lowest) + 0.01f;
                }
                s.KeepArmsBelow = true;
                s.ArmsLo = item.Min(g => Enumerable.Range(0, g.VC).Min(v => g.PP[v * 3 + 2])) - 0.03f;   // arms end 3 cm under the item
            }
            s.ItemCut = false;
            if (kind.OneGlove)
            {
                // the cut: across the forearm, GLOVE_CUFF metres up from the wrist joint, the elbow side dropped
                var hand = J(right ? RHand : LHand); var n = J(right ? RForeArm : LForeArm) - hand; n.Normalize();
                s.ItemCut = true; s.CutN = n; s.CutP = hand + n * (float)Nd.Env("ARMFIT_GLOVE_CUFF", 0.2);
            }
            s.ClipLo = lo; s.ClipHi = hi; s.Yaw = yaw ?? kind.Yaw; s.Pitch = kind.Pitch; s.FrameItemOnly = kind.ItemOnly; s.Margin = kind.Margin;
            if (Environment.GetEnvironmentVariable("ARMFIT_SHOT_YAW") is { } yw) s.Yaw = double.Parse(yw, System.Globalization.CultureInfo.InvariantCulture);   // diagnostic views from other sides

            // what the camera sees is the same for every colour, unless see-through parts follow the colour's alpha
            bool cutoutByColour = item.Any(g => g.UsesVariant && g.Cutout);
            Studio.Frame fr = null;
            for (int c = 0; c < it.Colours.Count; c++)
            {
                var (letter, load) = it.Colours[c];
                var tex = c == 0 ? first : load();
                if (tex == null) { res.Notes.Add($"colour {letter}: texture could not be read, no picture"); continue; }
                foreach (var g in item) if (g.UsesVariant) { g.Diffuse = tex; if (cutoutByColour) g.Cutout = tex.HasAlpha && g.Cutout; }
                if (kind.OneGlove && yaw == null)
                {
                    // gloves: the back of the hand and the palm side by side
                    double turn = right ? -GloveYaw : GloveYaw;
                    s.Yaw = turn; var back = Studio.Shade(Studio.Prepare(geos, s));
                    s.Yaw = turn + 180; var palm = Studio.Shade(Studio.Prepare(geos, s));
                    s.Yaw = kind.Yaw;
                    res.Pictures.Add((letter, SideBySide(back, palm, s.Size)));
                    continue;
                }
                if (fr == null || cutoutByColour) fr = Studio.Prepare(geos, s);
                if (c == 0 && fr.ItemCover < 0.002) res.Notes.Add($"the item covers only {fr.ItemCover * 100:F1}% of the picture");
                res.Pictures.Add((letter, Studio.Shade(fr)));
            }
            return res;
        }

        /// <summary>Two square RGBA pictures at half size next to each other, centred in one square picture.</summary>
        static byte[] SideBySide(byte[] a, byte[] b, int n)
        {
            var o = new byte[n * n * 4]; int h = n / 2, top = (n - h) / 2;
            foreach (var (src, x0) in new[] { (a, 0), (b, h) })
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < h; x++)
                    {
                        // 2x2 box average, colours weighted by alpha so edges stay clean
                        double r = 0, g = 0, bl = 0, al = 0;
                        for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++)
                        {
                            int i = ((2 * y + dy) * n + 2 * x + dx) * 4; double w = src[i + 3] / 255.0;
                            r += src[i] * w; g += src[i + 1] * w; bl += src[i + 2] * w; al += w;
                        }
                        int k = ((top + y) * n + x0 + x) * 4;
                        if (al > 0) { o[k] = (byte)Math.Round(r / al); o[k + 1] = (byte)Math.Round(g / al); o[k + 2] = (byte)Math.Round(bl / al); }
                        o[k + 3] = (byte)Math.Round(al / 4 * 255);
                    }
            return o;
        }

        static double GloveYaw => Nd.Env("ARMFIT_GLOVE_YAW", 70);

        /// <summary>The triangles mostly on the left arm's bones (skeleton index 40-68: upper arm, forearm, hand, fingers);
        /// null when there are none.</summary>
        static Geo LeftSide(Geo g)
        {
            double W(int v) { int w = 0; for (int k = 0; k < 4; k++) { int b = g.BI[v * 4 + k]; if (b >= 40 && b <= 68) w += g.BW[v * 4 + k]; } return w / 255.0; }
            var t = new List<int>();
            for (int i = 0; i + 2 < g.T.Length; i += 3) if (W(g.T[i]) + W(g.T[i + 1]) + W(g.T[i + 2]) >= 1.5) { t.Add(g.T[i]); t.Add(g.T[i + 1]); t.Add(g.T[i + 2]); }
            if (t.Count == 0) return null;
            return new Geo { P = g.P, N = g.N, UV = g.UV, Tan = g.Tan, BI = g.BI, BW = g.BW, PP = g.PP, PN = g.PN, PT = g.PT, T = t.ToArray(), ArmTri = new bool[t.Count / 3], Body = g.Body, Cutout = g.Cutout, Decal = g.Decal, Diffuse = g.Diffuse, Bump = g.Bump, UsesVariant = g.UsesVariant };
        }

        /// <summary>The glove of an arm model: its left hand, plus the forearm triangles whose texture is not the arm's skin
        /// (the cuff). The glove is painted on the arm's one texture, so skin is told apart by colour: the reference is the
        /// upper arm, which no glove reaches. Bones by skeleton index: 40 upper arm, 41 / 65 forearm, 42-64 hand and fingers.
        /// (Dropping all non-hand triangles left a jagged wrist.) Null when no hand.</summary>
        static Geo LeftHand(Geo g)
        {
            double W(int v, int lo, int hi) { int w = 0; for (int k = 0; k < 4; k++) { int b = g.BI[v * 4 + k]; if (b >= lo && b <= hi) w += g.BW[v * 4 + k]; } return w / 255.0; }
            double Fore(int v) => W(v, 41, 41) + W(v, 65, 65);
            int tc = g.T.Length / 3;
            var kind = new int[tc];   // 0 = not the left arm, 1 = hand, 2 = forearm, 3 = upper arm
            var at = new[] { (1 / 3f, 1 / 3f, 1 / 3f), (0.6f, 0.2f, 0.2f), (0.2f, 0.6f, 0.2f), (0.2f, 0.2f, 0.6f) };
            Vector3 At(int t, (float w0, float w1, float w2) p)
            {
                int a = g.T[t * 3], b = g.T[t * 3 + 1], d = g.T[t * 3 + 2];
                var x = g.Diffuse.Sample(p.w0 * g.UV[a * 2] + p.w1 * g.UV[b * 2] + p.w2 * g.UV[d * 2], p.w0 * g.UV[a * 2 + 1] + p.w1 * g.UV[b * 2 + 1] + p.w2 * g.UV[d * 2 + 1]);
                return new Vector3(x.X, x.Y, x.Z);
            }
            Vector3 Col(int t) { if (g.Diffuse == null || g.UV == null) return Vector3.Zero; Vector3 c = Vector3.Zero; foreach (var p in at) c += At(t, p); return c / at.Length; }
            for (int t = 0; t < tc; t++)
            {
                double h = 0, f = 0, u = 0;
                for (int k = 0; k < 3; k++) { int v = g.T[t * 3 + k]; h += W(v, 42, 64); f += Fore(v); u += W(v, 40, 40); }
                kind[t] = h / 3 >= 0.5 ? 1 : f / 3 >= 0.5 ? 2 : u / 3 >= 0.5 ? 3 : 0;
            }
            if (!kind.Contains(1)) return null;
            // skin reference: the median colour of the upper arm
            var up = Enumerable.Range(0, tc).Where(t => kind[t] == 3).Select(Col).ToList();
            bool haveRef = up.Count >= 10 && g.Diffuse != null;
            Vector3 skin = haveRef ? new Vector3(Median(up.Select(c => c.X)), Median(up.Select(c => c.Y)), Median(up.Select(c => c.Z))) : Vector3.Zero;
            float tol = (float)Nd.Env("ARMFIT_GLOVE_SKIN_TOL", 0.06);
            // a forearm triangle is glove when at least 3 of its 4 colour samples are off the skin colour
            var cand = new bool[tc];
            for (int t = 0; t < tc; t++)
                cand[t] = kind[t] == 1 || (kind[t] == 2 && haveRef && at.Count(p => MaxDiff(At(t, p), skin) > tol) >= 3);
            // only pieces joined to the hand stay (no specks or slivers further up the arm); vertices welded by position
            var key = new Dictionary<(int, int, int), int>(); var vid = new int[g.VC];
            for (int v = 0; v < g.VC; v++) { var k3 = ((int)MathF.Round(g.P[v * 3] * 2000), (int)MathF.Round(g.P[v * 3 + 1] * 2000), (int)MathF.Round(g.P[v * 3 + 2] * 2000)); if (!key.TryGetValue(k3, out vid[v])) vid[v] = key[k3] = key.Count; }
            var byV = new List<int>[key.Count]; for (int i = 0; i < byV.Length; i++) byV[i] = new();
            for (int t = 0; t < tc; t++) if (cand[t]) for (int k = 0; k < 3; k++) byV[vid[g.T[t * 3 + k]]].Add(t);
            var on = new bool[tc]; var q = new Queue<int>();
            for (int t = 0; t < tc; t++) if (kind[t] == 1) { on[t] = true; q.Enqueue(t); }
            while (q.Count > 0) { int t = q.Dequeue(); for (int k = 0; k < 3; k++) foreach (int u2 in byV[vid[g.T[t * 3 + k]]]) if (!on[u2]) { on[u2] = true; q.Enqueue(u2); } }
            var keep = new List<int>();
            for (int t = 0; t < tc; t++) if (on[t]) keep.AddRange(new[] { g.T[t * 3], g.T[t * 3 + 1], g.T[t * 3 + 2] });
            if (keep.Count < 24) return null;
            g.T = keep.ToArray();
            return g;
        }
        static float Median(IEnumerable<float> xs) { var a = xs.OrderBy(x => x).ToArray(); return a[a.Length / 2]; }
        static float MaxDiff(Vector3 a, Vector3 b) => Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)));

        static int Dom(Geo g, int v) { int b = 0; for (int k = 1; k < 4; k++) if (g.BW[v * 4 + k] > g.BW[v * 4 + b]) b = k; return g.BI[v * 4 + b]; }

        /// <summary>The colour texture of a texture dictionary (a clothing colour has one texture).</summary>
        public static Tex LoadYtd(byte[] data, RpfFileEntry e, int maxSize = 2048)
        {
            var y = new YtdFile(); y.Load(data, e);
            return ColourTexture(y) is Texture t ? Tex.From(t, maxSize) : null;
        }

        public static Texture ColourTexture(YtdFile y)
        {
            var all = y.TextureDict?.Textures?.data_items;
            return all?.FirstOrDefault(x => !x.Name.Contains("normal", StringComparison.OrdinalIgnoreCase) && !x.Name.Contains("spec", StringComparison.OrdinalIgnoreCase)) ?? all?.FirstOrDefault();
        }

        public static Tex LoadYtd(string path, int maxSize = 2048) { var (d, e) = Studio.ReadResource(path); return LoadYtd(d, e, maxSize); }

        // ---- finding items ----

        static readonly Regex StreamYdd = new(@"^(mp_[mf]_freemode_01)_(.+)\^([a-z]{4})_(\d{3})_([a-z])\.ydd$", RegexOptions.IgnoreCase);
        static readonly Regex StreamYtd = new(@"^(mp_[mf]_freemode_01)_(.+)\^([a-z]{4})_diff_(\d{3})_([a-z])_([a-z]+)\.ytd$", RegexOptions.IgnoreCase);
        static readonly Regex GameYdd = new(@"^([a-z]{4})_(\d{3})_([a-z])\.ydd$", RegexOptions.IgnoreCase);
        static readonly Regex GameYtd = new(@"^([a-z]{4})_diff_(\d{3})_([a-z])_([a-z]+)\.ytd$", RegexOptions.IgnoreCase);
        // props: p_head_000.ydd, p_head_diff_000_a.ytd (packs: mp_m_freemode_01_p_<collection>^p_head_000.ydd)
        static readonly Regex StreamPropYdd = new(@"^(mp_[mf]_freemode_01)_p_(.+)\^(p_[a-z]+)_(\d{3})\.ydd$", RegexOptions.IgnoreCase);
        static readonly Regex StreamPropYtd = new(@"^(mp_[mf]_freemode_01)_p_(.+)\^(p_[a-z]+)_diff_(\d{3})_([a-z])\.ytd$", RegexOptions.IgnoreCase);
        static readonly Regex GamePropYdd = new(@"^(p_[a-z]+)_(\d{3})\.ydd$", RegexOptions.IgnoreCase);
        static readonly Regex GamePropYtd = new(@"^(p_[a-z]+)_diff_(\d{3})_([a-z])\.ytd$", RegexOptions.IgnoreCase);
        /// <summary>Skin-tone suffixes in order of preference for a picture (uni = the same for every skin).</summary>
        internal static int RacePref(string r) => r.ToLowerInvariant() switch { "uni" => 0, "whi" => 1, "lat" => 2, "bla" => 3, "chi" => 4, "pak" => 5, _ => 6 };

        /// <summary>Clothing items in pack folders (FiveM stream folders, searched through): main drawables only
        /// (alternate _1/_2 models are not separate items), colours a, b, c... from the item's _diff_ textures.</summary>
        public static List<ItemRef> FromFolders(IEnumerable<string> folders, char gender, IReadOnlyDictionary<string, int> gameCounts = null, List<string> notes = null)
        {
            folders = folders.ToList();
            var files = folders.SelectMany(f => Directory.EnumerateFiles(f, "*.y*", SearchOption.AllDirectories).Where(x => !Packs.InEnhanced(f, x))).ToList();
            var tex = new Dictionary<string, List<(string letter, string race, string path)>>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                var m = StreamYtd.Match(Path.GetFileName(f)); if (!m.Success || char.ToLower(m.Groups[1].Value[3]) != gender) continue;
                string k = $"{m.Groups[2].Value}|{m.Groups[3].Value}|{m.Groups[4].Value}";
                if (!tex.TryGetValue(k, out var l)) tex[k] = l = new();
                l.Add((m.Groups[5].Value.ToLowerInvariant(), m.Groups[6].Value, f));
            }
            foreach (var f in files)
            {
                var m = StreamPropYtd.Match(Path.GetFileName(f)); if (!m.Success || char.ToLower(m.Groups[1].Value[3]) != gender) continue;
                string k = $"{m.Groups[2].Value}|{m.Groups[3].Value}|{m.Groups[4].Value}";
                if (!tex.TryGetValue(k, out var l)) tex[k] = l = new();
                l.Add((m.Groups[5].Value.ToLowerInvariant(), "uni", f));
            }
            var items = new List<ItemRef>();
            foreach (var f in files)
            {
                var pm = StreamPropYdd.Match(Path.GetFileName(f));
                if (pm.Success && char.ToLower(pm.Groups[1].Value[3]) == gender)
                {
                    var pit = new ItemRef { Gender = gender, Coll = pm.Groups[2].Value, Comp = pm.Groups[3].Value.ToLowerInvariant(), Index = int.Parse(pm.Groups[4].Value) };
                    string pp = f; pit.Ydd = () => Studio.ReadResource(pp); pit.Files.Add(f);
                    if (tex.TryGetValue($"{pit.Coll}|{pit.Comp}|{pm.Groups[4].Value}", out var pl))
                        foreach (var (letter, _, tp) in pl.OrderBy(x => x.letter)) { string t2 = tp; pit.Colours.Add((letter, () => LoadYtd(t2))); pit.Files.Add(tp); }
                    items.Add(pit); continue;
                }
                var m = StreamYdd.Match(Path.GetFileName(f)); if (!m.Success || char.ToLower(m.Groups[1].Value[3]) != gender) continue;
                var it = new ItemRef { Gender = gender, Coll = m.Groups[2].Value, Comp = m.Groups[3].Value.ToLowerInvariant(), Index = int.Parse(m.Groups[4].Value) };
                string path = f; it.Ydd = () => Studio.ReadResource(path); it.Files.Add(f);
                if (tex.TryGetValue($"{it.Coll}|{it.Comp}|{m.Groups[4].Value}", out var l))
                    foreach (var g in l.GroupBy(x => x.letter).OrderBy(g => g.Key))
                    {
                        string tp = g.OrderBy(x => RacePref(x.race)).First().path;
                        it.Colours.Add((g.Key, () => LoadYtd(tp))); it.Files.Add(tp);
                    }
                items.Add(it);
            }
            if (gameCounts != null)
            {
                // how many numbers a collection takes: what its .ymt lists (the game's count), not what files exist
                string ped = gender == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
                var sizes = new Dictionary<(string, string), int>();
                foreach (var y in files.Where(f => f.EndsWith(".ymt", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(f).StartsWith(ped + "_", StringComparison.OrdinalIgnoreCase)))
                {
                    var coll = Path.GetFileNameWithoutExtension(y)[(ped.Length + 1)..];
                    try { foreach (var (k, v) in Packs.YmtCounts(y)) sizes[(coll.ToLowerInvariant(), k)] = v; } catch { notes?.Add($"{Path.GetFileName(y)} not readable: its items are numbered from their files"); }
                }
                Number(items, gameCounts, LoadOrder(folders, gender, notes), notes, sizes);
            }
            return items.OrderBy(i => i.Coll, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Comp).ThenBy(i => i.Index).ToList();
        }

        /// <summary>Add-on collections in the order a server registers them: the folders in the order given (the server's
        /// ensure order), inside each resource the order of its data_file 'SHOP_PED_APPAREL_META_FILE' lines; the
        /// collection name is the meta's dlcName. A folder holding several resources is taken in name order (noted:
        /// the server.cfg decides the real order).</summary>
        public static List<string> LoadOrder(IEnumerable<string> folders, char gender, List<string> notes = null)
        {
            string ped = gender == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
            var order = new List<string>(); var rx = new Regex(@"data_file\s*\(?\s*['""]SHOP_PED_APPAREL_META_FILE['""]\s*,?\s*['""]([^'""]+)['""]", RegexOptions.IgnoreCase);
            foreach (var folder in folders)
            {
                var manifests = Directory.EnumerateFiles(folder, "fxmanifest.lua", SearchOption.AllDirectories)
                    .Concat(Directory.EnumerateFiles(folder, "__resource.lua", SearchOption.AllDirectories))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                if (manifests.Count > 1) notes?.Add($"{folder} holds {manifests.Count} resources: taken in name order; the server's ensure order decides the real numbers");
                foreach (var man in manifests)
                    foreach (Match m in rx.Matches(File.ReadAllText(man)))
                    {
                        var meta = Path.Combine(Path.GetDirectoryName(man), m.Groups[1].Value.Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(meta)) { notes?.Add($"{man}: meta file {m.Groups[1].Value} not found"); continue; }
                        var text = File.ReadAllText(meta);
                        var pn = Regex.Match(text, @"<pedName>\s*([^<\s]+)\s*</pedName>"); var dn = Regex.Match(text, @"<dlcName>\s*([^<\s]+)\s*</dlcName>");
                        if (pn.Success && dn.Success && pn.Groups[1].Value.Equals(ped, StringComparison.OrdinalIgnoreCase)) order.Add(dn.Groups[1].Value);
                    }
            }
            return order;
        }

        /// <summary>Drawable numbers of add-on items: after the game's own (gameCounts: component -> how many the game
        /// has on the chosen build), each collection in load order takes its highest drawable + 1 numbers.</summary>
        static void Number(List<ItemRef> items, IReadOnlyDictionary<string, int> gameCounts, List<string> order, List<string> notes, Dictionary<(string, string), int> sizes)
        {
            int Pos(string coll) { int i = order.FindIndex(o => o.Equals(coll, StringComparison.OrdinalIgnoreCase)); return i < 0 ? int.MaxValue : i; }
            foreach (var c in items.Select(i => i.Coll).Distinct(StringComparer.OrdinalIgnoreCase).Where(c => Pos(c) == int.MaxValue))
                notes?.Add($"collection {c} has no shop meta in its resource: numbered after the others (it may not load at all)");
            foreach (var comp in items.GroupBy(i => i.Comp))
            {
                int offset = gameCounts.GetValueOrDefault(comp.Key);
                foreach (var coll in comp.GroupBy(i => i.Coll, StringComparer.OrdinalIgnoreCase).OrderBy(g => Pos(g.Key)).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                {
                    foreach (var i in coll) i.Global = offset + i.Index;
                    offset += sizes.TryGetValue((coll.Key.ToLowerInvariant(), comp.Key), out var n) ? n : coll.Max(i => i.Index) + 1;
                }
            }
        }

        /// <summary>How many drawables of each component the game has (on the build GameFiles is set to).</summary>
        public static Dictionary<string, int> GameCounts(GameFiles game, char gender) =>
            FromGame(game, gender).GroupBy(i => i.Comp).ToDictionary(g => g.Key, g => g.Max(i => i.Global) + 1);

        static bool PropFolder(string ped, string folder) => folder == ped + "_p" || folder.StartsWith(ped + "_p_");

        static string CollectionOf(char gender, string folder)
        {
            string ped = Paths.Ped(gender), root = PropFolder(ped, folder) ? ped + "_p" : ped;
            return folder == root ? "base" : folder[(root.Length + 1)..];
        }

        public static string FolderOf(PieceKey k)
        {
            string root = Paths.Ped(k.Gender) + (k.Prop ? "_p" : "");
            return k.Coll == "base" ? root : $"{root}_{k.Coll.ToLowerInvariant()}";
        }

        public static List<ItemRef> InFolder(char gender, string folder, string coll, List<string> names, Func<string, string, (byte[] data, RpfFileEntry e)> load)
        {
            bool prop = PropFolder(Paths.Ped(gender), folder);
            var items = new List<ItemRef>();
            var tex = names.Select(n => (prop ? GamePropYtd : GameYtd).Match(n)).Where(m => m.Success)
                .GroupBy(m => $"{m.Groups[1].Value}|{m.Groups[2].Value}".ToLowerInvariant()).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var n in names)
            {
                var m = (prop ? GamePropYdd : GameYdd).Match(n); if (!m.Success) continue;
                string file = n;
                var it = new ItemRef { Gender = gender, Coll = coll, Comp = m.Groups[1].Value.ToLowerInvariant(), Index = int.Parse(m.Groups[2].Value), Ydd = () => load(folder, file) };
                if (tex.TryGetValue($"{it.Comp}|{m.Groups[2].Value}", out var l))
                    foreach (var g in l.GroupBy(x => x.Groups[3].Value.ToLowerInvariant()).OrderBy(g => g.Key))
                    {
                        string tf = g.OrderBy(x => prop ? 0 : RacePref(x.Groups[4].Value)).First().Value;
                        it.Colours.Add((g.Key, () => { var (d, e) = load(folder, tf); return d == null ? null : LoadYtd(d, e); }));
                    }
                items.Add(it);
            }
            return items;
        }

        /// <summary>The game's own freemode clothing (base set and every DLC collection), as the game loads it.</summary>
        public static List<ItemRef> FromGame(GameFiles game, char gender)
        {
            string ped = gender == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";
            var items = new List<ItemRef>();
            // collections that only patch packs bring (mp_m_heist_01, mp_m_g9ec, mp_m_sum2_g9ec) are not registered by the
            // game a FiveM server runs: counting them shifted every later number
            bool Real(string f) => !GameFiles.IsPatch(game.PackOf(f)) || f == ped || f == ped + "_p";
            foreach (var folder in game.Folders().Where(f => f == ped || f.StartsWith(ped + "_")).Where(Real))
            {
                string coll = CollectionOf(gender, folder), pack = game.PackOf(folder);
                foreach (var it in InFolder(gender, folder, coll, game.Files(folder).ToList(), game.Load)) { it.Pack = pack; items.Add(it); }
            }
            // drawable numbers: per component the base set comes first, then each DLC collection in the game's load order
            // (dlclist.xml); a collection takes as many numbers as its highest drawable + 1 (placeholders count too)
            // collections register in the order of their pack's setup2.xml "order" (content packs); anything else after them
            long Order(ItemRef i)
            {
                if (i.Coll == "base" || i.Pack == "base") return -1;
                if (!GameFiles.IsPatch(i.Pack) && game.PackOrder.TryGetValue(i.Pack, out var o)) return o;
                int k = 0; for (; k < game.DlcList.Count; k++) if (game.DlcList[k] == i.Pack) break;
                return 1_000_000 + k;
            }
            foreach (var comp in items.GroupBy(i => i.Comp))
            {
                int offset = 0;
                foreach (var coll in comp.GroupBy(i => i.Coll).OrderBy(g => Order(g.First())).ThenBy(g => g.Key == "base" ? "" : g.Key, StringComparer.OrdinalIgnoreCase))
                {
                    foreach (var i in coll) i.Global = offset + i.Index;
                    offset += coll.Max(i => i.Index) + 1;
                }
            }
            return items.OrderBy(i => i.Coll == "base" ? "" : i.Coll, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Comp).ThenBy(i => i.Index).ToList();
        }
    }
}
