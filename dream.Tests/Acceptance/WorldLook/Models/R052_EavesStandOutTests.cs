using System.Numerics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// R052: in the shipped houses the eaves stand out from the wall behind them by at least 3 cm. An eave side is one a
// slope of the roof faces; the wall behind is the plane that side of the house shows (see Facade).
// At the base the roofs end 23 cm or more beyond the front and back walls.
public class R052_EavesStandOutTests
{
    // Author's readings: a roof slope is at least half a square metre above the player's waist, two sides have one.
    private const float SlopeArea = 0.5f;
    private const float SlopeHeight = 0.8f;

    [WorldLookFact("R052")]
    public void EveryHouseHasEavesStandingOut()
    {
        var bad = new List<string>();
        foreach (ModelSoup house in ShippedModels.Load("R052", "props", ShippedModels.Houses))
        {
            float[] overhangs = Overhangs(house);
            if (!HasEaves(overhangs))
            {
                bad.Add($"{house.Name} [{string.Join(" ", overhangs.Select(o => o.ToString("0.000")))}]");
            }
        }

        Assert.True(bad.Count == 0,
            $"R052: looked for two or more roof sides ending {Facade.Step} m beyond their wall, measured overhangs in m: "
            + string.Join(", ", bad));
    }

    [WorldLookFact("R052")]
    public void TheMeasureRefusesARoofThatEndsAtTheWall()
    {
        Assert.True(HasEaves(Overhangs(MadeHouse.WithEaves(0.2f))), "R052: the measure missed eaves 20 cm out");
        Assert.False(HasEaves(Overhangs(MadeHouse.WithEaves(0.01f))), "R052: the measure took a flush roof for eaves");
    }

    private static bool HasEaves(float[] overhangs) => overhangs.Length >= 2 && overhangs.All(o => o >= Facade.Step);

    // For each side that a slope of the roof faces: how far the slope reaches beyond the wall of that side.
    private static float[] Overhangs(ModelSoup house)
    {
        // Timber is left out: a chamfered rail is not a roof.
        var roofs = Smear.Pieces(house.Faces)
            .Where(piece => !Smear.IsTimber(piece))
            .SelectMany(piece => piece)
            .Where(f => f.Normal.Y is > 0.3f and < 0.97f && f.Centre.Y > SlopeHeight)
            .ToList();
        var overhangs = new List<float>();
        foreach (Vector3 side in Facade.Sides)
        {
            var facing = roofs.Where(f => Vector3.Dot(f.Normal, side) > 0.3f).ToList();
            if (facing.Sum(f => f.Area) >= SlopeArea && Facade.Look(house.Faces, side) is { } facade)
            {
                float reach = facing.Max(f => Math.Max(Vector3.Dot(f.A, side), Math.Max(Vector3.Dot(f.B, side), Vector3.Dot(f.C, side))));
                overhangs.Add(reach - facade.Wall);
            }
        }

        return [.. overhangs];
    }
}
