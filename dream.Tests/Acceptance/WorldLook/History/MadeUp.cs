using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

// Made-up histories, so that a measure is shown a good and a bad example without a repository.
internal static class MadeUp
{
    public static SourceFile Code(string name, string line) => new($"dream/Client/{name}.cs", line);

    // The verdict on a system whose landings add these files one after the other. It has to be the same when the
    // system is merged into another branch and when another branch is merged into the system.
    public static string? Judge(Func<IReadOnlyList<Landing>, string?> rule, params SourceFile[][] landings)
    {
        Dictionary<string, string[]> parents = new() { ["anchor"] = ["root"], ["root"] = [], ["other"] = ["root"] };
        Dictionary<string, IReadOnlyList<SourceFile>> files = new() { ["anchor"] = [] };
        string tip = "anchor";
        for (int index = 0; index < landings.Length; index++)
        {
            string slice = $"slice{index + 1}";
            string landing = $"land{index + 1}";
            parents[slice] = [tip];
            parents[landing] = [tip, slice];
            files[landing] = [.. files[tip], .. landings[index]];
            tip = landing;
        }

        parents["intoOther"] = ["other", tip];
        parents["otherInto"] = [tip, "other"];
        files["otherInto"] = files[tip];

        string? Verdict(string head) => rule(Landings.Walk(parents, head, "anchor")
            .Select(sha => new Landing(sha, files[sha]))
            .ToList());

        string? merged = Verdict("intoOther");
        Assert.Equal(merged, Verdict("otherInto"));
        return merged;
    }
}
