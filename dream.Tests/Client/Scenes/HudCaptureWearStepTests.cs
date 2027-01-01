using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Runtime;
using Dream.Tests.Support.Figure;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// What the texts of wear:, act: and crowd: ask for, and why a bad one is refused.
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
    [InlineData("wear:set.", "set. names no set")]
    [InlineData("wear:off.", "off. names no item")]
    [InlineData("wear:set.made-up", "unknown set made-up")]
    [InlineData("wear:off.made.up", "unknown id made.up")]
    [InlineData("wear:held.weapon.sword+made.up", "unknown id made.up")]
    [InlineData("wear:a++b", "empty entry")]
    [InlineData("wear:held.weapon.sword+", "empty entry")]
    [InlineData("wear:set.plate+set.iron", "second set iron")]
    [InlineData("wear:set.plate+set.plate", "second set plate")]
    [InlineData("wear:off+set.plate", "off stands alone")]
    [InlineData("wear:held.weapon.sword+off", "off stands alone")]
    [InlineData("wear:off.worn.head.iron-helm", "worn.head.iron-helm is not held")]
    [InlineData("wear:worn.head.iron-helm+worn.head.leather-cap", "Head: worn.head.iron-helm and worn.head.leather-cap")]
    [InlineData("wear:held.weapon.sword+held.weapon.bow", "MainHand: held.weapon.sword and held.weapon.bow")]
    [InlineData("wear:held.weapon.sword+held.weapon.sword", "MainHand: held.weapon.sword and held.weapon.sword")]
    [InlineData("wear:off.held.weapon.bow+held.shield.kite", "OffHand: held.weapon.bow and held.shield.kite")]
    [InlineData("wear:set.plate+worn.neck.charm", "worn.neck.charm")]
    [InlineData("tod:12", "not a wear step")]
    public void AnythingElse_IsRefusedWithAReason(string step, string reason)
    {
        Assert.False(Read(step, out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why));

        Assert.Contains(reason, why);
        Assert.False(off);
        Assert.Equal(PlayerEquipmentVisuals.Empty, gear);
        Assert.Equal(HeldLightKind.None, light);
    }

    public static TheoryData<string, string[]> Sets => new()
    {
        { "leather", ["leather-cap", "leather-vest", "leather-gloves", "leather-leggings", "leather-boots", "travel-cloak"] },
        { "iron", ["iron-helm", "chain-hauberk", "iron-gauntlets", "chain-chausses", "iron-boots", "hooded-cloak"] },
        { "plate", ["greathelm", "plate-cuirass", "plate-gauntlets", "plate-greaves", "plate-sabatons", "grave-mantle"] },
        {
            "sorcerer",
            ["sorcerer-crown", "sorcerer-regalia", "sorcerer-gauntlets", "sorcerer-greaves", "sorcerer-sabatons", "sorcerer-mantle"]
        },
    };

    [Theory]
    [MemberData(nameof(Sets))]
    public void ASet_GivesItsPieces_TheFirstByIdWhereASlotHasTwo(string set, string[] pieces)
    {
        PlayerEquipmentVisuals gear = Shipped($"wear:set.{set}").Gear;

        Assert.Equal(
            new PlayerEquipmentVisuals(
                Head: $"worn.head.{pieces[0]}", Body: $"worn.body.{pieces[1]}", Hands: $"worn.hands.{pieces[2]}",
                Legs: $"worn.legs.{pieces[3]}", Feet: $"worn.feet.{pieces[4]}", Back: $"worn.back.{pieces[5]}"),
            gear);
    }

    [Fact]
    public void EveryShippedSet_IsAccepted()
    {
        Assert.NotEmpty(EquipmentCatalog.Shipped.Sets);
        Assert.All(EquipmentCatalog.Shipped.Sets, set => Shipped($"wear:set.{set.Id}"));
    }

    [Fact]
    public void EveryShippedId_IsAcceptedAlone()
    {
        Assert.NotEmpty(EquipmentCatalog.Shipped.Items);
        foreach (EquipmentItem item in EquipmentCatalog.Shipped.Items.Where(
            item => item.Slot is not (EquipmentSlot.Neck or EquipmentSlot.RingLeft or EquipmentSlot.RingRight)))
        {
            Assert.Contains(item.VisualId, PlayerEquipmentVisuals.Format(Shipped($"wear:{item.VisualId}").Gear));
        }
    }

    [Fact]
    public void AList_FillsEverySlotItNames()
    {
        PlayerEquipmentVisuals gear = Shipped("wear:set.plate+held.weapon.sword+held.shield.kite").Gear;

        Assert.Equal("worn.head.greathelm", gear.Head);
        Assert.Equal("worn.back.grave-mantle", gear.Back);
        Assert.Equal("held.weapon.sword", gear.MainHand);
        Assert.Equal("held.shield.kite", gear.OffHand);
    }

    [Theory]
    [InlineData("wear:set.plate+worn.head.iron-helm")]
    [InlineData("wear:worn.head.iron-helm+set.plate")]
    public void ASingleItem_ReplacesTheSetsPiece_InAnyOrder(string step)
    {
        PlayerEquipmentVisuals gear = Shipped(step).Gear;

        Assert.Equal("worn.head.iron-helm", gear.Head);
        Assert.Equal("worn.body.plate-cuirass", gear.Body);
    }

    [Fact]
    public void ASingleItem_ReplacesTheSetsFirstPieceForTheSlot() =>
        Assert.Equal("worn.legs.plated-leggings", Shipped("wear:set.iron+worn.legs.plated-leggings").Gear.Legs);

    [Theory]
    [InlineData("wear:off.held.weapon.dagger", null, "held.weapon.dagger")]
    [InlineData("wear:off.held.shield.kite", null, "held.shield.kite")]
    [InlineData("wear:held.weapon.sword+off.held.weapon.dagger", "held.weapon.sword", "held.weapon.dagger")]
    public void OffDot_PutsAHeldItemInTheOffHand(string step, string? main, string off)
    {
        PlayerEquipmentVisuals gear = Shipped(step).Gear;

        Assert.Equal(main, string.IsNullOrEmpty(gear.MainHand) ? null : gear.MainHand);
        Assert.Equal(off, gear.OffHand);
    }

    [Theory]
    [InlineData("wear:held.tool.torch+held.shield.kite", HeldLightKind.Torch)]
    [InlineData("wear:held.weapon.sword+off.held.tool.torch", HeldLightKind.Torch)]
    [InlineData("wear:held.tool.torch+off.held.tool.lantern", HeldLightKind.Lantern)]
    [InlineData("wear:set.plate+held.tool.lantern", HeldLightKind.Lantern)]
    [InlineData("wear:set.plate+held.weapon.sword", HeldLightKind.None)]
    public void TheLight_IsThatOfTheWholeGear(string step, HeldLightKind expected)
    {
        (PlayerEquipmentVisuals gear, HeldLightKind light) = Shipped(step);

        Assert.Equal(expected, light);
        Assert.Equal(PlayScene.LoopbackGalleryHeldLight(in gear), light);
    }

    public static TheoryData<string, PreviewAction, float> Moments => new()
    {
        { "act:stand", PreviewAction.Stand, 2f },
        { "act:walk", PreviewAction.Walk, 1.5f },
        { "act:run", PreviewAction.Run, 1.5f },
        { "act:sprint", PreviewAction.Sprint, 1.5f },
        { "act:attack", PreviewAction.Attack, .25f },
        { "act:runattack", PreviewAction.RunAttack, .25f },
        { "act:walk:700", PreviewAction.Walk, .7f },
        { "act:walk:0", PreviewAction.Walk, 0f },
        { "act:walk:10000", PreviewAction.Walk, 10f },
        { "ACT:Walk", PreviewAction.Walk, 1.5f },
    };

    [Theory]
    [MemberData(nameof(Moments))]
    public void AnAction_IsHeldAtItsTime(string step, PreviewAction action, float seconds)
    {
        (bool off, PreviewMoment moment) = Act(step);

        Assert.False(off);
        Assert.Equal(new PreviewMoment(action, seconds), moment);
    }

    [Fact]
    public void ActOff_EndsTheMoment()
    {
        (bool off, PreviewMoment moment) = Act("act:off");

        Assert.True(off);
        Assert.Equal(default, moment);
    }

    // Skills come from the content; a key with a capital letter could never be typed, as the script is lowered.
    [Fact]
    public void EveryShippedSkill_IsAccepted_AtHalfItsTimelineOr200Milliseconds()
    {
        Assert.NotEmpty(ContentCatalog.Shipped.Skills);
        foreach (SkillDefinition skill in ContentCatalog.Shipped.Skills)
        {
            Assert.Equal(skill.Key.ToLowerInvariant(), skill.Key);
            int milliseconds = skill.Timing.HasMarks
                ? (int)Math.Round(skill.Timing.EndTick * 500.0 / SimulationClock.AuthoritativeTicksPerSecond)
                : 200;

            Assert.Equal(new PreviewMoment(PreviewAction.Skill, milliseconds / 1000f, skill.Key), Act($"act:{skill.Key}").Moment);
            Assert.Equal(new PreviewMoment(PreviewAction.Skill, .333f, skill.Key), Act($"act:{skill.Key}:333").Moment);
        }
    }

    [Theory]
    [InlineData("act:skill.cleave", .234f)]
    [InlineData("act:skill.bolt", .2f)]
    [InlineData("act:skill.mend", .2f)]
    public void ASkillsDefaultTime_ForTheShippedContent(string step, float seconds) =>
        Assert.Equal(seconds, Act(step).Moment.Seconds);

    [Theory]
    [InlineData("act:", "no action named")]
    [InlineData("act:made-up", "unknown action made-up")]
    [InlineData("act:skill.made-up:200", "unknown action skill.made-up")]
    [InlineData("act:none", "unknown action none")]
    [InlineData("act:skill", "unknown action skill")]
    [InlineData("act:1", "unknown action 1")]
    [InlineData("act:made-up:abc", "unknown action made-up")]
    [InlineData("act:walk:10001", "10001 is not 0 to 10000 ms")]
    [InlineData("act:walk:-1", "-1 is not 0 to 10000 ms")]
    [InlineData("act:walk:+5", "+5 is not 0 to 10000 ms")]
    [InlineData("act:walk:abc", "abc is not 0 to 10000 ms")]
    [InlineData("act:walk:", "is not 0 to 10000 ms")]
    [InlineData("act:walk:99999999999", "99999999999 is not 0 to 10000 ms")]
    [InlineData("act:walk:700:5", "act:walk:700:5")]
    [InlineData("act:off:5", "act:off:5")]
    [InlineData("wear:off", "not an act step")]
    public void ABadAct_IsRefusedWithAReason(string step, string reason)
    {
        Assert.False(HudCaptureActStep.TryRead(
            step, ContentCatalog.Shipped, out bool off, out PreviewMoment moment, out string why));

        Assert.Contains(reason, why);
        Assert.False(off);
        Assert.Equal(default, moment);
    }

    [Theory]
    [InlineData("crowd:0", 0)]
    [InlineData("crowd:3", 3)]
    [InlineData("crowd:8", 8)]
    [InlineData("CROWD:8", 8)]
    public void ACrowdNumber_IsRead(string step, int expected)
    {
        Assert.True(HudCaptureCrowdStep.TryRead(step, out int players, out string why), why);

        Assert.Equal(expected, players);
        Assert.Equal(string.Empty, why);
    }

    [Theory]
    [InlineData("crowd:", "no number given")]
    [InlineData("crowd:9", "9 is not 0 to 8")]
    [InlineData("crowd:x", "x is not 0 to 8")]
    [InlineData("crowd:-1", "-1 is not 0 to 8")]
    [InlineData("crowd:99999999999", "99999999999 is not 0 to 8")]
    [InlineData("crowd:3:4", "crowd:3:4")]
    [InlineData("act:off", "not a crowd step")]
    public void ABadCrowd_IsRefusedWithAReason(string step, string reason)
    {
        Assert.False(HudCaptureCrowdStep.TryRead(step, out int players, out string why));

        Assert.Contains(reason, why);
        Assert.Equal(0, players);
    }

    [Fact]
    public void TheStepNames_AreKnownByTheirPrefix()
    {
        Assert.Equal(8, HudCaptureCrowdStep.MaxPlayers);
        Assert.True(HudCaptureActStep.IsStep("act:"));
        Assert.True(HudCaptureCrowdStep.IsStep("crowd:nonsense"));
        Assert.False(HudCaptureActStep.IsStep("act"));
        Assert.False(HudCaptureCrowdStep.IsStep("crowd"));
    }

    private static (PlayerEquipmentVisuals Gear, HeldLightKind Light) Shipped(string step)
    {
        Assert.True(HudCaptureWearStep.TryRead(
            step, EquipmentCatalog.Shipped, id => PlayScene.LoopbackGalleryHeldLight(new(MainHand: id)),
            out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why), why);
        Assert.False(off);
        return (gear, light);
    }

    private static (bool Off, PreviewMoment Moment) Act(string step)
    {
        Assert.True(HudCaptureActStep.TryRead(
            step, ContentCatalog.Shipped, out bool off, out PreviewMoment moment, out string why), why);
        Assert.Equal(string.Empty, why);
        return (off, moment);
    }

    private bool Read(
        string step, out bool off, out PlayerEquipmentVisuals gear, out HeldLightKind light, out string why) =>
        HudCaptureWearStep.TryRead(step, _catalog, LightOf, out off, out gear, out light, out why);
}
