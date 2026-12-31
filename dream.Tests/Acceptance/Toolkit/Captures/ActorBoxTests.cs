using Xunit;
using Dream.Rendering.Contracts;

namespace Dream.Tests.Acceptance.Toolkit.Captures;

/// <summary>
/// The logged <c>actorbox</c> with the new figure. Its boxes come from <see cref="IActorDrawFacts"/>, which has
/// some only after a figure was drawn with GL, so without a window only one half shows: a figure that was not
/// drawn gets no box, and none made from the old model's size.
/// </summary>
[Collection(CaptureConsole.Name)]
public sealed class ActorBoxTests
{
    /// <summary>
    /// The user has to look at the other half: capture <c>play,wear:set.plate,status,snap</c> with
    /// <c>DREAM_NEW_FIGURE=1</c> through <c>skills/capturing-dream-screenshots/scripts/capture.ps1</c>, and see
    /// that the logged <c>actorbox</c> holds all of body and gear in the picture.
    /// </summary>
    [AcceptanceFact("R074")]
    public async Task R074_TheActorBoxIsThatOfTheNewFigure()
    {
        Assert.True(FigureSwitch.UseNew, "the new figure is off: DREAM_NEW_FIGURE is set to the old one");
        await using CaptureScene scene = await CaptureScene.OpenAsync();

        ((int, int, int, int)? box, string line) = CaptureMeasures.ActorBox(scene.LogActorBox());

        Assert.True(box is null, $"no new figure was drawn, yet the capture logged a box of the old one: {line}");
        Assert.DoesNotContain("camera", line);
        Assert.DoesNotContain("first person", line);
        Assert.DoesNotContain("authored", line);
    }
}
