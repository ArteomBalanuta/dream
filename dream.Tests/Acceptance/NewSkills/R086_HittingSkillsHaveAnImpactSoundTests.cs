using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Files;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R086_HittingSkillsHaveAnImpactSoundTests
{
    private const string Id = "R086";

    // Ticks around the server's hit in which the client may play its sound (own reading).
    private const ulong Before = 3;
    private const ulong After = 12;

    // Metres ahead where the enemy stands, inside what the skill reaches: the radius, the lane, the way or the place
    // aimed at, which is 5 m ahead (own reading of the specification's shapes).
    private static readonly Dictionary<string, float> EnemyAt = new()
    {
        ["skill.whirlwind"] = 2f,
        ["skill.leap-slam"] = 6.2f,
        ["skill.ground-slam"] = 4f,
        ["skill.dash-strike"] = 3f,
        ["skill.multishot"] = 5f,
        ["skill.falling-star"] = 5f,
        ["skill.frost-nova"] = 3f
    };

    [NewSkillsAcceptanceFact(Id)]
    public void EachNewSkillThatHitsIsHeardAtTheImpact()
    {
        List<string> failures = [];
        Stage.Run(Id, stage =>
        {
            Casting.AddBystander(stage);
            SkillDefinition[] hitting = [.. Eight.Rows(Id).Where(row => row.DamagePercent > 0)];
            Assert.Equal(EnemyAt.Count, hitting.Length);
            foreach (SkillDefinition row in hitting)
            {
                Cast cast = Casting.ByKey(stage, row, EnemyAt[row.Key]);
                if (cast.Start == 0)
                {
                    failures.Add(cast.Nothing(row));
                    continue;
                }

                if (cast.Hits.Count == 0)
                {
                    failures.Add($"{row.Key} hit nothing {EnemyAt[row.Key]} m ahead, so there was no impact to hear");
                    continue;
                }

                ulong hit = cast.Hits[0];
                Heard[] heard = [.. cast.Sounds.Where(sound =>
                    sound.Tick + Before >= hit && sound.Tick <= hit + After && Casting.OfASkill(sound.Id))];
                if (heard.Length == 0)
                {
                    failures.Add($"no sound was heard when {row.Key} hit, {hit - cast.Start} ticks after the cast");
                    continue;
                }

                failures.AddRange(heard.Select(sound => SoundFiles.Fault(sound.Id)).OfType<string>().Distinct());
            }
        });
        Eight.NoneFails(Id, failures);
    }
}
