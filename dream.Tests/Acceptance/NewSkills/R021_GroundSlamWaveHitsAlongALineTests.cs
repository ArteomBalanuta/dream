using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Strikes;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R021_GroundSlamWaveHitsAlongALineTests
{
    [NewSkillsAcceptanceFact("R021")]
    public void GroundSlam_HitsAlongALineNearerBeforeFarther()
    {
        Assert.Empty(Faults([Made(2f, 23), Made(4f, 30), Made(6f, 37), Field.Example(false)]));
        Assert.NotEmpty(Faults([Made(2f, 37), Made(6f, 23)]));
        Assert.NotEmpty(Faults([Made(2f, 20), Made(6f, 20)]));
        Assert.NotEmpty(Faults([Made(2f, 23), Made(6f, 37), Field.Example(false, 30)]));

        SkillDefinition skill = Field.Skill("R021", "skill.ground-slam");

        // Beside the line by clearly more than half its width; at least 3 m (the author's own bar).
        float beside = MathF.Max(3f, (skill.Width * 0.5f) + 1.5f);
        Field.NoFaults("R021", Faults(Field.MustCast("R021", skill,
        [
            Field.At("a quarter of the range ahead", skill.Range * 0.25f),
            Field.At("half the range ahead", skill.Range * 0.5f),
            Field.At("three quarters of the range ahead", skill.Range * 0.75f),
            Field.At("beside the line", skill.Range * 0.5f, beside, meant: false),
            Field.At("behind the caster", -3f, meant: false)
        ])));
    }

    private static Struck Made(float ahead, int age) => new(Field.At($"{ahead} m ahead", ahead), [age]);

    private static List<string> Faults(IReadOnlyList<Struck> figures)
    {
        List<string> faults = Field.Reach(figures);
        int[] first = [.. figures.Where(f => f.Spot.Meant && f.Ages.Count > 0)
            .OrderBy(f => f.Spot.Ground.Z).Select(f => f.Ages.Min())];

        // A wave runs forward: no farther one is hit earlier, and the farthest later than the nearest.
        if (first.Length > 1 && (first.Zip(first.Skip(1)).Any(pair => pair.Second < pair.First) || first[^1] <= first[0]))
        {
            faults.Add($"from near to far the first hits fell on ticks {string.Join(", ", first)}, which is no wave going forward");
        }

        return faults;
    }
}
