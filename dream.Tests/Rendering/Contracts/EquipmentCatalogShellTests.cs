using OpenTK.Mathematics;
using Xunit;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Inventory;

namespace Dream.Tests.Rendering.Contracts;

// The catalogue before anything is read: no items, and the plain form of each drawn slot.
public class EquipmentCatalogShellTests
{
    public static readonly TheoryData<EquipmentSlot, string> Generics = new()
    {
        { EquipmentSlot.MainHand, "held.generic" },
        { EquipmentSlot.OffHand, "held.generic" },
        { EquipmentSlot.Head, "worn.head.leather-cap" },
        { EquipmentSlot.Body, "worn.body.leather-vest" },
        { EquipmentSlot.Hands, "worn.hands.leather-gloves" },
        { EquipmentSlot.Legs, "worn.legs.leather-leggings" },
        { EquipmentSlot.Feet, "worn.feet.leather-boots" },
        { EquipmentSlot.Back, "worn.back.travel-cloak" },
        { EquipmentSlot.Companion, "worn.companion.ember-wisp" },
    };

    [Fact]
    public void GripsAndFormsKeepTheirNamesAndOrder()
    {
        Assert.Equal(["None", "Hand", "Shield", "Hanging"], Enum.GetNames<HeldGrip>());
        Assert.Equal(["Model", "Parts", "Generic"], Enum.GetNames<EquipmentForm>());
    }

    [Fact]
    public void TheShellListsNothing()
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;

        Assert.Empty(catalog.Items);
        Assert.Empty(catalog.Sets);
        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>())
        {
            Assert.True(catalog.InSlot(slot).IsEmpty, slot.ToString());
        }
    }

    [Fact]
    public void ShippedIsOneCatalogue() => Assert.Same(EquipmentCatalog.Shipped, EquipmentCatalog.Shipped);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("held.generic")]
    [InlineData("held.weapon.sword")]
    [InlineData("worn.head.leather-cap")]
    [InlineData("no.such.item")]
    public void TryGetFindsNothing(string? visualId)
    {
        Assert.False(EquipmentCatalog.Shipped.TryGet(visualId, out EquipmentItem? item));
        Assert.Null(item);
    }

    [Theory]
    [MemberData(nameof(Generics))]
    public void ResolveGivesThePlainFormOfTheSlot(EquipmentSlot slot, string partsId)
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;

        EquipmentItem item = catalog.Resolve(slot, "no.such.item");

        bool held = slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand;
        Assert.Equal(partsId, item.PartsId);
        Assert.Equal(partsId, item.VisualId);
        Assert.Equal(held ? EquipmentSlot.MainHand : slot, item.Slot);
        Assert.Equal(EquipmentForm.Generic, item.Form);
        Assert.Equal(EquipmentTier.Common, item.Tier);
        Assert.Equal(EquipmentTint.Neutral, item.Tint);
        Assert.Equal(held ? HeldGrip.Hand : HeldGrip.None, item.Grip);
        Assert.Equal(held ? "grip" : null, item.Socket);
        Assert.Null(item.ModelPath);
        Assert.Null(item.SetId);
        Assert.Null(item.Kind);
        Assert.False(item.IsRanged);
        Assert.Null(item.FlamePoint);
        Assert.Null(item.SecondHand);
        Assert.Equal(Vector3.Zero, item.PartsOffset);
        Assert.True(item.HiddenRegions.IsEmpty);
        Assert.Same(item, catalog.Resolve(slot, partsId));
        Assert.Same(item, catalog.Resolve(slot, string.Empty));
    }

    [Fact]
    public void BothHandsShareTheOneHeldItem()
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;

        Assert.Same(
            catalog.Resolve(EquipmentSlot.MainHand, "held.weapon.sword"),
            catalog.Resolve(EquipmentSlot.OffHand, "held.shield.kite"));
    }

    [Theory]
    [InlineData(EquipmentSlot.Neck)]
    [InlineData(EquipmentSlot.RingLeft)]
    [InlineData(EquipmentSlot.RingRight)]
    [InlineData((EquipmentSlot)EquipmentSlots.Count)]
    public void ResolveRefusesASlotNothingIsDrawnIn(EquipmentSlot slot) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => EquipmentCatalog.Shipped.Resolve(slot, "worn.neck.charm"));

    [Fact]
    public void WithoutModelReturnsItsArgument()
    {
        EquipmentItem item = new()
        {
            Index = 0,
            VisualId = "held.tool.torch",
            Slot = EquipmentSlot.MainHand,
            Form = EquipmentForm.Model,
            ModelPath = "equipment/held.tool.torch.glb",
            PartsId = "held.tool.torch",
            Tier = EquipmentTier.Legendary,
            Tint = EquipmentTint.Neutral,
        };
        EquipmentItem generic = EquipmentCatalog.Shipped.Resolve(EquipmentSlot.Head, "no.such.item");

        Assert.Same(item, EquipmentCatalog.Shipped.WithoutModel(item));
        Assert.Same(generic, EquipmentCatalog.Shipped.WithoutModel(generic));
    }

    [Fact]
    public void LoadReadsNothing()
    {
        string folder = Directory.CreateTempSubdirectory("dream-catalog-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "held.weapon.sword.json"), "not a manifest");
            List<string> log = [];

            foreach (string path in new[] { folder, Path.Combine(folder, "missing") })
            {
                IEquipmentCatalog catalog = EquipmentCatalog.Load(path, log.Add);

                Assert.Empty(catalog.Items);
                Assert.Empty(catalog.Sets);
                Assert.False(catalog.TryGet("held.weapon.sword", out _));
                Assert.Equal("held.generic", catalog.Resolve(EquipmentSlot.MainHand, "held.weapon.sword").VisualId);
            }

            Assert.Empty(log);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void LookupsAllocateNothing()
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;
        Look(catalog);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Look(catalog);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static void Look(IEquipmentCatalog catalog)
    {
        catalog.TryGet("held.weapon.sword", out _);
        EquipmentItem item = catalog.Resolve(EquipmentSlot.Body, "worn.body.plate-cuirass");
        catalog.WithoutModel(item);
        _ = catalog.InSlot(EquipmentSlot.Body).Length + catalog.Items.Count + catalog.Sets.Count;
    }
}
