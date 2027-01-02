using System.Diagnostics;
using System.Text.RegularExpressions;
using Dream.Client.Scenes;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// The parser of a capture script, and the part of capture.ps1 that judges the wear:, act: and crowd: steps. Windows
// PowerShell runs gear-steps.ps1 only; capture.ps1 is read as text, since running it would open the game's window.
public sealed class HudCaptureScriptTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoDirectory_MeansOff(string? directory)
    {
        Assert.Null(HudCaptureScript.Parse(directory, "play"));
    }

    [Fact]
    public void Steps_AreParsedInOrder_CaseInsensitive_AndUnknownOnesDropped()
    {
        HudCaptureScript? script = HudCaptureScript.Parse("out", "Play, inventory,bogus,,admin,settings");

        Assert.NotNull(script);
        Assert.Equal(["play", "inventory", "admin", "settings"], script!.Steps);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    public void NoUsableSteps_DefaultsToPlay(string? steps)
    {
        Assert.Equal(["play"], HudCaptureScript.Parse("out", steps)!.Steps);
    }

    [Fact]
    public void Steps_AreCapped()
    {
        string many = string.Join(',', Enumerable.Repeat("play", 100));

        Assert.Equal(HudCaptureScript.MaxSteps, HudCaptureScript.Parse("out", many)!.Steps.Count);
    }

    [Fact]
    public void FilePath_NumbersAndNamesEachStep()
    {
        HudCaptureScript script = HudCaptureScript.Parse("shots", "play,inventory")!;

        Assert.Equal(Path.Combine("shots", "01-play.png"), script.FilePath(0));
        Assert.Equal(Path.Combine("shots", "02-inventory.png"), script.FilePath(1));
    }

    [Fact]
    public void KeySnapStep_SurvivesAScript_AndNamesItsPng()
    {
        HudCaptureScript script = HudCaptureScript.Parse("shots", "play,keysnap:a:90,status")!;

        Assert.Equal(["play", "keysnap:a:90", "status"], script.Steps);
        // Colons are illegal in Windows filenames, so the step name is rewritten for the png.
        Assert.Equal(Path.Combine("shots", "02-keysnap-a-90.png"), script.FilePath(1));
    }

    // The four failures are a timeout, no PNG, a dev step error and a gear step failure: none, each alone, every
    // pair, and the dev error forgiven by -AllowDevErrors.
    [Theory]
    [InlineData(false, 1, 0, false, 0, 0)]
    [InlineData(true, 1, 0, false, 0, 1)]
    [InlineData(false, 0, 0, false, 0, 1)]
    [InlineData(false, 1, 1, false, 0, 3)]
    [InlineData(false, 1, 0, false, 1, 4)]
    [InlineData(true, 0, 0, false, 0, 1)]
    [InlineData(true, 1, 1, false, 0, 1)]
    [InlineData(true, 1, 0, false, 1, 1)]
    [InlineData(false, 0, 1, false, 0, 1)]
    [InlineData(false, 0, 0, false, 1, 1)]
    [InlineData(false, 1, 1, false, 1, 3)]
    [InlineData(false, 1, 1, true, 0, 0)]
    [InlineData(false, 1, 1, true, 1, 4)]
    [InlineData(false, 1, 0, true, 1, 4)]
    [InlineData(false, 3, 2, false, 5, 3)]
    public void ExitCode_FollowsTheOrderOfTheFailures(bool timedOut, int pngs, int devFailed, bool allowDevErrors, int gearFailed, int expected)
    {
        string call = $"Get-CaptureExitCode {Flag(timedOut)} {pngs} {devFailed} {Flag(allowDevErrors)} {gearFailed}";

        Assert.Equal([expected.ToString()], RunOnHelper(call));
    }

    private static readonly string[] LogLines =
    [
        "[hud-capture] wear set.plate light None",
        "[hud-capture] wear off light None",
        "[hud-capture] wear failed: unknown id made-up",
        "[hud-capture] act walk 700 ms",
        "[hud-capture] act failed: old figure",
        "[hud-capture] crowd 8",
        "[hud-capture] crowd failed: 9 is not 0 to 8",
        "[hud-capture] actorbox x=1 y=2 w=3 h=4 figure new",
        "[hud-capture] actorclip none: failed: nothing was drawn",
        "[hud-capture] dev /dev heal -> [dev] ok",
        "[hud-capture] step 3: wear failed: quoted",
        "chat: [hud-capture] crowd failed: quoted",
    ];

    [Fact]
    public void GearStepLines_AreThoseOfTheThreeSteps()
    {
        Assert.Equal(LogLines[..7], RunOnHelper("Get-GearStepLines $lines", LogLines));
    }

    [Fact]
    public void FailedGearLines_AreTheRefusalsOfTheThreeSteps()
    {
        Assert.Equal([LogLines[2], LogLines[4], LogLines[6]], RunOnHelper("Get-FailedGearLines $lines", LogLines));
    }

    [Fact]
    public void NoLines_GiveNoLinesAndNoFailure()
    {
        Assert.Equal(["0", "0"], RunOnHelper("@(Get-GearStepLines @()).Count; @(Get-FailedGearLines @()).Count"));
    }

    [Fact]
    public void CaptureScript_LoadsTheHelperAndPrintsThePartOfTheGearSteps()
    {
        string text = CaptureText();

        Assert.Matches(@"(?m)^\. \(Join-Path \$PSScriptRoot 'gear-steps\.ps1'\)", text);
        Assert.Contains("--- gear steps ---", text, StringComparison.Ordinal);
        Assert.Contains("Get-GearStepLines", text, StringComparison.Ordinal);
        Assert.Contains("Get-FailedGearLines", text, StringComparison.Ordinal);
    }

    [Fact]
    public void CaptureScript_TakesItsExitCodeAfterTheRunFromTheHelperAlone()
    {
        string text = CaptureText();
        int afterRun = text.IndexOf("$pngs = @(", StringComparison.Ordinal);
        Assert.True(afterRun > 0, "capture.ps1 no longer lists the PNGs after the run");
        string rest = text[afterRun..];

        string[] exits = [.. Regex.Matches(rest, @"(?m)(?:^|[{;])[ \t]*(exit\b[^\r\n}]*)").Select(m => m.Groups[1].Value.Trim())];

        Assert.Equal(["exit $code"], exits);
        Assert.Matches(@"(?m)^\$code = Get-CaptureExitCode \$timedOut \$pngs\.Count \$devFailed\.Count \$AllowDevErrors(\.IsPresent)? \$gearFailed\.Count\s*$", rest);
        Assert.Single(Regex.Matches(rest, @"\$code\s*="));
    }

    [Fact]
    public void CaptureScript_HelpNamesExitCode4()
    {
        string text = CaptureText();
        string help = text[..text.IndexOf("#>", StringComparison.Ordinal)];

        Assert.Matches(@"Exit codes:[\s\S]*\b4 [^.]*wear:[^.]*act:[^.]*crowd:", help);
    }

    private static string Flag(bool value) => value ? "$true" : "$false";

    private static string CaptureText() => File.ReadAllText(Path.Combine(ScriptsFolder(), "capture.ps1"));

    private static string ScriptsFolder()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "skills", "capturing-dream-screenshots", "scripts", "capture.ps1")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!, "skills", "capturing-dream-screenshots", "scripts");
    }

    // Dot-sources the helper in Windows PowerShell, as capture.ps1 does, and returns what `call` wrote, line by line.
    private static string[] RunOnHelper(string call, params string[] lines)
    {
        var psi = new ProcessStartInfo("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command",
            "$ErrorActionPreference='Stop'; . $env:GEAR_STEPS_PS1; $lines=@($env:GEAR_LINES -split \"`n\" | Where-Object { $_ }); " + call])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["GEAR_STEPS_PS1"] = Path.Combine(ScriptsFolder(), "gear-steps.ps1");
        psi.Environment["GEAR_LINES"] = string.Join('\n', lines);
        using Process process = Process.Start(psi)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, error.Result + output);
        return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }
}
