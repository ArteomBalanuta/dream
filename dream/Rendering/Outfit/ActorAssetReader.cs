using System.Buffers.Binary;
using System.Text.Json;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Models;
using OpenTK.Mathematics;
using SixLabors.ImageSharp;

namespace Dream.Rendering.Outfit;

// Reads one actor asset (GLB) as tools/ui-assets/contracts/actor_asset.json describes it. It needs no GL and may
// run on any thread. A file that breaks a rule is refused under that rule and never repaired; sizes are checked
// before anything is allocated from them.
internal static class ActorAssetReader
{
    internal const int Version = 1;
    internal const string MarkerKey = "dreamActor";
    internal const string RegionsKey = "dreamRegions";
    internal const int MaxFileBytes = 16_000_000;
    internal const int MaxVertices = 40_000;
    internal const int MaxTriangles = 60_000;
    internal const int MaxTexturePixels = 512;
    internal const int MaxTextures = 2;
    internal const int MaxGlowMaps = 1;
    internal const int MaxJoints = 64;
    internal const int MaxRegions = 32;
    internal const float InverseBindTolerance = .0005f;
    internal const float WeightSumTolerance = .01f;

    internal static readonly (string Name, bool Skinned, int MaxPrimitives, bool Regions)[] Kinds =
    [
        ("body", true, 1, true),
        ("worn", true, 2, false),
        ("held", false, 2, false),
        ("drop", false, 2, false),
    ];

    private const uint GlbMagic = 0x46546C67, JsonChunk = 0x4E4F534A, BinChunk = 0x004E4942;
    private const int UByte = 5121, UShort = 5123, UInt = 5125, Float = 5126;
    private const int Triangles = 4, PngRgb = 2, PngRgba = 6;

    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    internal static ActorMeshData Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            byte[] bytes = ReadFile(path);
            (JsonDocument document, ReadOnlyMemory<byte> binary) = Chunks(path, bytes);
            using (document)
            {
                return new Source(path, document.RootElement, binary).Mesh();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException
            or IndexOutOfRangeException or OverflowException)
        {
            // Not there, or an entry is missing or of another type than glTF says.
            throw new ActorAssetException(path, ActorAssetRule.Unreadable, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    // Reads at most one byte past the limit, so a file that grows meanwhile cannot fill the memory.
    private static byte[] ReadFile(string path)
    {
        using FileStream stream = File.OpenRead(path);
        Need(path, stream.Length <= MaxFileBytes, ActorAssetRule.Limit, $"{stream.Length} bytes, at most {MaxFileBytes}");
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static (JsonDocument Document, ReadOnlyMemory<byte> Binary) Chunks(string path, byte[] bytes)
    {
        ReadOnlySpan<byte> file = bytes;
        Need(path, file.Length >= 20 && Word(file, 0) == GlbMagic && Word(file, 4) == 2, ActorAssetRule.Unreadable,
            "not a binary glTF 2 file");
        Need(path, Word(file, 8) == file.Length, ActorAssetRule.Unreadable, "not as long as its header says");
        long end = 20L + Word(file, 12);
        Need(path, Word(file, 16) == JsonChunk && end <= file.Length, ActorAssetRule.Unreadable, "no whole JSON chunk");

        ReadOnlyMemory<byte> binary = default;
        if (end < file.Length)
        {
            int at = (int)end;
            Need(path, at + 8 <= file.Length && Word(file, at + 4) == BinChunk && at + 8L + Word(file, at) == file.Length,
                ActorAssetRule.Unreadable, "not one whole BIN chunk after the JSON");
            binary = bytes.AsMemory(at + 8);
        }

        return (JsonDocument.Parse(bytes.AsMemory(20, (int)end - 20)), binary);
    }

    private static uint Word(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);

    private static void Need(string path, bool holds, ActorAssetRule rule, string detail)
    {
        if (!holds)
        {
            throw new ActorAssetException(path, rule, detail);
        }
    }

    // One accessor whose view was found to hold all of it.
    private readonly record struct Accessor(ReadOnlyMemory<byte> Data, int ComponentType, string Type, int Count, bool Normalized);

    private sealed class Source(string path, JsonElement root, ReadOnlyMemory<byte> binary)
    {
        internal ActorMeshData Mesh()
        {
            (string kind, bool skinned, int maxPrimitives, bool regions) = Marker();
            Container();
            JsonElement node = MeshNode(skinned);
            JsonElement[] primitives = Primitives(maxPrimitives);
            int[]? joints = skinned ? Skin(node) : null;
            (AnimatedModelData.Vertex[] vertices, int[] indices) = Geometry(primitives, joints);
            (string, int, int)[] parts = Regions(primitives, regions, indices.Length);
            (DecodedTexture baseColour, DecodedTexture surface, DecodedTexture? glow) = Textures(primitives[0]);
            return new ActorMeshData(kind, vertices, indices, parts, baseColour, surface, glow);
        }

        private (string Name, bool Skinned, int MaxPrimitives, bool Regions) Marker()
        {
            JsonElement marker = default;
            Need(root.GetProperty("asset").TryGetProperty("extras", out JsonElement extras) && extras.ValueKind == JsonValueKind.Object
                    && extras.TryGetProperty(MarkerKey, out marker) && marker.ValueKind == JsonValueKind.Object,
                ActorAssetRule.Marker, $"no asset.extras.{MarkerKey}");
            Need(marker.TryGetProperty("version", out JsonElement version)
                    && marker.TryGetProperty("kind", out _)
                    && marker.TryGetProperty("rig", out _),
                ActorAssetRule.Marker, "the marker needs version, kind and rig");
            Need(Is(version, Version), ActorAssetRule.Version, $"version {version}");

            JsonElement kind = marker.GetProperty("kind");
            int at = kind.ValueKind == JsonValueKind.String ? Array.FindIndex(Kinds, k => kind.ValueEquals(k.Name)) : -1;
            Need(at >= 0, ActorAssetRule.Kind, $"unknown kind {kind}");
            JsonElement rig = marker.GetProperty("rig");
            Need(Is(rig, HumanJoints.RigVersion), ActorAssetRule.RigVersion, $"made for rig {rig}");
            return Kinds[at];
        }

        // One buffer inside the file, one scene, nothing a still mesh does not need.
        private void Container()
        {
            Need(root.GetProperty("buffers").GetArrayLength() == 1 && !root.GetProperty("buffers")[0].TryGetProperty("uri", out _),
                ActorAssetRule.Unreadable, "not one buffer inside the file");
            Need(root.GetProperty("scenes").GetArrayLength() == 1, ActorAssetRule.Unreadable, "not one scene");
            foreach (string key in (ReadOnlySpan<string>)["animations", "cameras", "extensionsRequired"])
            {
                Need(Length(root, key) == 0, ActorAssetRule.Unreadable, $"{key} are not allowed");
            }

            Need(!root.TryGetProperty("extensions", out JsonElement extensions) || !extensions.TryGetProperty("KHR_lights_punctual", out _),
                ActorAssetRule.Unreadable, "lights are not allowed");
        }

        private JsonElement MeshNode(bool skinned)
        {
            int found = -1, count = 0, number = 0;
            foreach (JsonElement candidate in root.GetProperty("nodes").EnumerateArray())
            {
                if (candidate.TryGetProperty("mesh", out _))
                {
                    found = number;
                    count++;
                }

                number++;
            }

            Need(count == 1 && root.GetProperty("meshes").GetArrayLength() == 1, ActorAssetRule.Kind, "not one mesh on one node");
            JsonElement node = root.GetProperty("nodes")[found];
            Need(node.GetProperty("mesh").GetInt32() == 0, ActorAssetRule.Unreadable, "the node names no mesh of the file");
            bool moved = node.TryGetProperty("matrix", out _) || node.TryGetProperty("translation", out _)
                || node.TryGetProperty("rotation", out _) || node.TryGetProperty("scale", out _);
            foreach (JsonElement other in root.GetProperty("nodes").EnumerateArray())
            {
                if (other.TryGetProperty("children", out JsonElement children))
                {
                    moved |= children.EnumerateArray().Any(child => child.GetInt32() == found);
                }
            }

            Need(!moved, ActorAssetRule.Kind, "the mesh node is moved");
            bool hasSkin = node.TryGetProperty("skin", out _);
            Need(skinned ? hasSkin && Length(root, "skins") == 1 : !hasSkin && Length(root, "skins") == 0,
                ActorAssetRule.Kind, skinned ? "this kind needs one skin" : "this kind has no skin");
            return node;
        }

        private JsonElement[] Primitives(int most)
        {
            JsonElement listed = root.GetProperty("meshes")[0].GetProperty("primitives");
            int count = listed.GetArrayLength();
            Need(count >= 1 && count <= most, ActorAssetRule.Primitives, $"{count} primitives, at most {most}");
            JsonElement[] primitives = [.. listed.EnumerateArray()];
            foreach (JsonElement primitive in primitives)
            {
                Need(!primitive.TryGetProperty("mode", out JsonElement mode) || Is(mode, Triangles),
                    ActorAssetRule.Primitives, "only triangles");
                Need(Number(primitive, "material", -1) == Number(primitives[0], "material", -1),
                    ActorAssetRule.Primitives, "the draws of one asset share one material");
            }

            return primitives;
        }

        // The palette number of each joint of the skin.
        private int[] Skin(JsonElement node)
        {
            Need(node.GetProperty("skin").GetInt32() == 0, ActorAssetRule.Unreadable, "the node names no skin of the file");
            JsonElement skin = root.GetProperty("skins")[0];
            JsonElement listed = skin.GetProperty("joints");
            int count = listed.GetArrayLength();
            Need(count <= MaxJoints, ActorAssetRule.Limit, $"{count} joints, at most {MaxJoints}");
            Need(count > 0, ActorAssetRule.Joint, "a skin without joints");

            int[] joints = new int[count];
            var seen = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                JsonElement joint = root.GetProperty("nodes")[listed[i].GetInt32()];
                string? name = joint.TryGetProperty("name", out JsonElement value) ? value.GetString() : null;
                joints[i] = name is null ? -1 : HumanJoints.IndexOf(name);
                Need(joints[i] >= 0, ActorAssetRule.Joint, $"unknown joint '{name}'");
                Need(seen.Add(joints[i]), ActorAssetRule.Joint, $"joint '{name}' twice");
            }

            InverseBind(skin, joints);
            return joints;
        }

        // The rest pose turns nothing, so the inverse bind matrix of a joint only moves it back to the origin.
        private void InverseBind(JsonElement skin, int[] joints)
        {
            Need(skin.TryGetProperty("inverseBindMatrices", out JsonElement number), ActorAssetRule.InverseBind,
                "no inverse bind matrices");
            Accessor matrices = Find(number.GetInt32());
            Need(matrices.ComponentType == Float && matrices.Type == "MAT4" && matrices.Count == joints.Length,
                ActorAssetRule.InverseBind, "not one matrix for each joint");

            float[] values = Floats(matrices, 16);
            for (int i = 0; i < values.Length; i++)
            {
                Vector3 rest = HumanJoints.RestPositions[joints[i / 16]];
                float expected = (i % 16) switch { 0 or 5 or 10 or 15 => 1f, 12 => -rest.X, 13 => -rest.Y, 14 => -rest.Z, _ => 0f };
                Need(float.IsFinite(values[i]), ActorAssetRule.NotFinite, "an inverse bind matrix is not finite");
                Need(MathF.Abs(values[i] - expected) <= InverseBindTolerance, ActorAssetRule.InverseBind,
                    $"the matrix of '{HumanJoints.Names[joints[i / 16]]}' is not that of its rest pose");
            }
        }

        private (AnimatedModelData.Vertex[] Vertices, int[] Indices) Geometry(JsonElement[] primitives, int[]? joints)
        {
            var parts = new (Accessor[] Attributes, Accessor Indices)[primitives.Length];
            long vertexCount = 0, indexCount = 0;
            for (int i = 0; i < primitives.Length; i++)
            {
                parts[i] = Layout(primitives[i], joints is not null);
                vertexCount += parts[i].Attributes[0].Count;
                indexCount += parts[i].Indices.Count;
            }

            Need(vertexCount <= MaxVertices, ActorAssetRule.Limit, $"{vertexCount} vertices, at most {MaxVertices}");
            Need(indexCount <= 3L * MaxTriangles, ActorAssetRule.Limit, $"{indexCount / 3} triangles, at most {MaxTriangles}");

            var vertices = new AnimatedModelData.Vertex[vertexCount];
            int[] indices = new int[indexCount];
            int firstVertex = 0, firstIndex = 0;
            foreach ((Accessor[] attributes, Accessor listed) in parts)
            {
                int count = attributes[0].Count;
                Vertices(attributes, joints, vertices.AsSpan(firstVertex, count));
                Need(listed.Count % 3 == 0, ActorAssetRule.Index, $"{listed.Count} indices are no triangles");
                ReadOnlySpan<byte> data = listed.Data.Span;
                for (int i = 0; i < listed.Count; i++)
                {
                    uint index = listed.ComponentType == UShort
                        ? BinaryPrimitives.ReadUInt16LittleEndian(data[(2 * i)..])
                        : Word(data, 4 * i);
                    Need(index < count, ActorAssetRule.Index, $"index {index} of {count} vertices");
                    indices[firstIndex + i] = firstVertex + (int)index;
                }

                firstVertex += count;
                firstIndex += listed.Count;
            }

            return (vertices, indices);
        }

        // The accessors of one primitive, in the order position, normal, texture coordinate, joints, weights.
        private (Accessor[] Attributes, Accessor Indices) Layout(JsonElement primitive, bool skinned)
        {
            JsonElement attributes = primitive.GetProperty("attributes");
            string[] wanted = skinned
                ? ["POSITION", "NORMAL", "TEXCOORD_0", "JOINTS_0", "WEIGHTS_0"]
                : ["POSITION", "NORMAL", "TEXCOORD_0"];
            foreach (JsonProperty attribute in attributes.EnumerateObject())
            {
                Need(wanted.Contains(attribute.Name), ActorAssetRule.Attribute, $"{attribute.Name} is not allowed");
            }

            var found = new Accessor[wanted.Length];
            for (int i = 0; i < wanted.Length; i++)
            {
                Need(attributes.TryGetProperty(wanted[i], out JsonElement number), ActorAssetRule.Attribute, $"no {wanted[i]}");
                Accessor accessor = found[i] = Find(number.GetInt32());
                bool typed = i switch
                {
                    0 or 1 => accessor is { Type: "VEC3", ComponentType: Float },
                    2 => accessor is { Type: "VEC2", ComponentType: Float },
                    3 => accessor is { Type: "VEC4", ComponentType: UByte or UShort, Normalized: false },
                    _ => accessor is { Type: "VEC4", ComponentType: Float } or { Type: "VEC4", ComponentType: UByte, Normalized: true },
                };
                Need(typed, ActorAssetRule.Attribute, $"{wanted[i]} is {accessor.Type} of component type {accessor.ComponentType}");
                Need(accessor.Count == found[0].Count, ActorAssetRule.Attribute, $"{wanted[i]} has another vertex count");
            }

            Need(primitive.TryGetProperty("indices", out JsonElement listed), ActorAssetRule.Attribute, "no indices");
            Accessor indices = Find(listed.GetInt32());
            Need(indices is { Type: "SCALAR", ComponentType: UShort or UInt }, ActorAssetRule.Attribute,
                "indices are unsigned shorts or ints");
            return (found, indices);
        }

        private void Vertices(Accessor[] attributes, int[]? skin, Span<AnimatedModelData.Vertex> vertices)
        {
            float[] positions = Finite(attributes[0], 3, "POSITION");
            float[] normals = Finite(attributes[1], 3, "NORMAL");
            float[] uvs = Finite(attributes[2], 2, "TEXCOORD_0");
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = new AnimatedModelData.Vertex
                {
                    Position = new Vector3(positions[3 * i], positions[(3 * i) + 1], positions[(3 * i) + 2]),
                    Normal = new Vector3(normals[3 * i], normals[(3 * i) + 1], normals[(3 * i) + 2]),
                    // Rows of the textures are flipped on decoding, as for every other model.
                    TexCoord0 = new Vector2(uvs[2 * i], 1f - uvs[(2 * i) + 1]),
                };
            }

            if (skin is null)
            {
                return;
            }

            ReadOnlySpan<byte> joints = attributes[3].Data.Span;
            float[] weights = attributes[4].ComponentType == Float
                ? Finite(attributes[4], 4, "WEIGHTS_0")
                : Array.ConvertAll(attributes[4].Data.ToArray(), value => value / 255f);
            Span<float> numbers = stackalloc float[4];
            for (int i = 0; i < vertices.Length; i++)
            {
                float sum = 0f;
                for (int j = 0; j < 4; j++)
                {
                    float weight = weights[(4 * i) + j];
                    int joint = attributes[3].ComponentType == UByte
                        ? joints[(4 * i) + j]
                        : BinaryPrimitives.ReadUInt16LittleEndian(joints[(2 * ((4 * i) + j))..]);
                    Need(weight >= 0f, ActorAssetRule.Weights, $"vertex {i} has a negative weight");
                    Need(weight == 0f || joint < skin.Length, ActorAssetRule.Weights,
                        $"vertex {i} has weight on joint {joint} of {skin.Length}");
                    // A joint without weight may name anything; it must not leave the palette.
                    numbers[j] = weight == 0f ? 0 : skin[joint];
                    sum += weight;
                }

                Need(MathF.Abs(sum - 1f) <= WeightSumTolerance, ActorAssetRule.Weights, $"the weights of vertex {i} sum to {sum}");
                vertices[i].Joints = new Vector4(numbers[0], numbers[1], numbers[2], numbers[3]);
                vertices[i].Weights = new Vector4(weights[4 * i], weights[(4 * i) + 1], weights[(4 * i) + 2], weights[(4 * i) + 3]);
            }
        }

        // A body lists its regions in the order of the rig; together they are the indices without gap or overlap.
        private (string Name, int First, int Count)[] Regions(JsonElement[] primitives, bool wanted, int indexCount)
        {
            if (!wanted)
            {
                foreach (JsonElement primitive in primitives)
                {
                    Need(!primitive.TryGetProperty("extras", out JsonElement other) || other.ValueKind != JsonValueKind.Object
                        || !other.TryGetProperty(RegionsKey, out _), ActorAssetRule.Region, "only a body has regions");
                }

                return [];
            }

            JsonElement listed = default;
            Need(primitives[0].TryGetProperty("extras", out JsonElement extras) && extras.ValueKind == JsonValueKind.Object
                    && extras.TryGetProperty(RegionsKey, out listed)
                    && listed.ValueKind == JsonValueKind.Array && listed.GetArrayLength() > 0,
                ActorAssetRule.Region, "no regions");
            Need(listed.GetArrayLength() <= MaxRegions, ActorAssetRule.Limit,
                $"{listed.GetArrayLength()} regions, at most {MaxRegions}");

            var regions = new (string, int, int)[listed.GetArrayLength()];
            long end = 0;
            uint last = 0;
            for (int i = 0; i < regions.Length; i++)
            {
                JsonElement entry = listed[i];
                Need(entry.ValueKind == JsonValueKind.Array && entry.GetArrayLength() == 3 && entry[0].ValueKind == JsonValueKind.String,
                    ActorAssetRule.Region, "a region is [name, first index, index count]");
                string name = entry[0].GetString()!;
                Need(HumanJoints.TryParseRegion(name, out BodyRegions region) && (uint)region > last,
                    ActorAssetRule.Region, $"region '{name}' is unknown or out of order");
                int first = -1, count = 0;
                Need(entry[1].ValueKind == JsonValueKind.Number && entry[2].ValueKind == JsonValueKind.Number
                        && entry[1].TryGetInt32(out first) && entry[2].TryGetInt32(out count)
                        && first == end && count > 0 && count % 3 == 0,
                    ActorAssetRule.Region, $"region '{name}' leaves a gap, overlaps or cuts a triangle");
                regions[i] = (name, first, count);
                last = (uint)region;
                end += count;
            }

            Need(end == indexCount, ActorAssetRule.Region, "the regions do not cover the mesh");
            return regions;
        }

        private (DecodedTexture BaseColour, DecodedTexture Surface, DecodedTexture? Glow) Textures(JsonElement primitive)
        {
            Need(Length(root, "images") <= MaxTextures + MaxGlowMaps, ActorAssetRule.Limit,
                $"{Length(root, "images")} images, at most {MaxTextures} textures and {MaxGlowMaps} glow map");
            Need(primitive.TryGetProperty("material", out JsonElement number), ActorAssetRule.Texture, "no material");
            JsonElement material = root.GetProperty("materials")[number.GetInt32()];
            Need(!material.TryGetProperty("alphaMode", out JsonElement alpha) || alpha.ValueEquals("OPAQUE"),
                ActorAssetRule.Texture, "the material is not opaque");
            Need(!material.TryGetProperty("doubleSided", out JsonElement sides) || sides.ValueKind == JsonValueKind.False,
                ActorAssetRule.Texture, "the material is two-sided");
            Need(!material.TryGetProperty("normalTexture", out _), ActorAssetRule.Texture, "there is no normal map");

            Need(material.TryGetProperty("pbrMetallicRoughness", out JsonElement pbr), ActorAssetRule.Texture, "no textures");
            Need(Factor(pbr, "baseColorFactor", 4, 1f) && Factor(pbr, "metallicFactor", 1, 1f) && Factor(pbr, "roughnessFactor", 1, 1f),
                ActorAssetRule.Texture, "the factors are 1");
            Need(pbr.TryGetProperty("baseColorTexture", out JsonElement colour), ActorAssetRule.Texture, "no base colour");
            Need(pbr.TryGetProperty("metallicRoughnessTexture", out JsonElement maps), ActorAssetRule.Texture, "no surface map");
            Need(material.TryGetProperty("occlusionTexture", out JsonElement occlusion)
                    && occlusion.GetProperty("index").GetInt32() == maps.GetProperty("index").GetInt32()
                    && Number(occlusion, "texCoord", 0) == 0,
                ActorAssetRule.Texture, "the surface map is also the occlusion map");

            bool glows = material.TryGetProperty("emissiveTexture", out JsonElement glow);
            // glTF gives no glow without a factor, so a missing factor is 0.
            bool factor = material.TryGetProperty("emissiveFactor", out _)
                ? Factor(material, "emissiveFactor", 3, glows ? 1f : 0f)
                : !glows;
            Need(factor, ActorAssetRule.Texture, "the glow factor is 1 with a glow map and 0 without");

            DecodedTexture baseColour = Texture(colour, "base colour", PngRgba);
            for (int i = 3; i < baseColour.Rgba.Length; i += 4)
            {
                Need(baseColour.Rgba[i] == 255, ActorAssetRule.Texture, "the base colour is not opaque");
            }

            DecodedTexture surface = Texture(maps, "surface map", PngRgba);
            Need(surface.Width == baseColour.Width || surface.Width * 2 == baseColour.Width, ActorAssetRule.Texture,
                $"a surface map of {surface.Width} px beside a base colour of {baseColour.Width}");
            return (baseColour, surface, glows ? Texture(glow, "glow map", PngRgb) : null);
        }

        private static bool Factor(JsonElement owner, string key, int length, float value)
        {
            if (!owner.TryGetProperty(key, out JsonElement factor))
            {
                return true;
            }

            return length == 1
                ? factor.GetSingle() == value
                : factor.GetArrayLength() == length && factor.EnumerateArray().All(part => part.GetSingle() == value);
        }

        private DecodedTexture Texture(JsonElement info, string role, int colourType)
        {
            Need(Number(info, "texCoord", 0) == 0, ActorAssetRule.Texture, $"the {role} uses other texture coordinates");
            JsonElement image = root.GetProperty("images")[root.GetProperty("textures")[info.GetProperty("index").GetInt32()]
                .GetProperty("source").GetInt32()];
            Need(!image.TryGetProperty("uri", out _) && image.TryGetProperty("bufferView", out _), ActorAssetRule.Texture,
                $"the {role} is not inside the file");
            ReadOnlyMemory<byte> png = View(image.GetProperty("bufferView").GetInt32(), out _);

            // The header is read first: nothing is decoded that would be refused for its size or form.
            ReadOnlySpan<byte> head = png.Span;
            Need(head.Length >= 33 && head[..8].SequenceEqual(PngSignature) && head[12..16].SequenceEqual("IHDR"u8),
                ActorAssetRule.Texture, $"the {role} is no PNG");
            uint width = BinaryPrimitives.ReadUInt32BigEndian(head[16..]);
            uint height = BinaryPrimitives.ReadUInt32BigEndian(head[20..]);
            Need(width <= MaxTexturePixels && height <= MaxTexturePixels, ActorAssetRule.Limit,
                $"the {role} has {width} x {height} px, at most {MaxTexturePixels}");
            Need(width == height && width > 0 && TextureDecoder.IsPowerOfTwo((int)width), ActorAssetRule.Texture,
                $"the {role} is {width} x {height}, not a square power of two");
            Need(head[24] == 8 && head[25] == colourType, ActorAssetRule.Texture,
                $"the {role} is not 8 bits of {(colourType == PngRgb ? "RGB" : "RGBA")}");

            try
            {
                using var stream = new MemoryStream(png.ToArray());
                return TextureDecoder.DecodeRgbaFlipped(stream);
            }
            catch (ImageFormatException ex)
            {
                throw new ActorAssetException(path, ActorAssetRule.Texture, $"the {role} cannot be decoded: {ex.Message}");
            }
        }

        private ReadOnlyMemory<byte> View(int number, out int? stride)
        {
            JsonElement view = root.GetProperty("bufferViews")[number];
            long offset = view.TryGetProperty("byteOffset", out JsonElement at) ? at.GetInt64() : 0;
            long length = view.GetProperty("byteLength").GetInt64();
            long size = root.GetProperty("buffers")[0].GetProperty("byteLength").GetInt64();
            Need(view.GetProperty("buffer").GetInt32() == 0 && size <= binary.Length && offset >= 0 && length >= 0
                    && offset <= size - length,
                ActorAssetRule.Unreadable, "a buffer view past the end of the buffer");
            stride = view.TryGetProperty("byteStride", out JsonElement step) ? step.GetInt32() : null;
            return binary.Slice((int)offset, (int)length);
        }

        private Accessor Find(int number)
        {
            JsonElement accessor = root.GetProperty("accessors")[number];
            Need(!accessor.TryGetProperty("sparse", out _), ActorAssetRule.Unreadable, "a sparse accessor");
            int componentType = accessor.GetProperty("componentType").GetInt32();
            string type = accessor.GetProperty("type").GetString() ?? string.Empty;
            int size = componentType switch { 5120 or UByte => 1, 5122 or UShort => 2, UInt or Float => 4, _ => 0 };
            int width = type switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, _ => 0 };
            Need(size > 0 && width > 0, ActorAssetRule.Unreadable, $"an accessor of {type} with component type {componentType}");

            ReadOnlyMemory<byte> view = View(accessor.GetProperty("bufferView").GetInt32(), out int? stride);
            Need(stride is null || stride == size * width, ActorAssetRule.Unreadable, "a strided buffer view");
            long start = accessor.TryGetProperty("byteOffset", out JsonElement at) ? at.GetInt64() : 0;
            int count = accessor.GetProperty("count").GetInt32();
            long bytes = (long)count * size * width;
            Need(count > 0 && start >= 0 && start <= view.Length - bytes, ActorAssetRule.Unreadable,
                "an accessor past the end of its view");
            bool normalized = accessor.TryGetProperty("normalized", out JsonElement flag) && flag.GetBoolean();
            return new Accessor(view.Slice((int)start, (int)bytes), componentType, type, count, normalized);
        }

        private static float[] Floats(Accessor accessor, int width)
        {
            ReadOnlySpan<byte> data = accessor.Data.Span;
            float[] values = new float[accessor.Count * width];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = BinaryPrimitives.ReadSingleLittleEndian(data[(4 * i)..]);
            }

            return values;
        }

        private float[] Finite(Accessor accessor, int width, string attribute)
        {
            float[] values = Floats(accessor, width);
            Need(Array.TrueForAll(values, float.IsFinite), ActorAssetRule.NotFinite, $"{attribute} is not finite");
            return values;
        }

        private static bool Is(JsonElement value, int number) =>
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int found) && found == number;

        private static int Number(JsonElement owner, string key, int missing) =>
            owner.TryGetProperty(key, out JsonElement value) ? value.GetInt32() : missing;

        private static int Length(JsonElement owner, string key) =>
            owner.TryGetProperty(key, out JsonElement list) ? list.GetArrayLength() : 0;

        private void Need(bool holds, ActorAssetRule rule, string detail) => ActorAssetReader.Need(path, holds, rule, detail);
    }
}
