using System.Buffers.Binary;
using System.Text.Json;

namespace Dream.Tests.Acceptance.Figure;

/// <summary>Reads vertex heights from a GLB file itself, without the code that draws the figure.</summary>
internal static class BodyGlb
{
    /// <summary>The lowest and highest Y of all POSITION values, in the file's own units.</summary>
    public static (float Low, float High) Heights(byte[] glb)
    {
        int jsonLength = BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(12));
        using JsonDocument json = JsonDocument.Parse(glb.AsMemory(20, jsonLength));
        int blob = 28 + jsonLength;
        float low = float.MaxValue, high = float.MinValue;
        foreach (JsonElement mesh in json.RootElement.GetProperty("meshes").EnumerateArray())
        {
            foreach (JsonElement primitive in mesh.GetProperty("primitives").EnumerateArray())
            {
                int number = primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32();
                JsonElement accessor = json.RootElement.GetProperty("accessors")[number];
                JsonElement view = json.RootElement.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
                int start = blob + Offset(view) + Offset(accessor);
                int stride = view.TryGetProperty("byteStride", out JsonElement s) ? s.GetInt32() : 12;
                for (int i = 0; i < accessor.GetProperty("count").GetInt32(); i++)
                {
                    float y = BinaryPrimitives.ReadSingleLittleEndian(glb.AsSpan(start + (i * stride) + 4));
                    low = MathF.Min(low, y);
                    high = MathF.Max(high, y);
                }
            }
        }

        return (low, high);
    }

    private static int Offset(JsonElement element) =>
        element.TryGetProperty("byteOffset", out JsonElement offset) ? offset.GetInt32() : 0;
}
