using Dream.Rendering.Ui;
using Xunit;

namespace Dream.Tests.Acceptance.Equipment;

public sealed class DesignHelperTests
{
    // Two pixels side by side: an opaque one and a fully transparent one.
    private static readonly byte[] Sheet = [10, 20, 30, 255, 40, 50, 60, 0];

    [Fact]
    public void PictureHashIgnoresTheColourOfATransparentPixel() => Assert.Equal(
        DesignMeasure.PictureHash(Sheet, 2, 0, 0, 2, 1),
        DesignMeasure.PictureHash([10, 20, 30, 255, 0, 0, 0, 0], 2, 0, 0, 2, 1));

    [Fact]
    public void PictureHashTellsAChangedPixelAndAChangedSize()
    {
        string before = DesignMeasure.PictureHash(Sheet, 2, 0, 0, 2, 1);

        Assert.NotEqual(before, DesignMeasure.PictureHash([11, 20, 30, 255, 40, 50, 60, 0], 2, 0, 0, 2, 1));
        Assert.NotEqual(before, DesignMeasure.PictureHash(Sheet, 2, 0, 0, 1, 1));
    }

    [Fact]
    public void MovedAcceptsTheSameRectanglesAndNamesAShiftedOrMissingOne()
    {
        UiRect[] recorded = [new(0, 0, 4, 4), new(8, 0, 4, 4)];

        Assert.Empty(DesignMeasure.Moved("tile", recorded, [new(0, 0, 4, 4), new(8, 0, 4, 4)]));
        Assert.StartsWith("tile 1:", Assert.Single(DesignMeasure.Moved("tile", recorded, [recorded[0], new(9, 0, 4, 4)])));
        Assert.Single(DesignMeasure.Moved("tile", recorded, [recorded[0]]));
    }
}
