using Dream.Simulation.World.Geometry;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

public sealed class R043_DirtGroundReadsAsDirtTests
{
    [WorldLookFact("R043")]
    public void The_Measure_Refuses_Stripes_And_Worms_And_Takes_Noise() =>
        TileMeasure.AssertTheMeasureDiscriminates("R043", GeometryMaterialId.Dirt);

    [WorldLookFact("R043")]
    public void The_Tile_Has_No_Stripes_Or_Worms_And_Its_Own_Colour() =>
        TileMeasure.AssertReadsAsItsMaterial("R043", GeometryMaterialId.Dirt);
}
