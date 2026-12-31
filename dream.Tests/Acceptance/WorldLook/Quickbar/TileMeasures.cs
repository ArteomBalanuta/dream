using System.Globalization;
using System.Text.RegularExpressions;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

// What the quickbar tests measure, over plain data. A look is everything drawn on one tile in one frame, as text. Each
// measure gives null when the requirement is met, else what was looked for and what was measured.
internal static class TileMeasures
{
    // A press shows when a frame with the key down, or just after, looks unlike the tile at rest.
    public static string? Press(IReadOnlyList<string> rest, IReadOnlyList<string> pressed)
    {
        if (rest.Distinct().Count() != 1)
        {
            return $"looked for a tile that holds still at rest, to tell a press from it; measured {rest.Distinct().Count()} looks in {rest.Count} frames";
        }

        return pressed.Any(look => look != rest[0])
            ? null
            : $"looked for a frame unlike the resting tile while its key was down or just after; measured {pressed.Count} frames, all as at rest";
    }

    // A cooldown shows, and what it shows changes as the time left goes down.
    public static string? Cooldown(IReadOnlyList<string> rest, string early, string late)
    {
        if (rest.Contains(early) || rest.Contains(late))
        {
            return "looked for a cooling tile unlike the resting one; measured the resting look during the cooldown";
        }

        return early != late
            ? null
            : "looked for the tile to change with the time left; measured the same look half a second apart";
    }

    // Ready is told from both reasons a skill cannot be used.
    public static string? Ready(string ready, string cooling, string noMana)
    {
        if (ready == cooling)
        {
            return "looked for a ready tile unlike the cooling one; measured the same look";
        }

        return ready != noMana
            ? null
            : "looked for a ready tile unlike the one without mana; measured the same look";
    }

    public static string? NoMana(IReadOnlyList<string> rest, string noMana) => !rest.Contains(noMana)
        ? null
        : "looked for a tile without enough mana unlike the resting one; measured the resting look with mana 0";

    // The explanation is what hovering added to the screen: the name, what the skill does, its cost and its cooldown.
    // The words to know the description by are lenient, as a design may word it anew: three of them are enough.
    public static string? Explains(
        IReadOnlyList<string> added, string name, IReadOnlyList<string> descriptionWords, int manaCost, double cooldownSeconds)
    {
        string all = string.Concat(added).ToLowerInvariant();
        List<string> missing = [];
        if (!all.Contains(name.ToLowerInvariant(), StringComparison.Ordinal))
        {
            missing.Add($"the name \"{name}\"");
        }

        int words = descriptionWords.Count(word => all.Contains(word, StringComparison.Ordinal));
        if (words < Math.Min(3, descriptionWords.Count))
        {
            missing.Add($"what it does ({words} of the words {string.Join(", ", descriptionWords)})");
        }

        // Numbers are sought line by line, so that two lines never make one number.
        if (!added.Any(line => Regex.IsMatch(line, $@"(?<![\d.,]){manaCost}(?![\d.,])")))
        {
            missing.Add($"the cost {manaCost}");
        }

        string seconds = cooldownSeconds.ToString("0.#", CultureInfo.InvariantCulture).Replace(".", "[.,]");
        string rounded = Math.Ceiling(cooldownSeconds).ToString("0", CultureInfo.InvariantCulture);
        if (!added.Any(line => Regex.IsMatch(line, $@"(?<![\d.,])({seconds}0*(?![\d])|{rounded}\s*s)", RegexOptions.IgnoreCase)))
        {
            missing.Add($"the cooldown of {cooldownSeconds.ToString(CultureInfo.InvariantCulture)} s");
        }

        return missing.Count == 0
            ? null
            : $"looked for an explanation of the hovered skill; missing {string.Join(", ", missing)}; added words: [{string.Join(" | ", added)}]";
    }
}
