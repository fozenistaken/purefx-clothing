using SharpDX;

namespace ArmFit.Pipe
{
    public enum Body { Other, Pelvis, Thigh, Calf, Foot, Skirt, Torso, Arm, Hand, Neck, Head }

    public static class BodyMap
    {
        static readonly (int lo, int hi, Body part)[] Ranges =
        {
            (0, 1, Body.Pelvis), (2, 2, Body.Thigh), (3, 3, Body.Calf), (4, 9, Body.Foot), (10, 10, Body.Calf), (11, 11, Body.Thigh),
            (12, 12, Body.Skirt), (13, 14, Body.Thigh), (15, 15, Body.Calf), (16, 21, Body.Foot), (22, 22, Body.Calf), (23, 23, Body.Thigh),
            (24, 24, Body.Skirt), (25, 27, Body.Thigh), (28, 33, Body.Skirt), (34, 34, Body.Pelvis), (35, 39, Body.Torso), (40, 41, Body.Arm),
            (42, 64, Body.Hand), (65, 67, Body.Arm), (68, 68, Body.Torso), (69, 70, Body.Arm), (71, 93, Body.Hand), (94, 96, Body.Arm),
            (97, 97, Body.Neck), (98, 99, Body.Head), (102, 123, Body.Head), (124, 124, Body.Neck), (125, 126, Body.Torso),
        };

        static readonly Body[] Map = Build();

        static Body[] Build()
        {
            var m = new Body[256];
            foreach (var (lo, hi, part) in Ranges) for (int i = lo; i <= hi; i++) m[i] = part;
            return m;
        }

        public static Body Region(int bone) => bone >= 0 && bone < Map.Length ? Map[bone] : Body.Other;

        public static readonly int[] LegBones = { 2, 3, 4, 14, 15, 16 };

        public static readonly Vector3[] Legs =
        {
            new(0.0961f, 0.0073f, -0.0922f), new(0.1274f, 0.0242f, -0.4972f), new(0.1585f, 0.0587f, -0.9075f),
            new(-0.0961f, 0.0073f, -0.0922f), new(-0.1274f, 0.0242f, -0.4972f), new(-0.1585f, 0.0587f, -0.9075f),
        };

        public static Body ByName(string bone)
        {
            bool Has(params string[] parts) => parts.Any(p => bone.Contains(p, StringComparison.Ordinal));
            if (bone.StartsWith("FB_") || bone.StartsWith("FACIAL") || Has("Head")) return Body.Head;
            if (Has("Neck")) return Body.Neck;
            if (Has("Finger", "Hand", "Wrist")) return Body.Hand;
            if (Has("UpperArm", "Forearm", "ForeArm", "ArmRoll", "Elbow")) return Body.Arm;
            if (Has("Toe", "Foot")) return Body.Foot;
            if (Has("Calf")) return Body.Calf;
            if (Has("Thigh", "Knee")) return Body.Thigh;
            if (Has("Skirt")) return Body.Skirt;
            if (Has("Pelvis", "Spine_Root", "ROOT")) return Body.Pelvis;
            if (Has("Spine", "Clavicle", "Breast")) return Body.Torso;
            return Body.Other;
        }
    }
}
