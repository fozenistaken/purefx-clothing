using CodeWalker.GameFiles;
using SharpDX;
using System.Globalization;
using System.Text.Json;

namespace ArmFit
{
    /// One pose = skin matrix per skeleton bone (BindInv * animated model-space transform), SharpDX row-vector convention.
    public sealed class Pose
    {
        public string Name;
        public Matrix[] Skin;
        /// Posed joint position per skeleton bone (ped space).
        public Vector3[] Joint;
    }

    public sealed class Skel
    {
        public Skeleton S;
        public int Count => S.Bones.Items.Length;
        public Dictionary<ushort, int> TagToIndex = new();

        public static Skel Load(string yftPath)
        {
            var b = File.ReadAllBytes(yftPath);
            var e = RpfFile.CreateResourceFileEntry(ref b, 0);
            return Load(ResourceBuilder.Decompress(b), e);
        }

        public static Skel Load(byte[] data, RpfFileEntry e)
        {
            var y = new YftFile(); y.Load(data, e);
            var s = new Skel { S = y.Fragment.Drawable.Skeleton };
            foreach (var bone in s.S.Bones.Items) s.TagToIndex[bone.Tag] = bone.Index;
            return s;
        }

        public Pose BindPose()
        {
            S.ResetBoneTransforms();
            return new Pose { Name = "bind", Skin = S.Bones.Items.Select(x => x.SkinTransform).ToArray(), Joint = S.Bones.Items.Select(x => Matrix.Invert(x.BindTransformInv).TranslationVector).ToArray() };
        }

        /// Offline evaluation of a clip at a phase (0..1), the same way CodeWalker's ped viewer does it.
        /// Used only as fallback; game-captured bone matrices are preferred (they include IK and expressions).
        public Pose FromClip(YcdFile ycd, string clipName, float phase, string name = null)
        {
            S.ResetBoneTransforms();
            Sample(Clip(ycd, clipName) ?? throw new Exception($"clip {clipName} not in {ycd.Name}"), phase);
            foreach (var bone in S.BonesSorted)
            {
                ushort tag = bone.Tag switch { 23639 => 58271, 6442 => 51826, _ => bone.Tag };
                if (tag != bone.Tag && tag != bone.Parent?.Tag && S.BonesMap.TryGetValue(tag, out var ob)) bone.AnimRotation = ob.AnimRotation;
            }
            foreach (var bone in S.BonesSorted) { bone.UpdateAnimTransform(); bone.UpdateSkinTransform(); }
            return new Pose { Name = name ?? $"{clipName}@{phase:F2}", Skin = S.Bones.Items.Select(x => x.SkinTransform).ToArray(), Joint = S.Bones.Items.Select(x => x.AnimTransform.TranslationVector).ToArray() };
        }

        public static ClipMapEntry Clip(YcdFile ycd, string name) => ycd.ClipMap.Values.FirstOrDefault(c => string.Equals(c.Clip?.ShortName, name, StringComparison.OrdinalIgnoreCase));

        static List<(Animation a, float from, float to)> Parts(ClipMapEntry clip) =>
            clip.Clip is ClipAnimation ca ? new() { (ca.Animation, ca.StartTime, ca.EndTime) }
            : clip.Clip is ClipAnimationList cl ? cl.Animations.Select(x => (x.Animation, x.StartTime, x.EndTime)).ToList() : new();

        public static float Length(ClipMapEntry clip) => Parts(clip).Select(p => p.to - p.from).DefaultIfEmpty(0).First();

        public void Sample(ClipMapEntry clip, float phase)
        {
            foreach (var (a, from, to) in Parts(clip))
            {
                if (a?.BoneIds?.data_items == null) continue;
                var frame = a.GetFramePosition(Math.Min(from + phase * (to - from), a.Duration * 0.9999f));
                for (int i = 0; i < a.BoneIds.data_items.Length; i++)
                {
                    var bid = a.BoneIds.data_items[i];
                    if (!S.BonesMap.TryGetValue(bid.BoneId, out var bone)) continue;
                    if (bid.Track == 0) { var v4 = a.EvaluateVector4(frame, i, true); bone.AnimTranslation = new Vector3(v4.X, v4.Y, v4.Z); }
                    else if (bid.Track == 1) bone.AnimRotation = a.EvaluateQuaternion(frame, i, true);
                }
            }
        }

        static Matrix Rot(char axis, float deg)
        {
            float a = MathUtil.DegreesToRadians(deg);
            return axis == 'X' ? Matrix.RotationX(a) : axis == 'Y' ? Matrix.RotationY(a) : Matrix.RotationZ(a);
        }

        /// Euler (degrees) to rotation matrix (row-vector convention) for an axis order such as "ZXY"
        /// (applied first-to-last) and a sign.
        public static Matrix Euler(float rx, float ry, float rz, string order, float sign)
        {
            var m = Matrix.Identity;
            foreach (var c in order)
                m = m * Rot(c, sign * (c == 'X' ? rx : c == 'Y' ? ry : rz));
            return m;
        }

        public static readonly string[] Orders = { "XYZ", "XZY", "YXZ", "YZX", "ZXY", "ZYX" };

        /// Game capture (the pose capture): per bone world Euler rotation (degrees) + world position, plus entity matrix.
        /// The Euler convention is chosen by fitting: child position - parent position must equal the child's bind
        /// offset rotated by the parent's rotation. Returns poses and the fit error report. An entry
        /// { "name", "clip": [dict, clip, phase] } is a pose sampled from a game clip in the anims folder (FromClip), kept in
        /// its place in the list: moves no capture holds, such as a jump.
        public (List<Pose> poses, string report) FromGameCapture(string jsonPath, string forceOrder = null)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            var raw = new List<(string name, Matrix ent, Dictionary<int, (Vector3 rot, Vector3 pos)> b)>();
            var clips = new List<(int at, string name, string dict, string clip, float phase)>();
            foreach (var p in doc.RootElement.GetProperty("poses").EnumerateArray())
            {
                if (p.TryGetProperty("clip", out var cl))
                {
                    var c = cl.EnumerateArray().ToArray();
                    clips.Add((raw.Count + clips.Count, p.GetProperty("name").GetString(), c[0].GetString(), c[1].GetString(), c[2].GetSingle()));
                    continue;
                }
                var e = p.GetProperty("entity").EnumerateArray().Select(x => x.GetSingle()).ToArray();
                // entity matrix rows: right (X), forward (Y), up (Z), position
                var ent = new Matrix(e[3], e[4], e[5], 0, e[0], e[1], e[2], 0, e[6], e[7], e[8], 0, e[9], e[10], e[11], 1);
                var d = new Dictionary<int, (Vector3, Vector3)>();
                foreach (var kv in p.GetProperty("bones").EnumerateObject())
                {
                    if (!ushort.TryParse(kv.Name, out var tag) || !TagToIndex.TryGetValue(tag, out var bi)) continue;
                    var v = kv.Value.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                    d[bi] = (new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]));
                }
                raw.Add((p.GetProperty("name").GetString(), ent, d));
            }

            var bones = S.Bones.Items;
            double Err(string order, float sign, out int n)
            {
                double s = 0; n = 0;
                foreach (var (name, ent, d) in raw)
                    foreach (var bone in bones)
                    {
                        if (bone.Parent == null || !d.TryGetValue(bone.Index, out var c) || !d.TryGetValue(bone.Parent.Index, out var pr)) continue;
                        if (bone.Translation.Length() < 0.02f) continue;
                        var R = Euler(pr.rot.X, pr.rot.Y, pr.rot.Z, order, sign);
                        var pred = pr.pos + Vector3.TransformNormal(bone.Translation, R);
                        s += (pred - c.pos).LengthSquared(); n++;
                    }
                return Math.Sqrt(s / Math.Max(n, 1));
            }
            var sb = new System.Text.StringBuilder();
            string bestO = null; float bestS = 1; double best = double.MaxValue;
            foreach (var o in Orders) foreach (var sg in new[] { 1f, -1f })
            {
                double err = Err(o, sg, out int n);
                sb.AppendLine($"  euler {o} sign {sg,2}: rms {err * 1000:F1} mm over {n} bone links");
                if (err < best) { best = err; bestO = o; bestS = sg; }
            }
            if (forceOrder != null) { bestO = forceOrder; bestS = 1; }
            sb.AppendLine($"  chosen {bestO} sign {bestS} (rms {best * 1000:F1} mm)");

            var list = new List<Pose>();
            foreach (var (name, ent, d) in raw)
            {
                var entInv = Matrix.Invert(ent);
                S.ResetBoneTransforms();
                foreach (var bone in S.BonesSorted)
                {
                    if (d.TryGetValue(bone.Index, out var c))
                    {
                        var w = Euler(c.rot.X, c.rot.Y, c.rot.Z, bestO, bestS);
                        w.TranslationVector = c.pos;
                        bone.AnimTransform = w * entInv;
                    }
                    else bone.UpdateAnimTransform();
                }
                // The game reports SKEL_ROOT with the pelvis rotation (flipped). Rebuild it from the pelvis and the
                // pelvis's bind offset: pelvisAnim = pelvisLocal * rootAnim  =>  rootAnim = inv(pelvisLocal) * pelvisAnim.
                if (TagToIndex.TryGetValue(11816, out var pi) && TagToIndex.TryGetValue(0, out var ri))
                {
                    var pel = bones[pi]; var rootB = bones[ri];
                    var pelLocal = Matrix.AffineTransformation(1f, pel.Rotation, pel.Translation);
                    rootB.AnimTransform = Matrix.Invert(pelLocal) * pel.AnimTransform;
                }
                foreach (var bone in S.BonesSorted) bone.UpdateSkinTransform();
                list.Add(new Pose { Name = name, Skin = bones.Select(x => x.SkinTransform).ToArray(), Joint = bones.Select(x => x.AnimTransform.TranslationVector).ToArray() });
            }
            foreach (var c in clips) list.Insert(Math.Min(c.at, list.Count), FromClip(Preview.Ycd(c.dict), c.clip, c.phase, c.name));
            return (list, sb.ToString());
        }

    }
}
