using System.Diagnostics;
using System.Formats.Tar;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

internal sealed record SourceFile(string Path, string Text);

// Reads the repository through git, which writes into a file of a temporary folder and never into a pipe.
internal static class GitReader
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    public static string Root { get; } = RepoRoot.Find();

    public static T Read<T>(Func<string, T> parse, string command, params string[] arguments)
    {
        string folder = Directory.CreateTempSubdirectory("dream-worldlook-history-").FullName;
        try
        {
            string output = System.IO.Path.Combine(folder, "output");
            ProcessStartInfo start = new("git") { UseShellExecute = false, CreateNoWindow = true };
            string[] all = ["-C", Root, "--no-optional-locks", "-c", "core.quotepath=off", command, $"--output={output}", .. arguments];
            foreach (string argument in all)
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start) ?? throw new InvalidOperationException("git did not start");
            if (!process.WaitForExit(Deadline))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                throw new TimeoutException($"git {command} did not end within {Deadline.TotalSeconds} s");
            }

            return process.ExitCode == 0
                ? parse(output)
                : throw new InvalidOperationException($"git {command} {string.Join(' ', arguments)} ended with {process.ExitCode}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // The files of a commit under the given paths.
    public static IReadOnlyList<SourceFile> FilesAt(string commit, params string[] paths) =>
        Read(Untar, "archive", ["--format=tar", commit, "--", .. paths]);

    private static IReadOnlyList<SourceFile> Untar(string archive)
    {
        List<SourceFile> files = [];
        using FileStream stream = File.OpenRead(archive);
        using TarReader tar = new(stream);
        while (tar.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile && entry.DataStream is { } data)
            {
                using StreamReader reader = new(data, leaveOpen: true);
                files.Add(new SourceFile(entry.Name, reader.ReadToEnd()));
            }
        }

        return files;
    }

    // What was read, or an assertion of the requirement that says why it could not be read.
    public static T Require<T>(string id, Lazy<T> history)
    {
        try
        {
            return history.Value;
        }
        catch (Exception failure)
        {
            Assert.Fail($"{id}: looked for the git history, measured that it cannot be read: {failure.Message}");
            throw;
        }
    }
}
