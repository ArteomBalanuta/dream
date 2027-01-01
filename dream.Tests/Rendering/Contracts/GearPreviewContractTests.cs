using System.Reflection;
using Xunit;
using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;

namespace Dream.Tests.Rendering.Contracts;

public class GearPreviewContractTests
{
    private static readonly PlayerEquipmentVisuals Kit = new("held.weapon.sword", "held.shield.kite", "worn.head.greathelm");

    [Fact]
    public void ActionsKeepTheirNamesAndOrder()
    {
        Assert.Equal(
            ["None", "Stand", "Walk", "Run", "Sprint", "Attack", "RunAttack", "Skill"],
            Enum.GetNames<PreviewAction>());
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(PreviewAction)));
        Assert.Equal(new PreviewMoment(PreviewAction.Walk, 1f, null), new PreviewMoment(PreviewAction.Walk, 1f));
    }

    [Fact]
    public void ANewPreviewShowsNothing()
    {
        GearPreview preview = new();

        Assert.False(preview.HasGear);
        Assert.Equal(PlayerEquipmentVisuals.Empty, preview.Gear);
        Assert.Equal(HeldLightKind.None, preview.HeldLight);
        Assert.Equal(default, preview.Moment);
        Assert.Equal(PreviewAction.None, preview.Moment.Action);
        Assert.Equal(0u, preview.MomentSerial);
    }

    [Fact]
    public void ShownGearAndItsLightAreHeldUntilCleared()
    {
        GearPreview preview = new();

        preview.ShowGear(Kit, HeldLightKind.Torch);
        Assert.True(preview.HasGear);
        Assert.Equal(Kit, preview.Gear);
        Assert.Equal(HeldLightKind.Torch, preview.HeldLight);

        preview.ClearGear();
        Assert.False(preview.HasGear);
        Assert.Equal(PlayerEquipmentVisuals.Empty, preview.Gear);
        Assert.Equal(HeldLightKind.None, preview.HeldLight);
        Assert.Equal(0u, preview.MomentSerial);
    }

    [Fact]
    public void EmptyGearIsStillShownGear()
    {
        GearPreview preview = new();

        preview.ShowGear(PlayerEquipmentVisuals.Empty, HeldLightKind.None);

        Assert.True(preview.HasGear);
    }

    [Fact]
    public void EveryShownAndClearedMomentGrowsTheSerial()
    {
        GearPreview preview = new();

        preview.ShowMoment(PreviewAction.Run, 1.5f);
        Assert.Equal(new PreviewMoment(PreviewAction.Run, 1.5f), preview.Moment);
        Assert.Equal(1u, preview.MomentSerial);

        preview.ShowMoment(PreviewAction.Run, 1.5f);
        Assert.Equal(2u, preview.MomentSerial);

        preview.ClearMoment();
        Assert.Equal(default, preview.Moment);
        Assert.Equal(3u, preview.MomentSerial);

        preview.ClearMoment();
        Assert.Equal(4u, preview.MomentSerial);
    }

    [Fact]
    public void OnlyASkillMomentKeepsItsKey()
    {
        GearPreview preview = new();

        preview.ShowMoment(PreviewAction.Skill, .2f, "skill.bolt");
        Assert.Equal(new PreviewMoment(PreviewAction.Skill, .2f, "skill.bolt"), preview.Moment);

        preview.ShowMoment(PreviewAction.Attack, .2f, "skill.bolt");
        Assert.Null(preview.Moment.SkillKey);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(10f)]
    public void TheEndsOfTheRangeAreAccepted(float seconds)
    {
        GearPreview preview = new();

        preview.ShowMoment(PreviewAction.Stand, seconds);

        Assert.Equal(seconds, preview.Moment.Seconds);
    }

    [Theory]
    [InlineData(-0.001f)]
    [InlineData(10.001f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void SecondsOutsideTheRangeChangeNothing(float seconds)
    {
        GearPreview preview = new();
        preview.ShowGear(Kit, HeldLightKind.Lantern);
        preview.ShowMoment(PreviewAction.Walk, 2f);

        Assert.Throws<ArgumentOutOfRangeException>(() => preview.ShowMoment(PreviewAction.Skill, seconds, "skill.mend"));

        Assert.Equal(new PreviewMoment(PreviewAction.Walk, 2f), preview.Moment);
        Assert.Equal(1u, preview.MomentSerial);
        Assert.Equal(Kit, preview.Gear);
        Assert.Equal(HeldLightKind.Lantern, preview.HeldLight);
    }

    [Fact]
    public void ReadingAllocatesNothing()
    {
        GearPreview preview = new();
        preview.ShowGear(Kit, HeldLightKind.Torch);
        preview.ShowMoment(PreviewAction.Skill, 1f, "skill.bolt");
        Read(preview);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Read(preview);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void TheSceneHoldsOnePreview()
    {
        FieldInfo? field = typeof(PlayScene).GetField("_gearPreview", BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.NotNull(field);
        Assert.Equal(typeof(GearPreview), field.FieldType);
        Assert.True(field.IsInitOnly);
    }

    private static int Read(GearPreview preview) =>
        (preview.HasGear ? 1 : 0)
        + (preview.Gear.HasHeld ? 1 : 0)
        + (int)preview.HeldLight
        + (int)preview.Moment.Action
        + (int)preview.MomentSerial;
}
