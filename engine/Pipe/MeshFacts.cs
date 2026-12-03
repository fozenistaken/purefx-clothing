using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    public sealed class MeshFacts
    {
        public const int LegBands = 24, LegSides = 16, RingBands = 40, RingSides = 24;
        const float RingLow = -1.0f, RingHigh = 0.8f, RingReach = 0.22f, Step = 0.012f;

        public int Triangles;
        public double Area;
        public float Low = 9, High = -9;
        public double[] Share = new double[Enum.GetValues<Body>().Length];
        public double[] Leg = new double[LegBands];
        public double[] Ring = new double[RingBands];
        public List<string> TextureNames = new();
        public double UpperArm, Forearm, HoodUp, HoodDown, OpenFront;
        public int MainBone = -1;
        public double MainBoneShare;

        static readonly HashSet<int> UpperArmBones = new() { 40, 66, 69, 95 }, ForearmBones = new() { 41, 65, 70, 94 };
        const float ChestLow = 0.05f, ChestHigh = 0.40f, Middle = 0.02f, HoodTop = 0.70f, HoodLow = 0.48f, HoodBack = 0.10f, HoodWide = 0.16f;
        const int ChestBands = 20;

        public double Of(params Body[] parts) => parts.Sum(p => Share[(int)p]);
        public double LegAverage(int from, int to) => Leg[from..(to + 1)].Average();
        public double RingAverage(int from, int to) => Ring[from..(to + 1)].Average();

        public static MeshFacts Of(byte[] ydd, RpfFileEntry e)
        {
            var y = new YddFile(); y.Load(ydd, e);
            return Of(Studio.Geometries(y, null, body: true), Names(y));
        }

        public static MeshFacts Of(List<Geo> geos, List<string> textureNames)
        {
            var f = new MeshFacts { TextureNames = textureNames };
            var joints = BodyMap.Legs; var bones = new Dictionary<int, double>();
            var leg = new bool[2, LegBands, LegSides]; var ring = new bool[RingBands, RingSides]; var front = new bool[ChestBands];
            foreach (var g in geos)
                for (int t = 0; t + 2 < g.T.Length; t += 3)
                {
                    Vector3 P(int v) => new(g.P[v * 3], g.P[v * 3 + 1], g.P[v * 3 + 2]);
                    Vector3 a = P(g.T[t]), b = P(g.T[t + 1]), c = P(g.T[t + 2]);
                    double area = Vector3.Cross(b - a, c - a).Length() / 2;
                    f.Triangles++; f.Area += area;
                    f.Low = Math.Min(f.Low, Math.Min(a.Z, Math.Min(b.Z, c.Z))); f.High = Math.Max(f.High, Math.Max(a.Z, Math.Max(b.Z, c.Z)));
                    for (int k = 0; k < 3; k++)
                    {
                        int v = g.T[t + k], sum = 0;
                        for (int w = 0; w < 4; w++) sum += g.BW[v * 4 + w];
                        if (sum == 0) continue;
                        for (int w = 0; w < 4; w++)
                        {
                            int bone = g.BI[v * 4 + w]; double part = area / 3 * g.BW[v * 4 + w] / sum;
                            f.Share[(int)BodyMap.Region(bone)] += part;
                            bones[bone] = bones.GetValueOrDefault(bone) + part;
                            if (UpperArmBones.Contains(bone)) f.UpperArm += part;
                            if (ForearmBones.Contains(bone)) f.Forearm += part;
                        }
                    }
                    var mid = (a + b + c) / 3;
                    if (mid.Z > HoodTop) f.HoodUp += area;
                    else if (mid.Z > HoodLow && mid.Y > HoodBack && Math.Abs(mid.X) < HoodWide) f.HoodDown += area;
                    int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(area) / Step));
                    for (int i = 0; i <= n; i++) for (int j = 0; i + j <= n; j++)
                    {
                        var p = a + (b - a) * ((float)i / n) + (c - a) * ((float)j / n);
                        Mark(p, joints, leg, ring);
                        if (p.Y < 0 && Math.Abs(p.X) < Middle && p.Z >= ChestLow && p.Z < ChestHigh) front[(int)((p.Z - ChestLow) / (ChestHigh - ChestLow) * ChestBands)] = true;
                    }
                }
            if (bones.Count > 0 && f.Area > 0) { var most = bones.MaxBy(b => b.Value); f.MainBone = most.Key; f.MainBoneShare = most.Value / f.Area; }
            f.OpenFront = front.Count(x => !x) / (double)ChestBands;
            if (f.Area > 0) for (int i = 0; i < f.Share.Length; i++) f.Share[i] /= f.Area;
            for (int i = 0; i < LegBands; i++) f.Leg[i] = Enumerable.Range(0, 2).Sum(s => Enumerable.Range(0, LegSides).Count(d => leg[s, i, d])) / (2.0 * LegSides);
            for (int i = 0; i < RingBands; i++) f.Ring[i] = Enumerable.Range(0, RingSides).Count(d => ring[i, d]) / (double)RingSides;
            return f;
        }

        static void Mark(Vector3 p, Vector3[] joints, bool[,,] leg, bool[,] ring)
        {
            int side = p.X > 0 == joints[0].X > 0 ? 0 : 1;
            Vector3 hip = joints[side * 3], knee = joints[side * 3 + 1], ankle = joints[side * 3 + 2];
            float down = (hip.Z - p.Z) / (hip.Z - ankle.Z);
            if (down >= 0 && down < 1)
            {
                var axis = p.Z > knee.Z ? Vector3.Lerp(hip, knee, (hip.Z - p.Z) / (hip.Z - knee.Z)) : Vector3.Lerp(knee, ankle, (knee.Z - p.Z) / (knee.Z - ankle.Z));
                leg[side, (int)(down * LegBands), Direction(p.X - axis.X, p.Y - axis.Y, LegSides)] = true;
            }
            int band = (int)((p.Z - RingLow) / (RingHigh - RingLow) * RingBands);
            if (p.Z >= RingLow && band < RingBands && Math.Abs(p.X) < RingReach) ring[band, Direction(p.X, p.Y, RingSides)] = true;
        }

        public static int Direction(float x, float y, int sides) => (int)((Math.Atan2(y, x) + Math.PI) / (2 * Math.PI) * sides) % sides;

        public static List<string> Names(YddFile y)
        {
            var names = new List<string>();
            void Add(string n) { if (!string.IsNullOrEmpty(n) && !names.Contains(n)) names.Add(n); }
            foreach (var d in y.Drawables ?? Array.Empty<Drawable>())
            {
                foreach (var t in d?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>()) Add(t?.Name);
                foreach (var s in d?.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>())
                    foreach (var p in s?.ParametersList?.Parameters ?? Array.Empty<ShaderParameter>())
                        if (p.Data is TextureBase tb) Add(tb.Name);
            }
            return names;
        }
    }
}
