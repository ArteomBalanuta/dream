using OpenTK.Mathematics;
using SharpGLTF.Schema2;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Clips;

// The parts of a figure a clip is measured by. Left and right are the figure's own.
internal enum Part
{
    Pelvis, Chest, Head, LeftHand, RightHand, LeftElbow, RightElbow, LeftShoulder, RightShoulder,
    LeftFoot, RightFoot, LeftKnee, RightKnee, LeftHip, RightHip
}

// The clips of a shipped .glb by the paths of the joints, in the file's own measure and without a graphics context.
// Joints are found by what they are called, in the way of today's skeleton and of the usual ones.
internal sealed class ClipFile
{
    private static readonly Dictionary<Part, string[]> Names = new()
    {
        [Part.Pelvis] = ["pelvis", "hips", "hip"],
        [Part.Chest] = ["chest", "spine2", "spine-2", "spine_02", "torso", "spine1", "spine"],
        [Part.Head] = ["head"],
        [Part.LeftHand] = ["hand", "wrist"], [Part.RightHand] = ["hand", "wrist"],
        [Part.LeftElbow] = ["forearm", "lowerarm", "elbow"], [Part.RightElbow] = ["forearm", "lowerarm", "elbow"],
        [Part.LeftShoulder] = ["upperarm", "shoulder", "arm"], [Part.RightShoulder] = ["upperarm", "shoulder", "arm"],
        [Part.LeftFoot] = ["foot", "ankle"], [Part.RightFoot] = ["foot", "ankle"],
        [Part.LeftKnee] = ["shin", "calf", "lowerleg", "knee"], [Part.RightKnee] = ["shin", "calf", "lowerleg", "knee"],
        [Part.LeftHip] = ["thigh", "upperleg", "leg"], [Part.RightHip] = ["thigh", "upperleg", "leg"]
    };

    private readonly string _id;
    private readonly ModelRoot _model;
    private readonly Animation _clip;
    private readonly Dictionary<Part, Node> _joints = [];

    // clip: the name of the clip in a file of several; null for a file that holds one.
    public ClipFile(string id, string path, string? clip = null)
    {
        _id = id;
        Assert.True(File.Exists(path), $"{id}: there is no {path}");
        _model = ModelRoot.Load(path, new ReadSettings { Validation = SharpGLTF.Validation.ValidationMode.Skip });
        Name = Path.GetFileNameWithoutExtension(path);
        Assert.True(_model.LogicalAnimations.Count > 0, $"{id}: {Name} holds no clip");
        Animation? found = clip == null ? _model.LogicalAnimations[0] : _model.LogicalAnimations.FirstOrDefault(a => a.Name == clip);
        Assert.True(found != null, $"{id}: {Name} has no clip {clip}, only {string.Join(", ", _model.LogicalAnimations.Select(a => a.Name))}");
        _clip = found!;
    }

    public string Name { get; }

    public float Seconds => _clip.Duration;

    public IEnumerable<string> Joints => _model.LogicalNodes.Select(node => node.Name ?? "");

    // Which joints the clip has keys for, and with how many.
    public IReadOnlyDictionary<string, int> Keyed => _clip.Channels.GroupBy(c => c.TargetNode.Name ?? "")
        .ToDictionary(g => g.Key, g => g.Count());

    // The place of a joint at a time of the clip.
    public Vector3 At(Part part, float seconds)
    {
        System.Numerics.Vector3 at = Joint(part).GetWorldMatrix(_clip, seconds).Translation;
        return new Vector3(at.X, at.Y, at.Z);
    }

    // Where a joint's own axis points at a time of the clip: UnitZ of the chest is how the chest faces in a figure that
    // looks along +Z at rest. Compare with rest.
    public Vector3 Axis(Part part, Vector3 axis, float seconds)
    {
        System.Numerics.Vector3 turned = System.Numerics.Vector3.TransformNormal(
            new System.Numerics.Vector3(axis.X, axis.Y, axis.Z), Joint(part).GetWorldMatrix(_clip, seconds));
        return new Vector3(turned.X, turned.Y, turned.Z).Normalized();
    }

    // Metres of the file per second, over a short step around that time.
    public float Speed(Part part, float seconds, float step = 1f / 64f) =>
        (At(part, MathF.Min(seconds + step, Seconds)) - At(part, MathF.Max(seconds - step, 0f))).Length
        / MathF.Max(MathF.Min(seconds + step, Seconds) - MathF.Max(seconds - step, 0f), 1e-6f);

    // From the lowest joint to the head at the start of the clip: divide by it to compare figures of two files.
    public float Height => MathF.Max(
        At(Part.Head, 0f).Y - _model.LogicalNodes.Min(node => node.GetWorldMatrix(_clip, 0f).Translation.Y), 1e-3f);

    private Node Joint(Part part)
    {
        if (_joints.TryGetValue(part, out Node? known))
        {
            return known;
        }

        bool? left = part.ToString() is var name && name.StartsWith("Left", StringComparison.Ordinal) ? true
            : name.StartsWith("Right", StringComparison.Ordinal) ? false : null;
        foreach (string wanted in Names[part])
        {
            Node? found = _model.LogicalNodes.FirstOrDefault(node => Is(node.Name ?? "", wanted, left));
            if (found != null)
            {
                return _joints[part] = found;
            }
        }

        throw new Xunit.Sdk.XunitException($"{_id}: {Name} has no joint that reads as {part}, only {string.Join(", ", Joints)}");
    }

    private static bool Is(string joint, string wanted, bool? left)
    {
        string[] words = System.Text.RegularExpressions.Regex.Replace(joint, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant().Split('-', '_', '.', ' ', ':');
        if (words.Contains("half") || words.Contains("twist") || words.Contains("end"))
        {
            return false;
        }

        bool isLeft = words.Contains("l") || words.Contains("left");
        bool isRight = words.Contains("r") || words.Contains("right");
        string plain = string.Concat(words.Where(w => w is not ("l" or "r" or "left" or "right")));
        return plain == wanted.Replace("-", "").Replace("_", "") && (left == null ? !isLeft && !isRight : left.Value ? isLeft : isRight);
    }
}
