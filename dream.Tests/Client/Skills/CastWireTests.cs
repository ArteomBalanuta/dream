using Dream.Client.Skills;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Skills;

public class CastWireTests
{
    private static readonly Vector3 Eye = new(4f, 3f, -2f);

    private static CastStartReceived Start(
        string? key = "skill.dash-strike", int actor = 9, Vector3? origin = null, Vector3? direction = null,
        Vector3? target = null, ulong startTick = 1000, ulong snapshotTick = 1000) =>
        new(
            new CastEventDelta(actor, SkillKind.DashStrike, origin ?? Eye, direction ?? Vector3.UnitX, 5f, key, startTick, target),
            snapshotTick,
            false);

    [Fact]
    public void A_Good_Start_Is_Read_From_The_Feet_With_A_Flat_Direction()
    {
        string wireKey = new("skill.dash-strike".ToCharArray());

        Assert.True(CastWire.TryReadStart(Start(wireKey, direction: new Vector3(3f, 9f, 4f)), out CastStart start));

        Assert.Equal(9, start.CasterActorId);
        Assert.Equal(1000UL, start.StartTick);
        Assert.Equal(3f - 0.85f, start.Feet.Y, 5);
        Assert.Equal(new Vector3(4f, start.Feet.Y, -2f), start.Feet);
        Assert.Equal(0.6f, start.Direction.X, 5);
        Assert.Equal(0f, start.Direction.Y);
        Assert.Equal(0.8f, start.Direction.Z, 5);
        Assert.Null(start.Target);
        Assert.True(ContentCatalog.Shipped.TryGetSkill("skill.dash-strike", out SkillDefinition skill));
        Assert.Same(skill.Key, start.Skill.Key);
    }

    [Fact]
    public void A_Direction_Without_A_Flat_Part_Is_No_Direction()
    {
        Assert.True(CastWire.TryReadStart(Start(direction: Vector3.UnitY), out CastStart start));

        Assert.Equal(Vector3.Zero, start.Direction);
    }

    [Fact]
    public void Each_Bad_Value_Is_Refused()
    {
        Assert.False(CastWire.TryReadStart(Start(key: null), out _));
        Assert.False(CastWire.TryReadStart(Start(key: "skill.nonsense"), out _));
        Assert.False(CastWire.TryReadStart(Start(key: "skill.cleave"), out _));
        Assert.False(CastWire.TryReadStart(Start(key: "skill.bolt"), out _));
        Assert.False(CastWire.TryReadStart(Start(key: "skill.mend"), out _));
        Assert.False(CastWire.TryReadStart(Start(actor: 0), out _));
        Assert.False(CastWire.TryReadStart(Start(origin: new Vector3(float.NaN, 0f, 0f)), out _));
        Assert.False(CastWire.TryReadStart(Start(origin: new Vector3(0f, float.PositiveInfinity, 0f)), out _));
        Assert.False(CastWire.TryReadStart(Start(direction: new Vector3(0f, 0f, float.NaN)), out _));
        Assert.False(CastWire.TryReadStart(Start(target: new Vector3(0f, float.NegativeInfinity, 0f)), out _));
        Assert.False(CastWire.TryReadStart(Start(startTick: 1065, snapshotTick: 1000), out _));

        Assert.False(CastWire.TryReadEnd(new CastEndReceived(new CastEndDelta(0, 1000, 1010, CastEndReason.Died)), out _));
        Assert.False(CastWire.TryReadEnd(new CastEndReceived(new CastEndDelta(9, 1000, 1010, (CastEndReason)7)), out _));

        Assert.False(CastWire.TryReadStrengthening(new StrengthenReceived(new StrengthenDelta(0, 1000, 1640, 25)), 1000, out _));
        Assert.False(CastWire.TryReadStrengthening(new StrengthenReceived(new StrengthenDelta(9, 1065, 1705, 25)), 1000, out _));
    }

    [Fact]
    public void Good_Values_At_The_Edges_Are_Read()
    {
        Assert.True(CastWire.TryReadStart(Start(startTick: 1064, snapshotTick: 1000), out _));
        Assert.True(CastWire.TryReadEnd(new CastEndReceived(new CastEndDelta(9, 1000, 1010, CastEndReason.LeftCombat)), out CastEndDelta end));
        Assert.Equal(1010UL, end.Tick);
        Assert.True(CastWire.TryReadStrengthening(
            new StrengthenReceived(new StrengthenDelta(9, 1064, 1704, 25)), 1000, out StrengthenDelta strengthening));
        Assert.Equal(1704UL, strengthening.EndTick);
    }
}
