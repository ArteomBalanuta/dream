using System.Text.Json;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Figure;

/// <summary>Each measure of <see cref="RigMeasure"/> and <see cref="RigSignatures"/> on a good and a bad made-up shape.</summary>
public sealed class RigHelperTests
{
    private static readonly RigSkeleton Good = new(
        ["root", "neck", "head"], [-1, 0, 1], [Vector3.Zero, Vector3.UnitY, 2 * Vector3.UnitY]);

    [Fact]
    public void ReadsTheJointsOfARigDocument()
    {
        using var rig = JsonDocument.Parse(
            """
            {"joints":[{"name":"root","parent":null,"at":[0,0,0]},{"name":"neck","parent":"root","at":[0,1,0]},
            {"name":"head","parent":"neck","at":[0,2,0]},{"name":"stray","parent":"gone","at":[0,0,0]}]}
            """);
        RigSkeleton read = RigMeasure.Read(rig.RootElement);

        Assert.Equal(["root", "neck", "head", "stray"], read.Names);
        Assert.Equal([-1, 0, 1, -2], read.Parents);
        Assert.Equal(Vector3.UnitY, read.Rest[1]);
    }

    [Fact]
    public void TellsAMovedJointFromTheSameRig()
    {
        Assert.Empty(RigMeasure.Differences(Good, Good with { }));
        var moved = Good with { Rest = [Vector3.Zero, Vector3.UnitY, 2.01f * Vector3.UnitY] };
        Assert.Single(RigMeasure.Differences(moved, Good));
        Assert.Single(RigMeasure.Differences(Good with { Names = ["root", "neck"] }, Good));
    }

    [Fact]
    public void RefusesAChildBeforeItsParent()
    {
        Assert.Empty(RigMeasure.ParentsNotFirst(Good));
        Assert.Single(RigMeasure.ParentsNotFirst(Good with { Parents = [-1, 2, 0] }));
    }

    [Fact]
    public void RefusesARepeatedNameAndAOneSidedJoint()
    {
        Assert.Empty(RigMeasure.Repeated(["a-l", "a-r"]));
        Assert.Single(RigMeasure.Repeated(["a-l", "a-l"]));
        Assert.Empty(RigMeasure.Unpaired(["spine", "a-l", "a-r"]));
        Assert.Equal(2, RigMeasure.Unpaired(["a-l", "b-r"]).Count);
    }

    [Fact]
    public void RefusesAMissingOrWronglyHungJoint()
    {
        Assert.Empty(RigMeasure.NotHanging(Good, [("head", "neck"), ("head", "root")]));
        Assert.Equal(2, RigMeasure.NotHanging(Good, [("neck", "head"), ("tail", "root")]).Count);
    }

    [Fact]
    public void RefusesAScaledShearedOrMirroredFrame()
    {
        Assert.Null(RigMeasure.FrameFault(Matrix4.CreateRotationX(1f) * Matrix4.CreateTranslation(1f, 2f, 3f)));
        Assert.StartsWith("scaled", RigMeasure.FrameFault(Matrix4.CreateScale(2f)));
        var sheared = Matrix4.Identity;
        sheared.Row1 = new Vector4(new Vector3(1f, 1f, 0f).Normalized(), 0f);
        Assert.StartsWith("sheared", RigMeasure.FrameFault(sheared));
        Assert.Equal("a reflection", RigMeasure.FrameFault(Matrix4.CreateScale(-1f, 1f, 1f)));
    }

    [Fact]
    public void ReadsThePaletteOfAShader()
    {
        Assert.Equal(64, RigMeasure.PaletteSize("#version 330\nuniform mat4 jointMatrices[64];\n"));
        Assert.Null(RigMeasure.PaletteSize("// uniform mat4 jointMatrices[64];\nuniform mat4 other[64];\n"));
    }

    private interface IMadeUp : IDisposable
    {
        IReadOnlyList<int> Items { get; }

        bool TryGet(in int key, out float? value);
    }

    [Fact]
    public void FindsAMemberOnlyWithItsOwnTypes()
    {
        Assert.Empty(RigSignatures.Missing(
            typeof(IMadeUp),
            ["IReadOnlyList<int> Items", "bool TryGet(in int, out float?)", "implements IDisposable"]));
        Assert.Equal(
            3,
            RigSignatures.Missing(
                typeof(IMadeUp),
                ["IReadOnlyList<uint> Items", "bool TryGet(int, out float?)", "bool TryGet(in int, out float)"]).Count);
    }
}
