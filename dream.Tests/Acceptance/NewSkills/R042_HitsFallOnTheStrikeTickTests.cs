using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Strikes;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R042_HitsFallOnTheStrikeTickTests
{
    private static readonly string[] Eight =
    [
        "skill.whirlwind", "skill.leap-slam", "skill.ground-slam", "skill.dash-strike",
        "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
    ];

    [NewSkillsAcceptanceFact("R042")]
    public void EveryHitOfEachSkill_FallsOnATickItsMarksAllow()
    {
        Assert.Empty(Faults("made-up", [(10, 10), (30, 30)], needsHit: true, [10, 30]));
        Assert.NotEmpty(Faults("made-up", [(10, 10), (30, 30)], needsHit: true, [10, 11]));
        Assert.NotEmpty(Faults("made-up", [(14, 22)], needsHit: true, [0]));
        Assert.NotEmpty(Faults("made-up", [(14, 22)], needsHit: true, []));

        List<string> faults = [];

        // One arena for all eight: a start of its own for each would take most of the run.
        Arena.Run("R042", arena =>
        {
            Fighter caster = Field.Caster(arena);
            foreach (string key in Eight)
            {
                SkillDefinition skill = Field.Skill("R042", key);
                (int From, int To)[] allowed = Allowed(skill);
                if (allowed.Length == 0 || allowed.Any(a => a.From < 0 || a.To < a.From))
                {
                    faults.Add($"{key}: the content lacks the marks of its strike");
                    continue;
                }

                Outcome outcome = Cast(arena, caster, skill);
                faults.AddRange(outcome.Refusal.Length > 0
                    ? [$"{key}: the server refused it: {outcome.Refusal}"]
                    // War Cry strikes nobody: it is the one that needs no hit.
                    : Faults(key, allowed, skill.Kind != SkillKind.Shout, [.. outcome.Figures.SelectMany(f => f.Ages)]));
            }
        });

        Field.NoFaults("R042", faults);
    }

    // The ticks of the marks on which this kind strikes.
    private static (int From, int To)[] Allowed(SkillDefinition skill)
    {
        SkillTiming timing = skill.Timing;
        int At(SkillMarkKind mark) => timing.TickOf(mark);
        (int, int)[] Single(int tick) => [(tick, tick)];

        return skill.Kind switch
        {
            SkillKind.MeleeSpin => [.. timing.Marks.ToArray().Where(m => m.Kind == SkillMarkKind.Strike).Select(m => (m.Tick, m.Tick))],
            SkillKind.LeapStrike => Single(At(SkillMarkKind.Arrive)),
            SkillKind.GroundWave => [(At(SkillMarkKind.Strike), At(SkillMarkKind.WaveEnd))],
            SkillKind.DashStrike => [(At(SkillMarkKind.Depart), At(SkillMarkKind.Arrive))],
            SkillKind.BoltFan => At(SkillMarkKind.Release) < 0
                ? []
                : [(At(SkillMarkKind.Release), At(SkillMarkKind.Release) + skill.FlightTicks)],
            SkillKind.FallingStar => Single(At(SkillMarkKind.Impact)),
            SkillKind.RingBurst => [(At(SkillMarkKind.Strike), At(SkillMarkKind.RingFull))],
            SkillKind.Shout => Single(At(SkillMarkKind.Strike)),
            _ => []
        };
    }

    // One cast with figures where this kind reaches them.
    private static Outcome Cast(Arena arena, Fighter caster, SkillDefinition skill)
    {
        float reach = skill.Radius * 0.7f;
        Vector3? target = null;
        int inPlaceAt = 0;
        List<Spot> spots = [];
        switch (skill.Kind)
        {
            case SkillKind.LeapStrike:
                float leap = MathF.Min(4f, skill.Range * 0.6f);
                target = Field.Ground + (Field.Ahead * leap);
                // Brought to the landing just before the body, which must have a free way there.
                inPlaceAt = skill.Timing.TickOf(SkillMarkKind.Arrive) - 2;
                spots.AddRange(Field.Around(target.Value, reach, meant: true));
                break;
            case SkillKind.FallingStar:
                target = Field.Ground + (Field.Ahead * MathF.Min(4f, skill.Range * 0.5f));
                spots.AddRange(Field.Around(target.Value, reach, meant: true));
                break;
            case SkillKind.GroundWave:
            case SkillKind.DashStrike:
                spots.AddRange(new[] { 0.25f, 0.5f, 0.75f }.Select(part => Field.At($"{part} of the way", skill.Range * part)));
                break;
            case SkillKind.BoltFan:
                spots.Add(Field.At("straight ahead", skill.Range * 0.5f));
                break;
            case SkillKind.Shout:
                spots.Add(Field.At("beside the shout", 2f));
                break;
            default:
                spots.AddRange(Field.Around(Field.Ground, reach, meant: true));
                break;
        }

        return Field.CastIn(arena, caster, skill, spots, target, inPlaceAt);
    }

    private static List<string> Faults(string key, (int From, int To)[] allowed, bool needsHit, int[] ages)
    {
        if (ages.Length == 0)
        {
            return needsHit ? [$"{key}: nothing was hit, so no tick could be seen"] : [];
        }

        int[] wrong = [.. ages.Where(age => !allowed.Any(a => age >= a.From && age <= a.To)).Distinct().Order()];
        return wrong.Length == 0
            ? []
            : [$"{key}: hits on ticks {string.Join(", ", wrong)}, its marks allow {string.Join(" and ", allowed.Select(a => a.From == a.To ? $"{a.From}" : $"{a.From} to {a.To}"))}"];
    }
}
