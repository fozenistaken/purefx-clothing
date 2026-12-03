using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    public sealed class Rig
    {
        public sealed record Channel(int Bone, Quaternion[] Rotations, Vector3[] Moves);
        public sealed record Anim(string Name, float[] Times, List<Channel> Channels);

        public readonly Skel Skel;
        public readonly (Vector3 t, Quaternion r)[] Rest;
        public readonly List<Anim> Anims = new();
        public readonly SortedDictionary<string, string> Clips = new(StringComparer.Ordinal);

        const float Fps = 30;

        static readonly Dictionary<string, (string dict, string clip)> Male = new()
        {
            ["idle"] = ("move_m@generic", "idle"), ["walk"] = ("move_m@generic", "walk"), ["run"] = ("move_m@generic", "run"), ["crouch"] = ("move_crouch_proto", "walk"),
            ["sit"] = ("amb@prop_human_seat_chair@male@generic@base", "base"), ["handsup"] = ("missminuteman_1ig_2", "handsup_base"),
            ["aim"] = ("weapons@pistol@", "aim_med_loop"), ["jump"] = ("move_jump", "jump_launch_l"),
        };
        static readonly Dictionary<string, (string dict, string clip)> Female = new(Male)
        {
            ["idle"] = ("move_f@generic", "idle"), ["walk"] = ("move_f@multiplayer", "walk"), ["run"] = ("move_f@generic", "run"),
            ["sit"] = ("amb@prop_human_seat_chair@female@proper@base", "base"),
        };

        public static IReadOnlyDictionary<string, (string dict, string clip)> Known(char g) => g == 'f' ? Female : Male;

        public Rig(Skel sk, Pose rest)
        {
            Skel = sk;
            var bones = sk.S.Bones.Items;
            var world = bones.Select(b => Matrix.Invert(Clean(b.BindTransformInv)) * rest.Skin[b.Index]).ToArray();
            Rest = bones.Select(b =>
            {
                var m = b.Parent == null ? world[b.Index] : world[b.Index] * Matrix.Invert(world[b.Parent.Index]);
                var t = m.TranslationVector;
                m.Decompose(out _, out var r, out _);
                return (t, Quaternion.Normalize(r));
            }).ToArray();
        }

        public static Matrix Clean(Matrix m) { m.M14 = m.M24 = m.M34 = 0; m.M44 = 1; return m; }

        public string Add(string name, YcdFile ycd, string clip, YcdFile baseYcd, string baseClip)
        {
            var entry = Skel.Clip(ycd, clip); var under = Skel.Clip(baseYcd, baseClip);
            if (entry == null || under == null) return $"clip {clip} not found";
            float length = Skel.Length(entry), baseLength = Skel.Length(under);
            if (length < 0.5f) length = baseLength;
            int n = Math.Max(2, (int)MathF.Round(length * Fps) + 1);
            var bones = Skel.S.Bones.Items;
            var r = bones.Select(_ => new Quaternion[n]).ToArray(); var t = bones.Select(_ => new Vector3[n]).ToArray(); var times = new float[n];
            for (int f = 0; f < n; f++)
            {
                times[f] = length * f / (n - 1);
                Skel.S.ResetBoneTransforms();
                Skel.Sample(under, baseLength <= 0 ? 0 : times[f] % baseLength / baseLength);
                Skel.Sample(entry, (float)f / (n - 1));
                Helpers();
                foreach (var b in bones)
                {
                    var q = Quaternion.Normalize(b.AnimRotation);
                    if (f > 0 && Quaternion.Dot(r[b.Index][f - 1], q) < 0) q = -q;
                    r[b.Index][f] = q; t[b.Index][f] = b.AnimTranslation;
                }
            }
            var channels = new List<Channel>();
            foreach (var b in bones)
            {
                bool turns = r[b.Index].Any(q => Math.Abs(Quaternion.Dot(q, Rest[b.Index].r)) < 0.9999999f), moves = t[b.Index].Any(v => (v - Rest[b.Index].t).Length() > 1e-5f);
                if (turns || moves) channels.Add(new(b.Index, turns ? r[b.Index] : null, moves ? t[b.Index] : null));
            }
            Anims.Add(new(name, times, channels));
            return null;
        }

        void Helpers()
        {
            foreach (var (arm, armRoll, fore, hand, foreRoll, elbow, thigh, thighRoll, calf, knee) in new (ushort, ushort, ushort, ushort, ushort, ushort, ushort, ushort, ushort, ushort)[]
                { (45509, 5232, 61163, 18905, 61007, 22711, 58271, 23639, 63931, 46078), (40269, 37119, 28252, 57005, 43810, 2992, 51826, 6442, 36864, 16335) })
            {
                Turn(armRoll, X(-0.6f * Offset(arm).X));
                Turn(foreRoll, X(0.5f * Offset(hand).X));
                var e = Offset(thigh);
                if (Bone(thighRoll) is { } tr) tr.AnimRotation = tr.Rotation * FromEuler(e.X * 0.5f, e.Y, e.Z);
                float f = Offset(fore).Z, c = Offset(calf).Z;
                Shift(elbow, new Vector3(0.025f * f, -0.015f * f, 0));
                Shift(knee, new Vector3(-0.035f * c, 0, 0));
            }
            var head = Offset(31086);
            Turn(35731, FromEuler(head.X * 0.5f, head.Y * 0.5f, head.Z * 0.5f));
        }

        Bone Bone(ushort tag) => Skel.S.BonesMap.TryGetValue(tag, out var b) ? b : null;
        void Turn(ushort tag, Quaternion q) { if (Bone(tag) is { } b) b.AnimRotation = q; }
        void Shift(ushort tag, Vector3 by) { if (Bone(tag) is { } b) b.AnimTranslation = b.Translation + by; }
        Vector3 Offset(ushort tag) => Bone(tag) is { } b ? ToEuler(Quaternion.Normalize(Quaternion.Invert(b.Rotation) * b.AnimRotation)) : Vector3.Zero;

        static Quaternion X(float a) => Quaternion.RotationAxis(Vector3.UnitX, a);
        static Quaternion FromEuler(float x, float y, float z) => Quaternion.RotationAxis(Vector3.UnitZ, z) * Quaternion.RotationAxis(Vector3.UnitY, y) * X(x);
        static Vector3 ToEuler(Quaternion q) => new(
            MathF.Atan2(2 * (q.W * q.X + q.Y * q.Z), 1 - 2 * (q.X * q.X + q.Y * q.Y)),
            MathF.Asin(Math.Clamp(2 * (q.W * q.Y - q.Z * q.X), -1, 1)),
            MathF.Atan2(2 * (q.W * q.Z + q.X * q.Y), 1 - 2 * (q.Y * q.Y + q.Z * q.Z)));

        public void Skin(Geo g)
        {
            int count = Skel.Count;
            for (int v = 0; v < g.VC; v++)
            {
                int sum = 0, best = 0;
                for (int k = 0; k < 4; k++)
                {
                    int i = v * 4 + k;
                    if (g.BI[i] >= count) g.BW[i] = 0;
                    if (g.BW[i] == 0) g.BI[i] = 0;
                    sum += g.BW[i];
                    if (g.BW[i] > g.BW[v * 4 + best]) best = k;
                }
                if (sum == 0) { g.BW[v * 4] = 255; continue; }
                int total = 0;
                for (int k = 0; k < 4; k++) { g.BW[v * 4 + k] = (byte)Math.Round(g.BW[v * 4 + k] * 255.0 / sum); total += g.BW[v * 4 + k]; }
                g.BW[v * 4 + best] = (byte)(g.BW[v * 4 + best] + 255 - total);
            }
            g.PP = g.P; g.PN = g.N;
        }

        public void SkinProp(Geo g, string comp)
        {
            int bone = Skel.TagToIndex.TryGetValue(Pictures.PropBone(comp), out var x) ? x : 0;
            Studio.PoseRigid(new[] { g }, Matrix.Invert(Clean(Skel.S.Bones.Items[bone].BindTransformInv)));
            for (int v = 0; v < g.VC; v++)
                for (int k = 0; k < 4; k++) { g.BI[v * 4 + k] = (byte)(k == 0 ? bone : 0); g.BW[v * 4 + k] = (byte)(k == 0 ? 255 : 0); }
        }
    }
}
