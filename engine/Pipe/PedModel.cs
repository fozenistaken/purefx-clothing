using System.Globalization;
using System.Text;
using System.Xml;
using CodeWalker.GameFiles;
using SharpDX;

namespace ArmFit.Pipe
{
    public struct PedVertex
    {
        public Vector3 P, N;
        public Vector2 Uv;
        public byte Bone;
    }

    public static class PedModel
    {
        public static byte[] Ydd(string name, string diffuse, IReadOnlyList<PedVertex> vertices, IReadOnlyList<int> indices)
        {
            var min = new Vector3(float.MaxValue); var max = new Vector3(float.MinValue);
            foreach (var v in vertices) { min = Vector3.Min(min, v.P); max = Vector3.Max(max, v.P); }
            var centre = (min + max) * 0.5f; var sb = new StringBuilder();
            foreach (var v in vertices)
                sb.Append($"{F(v.P.X)} {F(v.P.Y)} {F(v.P.Z)} 255 0 0 0 {v.Bone} 0 0 0 {F(v.N.X)} {F(v.N.Y)} {F(v.N.Z)} 255 128 0 255 {F(v.Uv.X)} {F(v.Uv.Y)} 1 0 0 1\n");
            string box = $"x=\"{F(min.X)}\" y=\"{F(min.Y)}\" z=\"{F(min.Z)}\"", top = $"x=\"{F(max.X)}\" y=\"{F(max.Y)}\" z=\"{F(max.Z)}\"";
            var doc = new XmlDocument();
            doc.LoadXml($@"<DrawableDictionary><Item>
<Name>{name}</Name>
<BoundingSphereCenter x=""{F(centre.X)}"" y=""{F(centre.Y)}"" z=""{F(centre.Z)}"" /><BoundingSphereRadius value=""{F((max - min).Length() / 2)}"" />
<BoundingBoxMin {box} /><BoundingBoxMax {top} />
<LodDistHigh value=""9998"" /><LodDistMed value=""9998"" /><LodDistLow value=""9998"" /><LodDistVlow value=""9998"" />
<FlagsHigh value=""1"" /><FlagsMed value=""0"" /><FlagsLow value=""0"" /><FlagsVlow value=""0"" />
<ShaderGroup><Shaders><Item><Name>ped</Name><FileName>ped.sps</FileName><RenderBucket value=""0"" /><Parameters>
<Item name=""DiffuseSampler"" type=""Texture""><Name>{diffuse}</Name></Item>
<Item name=""specularIntensityMult"" type=""Vector"" x=""0"" y=""0"" z=""0"" w=""0"" />
<Item name=""bumpiness"" type=""Vector"" x=""1"" y=""0"" z=""0"" w=""0"" />
</Parameters></Item></Shaders></ShaderGroup>
<DrawableModelsHigh><Item><RenderMask value=""255"" /><Flags value=""1"" /><HasSkin value=""1"" /><BoneIndex value=""0"" /><Unknown1 value=""128"" /><Geometries><Item>
<ShaderIndex value=""0"" /><BoundingBoxMin {box} w=""0"" /><BoundingBoxMax {top} w=""0"" />
<BoneIDs>{string.Join(", ", Enumerable.Range(0, 128))}</BoneIDs>
<VertexBuffer><Flags value=""0"" /><Layout type=""GTAV1""><Position /><BlendWeights /><BlendIndices /><Normal /><Colour0 /><TexCoord0 /><Tangent /></Layout><Data>
{sb}</Data></VertexBuffer>
<IndexBuffer><Data>{string.Join(" ", indices)}</Data></IndexBuffer>
</Item></Geometries></Item></DrawableModelsHigh>
</Item></DrawableDictionary>");
            return XmlYdd.GetYdd(doc, "").Save();
        }

        public static byte[] Ytd(string texture, byte[] bgra, int w, int h)
        {
            var t = new Texture { Name = texture, NameHash = JenkHash.GenHash(texture.ToLowerInvariant()), Depth = 1, Usage = TextureUsage.DIFFUSE, Data = new TextureData() };
            Fixes.Replace(t, bgra, w, h, TextureFormat.D3DFMT_A8R8G8B8);
            var y = new YtdFile { TextureDict = new TextureDictionary() };
            y.TextureDict.BuildFromTextureList(new List<Texture> { t });
            return y.Save();
        }

        static string F(float f) => f.ToString("R", CultureInfo.InvariantCulture);
    }
}
