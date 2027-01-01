using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// R049: the roofs of the shipped houses have textures that are not smeared (the measure and its bars: Smear).
public class R049_RoofTexturesAreNotSmearedTests
{
    [WorldLookFact("R049")]
    public void TheRoofsOfEveryHouseHaveAnEvenTexture()
    {
        var parts = ShippedModels.Load("R049", "props", ShippedModels.Houses)
            .Select(house => (house.Name, Smear.Of(house, HousePart.Roof)))
            .ToList();

        Smear.AssertNotSmeared("R049", "roofs", parts);
    }

    [WorldLookFact("R049")]
    public void TheMeasureRefusesAStretchedRoof()
    {
        Assert.True(SharpShare(64f) >= Smear.MinShare, "R049: the measure refused a made-up house with an even texture");
        Assert.True(SharpShare(16f) < Smear.MinShare, "R049: the measure accepted a made-up house with a texture stretched 4:1");
    }

    private static double SharpShare(float texelsV) =>
        Smear.SharpShare(Smear.Of(Made(texelsV), HousePart.Roof));

    private static ModelSoup Made(float texelsV)
    {
        ModelSurface thatch = ModelSurface.Flat();
        return new ModelSoup("made")
            .Box(new(-1f, 0f, -0.8f), new(1f, 1.6f, 0.8f))
            .Side(new(-1.1f, 1.6f, 1f), new(2.2f, 0f, 0f), new(0f, 1f, -1f), thatch, 64f, texelsV)
            .Side(new(1.1f, 1.6f, -1f), new(-2.2f, 0f, 0f), new(0f, 1f, 1f), thatch, 64f, texelsV);
    }
}
