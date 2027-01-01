using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Covered;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R113_TimingWindowsHaveTestsTests
{
    private const string Id = "R113";

    [NewSkillsAcceptanceFact(Id)]
    public void EverySkillIsCastByATestThatLooksAtItsTiming()
    {
        SkillDefinition[] eight = Eight.Skills(Id);
        string[] every = [TestSources.Casts, @"\bTickOf\b|\bSkillMarkKind\b|\bTiming\b|\bStrikeBegin\b|\bMarkSeconds\b|[Ww]indow"];
        TestSources.ShowSearch(Id, eight[0], "int at = skill.Timing.TickOf(SkillMarkKind.Strike);", every);

        string[] missing = TestSources.Missing(TestSources.Read(Id), eight, every);

        Assert.True(missing.Length == 0, $"{Id}: no test outside this folder casts and checks the timing of: {string.Join(", ", missing)}");
    }

    [NewSkillsAcceptanceFact(Id)]
    public void GroundSlamHitsFromItsStrikeToTheEndOfItsWaveAndNotBefore()
    {
        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("caster", new Vector3(44.5f, 1.5f, 40f));
            var enemy = arena.Enemy(new Vector3(44.5f, 1f, 43f));
            SkillTiming timing = Eight.Row(Id, "skill.ground-slam").Timing;
            ulong start = caster.MustCast("skill.ground-slam", Vector3.UnitZ);
            arena.Step(timing.EndTick);

            ulong[] ages = [.. arena.HitsOn(enemy).Where(hit => hit.Tick >= start).Select(hit => hit.Tick - start)];
            ulong first = (ulong)timing.TickOf(SkillMarkKind.Strike);
            ulong last = (ulong)timing.TickOf(SkillMarkKind.WaveEnd);
            Assert.True(ages.Length > 0 && ages.All(age => age >= first && age <= last),
                $"{Id}: Ground Slam hit at the ticks [{string.Join(", ", ages)}] of the cast, its window is {first} to {last}");
        });
    }
}
