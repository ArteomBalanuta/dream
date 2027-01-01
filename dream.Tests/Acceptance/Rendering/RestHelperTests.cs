using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// The measure of "looks as today" accepts a good made-up picture and refuses a bad one.
public sealed class RestHelperTests
{
    private const int Width = 64;

    private const int Height = 48;

    private static byte[] Grey(byte value)
    {
        var rgb = new byte[Width * Height * 3];
        Array.Fill(rgb, value);
        return rgb;
    }

    // Raises one channel of the 2 x 2 pixels of tile 5,3.
    private static byte[] WithTile(int raise)
    {
        byte[] rgb = Grey(100);
        for (int y = 6; y < 8; y++)
        {
            for (int x = 10; x < 12; x++)
            {
                rgb[((y * Width + x) * 3) + 1] += (byte)raise;
            }
        }

        return rgb;
    }

    private static byte[] Means(byte[] rgb) => RestTiles.Means(rgb, Width, Height);

    [Fact]
    public void AcceptsTheSamePictureAndATileAtTheLimit()
    {
        Assert.Empty(RestTiles.Differences(Means(Grey(100)), Means(Grey(100))));
        Assert.Empty(RestTiles.Differences(Means(Grey(100)), Means(WithTile(RestTiles.Limit))));
    }

    [Fact]
    public void RefusesOneTileBeyondTheLimitAndNamesIt()
    {
        List<string> lines = RestTiles.Differences(Means(Grey(100)), Means(WithTile(RestTiles.Limit + 1)));

        Assert.Equal("tile 5,3: 100 100 100 recorded, 100 103 100 measured", Assert.Single(lines));
    }

    [Fact]
    public void ChecksAgainstRecordedValuesAndWritesTheMeasuredOnes()
    {
        var recorded = new Dictionary<string, string> { ["grey"] = Convert.ToBase64String(Means(Grey(100))) };

        RestTiles.Check("R000", "RestMadeUpValues", recorded, [("grey", Means(Grey(100)))]);
        var failure = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() =>
            RestTiles.Check("R000", "RestMadeUpValues", recorded, [("grey", Means(WithTile(9))), ("new", Means(Grey(1)))]));

        Assert.Contains("grey: 1 of 768 tiles moved", failure.Message);
        Assert.Contains("new: no recorded values", failure.Message);
        string written = File.ReadAllText(failure.Message[(failure.Message.IndexOf("Measured values: ", StringComparison.Ordinal) + 17)..]);
        Assert.Contains("class RestMadeUpValues", written);
        Assert.Contains(Convert.ToBase64String(Means(Grey(1)))[..96], written);
    }
}
