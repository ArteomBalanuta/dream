using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R068_OthersSeeTheRightDirectionTests
{
    // About 25 degrees, own reading.
    private const float Along = 0.9f;

    private static readonly string[] Aimed =
        ["skill.leap-slam", "skill.ground-slam", "skill.dash-strike", "skill.multishot", "skill.falling-star"];

    [NewSkillsAcceptanceFact("R068")]
    public void AnOnlookerSeesEachSkillTurnedAlongItsAimTowardPlusX() => Check("+x");

    [NewSkillsAcceptanceFact("R068")]
    public void AnOnlookerSeesEachSkillTurnedAlongItsAimTowardMinusX() => Check("-x");

    [NewSkillsAcceptanceFact("R068")]
    public void AnOnlookerSeesEachSkillTurnedAlongItsAimTowardPlusZ() => Check("+z");

    [NewSkillsAcceptanceFact("R068")]
    public void AnOnlookerSeesEachSkillTurnedAlongItsAimTowardMinusZ() => Check("-z");

    [NewSkillsAcceptanceFact("R068")]
    public void TheMeasureTellsOneSideFromTheOther()
    {
        float[] half = new float[20 * 20 * 3];
        for (int i = 0; i < half.Length; i += 3)
        {
            if (i / 3 % 20 >= 10)
            {
                half[i] = 1f;
            }
        }

        Shot dark = new(20, 20, new float[20 * 20 * 3]);
        Shot right = new(20, 20, half);

        Assert.Equal(0, SeenMeasures.Changed(dark, right, (x, _) => x < 10));
        Assert.Equal(200, SeenMeasures.Changed(dark, right, (x, _) => x >= 10));
    }

    private static void Check(string toward)
    {
        IReadOnlyList<CastSeen> casts = SeenRun.Casts("R068", toward);

        SeenRun.AssertAccepted("R068", casts);
        List<string> wrong = [];
        foreach (CastSeen cast in casts)
        {
            if (cast.Facing < Along)
            {
                wrong.Add($"{cast}: the figure looked along the aim at best with cosine {cast.Facing:0.00}");
            }

            if (Aimed.Contains(cast.Skill) && !(cast.EffectAtPlace && cast.PixelsAtPlace > cast.PixelsMirrored))
            {
                wrong.Add($"{cast}: {cast.PixelsAtPlace} pixels changed on the side of the aim, {cast.PixelsMirrored} on the other");
            }
        }

        Assert.True(wrong.Count == 0, $"R068: not in its direction: {string.Join("; ", wrong)}");
    }
}
