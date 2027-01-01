using Dream.Client.Skills;
using Dream.Simulation.Combat;
using Dream.Simulation.Players;
using Dream.Simulation.World;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Skills;

public class SkillStartTickTests
{
    private const string Me = "me";

    private static ActorSnapshot Actor(int id, string session, int starved) =>
        new(id, CreatureKind.Player, session, Vector3.Zero, Vector3.UnitZ, 100, 100, true, StarvedTicks: starved);

    private static ServerSnapshotEnvelope Snapshot(ulong tick, ulong acknowledged, params ActorSnapshot[] actors) =>
        new(
            tick,
            new Dictionary<string, ulong> { [Me] = acknowledged, ["other"] = 900 },
            actors,
            PlayerInteractionMode.Combat,
            null,
            Array.Empty<WorldMutationDelta>(),
            Array.Empty<DamageEventDelta>());

    [Theory]
    [InlineData(50UL, 997UL)]
    [InlineData(52UL, 999UL)]
    [InlineData(60UL, 1007UL)]
    [InlineData(49UL, 996UL)]
    public void The_Command_Starts_After_The_Acknowledged_One_Less_The_Starved_Ticks(ulong command, ulong expected)
    {
        ServerSnapshotEnvelope last = Snapshot(1000, 50, Actor(2, "other", 9), Actor(1, Me, 3));

        Assert.True(SkillStartTick.TryFor(last, Me, command, out ulong tick));

        Assert.Equal(expected, tick);
    }

    [Fact]
    public void An_Own_Actor_That_Is_Not_Listed_Counts_As_Not_Starved()
    {
        Assert.True(SkillStartTick.TryFor(Snapshot(1000, 50, Actor(2, "other", 9)), Me, 52, out ulong tick));

        Assert.Equal(1002UL, tick);
    }

    [Fact]
    public void The_Tick_Is_Never_Below_Zero()
    {
        Assert.True(SkillStartTick.TryFor(Snapshot(1, 50, Actor(1, Me, 10)), Me, 50, out ulong tick));

        Assert.Equal(0UL, tick);
    }

    [Fact]
    public void Without_An_Acknowledged_Command_There_Is_No_Tick()
    {
        Assert.False(SkillStartTick.TryFor(null, Me, 1, out _));
        Assert.False(SkillStartTick.TryFor(Snapshot(1000, 50), "nobody", 1, out _));
    }
}
