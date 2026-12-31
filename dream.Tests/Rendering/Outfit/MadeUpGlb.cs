using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Dream.Rendering.Contracts;
using Dream.Rendering.Outfit;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using Image = SixLabors.ImageSharp.Image;

namespace Dream.Tests.Rendering.Outfit;

// An actor asset made up in memory: two triangles of the wanted kind, which a test may change before it is
// written. Accessor i lies in buffer view i; the images follow in views of their own.
internal sealed class MadeUpGlb
{
    public const int Float = 5126, UByte = 5121, UShort = 5123, UInt = 5125;

    // In another order than HumanJoints, so a reader that keeps the file's numbers is found out.
    public static readonly string[] Joints = [HumanJoints.Spine2, HumanJoints.Spine1, HumanJoints.Pelvis];

    private readonly List<byte[]> _views = [];

    private MadeUpGlb()
    {
    }

    public JsonObject Doc { get; } = [];

    /// <summary>Runs on the finished document, after the buffer and its views were listed.</summary>
    public Action<JsonObject>? Finish { get; set; }

    public JsonObject Marker => Doc["asset"]!["extras"]!["dreamActor"]!.AsObject();

    public JsonObject Primitive => Doc["meshes"]![0]!["primitives"]![0]!.AsObject();

    public JsonObject Material => Doc["materials"]![0]!.AsObject();

    public JsonObject MeshNode => Doc["nodes"]!.AsArray().Select(node => node!.AsObject()).Single(node => node.ContainsKey("mesh"));

    public static MadeUpGlb Of(string kind)
    {
        bool skinned = kind is "body" or "worn";
        var glb = new MadeUpGlb();
        var attributes = new JsonObject();
        var accessors = new JsonArray();
        var nodes = new JsonArray();
        var meshNode = new JsonObject { ["name"] = "made-up", ["mesh"] = 0 };
        glb.Doc["accessors"] = accessors;
        attributes["POSITION"] = glb.Add(Bytes(0f, 0f, 0f, 1f, 0f, 0f, 1f, 1f, 0f, 0f, 1f, .5f), Float, "VEC3", 4);
        attributes["NORMAL"] = glb.Add(Bytes(0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f), Float, "VEC3", 4);
        attributes["TEXCOORD_0"] = glb.Add(Bytes(0f, 0f, 1f, 0f, 1f, .75f, 0f, 1f), Float, "VEC2", 4);
        JsonArray? skins = null;
        if (skinned)
        {
            // Vertex 3 names a joint outside the skin, without weight.
            attributes["JOINTS_0"] = glb.Add([0, 0, 0, 0, 1, 0, 0, 0, 2, 1, 0, 0, 0, 2, 0, 9], UByte, "VEC4", 4);
            attributes["WEIGHTS_0"] = glb.Add(
                Bytes(1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, .75f, .25f, 0f, 0f, .5f, .5f, 0f, 0f), Float, "VEC4", 4);
            var inverse = new List<float>();
            foreach (string joint in Joints)
            {
                var at = HumanJoints.RestPositions[HumanJoints.IndexOf(joint)];
                inverse.AddRange([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -at.X, -at.Y, -at.Z, 1]);
                nodes.Add(new JsonObject { ["name"] = joint });
            }

            int matrices = glb.Add(Bytes([.. inverse]), Float, "MAT4", Joints.Length);
            skins = [new JsonObject { ["joints"] = new JsonArray(0, 1, 2), ["inverseBindMatrices"] = matrices }];
            meshNode["skin"] = 0;
        }

        int indices = glb.Add(Shorts(0, 1, 2, 0, 2, 3), UShort, "SCALAR", 6);
        nodes.Add(meshNode);
        var primitive = new JsonObject { ["attributes"] = attributes, ["indices"] = indices, ["mode"] = 4, ["material"] = 0 };
        if (kind == "body")
        {
            primitive["extras"] = new JsonObject
            {
                ["dreamRegions"] = new JsonArray(new JsonArray("chest", 0, 3), new JsonArray("belly", 3, 3)),
            };
        }

        glb.Doc["asset"] = new JsonObject
        {
            ["version"] = "2.0",
            ["extras"] = new JsonObject { ["dreamActor"] = new JsonObject { ["version"] = 1, ["kind"] = kind, ["rig"] = 1 } },
        };
        glb.Doc["scene"] = 0;
        glb.Doc["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(Enumerable.Range(0, nodes.Count).Select(i => (JsonNode)i).ToArray()) });
        glb.Doc["nodes"] = nodes;
        if (skins is not null)
        {
            glb.Doc["skins"] = skins;
        }

        glb.Doc["meshes"] = new JsonArray(new JsonObject { ["primitives"] = new JsonArray(primitive) });
        glb.Doc["materials"] = new JsonArray(new JsonObject
        {
            ["pbrMetallicRoughness"] = new JsonObject
            {
                ["baseColorTexture"] = new JsonObject { ["index"] = 0 },
                ["metallicRoughnessTexture"] = new JsonObject { ["index"] = 1 },
            },
            ["occlusionTexture"] = new JsonObject { ["index"] = 1 },
        });
        glb.Doc["textures"] = new JsonArray();
        glb.Doc["images"] = new JsonArray();
        glb.AddTexture(Png(4, new Rgba32(10, 20, 30, 255)));
        glb.AddTexture(Png(2, new Rgba32(255, 90, 40, 7)));
        return glb;
    }

    public static byte[] Bytes(params float[] values)
    {
        var bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(4 * i), values[i]);
        }

        return bytes;
    }

    public static byte[] Shorts(params ushort[] values)
    {
        var bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2 * i), values[i]);
        }

        return bytes;
    }

    /// <summary>A PNG whose top row is <paramref name="colour"/> and whose other rows are black.</summary>
    public static byte[] Png(int size, Rgba32 colour, PngColorType type = PngColorType.RgbWithAlpha,
        PngBitDepth depth = PngBitDepth.Bit8, int? height = null)
    {
        using var image = new Image<Rgba32>(size, height ?? size, new Rgba32(0, 0, 0, colour.A));
        for (int x = 0; x < size; x++)
        {
            image[x, 0] = colour;
        }

        using var stream = new MemoryStream();
        image.Save(stream, new PngEncoder { ColorType = type, BitDepth = depth });
        return stream.ToArray();
    }

    public int Add(byte[] data, int componentType, string type, int count)
    {
        _views.Add(data);
        Doc["accessors"]!.AsArray().Add(new JsonObject
        {
            ["bufferView"] = _views.Count - 1,
            ["componentType"] = componentType,
            ["type"] = type,
            ["count"] = count,
        });
        return Doc["accessors"]!.AsArray().Count - 1;
    }

    public int AccessorOf(string attribute) =>
        (attribute == "indices" ? Primitive["indices"] : Primitive["attributes"]![attribute])!.GetValue<int>();

    /// <summary>Puts other data behind an attribute or the indices.</summary>
    public MadeUpGlb Set(string attribute, byte[] data, int componentType, string type, int count, bool normalized = false)
    {
        int number = AccessorOf(attribute);
        JsonObject accessor = Doc["accessors"]![number]!.AsObject();
        _views[accessor["bufferView"]!.GetValue<int>()] = data;
        accessor["componentType"] = componentType;
        accessor["type"] = type;
        accessor["count"] = count;
        accessor["normalized"] = normalized;
        return this;
    }

    public MadeUpGlb SetInverseBind(int element, float value)
    {
        int number = Doc["skins"]![0]!["inverseBindMatrices"]!.GetValue<int>();
        byte[] data = _views[Doc["accessors"]![number]!["bufferView"]!.GetValue<int>()];
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4 * element), value);
        return this;
    }

    public void AddTexture(byte[] png)
    {
        _views.Add(png);
        JsonArray images = Doc["images"]!.AsArray();
        images.Add(new JsonObject { ["bufferView"] = _views.Count - 1, ["mimeType"] = "image/png" });
        Doc["textures"]!.AsArray().Add(new JsonObject { ["source"] = images.Count - 1 });
    }

    public MadeUpGlb SetImage(int image, byte[] png)
    {
        _views[Doc["images"]![image]!["bufferView"]!.GetValue<int>()] = png;
        return this;
    }

    public MadeUpGlb Change(Action<MadeUpGlb> change)
    {
        change(this);
        return this;
    }

    public byte[] File()
    {
        var binary = new MemoryStream();
        var views = new JsonArray();
        foreach (byte[] view in _views)
        {
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = (int)binary.Length, ["byteLength"] = view.Length });
            binary.Write(view);
            binary.Write(new byte[(4 - view.Length % 4) % 4]);
        }

        JsonObject doc = Doc.DeepClone().AsObject();
        doc["bufferViews"] = views;
        doc["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = (int)binary.Length });
        Finish?.Invoke(doc);

        byte[] json = Encoding.UTF8.GetBytes(doc.ToJsonString());
        int padded = (json.Length + 3) / 4 * 4;
        var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write(12 + 8 + padded + 8 + (int)binary.Length);
        writer.Write(padded);
        writer.Write("JSON"u8);
        writer.Write(json);
        writer.Write(Enumerable.Repeat((byte)' ', padded - json.Length).ToArray());
        writer.Write((int)binary.Length);
        writer.Write("BIN\0"u8);
        writer.Write(binary.ToArray());
        writer.Flush();
        return file.ToArray();
    }

    // Bad files: each is a good one with one change, and breaks exactly the rule it is listed under.
    public static readonly IReadOnlyDictionary<string, (ActorAssetRule Rule, Func<byte[]> File)> Bad = BadFiles();

    private static Dictionary<string, (ActorAssetRule, Func<byte[]>)> BadFiles()
    {
        var bad = new Dictionary<string, (ActorAssetRule, Func<byte[]>)>();
        void Raw(ActorAssetRule rule, string name, Func<byte[]> file) => bad.Add(name, (rule, file));
        void Case(ActorAssetRule rule, string name, string kind, Action<MadeUpGlb> change) =>
            Raw(rule, name, () => Of(kind).Change(change).File());

        Raw(ActorAssetRule.Unreadable, "cut short", () => Of("body").File()[..^8]);
        Raw(ActorAssetRule.Unreadable, "not a GLB", () => Encoding.UTF8.GetBytes("this is not a model at all"));
        Raw(ActorAssetRule.Unreadable, "empty", () => []);
        Case(ActorAssetRule.Unreadable, "two scenes", "held", g => g.Doc["scenes"]!.AsArray().Add(new JsonObject()));
        Case(ActorAssetRule.Unreadable, "an animation", "body", g => g.Doc["animations"] = new JsonArray(new JsonObject()));
        Case(ActorAssetRule.Unreadable, "a camera", "held", g => g.Doc["cameras"] = new JsonArray(new JsonObject()));
        Case(ActorAssetRule.Unreadable, "a required extension", "held",
            g => g.Doc["extensionsRequired"] = new JsonArray("KHR_draco_mesh_compression"));
        Case(ActorAssetRule.Unreadable, "a buffer outside the file", "held",
            g => g.Finish = doc => doc["buffers"]![0]!["uri"] = "other.bin");
        Case(ActorAssetRule.Unreadable, "a view past the buffer", "held",
            g => g.Finish = doc => doc["bufferViews"]![0]!["byteLength"] = 1_000_000);
        Case(ActorAssetRule.Unreadable, "an accessor past its view", "held", g => g.Doc["accessors"]![0]!["count"] = 5);
        Case(ActorAssetRule.Unreadable, "a sparse accessor", "held", g => g.Doc["accessors"]![0]!["sparse"] = new JsonObject());
        Case(ActorAssetRule.Unreadable, "no nodes", "held", g => g.Doc.Remove("nodes"));

        Case(ActorAssetRule.Marker, "no marker", "body", g => g.Doc["asset"]!.AsObject().Remove("extras"));
        Case(ActorAssetRule.Marker, "no kind in the marker", "body", g => g.Marker.Remove("kind"));
        Case(ActorAssetRule.Version, "version 2", "body", g => g.Marker["version"] = 2);
        Case(ActorAssetRule.Kind, "unknown kind", "body", g => g.Marker["kind"] = "cape");
        Case(ActorAssetRule.Kind, "held with a skin", "worn", g => g.Marker["kind"] = "held");
        Case(ActorAssetRule.Kind, "worn without a skin", "held", g => g.Marker["kind"] = "worn");
        Case(ActorAssetRule.Kind, "moved mesh node", "held", g => g.MeshNode["translation"] = new JsonArray(0, 1, 0));
        Case(ActorAssetRule.Kind, "mesh node below another", "held", g =>
            g.Doc["nodes"]!.AsArray().Add(new JsonObject { ["children"] = new JsonArray(0) }));
        Case(ActorAssetRule.Kind, "two mesh nodes", "held", g =>
            g.Doc["nodes"]!.AsArray().Add(new JsonObject { ["mesh"] = 0 }));
        Case(ActorAssetRule.RigVersion, "another rig", "drop", g => g.Marker["rig"] = 2);

        Case(ActorAssetRule.Joint, "unknown joint", "worn", g => g.Doc["nodes"]![0]!["name"] = "tail-1");
        Case(ActorAssetRule.Joint, "a joint twice", "worn", g => g.Doc["skins"]![0]!["joints"] = new JsonArray(0, 1, 1));
        Case(ActorAssetRule.InverseBind, "moved bind", "body", g => g.SetInverseBind(13, -1.7f));
        Case(ActorAssetRule.InverseBind, "no bind matrices", "body",
            g => g.Doc["skins"]![0]!.AsObject().Remove("inverseBindMatrices"));

        Case(ActorAssetRule.Attribute, "a tangent", "held", g =>
            g.Primitive["attributes"]!["TANGENT"] = g.AccessorOf("NORMAL"));
        Case(ActorAssetRule.Attribute, "no normal", "held", g => g.Primitive["attributes"]!.AsObject().Remove("NORMAL"));
        Case(ActorAssetRule.Attribute, "no weights", "worn", g => g.Primitive["attributes"]!.AsObject().Remove("WEIGHTS_0"));
        Case(ActorAssetRule.Attribute, "no indices", "held", g => g.Primitive.Remove("indices"));
        Case(ActorAssetRule.Attribute, "byte indices", "held", g => g.Set("indices", [0, 1, 2, 0, 2, 3], UByte, "SCALAR", 6));
        Case(ActorAssetRule.Attribute, "positions of shorts", "held",
            g => g.Set("POSITION", new byte[24], UShort, "VEC3", 4));
        Case(ActorAssetRule.Attribute, "one normal too few", "held",
            g => g.Set("NORMAL", new byte[36], Float, "VEC3", 3));
        Case(ActorAssetRule.Attribute, "weights of bytes that are not normalised", "worn",
            g => g.Set("WEIGHTS_0", new byte[16], UByte, "VEC4", 4));

        Case(ActorAssetRule.Index, "index past the vertices", "held",
            g => g.Set("indices", Shorts(0, 1, 2, 0, 2, 4), UShort, "SCALAR", 6));
        Case(ActorAssetRule.Index, "indices that are no triangles", "held",
            g => g.Set("indices", Shorts(0, 1, 2, 0), UShort, "SCALAR", 4));

        Case(ActorAssetRule.NotFinite, "a position that is no number", "held",
            g => g.Set("POSITION", Bytes(float.NaN, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0), Float, "VEC3", 4));
        Case(ActorAssetRule.NotFinite, "an endless texture coordinate", "held",
            g => g.Set("TEXCOORD_0", Bytes(float.PositiveInfinity, 0, 1, 0, 1, 1, 0, 1), Float, "VEC2", 4));
        Case(ActorAssetRule.NotFinite, "a bind matrix that is no number", "worn", g => g.SetInverseBind(0, float.NaN));

        Case(ActorAssetRule.Weights, "weights that sum to .9", "worn",
            g => g.Set("WEIGHTS_0", Bytes(.9f, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0), Float, "VEC4", 4));
        Case(ActorAssetRule.Weights, "a negative weight", "worn",
            g => g.Set("WEIGHTS_0", Bytes(1.5f, -.5f, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0), Float, "VEC4", 4));
        Case(ActorAssetRule.Weights, "weight on a joint outside the skin", "worn",
            g => g.Set("JOINTS_0", [3, 0, 0, 0, 1, 0, 0, 0, 2, 1, 0, 0, 0, 2, 0, 0], UByte, "VEC4", 4));

        Case(ActorAssetRule.Region, "no regions", "body", g => g.Primitive.Remove("extras"));
        Case(ActorAssetRule.Region, "unknown region", "body", g => g.Regions(("tail", 0, 3), ("belly", 3, 3)));
        Case(ActorAssetRule.Region, "regions out of order", "body", g => g.Regions(("belly", 0, 3), ("chest", 3, 3)));
        Case(ActorAssetRule.Region, "a gap", "body", g => g.Regions(("chest", 0, 3)));
        Case(ActorAssetRule.Region, "an overlap", "body", g => g.Regions(("chest", 0, 6), ("belly", 3, 3)));
        Case(ActorAssetRule.Region, "a cut triangle", "body", g => g.Regions(("chest", 0, 2), ("belly", 2, 4)));
        Case(ActorAssetRule.Region, "regions on a held item", "held", g => g.Primitive["extras"] =
            new JsonObject { ["dreamRegions"] = new JsonArray(new JsonArray("chest", 0, 6)) });

        Case(ActorAssetRule.Primitives, "two draws for a body", "body",
            g => g.Doc["meshes"]![0]!["primitives"]!.AsArray().Add(g.Primitive.DeepClone()));
        Case(ActorAssetRule.Primitives, "three draws", "held", g =>
        {
            JsonArray primitives = g.Doc["meshes"]![0]!["primitives"]!.AsArray();
            primitives.Add(g.Primitive.DeepClone());
            primitives.Add(g.Primitive.DeepClone());
        });
        Case(ActorAssetRule.Primitives, "no draw", "held", g => g.Doc["meshes"]![0]!["primitives"] = new JsonArray());
        Case(ActorAssetRule.Primitives, "a strip", "held", g => g.Primitive["mode"] = 5);
        Case(ActorAssetRule.Primitives, "two materials", "held", g =>
        {
            g.Doc["materials"]!.AsArray().Add(g.Material.DeepClone());
            JsonNode second = g.Primitive.DeepClone();
            second["material"] = 1;
            g.Doc["meshes"]![0]!["primitives"]!.AsArray().Add(second);
        });

        var grey = new Rgba32(100, 100, 100, 255);
        Case(ActorAssetRule.Texture, "no material", "held", g => g.Primitive.Remove("material"));
        Case(ActorAssetRule.Texture, "no base colour", "held",
            g => g.Material["pbrMetallicRoughness"]!.AsObject().Remove("baseColorTexture"));
        Case(ActorAssetRule.Texture, "no surface map", "held",
            g => g.Material["pbrMetallicRoughness"]!.AsObject().Remove("metallicRoughnessTexture"));
        Case(ActorAssetRule.Texture, "surface map not the occlusion map", "held",
            g => g.Material.Remove("occlusionTexture"));
        Case(ActorAssetRule.Texture, "a normal map", "held",
            g => g.Material["normalTexture"] = new JsonObject { ["index"] = 0 });
        Case(ActorAssetRule.Texture, "seen from both sides", "held", g => g.Material["doubleSided"] = true);
        Case(ActorAssetRule.Texture, "blended", "held", g => g.Material["alphaMode"] = "BLEND");
        Case(ActorAssetRule.Texture, "a metal factor", "held",
            g => g.Material["pbrMetallicRoughness"]!["metallicFactor"] = .5);
        Case(ActorAssetRule.Texture, "glow factor without a map", "held",
            g => g.Material["emissiveFactor"] = new JsonArray(1, 1, 1));
        Case(ActorAssetRule.Texture, "other texture coordinates", "held",
            g => g.Material["occlusionTexture"] = new JsonObject { ["index"] = 1, ["texCoord"] = 1 });
        Case(ActorAssetRule.Texture, "not a PNG", "held", g => g.SetImage(0, new byte[64]));
        Case(ActorAssetRule.Texture, "a cut PNG", "held", g => g.SetImage(0, Png(4, grey)[..40]));
        Case(ActorAssetRule.Texture, "not square", "held", g => g.SetImage(0, Png(4, grey, height: 2)));
        Case(ActorAssetRule.Texture, "not a power of two", "held", g => g.SetImage(0, Png(6, grey)));
        Case(ActorAssetRule.Texture, "16 bits", "held",
            g => g.SetImage(0, Png(4, grey, depth: PngBitDepth.Bit16)));
        Case(ActorAssetRule.Texture, "a surface map without trim", "held",
            g => g.SetImage(1, Png(2, grey, PngColorType.Rgb)));
        Case(ActorAssetRule.Texture, "a surface map of a quarter", "held",
            g => g.SetImage(0, Png(8, grey)));
        Case(ActorAssetRule.Texture, "a base colour that is not opaque", "held",
            g => g.SetImage(0, Png(4, new Rgba32(10, 10, 10, 254))));
        Case(ActorAssetRule.Texture, "an image outside the file", "held",
            g => g.Doc["images"]![0] = new JsonObject { ["uri"] = "base.png" });

        Raw(ActorAssetRule.Limit, "a file over 16 MB", () => new byte[16_000_001]);
        Case(ActorAssetRule.Limit, "too many vertices", "held", g => g
            .Set("POSITION", new byte[12 * 40_001], Float, "VEC3", 40_001)
            .Set("NORMAL", new byte[12 * 40_001], Float, "VEC3", 40_001)
            .Set("TEXCOORD_0", new byte[8 * 40_001], Float, "VEC2", 40_001));
        Case(ActorAssetRule.Limit, "too many triangles", "held",
            g => g.Set("indices", new byte[2 * 3 * 60_001], UShort, "SCALAR", 3 * 60_001));
        Case(ActorAssetRule.Limit, "texture too large", "held", g => g.SetImage(0, Png(1024, grey)));
        Case(ActorAssetRule.Limit, "too many textures", "held", g =>
        {
            g.AddTexture(Png(2, grey));
            g.AddTexture(Png(2, grey));
        });
        Case(ActorAssetRule.Limit, "too many joints", "worn", g =>
            g.Doc["skins"]![0]!["joints"] = new JsonArray(Enumerable.Range(0, 65).Select(_ => (JsonNode)0).ToArray()));
        Case(ActorAssetRule.Limit, "too many regions", "body", g =>
            g.Regions([.. Enumerable.Range(0, 33).Select(_ => ("chest", 0, 3))]));
        return bad;
    }

    private void Regions(params (string Name, int First, int Count)[] regions) =>
        Primitive["extras"] = new JsonObject
        {
            ["dreamRegions"] = new JsonArray(regions.Select(r => (JsonNode)new JsonArray(r.Name, r.First, r.Count)).ToArray()),
        };
}
