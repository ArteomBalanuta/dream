using Xunit;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;

namespace Dream.Tests.Acceptance.Toolkit.Captures;

/// <summary>
/// The capture steps <c>wear:</c> and <c>act:</c> on the local player, run in a scene without a window and
/// read back from <see cref="GearPreview"/>. That the preview is also drawn shows only in a capture.
/// </summary>
[Collection(CaptureConsole.Name)]
public sealed class WearAndActStepTests
{
    private const int LimitMilliseconds = 60_000;

    [AcceptanceTheory("R247")]
    [InlineData("wear:worn.body.plate-cuirass", "Body", "worn.body.plate-cuirass")]
    [InlineData("wear:worn.head.leather-cap", "Head", "worn.head.leather-cap")]
    [InlineData("wear:worn.back.travel-cloak", "Back", "worn.back.travel-cloak")]
    [InlineData("wear:held.weapon.greatsword", "MainHand", "held.weapon.greatsword")]
    [InlineData("wear:held.shield.kite", "OffHand", "held.shield.kite")]
    [InlineData("wear:off.held.weapon.dagger", "OffHand", "held.weapon.dagger")]
    public async Task R247_ANamedItemIsShownOnTheLocalPlayer(string step, string slot, string id)
    {
        await using CaptureScene scene = await CaptureScene.OpenAsync();
        string before = CaptureMeasures.Fingerprint(scene.Inventory);

        scene.Take(step);

        Assert.True(scene.Preview.HasGear, $"{step}: the preview shows no gear");
        Assert.Equal(id, typeof(PlayerEquipmentVisuals).GetProperty(slot)!.GetValue(scene.Preview.Gear));
        await scene.StepServerAsync();
        Assert.Equal(before, CaptureMeasures.Fingerprint(scene.Inventory));
    }

    [AcceptanceFact("R247")]
    public Task R247_AnUnknownItemIsAnError() => AssertRefused("wear:worn.head.made-up", "made-up");

    // The sets and their pieces are those of decision D-28.
    [AcceptanceTheory("R248")]
    [InlineData("leather", "leather-cap", "leather-vest", "leather-gloves", "leather-leggings", "leather-boots", "travel-cloak")]
    [InlineData("iron", "iron-helm", "chain-hauberk", "iron-gauntlets", "chain-chausses", "iron-boots", "hooded-cloak")]
    [InlineData("plate", "greathelm", "plate-cuirass", "plate-gauntlets", "plate-greaves", "plate-sabatons", "grave-mantle")]
    [InlineData("sorcerer", "sorcerer-crown", "sorcerer-regalia", "sorcerer-gauntlets", "sorcerer-greaves", "sorcerer-sabatons", "sorcerer-mantle")]
    public async Task R248_AFullSetIsShownOnTheLocalPlayer(
        string set, string head, string body, string hands, string legs, string feet, string back)
    {
        await using CaptureScene scene = await CaptureScene.OpenAsync();
        string before = CaptureMeasures.Fingerprint(scene.Inventory);

        scene.Take($"wear:set.{set}");

        PlayerEquipmentVisuals gear = scene.Preview.Gear;
        Assert.True(scene.Preview.HasGear, $"wear:set.{set}: the preview shows no gear");
        Assert.Equal(
            [$"worn.head.{head}", $"worn.body.{body}", $"worn.hands.{hands}", $"worn.legs.{legs}", $"worn.feet.{feet}", $"worn.back.{back}"],
            new[] { gear.Head, gear.Body, gear.Hands, gear.Legs, gear.Feet, gear.Back });
        await scene.StepServerAsync();
        Assert.Equal(before, CaptureMeasures.Fingerprint(scene.Inventory));
    }

    [AcceptanceFact("R248")]
    public Task R248_AnUnknownSetIsAnError() => AssertRefused("wear:set.made-up", "made-up");

    /// <summary>
    /// The geared player standing, walking and attacking. The user still has to look at it: run a capture with
    /// <c>DREAM_NEW_FIGURE=1</c> and the script <c>play,wear:set.plate,act:walk,snap</c> (also <c>act:stand</c>
    /// and <c>act:attack</c>) through <c>skills/capturing-dream-screenshots/scripts/capture.ps1</c>.
    /// </summary>
    [AcceptanceTheory("R249")]
    [InlineData("stand", "Stand")]
    [InlineData("walk", "Walk")]
    [InlineData("attack", "Attack")]
    public async Task R249_TheGearedPlayerStandsWalksAndAttacks(string name, string action)
    {
        await using CaptureScene scene = await CaptureScene.OpenAsync();
        scene.Take("wear:set.plate");
        string before = CaptureMeasures.Fingerprint(scene.Inventory);
        uint serial = scene.Preview.MomentSerial;

        // The requirement fixes no spelling: the moment's name, alone or followed by its seconds.
        string step = $"act:{name}";
        StepRun run = scene.Run(step);
        if (!run.Read)
        {
            step = $"act:{name}:0.5";
            run = scene.Run(step);
        }

        Assert.True(run.Read && run.Error is null, run.Describe(step));
        Assert.Equal(Enum.Parse<PreviewAction>(action), scene.Preview.Moment.Action);
        Assert.NotEqual(serial, scene.Preview.MomentSerial);
        Assert.True(scene.Preview.HasGear, $"{step} took the gear off");
        Assert.NotNull(scene.Preview.Gear.Body);
        await scene.StepServerAsync();
        Assert.Equal(before, CaptureMeasures.Fingerprint(scene.Inventory));
    }

    [AcceptanceFact("R249")]
    public Task R249_AnUnknownMomentIsAnError() => AssertRefused("act:made-up", "made-up");

    [AcceptanceTheory("R250")]
    [InlineData("wear:held.weapon.sword")]
    [InlineData("wear:set.plate")]
    public async Task R250_GearShownByACaptureBringsNoSecondFigure(string step)
    {
        await using CaptureScene scene = await CaptureScene.OpenAsync();

        scene.Take(step);
        Assert.True(scene.Preview.HasGear, $"{step}: the preview shows no gear, so there is no capture of it to judge");
        int figures = await scene.RemoteFiguresAsync();

        Assert.True(CaptureMeasures.ShowsOnlyTheLocalPlayer(figures), $"{step}: {figures} figures beside the local player");

        // The same count does see the debug mode's figures, so a zero above means something.
        scene.TurnOnLoopbackFigures();
        Assert.False(CaptureMeasures.ShowsOnlyTheLocalPlayer(await scene.RemoteFiguresAsync()));
    }

    private static async Task AssertRefused(string step, string unknown)
    {
        await using CaptureScene scene = await CaptureScene.OpenAsync();

        StepRun run = scene.Run(step);

        Assert.True(CaptureMeasures.Names(run.Log, run.Error, unknown), $"not reported as an error: {run.Describe(step)}");
        Assert.False(scene.Preview.HasGear);
        Assert.Equal(PreviewAction.None, scene.Preview.Moment.Action);
    }
}
