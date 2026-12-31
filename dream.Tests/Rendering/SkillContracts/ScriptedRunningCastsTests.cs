using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Rendering.SkillContracts;

// The ages are whole ticks of 1/64 s, so every sum below is exact.
public sealed class ScriptedRunningCastsTests
{
    private const float Tick = 1f / 64f;

    [Fact]
    public void Lists_Casts_By_The_Rules_For_Readers()
    {
        var scripted = new ScriptedRunningCasts();
        IRunningCasts casts = scripted;
        Assert.Equal(0, casts.Count);
        Assert.False(casts.TryGetNewest(3, out _));

        var origin = new Vector3(1f, 2f, 3f);
        var direction = new Vector3(0f, 0f, 1f);
        var target = new Vector3(4f, 2f, 3f);
        int leap = scripted.Cast("skill.leap-slam", 3, 0.25f, isLocal: true, origin, direction, target);
        int nova = scripted.Cast("skill.frost-nova", -7, -0.5f);
        int spin = scripted.Cast("skill.whirlwind", 3, -Tick);

        // Oldest first, also those that have not begun.
        Assert.True(leap >= 1);
        Assert.True(nova > leap);
        Assert.True(spin > nova);
        Assert.Equal([leap, nova, spin], Serials(casts));

        RunningCast first = casts[0];
        Assert.Equal(3, first.CasterActorId);
        Assert.True(first.IsLocal);
        Assert.Equal("skill.leap-slam", first.SkillKey);
        Assert.Equal(SkillKind.LeapStrike, first.Kind);
        Assert.Equal(0.25f, first.AgeSeconds);
        Assert.Equal(-1f, first.PreviousAgeSeconds);
        Assert.Equal(origin, first.Origin);
        Assert.Equal(direction, first.Direction);
        Assert.Equal(target, first.Target);
        Assert.Equal(float.PositiveInfinity, first.EndedAtSeconds);
        Assert.Equal(float.PositiveInfinity, first.BodyStopsAtSeconds);
        Assert.True(first.Marks.Equals(SkillTiming.Of("skill.leap-slam").MarkSeconds));

        Assert.False(casts[1].IsLocal);
        Assert.Null(casts[1].Target);

        // The newest of an actor, also one that has not begun, and of a negative actor.
        Assert.True(casts.TryGetNewest(3, out RunningCast newest));
        Assert.Equal(spin, newest.Serial);
        Assert.True(casts.TryGetNewest(-7, out newest));
        Assert.Equal(nova, newest.Serial);
        Assert.False(casts.TryGetNewest(4, out _));

        scripted.SetAge(leap, 0.5f, 0.375f);
        Assert.Equal(0.5f, casts[0].AgeSeconds);
        Assert.Equal(0.375f, casts[0].PreviousAgeSeconds);
        Assert.Equal(-0.5f, casts[1].AgeSeconds);

        scripted.Advance(0.25f);
        Assert.Equal(0.75f, casts[0].AgeSeconds);
        Assert.Equal(0.5f, casts[0].PreviousAgeSeconds);
        Assert.Equal(-0.25f, casts[1].AgeSeconds);
        Assert.Equal(-0.5f, casts[1].PreviousAgeSeconds);
    }

    [Theory]
    [InlineData("skill.whirlwind", SkillKind.MeleeSpin, 72)]
    [InlineData("skill.leap-slam", SkillKind.LeapStrike, 75)]
    [InlineData("skill.ground-slam", SkillKind.GroundWave, 48)]
    [InlineData("skill.dash-strike", SkillKind.DashStrike, 42)]
    [InlineData("skill.multishot", SkillKind.BoltFan, 40)]
    [InlineData("skill.falling-star", SkillKind.FallingStar, 60)]
    [InlineData("skill.frost-nova", SkillKind.RingBurst, 44)]
    [InlineData("skill.war-cry", SkillKind.Shout, 56)]
    public void A_Cast_Lingers_After_Its_Last_Mark(string key, SkillKind kind, int endTick)
    {
        var casts = new ScriptedRunningCasts();
        float gone = endTick * Tick + 0.5f;
        int serial = casts.Cast(key, 1, gone - Tick);

        Assert.Equal(1, casts.Count);
        Assert.Equal(kind, casts[0].Kind);
        Assert.Equal(endTick * Tick, casts[0].Marks.Span[^1]);
        Assert.False(casts[0].Ended);

        casts.SetAge(serial, gone, gone - Tick);
        Assert.Equal(0, casts.Count);
        Assert.False(casts.TryGetNewest(1, out _));
    }

    [Fact]
    public void An_Early_End_Stops_The_Cast_And_The_Body()
    {
        var casts = new ScriptedRunningCasts();
        int leap = casts.Cast("skill.leap-slam", 1, 0.25f);
        int dash = casts.Cast("skill.dash-strike", 2, 0.25f);

        casts.End(leap, 0.25f);
        Assert.Equal(0.25f, casts[0].EndedAtSeconds);
        Assert.Equal(0.25f, casts[0].BodyStopsAtSeconds);
        Assert.True(casts[0].Ended);

        // Cut after its take-off: the body goes on to where it arrives.
        casts.End(dash, 0.25f, bodyStopsAtSeconds: 21 * Tick);
        Assert.Equal(0.25f, casts[1].EndedAtSeconds);
        Assert.Equal(21 * Tick, casts[1].BodyStopsAtSeconds);

        // A cast lingers from its end, or from where its body stops if that is later.
        casts.Advance(0.5f - Tick);
        Assert.Equal(2, casts.Count);
        casts.Advance(Tick);
        Assert.Equal(1, casts.Count);
        Assert.Equal(dash, casts[0].Serial);
        casts.Advance(4 * Tick);
        Assert.Equal(1, casts.Count);
        casts.Advance(Tick);
        Assert.Equal(0, casts.Count);
    }

    [Fact]
    public void Strengthenings_Start_At_Age_Zero()
    {
        var scripted = new ScriptedRunningCasts();
        IRunningCasts casts = scripted;
        Assert.Equal(0, casts.StrengtheningCount);
        Assert.False(casts.TryGetStrengthening(5, out _));

        scripted.Strengthen(5, -0.25f, 10f, isLocal: true);
        scripted.Strengthen(-6, 2f, 10f);
        Assert.Equal(1, casts.StrengtheningCount);
        Assert.Equal(-6, casts.StrengtheningAt(0).ActorId);
        Assert.False(casts.TryGetStrengthening(5, out _));

        scripted.Advance(0.25f);
        Assert.Equal(2, casts.StrengtheningCount);
        Assert.True(casts.TryGetStrengthening(5, out Strengthening own));
        Assert.True(own.IsLocal);
        Assert.Equal(0f, own.AgeSeconds);
        Assert.Equal(10f, own.RemainingSeconds);
        Assert.Equal(10f, own.TotalSeconds);
        Assert.Equal(0f, own.EndedForSeconds);

        // A new one replaces the actor's.
        scripted.Strengthen(-6, 9.75f, 10f);
        Assert.Equal(2, casts.StrengtheningCount);
        Assert.True(casts.TryGetStrengthening(-6, out Strengthening other));
        Assert.False(other.IsLocal);
        Assert.Equal(0.25f, other.RemainingSeconds);

        // Over, it lingers.
        scripted.Advance(0.5f);
        Assert.True(casts.TryGetStrengthening(-6, out other));
        Assert.Equal(10.25f, other.AgeSeconds);
        Assert.Equal(0f, other.RemainingSeconds);
        Assert.Equal(0.25f, other.EndedForSeconds);

        scripted.Advance(0.25f);
        Assert.False(casts.TryGetStrengthening(-6, out _));
        Assert.Equal(1, casts.StrengtheningCount);
        Assert.Equal(5, casts.StrengtheningAt(0).ActorId);
    }

    [Fact]
    public void An_Index_Outside_Count_Throws()
    {
        var casts = new ScriptedRunningCasts();
        Assert.Throws<ArgumentOutOfRangeException>(() => casts[0].Serial);
        Assert.Throws<ArgumentOutOfRangeException>(() => casts.StrengtheningAt(0).ActorId);

        // Held, but not listed: it counts for no index.
        casts.Cast("skill.war-cry", 1, 10f);
        casts.Cast("skill.war-cry", 2, 0f);
        casts.Strengthen(1, -1f, 10f);

        Assert.Equal(2, casts[0].CasterActorId);
        Assert.Throws<ArgumentOutOfRangeException>(() => casts[1].Serial);
        Assert.Throws<ArgumentOutOfRangeException>(() => casts[-1].Serial);
        Assert.Throws<ArgumentOutOfRangeException>(() => casts.StrengtheningAt(0).ActorId);
        Assert.Throws<ArgumentOutOfRangeException>(() => casts.StrengtheningAt(-1).ActorId);
    }

    [Theory]
    [InlineData("skill.cleave")]
    [InlineData("skill.bolt")]
    [InlineData("skill.mend")]
    [InlineData("skill.unknown")]
    public void Only_The_Eight_Can_Be_Cast(string key)
    {
        var casts = new ScriptedRunningCasts();

        Assert.Throws<ArgumentException>(() => casts.Cast(key, 1, 0f));
        Assert.Equal(0, casts.Count);
    }

    [Fact]
    public void Unknown_Serials_And_Too_Many_Casts_Throw()
    {
        var casts = new ScriptedRunningCasts();
        Assert.Throws<ArgumentException>(() => casts.SetAge(1, 0f, 0f));
        Assert.Throws<ArgumentException>(() => casts.End(1, 0f));

        int last = 0;
        for (int i = 0; i < RunningCast.MaxCasts; i++)
        {
            last = casts.Cast("skill.war-cry", i, 0f);
        }

        Assert.Throws<InvalidOperationException>(() => casts.Cast("skill.war-cry", 1, 0f));
        Assert.Equal(128, casts.Count);

        // Those that left the list make room.
        casts.Advance(10f);
        int next = casts.Cast("skill.war-cry", 1, 0f);
        Assert.True(next > last);
        Assert.Equal(1, casts.Count);

        // Clear empties both lists, and the serials go on.
        casts.Strengthen(1, 0f, 10f);
        casts.Clear();
        Assert.Equal(0, casts.Count);
        Assert.Equal(0, casts.StrengtheningCount);
        Assert.Throws<ArgumentException>(() => casts.SetAge(next, 0f, 0f));
        Assert.True(casts.Cast("skill.war-cry", 1, 0f) > next);
    }

    private static int[] Serials(IRunningCasts casts) =>
        Enumerable.Range(0, casts.Count).Select(i => casts[i].Serial).ToArray();
}
