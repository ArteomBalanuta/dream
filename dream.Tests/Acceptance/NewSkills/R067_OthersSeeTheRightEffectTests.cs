using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Seen;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R067_OthersSeeTheRightEffectTests
{
    // Right is read as: it appears with the cast, where the skill acts. Which picture it is, the eye judges.
    [NewSkillsAcceptanceFact("R067")]
    public void AnOnlookerSeesEachEffectWhereTheSkillActsTowardPlusX() => Check("+x");

    [NewSkillsAcceptanceFact("R067")]
    public void AnOnlookerSeesEachEffectWhereTheSkillActsTowardMinusX() => Check("-x");

    [NewSkillsAcceptanceFact("R067")]
    public void AnOnlookerSeesEachEffectWhereTheSkillActsTowardPlusZ() => Check("+z");

    [NewSkillsAcceptanceFact("R067")]
    public void AnOnlookerSeesEachEffectWhereTheSkillActsTowardMinusZ() => Check("-z");

    [NewSkillsAcceptanceFact("R067")]
    public void TheMeasureRefusesAnUnchangedPlace()
    {
        Shot dark = new(20, 20, new float[20 * 20 * 3]);
        float[] lit = new float[20 * 20 * 3];
        Array.Fill(lit, 0.5f);

        Assert.False(SeenMeasures.Stands(SeenMeasures.Changed(dark, dark, (_, _) => true), 0), "R067: an unchanged place counted");
        Assert.True(SeenMeasures.Stands(SeenMeasures.Changed(dark, new Shot(20, 20, lit), (_, _) => true), 0), "R067: a lit place did not count");
    }

    private static void Check(string toward)
    {
        IReadOnlyList<CastSeen> casts = SeenRun.Casts("R067", toward);

        SeenRun.AssertAccepted("R067", casts);
        string[] wrong = [.. casts.Where(c => !c.EffectAtPlace).Select(c => $"{c} ({c.PixelsAtPlace} pixels changed there, noise {c.NoiseAtPlace})")];
        Assert.True(wrong.Length == 0, $"R067: no effect where the skill acts for {string.Join(", ", wrong)}");
    }
}
