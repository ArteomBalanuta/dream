using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;
using Dream.Tests.Support.Figure;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// wear:<id> and wear:off: what the step's text puts on the local figure, and why a bad one is refused.
public sealed class HudCaptureWearStepTests
{
    private readonly StandInEquipmentCatalog _catalog = new(
        StandInEquipmentCatalog.Item("worn.neck.charm", EquipmentSlot.Neck));

    private static HeldLightKind LightOf(string visualId) => visualId switch
    {
        "held.tool.torch" => HeldLightKind.Torch,
        "held.tool.lantern" => HeldLightKind.Lantern,
        _ => HeldLightKind.None,
    };

    public static TheoryData<string, PlayerEquipmentVisuals, HeldLightKind> Shown => new()
    {
        { "wear:held.weapon.sword", new(MainHand: "held.weapon.sword"), HeldLightKind.None },
        { "wear:held.shield.kite", new(OffHand: "held.shield.kite"), HeldLightKind.None },
        { "wear:held.tool.torch", new(MainHand: "held.tool.torch"), HeldLightKind.Torch },
        { "wear:held.tool.lantern", new(MainHand: "held.tool.lantern"), HeldLightKind.Lantern },
        { "wear:worn.head.iron-helm", new(Head: "worn.head.iron-helm"), HeldLightKind.None },
        { "wear:worn.body.plate-cuirass", new(Body: "worn.body.plate-cuirass"), HeldLightKind.None },
        { "wear:worn.hands.plate-gauntlets", new(Hands: "worn.hands.plate-gauntlets"), HeldLightKind.None },
        { "wear:worn.feet.soft-boots", new(Feet: "worn.feet.soft-boots"), HeldLightKind.None },
        { "wear:worn.legs.chain-chausses", new(Legs: "worn.legs.chain-chausses"), HeldLightKind.None },
        { "wear:worn.back.travel-cloak", new(Back: "worn.back.travel-cloak"), HeldLightKind.None },
        { "wear:worn.companion.ember-wisp", new(Companion: "worn.companion.ember-wisp"), HeldLightKind.None },
    };

    [Theory]
    [MemberData(nameof(Shown))]
    public void OneId_IsShownAloneInItsSlot(string step, PlayerEquipmentVisuals expected, HeldLightKind expectedLight)
    {
        Assert.True(Read(step, out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why), why);

        Assert.False(off);
        Assert.Equal(expected, gear);
        Assert.Equal(expectedLight, light);
        Assert.Equal(string.Empty, why);
    }

    [Fact]
    public void Off_AsksForTheOwnGearBack()
    {
        Assert.True(Read("wear:off", out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why), why);

        Assert.True(off);
        Assert.Equal(PlayerEquipmentVisuals.Empty, gear);
        Assert.Equal(HeldLightKind.None, light);
    }

    [Theory]
    [InlineData("wear:no.such", "no.such")]
    [InlineData("wear:held.weapon.sword:2", "held.weapon.sword:2")]
    [InlineData("wear:worn.neck.charm", "worn.neck.charm")]
    [InlineData("wear:", "no item")]
    [InlineData("wear:set.plate", "not there yet")]
    [InlineData("wear:set.", "not there yet")]
    [InlineData("wear:held.weapon.sword+held.shield.kite", "not there yet")]
    [InlineData("wear:off.held.weapon.sword", "not there yet")]
    [InlineData("wear:off.", "not there yet")]
    [InlineData("tod:12", "not a wear step")]
    public void AnythingElse_IsRefusedWithAReason(string step, string reason)
    {
        Assert.False(Read(step, out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why));

        Assert.Contains(reason, why);
        Assert.False(off);
        Assert.Equal(PlayerEquipmentVisuals.Empty, gear);
        Assert.Equal(HeldLightKind.None, light);
    }

    private bool Read(
        string step, out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why) =>
        HudCaptureWearStep.TryRead(step, _catalog, LightOf, out off, out gear, out light, out why);
}
