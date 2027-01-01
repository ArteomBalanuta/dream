using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Tests.Rendering.Contracts;
using Xunit;

namespace Dream.Tests.Rendering.Equipment;

// The catalogue of the game's own folder, held to the catalogue contract.
public sealed class ShippedCatalogTests : EquipmentCatalogContractTests
{
    private static readonly string[] Modelled = ["held.weapon.sword", "worn.body.plate-cuirass"];

    protected override IEquipmentCatalog Create() => EquipmentCatalog.Shipped;

    [Fact]
    public void ListsEveryWornAndHeldId()
    {
        string[] ids = [.. EquipmentCatalog.Shipped.Items.Select(item => item.VisualId)];

        Assert.Equal(27, ids.Count(id => id.StartsWith("worn.", StringComparison.Ordinal)));
        Assert.Equal(23, ids.Count(id => id.StartsWith("held.", StringComparison.Ordinal) && id != "held.generic"));
    }

    [Fact]
    public void OnlyTheSwordAndTheCuirassHaveAModel()
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;
        EquipmentItem[] items =
        [
            .. catalog.Items.Where(item => item.VisualId != "held.generic"
                && !item.VisualId.StartsWith("generic.", StringComparison.Ordinal)),
        ];

        Assert.Equal(Modelled, items.Where(item => item.Form == EquipmentForm.Model).Select(item => item.VisualId));
        Assert.All(
            items.Where(item => !Modelled.Contains(item.VisualId)),
            item => Assert.Equal(EquipmentForm.Parts, item.Form));
        Assert.All(Modelled, id =>
        {
            Assert.True(catalog.TryGet(id, out EquipmentItem? item));
            Assert.True(File.Exists(item.ModelPath), item.ModelPath);
        });
    }
}
