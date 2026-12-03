using System.Xml;
using CodeWalker.GameFiles;

namespace ArmFit.Pipe
{
    public enum FileState { Ready, Enhanced, Escrow, Broken }

    public static class Legacy
    {
        const uint Escrow = 0x50415846;   // "FXAP"
        const int EnhancedModel = 159, EnhancedTextures = 5;

        static readonly string[] XmlEndings = { ".ydd.xml", ".ytd.xml", ".ymt.xml", ".ymt.pso.xml", ".ymt.rbf.xml" };
        static bool namesKnown;

        public static FileState State(string file)
        {
            var h = new byte[16];
            using (var s = File.OpenRead(file)) if (s.ReadAtLeast(h, 16, false) < 16) return FileState.Broken;
            if (BitConverter.ToUInt32(h, 0) == Escrow) return FileState.Escrow;
            if (!Rsc.IsRsc7(h)) return FileState.Broken;
            return Rsc.Version(h) == (file.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) ? EnhancedTextures : EnhancedModel) ? FileState.Enhanced : FileState.Ready;
        }

        public static string XmlName(string file)
        {
            var end = XmlEndings.FirstOrDefault(e => file.EndsWith(e, StringComparison.OrdinalIgnoreCase));
            if (end == null) return null;
            var name = Path.GetFileName(file);
            return name[..^end.Length] + end[..4];
        }

        public static byte[] FromXml(string file) =>
            Binary(Read(file), XmlName(file), Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(XmlName(file))), file);

        static XmlDocument Read(string file)
        {
            var doc = new XmlDocument { XmlResolver = null };
            using var r = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            doc.Load(r);
            return doc;
        }

        static byte[] Binary(XmlDocument doc, string name, string textures, string xmlFile)
        {
            try { return XmlMeta.GetData(doc, XmlMeta.GetXMLFormat(Path.GetFileName(xmlFile).ToLowerInvariant(), out _), textures) ?? throw new Exception($"it holds no {Path.GetExtension(name)[1..]} data"); }
            catch (Exception e) when (e.Message.StartsWith("Texture file not found")) { throw new Exception($"its picture {Path.GetFileName(e.Message.Split('\n')[^1].Trim())} is missing"); }
            catch (Exception e) when (e.Message.StartsWith("Texture file format")) { throw new Exception($"its picture {Path.GetFileName(e.Message.Split('\n')[^1].Trim())} cannot be read"); }
        }

        public static byte[] FromEnhanced(string file, string work)
        {
            Names();
            var dir = Directory.CreateDirectory(Path.Combine(work, Path.GetRandomFileName())).FullName;
            bool model = file.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase);
            try
            {
                string xml;
                RpfManager.IsGen9 = true;
                try { xml = model ? ModelXml(File.ReadAllBytes(file), dir) : TextureXml(File.ReadAllBytes(file), dir); }
                finally { RpfManager.IsGen9 = false; }
                var doc = new XmlDocument(); doc.LoadXml(xml);
                return Binary(doc, Path.GetFileName(file), dir, Path.GetFileName(file) + ".xml");
            }
            finally { Directory.Delete(dir, true); }
        }

        static string ModelXml(byte[] data, string dir)
        {
            var y = new YddFile(); y.Load(data);
            foreach (var s in (y.Drawables ?? Array.Empty<Drawable>()).SelectMany(d => d?.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>())) KeepLegacySettings(s);
            return YddXml.GetXml(y, dir);
        }

        static string TextureXml(byte[] data, string dir)
        {
            var y = new YtdFile(); y.Load(data);
            return YtdXml.GetXml(y, dir);
        }

        static void KeepLegacySettings(ShaderFX shader)
        {
            if (!GameFileCache.ShadersGen9ConversionData.TryGetValue(shader.Name, out var known)) throw new Exception($"its shader {shader.Name} is not known");
            var list = shader.ParametersList; var legacy = known.ParamsMapLegacyToGen9.Keys.Select(k => (uint)k).ToHashSet();
            var keep = Enumerable.Range(0, list.Hashes.Length).Where(i => legacy.Contains((uint)list.Hashes[i])).ToArray();
            list.Parameters = keep.Select(i => list.Parameters[i]).ToArray();
            list.Hashes = keep.Select(i => list.Hashes[i]).ToArray();
            list.Count = keep.Length;
        }

        static void Names()
        {
            if (namesKnown) return;
            GameFileCache.EnsureShadersGen9ConversionData();
            var doc = new XmlDocument(); doc.Load(Path.Combine(Path.GetDirectoryName(typeof(GameFileCache).Assembly.Location), "ShadersGen9Conversion.xml"));
            foreach (XmlNode n in doc.SelectNodes("//Item/Name"))
            {
                var name = n.InnerText.ToLowerInvariant();
                JenkIndex.Ensure(name); JenkIndex.Ensure(name + ".sps");
            }
            namesKnown = true;
        }
    }
}
