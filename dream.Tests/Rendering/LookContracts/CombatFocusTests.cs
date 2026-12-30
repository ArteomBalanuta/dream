using System.IO;
using Dream.Rendering.LookContracts;
using Dream.Tests.Integration;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Rendering.LookContracts;

public sealed class CombatFocusTests
{
    [Fact]
    public void Enum_Values_And_Radius_Limits_Are_Fixed()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(CombatFocusKind)));
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(CombatRelation)));
        Assert.Equal(
            ["None=0", "Enemy=1", "Npc=2", "Player=3"],
            Enum.GetValues<CombatFocusKind>().Select(kind => $"{kind}={(byte)kind}"));
        Assert.Equal(
            ["Neutral=0", "Hostile=1", "Friendly=2"],
            Enum.GetValues<CombatRelation>().Select(relation => $"{relation}={(byte)relation}"));
        Assert.Equal(0.2f, CombatFocus.MinGroundRadius);
        Assert.Equal(4f, CombatFocus.MaxGroundRadius);
    }

    [Theory]
    [InlineData((CombatFocusKind)0, 1f)]
    [InlineData((CombatFocusKind)4, 1f)]
    [InlineData((CombatFocusKind)255, 1f)]
    [InlineData((CombatFocusKind)1, float.NaN)]
    [InlineData((CombatFocusKind)2, float.PositiveInfinity)]
    [InlineData((CombatFocusKind)3, float.NegativeInfinity)]
    public void Refused_And_Default_Are_None(CombatFocusKind kind, float radius)
    {
        CombatFocus refused = CombatFocus.On(kind, 7, CombatRelation.Hostile, radius);

        Assert.Equal(default, CombatFocus.None);
        Assert.Equal(CombatFocus.None, refused);
        Assert.True(refused.IsNone);
        Assert.True(CombatFocus.None.IsNone);
        Assert.True(default(CombatFocus).IsNone);
        Assert.Equal((CombatFocusKind)0, refused.Kind);
        Assert.Equal(0, refused.ActorId);
        Assert.Equal((CombatRelation)0, refused.Relation);
        Assert.Equal(0f, refused.GroundRadius);
    }

    [Theory]
    [InlineData(-1f, 0.2f)]
    [InlineData(0f, 0.2f)]
    [InlineData(0.05f, 0.2f)]
    [InlineData(0.2f, 0.2f)]
    [InlineData(1.5f, 1.5f)]
    [InlineData(4f, 4f)]
    [InlineData(9f, 4f)]
    [InlineData(float.MaxValue, 4f)]
    public void The_Radius_Is_Clamped(float radius, float expected)
    {
        CombatFocus focus = CombatFocus.On(CombatFocusKind.Enemy, 7, CombatRelation.Hostile, radius);

        Assert.Equal(expected, focus.GroundRadius);
        Assert.False(focus.IsNone);
    }

    [Theory]
    [InlineData((CombatFocusKind)1, 7, (CombatRelation)1)]
    [InlineData((CombatFocusKind)2, 0, (CombatRelation)2)]
    [InlineData((CombatFocusKind)3, -4, (CombatRelation)0)]
    [InlineData((CombatFocusKind)1, int.MaxValue, (CombatRelation)9)]
    public void A_Valid_Focus_Keeps_What_It_Was_Given(CombatFocusKind kind, int actorId, CombatRelation relation)
    {
        CombatFocus focus = CombatFocus.On(kind, actorId, relation, 1.25f);

        Assert.Equal(kind, focus.Kind);
        Assert.Equal(actorId, focus.ActorId);
        Assert.Equal(relation, focus.Relation);
        Assert.Equal(1.25f, focus.GroundRadius);
        Assert.False(focus.IsNone);
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        float sink = 0f;
        AllocationAssert.AtMost(0, () =>
        {
            CombatFocus focus = CombatFocus.On(CombatFocusKind.Enemy, 7, CombatRelation.Hostile, 1f);
            sink += focus.ActorId + focus.GroundRadius + (float)focus.Kind + (float)focus.Relation;
            sink += focus.IsNone || focus == CombatFocus.None ? 1f : 0f;
        });
        Assert.True(sink > 0f);
    }

    [Fact]
    public void The_Scene_Starts_Without_A_Focus()
    {
        string scene = PartialClassSource.Read(Path.Combine(RepoRoot.Find(), "dream", "Client", "Scenes", "PlayScene.cs"));

        Assert.Contains("private CombatFocus _combatFocus = CombatFocus.None;", scene);
    }
}
