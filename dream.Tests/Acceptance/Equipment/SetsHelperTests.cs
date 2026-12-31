using Xunit;

namespace Dream.Tests.Acceptance.Equipment;

public sealed class SetsHelperTests
{
    private static (string Id, string[] Members)[] GoodSets() =>
        SetsMembership.Expected.Select(set => (set.Key, set.Value.ToArray())).ToArray();

    private static (string VisualId, string? SetId)[] GoodItems() =>
        SetsMembership.Expected.SelectMany(set => set.Value.Select(item => (item, (string?)set.Key)))
            .Append(("worn.back.gossamer-wings", null))
            .ToArray();

    [Fact]
    public void AcceptsTheFourSets() => Assert.Empty(SetsMembership.Faults(GoodSets(), GoodItems()));

    [Fact]
    public void RefusesAnEmptyCatalogue() => Assert.NotEmpty(SetsMembership.Faults([], []));

    [Fact]
    public void RefusesWingsInASet()
    {
        var sets = GoodSets();
        sets[0].Members = [.. sets[0].Members, "worn.back.gossamer-wings"];

        var fault = Assert.Single(SetsMembership.Faults(sets, GoodItems()));

        Assert.Contains("gossamer-wings", fault);
    }

    [Fact]
    public void RefusesAnItemThatNamesAnotherSet()
    {
        var items = GoodItems();
        items[0].SetId = "iron";

        Assert.Single(SetsMembership.Faults(GoodSets(), items));
    }

    [Fact]
    public void RefusesAFifthSet()
    {
        var sets = GoodSets().Append(("chain", new[] { "worn.body.chain-hauberk" })).ToArray();

        Assert.Single(SetsMembership.Faults(sets, GoodItems()));
    }
}
