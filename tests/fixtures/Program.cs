using ArmFit.Pipe;
using SharpDX;

if (args.Length == 2 && args[0] == "template")
{
    const string arms = "uppr", undershirts = "accs";
    var ymt = new CodeWalker.GameFiles.YmtFile();
    ymt.Load(YmtAdd.Build("template", Packs.CompPrefix.Select(comp => new YmtPiece(comp, comp == arms ? 'r' : 'u', new() { comp == arms ? "whi" : "uni" })).ToList()));
    var doc = new System.Xml.XmlDocument();
    doc.LoadXml(CodeWalker.GameFiles.MetaXml.GetXml(ymt, out _));
    var masks = doc.GetElementsByTagName("propMask");
    ((System.Xml.XmlElement)masks[Array.IndexOf(Packs.CompPrefix, undershirts)]).SetAttribute("value", "65");
    File.WriteAllBytes(args[1], CodeWalker.GameFiles.XmlMeta.GetData(doc, CodeWalker.GameFiles.MetaFormat.RSC, ""));
    return;
}
if (args.Length > 2 && args[0] == "engine")
{
    var culture = System.Globalization.CultureInfo.GetCultureInfo(args[1]);
    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
    typeof(Packs).Assembly.EntryPoint.Invoke(null, new object[] { args[2..] });
    return;
}
if (args.Length == 3 && args[0] == "dxtcompare") { BlockTextures.Compare(args[1], args[2]); return; }
if (args.Length == 3 && args[0] == "dxtgate") { BlockTextures.Gate(args[1], args[2]); return; }
var root = Path.GetFullPath(args[0]);
Directory.CreateDirectory(root);
Pack();
Loose();
Full();
Formats();
Mods();
EnhancedRules();
Torsos();
Strides();
Creature();
SeeThrough();
BlockTextures.Write(Path.Combine(root, "dxt"));
foreach (var (name, shape) in new[] { ("hoodie", Shapes.Hoodie()), ("open", Shapes.OpenVest()), ("crop", Shapes.Crop()), ("stiff", Shapes.Stiff(0.55f)), ("gear", Shapes.Stiff(0.3f)) }) Save(Path.Combine(root, "tags", name + ".ydd"), shape.Ydd(name, "cloth"));
Save(Path.Combine(root, "legs.ydd"), Shapes.Legs().Ydd("legs", "legs"));
Save(Path.Combine(root, "legs.ytd"), PedModel.Ytd("legs", Colours.Pink, 16, 16));
Console.WriteLine("done");

void Pack()
{
    var dir = Path.Combine(root, "testpack"); var stream = Path.Combine(dir, "stream");
    Directory.CreateDirectory(stream);
    var men = new Collection("testpack_m", 'm', stream);
    men.Add("lowr", Shapes.Trousers(), "lowr_diff_000_a_uni", Colours.Blue);
    men.Add("lowr", Shapes.Shorts(), "lowr_diff_001_a_uni", Colours.Green);
    men.Add("lowr", Shapes.Trousers(), "lowr_diff_000_a_uni", Colours.Blue);
    men.Add("accs", Shapes.Shorts(0.004f), "accs_diff_000_a_uni", Colours.White, Colours.Black);
    men.Add("accs", Shapes.TankTop(), "accs_diff_001_a_uni", Colours.White);
    men.Add("accs", Shapes.Vest(), "accs_diff_002_a_uni", Colours.Orange);
    men.Add("jbib", Shapes.Shirt(0), "police_badge_01", Colours.Blue);
    men.Add("jbib", Shapes.Shirt(0.01f), "jbib_diff_001_a_uni", Colours.Red, Colours.Black);
    men.Add("jbib", Shapes.Placeholder(), "jbib_diff_002_a_uni", Colours.White);
    men.Add("jbib", Shapes.Coat(), "jbib_diff_003_a_uni", Colours.Brown);
    men.Add("jbib", null, "jbib_diff_004_a_uni", Colours.Grey);
    men.Add("p_head", Shapes.Hat(), "p_head_diff_000_a", Colours.Yellow, Colours.Purple);
    men.Write();
    var women = new Collection("testpack_f", 'f', stream);
    women.Add("jbib", Shapes.Shirt(0.02f), "jbib_diff_000_a_uni", Colours.Pink);
    women.Write();
    Collection.Resource(dir, men, women);
}

void Creature()
{
    var dir = Path.Combine(root, "creaturepack"); var stream = Path.Combine(dir, "stream");
    Directory.CreateDirectory(stream);
    var men = new Collection("creature", 'm', stream) { Creature = "mp_creaturemetadata_m_creature" };
    men.Add("p_head", Shapes.Hat(0.03f), "p_head_diff_000_a", Colours.Grey);
    men.Add("p_head", Shapes.Hat(0.04f), "p_head_diff_001_a", Colours.Black);
    men.Add("feet", Shapes.Hat(0.05f), "feet_diff_000_a_uni", Colours.Brown);
    men.Add("feet", Shapes.Hat(0.06f), "feet_diff_001_a_uni", Colours.Red);
    men.Expression("p_head", 1, 0, -0.6f);
    men.Expression("feet", 1, 4, 0.08f);
    men.Write();
    var women = new Collection("creature", 'f', stream) { Creature = "mp_creaturemetadata_f_creature" };
    women.Add("feet", Shapes.Hat(0.07f), "feet_diff_000_a_uni", Colours.Pink);
    women.Expression("feet", 0, 4, 0.1f);
    women.Write();
    Collection.Resource(dir, men, women);
    const string Head = "<pedPropID value=\"0x0\" /><pedPropVarIndex value=\"0x{0:X}\" /><pedPropExpressionIndex value=\"0x{1:X}\" /><tracks content=\"char_array\">33</tracks><ids content=\"short_array\">13201</ids><types content=\"char_array\">2</types><components content=\"char_array\">1</components>";
    const string Heel = "<pedCompID value=\"0x6\" /><pedCompVarIndex value=\"0x{0:X}\" /><pedCompExpressionIndex value=\"0x4\" /><tracks content=\"char_array\">33</tracks><ids content=\"short_array\">28462</ids><types content=\"char_array\">2</types><components content=\"char_array\">1</components>";
    void Meta(string name, string comps, string props)
    {
        var doc = new System.Xml.XmlDocument();
        doc.LoadXml($"<CCreatureMetaData><pedCompExpressions>{comps}</pedCompExpressions><pedPropExpressions>{props}</pedPropExpressions></CCreatureMetaData>");
        File.WriteAllBytes(Path.Combine(stream, name + ".ymt"), CodeWalker.GameFiles.XmlRbf.GetRbf(doc).Save());
    }
    Meta(men.Creature, $"<Item>{string.Format(Heel, 1)}</Item>", $"<Item>{string.Format(Head, -1, -1)}</Item><Item>{string.Format(Head, 1, 0)}</Item>");
    Meta(women.Creature, $"<Item>{string.Format(Heel, 0)}</Item>", "");
    Meta("mp_creaturemetadata_m_unused", $"<Item>{string.Format(Heel, 0)}</Item>", "");
}

void Strides()
{
    var dir = Path.Combine(root, "stride");
    Save(Path.Combine(dir, "plain.ytd"), PedModel.Ytd("plain", Colours.Green, 16, 16));
    var see = (byte[])Colours.Green.Clone(); for (int i = 3; i < see.Length; i += 4) see[i] = 128;
    Save(Path.Combine(dir, "see.ytd"), PedModel.Ytd("see", see, 16, 16));
    // "plain" beside a DXT1 16 x 16 with 3 levels stored with its block row (32) as Stride
    var plain = new CodeWalker.GameFiles.YtdFile(); plain.Load(File.ReadAllBytes(Path.Combine(dir, "plain.ytd")));
    var data = Enumerable.Range(0, 128 + 32 + 8).Select(i => (byte)(i * 7)).ToArray();
    var t = new CodeWalker.GameFiles.Texture { Name = "wide", NameHash = CodeWalker.GameFiles.JenkHash.GenHash("wide"), Depth = 1, Usage = CodeWalker.GameFiles.TextureUsage.DIFFUSE,
        Format = CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT1, Width = 16, Height = 16, Levels = 3, Stride = 32, Data = new CodeWalker.GameFiles.TextureData { FullData = data } };
    var y = new CodeWalker.GameFiles.YtdFile { TextureDict = new CodeWalker.GameFiles.TextureDictionary() };
    y.TextureDict.BuildFromTextureList(new List<CodeWalker.GameFiles.Texture> { plain.TextureDict.Textures.data_items[0], t });
    Save(Path.Combine(dir, "mixed.ytd"), y.Save());
}

void SeeThrough()
{
    // a shirt whose second colour is a mesh on one half, once on a shader that can leave cloth out and once on one that can't
    var dir = Path.Combine(root, "seethrough"); var mesh = (byte[])Colours.Green.Clone();
    for (int i = 0; i < 256; i++) mesh[i * 4 + 3] = (byte)(i % 16 >= 8 && (i % 16 + i / 16) % 2 == 0 ? 0 : 255);
    foreach (var (n, shader) in new[] { (0, "ped_alpha.sps"), (1, "ped.sps") })
    {
        var y = new CodeWalker.GameFiles.YddFile(); y.Load(Shapes.Shirt(0.01f).Ydd("see", "diff"));
        foreach (var s in y.Drawables.SelectMany(d => d.ShaderGroup.Shaders.data_items)) s.FileName = CodeWalker.GameFiles.JenkHash.GenHash(shader);
        Save(Path.Combine(dir, $"jbib_{n:000}_u.ydd"), y.Save());
        Save(Path.Combine(dir, $"jbib_diff_{n:000}_a_uni.ytd"), PedModel.Ytd("diff", Colours.Green, 16, 16)); Save(Path.Combine(dir, $"jbib_diff_{n:000}_b_uni.ytd"), PedModel.Ytd("diff", mesh, 16, 16));
    }
}

void Torsos()
{
    Save(Path.Combine(root, "torsos", "rock", "male", "base", "uppr_015_r.ydd"), Shapes.Torso(6).Ydd("game", "uppr"));
    void Arm(int index, Shape shape, byte[] colour)
    {
        var file = Path.Combine(root, "torsos", "pack", "stream", $"mp_m_freemode_01_arms_m^uppr_{index:000}_r.ydd");
        Save(file, shape.Ydd("torso", "uppr"));
        Save(file.Replace($"uppr_{index:000}_r.ydd", $"uppr_diff_{index:000}_a_whi.ytd"), PedModel.Ytd("uppr", colour, 16, 16));
    }
    Arm(0, Shapes.Torso(8), Colours.Skin);
    Arm(1, Shapes.Torso(6, only: a => Math.Sin(a) > -0.8), Colours.Skin);
    Arm(2, Shapes.Torso(8, 0.005f), Colours.Skin);
    Arm(3, Shapes.Torso(7), Colours.Black);
    Arm(4, Shapes.Torso(8, 0.04f), Colours.Skin);
    Arm(5, Shapes.Torso(6, 0.01f), Colours.Skin);
    var bundle = Path.Combine(root, "torsos", "bundle"); Directory.CreateDirectory(bundle);
    File.WriteAllText(Path.Combine(bundle, "packs.txt"), Path.Combine(root, "torsos", "pack"));
    File.WriteAllText(Path.Combine(bundle, "custom_m.txt"), "arms_m");
}

void Full()
{
    var dir = Path.Combine(root, "fullpack"); var stream = Path.Combine(dir, "stream");
    Directory.CreateDirectory(stream);
    var full = new Collection("full_m", 'm', stream);
    for (int i = 0; i < 255; i++) full.List("lowr");
    for (int i = 0; i < 3; i++) full.List("task");
    full.Write();
    Collection.Resource(dir, full);
}

void Loose()
{
    var dir = Path.Combine(root, "loose");
    void Model(string folder, string file, Shape s, string texture = "diff") => Save(Path.Combine(dir, folder, file), s.Ydd("loose", texture));
    void Texture(string folder, string file, byte[] colour, string texture = "diff") => Save(Path.Combine(dir, folder, file), PedModel.Ytd(texture, colour, 16, 16));
    Model("Cool Shirt Male", "jbib_018_u.ydd", Shapes.Shirt(0.03f));
    Texture("Cool Shirt Male", "jbib_diff_018_a_uni.ytd", Colours.Red);
    Texture("Cool Shirt Male", "jbib_diff_018_b_uni.ytd", Colours.Blue);
    Model("Shorts for MP Male", "lowr_005_r.ydd", Shapes.Shorts(0.01f));
    Texture("Shorts for MP Male", "lowr_diff_005_b_whi.ytd", Colours.Green);
    Texture("Shorts for MP Male", "lowr_diff_005_c_whi.ytd", Colours.Grey);
    Model("Hat replace", "mp_m_freemode_01_p^p_head_003.ydd", Shapes.Hat(0.01f));
    Texture("Hat replace", "mp_m_freemode_01_p^p_head_diff_003_a.ytd", Colours.Black);
    Model("Copy male", "jbib_000_u (1).ydd", Shapes.Shirt(0.04f));
    Texture("Copy male", "jbib_diff_000_a_uni (1).ytd", Colours.Yellow);
    Model("Dress female", "jbib_002_u.ydd", Shapes.Coat(0.01f));
    Texture("Dress female", "jbib_diff_002_a_uni.ytd", Colours.Pink);
    Model("Mystery", "jbib_001_u.ydd", Shapes.Shirt(0.05f));
    Texture("Mystery", "jbib_diff_001_a_uni.ytd", Colours.White);
    Model("Bare male", "feet_001_u.ydd", Shapes.Hat(0.02f));
    Model("Other number male", "jbib_002_u.ydd", Shapes.Shirt(0.06f));
    Texture("Other number male", "jbib_diff_022_a_uni.ytd", Colours.Purple);
    Model(Path.Combine("Old male", "Franklin"), "jbib_001_u.ydd", Shapes.Shirt(0.07f));
    Texture(Path.Combine("Old male", "Franklin"), "jbib_diff_001_a_uni.ytd", Colours.White);
    Model("Alternate male", "jbib_003_u_1.ydd", Shapes.Shirt(0.08f));
    Model("Two by name male", "mp_m_freemode_01_packa^task_000_u.ydd", Shapes.Vest(0.02f));
    Texture("Two by name male", "mp_m_freemode_01_packa^task_diff_000_a_uni.ytd", Colours.Red);
    Model("Two by name male", "mp_m_freemode_01_packb^task_000_u.ydd", Shapes.Vest(0.03f));
    Texture("Two by name male", "mp_m_freemode_01_packb^task_diff_000_a_uni.ytd", Colours.Blue);
    Texture("Lonely male", "berd_diff_007_a_uni.ytd", Colours.Grey);
    Save(Path.Combine(dir, "notes.txt"), new byte[] { 104, 105 });
    Save(Path.Combine(dir, "shirts.zip"), new byte[] { 80, 75, 5, 6 });
    var rpf = CodeWalker.GameFiles.RpfFile.CreateNew(dir, "dlc.rpf", CodeWalker.GameFiles.RpfEncryption.OPEN);
    var inside = CodeWalker.GameFiles.RpfFile.CreateDirectory(rpf.Root, "mp_m_freemode_01");
    CodeWalker.GameFiles.RpfFile.CreateFile(inside, "hand_000_u.ydd", Shapes.Vest(0.05f).Ydd("rpf", "diff"));
    CodeWalker.GameFiles.RpfFile.CreateFile(inside, "hand_diff_000_a_uni.ytd", PedModel.Ytd("diff", Colours.Brown, 16, 16));
}

void Formats()
{
    var dir = Path.Combine(root, "formats");
    Directory.CreateDirectory(dir);
    (string, byte[])[] Piece(string comp, int n, float grow, byte[] colour) => new[] { ($"{comp}_{n:000}_u.ydd", Shapes.Shirt(grow).Ydd("format", "diff")), ($"{comp}_diff_{n:000}_a_uni.ytd", PedModel.Ytd("diff", colour, 16, 16)) };
    (string, byte[])[] In(string folder, (string name, byte[] data)[] files) => files.Select(f => ($"{folder}/{f.name}", f.data)).ToArray();

    Save(Path.Combine(dir, "Zipped male.zip"), Archived.Zip(In("Shirt", Piece("jbib", 30, 0.09f, Colours.Red)).Append(("Shirt/readme.txt", new byte[] { 104 })).ToArray()));
    Save(Path.Combine(dir, "Rar male.rar"), Archived.Rar(In("Shirt", Piece("jbib", 31, 0.1f, Colours.Blue))));
    Save(Path.Combine(dir, "Seven male.7z"), Archived.Seven(In("Shirt", Piece("jbib", 32, 0.11f, Colours.Green))));
    Save(Path.Combine(dir, "Nested male.zip"), Archived.Zip(("inner/more.7z", Archived.Seven(("deep.rar", Archived.Rar(Piece("jbib", 33, 0.12f, Colours.White)))))));
    Save(Path.Combine(dir, "Locked male.zip"), Archived.ZipLocked(Piece("jbib", 34, 0.13f, Colours.Orange)));
    Save(Path.Combine(dir, "Locked names male.rar"), Archived.RarLocked());
    Save(Path.Combine(dir, "Escape male.zip"), Archived.Zip(In("../../../escape", Piece("jbib", 35, 0.14f, Colours.Brown))));
    Save(Path.Combine(dir, "Damaged male.zip"), Archived.Zip(Piece("jbib", 36, 0.15f, Colours.Grey))[..200]);

    var oiv = Piece("jbib", 1, 0.16f, Colours.Yellow);
    Save(Path.Combine(dir, "Package.oiv"), Archived.Zip(("content/a/1.ydd", oiv[0].Item2), ("content/a/2.ytd", oiv[1].Item2), ("content/b/unused.ydd", oiv[0].Item2), ("assembly.xml", System.Text.Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><package version=\"2.1\" target=\"Five\"><content><archive path=\"update\\x64\\dlcpacks\\test\\dlc.rpf\" createIfNotExist=\"True\" type=\"RPF7\"><archive path=\"x64\\models\\clothes.rpf\" type=\"RPF7\">"
        + "<add source=\"a\\1.ydd\">mp_m_freemode_01\\jbib_037_u.ydd</add><add source=\"a\\2.ytd\">mp_m_freemode_01\\jbib_diff_037_a_uni.ytd</add></archive></archive></content></package>"))));

    var xml = Path.Combine(dir, "Exported male"); var pictures = Path.Combine(xml, "jbib_diff_038_a_uni");
    Directory.CreateDirectory(pictures);
    foreach (var (name, data) in Piece("jbib", 38, 0.17f, Colours.Purple))
        if (name.EndsWith(".ydd")) { var y = new CodeWalker.GameFiles.YddFile(); y.Load(data); Save(Path.Combine(xml, name + ".xml"), System.Text.Encoding.UTF8.GetBytes(CodeWalker.GameFiles.YddXml.GetXml(y, xml))); }
        else { var y = new CodeWalker.GameFiles.YtdFile(); y.Load(data); Save(Path.Combine(xml, name + ".xml"), System.Text.Encoding.UTF8.GetBytes(CodeWalker.GameFiles.YtdXml.GetXml(y, pictures))); }
    File.Copy(Path.Combine(xml, "jbib_diff_038_a_uni.ytd.xml"), Path.Combine(xml, "jbib_diff_039_a_uni.ytd.xml"));

    var legacy = Piece("jbib", 40, 0.18f, Colours.Pink);
    CodeWalker.GameFiles.RpfManager.IsGen9 = true;
    foreach (var (name, data) in legacy) Save(Path.Combine(dir, "Enhanced male", name), CodeWalker.Core.Utils.Gen9Converter.TryConvert(data, Path.GetExtension(name)));
    CodeWalker.GameFiles.RpfManager.IsGen9 = false;

    Save(Path.Combine(dir, "Escrow male", "jbib_041_u.ydd"), System.Text.Encoding.ASCII.GetBytes("FXAP0123456789abcdef"));
    Save(Path.Combine(dir, "Broken male", "jbib_042_u.ydd"), new byte[] { 1, 2, 3, 4 });
    Save(Path.Combine(dir, "Broken male", "jbib_diff_042_a_uni.ytd"), PedModel.Ytd("diff", Colours.Red, 16, 16));
    Save(Path.Combine(dir, "Big male", "jbib_043_u.ydd"), Shapes.Shirt(0.19f).Ydd("format", "diff"));
    var big = new CodeWalker.GameFiles.YtdFile(); big.Load(PedModel.Ytd("diff", new byte[128 * 128 * 4], 128, 128));
    var only = big.TextureDict.Textures.data_items[0]; only.Levels = 1; only.Data.FullData = only.Data.FullData[..(128 * 128 * 4)];
    Save(Path.Combine(dir, "Big male", "jbib_diff_043_a_uni.ytd"), big.Save());
}

void EnhancedRules()
{
    var dir = Path.Combine(root, "enhancedrules"); var stream = Path.Combine(dir, "stream");
    Directory.CreateDirectory(stream);
    var men = new Collection("rules_m", 'm', stream);
    men.Add("jbib", Shapes.Shirt(0.26f), "jbib_diff_000_a_uni", Colours.Red);
    men.Add("jbib", Shapes.Shirt(0.27f), "jbib_diff_001_a_uni", Colours.Blue);
    men.Add("jbib", Shapes.Shirt(0.28f), "jbib_diff_002_a_uni", Colours.Green);
    men.Add("jbib", Shapes.Shirt(0.29f), "script_rt_tag", Colours.White);
    men.Write();
    Collection.Resource(dir, men);
    string File(string end) => Path.Combine(stream, "mp_m_freemode_01_rules_m^" + end);

    var odd = new CodeWalker.GameFiles.YddFile(); odd.Load(System.IO.File.ReadAllBytes(File("jbib_000_u.ydd")));
    foreach (var s in odd.Drawables.SelectMany(d => d.ShaderGroup.Shaders.data_items)) { s.Name = CodeWalker.GameFiles.JenkHash.GenHash("ped_made_up"); s.FileName = CodeWalker.GameFiles.JenkHash.GenHash("ped_made_up.sps"); }
    Save(File("jbib_000_u.ydd"), odd.Save());

    var many = new CodeWalker.GameFiles.YddFile(); many.Load(System.IO.File.ReadAllBytes(File("jbib_001_u.ydd")));
    var doc = new System.Xml.XmlDocument(); doc.LoadXml(CodeWalker.GameFiles.YddXml.GetXml(many, dir));
    var geometries = doc.SelectSingleNode("//DrawableModelsHigh/Item/Geometries");
    var first = geometries.SelectSingleNode("Item");
    for (int i = 1; i < 128; i++) geometries.AppendChild(first.CloneNode(true));
    Save(File("jbib_001_u.ydd"), CodeWalker.GameFiles.XmlYdd.GetYdd(doc, dir).Save());

    Save(File("jbib_002_u.ydd"), System.Text.Encoding.ASCII.GetBytes("FXAP0123456789abcdef"));
}

void Mods()
{
    var dir = Path.Combine(root, "mods");
    Directory.CreateDirectory(dir);
    const string Ped = "mp_m_freemode_01", Assault = Ped + "_mp_m_assault^";
    byte[] Model(float grow) => Shapes.Shirt(grow).Ydd("mod", "diff");
    byte[] Tex(byte[] colour) => PedModel.Ytd("diff", colour, 16, 16);
    void Mod(string name, params (string, byte[])[] files) => Save(Path.Combine(dir, name), Archived.Zip(files.Append(("Readme.txt", new byte[] { 104 })).ToArray()));

    var a = (Model(0.21f), Tex(Colours.Red));
    Mod("Shirt for MP Male.zip", ("Shirt/SP/jbib_000_u.ydd", a.Item1), ("Shirt/SP/jbib_diff_000_a_uni.ytd", a.Item2), ($"Shirt/FiveM/stream/{Assault}jbib_000_u.ydd", a.Item1), ($"Shirt/FiveM/stream/{Assault}jbib_diff_000_a_uni.ytd", a.Item2));
    Mod("Only story for MP Male.zip", ("SP/jbib_000_u.ydd", Model(0.22f)), ("SP/jbib_diff_000_a_uni.ytd", Tex(Colours.Blue)));

    var addon = Path.Combine(root, "addonmod"); var stream = Path.Combine(addon, "stream");
    Directory.CreateDirectory(stream);
    var men = new Collection("addonmod", 'm', stream);
    men.Add("jbib", Shapes.Shirt(0.23f), "diff", Colours.Green);
    men.Write();
    Collection.Resource(addon, men);
    var files = Directory.GetFiles(addon, "*", SearchOption.AllDirectories).Select(f => ("Addon/" + Path.GetRelativePath(addon, f).Replace('\\', '/'), File.ReadAllBytes(f))).ToList();
    var model = files.First(f => f.Item1.EndsWith(".ydd")).Item2; var texture = files.First(f => f.Item1.EndsWith(".ytd")).Item2;
    Mod("Jacket male replace and addon.zip", files.Append(("Replace/jbib_000_u.ydd", model)).Append(("Replace/jbib_diff_000_a_uni.ytd", texture)).ToArray());
    Directory.Delete(addon, true);

    var c = Model(0.24f);
    Mod("Colours for MP Male.zip", ("Black/jbib_000_u.ydd", c), ("Black/jbib_diff_000_a_uni.ytd", Tex(Colours.Black)), ("Red/jbib_000_u.ydd", c), ("Red/jbib_diff_000_a_uni.ytd", Tex(Colours.Red)),
        ("Same red/jbib_000_u.ydd", c), ("Same red/jbib_diff_000_a_uni.ytd", Tex(Colours.Red)));
    Mod("Apart for MP Male.zip", ("Model/jbib_000_u.ydd", Model(0.25f)), ("Textures/Yellow/jbib_diff_000_a_uni.ytd", Tex(Colours.Yellow)), ("Textures/White/jbib_diff_000_a_uni.ytd", Tex(Colours.White)));

    var rpfDir = Path.Combine(root, "rpfmod");
    Directory.CreateDirectory(rpfDir);
    var rpf = CodeWalker.GameFiles.RpfFile.CreateNew(rpfDir, "dlc.rpf", CodeWalker.GameFiles.RpfEncryption.OPEN);
    CodeWalker.GameFiles.RpfFile.CreateFile(rpf.Root, "content.xml", "<x />"u8.ToArray());
    CodeWalker.GameFiles.RpfFile.CreateFile(rpf.Root, "setup2.xml", "<x />"u8.ToArray());
    var at = rpf.Root;
    foreach (var d in new[] { "x64", "models", "cdimages" }) at = CodeWalker.GameFiles.RpfFile.CreateDirectory(at, d);
    var inner = CodeWalker.GameFiles.RpfFile.CreateNew(at, "rpfmod_male.rpf", CodeWalker.GameFiles.RpfEncryption.OPEN);
    CodeWalker.GameFiles.RpfFile.CreateFile(inner.Root, Ped + "_rpfmod.ymt", YmtAdd.Build("rpfmod", new List<YmtPiece> { new("jbib", 'u', new() { "uni" }) }));
    var ped = CodeWalker.GameFiles.RpfFile.CreateDirectory(inner.Root, Ped + "_rpfmod");
    CodeWalker.GameFiles.RpfFile.CreateFile(ped, "jbib_000_u.ydd", Model(0.26f));
    CodeWalker.GameFiles.RpfFile.CreateFile(ped, "jbib_diff_000_a_uni.ytd", Tex(Colours.Purple));
    Mod("Addon pack.zip", ("dlcpacks/rpfmod/dlc.rpf", File.ReadAllBytes(Path.Combine(rpfDir, "dlc.rpf"))));
    Directory.Delete(rpfDir, true);

    var e = (Model(0.27f), Tex(Colours.Pink));
    Mod("Everyone.zip", ("player_one/jbib_000_u.ydd", Model(0.28f)), ("player_one/jbib_diff_000_a_uni.ytd", Tex(Colours.Grey)), ($"{Ped}/jbib_000_u.ydd", e.Item1), ($"{Ped}/jbib_diff_000_a_uni.ytd", e.Item2),
        ("s_m_y_cop_01/uppr_000_r.ydd", Model(0.29f)), ("FiveM/player_zero^jbib_001_u.ydd", Model(0.3f)));
    Mod("Retexture for MP Male.zip", ("berd_diff_000_a_uni.ytd", Tex(Colours.Brown)));

    var o = (Model(0.31f), Tex(Colours.Orange));
    var oiv = Archived.Zip(("content/s.ydd", o.Item1), ("content/t.ytd", o.Item2), ("assembly.xml", System.Text.Encoding.UTF8.GetBytes(
        $"<package><content><archive path=\"x64v.rpf\" type=\"RPF7\"><add source=\"s.ydd\">models\\cdimages\\streamedpeds_mp.rpf\\{Ped}\\jbib_000_u.ydd</add><add source=\"t.ytd\">models\\cdimages\\streamedpeds_mp.rpf\\{Ped}\\jbib_diff_000_a_uni.ytd</add></archive></content></package>")));
    Mod("Package and FiveM.zip", ("Install.oiv", oiv), ($"FiveM/{Ped}^jbib_000_u.ydd", o.Item1), ($"FiveM/{Ped}^jbib_diff_000_a_uni.ytd", o.Item2));
}

static void Save(string path, byte[] data) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, data); }

static class BlockTextures
{
    static byte[] Block(byte a0, byte a1, ulong alphaIdx, ushort c0, ushort c1, uint idx)
    {
        var b = new byte[16]; b[0] = a0; b[1] = a1;
        for (int i = 0; i < 6; i++) b[2 + i] = (byte)(alphaIdx >> (8 * i));
        b[8] = (byte)c0; b[9] = (byte)(c0 >> 8); b[10] = (byte)c1; b[11] = (byte)(c1 >> 8);
        for (int i = 0; i < 4; i++) b[12 + i] = (byte)(idx >> (8 * i));
        return b;
    }

    static ulong All(int k) { ulong r = 0; for (int p = 0; p < 16; p++) r |= (ulong)k << (3 * p); return r; }

    static CodeWalker.GameFiles.Texture Tex(string name, CodeWalker.GameFiles.TextureFormat f, int w, int h, int levels, byte[] data) => new()
    {
        Name = name, NameHash = CodeWalker.GameFiles.JenkHash.GenHash(name), Depth = 1, Usage = CodeWalker.GameFiles.TextureUsage.DIFFUSE,
        Format = f, Width = (ushort)w, Height = (ushort)h, Levels = (byte)levels, Stride = (ushort)Fixes.Stride(f, w, h), Data = new CodeWalker.GameFiles.TextureData { FullData = data },
    };

    /// <summary>dxt/blocks.ytd: 8 x 8 textures with 2 levels (4 blocks + 1). "opaque": blocks with c0 &gt; c1, c0 &lt; c1,
    /// c0 == c1 and the six-value alpha mode's fixed 255; "dxt3": opaque DXT3; "alpha": one texel uses alpha; "near":
    /// alpha 255 and 254 interpolated (255 or 254 depending on the decoder). Opaque but not stored as whole blocks:
    /// "under" (a third level of 2 x 2), "odd" (12 x 8, its 6 x 4 level).</summary>
    public static void Write(string dir)
    {
        var dxt5 = CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT5; var dxt3 = CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT3;
        byte[] Opaque(ushort c0, ushort c1, uint idx) => Block(255, 255, 0, c0, c1, idx);
        byte[] Join(params byte[][] p) => p.SelectMany(x => x).ToArray();
        var opaque = Join(Opaque(0xF800, 0x001F, 0xE4E4E4E4), Opaque(0x001F, 0xF800, 0x1B1B1B1B), Opaque(0x07E0, 0x07E0, 0xFFFFFFFF),
            Block(0, 10, All(7), 0xC618, 0x4208, 0x9C9C9C9C), Opaque(0x0410, 0x841F, 0x2D2D2D2D));
        var alpha = (byte[])opaque.Clone(); var one = Block(0, 10, All(7) & ~7UL | 6UL, 0xC618, 0x4208, 0x9C9C9C9C); Array.Copy(one, 0, alpha, 48, 16);
        var near = (byte[])opaque.Clone(); var nb = Block(255, 254, All(2), 0xC618, 0x4208, 0x9C9C9C9C); Array.Copy(nb, 0, near, 48, 16);
        var three = (byte[])opaque.Clone(); for (int b = 0; b < 5; b++) for (int i = 0; i < 8; i++) three[b * 16 + i] = 0xFF;
        var y = new CodeWalker.GameFiles.YtdFile { TextureDict = new CodeWalker.GameFiles.TextureDictionary() };
        var under = Join(opaque, Opaque(0xF800, 0x001F, 0xE4E4E4E4));
        var odd = Join(Enumerable.Range(0, 8).Select(i => Opaque((ushort)(0xF800 - i), 0x001F, 0xE4E4E4E4)).ToArray());
        y.TextureDict.BuildFromTextureList(new List<CodeWalker.GameFiles.Texture> { Tex("opaque", dxt5, 8, 8, 2, opaque), Tex("dxt3", dxt3, 8, 8, 2, three), Tex("alpha", dxt5, 8, 8, 2, alpha), Tex("near", dxt5, 8, 8, 2, near),
            Tex("under", dxt5, 8, 8, 3, under), Tex("odd", dxt5, 12, 8, 2, odd) });
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "blocks.ytd"), y.Save());
    }

    static CodeWalker.GameFiles.Texture[] Textures(string path)
    {
        var (d, e) = Studio.ReadResource(path);
        if (path.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
        {
            var m = new CodeWalker.GameFiles.YddFile(); m.Load(d, e);
            return (m.Drawables ?? Array.Empty<CodeWalker.GameFiles.Drawable>()).SelectMany(x => x?.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<CodeWalker.GameFiles.Texture>()).ToArray();
        }
        var y = new CodeWalker.GameFiles.YtdFile(); y.Load(d, e);
        return y.TextureDict?.Textures?.data_items ?? Array.Empty<CodeWalker.GameFiles.Texture>();
    }

    static BCnEncoder.Shared.ColorRgba32[] Level(CodeWalker.GameFiles.Texture t, int l, out int bw)
    {
        int at = 0; for (int i = 0; i < l; i++) at += Fixes.MipBytes(t, i);
        int w = Math.Max(1, t.Width >> l), h = Math.Max(1, t.Height >> l); bw = (w + 3) / 4 * 4; int bh = (h + 3) / 4 * 4;
        var f = t.Format switch { CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT1 => BCnEncoder.Shared.CompressionFormat.Bc1WithAlpha, CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT3 => BCnEncoder.Shared.CompressionFormat.Bc2, _ => BCnEncoder.Shared.CompressionFormat.Bc3 };
        return new BCnEncoder.Decoder.BcDecoder().DecodeRaw(t.Data.FullData[at..(at + Fixes.MipBytes(t, l))], bw, bh, f);
    }

    /// <summary>dxtgate &lt;list.txt&gt; &lt;temp&gt;: every listed .ytd / .ydd copied to temp, given the "balanced" texture
    /// settings there, read back and compared with the original (as dxtcompare), one JSON line per file in
    /// temp/gate.jsonl. Each DXT5 / DXT3 texture that stayed carries the reason Dxt1 gives for it.</summary>
    public static void Gate(string list, string temp)
    {
        Directory.CreateDirectory(temp);
        using var w = new StreamWriter(Path.Combine(temp, "gate.jsonl"));
        Parallel.ForEach(File.ReadAllLines(list).Where(l => l.Length > 0), new ParallelOptions { MaxDegreeOfParallelism = 6 }, f =>
        {
            var copy = Path.Combine(temp, Guid.NewGuid().ToString("N") + Path.GetExtension(f));
            string kept = null; var rows = new List<object>();
            try
            {
                File.Copy(f, copy);
                try { Fixes.Textures(copy, new Fixes.TextureSettings(0, "balanced", true)); }
                catch (Fixes.KeepException e) { kept = e.Message; }
                var after = Textures(copy).GroupBy(t => t.Name ?? "").ToDictionary(g => g.Key, g => g.ToList());
                var seenName = new Dictionary<string, int>();
                foreach (var o in Textures(f))
                {
                    int nth = seenName[o.Name ?? ""] = seenName.GetValueOrDefault(o.Name ?? "") + 1;
                    if (o.Format is not (CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT5 or CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT3)) continue;
                    var n = after.GetValueOrDefault(o.Name ?? "")?.ElementAtOrDefault(nth - 1);
                    bool converted = n?.Format == CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT1;
                    int diff = 0, added = 0;
                    if (converted)
                    {
                        added = n.Levels - o.Levels;
                        if (n.Width != o.Width || n.Height != o.Height) diff = -1;
                        else for (int l = 0; l < Math.Min(o.Levels, n.Levels); l++)
                        {
                            var a = Level(o, l, out int bw); var c = Level(n, l, out _);
                            int lw = Math.Max(1, o.Width >> l), lh = Math.Max(1, o.Height >> l);
                            for (int y = 0; y < lh; y++) for (int x = 0; x < lw; x++)
                            { var p = a[y * bw + x]; var q = c[y * bw + x]; if (p.r != q.r || p.g != q.g || p.b != q.b || p.a != q.a) diff++; }
                        }
                    }
                    string why = null;
                    if (!converted) why = Fixes.Protected.IsMatch(o.Name ?? "") ? "protected name" : Dxt1.From(o, 0, out _, out var r) == null ? r : kept != null ? "the whole file was kept" : "normal map or block sides";
                    rows.Add(new { name = o.Name, from = o.Format.ToString(), w = (int)o.Width, h = (int)o.Height, levels = (int)o.Levels, converted, diff, added, why, bytesBefore = o.Data.FullData.Length, bytesAfter = converted ? n.Data.FullData.Length : o.Data.FullData.Length });
                }
            }
            catch (Exception e) { kept = "error: " + e.Message; }
            finally { File.Delete(copy); }
            var line = System.Text.Json.JsonSerializer.Serialize(new { file = f, kept, textures = rows });
            lock (w) w.WriteLine(line);
        });
    }

    /// <summary>dxtcompare &lt;before&gt; &lt;after&gt;: one JSON line per texture that went from DXT5 / DXT3 to DXT1, with
    /// every level decoded from both files and compared texel by texel, plus one line per texture that stayed.</summary>
    public static void Compare(string before, string after)
    {
        var old = Textures(before).ToDictionary(t => t.Name ?? "");
        foreach (var n in Textures(after))
        {
            if (!old.TryGetValue(n.Name ?? "", out var o)) continue;
            bool converted = o.Format is CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT5 or CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT3 && n.Format == CodeWalker.GameFiles.TextureFormat.D3DFMT_DXT1;
            int diff = 0, texels = 0;
            if (converted)
            {
                if (n.Levels > o.Levels || n.Width != o.Width || n.Height != o.Height) diff = -1;
                else for (int l = 0; l < n.Levels; l++)
                {
                    var a = Level(o, l, out int bw); var c = Level(n, l, out _);
                    int w = Math.Max(1, o.Width >> l), h = Math.Max(1, o.Height >> l);
                    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    {
                        var p = a[y * bw + x]; var q = c[y * bw + x]; texels++;
                        if (p.r != q.r || p.g != q.g || p.b != q.b || p.a != q.a) diff++;
                    }
                }
            }
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { name = n.Name, from = o.Format.ToString(), to = n.Format.ToString(), converted, levels = (int)n.Levels, texels, diff, bytesBefore = o.Data.FullData.Length, bytesAfter = n.Data.FullData.Length }));
        }
    }
}

static class Archived
{
    public static byte[] Zip(params (string name, byte[] data)[] files)
    {
        var s = new MemoryStream();
        using (var z = new System.IO.Compression.ZipArchive(s, System.IO.Compression.ZipArchiveMode.Create, true))
            foreach (var (name, data) in files) using (var e = z.CreateEntry(name).Open()) e.Write(data);
        return s.ToArray();
    }

    public static byte[] ZipLocked(params (string name, byte[] data)[] files)
    {
        var b = Zip(files);
        for (int i = 0; i < b.Length - 12; i++)
            if (b[i] == 'P' && b[i + 1] == 'K') { if (b[i + 2] == 3 && b[i + 3] == 4) b[i + 6] |= 1; else if (b[i + 2] == 1 && b[i + 3] == 2) b[i + 8] |= 1; }
        return b;
    }

    public static byte[] Seven(params (string name, byte[] data)[] files)
    {
        var s = new MemoryStream();
        using (var w = new SharpCompress.Writers.SevenZip.SevenZipWriter(s, new SharpCompress.Writers.SevenZip.SevenZipWriterOptions { LeaveStreamOpen = true }))
            foreach (var (name, data) in files) w.Write(name, new MemoryStream(data), null);
        return s.ToArray();
    }

    static readonly byte[] RarMark = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 };

    public static byte[] Rar(params (string name, byte[] data)[] files)
    {
        var s = new MemoryStream();
        s.Write(RarMark);
        s.Write(Block(Join(Number(1), Number(0), Number(0))));
        foreach (var (name, data) in files)
        {
            var text = System.Text.Encoding.UTF8.GetBytes(name);
            s.Write(Block(Join(Number(2), Number(2), Number(data.Length), Number(4), Number(data.Length), Number(0x20), BitConverter.GetBytes(Crc(data)), Number(0), Number(0), Number(text.Length), text)));
            s.Write(data);
        }
        s.Write(Block(Join(Number(5), Number(0), Number(0))));
        return s.ToArray();
    }

    public static byte[] RarLocked() => Join(RarMark, Block(Join(Number(4), Number(0), Number(0), Number(0), new byte[] { 15 }, new byte[16])), Enumerable.Range(0, 160).Select(i => (byte)(i * 37)).ToArray());

    static byte[] Join(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
    static byte[] Block(byte[] header) { var body = Join(Number(header.Length), header); return Join(BitConverter.GetBytes(Crc(body)), body); }
    static byte[] Number(long n) { var l = new List<byte>(); do { l.Add((byte)((n & 0x7F) | (n > 0x7F ? 0x80 : 0))); n >>= 7; } while (n > 0); return l.ToArray(); }
    static uint Crc(byte[] data) { uint c = ~0u; foreach (var b in data) { c ^= b; for (int k = 0; k < 8; k++) c = (c >> 1) ^ (0xEDB88320u & (uint)-(int)(c & 1)); } return ~c; }
}

static class Colours
{
    static byte[] Fill(byte r, byte g, byte b) { var p = new byte[16 * 16 * 4]; for (int i = 0; i < p.Length; i += 4) { p[i] = b; p[i + 1] = g; p[i + 2] = r; p[i + 3] = 255; } return p; }
    public static readonly byte[] Skin = Fill(224, 172, 140), Red = Fill(200, 20, 25), Black = Fill(20, 20, 22), Blue = Fill(25, 50, 190), Green = Fill(30, 140, 50), White = Fill(245, 245, 245), Orange = Fill(240, 130, 20),
        Brown = Fill(100, 60, 30), Grey = Fill(128, 128, 128), Yellow = Fill(240, 220, 40), Purple = Fill(120, 40, 170), Pink = Fill(245, 150, 190);
}

sealed class Collection(string name, char gender, string stream)
{
    readonly List<YmtPiece> pieces = new();
    readonly List<(string comp, int index, int at, float value)> expressions = new();
    public string Name => name;
    public string Creature = "";
    public string Ped => gender == 'm' ? "mp_m_freemode_01" : "mp_f_freemode_01";

    public void Add(string comp, Shape shape, string texture, params byte[][] colours)
    {
        bool prop = comp.StartsWith("p_"); int n = pieces.Count(p => p.Comp == comp);
        string stem = Path.Combine(stream, $"{Ped}{(prop ? "_p" : "")}_{name}^{comp}");
        File.WriteAllBytes($"{stem}_{n:000}{(prop ? "" : "_u")}.ydd", shape?.Ydd($"{comp}_{n:000}", texture) ?? new byte[] { 1, 2, 3, 4 });
        for (int c = 0; c < colours.Length; c++) File.WriteAllBytes($"{stem}_diff_{n:000}_{(char)('a' + c)}{(prop ? "" : "_uni")}.ytd", PedModel.Ytd(texture, colours[c], 16, 16));
        pieces.Add(new YmtPiece(comp, 'u', Enumerable.Repeat("uni", colours.Length).ToList()));
    }

    public void List(string comp) => pieces.Add(new YmtPiece(comp, 'u', new() { "uni" }));

    public void Expression(string comp, int index, int at, float value) => expressions.Add((comp, index, at, value));

    public void Write()
    {
        var data = YmtAdd.Build(name, pieces);
        if (expressions.Count > 0)
        {
            var ymt = new CodeWalker.GameFiles.YmtFile(); ymt.Load(data);
            var doc = new System.Xml.XmlDocument(); doc.LoadXml(CodeWalker.GameFiles.MetaXml.GetXml(ymt, out _));
            foreach (var (comp, index, at, value) in expressions)
            {
                bool prop = comp.StartsWith("p_");
                var item = prop
                    ? doc.SelectSingleNode($"//aPropMetaData/Item[anchorId/@value='{Packs.AnchorOfProp.Keys.ToList().IndexOf(comp)}' and propId/@value='{index}']/expressionMods")
                    : doc.SelectSingleNode($"//compInfos/Item[pedXml_compIdx/@value='{Array.IndexOf(Packs.CompPrefix, comp)}' and pedXml_drawblIdx/@value='{index}']/pedXml_expressionMods");
                var mods = item.InnerText.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                mods[at] = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                item.InnerText = string.Join(" ", mods);
            }
            data = CodeWalker.GameFiles.XmlMeta.GetData(doc, CodeWalker.GameFiles.MetaFormat.RSC, "");
        }
        File.WriteAllBytes(Path.Combine(stream, $"{Ped}_{name}.ymt"), data);
    }

    public static void Resource(string dir, params Collection[] colls)
    {
        foreach (var c in colls)
            File.WriteAllText(Path.Combine(dir, $"{c.Ped}_{c.Name}.meta"),
                $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<ShopPedApparel><pedName>{c.Ped}</pedName><dlcName>{c.Name}</dlcName><fullDlcName>{c.Ped}_{c.Name}</fullDlcName><eCharacter>SCR_CHAR_MULTIPLAYER</eCharacter><creatureMetaData>{c.Creature}</creatureMetaData><pedOutfits /><pedComponents /><pedProps /></ShopPedApparel>\n");
        File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta5'\n" + string.Concat(colls.Select(c => $"data_file 'SHOP_PED_APPAREL_META_FILE' '{c.Ped}_{c.Name}.meta'\n")));
    }
}

sealed class Shape
{
    public readonly List<PedVertex> V = new(); public readonly List<int> T = new();

    public byte[] Ydd(string name, string texture) => PedModel.Ydd(name, texture, V, T);

    public Shape Tube(Vector3 from, Vector3 to, float radius, byte bone, int rings = 6, int sides = 16, Func<double, bool> only = null)
    {
        int first = V.Count;
        for (int r = 0; r <= rings; r++)
            for (int s = 0; s <= sides; s++)
            {
                double a = 2 * Math.PI * s / sides; var n = new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0);
                V.Add(new PedVertex { P = Vector3.Lerp(from, to, (float)r / rings) + n * radius, N = n, Uv = new Vector2((float)s / sides, (float)r / rings), Bone = bone });
            }
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                if (only != null && !only(2 * Math.PI * (s + 0.5) / sides)) continue;
                int a = first + r * (sides + 1) + s, b = a + sides + 1;
                T.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        return this;
    }
}

static class Shapes
{
    static readonly Vector3 HipL = new(0.0961f, 0.0073f, -0.0922f), KneeL = new(0.1274f, 0.0242f, -0.4972f), AnkleL = new(0.1585f, 0.0587f, -0.9075f);
    static Vector3 Mirror(Vector3 v) => new(-v.X, v.Y, v.Z);
    static Vector3 Z(float z) => new(0, 0, z);

    static Shape Hips(float grow) => new Shape().Tube(Z(-0.16f), Z(0.06f), 0.17f + grow, 0);
    static Shape Thighs(Shape s, float grow, float share) => s.Tube(HipL, Vector3.Lerp(HipL, KneeL, share), 0.09f + grow, 2).Tube(Mirror(HipL), Mirror(Vector3.Lerp(HipL, KneeL, share)), 0.09f + grow, 14);

    public static Shape Shorts(float grow = 0) => Thighs(Hips(grow), grow, 0.85f);
    public static Shape Trousers() => Thighs(Hips(0), 0, 1).Tube(KneeL, AnkleL, 0.08f, 3).Tube(Mirror(KneeL), Mirror(AnkleL), 0.08f, 15);
    public static Shape Legs() => Thighs(new Shape(), -0.01f, 1).Tube(KneeL, AnkleL, 0.07f, 3).Tube(Mirror(KneeL), Mirror(AnkleL), 0.07f, 15);
    public static Shape TankTop(float grow = 0) => new Shape().Tube(Z(0), Z(0.55f), 0.17f + grow, 36);
    public static Shape Vest(float grow = 0) => new Shape().Tube(Z(-0.05f), Z(0.6f), 0.2f + grow, 36).Tube(Z(-0.05f), Z(0.6f), 0.19f + grow, 36);
    public static Shape Shirt(float grow) => TankTop(grow).Tube(new Vector3(0.22f, 0, 0.2f), new Vector3(0.2f, 0, 0.5f), 0.06f, 40).Tube(new Vector3(-0.22f, 0, 0.2f), new Vector3(-0.2f, 0, 0.5f), 0.06f, 69);
    public static Shape Hoodie() => Shirt(0).Tube(new Vector3(0.22f, 0, -0.1f), new Vector3(0.22f, 0, 0.2f), 0.06f, 41).Tube(new Vector3(-0.22f, 0, -0.1f), new Vector3(-0.22f, 0, 0.2f), 0.06f, 70).Tube(Z(0.6f), Z(0.85f), 0.14f, 98);
    public static Shape OpenVest() => new Shape().Tube(Z(-0.05f), Z(0.55f), 0.18f, 36, only: a => Math.Sin(a) > -0.8);
    public static Shape Torso(int rings, float grow = 0, Func<double, bool> only = null) => new Shape().Tube(Z(0), Z(0.55f), 0.17f + grow, 36, rings, only: only).Tube(new Vector3(0.22f, 0, -0.1f), new Vector3(0.22f, 0, 0.1f), 0.05f, 42).Tube(new Vector3(-0.22f, 0, -0.1f), new Vector3(-0.22f, 0, 0.1f), 0.05f, 71);
    public static Shape Stiff(float tall) => new Shape().Tube(Z(0), Z(tall), 0.17f, 0);
    public static Shape Crop() => new Shape().Tube(Z(0.2f), Z(0.5f), 0.17f, 36);
    public static Shape Coat(float grow = 0) => Shirt(grow).Tube(Z(-0.6f), Z(0), 0.2f + grow, 2);
    public static Shape Hat(float grow = 0) => new Shape().Tube(new Vector3(0.1f, 0, 0), new Vector3(0.2f, 0, 0), 0.11f + grow, 98, 2);
    public static Shape Placeholder()
    {
        var s = new Shape();
        foreach (var (x, z) in new[] { (0f, 0.43f), (0.01f, 0.43f), (0f, 0.44f), (0.01f, 0.44f) }) s.V.Add(new PedVertex { P = new Vector3(x, 0, z), N = Vector3.UnitY, Bone = 36 });
        s.T.AddRange(new[] { 0, 1, 2, 1, 3, 2 });
        return s;
    }
}
