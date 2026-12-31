using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Rendering;

// One drawn picture: three colour bytes and one depth value a pixel. Depth below 1 means something was drawn.
internal sealed record PeoplePicture(byte[] Colour, float[] Depth)
{
    // Chosen: two steps of 255 are below what an eye tells apart, and above the rounding of a redraw.
    public const int ColourStep = 2;

    public int Covered => Depth.Count(depth => depth < 1f);

    // The pixels in which the two pictures differ, in colour or in being covered at all.
    public int DifferingFrom(PeoplePicture other)
    {
        int differing = 0;
        for (int i = 0; i < Depth.Length; i++)
        {
            bool differs = (Depth[i] < 1f) != (other.Depth[i] < 1f);
            for (int c = 0; c < 3 && !differs; c++)
            {
                differs = Math.Abs(Colour[(i * 3) + c] - other.Colour[(i * 3) + c]) > ColourStep;
            }

            differing += differs ? 1 : 0;
        }

        return differing;
    }
}

internal static class PeopleJoints
{
    // One rig unit is 40 px at 1440 x 1024 and 18 m (picture_tool.md), so a pixel is this much.
    public const float Pixel = 0.025f;

    // The farthest any joint of one pose lies from the same joint of the other, in rig units.
    public static float FarthestShift(ReadOnlySpan<Matrix4> one, ReadOnlySpan<Matrix4> other)
    {
        float farthest = 0f;
        for (int i = 0; i < one.Length; i++)
        {
            farthest = Math.Max(farthest, (one[i].Row3.Xyz - other[i].Row3.Xyz).Length);
        }

        return farthest;
    }

    // The largest difference between two matrices of the same joint, in any of their values.
    public static float LargestDifference(ReadOnlySpan<Matrix4> one, ReadOnlySpan<Matrix4> other)
    {
        float largest = 0f;
        for (int i = 0; i < one.Length; i++)
        {
            for (int row = 0; row < 4; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    largest = Math.Max(largest, Math.Abs(one[i][row, column] - other[i][row, column]));
                }
            }
        }

        return largest;
    }
}

// What a binary glTF file says about a skinned figure, read from its JSON chunk and images only.
internal sealed record PeopleModel(IReadOnlyList<string> Joints, int Skins, int SkinnedNodes, int Primitives, string Texture)
{
    private const uint Magic = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;

    public static PeopleModel Read(byte[] glb, string folder)
    {
        if (glb.Length < 20 || BinaryPrimitives.ReadUInt32LittleEndian(glb) != Magic
            || BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(16)) != JsonChunk)
        {
            throw new InvalidDataException("not a binary glTF file");
        }

        int jsonLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(12)));
        using JsonDocument document = JsonDocument.Parse(Encoding.UTF8.GetString(glb, 20, jsonLength));
        JsonElement root = document.RootElement;
        int binary = 20 + jsonLength + 8;
        JsonElement[] nodes = List(root, "nodes");
        JsonElement[] skins = List(root, "skins");
        JsonElement[] skinned = nodes.Where(node => node.TryGetProperty("skin", out _) && node.TryGetProperty("mesh", out _)).ToArray();
        string[] joints = skins.Length == 0
            ? []
            : skins[0].GetProperty("joints").EnumerateArray()
                .Select(joint => nodes[joint.GetInt32()].TryGetProperty("name", out JsonElement name) ? name.GetString()! : "")
                .ToArray();
        JsonElement[] primitives = skinned
            .SelectMany(node => List(root, "meshes")[node.GetProperty("mesh").GetInt32()].GetProperty("primitives").EnumerateArray())
            .ToArray();
        return new PeopleModel(joints, skins.Length, skinned.Length, primitives.Length, BaseTexture(root, primitives, glb, binary, folder));
    }

    // A hash of the base colour image of the first primitive; empty when it has none.
    private static string BaseTexture(JsonElement root, JsonElement[] primitives, byte[] glb, int binary, string folder)
    {
        if (primitives.Length == 0 || !primitives[0].TryGetProperty("material", out JsonElement material)
            || !List(root, "materials")[material.GetInt32()].TryGetProperty("pbrMetallicRoughness", out JsonElement pbr)
            || !pbr.TryGetProperty("baseColorTexture", out JsonElement texture))
        {
            return "";
        }

        JsonElement image = List(root, "images")[List(root, "textures")[texture.GetProperty("index").GetInt32()].GetProperty("source").GetInt32()];
        byte[] bytes;
        if (image.TryGetProperty("bufferView", out JsonElement view))
        {
            JsonElement range = List(root, "bufferViews")[view.GetInt32()];
            int offset = range.TryGetProperty("byteOffset", out JsonElement at) ? at.GetInt32() : 0;
            bytes = glb.AsSpan(binary + offset, range.GetProperty("byteLength").GetInt32()).ToArray();
        }
        else
        {
            string uri = image.GetProperty("uri").GetString()!;
            bytes = uri.StartsWith("data:", StringComparison.Ordinal)
                ? Convert.FromBase64String(uri[(uri.IndexOf(',') + 1)..])
                : File.ReadAllBytes(Path.Combine(folder, Uri.UnescapeDataString(uri)));
        }

        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private static JsonElement[] List(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement found) ? found.EnumerateArray().ToArray() : [];
}

internal static class PeopleReport
{
    // Every failure of a loop at once, at most 20 lines.
    public static void None(IReadOnlyCollection<string> failures) =>
        Xunit.Assert.True(failures.Count == 0, $"{failures.Count} failure(s):\n{string.Join("\n", failures.Take(20))}");
}
