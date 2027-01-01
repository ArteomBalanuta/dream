using System.Text.Json;
using OpenTK.Mathematics;
using Xunit;
using Dream.Rendering.Contracts;
using Dream.Rendering.Models;
using Dream.Simulation.Players;
using Dream.Tests.Integration;

namespace Dream.Tests.Rendering.Contracts;

// The contract files and the C# that says the same things: a difference names the joint or the member.
public class ContractSetTests
{
    private const float Tolerance = 5e-4f;

    private static readonly JsonElement Rig = Load("human_rig.json");

    [Fact]
    public void VersionAndSizesAreTheSame()
    {
        Assert.Equal(HumanJoints.RigVersion, Rig.GetProperty("version").GetInt32());
        Assert.Equal(HumanFigure.RestHeight, Number(Rig, "height"));
        Assert.Equal(HumanFigure.TargetWorldHeight, Number(Rig, "worldHeight"));
        Assert.Equal(PlayerModelAssetDefinition.TargetWorldDimensions.Height, HumanFigure.TargetWorldHeight);

        // The camera looks from the eye height above the body's middle, which is .5 above the feet.
        float eyesAboveFeet = PlayerSimulationTuning.AuthoritativeDefault.EyeHeightOffset + .5f;
        Assert.Equal(
            eyesAboveFeet / HumanFigure.TargetWorldHeight * HumanFigure.RestHeight, Number(Rig, "cameraFocusHeight"), .001f);
    }

    [Fact]
    public void EveryJointHasTheSameNameParentAndPlace()
    {
        JsonElement[] joints = Items(Rig, "joints");

        Assert.Equal(HumanJoints.Count, joints.Length);
        Assert.Equal(joints.Select(joint => Text(joint, "name")), HumanJoints.Names);
        for (int i = 0; i < joints.Length; i++)
        {
            string name = HumanJoints.Names[i];
            string? parent = joints[i].GetProperty("parent").GetString();
            int parentIndex = HumanJoints.Parents[i];

            Assert.Equal((name, parent), (name, parentIndex < 0 ? null : HumanJoints.Names[parentIndex]));
            Assert.Equal((name, Vector(joints[i], "at")), (name, HumanJoints.RestPositions[i]));
        }
    }

    [Fact]
    public void RightJointsMirrorLeftOnes()
    {
        foreach (string left in HumanJoints.Names.Where(name => name.EndsWith("-l", StringComparison.Ordinal)))
        {
            Vector3 at = HumanJoints.RestPositions[HumanJoints.IndexOf(left)];
            int right = HumanJoints.IndexOf(left[..^2] + "-r");

            Assert.True(right >= 0, left);
            Assert.Equal((left, new Vector3(-at.X, at.Y, at.Z)), (left, HumanJoints.RestPositions[right]));
        }
    }

    [Fact]
    public void HalfJointsAreTheSameInTheSameOrder() =>
        Assert.Equal(
            Items(Rig, "halves").Select(half => (Text(half, "joint"), Text(half, "follows"))),
            HumanJoints.Halves.Select(half => (HumanJoints.Names[half.Joint], HumanJoints.Names[half.Follows])));

    [Fact]
    public void SocketsSitOnTheSameJointAtTheSamePlaceAndTurn()
    {
        JsonElement[] sockets = Items(Rig, "sockets");

        Assert.Equal(sockets.Select(socket => Text(socket, "name")), HumanJoints.Sockets.Select(socket => socket.Name));
        for (int i = 0; i < sockets.Length; i++)
        {
            HumanSocket socket = HumanJoints.Sockets[i];
            float[] rotation = Items(sockets[i], "rotation").Select(value => value.GetSingle()).ToArray();
            Quaternion turn = new(rotation[0], rotation[1], rotation[2], rotation[3]);

            Assert.Equal((socket.Name, Text(sockets[i], "joint")), (socket.Name, HumanJoints.Names[socket.Joint]));
            Near(socket.Name, Vector(sockets[i], "at"), socket.Local.Row3.Xyz + HumanJoints.RestPositions[socket.Joint]);
            Near(socket.Name, Vector3.Transform(Vector3.UnitX, turn), socket.Local.Row0.Xyz);
            Near(socket.Name, Vector3.Transform(Vector3.UnitY, turn), socket.Local.Row1.Xyz);
            Near(socket.Name, Vector3.Transform(Vector3.UnitZ, turn), socket.Local.Row2.Xyz);
        }
    }

    [Fact]
    public void ClothChainsAreTheSame()
    {
        JsonElement[] chains = Items(Rig, "chains");

        Assert.Equal(chains.Select(chain => Text(chain, "name")), HumanJoints.ClothChains.Select(chain => chain.Name));
        for (int i = 0; i < chains.Length; i++)
        {
            HumanClothChain chain = HumanJoints.ClothChains[i];

            Assert.Equal(Items(chains[i], "joints").Select(joint => joint.GetString()), chain.Joints.Select(joint => HumanJoints.Names[joint]));
            Assert.Equal(
                (chain.Name, Vector(chains[i], "tip"), Number(chains[i], "radius"), Number(chains[i], "swing")),
                (chain.Name, chain.Tip, chain.Radius, chain.SwingDegrees));
        }
    }

    [Fact]
    public void CollidersAreTheSameInTheSameOrder() =>
        Assert.Equal(
            Items(Rig, "colliders").Select(collider =>
                (Text(collider, "joint"), Vector(collider, "a"), Vector(collider, "b"), Number(collider, "radius"))),
            HumanJoints.Colliders.Select(collider =>
                (HumanJoints.Names[collider.Joint], collider.A, collider.B, collider.Radius)));

    [Fact]
    public void RegionsAreTheBitsInOrder()
    {
        string[] regions = Items(Rig, "regions").Select(region => region.GetString()!).ToArray();

        Assert.Equal(Enum.GetValues<BodyRegions>().Length - 1, regions.Length);
        for (int bit = 0; bit < regions.Length; bit++)
        {
            Assert.True(HumanJoints.TryParseRegion(regions[bit], out BodyRegions region), regions[bit]);
            Assert.Equal((regions[bit], (BodyRegions)(1u << bit)), (regions[bit], region));
        }
    }

    [Fact]
    public void TheManifestsGripsAreTheGamesWithoutNone()
    {
        JsonElement grip = Load("item_manifest.json").GetProperty("fields").GetProperty("held.grip");

        Assert.Equal(
            Enum.GetValues<HeldGrip>().Where(value => value != HeldGrip.None).Select(value => value.ToString()),
            Items(grip, "values").Select(value => value.GetString()));
    }

    // Every body joint of the rig but the root has a range, named without its side.
    [Fact]
    public void JointRangesCoverTheRigsBodyJoints()
    {
        JsonElement clips = Load("clip_format.json");
        string[] body = Items(Rig, "joints")
            .Where(joint => Text(joint, "kind") == "body" && Text(joint, "name") != HumanJoints.Root)
            .Select(joint => Sideless(Text(joint, "name")))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(body, clips.GetProperty("jointRange").EnumerateObject().Select(range => range.Name).Order(StringComparer.Ordinal));
        foreach (JsonElement sum in Items(clips, "jointRangeSums"))
        {
            Assert.All(Items(sum, "joints"), joint => Assert.Contains(joint.GetString(), body));
        }
    }

    private static string Sideless(string name) =>
        name.EndsWith("-l", StringComparison.Ordinal) || name.EndsWith("-r", StringComparison.Ordinal) ? name[..^2] : name;

    private static void Near(string name, Vector3 expected, Vector3 actual) =>
        Assert.True((expected - actual).Length <= Tolerance, $"{name}: {actual} for {expected}");

    private static JsonElement Load(string file) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "contracts", file))).RootElement;

    private static JsonElement[] Items(JsonElement owner, string name) => owner.GetProperty(name).EnumerateArray().ToArray();

    private static string Text(JsonElement owner, string name) => owner.GetProperty(name).GetString() ?? string.Empty;

    private static float Number(JsonElement owner, string name) => owner.GetProperty(name).GetSingle();

    private static Vector3 Vector(JsonElement owner, string name)
    {
        float[] values = Items(owner, name).Select(value => value.GetSingle()).ToArray();
        Assert.Equal(3, values.Length);
        return new Vector3(values[0], values[1], values[2]);
    }
}
