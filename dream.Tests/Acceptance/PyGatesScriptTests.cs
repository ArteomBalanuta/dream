using System.Diagnostics;
using Xunit;

namespace Dream.Tests.Acceptance;

// What tools/dev/pygates.ps1 would run, read from its -List output, so no gate is started here.
// Runs of real checks are in tools/ui-assets/tests/toolkit/check_discovery.py.
public sealed class PyGatesScriptTests : IDisposable
{
    public sealed class WindowsPowerShellFactAttribute : FactAttribute
    {
        public WindowsPowerShellFactAttribute()
        {
            if (!OperatingSystem.IsWindows())
            {
                Skip = "Needs Windows PowerShell, which the task gate runs pygates.ps1 with.";
            }
        }
    }

    private const string Tests = "tools/ui-assets/tests";

    private static readonly string[] QuickGates =
    [
        @"golden -I tools\golden\tests\test_golden.py",
        @"gallery -I tools\dev\gallery.py --selftest",
        @"package-bundle -I tools\dev\archive_bundle.py --selftest",
        @"audio -I tools\audio\build_all.py --check-only",
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "dream-pygates-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        // git marks its objects read-only, which stops a recursive delete on Windows.
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    [WindowsPowerShellFact]
    public void TheOldGroupsListTheSameChecksAsBefore()
    {
        string repo = FindRepositoryRoot();
        string[] ui = Directory.GetFiles(Path.Combine(repo, "tools", "ui-assets", "tests"), "check_*.py")
            .Select(path => Path.GetFileName(path))
            .Where(name => name != "check_look.py")
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(name => $@"ui-{name[6..^3]} tools\ui-assets\tests\{name}")
            .ToArray();
        Assert.Contains(@"ui-manifest tools\ui-assets\tests\check_manifest.py", ui);

        Assert.Equal([QuickGates[0]], List(repo, "golden"));
        Assert.Equal([QuickGates[1]], List(repo, "gallery"));
        Assert.Equal([QuickGates[2]], List(repo, "package"));
        Assert.Equal([QuickGates[3]], List(repo, "audio"));
        Assert.Equal(ui, List(repo, "ui").Where(line => line.StartsWith("ui-", StringComparison.Ordinal) && !IsFromAFolder(line)));
        Assert.Equal(QuickGates, List(repo, "quick").Where(line => !line.StartsWith("art-", StringComparison.Ordinal)));
        Assert.Equal(
            QuickGates.Concat(ui),
            List(repo, "all").Where(line => !line.StartsWith("art-", StringComparison.Ordinal) && !IsFromAFolder(line)));
    }

    [WindowsPowerShellFact]
    public void ArtIsPartOfQuickAndAllAndFindsThisRepositorysDiscoveryCheck()
    {
        string repo = FindRepositoryRoot();
        const string discovery = @"art-toolkit-discovery tools\ui-assets\tests\toolkit\check_discovery.py";

        string[] art = List(repo, "art");

        Assert.Contains(discovery, art);
        Assert.All(art, line => Assert.StartsWith("art-", line, StringComparison.Ordinal));
        Assert.Contains(discovery, List(repo, "quick"));
        Assert.Contains(discovery, List(repo, "all"));
    }

    [WindowsPowerShellFact]
    public void ChecksAreFoundByPlaceAndSortedByTheirMark()
    {
        Add($"{Tests}/check_old.py");
        Add($"{Tests}/check_marked.py", "GATE = \"quick\"");
        Add($"{Tests}/check_look.py", "GATE = \"quick\"");
        Add($"{Tests}/equipment/check_fit.py");
        Add($"{Tests}/toolkit/check_fit.py");
        Add($"{Tests}/toolkit/check_slow.py", "GATE = \"integration\"  # too long for a task");
        Add($"{Tests}/toolkit/check_hand.py", "GATE = \"ui\"");
        Add($"{Tests}/toolkit/helper.py");
        Add($"{Tests}/toolkit/deeper/check_nested.py");
        Add("tools/ui-assets/contracts/check_form.py");

        string[] quick =
        [
            @"art-contracts-form tools\ui-assets\contracts\check_form.py",
            @"art-equipment-fit tools\ui-assets\tests\equipment\check_fit.py",
            @"art-marked tools\ui-assets\tests\check_marked.py",
            @"art-toolkit-fit tools\ui-assets\tests\toolkit\check_fit.py",
        ];
        Assert.Equal(quick, Sorted(List(_root, "art")));
        Assert.Equal(
            Sorted(quick.Select(line => line + " --full").Append(@"art-toolkit-slow tools\ui-assets\tests\toolkit\check_slow.py --full")),
            Sorted(List(_root, "art-full")));
        Assert.Equal(
            Sorted(
            [
                @"ui-marked tools\ui-assets\tests\check_marked.py",
                @"ui-old tools\ui-assets\tests\check_old.py",
                @"ui-toolkit-hand tools\ui-assets\tests\toolkit\check_hand.py",
            ]),
            Sorted(List(_root, "ui")));
    }

    [WindowsPowerShellFact]
    public void ACheckWithPartsIsAskedForThemInTheFullFormOnly()
    {
        Add($"{Tests}/equipment/check_clip.py", "PARTS = True");

        Assert.Equal([@"art-equipment-clip tools\ui-assets\tests\equipment\check_clip.py"], List(_root, "art"));
        Assert.Equal([@"art-equipment-clip tools\ui-assets\tests\equipment\check_clip.py --parts"], List(_root, "art-full"));
    }

    [WindowsPowerShellFact]
    public void SinceHandsOnTheNamesOfTheChangedAssets()
    {
        Add($"{Tests}/equipment/check_clip.py", "PARTS = True");
        Add("tools/ui-assets/equipment/worn.body.iron.py");
        Add("tools/ui-assets/figure/form.py");
        Git("init", "--quiet");
        Git("add", ".");
        Git("-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit", "--quiet", "-m", "base");

        Add("tools/ui-assets/equipment/worn.body.iron.py", "x = 1");
        Add("tools/ui-assets/clips/human/walk.py");
        Add("tools/ui-assets/clips/play.py");
        Add("dream/animations/equipment/held.sword.drop.glb");
        Add("dream/animations/equipment/held.sword.glb");
        Add("dream/animations/npcs/human-smith.glb");
        Add("dream/animations/enemies/wolf.glb");

        Assert.Equal(
            [@"art-equipment-clip tools\ui-assets\tests\equipment\check_clip.py --parts --changed held.sword,human-smith,walk,worn.body.iron"],
            List(_root, "art-full", "-Since", "HEAD"));
    }

    [WindowsPowerShellFact]
    public void AnUnknownMarkStopsTheScriptAndNamesTheFile()
    {
        foreach (string mark in new[] { "GATE = \"nightly\"", "GATE = 'quick'", "GATE=\"quick\"" })
        {
            Add($"{Tests}/toolkit/check_odd.py", mark);

            (int exit, string output) = Run(_root, "art", "-List");

            Assert.True(exit == 1, $"{mark}: exit {exit}\n{output}");
            Assert.Contains("check_odd.py", output, StringComparison.Ordinal);
        }
    }

    [WindowsPowerShellFact]
    public void ListingStartsNothing()
    {
        string marker = Path.Combine(_root, "ran");
        Add($"{Tests}/toolkit/check_touch.py", $"open(r'{marker}', 'w').close()");

        List(_root, "art");

        Assert.False(File.Exists(marker));
        Assert.False(Directory.Exists(Path.Combine(_root, "artifacts")));
    }

    private static bool IsFromAFolder(string line) =>
        line.Split(' ')[^1].Count(character => character == '\\') > 3;

    private static string[] Sorted(IEnumerable<string> lines) => lines.Order(StringComparer.Ordinal).ToArray();

    private void Add(string relative, string text = "")
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text + "\n");
    }

    private void Git(params string[] arguments)
    {
        (int exit, string output) = Start("git", ["-C", _root, .. arguments]);
        Assert.True(exit == 0, output);
    }

    private static string[] List(string root, string group, params string[] more)
    {
        (int exit, string output) = Run(root, group, ["-List", .. more]);
        Assert.True(exit == 0, output);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static (int Exit, string Output) Run(string root, string group, params string[] more)
    {
        string script = Path.Combine(FindRepositoryRoot(), "tools", "dev", "pygates.ps1");
        return Start(
            "powershell.exe",
            ["-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Group", group, "-Root", root, .. more]);
    }

    private static (int Exit, string Output) Start(string program, string[] arguments)
    {
        ProcessStartInfo start = new(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // A PowerShell 7 parent hands down a module path that Windows PowerShell cannot load from.
        start.Environment.Remove("PSModulePath");

        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"{program} {string.Join(' ', arguments)} did not end within 60 s.");
        }

        return (process.ExitCode, output.Result + error.Result);
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? current = new(AppContext.BaseDirectory); current != null; current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, "tools", "dev", "pygates.ps1")))
            {
                return current.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
