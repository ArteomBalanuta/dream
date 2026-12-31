using Dream.Simulation.World.Geometry;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

public sealed class R044_SandGroundReadsAsSandTests
{
    [WorldLookFact("R044")]
    public void The_Measure_Refuses_Stripes_And_Worms_And_Takes_Noise() =>
        TileMeasure.AssertTheMeasureDiscriminates("R044", GeometryMaterialId.Sand);

    [WorldLookFact("R044")]
    public void The_Tile_Has_No_Stripes_Or_Worms_And_Its_Own_Colour() =>
        TileMeasure.AssertReadsAsItsMaterial("R044", GeometryMaterialId.Sand);
}
