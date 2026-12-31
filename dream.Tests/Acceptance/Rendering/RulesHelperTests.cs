using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

public sealed class RulesHelperTests
{
    private static readonly HashSet<string> Known = ["key", "sellPrice", "attackRange"];

    private static List<string> Fields(string current) => RulesMeasure.FieldDifferences(
        JsonNode.Parse("""{"key":"a","sellPrice":3}""")!.AsObject(), JsonNode.Parse(current)!.AsObject(), Known).ToList();

    [Fact]
    public void FieldsAcceptTheSameValuesAndRefuseAChangedMissingOrAddedOne()
    {
        Assert.Empty(Fields("""{"sellPrice":3,"key":"a","newKindOfField":1}"""));
        Assert.Equal("sellPrice: was 3, now 4", Assert.Single(Fields("""{"key":"a","sellPrice":4}""")));
        Assert.Equal("sellPrice: was 3, now missing", Assert.Single(Fields("""{"key":"a"}""")));
        Assert.Equal("attackRange: was absent, now 2", Assert.Single(Fields("""{"key":"a","sellPrice":3,"attackRange":2}""")));
    }

    [Fact]
    public void PointsAcceptOneInsideTheToleranceAndRefuseOneOutside()
    {
        Assert.Null(RulesMeasure.PointDifference(Vector3.UnitY, new Vector3(0f, 1.04f, 0f), 0.05f));
        Assert.NotNull(RulesMeasure.PointDifference(Vector3.UnitY, new Vector3(0f, 1.06f, 0f), 0.05f));
    }

    [Fact]
    public void LinesAcceptAnotherOrderAndRefuseAChangedOrDoubledLine()
    {
        Assert.Empty(RulesMeasure.LineDifferences(["a", "b"], ["b", "a"]));
        Assert.Equal(["missing: b", "not recorded: c"], RulesMeasure.LineDifferences(["a", "b"], ["a", "c"]));
        Assert.NotEmpty(RulesMeasure.LineDifferences(["a"], ["a", "a"]));
    }

    [Fact]
    public void TheRecordedItemsAreAllThereOnce()
    {
        var items = RulesMeasure.RecordedItems();
        Assert.Equal(RulesItemValues.Count, items.Count);
        Assert.Equal(RulesItemValues.Count, items.Select(item => item.Key).Distinct().Count());
    }
}
