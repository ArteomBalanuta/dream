using System.Numerics;
using System.Text.Json.Nodes;
using Dream.Tests.Integration;
using SharpGLTF.Schema2;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Poses;

// The table from skill to clip (dream/animations/actions.json, as graphics-overhaul lays it out), the clips it names
// (dream/animations/clips/human/<name>.glb) and the skeleton's contract file they are posed on.
internal sealed class SkillClips
{
    public static readonly string[] Eight =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
    ];

    private const string TablePath = "dream/animations/actions.json";
    private const string RigPath = "tools/ui-assets/contracts/human_rig.json";

    private readonly string _id;
    private readonly JsonObject _table;
    private readonly Dictionary<string, IReadOnlyList<Pose>> _clips = [];

    public SkillClips(string id)
    {
        _id = id;
        _table = Read(TablePath);
    }

    public IEnumerable<string> Kinds => Section("kinds").Select(kind => kind.Key);

    // The kinds that are a weapon: not bare hands, and not what only the other hand holds.
    public IReadOnlyList<string> WeaponKinds => [.. Kinds.Where(kind => kind is not ("unarmed" or "shield" or "light"))];

    public bool LeftHanded(string kind) => (string?)Section("kinds")[kind]?["hand"] == "left";

    // The kind the table gives a held model; null when it has none.
    public string? KindOf(string visualId) => (string?)Section("items")[visualId];

    // Every clip a skill's row names, whatever for.
    public IReadOnlyList<string> Variants(string skill) =>
        [.. Row(skill).Where(entry => entry.Value is JsonValue value && value.TryGetValue<string>(out _))
            .Select(entry => (string)entry.Value!).Distinct()];

    // The clip a figure with this kind of weapon plays: the kind's own, else its way of carrying, else the one for any.
    public string ClipFor(string skill, string kind)
    {
        JsonObject row = Row(skill);
        JsonNode? entry = Section("kinds")[kind];
        Assert.True(entry != null, $"{_id}: {TablePath} has no kind {kind}");
        string? clip = (string?)(row[kind] ?? row[(string?)entry!["carry"] ?? ""] ?? row["any"]);
        Assert.True(clip != null, $"{_id}: the row of {skill} names no clip for {kind}");
        return clip!;
    }

    // The clip's poses, one for every tick.
    public IReadOnlyList<Pose> Poses(string clip)
    {
        if (_clips.TryGetValue(clip, out IReadOnlyList<Pose>? known))
        {
            return known;
        }

        string path = Path.Combine(RepoRoot.Find(), "dream", "animations", "clips", "human", clip + ".glb");
        Assert.True(File.Exists(path), $"{_id}: {TablePath} names the clip {clip}, and there is no {path}");
        ModelRoot model = ModelRoot.Load(path, new ReadSettings { Validation = SharpGLTF.Validation.ValidationMode.Skip });
        Assert.True(model.LogicalAnimations.Count > 0, $"{_id}: {clip}.glb holds no clip");
        Animation animation = model.LogicalAnimations[0];
        Dictionary<string, Node> nodes = model.LogicalNodes.ToDictionary(node => node.Name);
        Skeleton skeleton = new(Read(RigPath));
        int ticks = Math.Max((int)MathF.Ceiling(animation.Duration * 64f), 1);
        return _clips[clip] = [.. Enumerable.Range(0, ticks + 1)
            .Select(tick => skeleton.Pose(nodes, animation, MathF.Min(tick / 64f, animation.Duration)))];
    }

    private JsonObject Row(string skill)
    {
        JsonObject? row = Section("skills")[skill] as JsonObject;
        Assert.True(row != null, $"{_id}: {TablePath} has no row for {skill}, only for {string.Join(", ", Section("skills").Select(r => r.Key))}");
        return row!;
    }

    private JsonObject Section(string name)
    {
        Assert.True(_table[name] is JsonObject, $"{_id}: {TablePath} has no {name}");
        return (JsonObject)_table[name]!;
    }

    private JsonObject Read(string relative)
    {
        string path = Path.Combine(RepoRoot.Find(), relative);
        Assert.True(File.Exists(path), $"{_id}: there is no {relative}");
        return (JsonObject)JsonNode.Parse(File.ReadAllText(path))!;
    }

    // The joints of the contract file. Its joints are not turned at rest, so a bone's turn is what the clip gives it.
    private sealed class Skeleton(JsonObject rig)
    {
        private readonly float _units = (float)rig["unitsPerMetre"]!;

        public Pose Pose(IReadOnlyDictionary<string, Node> nodes, Animation animation, float seconds)
        {
            Dictionary<string, (Vector3 At, Quaternion Turn, Vector3 Home)> joints = [];
            foreach (JsonNode? joint in rig["joints"]!.AsArray())
            {
                string name = (string)joint!["name"]!;
                string? parent = (string?)joint["parent"];
                Vector3 rest = Point(joint["at"]!);
                (Vector3 At, Quaternion Turn, Vector3 Home) above = parent == null ? (Vector3.Zero, Quaternion.Identity, Vector3.Zero) : joints[parent];
                Vector3 local = rest - above.Home;
                Quaternion turn = Quaternion.Identity;
                if (nodes.TryGetValue(name, out Node? node))
                {
                    SharpGLTF.Transforms.AffineTransform now = node.GetLocalTransform(animation, seconds).GetDecomposed();
                    local = now.Translation;
                    turn = now.Rotation;
                }

                joints[name] = (above.At + Vector3.Transform(local, above.Turn), Quaternion.Concatenate(turn, above.Turn), rest);
            }

            Vector3 At(string name) => joints[name].At / _units;
            Limb Limb(string top, string middle, string end, Vector3 hinge) =>
                new(At(top), At(middle), At(end), Vector3.Transform(hinge, joints[top].Turn));
            (Vector3, Vector3) Grip(string side)
            {
                JsonNode socket = rig["sockets"]!.AsArray().First(s => (string)s!["name"]! == "grip-" + side)!;
                var hand = joints["hand-" + side];
                Vector3 at = hand.At + Vector3.Transform(Point(socket["at"]!) - hand.Home, hand.Turn);
                return (at / _units, Vector3.Transform(Vector3.UnitZ, hand.Turn));
            }

            (Vector3 leftGrip, Vector3 leftAlong) = Grip("l");
            (Vector3 rightGrip, Vector3 rightAlong) = Grip("r");
            return new Pose(
                At("pelvis"), At("head"),
                Limb("upperarm-l", "forearm-l", "hand-l", -Vector3.UnitX),
                Limb("upperarm-r", "forearm-r", "hand-r", -Vector3.UnitX),
                Limb("thigh-l", "shin-l", "foot-l", Vector3.UnitX),
                Limb("thigh-r", "shin-r", "foot-r", Vector3.UnitX),
                leftGrip, leftAlong, rightGrip, rightAlong);
        }

        private static Vector3 Point(JsonNode at) => new((float)at[0]!, (float)at[1]!, (float)at[2]!);
    }
}

// What is wrong with the clips of the eight skills for some kinds of weapon, one line per skill, kind and fault.
internal static class Looks
{
    // Metres from the grip to the tip: own reading. A bow's stave has no tip to point anywhere, so only its grip is asked.
    private static float Length(string kind) => kind switch
    {
        "dagger" => 0.3f,
        "one-hand-blade" => 0.75f,
        "one-hand-heavy" => 0.65f,
        "two-hand-blade" => 1.2f,
        "two-hand-heavy" => 1.1f,
        "spear" => 1.2f,
        "staff" => 0.8f,
        "bow" => 0f,
        _ => 0.6f
    };

    public static void Right(string id, SkillClips clips, IReadOnlyList<string> kinds)
    {
        List<string> wrong = [];
        foreach (string skill in SkillClips.Eight)
        {
            foreach (string kind in kinds)
            {
                string clip = clips.ClipFor(skill, kind);
                IReadOnlyList<Pose> poses = clips.Poses(clip);
                Dictionary<string, (int Tick, string Fault, int Count)> found = [];
                for (int tick = 0; tick < poses.Count; tick++)
                {
                    foreach (string fault in Figure.Faults(poses[tick], Length(kind), clips.LeftHanded(kind), kind == "unarmed"))
                    {
                        string what = fault.Split(" (")[0];
                        found[what] = found.TryGetValue(what, out var seen) ? (seen.Tick, seen.Fault, seen.Count + 1) : (tick, fault, 1);
                    }
                }

                wrong.AddRange(found.Values.Select(f => $"{skill} with {kind} ({clip}): {f.Fault}, from tick {f.Tick}, in {f.Count} of {poses.Count} ticks"));
            }
        }

        Assert.True(wrong.Count == 0, $"{id}: {wrong.Count} faults in the poses:\n{string.Join("\n", wrong)}");
    }
}
