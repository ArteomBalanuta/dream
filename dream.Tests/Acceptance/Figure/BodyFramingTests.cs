using Dream.Assets;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Figure;

public sealed class BodyFramingTests
{
    // Where a figure 1.2 high, its feet .5 below the body centre, stands on the screen of 1fbfac0d: pitch 50, yaw 45,
    // distance 18, field 35, looking at the eye. These are the two ends of its axis.
    private static readonly Vector2 RecordedFeet = new(720f, 559.57f);
    private static readonly Vector2 RecordedCrown = new(720f, 491.40f);

    [AcceptanceFact("R059")]
    public void TheFigureStandsOnTheScreenWhereTodaysDoes()
    {
        string path = AssetPaths.Animation(HumanFigure.PlayerModelPath);
        Assert.True(File.Exists(path), $"R059: missing {path}");
        (float low, float high) = BodyGlb.Heights(File.ReadAllBytes(path));
        float scale = HumanFigure.TargetWorldHeight / HumanFigure.RestHeight;
        Vector3 foot = HumanFigure.BodyCenterToFootOffset;

        Vector2 feet = BodyScreen.Pixel(foot + new Vector3(0f, low * scale, 0f));
        Vector2 crown = BodyScreen.Pixel(foot + new Vector3(0f, high * scale, 0f));

        Assert.True(
            BodyScreen.Lands(feet, RecordedFeet) && BodyScreen.Lands(crown, RecordedCrown),
            $"R059 human.glb: soles at pixel ({feet.X:F1}, {feet.Y:F1}), crown at ({crown.X:F1}, {crown.Y:F1}); " +
            $"({RecordedFeet.X}, {RecordedFeet.Y}) and ({RecordedCrown.X}, {RecordedCrown.Y}) expected within " +
            $"{BodyScreen.PixelTolerance} px");
    }
}
