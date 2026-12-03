namespace ArmFit.Pipe
{
    public sealed record BodyFacts(string Tee, string TeeWhite, string ButtonUp, string ButtonUpWhite, bool HasArm8, bool Women, string Crop = null, string CropWhite = null, string TeeColl = "", string ButtonUpColl = "", string CropColl = "", ShirtTexture.Print CropPrint = null)
    {
        static readonly BodyFacts Male = new("000", "a", "012", "a", true, false), Female = new("000", "a", "007", "a", false, true, "020", "d", "mp_f_lowrider_01", "mp_f_heist3", "mp_f_battle", new(0.42f, 0.14f, 0.52f, 0.33f, 0.67f));

        public static BodyFacts Of(char g) => g == 'f' ? Female : Male;

        public string ShirtCollection => HasArm8 ? "purefx_shirts_m1" : "purefx_shirts_f1";
        public string TorsoCollection => HasArm8 ? "purefx_arms_m3" : "purefx_arms_f1";
        public string ShirtResource => HasArm8 ? "purefx_shirts" : "purefx_shirts_f";
        public string TorsoResource => HasArm8 ? "purefx_torsos" : "purefx_torsos_f";
    }
}
