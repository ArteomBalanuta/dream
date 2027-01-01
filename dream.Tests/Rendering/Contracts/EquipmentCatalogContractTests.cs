using OpenTK.Mathematics;
using Xunit;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;
using Dream.Tests.Support.Figure;

namespace Dream.Tests.Rendering.Contracts;

// What IEquipmentCatalog promises. A catalogue is tested by deriving this class and saying how one is made.
public abstract class EquipmentCatalogContractTests
{
    private const string Unknown = "no.such.item";

    private static readonly (EquipmentSlot Slot, string PartsId)[] Drawn =
    [
        (EquipmentSlot.MainHand, "held.generic"),
        (EquipmentSlot.OffHand, "held.generic"),
        (EquipmentSlot.Head, "worn.head.leather-cap"),
        (EquipmentSlot.Body, "worn.body.leather-vest"),
        (EquipmentSlot.Hands, "worn.hands.leather-gloves"),
        (EquipmentSlot.Legs, "worn.legs.leather-leggings"),
        (EquipmentSlot.Feet, "worn.feet.leather-boots"),
        (EquipmentSlot.Back, "worn.back.travel-cloak"),
        (EquipmentSlot.Companion, "worn.companion.ember-wisp"),
    ];

    private static readonly EquipmentSlot[] NothingDrawn =
    [
        EquipmentSlot.Neck,
        EquipmentSlot.RingLeft,
        EquipmentSlot.RingRight,
        (EquipmentSlot)EquipmentSlots.Count,
    ];

    protected abstract IEquipmentCatalog Create();

    // A catalogue that needs a GL context runs each test inside one.
    protected virtual void Run(Action test) => test();

    [Fact]
    public virtual void ItemsAreSortedByVisualId() => Run(() =>
    {
        IReadOnlyList<EquipmentItem> items = Made().Items;

        for (int i = 1; i < items.Count; i++)
        {
            Assert.True(
                string.CompareOrdinal(items[i - 1].VisualId, items[i].VisualId) < 0,
                $"{items[i - 1].VisualId} before {items[i].VisualId}");
        }
    });

    [Fact]
    public virtual void EveryItemHasAnIndexOfItsOwn() => Run(() =>
    {
        IReadOnlyList<EquipmentItem> items = Made().Items;

        Assert.Equal(Enumerable.Range(0, items.Count), items.Select(item => item.Index).Order());
    });

    [Fact]
    public virtual void TryGetGivesTheItemOfAKnownId() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach (EquipmentItem item in catalog.Items)
        {
            Assert.True(catalog.TryGet(item.VisualId, out EquipmentItem? found), item.VisualId);
            Assert.Same(item, found);
        }
    });

    [Fact]
    public virtual void TryGetFindsNothingForNullEmptyOrUnknown() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach (string? visualId in new[] { null, string.Empty, Unknown })
        {
            Assert.False(catalog.TryGet(visualId, out EquipmentItem? item), visualId);
            Assert.Null(item);
        }
    });

    [Fact]
    public virtual void InSlotGivesTheItemsOfTheSlotInOrder() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach ((EquipmentSlot slot, _) in Drawn)
        {
            Assert.Equal(catalog.Items.Where(item => item.Slot == slot), catalog.InSlot(slot).ToArray());
        }
    });

    [Fact]
    public virtual void InSlotIsEmptyWhereNothingIsDrawn() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach (EquipmentSlot slot in NothingDrawn)
        {
            Assert.True(catalog.InSlot(slot).IsEmpty, slot.ToString());
        }

        Assert.All(catalog.Items, item => Assert.Contains(item.Slot, Drawn.Select(drawn => drawn.Slot)));
    });

    // MainHand thus lists the held items that are not shields, and OffHand the shields.
    [Fact]
    public virtual void OnlyShieldsAreOfTheOffHand() => Run(() =>
    {
        foreach (EquipmentItem item in Made().Items)
        {
            Assert.True((item.Slot == EquipmentSlot.OffHand) == (item.Grip == HeldGrip.Shield), item.VisualId);
        }
    });

    [Fact]
    public virtual void ResolveGivesTheItemOfAKnownId() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach (EquipmentItem item in catalog.Items)
        {
            Assert.Same(item, catalog.Resolve(item.Slot, item.VisualId));
        }
    });

    [Fact]
    public virtual void ResolveGivesThePlainFormOfTheSlotForAnUnknownId() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach ((EquipmentSlot slot, string partsId) in Drawn)
        {
            EquipmentItem item = catalog.Resolve(slot, Unknown);

            Assert.Equal(partsId, item.PartsId);
            Assert.Equal(EquipmentForm.Generic, item.Form);
            Assert.Equal(EquipmentTint.Neutral, item.Tint);
            Assert.Null(item.FlamePoint);
            if (slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand)
            {
                Assert.NotEqual(HeldGrip.None, item.Grip);
            }
            else
            {
                Assert.Equal(slot, item.Slot);
            }

            Assert.Same(item, catalog.Items[PositionOf(catalog, item.VisualId)]);
            Assert.Same(item, catalog.Resolve(slot, Unknown));
            Assert.Same(item, catalog.Resolve(slot, string.Empty));
        }
    });

    [Fact]
    public virtual void ResolveRefusesASlotNothingIsDrawnIn() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach (EquipmentSlot slot in NothingDrawn)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Resolve(slot, Unknown));
            Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Resolve(slot, catalog.Items[0].VisualId));
        }
    });

    [Fact]
    public virtual void WithoutModelKeepsWhatTheHandAndTheSlotGoBy() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach (EquipmentItem item in Modelled(catalog))
        {
            EquipmentItem plain = catalog.WithoutModel(item);

            Assert.NotEqual(EquipmentForm.Model, plain.Form);
            Assert.Null(plain.ModelPath);
            Assert.Equal(item.VisualId, plain.VisualId);
            Assert.Equal(item.Index, plain.Index);
            Assert.Equal(item.Slot, plain.Slot);
            Assert.Equal(item.Grip, plain.Grip);
            Assert.Equal(item.Kind, plain.Kind);
            Assert.True(plain.HiddenRegions.IsEmpty, item.VisualId);
            Assert.False(string.IsNullOrEmpty(plain.PartsId), item.VisualId);
            if (plain.Form == EquipmentForm.Parts)
            {
                // A part model burns where the model did; the generic form has no flame of its own.
                Assert.True(item.FlamePoint.HasValue == plain.FlamePoint.HasValue, item.VisualId);
            }

            Assert.Same(plain, catalog.WithoutModel(item));
            Assert.Same(plain, catalog.WithoutModel(plain));
        }
    });

    // The old lantern hangs from the origin by the top of its bail, with its flame below.
    [Fact]
    public virtual void WithoutModelMovesOnlyAHangingItem() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach (EquipmentItem item in Modelled(catalog))
        {
            EquipmentItem plain = catalog.WithoutModel(item);

            if (item.Grip != HeldGrip.Hanging)
            {
                Assert.Equal(Vector3.Zero, plain.PartsOffset);
                continue;
            }

            Assert.True(plain.PartsOffset.Y < 0f, item.VisualId);
            if (plain.FlamePoint is Vector3 flame)
            {
                Assert.True(flame.Y < 0f, $"{item.VisualId}: flame at {flame.Y}");
            }
        }
    });

    [Fact]
    public virtual void WithoutModelReturnsAnItemWithoutAModel() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        foreach (EquipmentItem item in catalog.Items.Where(item => item.Form != EquipmentForm.Model))
        {
            Assert.Same(item, catalog.WithoutModel(item));
        }
    });

    [Fact]
    public virtual void TheFourSetsHoldTheirItems() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();

        Assert.Equal(["iron", "leather", "plate", "sorcerer"], catalog.Sets.Select(set => set.Id).Order(StringComparer.Ordinal));
        foreach (EquipmentSet set in catalog.Sets)
        {
            EquipmentItem[] items = set.Items.ToArray();

            Assert.False(string.IsNullOrEmpty(set.Title), set.Id);
            Assert.NotEmpty(items);
            Assert.All(items, item => Assert.Same(catalog.Items[PositionOf(catalog, item.VisualId)], item));
            Assert.Equal(
                catalog.Items.Where(item => item.SetId == set.Id).Select(item => item.VisualId),
                items.Select(item => item.VisualId).Order(StringComparer.Ordinal));
        }

        Assert.All(
            catalog.Items.Where(item => item.SetId is not null),
            item => Assert.Contains(catalog.Sets, set => set.Id == item.SetId));
    });

    [Fact]
    public virtual void TheFieldsOfAnItemFitItsForm() => Run(() =>
    {
        foreach (EquipmentItem item in Made().Items)
        {
            bool model = item.Form == EquipmentForm.Model;

            Assert.False(string.IsNullOrEmpty(item.VisualId));
            Assert.False(string.IsNullOrEmpty(item.PartsId), item.VisualId);
            Assert.True(model != string.IsNullOrEmpty(item.ModelPath), item.VisualId);
            Assert.True(model || item.HiddenRegions.IsEmpty, item.VisualId);
            Assert.True(!model || item.Draws is 1 or 2, item.VisualId);
            Assert.True(Vector3.ComponentMin(item.Min, item.Max) == item.Min, item.VisualId);
            Assert.True(item.PartsOffset == Vector3.Zero, item.VisualId);
        }
    });

    [Fact]
    public virtual void TheFieldsOfAnItemFitItsSlot() => Run(() =>
    {
        foreach (EquipmentItem item in Made().Items)
        {
            if (item.Slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand)
            {
                Assert.True(item.Grip != HeldGrip.None, item.VisualId);
                Assert.Equal(item.Grip == HeldGrip.Shield ? "shield" : "grip", item.Socket);
                Assert.True(item.HiddenRegions.IsEmpty, item.VisualId);
                continue;
            }

            Assert.True(item.Grip == HeldGrip.None, item.VisualId);
            Assert.Null(item.Socket);
            Assert.Null(item.Kind);
            Assert.False(item.IsRanged, item.VisualId);
            Assert.Null(item.FlamePoint);
            Assert.Null(item.SecondHand);
        }
    });

    [Fact]
    public virtual void MembersAllocateNothing() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();
        string[] ids = [.. catalog.Items.Select(item => item.VisualId), Unknown, string.Empty];
        Look(catalog, ids);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            Look(catalog, ids);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    });

    [Fact]
    public virtual void EveryThreadGetsTheSameAnswers() => Run(() =>
    {
        IEquipmentCatalog catalog = Made();
        object[] expected = Answers(catalog);
        object[][] given = new object[4][];
        Exception?[] failures = new Exception?[given.Length];

        Thread[] threads = [.. Enumerable.Range(0, given.Length).Select(i => new Thread(() =>
        {
            try
            {
                for (int round = 0; round < 50; round++)
                {
                    given[i] = Answers(catalog);
                }
            }
            catch (Exception exception)
            {
                failures[i] = exception;
            }
        }))];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        Assert.All(failures, Assert.Null);
        foreach (object[] answers in given)
        {
            Assert.Equal(expected.Length, answers.Length);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.Same(expected[i], answers[i]);
            }
        }
    });

    private IEquipmentCatalog Made()
    {
        IEquipmentCatalog catalog = Create();

        Assert.NotEmpty(catalog.Items);
        return catalog;
    }

    private static IEnumerable<EquipmentItem> Modelled(IEquipmentCatalog catalog) =>
        catalog.Items.Where(item => item.Form == EquipmentForm.Model);

    private static int PositionOf(IEquipmentCatalog catalog, string visualId)
    {
        for (int i = 0; i < catalog.Items.Count; i++)
        {
            if (catalog.Items[i].VisualId == visualId)
            {
                return i;
            }
        }

        Assert.Fail($"{visualId} is not among the items");
        return -1;
    }

    // Every object the members hand out, in one order.
    private static object[] Answers(IEquipmentCatalog catalog)
    {
        List<object> answers = [];
        foreach (EquipmentItem item in catalog.Items)
        {
            Assert.True(catalog.TryGet(item.VisualId, out EquipmentItem? found));
            answers.AddRange([item, found, catalog.Resolve(item.Slot, item.VisualId), catalog.WithoutModel(item)]);
        }

        foreach ((EquipmentSlot slot, _) in Drawn)
        {
            answers.Add(catalog.Resolve(slot, Unknown));
            answers.AddRange(catalog.InSlot(slot).ToArray());
        }

        answers.AddRange(catalog.Sets);
        return [.. answers];
    }

    // Calls every member without allocating anything of its own.
    private static void Look(IEquipmentCatalog catalog, string[] ids)
    {
        for (int i = 0; i < ids.Length; i++)
        {
            catalog.TryGet(ids[i], out _);
            catalog.WithoutModel(catalog.Resolve(EquipmentSlot.Body, ids[i]));
        }

        for (int i = 0; i < catalog.Items.Count; i++)
        {
            catalog.WithoutModel(catalog.Items[i]);
        }

        for (int i = 0; i < Drawn.Length; i++)
        {
            catalog.Resolve(Drawn[i].Slot, Unknown);
            _ = catalog.InSlot(Drawn[i].Slot).Length;
        }

        for (int i = 0; i < catalog.Sets.Count; i++)
        {
            _ = catalog.Sets[i].Items.Length;
        }
    }
}

public sealed class StandInEquipmentCatalogTests : EquipmentCatalogContractTests
{
    protected override IEquipmentCatalog Create() => new StandInEquipmentCatalog();

    // Without these the tests above would pass over what a catalogue can hold.
    [Fact]
    public void HasEveryFormAndGrip()
    {
        IEquipmentCatalog catalog = Create();

        Assert.Equal(Enum.GetValues<EquipmentForm>(), catalog.Items.Select(item => item.Form).Distinct().Order());
        Assert.Equal(Enum.GetValues<HeldGrip>(), catalog.Items.Select(item => item.Grip).Distinct().Order());
        Assert.Contains(
            catalog.Items,
            item => item is { Form: EquipmentForm.Model, Grip: HeldGrip.Hanging, FlamePoint: not null, Kind: not null });
        Assert.Contains(catalog.Items, item => !item.HiddenRegions.IsEmpty);
    }

    [Fact]
    public void AddsAnItemInOneLine()
    {
        StandInEquipmentCatalog catalog = new(StandInEquipmentCatalog.Item("held.weapon.added", EquipmentSlot.MainHand));

        Assert.Equal(new StandInEquipmentCatalog().Items.Count + 1, catalog.Items.Count);
        Assert.True(catalog.TryGet("held.weapon.added", out EquipmentItem? item));
        Assert.Equal(EquipmentForm.Model, item.Form);
        Assert.Equal(HeldGrip.Hand, item.Grip);
        Assert.Equal("grip", item.Socket);
        Assert.Same(item, catalog.Items[item.Index]);
        Assert.Contains(item, catalog.InSlot(EquipmentSlot.MainHand).ToArray());
        Assert.Equal(EquipmentForm.Parts, catalog.WithoutModel(item).Form);
    }

    [Fact]
    public void ReplacesTheItemWithTheSameId()
    {
        StandInEquipmentCatalog catalog = new(
            StandInEquipmentCatalog.Item("held.weapon.sword", EquipmentSlot.OffHand, EquipmentForm.Parts));

        Assert.Equal(new StandInEquipmentCatalog().Items.Count, catalog.Items.Count);
        Assert.True(catalog.TryGet("held.weapon.sword", out EquipmentItem? item));
        Assert.Equal(EquipmentSlot.OffHand, item.Slot);
        Assert.Equal(EquipmentForm.Parts, item.Form);
        Assert.Equal(HeldGrip.Shield, item.Grip);
        Assert.Equal("shield", item.Socket);
        Assert.Null(item.ModelPath);
    }
}
