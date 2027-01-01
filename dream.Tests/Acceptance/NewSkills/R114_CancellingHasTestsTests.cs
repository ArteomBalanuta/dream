using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Covered;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R114_CancellingHasTestsTests
{
    private const string Id = "R114";

    [NewSkillsAcceptanceFact(Id)]
    public void EverySkillIsCastByATestThatCutsACastShort()
    {
        SkillDefinition[] eight = Eight.Skills(Id);
        string[] every =
        [
            TestSources.Casts,
            @"\bDied\b|Death|\bKill|LeftCombat|PlayerInteractionMode\.Building|Disconnect|Detach|CastEndReason|[Cc]ancel"
        ];
        TestSources.ShowSearch(Id, eight[0], "Disconnect(); Assert.Empty(Hits);", every);

        string[] missing = TestSources.Missing(TestSources.Read(Id), eight, every);

        Assert.True(missing.Length == 0, $"{Id}: no test outside this folder cuts short a cast of: {string.Join(", ", missing)}");
    }

    [NewSkillsAcceptanceFact(Id)]
    public void LeavingCombatModeStopsWhirlwindBeforeItsSecondTurn()
    {
        Arena.Run(Id, arena =>
        {
            Fighter caster = arena.Join("caster", new Vector3(44.5f, 1.5f, 40f));
            var enemy = arena.Enemy(new Vector3(44.5f, 1f, 41.5f));
            SkillTiming timing = Eight.Row(Id, "skill.whirlwind").Timing;
            ulong start = caster.MustCast("skill.whirlwind", Vector3.UnitZ);
            ulong leave = start + (ulong)timing.TickOf(SkillMarkKind.Strike) + 4;
            while (arena.Tick < leave)
            {
                arena.Step();
            }

            caster.Mode = PlayerInteractionMode.Building;
            arena.Step(timing.EndTick);

            Assert.True(arena.HitsOn(enemy).Any(hit => hit.Tick <= leave), $"{Id}: the first turn of Whirlwind hit nothing");
            ulong[] after = [.. arena.HitsOn(enemy).Where(hit => hit.Tick > leave + 1).Select(hit => hit.Tick - start)];
            Assert.True(after.Length == 0, $"{Id}: Whirlwind still hit at the ticks [{string.Join(", ", after)}] after leaving Combat mode");
        });
    }
}
