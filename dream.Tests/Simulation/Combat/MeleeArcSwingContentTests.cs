using Xunit;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;

namespace Dream.Tests.Simulation.Combat;

// The swing timeline is derived, never restated: the totals and the second-valued constants are the
// tick counts over the authoritative rate, and every shipped MeleeArc is timed by them.
public sealed class MeleeArcSwingContentTests
{
    [Fact]
    public void TheTimelineIsWindupThenActiveThenRecovery_AndItsSecondsAreTheTicksOverTheClockRate()
    {
        Assert.Equal(MeleeArcSwing.WindupTicks + MeleeArcSwing.ActiveTicks + MeleeArcSwing.RecoveryTicks, MeleeArcSwing.TotalTicks);
        double rate = SimulationClock.AuthoritativeTicksPerSecond;
        Assert.Equal(MeleeArcSwing.WindupSeconds, MeleeArcSwing.WindupTicks / rate, 5);
        Assert.Equal(MeleeArcSwing.ActiveSeconds, MeleeArcSwing.ActiveTicks / rate, 5);
        Assert.Equal(MeleeArcSwing.ActiveEndSeconds, (MeleeArcSwing.WindupTicks + MeleeArcSwing.ActiveTicks) / rate, 5);
        Assert.Equal(MeleeArcSwing.TotalSeconds, MeleeArcSwing.TotalTicks / rate, 5);
        Assert.True(MeleeArcSwing.WindupTicks > 0 && MeleeArcSwing.ActiveTicks > 0 && MeleeArcSwing.RecoveryTicks > 0);
    }

    [Fact]
    public void TheActiveWindow_IsAWholeNumberOfSixths_SoItsMidpointAndThirdsAreWholeTicks()
    {
        Assert.True(MeleeArcSwing.ActiveTicks % 2 == 0,
            "the clip keys the window's midpoint, which is only on a whole tick when the window is even");
        Assert.True(MeleeArcSwing.ActiveTicks >= 3, "the window's thirds need at least three ticks to be distinct");
        Assert.True(MeleeArcSwing.ActiveTicks % 6 == 0,
            "the clip is measured at the window's thirds and midpoint, which are whole ticks only when ActiveTicks is a multiple of 6");
    }

    [Fact]
    public void TheWindup_IsLongerThanFiveTicks_SoTheCastIsReadableBeforeTheHitLands()
    {
        Assert.True(MeleeArcSwing.WindupTicks > 5,
            "MeleeSwingWindowTests places hits by literal tick numbers inside the first five ticks of the wind-up");
    }

    // A swing that outlasted its own cooldown would let a second cast overlap the first.
    [Fact]
    public void EveryShippedMeleeArc_IsReadyAgainOnlyAfterItsSwingEnds()
    {
        SkillDefinition[] arcs = ContentCatalog.Shipped.Skills.Where(s => s.Kind == SkillKind.MeleeArc).ToArray();
        Assert.NotEmpty(arcs);
        Assert.All(arcs, arc => Assert.True(
            arc.CooldownTicks >= MeleeArcSwing.TotalTicks,
            $"{arc.Key} cools down in {arc.CooldownTicks} ticks, before its {MeleeArcSwing.TotalTicks}-tick swing ends"));
    }

    // The server times a swing from Cleave's marks; the constants stay for the client's readers.
    [Fact]
    public void The_Mirror_Equals_The_Marks_Of_Cleave()
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill("skill.cleave", out SkillDefinition? cleave));
        Assert.Equal(8, cleave!.Timing.TickOf(SkillMarkKind.StrikeBegin));
        Assert.Equal(14, cleave.Timing.TickOf(SkillMarkKind.StrikeEnd));
        Assert.Equal(30, cleave.Timing.EndTick);

        Assert.Equal(8, MeleeArcSwing.WindupTicks);
        Assert.Equal(14 - 8, MeleeArcSwing.ActiveTicks);
        Assert.Equal(30 - 14, MeleeArcSwing.RecoveryTicks);
        Assert.Equal(30, MeleeArcSwing.TotalTicks);
    }

    [Fact]
    public void No_Server_Code_Reads_The_Mirror()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "dream", "dream.csproj")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        string[] sources = Directory.GetFiles(
            Path.Combine(root!.FullName, "dream", "Simulation", "Runtime"), "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(sources);
        Assert.Empty(sources
            .Where(file => File.ReadAllText(file).Contains(nameof(MeleeArcSwing), StringComparison.Ordinal))
            .Select(Path.GetFileName));
    }

    [Fact]
    public void TheShippedCleave_CostsFiveMana_AndHitsEveryTarget()
    {
        Assert.True(ContentCatalog.Shipped.TryGetSkill("skill.cleave", out SkillDefinition? cleave));
        Assert.Equal(SkillKind.MeleeArc, cleave!.Kind);
        Assert.Equal(5, cleave.ManaCost);
        Assert.Equal(SkillDefinition.AllTargets, cleave.MaxTargets);
    }
}
