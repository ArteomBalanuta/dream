using System.Reflection;
using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Tests.Acceptance.Toolkit.Captures;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// wear:, act: and crowd: on the preview and in a joined scene: the log line of each, that a refused step
// changes nothing, and that no step touches the inventory, sends a message or writes a picture.
[Collection(CaptureConsole.Name)]
public sealed class PlaySceneCaptureGearTests
{
    [Fact]
    public void ActWithTheNewFigure_HoldsTheMoment_AndOffEndsIt()
    {
        GearPreview preview = new();

        Assert.Equal("[hud-capture] act walk 700 ms", Act(preview, "act:walk:700", newFigure: true));
        Assert.Equal(new PreviewMoment(PreviewAction.Walk, .7f), preview.Moment);
        uint first = preview.MomentSerial;

        Assert.Equal("[hud-capture] act walk 700 ms", Act(preview, "act:walk:700", newFigure: true));
        Assert.NotEqual(first, preview.MomentSerial);

        Assert.Equal("[hud-capture] act skill.bolt 200 ms", Act(preview, "act:skill.bolt", newFigure: true));
        Assert.Equal(new PreviewMoment(PreviewAction.Skill, .2f, "skill.bolt"), preview.Moment);
        uint held = preview.MomentSerial;

        Assert.Equal("[hud-capture] act off", Act(preview, "act:off", newFigure: true));
        Assert.Equal(PreviewAction.None, preview.Moment.Action);
        Assert.NotEqual(held, preview.MomentSerial);
    }

    [Theory]
    [InlineData("act:walk", "act failed: old figure")]
    [InlineData("act:off", "act failed: old figure")]
    [InlineData("act:made-up", "act failed: unknown action made-up")]
    public void ActWithTheOldFigure_IsRefused(string step, string line)
    {
        GearPreview preview = new();

        Assert.Equal($"[hud-capture] {line}", Act(preview, step, newFigure: false));

        Assert.Equal(PreviewAction.None, preview.Moment.Action);
        Assert.Equal(0u, preview.MomentSerial);
    }

    [Fact]
    public void GearStaysOnThroughActAndActOff()
    {
        GearPreview preview = new();
        Wear(preview, "wear:set.plate");
        PlayerEquipmentVisuals gear = preview.Gear;

        Act(preview, "act:attack", newFigure: true);
        Assert.Equal(gear, preview.Gear);
        Act(preview, "act:off", newFigure: true);

        Assert.True(preview.HasGear);
        Assert.Equal(gear, preview.Gear);
    }

    [Theory]
    [InlineData("wear:set.plate+worn.head.made-up")]
    [InlineData("wear:set.plate+set.iron")]
    [InlineData("act:walk:10001")]
    [InlineData("act:made-up")]
    public void ARefusedStep_LeavesWhatWasShown(string step)
    {
        GearPreview preview = new();
        Wear(preview, "wear:held.tool.torch");
        Act(preview, "act:run:300", newFigure: true);
        (bool, PlayerEquipmentVisuals, HeldLightKind, PreviewMoment, uint) before = Shown(preview);

        string line = step.StartsWith("wear:", StringComparison.Ordinal)
            ? Wear(preview, step)
            : Act(preview, step, newFigure: true);

        Assert.Contains(" failed: ", line);
        Assert.Equal(before, Shown(preview));
    }

    [Fact]
    public void Crowd_ShowsTheNumber_AndNothingForARefusedStep()
    {
        List<int> shown = [];

        Assert.Equal("[hud-capture] crowd 8", PlayScene.ApplyCrowdStep("crowd:8", shown.Add));
        Assert.Equal("[hud-capture] crowd 0", PlayScene.ApplyCrowdStep("crowd:0", shown.Add));
        Assert.Equal("[hud-capture] crowd failed: 9 is not 0 to 8", PlayScene.ApplyCrowdStep("crowd:9", shown.Add));

        Assert.Equal([8, 0], shown);
    }

    [Fact]
    public async Task TheStepsInAJoinedScene_ChangeOnlyWhatIsDrawn()
    {
        await using CaptureScene scene = await CaptureScene.OpenAsync();
        PlayScene play = (PlayScene)Read(Client(scene), "Scene", property: true);
        string inventory = CaptureMeasures.Fingerprint(scene.Inventory);

        // Without its session the scene cannot send: a step that tried would throw, which Take reports.
        FieldInfo remote = typeof(PlayScene).GetField("_remoteClient", BindingFlags.Instance | BindingFlags.NonPublic)!;
        object session = remote.GetValue(play)!;
        remote.SetValue(play, null);

        string[] steps =
        [
            "wear:set.plate+held.weapon.sword+held.shield.kite", "wear:made.up", "act:walk", "act:made-up",
            "crowd:8", "crowd:9", "wear:off"
        ];
        foreach (string step in steps)
        {
            scene.Take(step);
            Assert.False((bool)Read(play, "_captureWritesPng"), $"{step} writes a picture");
        }

        // The Fast tier draws the old figure, so the scene refused its act:; the new figure's is taken here.
        string accepted = PlayScene.ApplyActStep(scene.Preview, "act:walk", ContentCatalog.Shipped, newFigure: true);
        Assert.Equal("[hud-capture] act walk 1500 ms", accepted);

        remote.SetValue(play, session);
        await scene.StepServerAsync();
        Assert.Equal(inventory, CaptureMeasures.Fingerprint(scene.Inventory));
    }

    [Fact]
    public async Task TheStepsInAJoinedScene_LogWhatTheyDid()
    {
        await using CaptureScene scene = await CaptureScene.OpenAsync();

        string torch = PlayerEquipmentVisuals.Format(new PlayerEquipmentVisuals(MainHand: "held.tool.torch"));
        Assert.Equal($"[hud-capture] wear {torch} light Torch", scene.Run("wear:held.tool.torch").Log.Trim());
        Assert.Equal("[hud-capture] wear off light None", scene.Run("wear:off").Log.Trim());
        Assert.Equal("[hud-capture] act failed: old figure", scene.Run("act:walk").Log.Trim());
    }

    private static string Wear(GearPreview preview, string step) => PlayScene.ApplyWearStep(
        preview, step, EquipmentCatalog.Shipped, id => PlayScene.LoopbackGalleryHeldLight(new(MainHand: id)));

    private static string Act(GearPreview preview, string step, bool newFigure) =>
        PlayScene.ApplyActStep(preview, step, ContentCatalog.Shipped, newFigure);

    private static (bool, PlayerEquipmentVisuals, HeldLightKind, PreviewMoment, uint) Shown(GearPreview preview) =>
        (preview.HasGear, preview.Gear, preview.HeldLight, preview.Moment, preview.MomentSerial);

    private static object Client(CaptureScene scene) => Read(scene, "_client");

    private static object Read(object target, string name, bool property = false)
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        return property
            ? target.GetType().GetProperty(name, members)!.GetValue(target)!
            : target.GetType().GetField(name, members)!.GetValue(target)!;
    }
}
