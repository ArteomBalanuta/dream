using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// The measures of the "stays as it was" tests, and the recorded item lines read back.
internal static class RulesMeasure
{
    private const int MaxReportedLines = 20;

    // Key to recorded JSON object, in file order.
    public static IReadOnlyList<(string Key, JsonObject Item)> RecordedItems() =>
        RulesItemValues.Lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => JsonNode.Parse(line)!.AsObject())
            .Select(item => ((string)item["key"]!, item))
            .ToList();

    // Every recorded field has to be there with its value. A field the recorded item did not have counts when another
    // recorded item had one of that name, because it changes a value the game reads; a new kind of field does not.
    public static IEnumerable<string> FieldDifferences(JsonObject recorded, JsonObject current, IReadOnlySet<string> knownFields)
    {
        foreach ((string name, JsonNode? value) in recorded)
        {
            if (!current.TryGetPropertyValue(name, out JsonNode? now))
            {
                yield return $"{name}: was {Text(value)}, now missing";
            }
            else if (!JsonNode.DeepEquals(value, now))
            {
                yield return $"{name}: was {Text(value)}, now {Text(now)}";
            }
        }

        foreach ((string name, JsonNode? now) in current)
        {
            if (!recorded.ContainsKey(name) && knownFields.Contains(name))
            {
                yield return $"{name}: was absent, now {Text(now)}";
            }
        }
    }

    // Null when the point is where it was, else what was measured against what was expected.
    public static string? PointDifference(Vector3 expected, Vector3 actual, float tolerance) =>
        Vector3.Distance(expected, actual) <= tolerance
            ? null
            : $"expected {expected} within {tolerance}, measured {actual}";

    // The lines that differ between two dumps of the same data, in both directions.
    public static IEnumerable<string> LineDifferences(IReadOnlyList<string> expected, IReadOnlyList<string> actual) =>
        expected.Except(actual).Select(line => $"missing: {line}")
            .Concat(actual.Except(expected).Select(line => $"not recorded: {line}"))
            .Concat(expected.Count == actual.Count ? [] : [$"expected {expected.Count} lines, got {actual.Count}"]);

    public static string Report(string requirement, IReadOnlyCollection<string> problems) =>
        $"{requirement}: {problems.Count} difference(s) from 1fbfac0d\n" + string.Join('\n', problems.Take(MaxReportedLines));

    public static void AssertNone(string requirement, IReadOnlyCollection<string> problems) =>
        Assert.True(problems.Count == 0, Report(requirement, problems));

    private static string Text(JsonNode? node) => node?.ToJsonString() ?? "null";
}
