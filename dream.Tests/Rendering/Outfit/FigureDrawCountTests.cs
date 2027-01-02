using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Inventory;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// What the shipped manifests say a geared player costs: one draw for the body and EquipmentItem.Draws for each item.
public class FigureDrawCountTests
{
    private const int Budget = 25;
    private const int BodyDraws = 1;

    [Fact]
    public void NoOutfit_NeedsMoreThan25Draws()
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;

        // The manifests are read, or the counts below would be those of the stand-ins alone.
        Assert.Contains(catalog.Items, item => item.Form == EquipmentForm.Model);
        Assert.Equal(["iron", "leather", "plate", "sorcerer"], catalog.Sets.Select(set => set.Id).Order(StringComparer.Ordinal));

        // A stand-in is one draw, whatever the item's own model takes.
        Assert.All(catalog.Items, item => Assert.Equal(1, catalog.WithoutModel(item).Draws));

        foreach (EquipmentSet set in catalog.Sets)
        {
            // A set may hold two items for one slot; only the dearer one can be worn with the rest.
            int draws = BodyDraws + set.Items.ToArray().GroupBy(item => item.Slot).Sum(slot => slot.Max(item => item.Draws));
            Assert.True(draws <= Budget, $"set {set.Id}: {draws} draws");
        }

        // The worst mix: in every slot the dearest item that can be shown there. The off hand takes a shield or
        // anything the main hand holds, as it does a torch.
        int worst = BodyDraws;
        List<string> worn = [];
        foreach (EquipmentSlot slot in PlayerEquipmentVisuals.KeyFields)
        {
            EquipmentItem[] items = [.. catalog.InSlot(slot)];
            if (slot == EquipmentSlot.OffHand)
            {
                items = [.. items, .. catalog.InSlot(EquipmentSlot.MainHand)];
            }

            Assert.True(items.Length > 0, $"no item for {slot}");
            EquipmentItem dearest = items.MaxBy(item => item.Draws)!;
            worst += dearest.Draws;
            worn.Add($"{dearest.VisualId} {dearest.Draws}");
        }

        Assert.True(worst <= Budget, $"worst mix: {worst} draws (body {BodyDraws}, {string.Join(", ", worn)})");
    }
}
