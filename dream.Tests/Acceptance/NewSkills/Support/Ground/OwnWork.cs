using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Ground;

// The game's source files this system's own commits touch: everything since the system began, without what a merge of a
// neighbour or of master brought. git only reads.
internal static class OwnWork
{
    private const string SystemBase = "1fbfac0d";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);
    private static readonly Regex NeighbourMerge =
        new(@"Merge (remote-tracking )?branch '([^']*/)?(graphics-overhaul|world-look|master)'");

    public static IReadOnlyList<(string Path, string Text)> SourceFiles(string id)
    {
        string root = Root(id);
        HashSet<string> neighbours = [];
        foreach (string line in Git(id, root, "log", "--merges", "--format=%P%x09%s", $"{SystemBase}..HEAD"))
        {
            string[] parts = line.Split('\t', 2);
            string[] parents = parts[0].Split(' ');
            if (parts.Length == 2 && parents.Length > 1 && NeighbourMerge.IsMatch(parts[1]))
            {
                neighbours.UnionWith(Git(id, root, "log", "--format=%H", $"{SystemBase}..{parents[1]}"));
            }
        }

        SortedSet<string> files = new(StringComparer.Ordinal);
        bool own = false;
        int commits = 0;
        foreach (string line in Git(id, root, "log", "--no-merges", "--name-only", "--format=commit %H", $"{SystemBase}..HEAD"))
        {
            if (line.StartsWith("commit ", StringComparison.Ordinal))
            {
                own = !neighbours.Contains(line[7..]);
                commits += own ? 1 : 0;
            }
            else if (own && line.StartsWith("dream/", StringComparison.Ordinal) && line.EndsWith(".cs", StringComparison.Ordinal))
            {
                files.Add(line);
            }
        }

        Assert.True(commits > 0, $"{id}: no commit of this system's own was found since {SystemBase}");
        return [.. files.Where(file => File.Exists(Path.Combine(root, file)))
            .Select(file => (file, File.ReadAllText(Path.Combine(root, file))))];
    }

    private static string Root(string id)
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at != null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "dream", "config", "content", "skills.json")) &&
                (Directory.Exists(Path.Combine(at.FullName, ".git")) || File.Exists(Path.Combine(at.FullName, ".git"))))
            {
                return at.FullName;
            }
        }

        Assert.Fail($"{id}: the repository was not found above the test's folder");
        return "";
    }

    private static string[] Git(string id, string root, params string[] arguments)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("dream-own-work-");
        try
        {
            ProcessStartInfo start = new("git") { WorkingDirectory = root, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("--no-optional-locks");
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            string output = Path.Combine(folder.FullName, "git.txt");
            using (Process process = Process.Start(start)!)
            using (FileStream file = File.Create(output))
            {
                Task copy = process.StandardOutput.BaseStream.CopyToAsync(file);
                if (!process.WaitForExit(Deadline) || !copy.Wait(Deadline))
                {
                    process.Kill(entireProcessTree: true);
                    Assert.Fail($"{id}: git {string.Join(' ', arguments)} did not end within {Deadline.TotalSeconds} s");
                }

                Assert.True(process.ExitCode == 0, $"{id}: git {string.Join(' ', arguments)} ended with {process.ExitCode}");
            }

            return File.ReadAllLines(output).Where(line => line.Length > 0).ToArray();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
