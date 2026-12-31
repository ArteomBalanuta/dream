using System.Text.Json;
using System.Text.Json.Nodes;
using Dream.Simulation.Content;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

public sealed class RulesItemTests
{
    [AcceptanceFact("R001")]
    public void EveryItemIdOfBeforeIsStillThere()
    {
        var recorded = RulesMeasure.RecordedItems();
        Assert.Equal(65, recorded.Count);

        List<string> problems = recorded
            .Where(item => !ContentCatalog.Shipped.TryGetItem(item.Key, out _))
            .Select(item => $"{item.Key}: no item of this id ships any more")
            .ToList();

        RulesMeasure.AssertNone("R001", problems);
    }

    [AcceptanceFact("R002")]
    public void EveryItemKeepsItsValues()
    {
        var recorded = RulesMeasure.RecordedItems();
        Assert.Equal(65, recorded.Count);
        Dictionary<string, JsonObject> current = ShippedItems();
        HashSet<string> knownFields = recorded.SelectMany(item => item.Item.Select(field => field.Key)).ToHashSet();

        List<string> problems = [];
        foreach ((string key, JsonObject item) in recorded)
        {
            if (!current.TryGetValue(key, out JsonObject? now))
            {
                problems.Add($"{key}: not in items.json");
                continue;
            }

            problems.AddRange(RulesMeasure.FieldDifferences(item, now, knownFields).Select(line => $"{key} {line}"));
        }

        RulesMeasure.AssertNone("R002", problems);
    }

    private static Dictionary<string, JsonObject> ShippedItems()
    {
        string path = Path.Combine(ContentCatalog.ShippedDirectory, "items.json");
        JsonNode file = JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        })!;
        return file["items"]!.AsArray().Select(node => node!.AsObject()).ToDictionary(item => (string)item["key"]!);
    }
}
