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

    private static readonly string[] DarkChests =
        ["worn.body.leather-vest", "worn.body.chain-hauberk", "worn.body.sorcerer-regalia"];

    private const string Cuirass = "worn.body.plate-cuirass";

    // The brightness of each set under the noon light, and whether it gets a light of its own.
    [Theory]
    [InlineData("leather", 0.134f, false)]
    [InlineData("sorcerer", 0.107f, false)]
    [InlineData("iron", 0.174f, false)]
    [InlineData("plate", 0.246f, true)]
    public void EachShippedSetHasItsPaintAndTheLightThatFollows(string set, float brightness, bool lit)
    {
        Vector3 paint = DressedPaint.Of(Body, Worn(set));

        Assert.InRange(FigureLight.NoonBrightness(paint), brightness - 0.005f, brightness + 0.005f);
        Assert.Equal(lit, FigureLight.For(paint).Y > 0f);
    }

    [Theory]
    [InlineData("worn.body.leather-vest", 0.134f)]
    [InlineData("worn.body.chain-hauberk", 0.174f)]
    [InlineData("worn.body.sorcerer-regalia", 0.107f)]
    [InlineData(Cuirass, 0.359f)]
    public void EachChestPieceHasThePaintOfWhatCoversTheChest(string id, float brightness)
    {
        Assert.InRange(FigureLight.NoonBrightness(DressedPaint.ChestPaintOf(id)), brightness - 0.005f, brightness + 0.005f);
    }

    [Fact]
    public void ADarkChestGetsNoLightWhateverElseIsWorn()
    {
        foreach (string chest in DarkChests)
        {
            AssertAll(Outfits(chest, withoutBack: true, withBack: true), light => light == Vector3.Zero, "lit");
        }
    }

    [Fact]
    public void ACuirassUnderACloakGetsNoLight()
    {
        AssertAll(Outfits(Cuirass, withoutBack: false, withBack: true), light => light == Vector3.Zero, "lit");
    }

    [Fact]
    public void ACuirassWithoutACloakGetsAboutTheLightOfFullPlateOrMore()
    {
        float plate = FigureLight.For(DressedPaint.Of(Body, Worn("plate"))).Length;

        AssertAll(Outfits(Cuirass, withoutBack: true, withBack: false), light => light.Length >= 0.99f * plate, "too dim");
    }

    [Fact]
    public void ABareChestGetsALightInEveryOutfit()
    {
        AssertAll(Outfits(null, withoutBack: true, withBack: true), light => light.Y > 0f, "unlit");
    }

    [Fact]
    public void ACuirassAloneIsNoBrighterThanTheBoundForAChestPiece()
    {
        Assert.InRange(Brightness(new PlayerEquipmentVisuals(Body: Cuirass)), 0.2465f, 0.2475f);
    }

    [Fact]
    public void FullPlateHasTheLightItHadBefore()
    {
        Assert.InRange(FigureLight.For(DressedPaint.Of(Body, Worn("plate"))).Y, 1.484f, 1.486f);
    }

    [Fact]
    public void WhatIsNotWornLeavesThePaintOfTheBody()
    {
        foreach (PlayerEquipmentVisuals equipment in new[]
                 {
                     PlayerEquipmentVisuals.Empty,
                     new PlayerEquipmentVisuals(MainHand: Cuirass, OffHand: "held.torch"),
                     new PlayerEquipmentVisuals(Companion: "worn.companion.ember-wisp"),
                     new PlayerEquipmentVisuals(Head: "worn.head.x"),
                     new PlayerEquipmentVisuals(Body: "worn.body.x"),
                     new PlayerEquipmentVisuals(Back: "worn.back.x"),
                 })
        {
            Assert.Equal(Body, DressedPaint.Of(Body, equipment));
        }
    }

    [Fact]
    public void AnUnknownPieceCountsAsAnEmptySlot()
    {
        PlayerEquipmentVisuals plate = Worn("plate");
        PlayerEquipmentVisuals cloaked = Worn("leather") with { Body = null, Back = "worn.back.travel-cloak" };

        Assert.Equal(DressedPaint.Of(Body, plate), DressedPaint.Of(Body, plate with { Back = "worn.back.x" }));
        Assert.Equal(DressedPaint.Of(Body, cloaked), DressedPaint.Of(Body, cloaked with { Body = "worn.body.x" }));
    }

    [Fact]
    public void ABodyPaintThatIsNotFiniteGivesNoLight()
    {
        foreach (PlayerEquipmentVisuals equipment in new[]
                 {
                     new PlayerEquipmentVisuals(Head: "worn.head.leather-cap"),
                     Worn("plate"),
                 })
        {
            Vector3 paint = DressedPaint.Of(new Vector3(float.NaN), equipment);

            Assert.Equal(Vector3.Zero, FigureLight.For(paint));
        }
    }

    [Fact]
    public void AThousandRoundsAllocateNothing()
    {
        PlayerEquipmentVisuals[] dressed =
        [
            PlayerEquipmentVisuals.Empty, .. NoonScene.Armour.Select(a => a.Worn), .. NoonScene.Mixed.Select(m => m.Worn),
        ];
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

    private static string?[] Slot(ArmourMount mount) =>
        [null, .. ArmourMeshCatalog.KnownVisualIds.Where(id => ArmourMeshCatalog.Resolve(id)!.Mount == mount)];

    // Every combination of the shipped head, hands, legs and feet pieces on this chest, empty slots included.
    private static IEnumerable<PlayerEquipmentVisuals> Outfits(string? chest, bool withoutBack, bool withBack)
    {
        string?[] backs = [.. Slot(ArmourMount.Back).Where(back => back == null ? withoutBack : withBack)];
        return
            from head in Slot(ArmourMount.Head)
            from hands in Slot(ArmourMount.Arms)
            from legs in Slot(ArmourMount.Legs)
            from feet in Slot(ArmourMount.Feet)
            from back in backs
            select new PlayerEquipmentVisuals(Head: head, Body: chest, Hands: hands, Legs: legs, Feet: feet, Back: back);
    }

    private static void AssertAll(IEnumerable<PlayerEquipmentVisuals> outfits, Func<Vector3, bool> holds, string fault)
    {
        List<PlayerEquipmentVisuals> all = [.. outfits];
        List<PlayerEquipmentVisuals> wrong = [.. all.Where(o => !holds(FigureLight.For(DressedPaint.Of(Body, o))))];

        Assert.True(all.Count >= 500, $"only {all.Count} outfits were tried");
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {all.Count} outfits are {fault}, such as {wrong.FirstOrDefault()}");
    }
}
