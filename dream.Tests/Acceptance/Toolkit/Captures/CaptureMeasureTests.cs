using Xunit;
using Dream.Simulation.Inventory;

namespace Dream.Tests.Acceptance.Toolkit.Captures;

/// <summary>Each capture measure on made-up data: a good example passes, a bad one per rule fails.</summary>
public sealed class CaptureMeasureTests
{
    [Theory]
    [InlineData("noon", "play,wear:set.plate,snap", SceneTime.Day, true, false, true)]
    [InlineData("night", "play,wear:set.plate,act:stand,snap", SceneTime.Night, true, false, true)]
    [InlineData("noon", "play,wear:set.plate,act:walk,snap", SceneTime.Day, true, true, false)]
    [InlineData("noon", "play,tod:22,wear:held.weapon.sword,keysnap:w+shift:30", SceneTime.Night, true, true, false)]
    [InlineData("noon", "play,tod:19,wear:set.iron,snap", SceneTime.Other, true, false, true)]
    [InlineData("dusk", "play,wear:set.iron,snap", SceneTime.Other, true, false, true)]
    [InlineData("noon", "play,snap", SceneTime.Day, false, false, true)]
    [InlineData("noon", "play,wear:,keys:w:30,snap", SceneTime.Day, false, false, true)]
    [InlineData("noon", "play,wear:set.plate,act:attack,snap", SceneTime.Day, true, false, false)]
    public void TheSceneMeasureReadsTimeGearAndMotion(
        string timeOfDay, string script, object time, bool geared, bool moving, bool resting) =>
        Assert.Equal(
            new SceneContent((SceneTime)time, geared, moving, resting),
            CaptureMeasures.Classify(timeOfDay, script.Split(',')));

    [Fact]
    public void AnUnknownNameCountsOnlyWhenItIsNamed()
    {
        Assert.True(CaptureMeasures.Names("[hud-capture] wear: unknown id made.up\n", null, "made.up"));
        Assert.True(CaptureMeasures.Names(string.Empty, "Unknown set 'made.up'", "made.up"));
        Assert.False(CaptureMeasures.Names("[hud-capture] step play\n", null, "made.up"));
    }

    [Fact]
    public void TheInventoryFingerprintSeesAChange()
    {
        PlayerInventorySnapshot before = new("A", 8, 8, [], Gold: 5);

        Assert.Equal(CaptureMeasures.Fingerprint(before), CaptureMeasures.Fingerprint(before with { }));
        Assert.NotEqual(CaptureMeasures.Fingerprint(before), CaptureMeasures.Fingerprint(before with { Gold = 6 }));
    }

    [Fact]
    public void OneRemoteFigureIsASecondFigure()
    {
        Assert.True(CaptureMeasures.ShowsOnlyTheLocalPlayer(0));
        Assert.False(CaptureMeasures.ShowsOnlyTheLocalPlayer(1));
    }

    [Fact]
    public void TheActorBoxMeasureTellsABoxFromNone()
    {
        Assert.Equal((1, 2, 30, 40), CaptureMeasures.ActorBox("x\n[hud-capture] actorbox 1,2,30,40 (viewport 9x9)\n").Box);
        Assert.Null(CaptureMeasures.ActorBox("[hud-capture] actorbox none: the figure was not drawn\n").Box);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => CaptureMeasures.ActorBox("[hud-capture] status\n"));
    }
}
