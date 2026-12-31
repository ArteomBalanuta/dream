using System.Diagnostics;
using Xunit;
using Xunit.Sdk;

namespace Dream.Tests.Acceptance;

/// <summary>
/// The acceptance attributes and <c>tools/dev/acceptance.ps1</c>. The script runs against temporary folders that hold
/// Python tests only, so no second test suite ever starts from here.
/// </summary>
public sealed class AcceptanceScriptTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("dream-acceptance-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // ---- the attributes ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("true")]
    [InlineData("1 ")]
    public void AcceptanceTestsAreSkippedUnlessTheVariableIsOne(string? value) =>
        Assert.NotNull(AcceptanceFactAttribute.SkipFor(value));

    [Fact]
    public void TheValueOneRunsThem() => Assert.Null(AcceptanceFactAttribute.SkipFor("1"));

    [Fact]
    public void BothAttributesTakeTheirSkipFromTheVariable()
    {
        var expected = AcceptanceFactAttribute.SkipFor(Environment.GetEnvironmentVariable("DREAM_ACCEPTANCE"));

        Assert.Equal(expected, new AcceptanceFactAttribute("R000").Skip);
        Assert.Equal(expected, new AcceptanceTheoryAttribute("R000").Skip);
    }

    [Theory]
    [InlineData(nameof(AcceptanceSampleTests.RunsOnlyWhenAskedFor))]
    [InlineData(nameof(AcceptanceSampleTests.TakesRows))]
    public void EachIdBecomesARequirementTrait(string method)
    {
        var attribute = typeof(AcceptanceSampleTests).GetMethod(method)!.GetCustomAttributesData()
            .Single(data => data.AttributeType.Namespace == typeof(AcceptanceSampleTests).Namespace);

        var traits = new AcceptanceFactAttribute.Discoverer().GetTraits(Reflector.Wrap(attribute));

        Assert.Equal([new KeyValuePair<string, string>("Requirement", "R000")], traits);
    }

    // ---- the script ----

    [ScriptFact]
    public void EveryIdTestedAndPassingIsZero()
    {
        Write("accept_two.py", Passing("R012", "R013"));

        var run = Run("-WaitMinutes", "0", "-Python", Python!, "R012", "R013");

        Assert.True(run.Code == 0, run.Output);
    }

    [ScriptFact]
    public void TheShippedSampleAndHelperPass()
    {
        Write("accept_sample.py", File.ReadAllText(Repo("tools", "ui-assets", "tests", "acceptance", "accept_sample.py")));

        var run = Run("-Python", Python!, "R000");

        Assert.True(run.Code == 0, run.Output);
        Assert.Contains("ok the_runner_asks_for_acceptance_tests", run.Output);
    }

    [ScriptFact]
    public void ATestInASubfolderUsesTheSameHelper()
    {
        Write(Path.Combine("figure", "deep", "accept_deep.py"), Passing("R012"));

        var run = Run("-Python", Python!, "R012");

        Assert.True(run.Code == 0, run.Output);
    }

    [ScriptFact]
    public void ARedTestIsOneAndIsNamed()
    {
        Write("accept_green.py", Passing("R012"));
        Write("accept_red.py", Script("R012", "def broken():\n    assert False\n\n\nrun(broken)\n"));

        var run = Run("-Python", Python!, "R012");

        Assert.True(run.Code == 1, run.Output);
        Assert.Contains("accept_red.py", run.Output);
    }

    [ScriptFact]
    public void ATestThatExitsByItselfIsRed()
    {
        Write("accept_exit.py",
            Script("R012", "import sys\n\n\ndef leaves():\n    sys.exit(0)\n\n\nrun(leaves)\n"));

        Assert.Equal(1, Run("-Python", Python!, "R012").Code);
    }

    [ScriptFact]
    public void AnIdWithoutATestIsOneAndIsNamedWhileTheOthersRun()
    {
        Write("accept_one.py", Passing("R012"));

        var run = Run("-Python", Python!, "R012", "R999");

        Assert.True(run.Code == 1, run.Output);
        Assert.Contains("no test for R999", run.Output);
        Assert.Contains("ok works", run.Output);
    }

    [ScriptTheory]
    [InlineData("R0120")]
    [InlineData("R013")]
    [InlineData("XR012")]
    public void IdsMatchWhole(string carried)
    {
        Write("accept_other.py", Passing(carried));

        var run = Run("-Python", Python!, "R012");

        Assert.True(run.Code == 1, run.Output);
        Assert.Contains("no test for R012", run.Output);
    }

    [ScriptTheory]
    [InlineData("R01")]
    [InlineData("R0123")]
    [InlineData("r012")]
    [InlineData("012")]
    [InlineData("R012,R013")]
    public void WhatIsNotAnIdIsTwo(string id)
    {
        Write("accept_one.py", Passing("R012"));

        var run = Run("-Python", Python!, "R012", id);

        Assert.True(run.Code == 2, run.Output);
        Assert.DoesNotContain("ok works", run.Output);
    }

    [ScriptFact]
    public void NoIdIsTwo() => Assert.Equal(2, Run("-Python", Python!).Code);

    [ScriptFact]
    public void ASkippedTestIsFour()
    {
        Write("accept_skip.py",
            Script("R012", "from _accept import Skip\n\n\ndef absent():\n    raise Skip('not here')\n\n\nrun(absent)\n"));

        var run = Run("-Python", Python!, "R012");

        Assert.True(run.Code == 4, run.Output);
        Assert.Contains("accept_skip.py", run.Output);
    }

    [ScriptTheory]
    [InlineData("def never_run():\n    assert False\n")]
    [InlineData("run()\n")]
    public void AFileThatRunsNoTestIsFour(string body)
    {
        Write("accept_empty.py", Script("R012", body));

        var run = Run("-Python", Python!, "R012");

        Assert.True(run.Code == 4, run.Output);
    }

    [ScriptFact]
    public void AFileThatNamesNoRequirementIsFour()
    {
        Write("accept_one.py", Passing("R012"));
        Write("accept_unnamed.py", "REQUIREMENTS = [\"R012\"]\n");

        var run = Run("-Python", Python!, "R012");

        Assert.True(run.Code == 4, run.Output);
        Assert.Contains("accept_unnamed.py", run.Output);
    }

    [ScriptFact]
    public void APythonThatDoesNotStartIsFour()
    {
        Write("accept_one.py", Passing("R012"));

        var run = Run("-Python", Path.Combine(_root, "no-python.exe"), "R012");

        Assert.True(run.Code == 4, run.Output);
    }

    [ScriptFact]
    public void ListNamesTheTestsAndRunsNone()
    {
        Write("accept_red.py", Script("R012", "raise SystemExit(1)\n"));
        Write("SomeTests.cs", CSharp("R013"));

        var run = Run("-List", "-Python", Python!, "R012", "R013");

        Assert.True(run.Code == 0, run.Output);
        Assert.Contains("accept_red.py", run.Output);
        Assert.Contains("Sample.SomeTests.Holds", run.Output);
    }

    [ScriptFact]
    public void ListNamesTheClassAroundTheTestNotANestedOneAboveIt()
    {
        Write("FigureTests.cs", CSharpClass("FigureTests",
            "    public sealed class Fixture { }\n\n" + CSharpTest("R012", "    ")));

        var run = Run("-List", "-Python", Python!, "R012");

        Assert.True(run.Code == 0, run.Output);
        Assert.Contains("Sample.FigureTests.Holds", run.Output);
        Assert.DoesNotContain("Fixture", run.Output);
    }

    [ScriptFact]
    public void ListNamesTheNestedClassThatHoldsTheTest()
    {
        Write("OuterTests.cs", CSharpClass("OuterTests",
            "    public sealed class Inner\n    {\n" + CSharpTest("R012", "        ") + "    }\n"));

        var run = Run("-List", "-Python", Python!, "R012");

        Assert.True(run.Code == 0, run.Output);
        Assert.Contains("Sample.Inner.Holds", run.Output);
    }

    [ScriptFact]
    public void BesideARunningSuiteCSharpTestsAreThree()
    {
        // This test host is the running suite, so the script has to give up at once and start nothing.
        Write("SomeTests.cs", CSharp("R012"));

        var run = Run("-WaitMinutes", "0", "-Python", Python!, "R012");

        Assert.True(run.Code == 3, run.Output);
        Assert.Contains("testhost", run.Output);
    }

    // ---- helpers ----

    private static readonly string? Python = FindPython();

    // Python tests go where the script looks for them; a C# file goes into dream.Tests/Acceptance.
    private string Place(string name)
    {
        var folder = name.EndsWith(".cs", StringComparison.Ordinal)
            ? Path.Combine(_root, "dream.Tests", "Acceptance")
            : Path.Combine(_root, "tools", "ui-assets", "tests", "acceptance");
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private void Write(string name, string text)
    {
        var helper = Place("_accept.py");
        if (!File.Exists(helper))
            File.Copy(Repo("tools", "ui-assets", "tests", "acceptance", "_accept.py"), helper);
        File.WriteAllText(Place(name), text);
    }

    private static string Script(string id, string body) => $"from _accept import run\n\nREQUIREMENTS = (\"{id}\",)\n\n\n{body}";

    private static string Passing(params string[] ids) =>
        "from _accept import run\n\nREQUIREMENTS = (" + string.Join("", ids.Select(id => $"\"{id}\", ")) + ")\n\n\n"
        + "def works():\n    pass\n\n\nrun(works)\n";

    // Built from pieces on one line each: the runner reads this very file, and must not take it for a test.
    private static string CSharp(string id) => CSharpClass("SomeTests", CSharpTest(id, "    "));

    private static string CSharpClass(string name, string body) =>
        "namespace Sample;\n\npublic sealed class " + name + "\n{\n" + body + "}\n";

    private static string CSharpTest(string id, string indent) =>
        indent + "[" + "AcceptanceFact(\"" + id + "\")]\n" + indent + "public void Holds() { }\n";

    private (int Code, string Output) Run(params string[] arguments)
    {
        var psi = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in (string[])
                 ["-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Repo("tools", "dev", "acceptance.ps1"), "-Root", _root])
            psi.ArgumentList.Add(argument);
        foreach (var argument in arguments) psi.ArgumentList.Add(argument);

        using var process = Process.Start(psi)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("acceptance.ps1 did not end within 2 minutes");
        }

        return (process.ExitCode, output.Result + errors.Result);
    }

    private static string Repo(params string[] parts)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "dream.Tests", "dream.Tests.csproj")))
            folder = folder.Parent;
        Assert.NotNull(folder);
        return Path.Combine([folder!.FullName, .. parts]);
    }

    // The first real python.exe on PATH; the Store's placeholder in WindowsApps starts nothing.
    private static string? FindPython() =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
        .Where(folder => folder.Length > 0 && !folder.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase))
        .Select(folder => Path.Combine(folder.Trim('"'), "python.exe"))
        .FirstOrDefault(File.Exists);

    private static string? ScriptSkip() =>
        !OperatingSystem.IsWindows() ? "tools/dev/acceptance.ps1 needs Windows PowerShell"
        : Python is null ? "no python.exe on PATH"
        : null;

    private sealed class ScriptFactAttribute : FactAttribute
    {
        public ScriptFactAttribute() => Skip = ScriptSkip();
    }

    private sealed class ScriptTheoryAttribute : TheoryAttribute
    {
        public ScriptTheoryAttribute() => Skip = ScriptSkip();
    }
}
