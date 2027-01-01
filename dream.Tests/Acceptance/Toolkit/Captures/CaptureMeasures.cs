using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Dream.Simulation.Inventory;

namespace Dream.Tests.Acceptance.Toolkit.Captures;

internal enum SceneTime { Other, Day, Night }

/// <summary>What a golden scene shows when its picture is taken, read from its time of day and steps.</summary>
internal sealed record SceneContent(SceneTime Time, bool Geared, bool Moving, bool Resting);

/// <summary>The judgements of the capture tests. All take text or plain data, so each has its own examples.</summary>
internal static partial class CaptureMeasures
{
    /// <summary>
    /// The last <c>tod:</c> step wins over the scene's <c>timeOfDay</c>. "noon" and "night" are the two names the
    /// shipped scenes use; an hour counts as day from 8 to 16 and as night from 21 to 4, clear of dawn and dusk.
    /// Moving is a gait moment or a picture taken with a movement key held. Resting is neither that nor an action.
    /// <c>case_of</c> in tools/ui-assets/tests/acceptance/toolkit/accept_build_guards.py reads a scene by the same rules.
    /// </summary>
    public static SceneContent Classify(string? timeOfDay, IReadOnlyList<string> steps)
    {
        SceneTime time = timeOfDay switch { "noon" => SceneTime.Day, "night" => SceneTime.Night, _ => SceneTime.Other };
        bool geared = false, moving = false, acting = false;
        foreach (string step in steps.Select(s => s.Trim().ToLowerInvariant()))
        {
            string[] parts = step.Split(':');
            string value = parts.Length > 1 ? parts[1] : string.Empty;
            if (parts[0] == "tod" && double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out double hour))
            {
                time = hour is >= 8 and <= 16 ? SceneTime.Day : hour is >= 21 or <= 4 ? SceneTime.Night : SceneTime.Other;
            }

            geared |= parts[0] == "wear" && value.Length > 0;
            moving |= parts[0] == "act" && value is "walk" or "run" or "sprint" or "runattack";
            moving |= parts[0] == "keysnap" && value.Split('+').Any(key => key is "w" or "a" or "s" or "d");
            acting |= parts[0] == "act" && value is "attack" or "runattack" or "skill";
        }

        return new SceneContent(time, geared, moving, !moving && !acting);
    }

    /// <summary>True when the capture said which unknown name it met, in its log or in what it threw.</summary>
    public static bool Names(string log, string? error, string unknown) =>
        log.Contains(unknown, StringComparison.OrdinalIgnoreCase)
        || (error?.Contains(unknown, StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>The inventory as text, so that any change of a slot, the gold or the quickbar shows.</summary>
    public static string Fingerprint(PlayerInventorySnapshot inventory) => JsonSerializer.Serialize(inventory);

    /// <summary>The remote players drawn beside the local one: any is a second figure.</summary>
    public static bool ShowsOnlyTheLocalPlayer(int remoteFigures) => remoteFigures == 0;

    /// <summary>The last <c>actorbox</c> line of a log: the box, or null with the reason when it says "none".</summary>
    public static ((int X0, int Y0, int X1, int Y1)? Box, string Line) ActorBox(string log)
    {
        string? line = log.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Contains("[hud-capture] actorbox "));
        Assert.True(line is not null, $"the capture logged no actorbox line; it logged: {log}");
        Match box = BoxPattern().Match(line);
        return box.Success
            ? ((Number(box, 1), Number(box, 2), Number(box, 3), Number(box, 4)), line)
            : (null, line);
    }

    private static int Number(Match match, int group) => int.Parse(match.Groups[group].Value);

    [GeneratedRegex(@"actorbox (\d+),(\d+),(\d+),(\d+)")]
    private static partial Regex BoxPattern();
}
