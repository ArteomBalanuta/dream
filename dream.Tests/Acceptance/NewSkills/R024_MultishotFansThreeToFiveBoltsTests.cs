using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Tests.Acceptance.NewSkills.Support.Strikes;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R024_MultishotFansThreeToFiveBoltsTests
{
    // Far enough for neighbouring bolts to be more than half a lane apart, and well inside the range.
    private const float Distance = 8f;

    [NewSkillsAcceptanceFact("R024")]
    public void Multishot_HitsThreeToFiveOfAFanAndNothingBehind()
    {
        Struck hit = Field.Example(true, 16);
        Struck missed = Field.Example(true);
        Assert.Empty(Faults(5, [hit, hit, hit, Field.Example(false)]));
        Assert.NotEmpty(Faults(5, [hit, missed, missed]));
        Assert.NotEmpty(Faults(6, [hit, hit, hit]));
        Assert.NotEmpty(Faults(5, [hit, hit, hit, hit, hit, hit]));
        Assert.NotEmpty(Faults(5, [hit, hit, hit, Field.Example(false, 16)]));

        SkillDefinition skill = Field.Skill("R024", "skill.multishot");
        Span<Vector3> directions = stackalloc Vector3[SkillShapes.MaxBolts];
        int count = SkillShapes.BoltDirections(skill, Field.Ahead, directions);
        Assert.True(count > 0, $"R024: the content gives Multishot no fan of bolts ({skill.Bolts} bolts)");

        // One figure on the line of each bolt of the content, and the same fan mirrored behind the caster.
        List<Spot> spots = [];
        for (int i = 0; i < count; i++)
        {
            Vector3 along = directions[i];
            spots.Add(new Spot($"on the line of bolt {i + 1}", Field.Ground + (along * Distance), Meant: true));
            spots.Add(new Spot($"behind, against bolt {i + 1}", Field.Ground - (along * (Distance * 0.5f)), Meant: false));
        }

        Field.NoFaults("R024", Faults(skill.Bolts, Field.MustCast("R024", skill, spots)));
    }

    // Three to five is the specification's (2.5).
    private static List<string> Faults(int bolts, IReadOnlyList<Struck> figures)
    {
        List<string> faults = [];
        if (bolts is < 3 or > 5)
        {
            faults.Add($"the content has {bolts} bolts, not three to five");
        }

        int hit = figures.Count(f => f.Spot.Meant && f.Ages.Count > 0);
        if (hit is < 3 or > 5)
        {
            faults.Add($"{hit} figures of the fan were hit, not three to five");
        }

        if (figures.Any(f => !f.Spot.Meant && f.Ages.Count > 0))
        {
            faults.Add("a figure behind the caster was hit");
        }

        return faults;
    }
}
