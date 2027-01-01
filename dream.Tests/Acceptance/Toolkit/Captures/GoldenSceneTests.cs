using System.Text.Json;
using Xunit;
using Dream.Client.Scenes;

namespace Dream.Tests.Acceptance.Toolkit.Captures;

/// <summary>
/// The golden scenes of a geared figure, found by what they do, not by their names. Each scene's look is the
/// user's to judge: record it with <c>tools/golden/run.ps1 -Scene &lt;name&gt; -Update</c> and look at the
/// pictures in <c>tools/golden/baselines/&lt;name&gt;</c>.
/// </summary>
[Collection(CaptureConsole.Name)]
public sealed class GoldenSceneTests
{
    private sealed record Scene(string Name, string[] Steps, SceneContent Content);

    /// <summary>Look at the picture of a geared figure standing in daylight.</summary>
    [AcceptanceFact("R251")]
    public Task R251_AGoldenSceneShowsAGearedFigureAtRestByDay() => AssertScene(SceneTime.Day, moving: false);

    /// <summary>Look at the picture of a geared figure standing at night.</summary>
    [AcceptanceFact("R252")]
    public Task R252_AGoldenSceneShowsAGearedFigureAtRestByNight() => AssertScene(SceneTime.Night, moving: false);

    /// <summary>Look at the picture of a geared figure in mid stride in daylight.</summary>
    [AcceptanceFact("R253")]
    public Task R253_AGoldenSceneShowsAGearedFigureInMotionByDay() => AssertScene(SceneTime.Day, moving: true);

    /// <summary>Look at the picture of a geared figure in mid stride at night.</summary>
    [AcceptanceFact("R254")]
    public Task R254_AGoldenSceneShowsAGearedFigureInMotionByNight() => AssertScene(SceneTime.Night, moving: true);

    private static async Task AssertScene(SceneTime time, bool moving)
    {
        List<Scene> scenes = Scenes();
        Assert.NotEmpty(scenes);
        List<Scene> matching = scenes
            .Where(s => s.Content.Geared && s.Content.Time == time && (moving ? s.Content.Moving : s.Content.Resting))
            .ToList();
        Assert.True(
            matching.Count > 0,
            $"no golden scene wears gear {(moving ? "in motion" : "at rest")} by {time}; scenes: " +
            string.Join("; ", scenes.Select(s => $"{s.Name} {s.Content}")));

        List<string> problems = [];
        foreach (Scene scene in matching)
        {
            if (await Problem(scene) is not { } problem)
            {
                return;
            }

            problems.Add($"{scene.Name}: {problem}");
        }

        Assert.Fail(string.Join("; ", problems));
    }

    // Why the capture would not show what the scene says, or null.
    private static async Task<string?> Problem(Scene scene)
    {
        HudCaptureScript script = HudCaptureScript.Parse("captures-out", string.Join(',', scene.Steps))!;
        string[] dropped = scene.Steps.Select(s => s.ToLowerInvariant()).Except(script.Steps).ToArray();
        if (dropped.Length > 0)
        {
            return $"the capture drops the steps {string.Join(' ', dropped)}";
        }

        await using CaptureScene capture = await CaptureScene.OpenAsync();
        foreach (string step in scene.Steps.Where(s => s.StartsWith("wear:", StringComparison.OrdinalIgnoreCase)))
        {
            StepRun run = capture.Run(step);
            if (run.Error is not null)
            {
                return run.Describe(step);
            }
        }

        return capture.Preview.HasGear ? null : "its wear steps show no gear";
    }

    private static List<Scene> Scenes()
    {
        string folder = Path.Combine(RepositoryRoot(), "tools", "golden", "scenes");
        List<Scene> scenes = [];
        foreach (string path in Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(path));
            string[] steps = json.RootElement.GetProperty("script").GetString()!
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string? timeOfDay = json.RootElement.TryGetProperty("timeOfDay", out JsonElement value) ? value.GetString() : null;
            scenes.Add(new Scene(Path.GetFileNameWithoutExtension(path), steps, CaptureMeasures.Classify(timeOfDay, steps)));
        }

        return scenes;
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (Directory.Exists(Path.Combine(at.FullName, "tools", "golden", "scenes")))
            {
                return at.FullName;
            }
        }

        throw new InvalidOperationException($"no repository with tools/golden/scenes above {AppContext.BaseDirectory}");
    }
}
