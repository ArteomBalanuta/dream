using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Lock;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R142, as D-23 decides it: an accepted cast that ends early keeps its mana spent and its cooldown running, also when no
// hit has fallen yet.
public sealed class R142_EndedCastGivesNothingBackTests
{
    private const string Id = "R142";

    private static readonly Vector3 From = new(44.5f, 1.5f, 42.5f);

    [NewSkillsAcceptanceFact(Id)]
    public void ManaStaysSpentAndTheCooldownRunsOn()
    {
        Measures.Proves(Id, Measures.GivenBack(50, 36, 15, 1, true), Measures.GivenBack(50, 50, 15, 1, true));
        Assert.NotNull(Measures.GivenBack(50, 36, 15, 1, false));

        Arena.Run(Id, arena =>
        {
            arena.Join("watcher", Casts.Aside);
            SkillDefinition whirlwind = Casts.Row(Id, "skill.whirlwind");
            List<string> wrong = [];
            foreach (Cut cut in Enum.GetValues<Cut>())
            {
                string name = $"caster-{cut}";
                Fighter caster = arena.Join(name, From);
                caster.Refresh();
                int before = caster.Combatant.CurrentMana;
                ulong start = caster.MustCast(whirlwind.Key, Vector3.UnitZ);
                // Before the first strike.
                int cutAge = whirlwind.Timing.Marks.Span[0].Tick / 2;
                Casts.StepTo(arena, start, cutAge);
                Casts.Apply(cut, caster);
                arena.Step(8);
                if (cut == Cut.Disconnect)
                {
                    // Back after three seconds, as in scenario 4.
                    arena.Step(192);
                    caster = arena.Join(name);
                }

                Check(arena, caster, whirlwind, before, start, $"{cut}", wrong);

                // Still running shortly before its full length, past a respawn (320 ticks).
                Casts.StepTo(arena, start, whirlwind.CooldownTicks - 8);
                if (caster.IsReady(whirlwind.Key))
                {
                    wrong.Add($"{cut}: the cooldown ended before its {whirlwind.CooldownTicks} ticks");
                }

                caster.Leave();
            }

            Assert.True(wrong.Count == 0, $"{Id}: {string.Join("; ", wrong)}");
        });
    }

    private static void Check(Arena arena, Fighter caster, SkillDefinition skill, int manaBefore, ulong start, string what,
        List<string> wrong)
    {
        // Regeneration gives at most one amount per interval, and one more for where the interval began.
        int regenerated = (((int)(arena.Tick - start) / PlayerManaRules.RegenIntervalTicks) + 1)
            * PlayerManaRules.RegenAmount(caster.Combatant.Level);
        if (Measures.GivenBack(manaBefore, caster.Combatant.CurrentMana, skill.ManaCost, regenerated,
            !caster.IsReady(skill.Key)) is string fault)
        {
            wrong.Add($"{what}: {fault}");
        }
    }
}
