using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Lock;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R059, as D-10 decides it: a cast that ends early drops every hit that has not fallen, also those of what has already
// left the caster: the wave of Ground Slam, the star and the bolts.
public sealed class R059_EndedCastDropsItsRemainingHitsTests
{
    private const string Id = "R059";

    private static readonly Vector3 From = new(44.5f, 1.5f, 38.5f);

    [NewSkillsAcceptanceFact(Id)]
    public void WaveStarAndBoltsUnderWayHitNobodyAfterTheEnd()
    {
        Measures.Proves(Id, Measures.HitsAfterCut([21], [], 16), Measures.HitsAfterCut([21], [21], 16));

        Arena.Run(Id, arena =>
        {
            arena.Join("watcher", Casts.Aside);
            List<string> wrong = [];
            int trial = 0;

            // Each is ended after it has left the caster and before it reaches the enemy.
            foreach ((string key, float ahead, Func<SkillTiming, int> cutAge) in new (string, float, Func<SkillTiming, int>)[]
            {
                ("skill.ground-slam", 7f,
                    t => (t.TickOf(SkillMarkKind.Strike) + t.TickOf(SkillMarkKind.WaveEnd)) / 2),
                ("skill.multishot", 12f, t => t.TickOf(SkillMarkKind.Release) + 2),
                ("skill.falling-star", 8f,
                    t => (t.TickOf(SkillMarkKind.Release) + t.TickOf(SkillMarkKind.Impact)) / 2)
            })
            {
                SkillDefinition skill = Casts.Row(Id, key);
                Vector3 target = new(From.X, 1f, From.Z + ahead);
                EnemyActor enemy = arena.Enemy(target);
                int watched = skill.Timing.EndTick + 8;
                int at = cutAge(skill.Timing);
                int[] control = Casts.HitAges(arena, $"p{trial++}", From, key, enemy, target, null, 0, watched);
                foreach (Cut cut in Enum.GetValues<Cut>())
                {
                    int[] ages = Casts.HitAges(arena, $"p{trial++}", From, key, enemy, target, cut, at, watched);
                    if (Measures.HitsAfterCut(control, ages, at) is string fault)
                    {
                        wrong.Add($"{key}, {cut}: {fault}");
                    }
                }

                // Out of the next skill's way.
                arena.Hold(enemy, Casts.Away);
            }

            Assert.True(wrong.Count == 0, $"{Id}: {string.Join("; ", wrong)}");
        });
    }
}
