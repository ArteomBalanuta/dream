using System.Text.Json;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Figure;

/// <summary>
/// The player's skeleton: <see cref="HumanJoints"/> in code and <c>contracts/human_rig.json</c>, and the joint palette of
/// the shader that draws it.
/// </summary>
public sealed class RigSkeletonTests
{
    /// <summary>The version and size of the rig that <c>human_rig.json</c> settles.</summary>
    private const int ContractVersion = 1;
    private const int ContractJoints = 58;

    private static readonly string[] Sides = ["l", "r"];

    [AcceptanceFact("R026")]
    public void SkeletonIsTheOneOfTheContract()
    {
        using JsonDocument document = Contract();
        JsonElement rig = document.RootElement;
        RigSkeleton contract = RigMeasure.Read(rig);
        List<string> problems = RigMeasure.Differences(Code(), contract);
        problems.AddRange(RigMeasure.ParentsNotFirst(contract));
        problems.AddRange(RigMeasure.ParentsNotFirst(Code()));

        int version = rig.GetProperty("version").GetInt32();
        if (version != ContractVersion || HumanJoints.RigVersion != ContractVersion)
        {
            problems.Add($"version {HumanJoints.RigVersion} in code, {version} in the contract, expected {ContractVersion}");
        }

        if (contract.Names.Count != ContractJoints || HumanJoints.Count != ContractJoints)
        {
            problems.Add($"{HumanJoints.Count} joints in code, {contract.Names.Count} in the contract, expected {ContractJoints}");
        }

        CompareHalves(rig, problems);
        CompareSockets(rig, problems);
        CompareChains(rig, problems);
        CompareColliders(rig, problems);
        CompareRegions(rig, problems);
        RigMeasure.Refuse("R026", problems);
    }

    [AcceptanceFact("R027")]
    public void JointNamesAreSettledAndMirrored()
    {
        using JsonDocument document = Contract();
        IReadOnlyList<string> contract = RigMeasure.Read(document.RootElement).Names;
        IReadOnlyList<string> code = HumanJoints.Names;

        var problems = RigMeasure.Repeated(code);
        problems.AddRange(RigMeasure.Repeated(contract));
        problems.AddRange(RigMeasure.Unpaired(code));
        if (!code.SequenceEqual(contract, StringComparer.Ordinal))
        {
            problems.Add(
                $"code and contract name the joints differently or in another order; only in code: " +
                $"[{string.Join(", ", code.Except(contract))}], only in contract: [{string.Join(", ", contract.Except(code))}]");
        }

        problems.AddRange(code
            .Where((name, index) => HumanJoints.IndexOf(name) != index)
            .Select(name => $"IndexOf('{name}') is {HumanJoints.IndexOf(name)}, not its place in the palette"));
        RigMeasure.Refuse("R027", problems);
    }

    [AcceptanceFact("R044")]
    public void HasPelvisSpineNeckAndHead() => RigMeasure.Refuse(
        "R044",
        RigMeasure.NotHanging(
            Code(), [("pelvis", "root"), ("spine1", "pelvis"), ("spine2", "spine1"), ("neck", "spine2"), ("head", "neck")]));

    [AcceptanceFact("R045")]
    public void HasBothArms()
    {
        var problems = RigMeasure.NotHanging(Code(), Sides.SelectMany(side => new[]
        {
            ($"clavicle-{side}", "spine2"), ($"upperarm-{side}", $"clavicle-{side}"),
            ($"forearm-{side}", $"upperarm-{side}"), ($"hand-{side}", $"forearm-{side}"),
        }));
        problems.AddRange(OnTheWrongSide("clavicle", "upperarm", "forearm", "hand"));
        RigMeasure.Refuse("R045", problems);
    }

    [AcceptanceFact("R046")]
    public void HasBothLegs()
    {
        var problems = RigMeasure.NotHanging(Code(), Sides.SelectMany(side => new[]
        {
            ($"thigh-{side}", "pelvis"), ($"shin-{side}", $"thigh-{side}"),
            ($"foot-{side}", $"shin-{side}"), ($"toe-{side}", $"foot-{side}"),
        }));
        problems.AddRange(OnTheWrongSide("thigh", "shin", "foot", "toe"));
        RigMeasure.Refuse("R046", problems);
    }

    [AcceptanceFact("R047")]
    public void HasASocketForEachHand()
    {
        var problems = new List<string>();
        foreach (string side in Sides)
        {
            SocketOn($"grip-{side}", [$"hand-{side}"], problems);
        }

        RigMeasure.Refuse("R047", problems);
    }

    [AcceptanceFact("R048")]
    public void HasASocketForTheBack()
    {
        var problems = new List<string>();
        if (SocketOn("back", ["spine1", "spine2"], problems) is { } socket)
        {
            // +Z is forward, so a place on the back is behind the joint chain.
            float depth = HumanJoints.RestPositions[socket.Joint].Z + socket.Local.Row3.Z;
            if (depth >= 0f)
            {
                problems.Add($"'back' lies at z {depth:0.###}, not behind the body");
            }
        }

        RigMeasure.Refuse("R048", problems);
    }

    [AcceptanceFact("R053")]
    public void FitsTheShaderWithItsCapeJoints()
    {
        string shader = Path.Combine(RigMeasure.RepositoryRoot(), "dream", "shaders", "cubeVertex.glsl");
        int? palette = RigMeasure.PaletteSize(File.ReadAllText(shader));
        var problems = new List<string>();
        if (palette is null)
        {
            problems.Add($"no 'uniform mat4 jointMatrices[n];' in {shader}");
        }
        else if (HumanJoints.Count > palette || HumanJoints.Names.Length > palette)
        {
            problems.Add($"{HumanJoints.Names.Length} joints, the shader holds {palette}");
        }

        // A cape chain: cloth joints that hang from the upper spine, behind the body.
        int capes = HumanJoints.ClothChains.Count(chain =>
            chain.Joints.Length > 0 &&
            chain.Joints.All(joint => joint >= 0 && joint < HumanJoints.Count) &&
            HumanJoints.Names[HumanJoints.Parents[chain.Joints[0]]] is "spine1" or "spine2" &&
            HumanJoints.RestPositions[chain.Joints[0]].Z < 0f);
        if (capes == 0)
        {
            problems.Add("no chain of cape joints on the back");
        }

        RigMeasure.Refuse("R053", problems);
    }

    private static JsonDocument Contract() => JsonDocument.Parse(File.ReadAllText(
        Path.Combine(RigMeasure.RepositoryRoot(), "tools", "ui-assets", "contracts", "human_rig.json")));

    private static RigSkeleton Code() => new(HumanJoints.Names, HumanJoints.Parents, HumanJoints.RestPositions);

    // +X is the figure's left.
    private static IEnumerable<string> OnTheWrongSide(params string[] joints) =>
        from joint in joints
        from side in Sides
        let index = HumanJoints.IndexOf($"{joint}-{side}")
        where index >= 0 && (side == "l" ? HumanJoints.RestPositions[index].X <= 0f : HumanJoints.RestPositions[index].X >= 0f)
        select $"'{joint}-{side}' lies at x {HumanJoints.RestPositions[index].X:0.###}, on the wrong side";

    private static HumanSocket? SocketOn(string name, string[] joints, List<string> problems)
    {
        int index = HumanJoints.SocketIndexOf(name);
        if (index < 0)
        {
            problems.Add($"no socket '{name}'");
            return null;
        }

        HumanSocket socket = HumanJoints.Sockets[index];
        if (socket.Joint < 0 || socket.Joint >= HumanJoints.Count || !joints.Contains(HumanJoints.Names[socket.Joint]))
        {
            problems.Add($"socket '{name}' is on joint {socket.Joint}, expected {string.Join(" or ", joints)}");
            return null;
        }

        if (RigMeasure.FrameFault(socket.Local) is { } fault)
        {
            problems.Add($"socket '{name}' is {fault}");
        }

        return socket;
    }

    private static string Joint(int index) =>
        index >= 0 && index < HumanJoints.Count ? HumanJoints.Names[index] : $"joint {index}";

    private static string Text(JsonElement element, string property) => element.GetProperty(property).GetString()!;

    private static void CompareHalves(JsonElement rig, List<string> problems)
    {
        var contract = rig.GetProperty("halves").EnumerateArray()
            .Select(half => $"{Text(half, "joint")} follows {Text(half, "follows")}");
        var code = HumanJoints.Halves.Select(half => $"{Joint(half.Joint)} follows {Joint(half.Follows)}");
        CompareSets("half joint", code, contract, problems);
    }

    private static void CompareRegions(JsonElement rig, List<string> problems)
    {
        string[] regions = rig.GetProperty("regions").EnumerateArray().Select(region => region.GetString()!).ToArray();
        for (int bit = 0; bit < regions.Length; bit++)
        {
            if (!HumanJoints.TryParseRegion(regions[bit], out BodyRegions region) || (uint)region != 1u << bit)
            {
                problems.Add($"region '{regions[bit]}' is not bit {bit} of BodyRegions");
            }
        }

        int inCode = Enum.GetValues<BodyRegions>().Count(region => region != BodyRegions.None);
        if (inCode != regions.Length)
        {
            problems.Add($"{inCode} body regions in code, {regions.Length} in the contract");
        }
    }

    private static void CompareSockets(JsonElement rig, List<string> problems)
    {
        var sockets = rig.GetProperty("sockets").EnumerateArray().ToArray();
        CompareSets(
            "socket", HumanJoints.Sockets.Select(socket => socket.Name), sockets.Select(socket => Text(socket, "name")),
            problems);
        foreach (JsonElement wanted in sockets)
        {
            string name = Text(wanted, "name");
            int index = HumanJoints.SocketIndexOf(name);
            if (index < 0)
            {
                continue;
            }

            HumanSocket socket = HumanJoints.Sockets[index];
            if (Joint(socket.Joint) != Text(wanted, "joint"))
            {
                problems.Add($"socket {name}: on {Joint(socket.Joint)} in code, {Text(wanted, "joint")} in contract");
                continue;
            }

            Vector3 at = HumanJoints.RestPositions[socket.Joint] + socket.Local.Row3.Xyz;
            if (!RigMeasure.Near(at, RigMeasure.Vector(wanted.GetProperty("at"))))
            {
                problems.Add($"socket {name}: at {at} in code, not where the contract has it");
            }

            JsonElement q = wanted.GetProperty("rotation");
            var turn = new Quaternion(q[0].GetSingle(), q[1].GetSingle(), q[2].GetSingle(), q[3].GetSingle()).Normalized();
            if (!RigMeasure.Near(socket.Local.Row0.Xyz, Vector3.Transform(Vector3.UnitX, turn)) ||
                !RigMeasure.Near(socket.Local.Row1.Xyz, Vector3.Transform(Vector3.UnitY, turn)) ||
                !RigMeasure.Near(socket.Local.Row2.Xyz, Vector3.Transform(Vector3.UnitZ, turn)))
            {
                problems.Add($"socket {name}: turned otherwise than in the contract");
            }
        }
    }

    private static void CompareChains(JsonElement rig, List<string> problems)
    {
        var chains = rig.GetProperty("chains").EnumerateArray().ToArray();
        CompareSets(
            "cloth chain", HumanJoints.ClothChains.Select(chain => chain.Name), chains.Select(chain => Text(chain, "name")),
            problems);
        foreach (JsonElement wanted in chains)
        {
            string name = Text(wanted, "name");
            foreach (HumanClothChain chain in HumanJoints.ClothChains.Where(chain => chain.Name == name))
            {
                if (!chain.Joints.Select(Joint).SequenceEqual(
                        wanted.GetProperty("joints").EnumerateArray().Select(joint => joint.GetString()!)) ||
                    !RigMeasure.Near(chain.Tip, RigMeasure.Vector(wanted.GetProperty("tip"))) ||
                    MathF.Abs(chain.Radius - wanted.GetProperty("radius").GetSingle()) > RigMeasure.SameValue ||
                    MathF.Abs(chain.SwingDegrees - wanted.GetProperty("swing").GetSingle()) > RigMeasure.SameValue)
                {
                    problems.Add($"cloth chain {name} differs from the contract");
                }
            }
        }
    }

    private static void CompareColliders(JsonElement rig, List<string> problems)
    {
        var colliders = rig.GetProperty("colliders").EnumerateArray().ToArray();
        if (colliders.Length != HumanJoints.Colliders.Length)
        {
            problems.Add($"{HumanJoints.Colliders.Length} colliders in code, {colliders.Length} in the contract");
            return;
        }

        for (int i = 0; i < colliders.Length; i++)
        {
            HumanCollider code = HumanJoints.Colliders[i];
            JsonElement wanted = colliders[i];
            if (Joint(code.Joint) != Text(wanted, "joint") ||
                !RigMeasure.Near(code.A, RigMeasure.Vector(wanted.GetProperty("a"))) ||
                !RigMeasure.Near(code.B, RigMeasure.Vector(wanted.GetProperty("b"))) ||
                MathF.Abs(code.Radius - wanted.GetProperty("radius").GetSingle()) > RigMeasure.SameValue)
            {
                problems.Add($"collider {i} on {Joint(code.Joint)} differs from the contract");
            }
        }
    }

    private static void CompareSets(string what, IEnumerable<string> code, IEnumerable<string> contract, List<string> problems)
    {
        string[] mine = [.. code.Order(StringComparer.Ordinal)];
        string[] theirs = [.. contract.Order(StringComparer.Ordinal)];
        if (!mine.SequenceEqual(theirs, StringComparer.Ordinal))
        {
            problems.Add(
                $"{what}s differ; only in code: [{string.Join(", ", mine.Except(theirs))}], only in contract: " +
                $"[{string.Join(", ", theirs.Except(mine))}], {mine.Length} and {theirs.Length}");
        }
    }
}
