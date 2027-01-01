using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// R048: the walls of the shipped houses have textures that are not smeared (the measure and its bars: Smear).
public class R048_WallTexturesAreNotSmearedTests
{
    [WorldLookFact("R048")]
    public void TheWallsOfEveryHouseHaveAnEvenTexture()
    {
        var parts = ShippedModels.Load("R048", "props", ShippedModels.Houses)
            .Select(house => (house.Name, Smear.Of(house, HousePart.Wall)))
            .ToList();

        Smear.AssertNotSmeared("R048", "walls", parts);
    }

    [WorldLookFact("R048")]
    public void TheMeasureRefusesAStretchedWall()
    {
        Assert.True(SharpShare(64f) >= Smear.MinShare, "R048: the measure refused a made-up house with an even texture");
        Assert.True(SharpShare(16f) < Smear.MinShare, "R048: the measure accepted a made-up house with a texture stretched 4:1");
    }

    private static double SharpShare(float texelsV) =>
        Smear.SharpShare(Smear.Of(Made(texelsV), HousePart.Wall));

    private static ModelSoup Made(float texelsV)
    {
        return new ModelSoup("made").Box(new(-1f, 0f, -0.8f), new(1f, 1.6f, 0.8f), texelsV: texelsV);
    }
}
