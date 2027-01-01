using System.Text.RegularExpressions;

namespace Dream.Tests.Acceptance.WorldLook.History;

// Something whose first landing can be looked for.
internal sealed record Sign(string Name, Func<IReadOnlyList<SourceFile>, bool> IsIn);

// The order in which signs first appear in the landings. Plain data in, a fault or null out.
internal static partial class Order
{
    // Every sign of first is in a landing, and no sign of then appears in an earlier one. Two things of one landing
    // are in order. With thenRequired every sign of then has to be there too. With nothing of first it is a fault.
    public static string? Fault(IReadOnlyList<Landing> landings, Sign[] first, Sign[] then, bool thenRequired = false)
    {
        List<string> faults = [];
        var early = first.Select(sign => (sign.Name, At: FirstLanding(landings, sign))).ToList();
        var late = then.Select(sign => (sign.Name, At: FirstLanding(landings, sign))).ToList();
        faults.AddRange(early.Where(sign => sign.At == null).Select(sign => $"{sign.Name} in no landing"));
        if (thenRequired)
        {
            faults.AddRange(late.Where(sign => sign.At == null).Select(sign => $"{sign.Name} in no landing"));
        }

        faults.AddRange(
            from before in early
            from after in late
            where before.At > after.At
            select $"{after.Name} in {Short(landings, after.At!.Value)}, before {before.Name} in {Short(landings, before.At!.Value)}");
        return faults.Count == 0 ? null : string.Join("; ", faults);
    }

    private static int? FirstLanding(IReadOnlyList<Landing> landings, Sign sign)
    {
        for (int index = 0; index < landings.Count; index++)
        {
            if (sign.IsIn(landings[index].Files))
            {
                return index;
            }
        }

        return null;
    }

    private static string Short(IReadOnlyList<Landing> landings, int index)
    {
        string sha = landings[index].Sha;
        return $"landing {index} ({sha[..Math.Min(8, sha.Length)]})";
    }

    // A use: a line of code in dream/, outside LookContracts, that matches. Comments, usings and the three empty
    // places of the contracts slice (S01) are not uses.
    public static Sign Use(string name, string pattern, params string[] exceptPaths)
    {
        Regex regex = new(pattern);
        return new Sign(name, files => files.Any(file =>
            file.Path.StartsWith("dream/", StringComparison.Ordinal)
            && file.Path.EndsWith(".cs", StringComparison.Ordinal)
            && !file.Path.StartsWith("dream/Rendering/LookContracts/", StringComparison.Ordinal)
            && !exceptPaths.Any(except => file.Path.Contains(except, StringComparison.Ordinal))
            && CodeLines(file.Text).Any(regex.IsMatch)));
    }

    private static IEnumerable<string> CodeLines(string text) =>
        from line in text.Split('\n')
        let code = TrailingComment().Replace(line.Trim(), string.Empty)
        where !code.StartsWith("//", StringComparison.Ordinal)
              && !code.StartsWith('*')
              && !code.StartsWith("/*", StringComparison.Ordinal)
              && !code.StartsWith("using ", StringComparison.Ordinal)
              && !PlaceOfS01().IsMatch(code)
        select code;

    [GeneratedRegex(@"\s//.*$")]
    private static partial Regex TrailingComment();

    [GeneratedRegex(@"^(private|public) (readonly )?(ScreenKick _screenKick = new\(\);|CombatFocus _combatFocus = CombatFocus\.None;|ContactShades ContactShades \{ get; \} = new\(\);)$")]
    private static partial Regex PlaceOfS01();
}
