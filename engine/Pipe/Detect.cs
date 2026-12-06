using System.Text.Json;

namespace ArmFit.Pipe
{
    public sealed record Find(string Kind, Dictionary<string, object> Suggest, string Reason, double Confidence);

    public static class Detect
    {
        public const int PlaceholderTriangles = 8, RootBone = 0;
        const double StiffShare = 0.95, StiffTall = 0.45;   // belt gear up to 0.30 m hangs on the root bone and looks right

        public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static Find One(string kind, string field, object value, string reason, double confidence) => new(kind, new() { [field] = value }, reason, confidence);

        public static List<Find> Shape(PieceKey key, MeshFacts f, bool game)
        {
            var finds = new List<Find>();
            if (f.Triangles < PlaceholderTriangles)
            {
                if (key.Coll != "base") finds.Add(One("empty", "hide", true, $"placeholder model ({f.Triangles} triangle{(f.Triangles == 1 ? "" : "s")})", 1.0));
                return finds;
            }
            if (game || key.Prop) return finds;
            if (f.MainBone == RootBone && f.MainBoneShare >= StiffShare && f.High - f.Low >= StiffTall)
                finds.Add(One("stiff", "repair", true, "every part of this model is tied to one point, so it stays still when the character moves", 0.95));
            int slot = (int)key.Slot;
            if (Bottom(slot, f)) finds.Add(One("wrongSlot", "slot", 4, "covers hips and legs", 0.9));
            else if (Vest(slot, f)) finds.Add(One("wrongSlot", "slot", 9, "a vest, worn over a top", slot == 5 ? 0.8 : 0.6));
            else if (Shoes(slot, f)) finds.Add(One("wrongSlot", "slot", 6, "covers the feet", 0.8));
            else if (Head(slot, f)) finds.Add(One("wrongSlot", "slot", 1, "worn on the head", 0.8));
            if (slot == 4 && Legless(f)) finds.Add(One("legless", "addLegs", true, "legs left bare below the shorts", 0.9));
            return finds;
        }

        static bool Bottom(int slot, MeshFacts f) => slot is 1 or 5 or 7 or 8 or 9 or 10 or 11 && CoversHipsAndLegs(f);

        public static bool CoversHipsAndLegs(MeshFacts f) =>
            f.Of(Body.Pelvis, Body.Thigh, Body.Calf) >= 0.55 && f.Of(Body.Thigh) >= 0.06 && f.Of(Body.Pelvis) >= 0.05 &&
            f.Of(Body.Torso) <= 0.42 && f.RingAverage(19, 21) >= 0.78 && f.High < 0.25;

        // undershirt slot: bigger than a tee; bags slot: wraps the whole chest (a bag on the back or a strap wraps a fifth to
        // half of it). Measured: a pack's vest in the bags slot 1.0 all round, 93 % torso; a shoulder bag 0.2.
        static bool Vest(int slot, MeshFacts f) =>
            (slot == 8 && f.RingAverage(24, 30) >= 0.75 && f.Area >= 1.15 || slot == 5 && f.RingAverage(24, 30) >= 0.9 && f.Of(Body.Torso) >= 0.8)
            && f.Of(Body.Arm) < 0.07 && f.Low > -0.25;

        // a hat or mask made as clothing in a body slot (the mask slot takes any head piece; hair and masks stay). It must
        // cover the top of the head: earrings made as clothing sit in the bags or vest slot on purpose, to be worn with a
        // chain and a mask. Measured: a pack's cap 0.17 m² over the crown; earrings none.
        static bool Head(int slot, MeshFacts f) => slot is 3 or 4 or 5 or 6 or 8 or 9 or 11 && f.Of(Body.Head) >= 0.8 && f.Low > 0.4 && f.HoodUp >= 0.05;

        static bool Shoes(int slot, MeshFacts f) => slot is not (3 or 4 or 6) && f.Of(Body.Foot) >= 0.6 && f.Low < -0.95;

        public static bool Legless(MeshFacts f) => f.LegAverage(14, 22) < 0.3 && f.Of(Body.Pelvis, Body.Thigh) >= 0.3 && f.RingAverage(19, 21) >= 0.5 && f.Triangles > 60;
    }
}
