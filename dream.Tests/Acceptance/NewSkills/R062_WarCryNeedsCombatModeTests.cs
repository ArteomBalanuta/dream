using Dream.Simulation.Players;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Refusals;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R062_WarCryNeedsCombatModeTests
{
    // Outside Combat mode: what Cleave, War Cry and Mend are told. Then War Cry in Combat mode.
    private readonly record struct Answers(
        bool CleaveOutside, string CleaveReason, bool CryOutside, string CryReason, bool MendOutside, bool CryInCombat, string CryInCombatReason);

    // Cleave's refusal is the base's word for "wrong mode".
    private static string? Judge(Answers a)
    {
        List<string> problems = [];
        if (a.CleaveOutside)
        {
            problems.Add("Cleave was accepted outside Combat mode");
        }

        if (a.CryOutside)
        {
            problems.Add("War Cry was accepted outside Combat mode");
        }
        else if (a.CryReason != a.CleaveReason)
        {
            problems.Add($"War Cry outside Combat mode was refused with \"{a.CryReason}\", Cleave with \"{a.CleaveReason}\"");
        }

        if (!a.MendOutside)
        {
            problems.Add("Mend was refused outside Combat mode");
        }

        if (!a.CryInCombat)
        {
            problems.Add($"the server refused War Cry in Combat mode: {a.CryInCombatReason}");
        }

        return problems.Count == 0 ? null : string.Join("; ", problems);
    }

    [NewSkillsAcceptanceFact("R062")]
    public void WarCry_IsRefusedOutsideCombatModeForTheMode_AndMendIsNot()
    {
        Assert.True(Judge(new Answers(false, "mode", false, "mode", true, true, "")) == null, "R062: the measure refuses a good example");
        WarCry.Skill("R062");

        Arena.Run("R062", arena =>
        {
            Fighter caster = arena.Join("cryer", WarCry.Stand);
            caster.Mode = PlayerInteractionMode.Building;
            arena.Step(2);
            Answer cleave = caster.Cast("skill.cleave", Vector3.UnitZ);
            caster.Refresh();
            Answer outside = caster.Cast(WarCry.Key, Vector3.UnitZ);
            caster.Refresh();
            int max = caster.Combatant.Health.MaxHealth;
            caster.Combatant.Health.SetAuthoritativeState(max - 60, max);
            Answer mend = caster.Cast("skill.mend");

            caster.Mode = PlayerInteractionMode.Combat;
            arena.Step(2);
            caster.Refresh();
            Answer inside = caster.Cast(WarCry.Key, Vector3.UnitZ);

            string? problem = Judge(new Answers(
                cleave.Accepted, cleave.Reason, outside.Accepted, outside.Reason, mend.Accepted, inside.Accepted, inside.Reason));
            Assert.True(problem == null, $"R062: {problem}");
        });
    }
}
