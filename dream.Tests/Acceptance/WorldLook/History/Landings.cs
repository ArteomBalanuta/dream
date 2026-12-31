namespace Dream.Tests.Acceptance.WorldLook.History;

// What the system's branch held after one landing on it.
internal sealed record Landing(string Sha, IReadOnlyList<SourceFile> Files);

// The landings are the first-parent chain on which the anchor lies: that of the head, or, once the system is merged
// into another branch, that of the merged parent that holds it.
internal static class Landings
{
    // The last landing before the slices that are judged: the contracts of this system (slice S01).
    private const string Anchor = "7257adee";

    private static readonly Lazy<IReadOnlyList<Landing>> Repository = new(ReadRepository);

    public static IReadOnlyList<Landing> OfRepository(string id) => GitReader.Require(id, Repository);

    // Oldest first, the anchor included. parents maps every commit to its parents, the first parent first.
    public static IReadOnlyList<string> Walk(IReadOnlyDictionary<string, string[]> parents, string head, string anchor)
    {
        Queue<string> tips = new([head]);
        HashSet<string> seen = [];
        while (tips.TryDequeue(out string? tip))
        {
            List<string> chain = [];
            for (string? at = tip; at != null && seen.Add(at); at = parents.GetValueOrDefault(at)?.FirstOrDefault())
            {
                chain.Add(at);
                if (at.StartsWith(anchor, StringComparison.Ordinal))
                {
                    chain.Reverse();
                    return chain;
                }
            }

            foreach (string merged in chain.SelectMany(sha => parents.GetValueOrDefault(sha)?.Skip(1) ?? []))
            {
                tips.Enqueue(merged);
            }
        }

        throw new InvalidOperationException($"no first-parent chain holds {anchor}");
    }

    private static IReadOnlyList<Landing> ReadRepository()
    {
        // %H %P: a commit and its parents, newest first, so the first line is the head.
        string[][] lines = GitReader.Read(File.ReadAllLines, "log", "--format=%H %P", "HEAD")
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToArray();
        Dictionary<string, string[]> parents = lines.ToDictionary(line => line[0], line => line[1..]);
        return Walk(parents, lines[0][0], Anchor)
            .Select(sha => new Landing(sha, GitReader.FilesAt(sha, "dream/*.cs")))
            .ToList();
    }
}
