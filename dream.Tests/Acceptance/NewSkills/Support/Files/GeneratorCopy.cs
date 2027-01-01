using System.Diagnostics;
using System.Text;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Files;

// A temporary copy of some folders of the repository, in which a generator may run. Python runs a driver that lies beside
// the copy, not in it.
internal sealed class GeneratorCopy : IDisposable
{
    private const string VenvPython = "G:/gascity/rigs/dream/python/Scripts/python.exe";

    private readonly string _id;
    private readonly string _folder = Directory.CreateTempSubdirectory("dream-generator-").FullName;

    public GeneratorCopy(string id, params string[] folders)
    {
        _id = id;
        Root = Path.Combine(_folder, "repo");
        Directory.CreateDirectory(Root);
        foreach (string folder in folders)
        {
            string from = Path.Combine(RepoRoot.Find(), folder);
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories)
                         .Where(file => !file.Contains("__pycache__", StringComparison.Ordinal)))
            {
                string to = Path.Combine(Root, folder, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }
        }
    }

    public string Root { get; }

    // A new empty folder beside the copy.
    public string NewFolder(string name) => Directory.CreateDirectory(Path.Combine(_folder, name)).FullName;

    // Runs the driver; past the deadline the whole process tree is ended.
    public void Run(string driver, TimeSpan deadline, params string[] arguments)
    {
        string script = Path.Combine(_folder, "driver.py");
        File.WriteAllText(script, driver);
        string log = Path.Combine(_folder, "driver.log");
        ProcessStartInfo start = new(File.Exists(VenvPython) ? VenvPython : "python")
        {
            WorkingDirectory = _folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in new[] { "-I", "-B", script }.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        int exit;
        StringBuilder output = new();
        using (Process process = new() { StartInfo = start })
        {
            DataReceivedEventHandler keep = (_, line) =>
            {
                lock (output)
                {
                    output.AppendLine(line.Data);
                }
            };
            process.OutputDataReceived += keep;
            process.ErrorDataReceived += keep;
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(deadline))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                Assert.Fail($"{_id}: the generator did not finish within {deadline.TotalSeconds:0} s");
            }

            process.WaitForExit();
            exit = process.ExitCode;
        }

        File.WriteAllText(log, output.ToString());
        string text = output.ToString().Trim();
        Assert.True(exit == 0, $"{_id}: the generator failed with exit code {exit}: {text[Math.Max(0, text.Length - 1500)..]}");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
