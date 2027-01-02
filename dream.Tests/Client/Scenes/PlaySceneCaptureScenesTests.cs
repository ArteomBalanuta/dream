using System.Text.Json;
using Dream.Client.Scenes;
using Dream.Tests.Acceptance.Figure;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// The capture drops a step it does not know, and everything after its limit, without a word: a golden scene
// would then compare a picture of something else. Every scene in the folder is held to its whole script.
public sealed class PlaySceneCaptureScenesTests
{
    [Fact]
    public void EveryGoldenScene_RunsItsWholeScript()
    {
        string[] scenes = Directory.GetFiles(
            Path.Combine(RigMeasure.RepositoryRoot(), "tools", "golden", "scenes"), "*.json");
        Assert.NotEmpty(scenes);

        foreach (string scene in scenes)
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(scene));
            string[] lost = Lost(json.RootElement.GetProperty("script").GetString()!);

            Assert.True(lost.Length == 0, $"{Path.GetFileName(scene)} loses: {string.Join(", ", lost)}");
        }
    }

    [Fact]
    public void AMisspeltStep_IsReported() =>
        Assert.Equal(["waer:set.plate"], Lost("play,waer:set.plate,snap"));

    [Fact]
    public void AStepBeyondTheLimit_IsReported()
    {
        string script = string.Join(',', Enumerable.Repeat("play", HudCaptureScript.MaxSteps).Append("snap"));

        Assert.Equal(["snap"], Lost(script));
    }

    // The steps of the script that the capture would not run.
    private static string[] Lost(string script)
    {
        string[] written = script.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        IReadOnlyList<string> run = HudCaptureScript.Parse("shots", script)!.Steps;
        List<string> lost = [];
        int next = 0;
        foreach (string step in written)
        {
            if (next < run.Count && run[next] == step.ToLowerInvariant())
            {
                next++;
            }
            else
            {
                lost.Add(step);
            }
        }

        return [.. lost];
    }
}
