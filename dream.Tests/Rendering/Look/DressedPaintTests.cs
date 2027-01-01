using Dream.Rendering.Actors;
using Dream.Rendering.Look;
using Dream.Rendering.Models;
using Dream.Tests.Acceptance.WorldLook.Places;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Look;

// The paint a dressed player's light is chosen by: pure numbers, no graphics context.
public sealed class DressedPaintTests
{
    private static readonly Vector3 Body =
        AnimatedModel.MeanPaint(AnimatedModelData.Load(PlayerModelAssetDefinition.ModelPath));

    // The brightness of each set under the noon light, and whether it gets a light of its own.
    [Theory]
    [InlineData("leather", 0.179f, false)]
    [InlineData("sorcerer", 0.157f, false)]
    [InlineData("iron", 0.204f, true)]
    [InlineData("plate", 0.244f, true)]
    public void EachShippedSetHasItsPaintAndTheLightThatFollows(string set, float brightness, bool lit)
    {
        Vector3 paint = DressedPaint.Of(Body, Worn(set));

        Assert.InRange(FigureLight.NoonBrightness(paint), brightness - 0.02f, brightness + 0.02f);
        Assert.Equal(lit, FigureLight.For(paint).Y > 0f);
    }

    [Fact]
    public void ALeatherVestAloneLiesBetweenTheBodyAndTheFullSet()
    {
        float vest = Brightness(new PlayerEquipmentVisuals(Body: "worn.body.leather-vest"));

        Assert.True(vest < FigureLight.NoonBrightness(Body), $"the vest does not darken the body: {vest}");
        Assert.True(vest > Brightness(Worn("leather")), $"the vest alone is as dark as the full set: {vest}");
    }

    [Fact]
    public void AMixedSetLiesBetweenTheTwoFullSets()
    {
        PlayerEquipmentVisuals plate = Worn("plate");
        float mixed = Brightness(Worn("leather") with { Head = plate.Head, Legs = plate.Legs });

        Assert.InRange(mixed, Brightness(Worn("leather")) + 0.001f, Brightness(plate) - 0.001f);
    }

    [Fact]
    public void ACloakOnAFullSetStillCounts()
    {
        string cloak = ArmourMeshCatalog.KnownVisualIds.First(id => ArmourMeshCatalog.Resolve(id)!.Mount == ArmourMount.Back);

        Vector3 without = DressedPaint.Of(Body, Worn("plate"));
        Vector3 with = DressedPaint.Of(Body, Worn("plate") with { Back = cloak });

        Assert.NotEqual(without, with);
    }

    [Fact]
    public void WhatIsNotWornLeavesThePaintOfTheBody()
    {
        foreach (PlayerEquipmentVisuals equipment in new[]
                 {
                     PlayerEquipmentVisuals.Empty,
                     new PlayerEquipmentVisuals(MainHand: "worn.body.plate-cuirass", OffHand: "held.torch"),
                     new PlayerEquipmentVisuals(Companion: "worn.companion.ember-wisp"),
                     new PlayerEquipmentVisuals(Head: "worn.head.x"),
                 })
        {
            Assert.Equal(Body, DressedPaint.Of(Body, equipment));
        }
    }

    [Fact]
    public void ABodyPaintThatIsNotFiniteGivesNoLight()
    {
        Vector3 paint = DressedPaint.Of(new Vector3(float.NaN), new PlayerEquipmentVisuals(Head: "worn.head.leather-cap"));

        Assert.Equal(Vector3.Zero, FigureLight.For(paint));
    }

    [Fact]
    public void AThousandRoundsAllocateNothing()
    {
        PlayerEquipmentVisuals[] dressed =
            [PlayerEquipmentVisuals.Empty, Worn("leather"), Worn("iron"), Worn("plate"), Worn("sorcerer")];
        float sink = 0f;
        for (int i = 0; i < 1000; i++)
        {
            sink += DressedPaint.Of(Body, in dressed[i % dressed.Length]).Y;
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            sink += DressedPaint.Of(Body, in dressed[i % dressed.Length]).Y;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.True(sink > 0f);
    }

    private static PlayerEquipmentVisuals Worn(string set) => NoonScene.Armour.Single(a => a.Set == set).Worn;

    private static float Brightness(PlayerEquipmentVisuals equipment) =>
        FigureLight.NoonBrightness(DressedPaint.Of(Body, equipment));
}
