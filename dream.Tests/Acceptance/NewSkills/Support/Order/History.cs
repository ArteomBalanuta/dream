using System.Diagnostics;
using System.Text.RegularExpressions;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Order;

// One file a commit touched: A added, M changed, D deleted.
internal readonly record struct Change(char Status, string Path);

// One commit of the history; a merge lists what it changed against its first parent.
internal sealed record Commit(string Hash, string[] Parents, string Subject, Change[] Changes)
{
    public bool IsMerge => Parents.Length > 1;
}

// The commits since the system began, and which of them are its own: a neighbour's work arrives by a merge that names the
// neighbour in git's own subject, and everything reachable from that merge's second parent is not ours.
internal static partial class History
{
    // Where the system new-skills started from.
    public const string Start = "1fbfac0d";

    [GeneratedRegex("^Merge (remote-tracking )?branch '([^']*/)?(graphics-overhaul|world-look|master)'")]
    private static partial Regex NeighbourMerge();

    public static bool IsNeighbourMerge(Commit commit) => commit.IsMerge && NeighbourMerge().IsMatch(commit.Subject);

    public static List<Commit> Own(IReadOnlyList<Commit> commits)
    {
        Dictionary<string, Commit> byHash = commits.ToDictionary(c => c.Hash);
        HashSet<string> theirs = [];
        foreach (Commit merge in commits.Where(IsNeighbourMerge))
        {
            theirs.UnionWith(Reachable(byHash, merge.Parents[1]));
        }

        return [.. commits.Where(c => !c.IsMerge && !theirs.Contains(c.Hash))];
    }

    // This commit and all before it, as far as the list goes.
    public static HashSet<string> Reachable(IReadOnlyDictionary<string, Commit> byHash, string from)
    {
        HashSet<string> seen = [];
        Stack<string> open = new([from]);
        while (open.TryPop(out string? hash))
        {
            if (byHash.TryGetValue(hash, out Commit? commit) && seen.Add(hash))
            {
                foreach (string parent in commit.Parents)
                {
                    open.Push(parent);
                }
            }
        }

        return seen;
    }

    public static List<Commit> SinceStart(string id)
    {
        string text = Git(id, path => ["log", "--no-renames", "--diff-merges=first-parent", "--name-status",
            "--format=%x01%H%x09%P%x09%s", $"--output={path}", $"{Start}..HEAD"], fromStandardOutput: false);
        List<Commit> commits = [];
        foreach (string record in text.Split('\u0001', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] lines = record.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            string[] head = lines[0].TrimEnd('\r').Split('\t', 3);
            Change[] changes = [.. lines.Skip(1).Select(line => line.TrimEnd('\r').Split('\t', 2))
                .Where(parts => parts.Length == 2).Select(parts => new Change(parts[0][0], parts[1]))];
            commits.Add(new Commit(head[0], head[1].Split(' ', StringSplitOptions.RemoveEmptyEntries), head[2], changes));
        }

        return commits;
    }

    // Size in bytes of every file of HEAD.
    public static Dictionary<string, long> TrackedSizes(string id)
    {
        string text = Git(id, _ => ["ls-tree", "-r", "-l", "--full-tree", "HEAD"], fromStandardOutput: true);
        Dictionary<string, long> sizes = new(StringComparer.Ordinal);
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.TrimEnd('\r').Split('\t', 2);
            string size = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1];
            if (long.TryParse(size, out long bytes))
            {
                sizes[parts[1]] = bytes;
            }
        }

        return sizes;
    }

    // Runs git, which only reads, with its output in a temporary file and a deadline after which its tree is ended.
    private static string Git(string id, Func<string, string[]> arguments, bool fromStandardOutput)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("new-skills-order-");
        try
        {
            string output = Path.Combine(folder.FullName, "git.txt");
            ProcessStartInfo start = new("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string argument in (string[])["--no-optional-locks", "-c", "core.quotePath=false", "-C", RepoRoot.Find(), .. arguments(output)])
            {
                start.ArgumentList.Add(argument);
            }

            using Process git = Process.Start(start)!;
            Task<string> error = git.StandardError.ReadToEndAsync();
            using (FileStream file = File.Create(fromStandardOutput ? output : output + ".stdout"))
            {
                Task copy = git.StandardOutput.BaseStream.CopyToAsync(file);
                if (!git.WaitForExit(TimeSpan.FromSeconds(60)) || !copy.Wait(TimeSpan.FromSeconds(10)))
                {
                    git.Kill(entireProcessTree: true);
                    Assert.Fail($"{id}: git did not finish within 60 s");
                }
            }

            Assert.True(git.ExitCode == 0, $"{id}: git failed: {error.Result}");
            return File.ReadAllText(output);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
