namespace ArmFit.Pipe
{
    public sealed record BodyFacts(string Tee, string TeeWhite, string ButtonUp, string ButtonUpWhite, bool HasArm8, bool Women, string Crop = null, string CropWhite = null, string TeeColl = "", string ButtonUpColl = "", string CropColl = "", ShirtTexture.Print CropPrint = null)
    {
        // men's T-shirt: the Valentines tee (Valentines top 2, 21 in game). Base top 0 is the same model (1414 triangles), but
        // its shader takes the colour from a palette: a plain white texture came out greyish with a dark band at the neck
        // (owner, 2026-12-06). Valentines top 1 is a waistcoat.
        static readonly BodyFacts Male = new("002", "a", "012", "a", true, false, TeeColl: "male_freemode_valentines"), Female = new("000", "a", "007", "a", false, true, "020", "d", "mp_f_lowrider_01", "mp_f_heist3", "mp_f_battle", new(0.42f, 0.14f, 0.52f, 0.33f, 0.67f));

        public static BodyFacts Of(char g) => g == 'f' ? Female : Male;

        public string ShirtCollection => HasArm8 ? "purefx_shirts_m1" : "purefx_shirts_f1";
        public string TorsoCollection => HasArm8 ? "purefx_arms_m3" : "purefx_arms_f1";
        public string ShirtResource => HasArm8 ? "purefx_shirts" : "purefx_shirts_f";
        public string TorsoResource => HasArm8 ? "purefx_torsos" : "purefx_torsos_f";
    }
}
