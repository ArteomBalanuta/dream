using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// R053: in the shipped houses (each of the three, as slice S07 is done) the doors are set back into the wall by at
// least 3 cm (see Facade). A door that stands proud or flush is not found, so the house shows none.
public class R053_DoorsAreRecessedTests
{
    [WorldLookFact("R053")]
    public void EveryHouseHasARecessedDoor()
    {
        string[] bad = ShippedModels.Load("R053", "props", ShippedModels.Houses)
            .Where(house => Count(house) == 0)
            .Select(house => house.Name)
            .ToArray();

        Assert.True(bad.Length == 0,
            $"R053: looked for a door set back {Facade.Step} m behind the wall, found none on: {string.Join(", ", bad)}");
    }

    [WorldLookFact("R053")]
    public void TheMeasureRefusesAFlushOrProudDoor()
    {
        Assert.Equal(1, Count(MadeHouse.WithOpenings(0.08f, 0f)));
        Assert.Equal(0, Count(MadeHouse.WithOpenings(-0.05f, 0f)));
        Assert.Equal(0, Count(MadeHouse.WithOpenings(0.01f, 0f)));
    }

    private static int Count(ModelSoup house) =>
        Facade.Sides.Sum(side => Facade.Look(house.Faces, side)?.Recesses().Count(Facade.IsDoor) ?? 0);
}
