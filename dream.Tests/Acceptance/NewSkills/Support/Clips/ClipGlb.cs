using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Clips;

// What the text part of a clip's .glb says: the names of its nodes and the data the clip format keeps under
// dreamClip.
internal sealed record ClipGlb(string[] Nodes, JsonElement? Meta)
{
    public static ClipGlb Read(string id, string path)
    {
        Assert.True(File.Exists(path), $"{id}: there is no {path}");
        byte[] bytes = File.ReadAllBytes(path);
        // A .glb begins with 12 bytes of header; the first chunk is the JSON, behind its length and type.
        int length = bytes.Length >= 20 ? BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12)) : -1;
        Assert.True(length >= 0 && length <= bytes.Length - 20, $"{id}: {path} is no .glb");
        using JsonDocument document = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, length));
        JsonElement root = document.RootElement;
        string[] nodes = [.. root.GetProperty("nodes").EnumerateArray()
            .Select(node => node.TryGetProperty("name", out JsonElement name) ? name.GetString()! : "")];
        JsonElement? meta = null;
        if (root.TryGetProperty("animations", out JsonElement animations) && animations.GetArrayLength() > 0
            && animations[0].TryGetProperty("extras", out JsonElement extras)
            && extras.TryGetProperty("dreamClip", out JsonElement found))
        {
            meta = found.Clone();
        }

        return new ClipGlb(nodes, meta);
    }

    public float[]? Marks => Meta is { } meta && meta.TryGetProperty("marks", out JsonElement marks)
        ? [.. marks.EnumerateArray().Select(mark => mark.GetSingle())]
        : null;
}
