using System.Text.Json.Nodes;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Stances;

/// <summary>
/// A made-up clip and its GLB, written after contracts/clip_format.json: one node per joint of the rig, one shared time
/// accessor at 32 keys a second, turns of joints, translations of pelvis and root, and the clip's fields as
/// <c>dreamClip</c> in the animation's extras.
/// </summary>
internal sealed class MadeClip
{
    private const int KeysPerSecond = 32;

    private readonly List<(string Joint, Func<float, Quaternion> Turn)> _turns = [];
    private Func<float, Vector3>? _root;

    private MadeClip(string name, float seconds, JsonObject meta)
    {
        Name = name;
        Seconds = seconds;
        Meta = meta;
    }

    public string Name { get; }

    public float Seconds { get; }

    public JsonObject Meta { get; }

    /// <summary>A clip of a skill; its one mark is where the made-up movements peak. <paramref name="legs"/> is gait or clip.</summary>
    public static MadeClip Skill(string name, float seconds, float mark, string legs) => new(name, seconds, new JsonObject
    {
        ["version"] = 1,
        ["kind"] = "once",
        ["layer"] = legs == "gait" ? "upper" : "body",
        ["legs"] = legs,
        ["marks"] = new JsonArray(mark),
    });

    /// <summary>A swing of the upper body whose strike, chain and settling times are shares of its length.</summary>
    public static MadeClip Swing(string name, float seconds) => new(name, seconds, new JsonObject
    {
        ["version"] = 1,
        ["kind"] = "once",
        ["layer"] = "upper",
        ["strike"] = .25f * seconds,
        ["chainAt"] = .5f * seconds,
        ["settleAt"] = .75f * seconds,
        ["length"] = seconds,
    });

    public static MadeClip Hold(string name) => new(name, 1f, new JsonObject
    {
        ["version"] = 1,
        ["kind"] = "hold",
        ["layer"] = "right-arm",
    });

    /// <summary>0 at the start, 1 at <paramref name="at"/> seconds, 0 again at <paramref name="end"/>.</summary>
    public static float Peak(float time, float at, float end) =>
        Math.Clamp(time <= at ? time / at : (end - time) / (end - at), 0f, 1f);

    public static Quaternion Flex(float degrees) => Quaternion.FromAxisAngle(Vector3.UnitX, MathHelper.DegreesToRadians(degrees));

    public static Quaternion Side(float degrees) => Quaternion.FromAxisAngle(Vector3.UnitZ, MathHelper.DegreesToRadians(degrees));

    // Not through FromAxisAngle's normalising: a root that turns several times keeps one sign from key to key.
    public static Quaternion Yaw(float degrees)
    {
        (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(degrees) / 2f);
        return new Quaternion(0f, sin, 0f, cos);
    }

    public MadeClip Turn(string joint, Func<float, Quaternion> turn)
    {
        _turns.Add((joint, turn));
        return this;
    }

    /// <summary>Offsets of the root from rest, in model units.</summary>
    public MadeClip Root(Func<float, Vector3> offset)
    {
        _root = offset;
        return this;
    }

    public byte[] Glb()
    {
        int keys = (int)MathF.Round(Seconds * KeysPerSecond) + 1;
        float[] times = [.. Enumerable.Range(0, keys).Select(i => Seconds * i / (keys - 1))];
        MemoryStream binary = new();
        JsonArray views = [], accessors = [], samplers = [], channels = [];

        int Accessor(IEnumerable<float> values, string type, int width)
        {
            float[] floats = [.. values];
            int offset = (int)binary.Length;
            foreach (float value in floats) binary.Write(BitConverter.GetBytes(value));
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = floats.Length * 4 });
            JsonObject accessor = new()
            {
                ["bufferView"] = views.Count - 1,
                ["componentType"] = 5126,
                ["count"] = floats.Length / width,
                ["type"] = type,
            };
            if (type == "SCALAR") (accessor["min"], accessor["max"]) = (new JsonArray(floats.Min()), new JsonArray(floats.Max()));
            accessors.Add(accessor);
            return accessors.Count - 1;
        }

        int input = Accessor(times, "SCALAR", 1);
        void Channel(string joint, string path, int output)
        {
            samplers.Add(new JsonObject { ["input"] = input, ["output"] = output, ["interpolation"] = "LINEAR" });
            channels.Add(new JsonObject
            {
                ["sampler"] = samplers.Count - 1,
                ["target"] = new JsonObject { ["node"] = HumanJoints.IndexOf(joint), ["path"] = path },
            });
        }

        foreach ((string joint, Func<float, Quaternion> turn) in _turns)
        {
            Channel(joint, "rotation", Accessor(times.Select(turn).SelectMany(q => new[] { q.X, q.Y, q.Z, q.W }), "VEC4", 4));
        }

        // The pelvis stays at rest; the root's rest position is the origin, so its offset is its position.
        Vector3 pelvis = Rest(HumanJoints.IndexOf(HumanJoints.Pelvis));
        Channel(HumanJoints.Pelvis, "translation", Accessor(times.SelectMany(_ => new[] { pelvis.X, pelvis.Y, pelvis.Z }), "VEC3", 3));
        if (_root is { } root)
        {
            Channel(HumanJoints.Root, "translation", Accessor(times.Select(root).SelectMany(p => new[] { p.X, p.Y, p.Z }), "VEC3", 3));
        }

        JsonArray nodes = [];
        for (int i = 0; i < HumanJoints.Count; i++)
        {
            Vector3 at = Rest(i);
            JsonObject node = new() { ["name"] = HumanJoints.Names[i], ["translation"] = new JsonArray(at.X, at.Y, at.Z) };
            JsonArray children = [.. Enumerable.Range(0, HumanJoints.Count).Where(c => HumanJoints.Parents[c] == i).Select(c => (JsonNode)c)];
            if (children.Count > 0) node["children"] = children;
            nodes.Add(node);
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
        return Container(System.Text.Encoding.UTF8.GetBytes(document.ToJsonString()), binary.ToArray());
    }

    private static Vector3 Rest(int joint) => HumanJoints.Parents[joint] is var parent && parent < 0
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
