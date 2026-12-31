using Xunit;

namespace Dream.Tests.Acceptance.Equipment;

public sealed class SetsMembershipTests
{
    /// <summary>
    /// R107: the sets are leather, chain with iron, plate and sorcerer (D-28), each with exactly these members; wings,
    /// wisp, held items and jewellery belong to none.
    /// </summary>
    [AcceptanceFact("R107")]
    public void TheShippedCatalogueHasTheFourSetsWithTheirMembers()
    {
        var catalogue = Dream.Rendering.Equipment.EquipmentCatalog.Shipped;
        var sets = catalogue.Sets
            .Select(set => (set.Id, set.Items.ToArray().Select(item => item.VisualId).ToArray()))
            .ToArray();
        var items = catalogue.Items.Select(item => (item.VisualId, item.SetId)).ToArray();

        var faults = SetsMembership.Faults(sets, items);

        Assert.True(faults.Count == 0, "R107:\n" + string.Join("\n", faults.Take(20)));
    }
}
