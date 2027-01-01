using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// R050: the timber of shipped houses and props has textures that are not smeared (the measure and its bars: Smear).
// In a house and the well the timber is the long, thin pieces; the wooden props are measured whole.
public class R050_TimberTexturesAreNotSmearedTests
{
    [WorldLookFact("R050")]
    public void TheTimberOfHousesAndPropsHasAnEvenTexture()
    {
        var parts = ShippedModels.Load("R050", "props", [.. ShippedModels.Houses, "well"])
            .Select(model => (model.Name, Smear.Of(model, HousePart.Timber)))
            .ToList();
        parts.AddRange(ShippedModels.Load("R050", "props", ShippedModels.TimberProps)
            .Select(model => (model.Name, AboveTheGround(model))));

        Smear.AssertNotSmeared("R050", "timber", parts);
    }

    [WorldLookFact("R050")]
    public void TheMeasureRefusesAStretchedBeam()
    {
        Assert.True(Smear.SharpShare(Smear.Of(Beam(64f), HousePart.Timber)) >= Smear.MinShare,
            "R050: the measure refused a made-up beam with an even texture");
        Assert.True(Smear.SharpShare(Smear.Of(Beam(16f), HousePart.Timber)) < Smear.MinShare,
            "R050: the measure accepted a made-up beam with a texture stretched 4:1");
    }

    private static ModelSoup Beam(float texelsV) =>
        new ModelSoup("made").Box(new(-0.05f, 0f, -0.05f), new(0.05f, 1.5f, 0.05f), texelsV: texelsV);

    // Without the flat patch of ground shade, which is no timber.
    private static IReadOnlyList<ModelFace> AboveTheGround(ModelSoup model) =>
        model.Faces.Where(f => Math.Max(f.A.Y, Math.Max(f.B.Y, f.C.Y)) > 0.05f).ToList();
}
