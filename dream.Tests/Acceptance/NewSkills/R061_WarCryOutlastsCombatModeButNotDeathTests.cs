using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Refusals;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R061_WarCryOutlastsCombatModeButNotDeathTests
{
    // What a Bolt does: without a cry, under one, after the caster left Combat mode, after death and after a new join;
    // under a second cry, past the end of the first one and past the end of the second.
    private readonly record struct Amounts(
        int Plain, int Cried, int AfterModeLeft, int AfterDeath, int AfterRejoin, int CriedTwice, int PastFirstEnd, int PastSecondEnd);

    private static string? Judge(Amounts a)
    {
        bool Plain(int amount) => Math.Abs(amount - a.Plain) <= 1;
        List<string> problems = [];
        if (a.Cried <= a.Plain)
        {
            problems.Add($"the cry did not strengthen: a Bolt did {a.Cried}, {a.Plain} without");
        }

        if (Math.Abs(a.AfterModeLeft - a.Cried) > 1)
        {
            problems.Add($"leaving Combat mode changed the strengthened Bolt from {a.Cried} to {a.AfterModeLeft}");
        }

        if (!Plain(a.AfterDeath))
        {
            problems.Add($"death did not end it: a Bolt did {a.AfterDeath}, {a.Plain} without");
        }

        if (!Plain(a.AfterRejoin))
        {
            problems.Add($"disconnecting did not end it: a Bolt did {a.AfterRejoin}, {a.Plain} without");
        }

        if (Math.Abs(a.CriedTwice - a.Cried) > 1)
        {
            problems.Add($"a second cry added up: a Bolt did {a.CriedTwice}, {a.Cried} under one");
        }

        if (a.PastFirstEnd <= a.Plain)
        {
            problems.Add($"a second cry did not renew the time: past the first end a Bolt did {a.PastFirstEnd}");
        }

        if (!Plain(a.PastSecondEnd))
        {
            problems.Add($"the renewed strengthening did not end: a Bolt did {a.PastSecondEnd}, {a.Plain} without");
        }

        return problems.Count == 0 ? null : string.Join("; ", problems);
    }

    [NewSkillsAcceptanceFact("R061")]
    public void Strengthening_StaysAfterCombatMode_AndEndsWithDeathAndDisconnect()
    {
        Assert.True(Judge(new Amounts(120, 150, 150, 120, 120, 150, 150, 120)) == null, "R061: the measure refuses a good example");
        SkillDefinition skill = WarCry.Skill("R061");

        int plain = 0, cried = 0, afterModeLeft = 0, afterDeath = 0, afterRejoin = 0, criedTwice = 0, pastFirstEnd = 0, pastSecondEnd = 0;
        Arena.Run("R061", arena =>
        {
            WarCry cry = new(arena);
            plain = cry.Bolt();
            ulong start = cry.Cry();
            cry.StepPastStrike(skill, start);
            cried = cry.Bolt();

            cry.Caster.Mode = PlayerInteractionMode.Building;
            arena.Step(8);
            cry.Caster.Mode = PlayerInteractionMode.Combat;
            arena.Step(2);
            afterModeLeft = cry.Bolt();
        });

        Arena.Run("R061", arena =>
        {
            WarCry cry = new(arena);
            ulong start = cry.Cry();
            cry.StepPastStrike(skill, start);
            Fighter caster = cry.Caster;
            caster.Protected = false;
            caster.Seat.ProtectedThroughTick = 0;
            caster.Combatant.ApplyDamage(1_000_000);
            Assert.True(!caster.Combatant.Health.IsAlive, "R061: the caster could not be killed");
            arena.Step(PlayerRespawnRules.DelayTicks + 8);
            Assert.True(caster.Combatant.Health.IsAlive, "R061: the caster did not come back after death");
            caster.Protected = true;
            caster.Place(WarCry.Stand);
            caster.SteadyDamage();
            afterDeath = cry.Bolt();
        });

        Arena.Run("R061", arena =>
        {
            WarCry cry = new(arena);
            ulong start = cry.Cry();
            cry.StepPastStrike(skill, start);
            cry.Reconnect();
            afterRejoin = cry.Bolt();
        });

        Arena.Run("R061", arena =>
        {
            WarCry cry = new(arena);
            ulong first = cry.Cry();
            cry.StepTo(first + (ulong)(skill.StrengthenTicks / 2));
            ulong second = cry.Cry();
            cry.StepPastStrike(skill, second);
            criedTwice = cry.Bolt();
            cry.StepTo(WarCry.OverAt(skill, first));
            pastFirstEnd = cry.Bolt();
            cry.StepTo(WarCry.OverAt(skill, second));
            pastSecondEnd = cry.Bolt();
        });

        string? problem = Judge(new Amounts(plain, cried, afterModeLeft, afterDeath, afterRejoin, criedTwice, pastFirstEnd, pastSecondEnd));
        Assert.True(problem == null, $"R061: {problem}");
    }
}
