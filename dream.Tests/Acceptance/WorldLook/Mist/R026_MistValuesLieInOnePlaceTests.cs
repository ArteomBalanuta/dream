using System.Text.RegularExpressions;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

// Read from the sources: the two values the done texts name (MistLook.Veil, MistLook.EdgeLoudness) are declared in one
// file of dream/Rendering/Mist (decision D-15), and no mist shader keeps a constant of its own for either.
public sealed partial class R026_MistValuesLieInOnePlaceTests
{
    [WorldLookFact("R026")]
    public void One_File_Holds_The_Values_Of_Both_Mists()
    {
        Dictionary<string, string> one = new()
        {
            ["MistLook.cs"] = "public static float Veil(DayLook day) => 1f;\npublic const float EdgeLoudness = 0.5f;",
            ["warMist.glsl"] = "uniform float uVeil;\nconst float ClearRadius = 3.75;",
        };
        Dictionary<string, string> two = new()
        {
            ["WarLook.cs"] = "public const float Veil = 1f;",
            ["EdgeLook.cs"] = "public const float EdgeLoudness = 0.5f;",
        };
        Dictionary<string, string> shader = new(one) { ["warMist.glsl"] = "const float DayVeil = 0.3;" };
        Assert.True(Fault(one) == null, $"R026: the measure refuses one file with both values: {Fault(one)}");
        Assert.False(Fault(two) == null, "R026: the measure accepts two files");
        Assert.False(Fault(shader) == null, "R026: the measure accepts a constant in a shader");

        string root = Path.Combine(RepoRoot.Find(), "dream");
        string[] code = Directory.GetFiles(Path.Combine(root, "Rendering", "Mist"), "*.cs");
        string[] shaders = [.. Directory.GetFiles(Path.Combine(root, "shaders"), "*.glsl")
            .Where(path => Path.GetFileName(path).Contains("mist", StringComparison.OrdinalIgnoreCase)
                || Path.GetFileName(path).StartsWith("boundary", StringComparison.Ordinal))];
        Assert.True(code.Length > 0 && shaders.Length > 0, $"R026: looked for the mists' code and shaders; found {code.Length} and {shaders.Length} files");

        string? fault = Fault(code.Concat(shaders).ToDictionary(path => Path.GetFileName(path), File.ReadAllText));
        Assert.True(fault == null, $"R026: looked for one place for the values of both mists; {fault}");
    }

    // What keeps these files from holding both values in one place, or null.
    private static string? Fault(Dictionary<string, string> files)
    {
        (string File, string Name)[] declared = [.. from file in files
            where file.Key.EndsWith(".cs", StringComparison.Ordinal)
            from Match match in Declaration().Matches(file.Value)
            let name = match.Groups[1].Value
            where name.Contains("Veil", StringComparison.Ordinal) || name.Contains("EdgeLoudness", StringComparison.Ordinal)
            select (file.Key, name)];
        string[] holders = [.. declared.Select(d => d.File).Distinct()];
        if (!declared.Any(d => d.Name.Contains("Veil", StringComparison.Ordinal))
            || !declared.Any(d => d.Name.Contains("EdgeLoudness", StringComparison.Ordinal)))
        {
            return $"found declared: {(declared.Length == 0 ? "neither Veil nor EdgeLoudness" : string.Join(", ", declared.Select(d => d.Name)))}";
        }

        if (holders.Length != 1)
        {
            return $"found them spread over {string.Join(" and ", holders)}";
        }

        string[] constants = [.. from file in files
            where file.Key.EndsWith(".glsl", StringComparison.Ordinal)
            from Match match in ShaderConstant().Matches(file.Value)
            select $"{match.Groups[1].Value} in {file.Key}"];
        return constants.Length == 0 ? null : $"found shader constants {string.Join(", ", constants)}";
    }

    // A number or function of a type, by a name that starts with a capital: locals and parameters do not.
    [GeneratedRegex(@"\b(?:float|double|Vector\d)\s+([A-Z]\w*)")]
    private static partial Regex Declaration();

    [GeneratedRegex(@"\bconst\s+\w+\s+(\w*(?:Veil|Loudness)\w*)")]
    private static partial Regex ShaderConstant();
}
