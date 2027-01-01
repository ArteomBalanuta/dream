using Dream.Tests.Acceptance.NewSkills.Support.Ground;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R078_EffectsLightTheNightTests
{
    // The author's own reading of "glows": this many changed pixels brighter than middle grey
    // near the caster at midnight. Idle noise at the base makes up to about 110 on the whole picture.
    private const int GlowPixels = 150;

    [NewSkillsAcceptanceFact("R078")]
    public void AtMidnightEachGlowingEffectLightsTheGroundNearIt()
    {
        Assert.True(Measures.LightsGround(1, 0) && Measures.LightsGround(0, 3), "R078: the measure refuses a lit ground");
        Assert.True(!Measures.LightsGround(0, 1), "R078: the measure accepts a dark ground");

        Looks looks = Looks.Night("R078");
        Looks.AssertSeen("R078", looks.Casts);

        // A burning star glows, whatever is measured of it.
        string[] glowing = [.. Looks.Eight.Where(skill => skill == "skill.falling-star" || looks.Casts[skill].BrightPixels >= GlowPixels)];
        string[] dark = [.. glowing.Where(skill => !Measures.LightsGround(looks.Casts[skill].NewLights, looks.Casts[skill].BrighterPlaces))
            .Select(skill => $"{skill} ({looks.Casts[skill].BrightPixels} bright pixels) adds no light and brightens {looks.Casts[skill].BrighterPlaces} of 4 places")];
        Assert.True(dark.Length == 0, $"R078: looked for light on the ground at midnight. {string.Join("; ", dark)}");
    }
}
