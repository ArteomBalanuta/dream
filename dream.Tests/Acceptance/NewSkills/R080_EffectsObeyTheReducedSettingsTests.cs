using Dream.Tests.Acceptance.NewSkills.Support.Ground;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R080_EffectsObeyTheReducedSettingsTests
{
    [NewSkillsAcceptanceFact("R080")]
    public void WithReducedEffectsLessIsDrawnOrLitAndTheHitAreasStay()
    {
        Assert.True(Less(10f, 1000, 2f, 1000) && Less(0f, 1000, 0f, 500), "R080: the measure refuses a reduced effect");
        Assert.True(!Less(10f, 1000, 10f, 1000), "R080: the measure accepts an effect that ignores the settings");

        Looks looks = Looks.Reduce("R080");
        Looks.AssertSeen("R080", looks.Casts);
        Assert.True(looks.Reduced.Count > 0, $"R080: looked for the settings for reduced effects: {looks.LookSettings}");
        Looks.AssertSeen("R080", looks.Reduced);
        float lit = Looks.Eight.Sum(skill => looks.Casts[skill].Lit);
        long drawn = Looks.Eight.Sum(skill => looks.Casts[skill].Drawn);
        float litThen = Looks.Eight.Sum(skill => looks.Reduced[skill].Lit);
        long drawnThen = Looks.Eight.Sum(skill => looks.Reduced[skill].Drawn);
        Assert.True(Less(lit, drawn, litThen, drawnThen),
            $"R080: the eight light {lit:F1} and draw {drawn} pixels, with reduced effects {litThen:F1} and {drawnThen}");

        // What shows the area of a hit stays: a quarter of what was drawn at least. War Cry has no area.
        string[] gone = [.. Looks.Eight.Where(skill => skill != "skill.war-cry" && looks.Reduced[skill].Art.Count < looks.Casts[skill].Art.Count / 4)
            .Select(skill => $"{skill} {looks.Reduced[skill].Art.Count} of {looks.Casts[skill].Art.Count} pixels")];
        Assert.True(gone.Length == 0, $"R080: with reduced effects the area of a hit is no longer shown: {string.Join("; ", gone)}");
    }

    // Less by a tenth at least, in light or in pixels: two runs of the same effects differ by a few percent.
    private static bool Less(float lit, long drawn, float litThen, long drawnThen) => litThen < lit * 0.9f || drawnThen < drawn * 0.9;
}
