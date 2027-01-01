using System.Diagnostics;

namespace Dream.Tests.Acceptance.WorldLook.Files;

internal sealed record ToolRun(int ExitCode, bool TimedOut, TimeSpan Elapsed, string Output)
{
    public bool Passed => !TimedOut && ExitCode == 0;

    // The end of the output, for a message.
    public string Tail(int characters = 600) => Output.Length <= characters ? Output : Output[^characters..];
}

// Runs a program that is not this one. Its output goes into a file of the test and not through a pipe, so that a worker it
// leaves behind holds nothing the test waits for; at the deadline the whole tree is ended.
internal static class Tool
{
    private const string RigPython = "G:/gascity/rigs/dream/python/Scripts/python.exe";

    // The child of this small script gets the file as its output, and every process below it inherits the file.
    private const string IntoFile =
        "import subprocess, sys\n" +
        "with open(sys.argv[1], 'wb') as log:\n" +
        "    sys.exit(subprocess.run(sys.argv[2:], stdin=subprocess.DEVNULL, stdout=log, stderr=log).returncode)\n";

    // The tests that run scripts for minutes share this collection and so run one after the other: side by side they slow
    // each other past the 3 minutes of silence after which the gate takes a run for hung.
    public const string LongRuns = "WorldLookFilesLongRuns";

    public static string Python => File.Exists(RigPython) ? RigPython : "python";

    public static ToolRun Run(Scratch scratch, string workingDirectory, TimeSpan deadline, params string[] command)
    {
        string log = Path.Combine(scratch.Folder, $"{Guid.NewGuid():N}.log");
        ProcessStartInfo start = new(Python)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in (string[])["-B", "-c", IntoFile, log, .. command])
        {
            start.ArgumentList.Add(argument);
        }

        // For the child only.
        start.Environment["TEMP"] = scratch.Folder;
        start.Environment["TMP"] = scratch.Folder;
        start.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.Environment["DREAM_ART_WORKERS"] = "4";

        Stopwatch watch = Stopwatch.StartNew();
        using Process process = Process.Start(start)!;
        bool ended = false;
        try
        {
            ended = process.WaitForExit((int)deadline.TotalMilliseconds);
        }
        finally
        {
            if (!ended)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }

        return new ToolRun(process.ExitCode, !ended, watch.Elapsed, File.Exists(log) ? File.ReadAllText(log) : "");
    }
}
