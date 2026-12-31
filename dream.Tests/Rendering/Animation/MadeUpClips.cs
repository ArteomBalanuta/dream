using System.Text;
using System.Text.Json.Nodes;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.ClipLoading;

/// <summary>
/// A clip file made up by a test, written after contracts/clip_format.json. Everything in it is open, so a test can
/// break one thing and leave the rest good.
/// </summary>
internal sealed class MadeUpClip
{
    public MadeUpClip(string name, float seconds, int keys, JsonObject meta)
    {
        Name = name;
        Meta = meta;
        Times = [.. Enumerable.Range(0, keys).Select(i => keys == 1 ? 0f : seconds * i / (keys - 1))];
        Pelvis = new Vector3[keys];
    }

    public string Name { get; }

    public JsonObject Meta { get; }

    public float[] Times { get; }

    /// <summary>Turns by joint, one for each key.</summary>
    public Dictionary<string, Quaternion[]> Turns { get; } = [];

    /// <summary>Offsets of the pelvis from rest; null leaves the track out.</summary>
    public Vector3[]? Pelvis { get; set; }

    public Vector3[]? Root { get; set; }

    /// <summary>Changes the finished document before it is written.</summary>
    public Action<JsonObject>? Edit { get; set; }

    public static JsonObject Facts(string kind, string layer = "body", params (string Name, JsonNode? Value)[] more)
    {
        JsonObject meta = new() { ["version"] = 1, ["kind"] = kind, ["layer"] = layer };
        foreach ((string name, JsonNode? value) in more)
        {
            meta[name] = value;
        }

        return meta;
    }

    public static Quaternion About(Vector3 axis, float degrees) =>
        Quaternion.FromAxisAngle(axis, MathHelper.DegreesToRadians(degrees));

    public MadeUpClip Turn(string joint, params Quaternion[] keys)
    {
        Turns[joint] = keys.Length == Times.Length ? keys : [.. Times.Select(_ => keys[0])];
        return this;
    }

    public void Write(string folder, string? fileName = null)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, (fileName ?? Name) + ".glb"), Glb());
    }

    public byte[] Glb()
    {
        MemoryStream binary = new();
        JsonArray views = [], accessors = [], samplers = [], channels = [], nodes = [];

        int Accessor(IEnumerable<float> values, string type, int width)
        {
            float[] floats = [.. values];
            int offset = (int)binary.Length;
            foreach (float value in floats)
            {
                binary.Write(BitConverter.GetBytes(value));
            }

            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = floats.Length * 4 });
            accessors.Add(new JsonObject
            {
                ["bufferView"] = views.Count - 1,
                ["componentType"] = 5126,
                ["count"] = floats.Length / width,
                ["type"] = type,
            });
            return accessors.Count - 1;
        }

        // The joints a track moves and their ancestors, in the order of the rig.
        HashSet<int> used = [];
        List<string> moved = [.. Turns.Keys];
        if (Pelvis is not null)
        {
            moved.Add(HumanJoints.Pelvis);
        }

        if (Root is not null)
        {
            moved.Add(HumanJoints.Root);
        }

        foreach (string joint in moved)
        {
            for (int i = HumanJoints.IndexOf(joint); i >= 0; i = HumanJoints.Parents[i])
            {
                used.Add(i);
            }
        }

        List<int> order = [.. used.Order()];
        foreach (int joint in order)
        {
            Vector3 at = LocalRest(joint);
            JsonObject node = new() { ["name"] = HumanJoints.Names[joint], ["translation"] = new JsonArray(at.X, at.Y, at.Z) };
            JsonArray children = [.. order.Where(c => HumanJoints.Parents[c] == joint).Select(c => (JsonNode)order.IndexOf(c))];
            if (children.Count > 0)
            {
                node["children"] = children;
            }

            nodes.Add(node);
        }

        int clock = Accessor(Times, "SCALAR", 1);

        void Channel(string joint, string path, int output)
        {
            samplers.Add(new JsonObject { ["input"] = clock, ["output"] = output, ["interpolation"] = "LINEAR" });
            channels.Add(new JsonObject
            {
                ["sampler"] = samplers.Count - 1,
                ["target"] = new JsonObject { ["node"] = order.IndexOf(HumanJoints.IndexOf(joint)), ["path"] = path },
            });
        }

        void Places(string joint, Vector3[] offsets)
        {
            Vector3 rest = LocalRest(HumanJoints.IndexOf(joint));
            Channel(joint, "translation", Accessor(offsets.SelectMany(o => new[] { o.X + rest.X, o.Y + rest.Y, o.Z + rest.Z }), "VEC3", 3));
        }

        foreach ((string joint, Quaternion[] keys) in Turns)
        {
            Channel(joint, "rotation", Accessor(keys.SelectMany(q => new[] { q.X, q.Y, q.Z, q.W }), "VEC4", 4));
        }

        if (Pelvis is not null)
        {
            Places(HumanJoints.Pelvis, Pelvis);
        }

        if (Root is not null)
        {
            Places(HumanJoints.Root, Root);
        }

        JsonObject document = new()
        {
            ["asset"] = new JsonObject { ["version"] = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) }),
            ["nodes"] = nodes,
            ["animations"] = new JsonArray(new JsonObject
            {
                ["name"] = Name,
                ["samplers"] = samplers,
                ["channels"] = channels,
                ["extras"] = new JsonObject { ["dreamClip"] = Meta.DeepClone() },
            }),
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = (int)binary.Length }),
            ["bufferViews"] = views,
            ["accessors"] = accessors,
        };
        Edit?.Invoke(document);
        return Container(Encoding.UTF8.GetBytes(document.ToJsonString()), binary.ToArray());
    }

    private static Vector3 LocalRest(int joint) => HumanJoints.Parents[joint] is var parent && parent < 0
        ? HumanJoints.RestPositions[joint]
        : HumanJoints.RestPositions[joint] - HumanJoints.RestPositions[parent];

    private static byte[] Container(byte[] json, byte[] binary)
    {
        byte[] text = [.. json, .. Enumerable.Repeat((byte)' ', (4 - (json.Length % 4)) % 4)];
        MemoryStream file = new();
        BinaryWriter writer = new(file);
        writer.Write(0x46546C67u);
        writer.Write(2u);
        writer.Write((uint)(12 + 8 + text.Length + 8 + binary.Length));
        writer.Write((uint)text.Length);
        writer.Write(0x4E4F534Au);
        writer.Write(text);
        writer.Write((uint)binary.Length);
        writer.Write(0x004E4942u);
        writer.Write(binary);
        return file.ToArray();
    }
}
