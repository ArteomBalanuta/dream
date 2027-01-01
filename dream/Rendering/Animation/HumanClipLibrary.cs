using System.Buffers.Binary;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dream.Assets;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

/// <summary>Degrees a joint of the left side may turn: swing about X (flex) and Z (side) after a twist about Y.</summary>
internal readonly record struct JointRange(
    float FlexMin, float FlexMax, float SideMin, float SideMax, float TwistMin, float TwistMax);

/// <summary>
/// The human clips of one folder, one GLB each, held to <c>contracts/clip_format.json</c>. The whole folder is read on
/// the pool and appears at once, so a fallback is never taken for a clip that is only late. A file that breaks a rule
/// is refused as a whole and logged once. Mirrored clips are made while loading.
/// </summary>
internal sealed class HumanClipLibrary : IHumanClips
{
    internal const int Version = 1;
    internal const string ExtrasKey = "dreamClip";
    internal const int MaxKeys = 160;
    internal const double MaxSeconds = 4;
    internal const int MaxBytes = 96_000;
    internal const double RootSide = 1.5;
    internal const double RootUp = 4;
    internal const double RootMin = 0;
    internal const double RootTurnPerKey = 90;
    internal const double SpineTwist = 72;
    internal const double SpineBend = 60;

    private const string LastResort = "idle";
    private const uint GlbMagic = 0x46546C67, JsonChunk = 0x4E4F534A, BinaryChunk = 0x004E4942;
    private const int FloatComponent = 5126;

    // Rounding of the file's floats: seconds, rig units, quaternion length, degrees.
    private const float TimeSlack = 1e-5f, UnitSlack = 1e-4f, PlaceSlack = 1e-4f, DegreeSlack = 1e-2f;

    internal static IReadOnlyList<string> Kinds { get; } = ["loop", "once", "hold", "additive"];

    internal static IReadOnlyList<string> Layers { get; } = ["body", "upper", "right-arm", "left-arm"];

    internal static IReadOnlyList<string> Feet { get; } = ["left", "right"];

    internal static IReadOnlyList<string> Fields { get; } =
    [
        "version", "kind", "layer", "speed", "direction", "contacts", "strike", "marks", "grip", "legs", "chainAt",
        "settleAt", "length", "chest", "fallback", "mirror",
    ];

    internal static IReadOnlyList<string> NeverKeyed { get; } =
        ["shoulder-half", "elbow-half", "hip-half", "knee-half", "wrist-half", "cloak", "skirt", "wing"];

    internal static IReadOnlyDictionary<string, JointRange> JointRanges { get; } = new Dictionary<string, JointRange>(StringComparer.Ordinal)
    {
        ["pelvis"] = new(-20, 20, -10, 10, -65, 65),
        ["spine1"] = new(-30, 30, -30, 30, -36, 36),
        ["spine2"] = new(-30, 30, -30, 30, -36, 36),
        ["neck"] = new(-25, 25, -10, 10, -40, 40),
        ["head"] = new(-25, 25, -10, 10, -40, 40),
        ["clavicle"] = new(-40, 40, -40, 40, -40, 40),
        ["upperarm"] = new(-150, 60, -90, 90, -105, 105),
        ["forearm"] = new(-135, 0, 0, 0, -70, 70),
        ["hand"] = new(-90, 90, -90, 90, -70, 70),
        ["fingers"] = new(0, 0, 0, 60, 0, 0),
        ["thigh"] = new(-100, 35, -45, 45, -60, 60),
        ["shin"] = new(0, 138, 0, 0, 0, 0),
        ["foot"] = new(-70, 70, -30, 30, -35, 35),
        ["toe"] = new(-65, 65, 0, 0, 0, 0),
    };

    /// <summary>
    /// Ranges that hold instead of those of <see cref="JointRanges"/> in clips whose whole name matches: the pelvis of
    /// a dying body lets it lie down. Every other limit holds there too.
    /// </summary>
    internal static IReadOnlyList<(string Names, string Joint, JointRange Range)> JointRangeExceptions { get; } =
    [
        ("^die-[a-z0-9-]+$", "pelvis",
            JointRanges["pelvis"] with { FlexMin = -90, FlexMax = 90, SideMin = -15, SideMax = 15 }),
    ];

    // The kinds of clip the fields belong to. A file does not say which one it is: it has to fit one of them.
    private static readonly string[] ClipTypes = ["gait", "hold", "idle", "air", "turn", "hit", "death", "swing", "skill"];

    private static readonly Lazy<HumanClipLibrary> s_shipped = new(() => new HumanClipLibrary(
        AssetPaths.Animation(Path.Combine("clips", "human")), Console.Error.WriteLine));

    // Null until every file has been read.
    private volatile Loaded? _loaded;
    private readonly int _files;

    internal HumanClipLibrary(string folder, Action<string> log)
    {
        string[] files;
        try
        {
            files = Directory.GetFiles(folder, "*.glb");
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Say(log, $"clips: cannot read {folder}: {failure.Message}");
            _loaded = Loaded.Nothing;
            return;
        }

        if (files.Length == 0)
        {
            Say(log, $"clips: no clip in {folder}");
            _loaded = Loaded.Nothing;
            return;
        }

        Array.Sort(files, StringComparer.Ordinal);
        _files = files.Length;
        _ = Task.Run(() => Load(files, log));
    }

    /// <summary>The shipped clips, read once per process and kept for every scene.</summary>
    internal static HumanClipLibrary Shipped => s_shipped.Value;

    /// <summary>Files still loading; 0 once every one is there or refused.</summary>
    public int Pending => _loaded is null ? _files : 0;

    /// <summary>The clip of a name, or of the fallback of a refused one; -1 when there is none or none yet.</summary>
    public int Find(string name)
    {
        if (_loaded is not { } loaded)
        {
            return -1;
        }

        if (loaded.Index.TryGetValue(name, out int clip))
        {
            return clip;
        }

        if (!loaded.Fallbacks.TryGetValue(name, out string? next))
        {
            return -1;
        }

        // As many steps as there are fallbacks ends a ring.
        for (int steps = 0; steps < loaded.Fallbacks.Count; steps++)
        {
            if (loaded.Index.TryGetValue(next, out clip))
            {
                return clip;
            }

            if (!loaded.Fallbacks.TryGetValue(next, out next))
            {
                break;
            }
        }

        return loaded.Index.GetValueOrDefault(LastResort, -1);
    }

    public string NameOf(int clip) => At(clip).Name;

    public float Length(int clip) => At(clip).Length;

    public float Speed(int clip) => At(clip).Speed;

    public bool Loops(int clip) => At(clip).Loops;

    /// <summary>Degrees from the facing, positive to the left; 0 for a clip that is no gait.</summary>
    public float Direction(int clip) => At(clip).Direction;

    /// <summary>The phase at which the left foot of a gait lands; the right one lands half a cycle later.</summary>
    public float Landing(int clip) => At(clip) is { Gait: true, Stances: [[var first, ..], _] } ? first.Start % 1f : 0f;

    /// <summary>The share of a gait's cycle each foot stands.</summary>
    public float StanceShare(int clip) =>
        At(clip) is { Gait: true, Stances: [[var first, ..], _] } ? first.End - first.Start : 1f;

    /// <summary>legs: led. The planted foot stays in the world and the velocity leads the next landing.</summary>
    public bool LegsLed(int clip) => At(clip).Led;

    /// <summary>
    /// Whether a foot (0 left, 1 right) stands at a phase of the clip. A foot the clip does not name is planted all the
    /// time, except in a gait.
    /// </summary>
    public bool InContact(int clip, int foot, float phase)
    {
        Clip data = At(clip);
        if (foot is not (0 or 1) || !float.IsFinite(phase))
        {
            return false;
        }

        if (data.Stances[foot] is not { } stances)
        {
            return !data.Gait;
        }

        float at = phase - MathF.Floor(phase);
        foreach ((float start, float end) in stances)
        {
            // An end past 1 runs on into the start of the clip.
            if ((at >= start && at <= end) || at + 1f <= end)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The pose at a time: a turn for every joint of the rig, the identity without a key, and the pelvis as an offset
    /// from rest. A loop wraps; any other clip stops at its ends. An additive clip gives what it adds to its first key:
    /// a turn to be applied after the pose below, for a forearm its flex and twist to be added to those of the pose.
    /// </summary>
    public void Sample(int clip, float seconds, Span<Quaternion> turns, out Vector3 pelvis)
    {
        Clip data = At(clip);
        int keys = data.Pelvis.Length;
        float time = float.IsFinite(seconds) ? seconds : 0f;
        int key = 0;
        float blend = 0f;
        if (keys > 1)
        {
            if (data.Loops)
            {
                time %= data.Length;
                time += time < 0f ? data.Length : 0f;
            }

            float at = Math.Clamp(time / data.Length, 0f, 1f) * (keys - 1);
            key = Math.Min((int)at, keys - 2);
            blend = at - key;
        }

        int next = Math.Min(key + 1, keys - 1);
        for (int joint = 0; joint < HumanJoints.Count; joint++)
        {
            turns[joint] = Quaternion.Slerp(
                data.Turns[(key * HumanJoints.Count) + joint], data.Turns[(next * HumanJoints.Count) + joint], blend);
        }

        pelvis = Vector3.Lerp(data.Pelvis[key], data.Pelvis[next], blend);
    }

    private Clip At(int clip) => _loaded!.Clips[clip];

    // A log that fails must not end the loading, or the clips would stay pending for good.
    private static void Say(Action<string> log, string message)
    {
        try
        {
            log(message);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
        }
    }

    private void Load(string[] files, Action<string> log)
    {
        List<Clip> clips = [];
        Dictionary<string, int> index = new(StringComparer.Ordinal);
        Dictionary<string, string> fallbacks = new(StringComparer.Ordinal);
        try
        {
            foreach (string file in files)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                byte[]? bytes = null;
                try
                {
                    Require(IsName(name), "the name is not of a-z, 0-9 and -");
                    Require(new FileInfo(file).Length <= MaxBytes, $"more than {MaxBytes} bytes");
                    bytes = File.ReadAllBytes(file);
                    Clip clip = Read(bytes, name);
                    index.Add(name, clips.Count);
                    clips.Add(clip);
                }
                catch (Exception failure) when (failure is not OutOfMemoryException)
                {
                    Say(log, $"clips: {name} is refused: {failure.Message}");
                    if (bytes is not null && DeclaredFallback(bytes) is { } fallback)
                    {
                        fallbacks[name] = fallback;
                    }
                }
            }

            // A file of its own wins over a mirrored clip, so these come last.
            foreach (Clip source in clips.ToArray())
            {
                if (source.Mirror is { } name && !index.ContainsKey(name))
                {
                    index.Add(name, clips.Count);
                    clips.Add(source.Mirrored(name));
                }
            }
        }
        finally
        {
            _loaded = new Loaded([.. clips], index, fallbacks);
        }
    }

    private static void Require(bool condition, string what)
    {
        if (!condition)
        {
            throw new FormatException(what);
        }
    }

    private static bool IsName(string? name) =>
        !string.IsNullOrEmpty(name) && name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    // The two chunks of a binary glTF. Whole asks for the length the header names, which a cut file does not have.
    private static (ReadOnlyMemory<byte> Json, ReadOnlyMemory<byte> Binary) Chunks(byte[] file, bool whole)
    {
        ReadOnlySpan<byte> bytes = file;
        Require(bytes.Length >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == GlbMagic
            && BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) == 2, "not a binary glTF 2");
        Require(!whole || BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]) == bytes.Length, "cut short or too long");
        uint text = BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]) == JsonChunk && text <= bytes.Length - 20,
            "no JSON chunk");
        ReadOnlyMemory<byte> json = file.AsMemory(20, (int)text);
        int at = 20 + (int)text;
        if (!whole)
        {
            return (json, default);
        }

        Require(bytes.Length - at >= 8 && BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 4)..]) == BinaryChunk,
            "no binary chunk");
        uint data = BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);
        Require(data <= bytes.Length - at - 8, "the binary chunk is cut short");
        return (json, file.AsMemory(at + 8, (int)data));
    }

    // What a refused file still says about the clip to use instead.
    private static string? DeclaredFallback(byte[] file)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(Chunks(file, whole: false).Json);
            string? name = document.RootElement.GetProperty("animations")[0].GetProperty("extras")
                .GetProperty(ExtrasKey).GetProperty("fallback").GetString();
            return IsName(name) ? name : null;
        }
        catch (Exception failure) when (failure is FormatException or JsonException or InvalidOperationException
            or KeyNotFoundException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static Clip Read(byte[] file, string name)
    {
        (ReadOnlyMemory<byte> json, ReadOnlyMemory<byte> binary) = Chunks(file, whole: true);
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        foreach (string more in (string[])["meshes", "skins", "materials", "textures", "images"])
        {
            Require(!root.TryGetProperty(more, out _), $"holds {more}, not only a skeleton");
        }

        Require(root.GetProperty("animations").GetArrayLength() == 1, "needs exactly one animation");
        JsonElement animation = root.GetProperty("animations")[0];
        Require(animation.GetProperty("name").GetString() == name, "the animation is not named like the file");

        int[] nodes = Nodes(root.GetProperty("nodes"));
        JsonElement samplers = animation.GetProperty("samplers");
        float[]? times = null;
        Dictionary<int, float[]> rotations = [], places = [];
        foreach (JsonElement channel in animation.GetProperty("channels").EnumerateArray())
        {
            JsonElement sampler = samplers[channel.GetProperty("sampler").GetInt32()];
            int joint = nodes[channel.GetProperty("target").GetProperty("node").GetInt32()];
            string joined = HumanJoints.Names[joint];
            string? path = channel.GetProperty("target").GetProperty("path").GetString();
            Require(!sampler.TryGetProperty("interpolation", out JsonElement how) || how.GetString() == "LINEAR",
                $"{joined}: keys are not LINEAR");

            float[] clock = Values(root, binary, sampler.GetProperty("input").GetInt32(), "SCALAR", 1);
            if (times is null)
            {
                CheckTimes(clock);
                times = clock;
            }

            Require(clock.AsSpan().SequenceEqual(times), "tracks are on different time grids");
            bool turns = path == "rotation";
            Require(turns || (path == "translation" && (joined == HumanJoints.Pelvis || joined == HumanJoints.Root)),
                $"{joined}: a {path} track");
            Require(!NeverKeyed.Any(n => joined == n || joined.StartsWith(n + "-", StringComparison.Ordinal)),
                $"{joined} is computed and never keyed");
            float[] values = Values(root, binary, sampler.GetProperty("output").GetInt32(), turns ? "VEC4" : "VEC3", turns ? 4 : 3);
            Require(values.Length == times.Length * (turns ? 4 : 3), $"{joined}: another number of keys");
            Require(values.All(float.IsFinite), $"{joined}: a key is not finite");
            Require((turns ? rotations : places).TryAdd(joint, values), $"{joined} has two {path} tracks");
        }

        int pelvisJoint = HumanJoints.IndexOf(HumanJoints.Pelvis);
        Require(times is not null && places.ContainsKey(pelvisJoint), "no track of the pelvis");

        JsonElement meta = animation.GetProperty("extras").GetProperty(ExtrasKey);
        CheckFacts(meta, times);
        bool loops = meta.GetProperty("kind").GetString() == "loop";

        int keys = times.Length;
        Quaternion[] dense = new Quaternion[keys * HumanJoints.Count];
        Array.Fill(dense, Quaternion.Identity);
        foreach ((int joint, float[] values) in rotations)
        {
            for (int key = 0; key < keys; key++)
            {
                Quaternion turn = new(values[4 * key], values[(4 * key) + 1], values[(4 * key) + 2], values[(4 * key) + 3]);
                // Built only when thrown: these run for every joint at every key.
                if (MathF.Abs(turn.Length - 1f) > UnitSlack)
                {
                    throw new FormatException($"{HumanJoints.Names[joint]} has a turn that is not unit");
                }

                if (key > 0 && Dot(turn, dense[((key - 1) * HumanJoints.Count) + joint]) < -1e-6f)
                {
                    throw new FormatException($"{HumanJoints.Names[joint]} has neighbours of opposite sign");
                }

                dense[(key * HumanJoints.Count) + joint] = turn;
            }

            Require(!loops || Repeats(values, 4), $"the loop of {HumanJoints.Names[joint]} does not end as it starts");
        }

        Vector3 rest = LocalRest(pelvisJoint);
        float[] moved = places[pelvisJoint];
        Require(!loops || Repeats(moved, 3), "the loop of the pelvis does not end as it starts");
        Vector3[] pelvis = [.. Enumerable.Range(0, keys)
            .Select(k => new Vector3(moved[3 * k], moved[(3 * k) + 1], moved[(3 * k) + 2]) - rest)];

        CheckRoot(meta, rotations, places, loops);
        // The limits are those of the stored poses, before an additive clip is turned into differences.
        CheckRanges(name, rotations.Keys, dense, keys);
        if (meta.GetProperty("kind").GetString() == "additive")
        {
            TakeFirstKeyOff(dense, pelvis);
        }

        return new Clip(
            name,
            times[^1],
            meta.TryGetProperty("speed", out JsonElement speed) ? speed.GetSingle() : 0f,
            meta.TryGetProperty("direction", out JsonElement direction) ? direction.GetSingle() : 0f,
            meta.TryGetProperty("legs", out JsonElement legs) && legs.GetString() == "led",
            loops,
            meta.TryGetProperty("speed", out _),
            meta.TryGetProperty("mirror", out JsonElement mirror) ? mirror.GetString() : null,
            [Stances(meta, Feet[0]), Stances(meta, Feet[1])],
            dense,
            pelvis);
    }

    // An additive clip is stored as whole poses. A forearm is a hinge with a twist: the two angles are taken apart, or
    // the difference of two twisted forearms would bend the elbow sideways.
    private static void TakeFirstKeyOff(Quaternion[] dense, Vector3[] pelvis)
    {
        for (int joint = 0; joint < HumanJoints.Count; joint++)
        {
            bool forearm = HumanJoints.Names[joint] is HumanJoints.ForearmL or HumanJoints.ForearmR;
            Quaternion first = dense[joint];
            (float firstFlex, _, float firstTwist) = SwingTwist(first);
            Quaternion undone = Quaternion.Invert(first);
            for (int i = joint; i < dense.Length; i += HumanJoints.Count)
            {
                if (forearm)
                {
                    (float flex, _, float twist) = SwingTwist(dense[i]);
                    dense[i] = Hinge(flex - firstFlex, twist - firstTwist);
                }
                else
                {
                    dense[i] = (undone * dense[i]).Normalized();
                }
            }
        }

        Vector3 rest = pelvis[0];
        for (int key = 0; key < pelvis.Length; key++)
        {
            pelvis[key] -= rest;
        }
    }

    // A flex about X after a twist about Y, in degrees.
    private static Quaternion Hinge(float flex, float twist) =>
        Quaternion.FromAxisAngle(Vector3.UnitX, MathHelper.DegreesToRadians(flex))
        * Quaternion.FromAxisAngle(Vector3.UnitY, MathHelper.DegreesToRadians(twist));

    // The joint of every node, after checking that the nodes are the rig's own joints, at rest. A joint that no track
    // moves does no harm.
    private static int[] Nodes(JsonElement nodes)
    {
        int count = nodes.GetArrayLength();
        Require(count <= HumanJoints.Count, "more nodes than the rig has joints");
        int[] joints = new int[count];
        int[] above = new int[count];
        Array.Fill(above, -1);
        for (int i = 0; i < count; i++)
        {
            string? name = nodes[i].GetProperty("name").GetString();
            joints[i] = name is null ? -1 : HumanJoints.IndexOf(name);
            Require(joints[i] >= 0, $"{name} is not a joint of the rig");
            Require(Array.IndexOf(joints, joints[i], 0, i) < 0, $"two nodes are {name}");
        }

        for (int i = 0; i < count; i++)
        {
            if (nodes[i].TryGetProperty("children", out JsonElement children))
            {
                foreach (JsonElement child in children.EnumerateArray())
                {
                    int at = child.GetInt32();
                    Require(above[at] < 0, "a node has two parents");
                    above[at] = i;
                }
            }
        }

        for (int i = 0; i < count; i++)
        {
            JsonElement node = nodes[i];
            string name = HumanJoints.Names[joints[i]];
            Require((above[i] < 0 ? -1 : joints[above[i]]) == HumanJoints.Parents[joints[i]], $"{name} hangs under the wrong node");
            Require(!node.TryGetProperty("mesh", out _) && !node.TryGetProperty("skin", out _)
                && !node.TryGetProperty("camera", out _) && !node.TryGetProperty("matrix", out _), $"{name} is more than a joint");
            Require(Is(node, "rotation", [0, 0, 0, 1]) && Is(node, "scale", [1, 1, 1]), $"{name} is turned or scaled at rest");
            Vector3 rest = LocalRest(joints[i]);
            float[] at = node.TryGetProperty("translation", out JsonElement translation)
                ? [.. translation.EnumerateArray().Select(v => v.GetSingle())]
                : [0, 0, 0];
            Require(at.Length == 3 && (new Vector3(at[0], at[1], at[2]) - rest).Length <= PlaceSlack, $"{name} is not where the rig has it");
        }

        return joints;
    }

    private static bool Is(JsonElement node, string property, float[] expected) =>
        !node.TryGetProperty(property, out JsonElement value)
        || value.EnumerateArray().Select(v => v.GetSingle()).SequenceEqual(expected);

    private static Vector3 LocalRest(int joint) => HumanJoints.Parents[joint] is var parent && parent < 0
        ? HumanJoints.RestPositions[joint]
        : HumanJoints.RestPositions[joint] - HumanJoints.RestPositions[parent];

    private static float[] Values(JsonElement root, ReadOnlyMemory<byte> binary, int index, string type, int width)
    {
        JsonElement accessor = root.GetProperty("accessors")[index];
        Require(accessor.GetProperty("componentType").GetInt32() == FloatComponent
            && accessor.GetProperty("type").GetString() == type && !accessor.TryGetProperty("sparse", out _),
            $"accessor {index} is not plain floats of {type}");
        int count = accessor.GetProperty("count").GetInt32();
        Require(count >= 1 && count <= MaxKeys, $"1 to {MaxKeys} keys");

        JsonElement view = root.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
        Require(view.GetProperty("buffer").GetInt32() == 0
            && (!view.TryGetProperty("byteStride", out JsonElement stride) || stride.GetInt32() == width * 4),
            $"accessor {index} is not packed in the file's buffer");
        long start = Offset(view), length = view.GetProperty("byteLength").GetInt32(), offset = Offset(accessor);
        int size = count * width * 4;
        Require(start >= 0 && offset >= 0 && offset + size <= length && start + length <= binary.Length,
            $"accessor {index} reads past the end");

        ReadOnlySpan<byte> bytes = binary.Span.Slice((int)(start + offset), size);
        float[] values = new float[count * width];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes[(i * 4)..]);
        }

        return values;

        static int Offset(JsonElement element) =>
            element.TryGetProperty("byteOffset", out JsonElement value) ? value.GetInt32() : 0;
    }

    private static void CheckTimes(float[] times)
    {
        Require(times.All(float.IsFinite) && times[0] == 0f, "times do not start at 0");
        float last = times[^1];
        Require(last <= MaxSeconds + TimeSlack, $"longer than {MaxSeconds} s");
        for (int i = 1; i < times.Length; i++)
        {
            Require(times[i] > times[i - 1], "times do not ascend");
            Require(MathF.Abs(times[i] - (last * i / (times.Length - 1))) <= TimeSlack, "keys are not on a uniform grid");
        }
    }

    private static void CheckFacts(JsonElement meta, float[] times)
    {
        HashSet<string> present = new(StringComparer.Ordinal);
        foreach (JsonProperty field in meta.EnumerateObject())
        {
            Require(present.Add(field.Name), $"{field.Name} twice");
            JsonElement value = field.Value;
            if (field.Name == "contacts")
            {
                foreach (JsonProperty foot in value.EnumerateObject())
                {
                    Require(Feet.Contains(foot.Name, StringComparer.Ordinal),
                        $"contacts names a foot '{foot.Name}', not {string.Join(" or ", Feet)}");
                }
            }

            bool good = field.Name switch
            {
                "version" => value.TryGetInt32(out int version) && version == Version,
                "kind" => Kinds.Contains(value.GetString()),
                "layer" => Layers.Contains(value.GetString()),
                "grip" => value.GetString() is "both" or "main",
                "legs" => value.GetString() is "gait" or "clip" or "led",
                "chest" => value.GetString() is "rig",
                "speed" or "direction" or "strike" or "chainAt" or "settleAt" or "length" => float.IsFinite(value.GetSingle()),
                "marks" => Ascending([.. value.EnumerateArray().Select(v => v.GetSingle())]),
                "contacts" => value.EnumerateObject().All(foot => foot.Value.EnumerateArray().All(IsStance)),
                "fallback" or "mirror" => IsName(value.GetString()),
                _ => false,
            };
            Require(good, Fields.Contains(field.Name) ? $"{field.Name} is {value.GetRawText()}" : $"unknown field {field.Name}");
        }

        Require(ClipTypes.Any(type => present.All(field => BelongsTo(field, type)) && RequiredOf(type).All(present.Contains)),
            "no kind of clip has these fields");
        Require(!(meta.TryGetProperty("legs", out JsonElement legs) && legs.GetString() == "led") || present.Contains("contacts"),
            "led legs need contacts");
        Require(!present.Contains("chainAt") || present.Contains("settleAt"), "a chained swing needs settleAt");
        foreach (string moment in (string[])["strike", "chainAt"])
        {
            if (meta.TryGetProperty(moment, out JsonElement at))
            {
                float seconds = at.GetSingle();
                Require(times.Any(t => MathF.Abs(t - seconds) <= TimeSlack), $"no key lies on {moment}");
            }
        }

        static bool Ascending(float[] marks) =>
            marks.Length > 0 && marks.All(float.IsFinite) && marks.Zip(marks.Skip(1)).All(p => p.First < p.Second);

        static bool IsStance(JsonElement stance)
        {
            if (stance.GetArrayLength() != 2)
            {
                return false;
            }

            float start = stance[0].GetSingle(), end = stance[1].GetSingle();
            return start >= 0f && start <= 1f && start <= end && float.IsFinite(end);
        }
    }

    private static bool BelongsTo(string field, string type) => field switch
    {
        "speed" or "direction" => type == "gait",
        "strike" or "chainAt" or "settleAt" or "length" => type == "swing",
        "marks" or "legs" => type == "skill",
        "chest" => type is "swing" or "skill" or "hold",
        _ => true,
    };

    private static string[] RequiredOf(string type) => type switch
    {
        "gait" => ["version", "kind", "layer", "speed", "direction", "contacts"],
        "swing" => ["version", "kind", "layer", "strike"],
        "air" or "turn" => ["version", "kind", "layer", "contacts"],
        _ => ["version", "kind", "layer"],
    };

    // Only a skill moves or turns the root, and it leaves it where it found it.
    private static void CheckRoot(
        JsonElement meta, Dictionary<int, float[]> rotations, Dictionary<int, float[]> places, bool loops)
    {
        int root = HumanJoints.IndexOf(HumanJoints.Root);
        bool moves = places.TryGetValue(root, out float[]? way);
        bool turns = rotations.TryGetValue(root, out float[]? turn);
        if (!moves && !turns)
        {
            return;
        }

        Require(meta.TryGetProperty("marks", out _), "only a clip with marks moves or turns the root");
        if (way is not null)
        {
            for (int i = 0; i < way.Length; i += 3)
            {
                Require(double.Hypot(way[i], way[i + 2]) <= RootSide + PlaceSlack, "the root goes too far sideways");
                Require(way[i + 1] >= RootMin - PlaceSlack && way[i + 1] <= RootUp + PlaceSlack, "the root goes too high or too low");
            }

            Require(way[..3].Concat(way[^3..]).All(v => MathF.Abs(v) <= PlaceSlack), "the root does not start and end at rest");
            Require(!loops || Repeats(way, 3), "the loop of the root does not end as it starts");
        }

        if (turn is not null)
        {
            // The dot product of two turns is the cosine of half the angle between them.
            float least = MathF.Cos(MathHelper.DegreesToRadians((float)RootTurnPerKey - DegreeSlack) / 2f);
            for (int i = 4; i < turn.Length; i += 4)
            {
                float dot = (turn[i] * turn[i - 4]) + (turn[i + 1] * turn[i - 3]) + (turn[i + 2] * turn[i - 2]) + (turn[i + 3] * turn[i - 1]);
                Require(MathF.Abs(dot) > least, "the root turns too fast");
            }

            Require(new Vector3(turn[0], turn[1], turn[2]).Length <= UnitSlack
                && new Vector3(turn[^4], turn[^3], turn[^2]).Length <= UnitSlack, "the root does not start and end at rest");
        }
    }

    private static JointRange RangeOf(string clip, string joint)
    {
        foreach ((string names, string excepted, JointRange range) in JointRangeExceptions)
        {
            if (joint == excepted && Regex.IsMatch(clip, names))
            {
                return range;
            }
        }

        return JointRanges[joint];
    }

    private static void CheckRanges(string clip, IEnumerable<int> turned, Quaternion[] dense, int keys)
    {
        List<(int Joint, JointRange Range, float Sign, bool Spine)> ranged = [];
        foreach (int joint in turned)
        {
            string name = HumanJoints.Names[joint];
            bool sided = name.EndsWith("-l", StringComparison.Ordinal) || name.EndsWith("-r", StringComparison.Ordinal);
            string both = sided ? name[..^2] : name;
            if (JointRanges.ContainsKey(both))
            {
                JointRange range = RangeOf(clip, both);
                float sign = name.EndsWith("-r", StringComparison.Ordinal) ? -1f : 1f;
                ranged.Add((joint, range, sign, name is HumanJoints.Spine1 or HumanJoints.Spine2));
            }
        }

        for (int key = 0; key < keys; key++)
        {
            Vector3 spine = default;
            foreach ((int joint, JointRange range, float sign, bool isSpine) in ranged)
            {
                (float flex, float side, float twist) = SwingTwist(dense[(key * HumanJoints.Count) + joint]);
                if (!Within(flex, range.FlexMin, range.FlexMax) || !Within(sign * side, range.SideMin, range.SideMax)
                    || !Within(sign * twist, range.TwistMin, range.TwistMax))
                {
                    throw new FormatException($"{HumanJoints.Names[joint]} turns further than the joint may");
                }

                if (isSpine)
                {
                    spine += new Vector3(flex, side, twist);
                }
            }

            Require(MathF.Abs(spine.Z) <= SpineTwist + DegreeSlack, "the two spine joints twist too far together");
            Require(spine.Xy.Length <= SpineBend + DegreeSlack, "the two spine joints bend too far together");
        }

        static bool Within(float degrees, float low, float high) => degrees >= low - DegreeSlack && degrees <= high + DegreeSlack;
    }

    // Degrees of a turn as a swing about X and Z after a twist about Y.
    private static (float Flex, float Side, float Twist) SwingTwist(Quaternion turn)
    {
        float scale = (turn.W < 0f ? -1f : 1f) / turn.Length;
        float x = turn.X * scale, y = turn.Y * scale, z = turn.Z * scale, w = turn.W * scale;
        float length = MathF.Sqrt((y * y) + (w * w));
        (float ty, float tw) = length > 1e-9f ? (y / length, w / length) : (0f, 1f);
        float sx = (x * tw) + (z * ty), sz = (z * tw) - (x * ty), sw = (w * tw) + (y * ty);
        float across = MathF.Sqrt((sx * sx) + (sz * sz));
        float per = across > 1e-12f ? MathHelper.RadiansToDegrees(2f * MathF.Atan2(across, sw)) / across : 0f;
        return (sx * per, sz * per, MathHelper.RadiansToDegrees(2f * MathF.Atan2(ty, tw)));
    }

    private static float Dot(Quaternion a, Quaternion b) => Vector3.Dot(a.Xyz, b.Xyz) + (a.W * b.W);

    private static bool Repeats(float[] values, int width)
    {
        for (int i = 0; i < width; i++)
        {
            if (MathF.Abs(values[values.Length - width + i] - values[i]) > UnitSlack)
            {
                return false;
            }
        }

        return true;
    }

    private static (float Start, float End)[]? Stances(JsonElement meta, string foot) =>
        meta.TryGetProperty("contacts", out JsonElement contacts) && contacts.TryGetProperty(foot, out JsonElement stances)
            ? [.. stances.EnumerateArray().Select(s => (s[0].GetSingle(), s[1].GetSingle()))]
            : null;

    private sealed record Loaded(Clip[] Clips, Dictionary<string, int> Index, Dictionary<string, string> Fallbacks)
    {
        public static Loaded Nothing { get; } = new([], [], []);
    }

    // Turns holds a turn for every joint of the rig at every key, key by key. Stances is null for a foot not named.
    private sealed record Clip(
        string Name,
        float Length,
        float Speed,
        float Direction,
        bool Led,
        bool Loops,
        bool Gait,
        string? Mirror,
        (float Start, float End)[]?[] Stances,
        Quaternion[] Turns,
        Vector3[] Pelvis)
    {
        /// <summary>The same movement with left and right swapped, under another name.</summary>
        public Clip Mirrored(string name)
        {
            int[] other = [.. HumanJoints.Names.Select(joint => HumanJoints.IndexOf(
                joint.EndsWith("-l", StringComparison.Ordinal) ? joint[..^2] + "-r"
                : joint.EndsWith("-r", StringComparison.Ordinal) ? joint[..^2] + "-l"
                : joint))];
            Quaternion[] turns = new Quaternion[Turns.Length];
            for (int i = 0; i < Turns.Length; i++)
            {
                int joint = i % HumanJoints.Count;
                Quaternion turn = Turns[i];
                turns[i - joint + other[joint]] = new Quaternion(turn.X, -turn.Y, -turn.Z, turn.W);
            }

            return this with
            {
                Name = name,
                Direction = -Direction,
                Mirror = null,
                Stances = [Stances[1], Stances[0]],
                Turns = turns,
                Pelvis = [.. Pelvis.Select(p => new Vector3(-p.X, p.Y, p.Z))],
            };
        }
    }
}
