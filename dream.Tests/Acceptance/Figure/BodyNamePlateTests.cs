using System.Collections;
using System.Reflection;
using Dream.Assets;
using Dream.Client.Presentation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Figure;

public sealed class BodyNamePlateTests
{
    private const string Builder = "Dream.Rendering.Actors.ActorWorldLabelBuilder";

    // At 1fbfac0d: the plate hangs this far above the body centre, and the crown of the figure this far below it.
    private const float PlateAboveCentre = 1.35f;
    private const float CrownBelowPlate = .65f;

    [AcceptanceFact("R060")]
    public void TheNamePlateStaysWhereItIsAboveTheFigure()
    {
        Vector3 centre = Vector3.Zero;
        Vector3 anchor = PlateAnchor(centre);
        Vector2 plate = BodyScreen.Pixel(anchor);
        Vector2 expected = BodyScreen.Pixel(centre + new Vector3(0f, PlateAboveCentre, 0f));
        Assert.True(
            BodyScreen.Lands(plate, expected),
            $"R060: the name plate hangs {anchor.Y - centre.Y:F3} above the body centre, {PlateAboveCentre} expected");

        string path = AssetPaths.Animation(HumanFigure.PlayerModelPath);
        Assert.True(File.Exists(path), $"R060: missing {path}");
        (_, float high) = BodyGlb.Heights(File.ReadAllBytes(path));
        float top = HumanFigure.BodyCenterToFootOffset.Y +
            (high * HumanFigure.TargetWorldHeight / HumanFigure.RestHeight);

        Vector2 crown = BodyScreen.Pixel(centre + new Vector3(0f, top, 0f));
        Vector2 below = BodyScreen.Pixel(anchor - new Vector3(0f, CrownBelowPlate, 0f));
        Assert.True(
            BodyScreen.Lands(crown, below),
            $"R060 human.glb: the crown lies {anchor.Y - top:F3} below the name plate, {CrownBelowPlate} expected " +
            $"within {BodyScreen.PixelTolerance} px ({(crown - below).Length:F1} px off)");
    }

    // The builder and its label type are found by name: they lie where the old figure's code may be removed.
    private static Vector3 PlateAnchor(Vector3 centre)
    {
        Type? builder = typeof(HumanFigure).Assembly.GetType(Builder);
        MethodInfo? create = builder?.GetMethod("CreateRemotePlayerLabels");
        Assert.True(create is not null, $"R060: {Builder}.CreateRemotePlayerLabels is missing");
        RemotePlayerPresentationState[] players =
        [
            new(1, "session", "Name", new InterpolatedActorPose(centre, Vector3.UnitZ), 100, 100, IsAlive: true),
        ];
        object label = Assert.Single(((IEnumerable)create!.Invoke(null, [players])!).Cast<object>());
        PropertyInfo? anchor = label.GetType().GetProperty("WorldAnchor");
        Assert.True(anchor is not null, "R060: a name label has no WorldAnchor");
        return (Vector3)anchor!.GetValue(label)!;
    }
}
