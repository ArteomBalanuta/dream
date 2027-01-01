using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

public sealed class R148_AreasShareOnlyTheContractsTests(ITestOutputHelper output)
{
    // The four areas, by folder: effects, ground, buildings and screen. This reading is the test's own.
    // LookContracts and PlayScene belong to none of them, which is what lets them join the areas.
    private static readonly (string Area, string[] Folders)[] Areas =
    [
        ("effects", ["Rendering/Effects/"]),
        ("ground", ["Rendering/Ground/"]),
        ("buildings", ["Rendering/Props/"]),
        ("screen", ["Rendering/Ui/", "Rendering/Hud/", "Client/Menu/", "Client/Hover/"])
    ];

    // The uses of another area at the base 7257adee, allowed as they are although they do not go through
    // LookContracts: the scatter is placed around houses and props, and ground and buildings are one piece of work.
    // A pair that goes away is fine; take it out of the list.
    private static readonly string[] AtTheBase =
    [
        "Rendering/Ground/GroundScatterIndex.cs -> PropIndex",
        "Rendering/Ground/GroundScatterIndex.cs -> PropPlacement",
        "Rendering/Ground/GroundScatterIndex.cs -> StaticGround",
        "Rendering/Ground/GroundScatterLayout.cs -> PropCatalog",
        "Rendering/Ground/GroundScatterLayout.cs -> PropFootprint",
        "Rendering/Ground/GroundScatterLayout.cs -> PropLayout",
        "Rendering/Ground/GroundScatterLayout.cs -> PropPlacement",
        "Rendering/Ground/GroundScatterLayout.cs -> StaticGround",
        "Rendering/Ground/GroundScatterRenderer.cs -> PropIndex",
        // The other way round: the prop renderer owns and draws the scatter.
        "Rendering/Props/PropRenderer.cs -> GroundScatterRenderer"
    ];

    [WorldLookFact("R148")]
    public void NoAreaUsesATypeOfAnotherBeyondTheUsesOfTheBase()
    {
        IReadOnlyList<SourceFile> game = SourceFile.Game();
        foreach ((string area, string[] folders) in Areas)
        {
            Assert.True(game.Any(file => folders.Any(f => file.Path.StartsWith(f, StringComparison.Ordinal))), $"R148: looked for the sources of {area}, found none");
        }

        List<string> uses = Uses(game);
        foreach (string gone in AtTheBase.Except(uses))
        {
            output.WriteLine($"R148: no longer there, take it out of the list: {gone}");
        }

        string[] added = [.. uses.Except(AtTheBase)];
        Assert.True(added.Length == 0, $"R148: looked for uses of another area beyond those of the base, found {added.Length}: {string.Join("; ", added)}");
    }

    [WorldLookFact("R148")]
    public void TheMeasureRefusesANewUseInEveryDirectionAndNothingElse()
    {
        static SourceFile Declares(string folder, string name) =>
            SourceFile.Of($"{folder}{name}.cs", $"namespace Dream.{folder.TrimEnd('/').Replace('/', '.')}; public sealed class {name} {{ }}");

        foreach ((string from, string[] fromFolders) in Areas)
        {
            foreach ((string to, string[] toFolders) in Areas.Where(a => a.Area != from))
            {
                SourceFile there = Declares(toFolders[0], "Theirs");
                string space = "Dream." + toFolders[0].TrimEnd('/').Replace('/', '.');
                string path = fromFolders[0] + "Mine.cs";
                SourceFile byUsing = SourceFile.Of(path, $"using {space}; class Mine {{ Theirs? _it; }}");
                SourceFile byName = SourceFile.Of(path, $"class Mine {{ {space}.Theirs? _it; }}");
                SourceFile onlyTalk = SourceFile.Of(path, $"using {space}; class Mine {{ string A = \"Theirs\"; }} // Theirs");
                SourceFile ownMember = SourceFile.Of(path, "class Mine { void Theirs() { } }");

                Assert.True(Uses([there, byUsing]).SequenceEqual([$"{path} -> Theirs"]), $"R148: {from} -> {to} by using was not seen");
                Assert.True(Uses([there, byName]).SequenceEqual([$"{path} -> Theirs"]), $"R148: {from} -> {to} by full name was not seen");
                Assert.Empty(Uses([there, onlyTalk]));
                Assert.Empty(Uses([there, ownMember]));
            }
        }

        SourceFile contract = Declares("Rendering/LookContracts/", "Shared");
        SourceFile scene = SourceFile.Of("Client/Scenes/PlayScene.cs", "using Dream.Rendering.Ground; class PlayScene { Theirs? _it; }");
        SourceFile user = SourceFile.Of("Rendering/Effects/Mine.cs", "using Dream.Rendering.LookContracts; class Mine { Shared? _it; }");
        Assert.Empty(Uses([contract, Declares("Rendering/Ground/", "Theirs"), scene, user]));
    }

    // "file -> type" for every type that a file of one area names and only another area declares. A type of another
    // namespace can only be named after a using of it, or with the end of the namespace before it.
    private static List<string> Uses(IReadOnlyList<SourceFile> files)
    {
        static string? AreaOf(string path) =>
            Areas.FirstOrDefault(a => a.Folders.Any(f => path.StartsWith(f, StringComparison.Ordinal))).Area;

        List<(string Area, string Space, string Name)> declared =
        [
            .. files.Where(file => AreaOf(file.Path) != null).SelectMany(file =>
            {
                string space = Regex.Match(file.Code, @"\bnamespace\s+([\w.]+)").Groups[1].Value;
                return Regex.Matches(file.Code, @"\b(?:class|struct|interface|enum|record(?:\s+(?:class|struct))?)\s+([A-Z]\w*)|\bdelegate\s+[\w<>\[\],?]+\s+([A-Z]\w*)")
                    .Select(m => (AreaOf(file.Path)!, space, m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
            })
        ];

        List<string> uses = [];
        foreach (SourceFile file in files)
        {
            if (AreaOf(file.Path) is not { } area)
            {
                continue;
            }

            foreach ((string other, string space, string name) in declared)
            {
                if (other == area || declared.Any(d => d.Area == area && d.Name == name))
                {
                    continue;
                }

                string last = space[(space.LastIndexOf('.') + 1)..];
                bool imported = Regex.IsMatch(file.Code, $@"\busing\s+{Regex.Escape(space)}\s*;")
                    && Regex.IsMatch(file.Code, $@"(?<![\w.]){name}\b");
                if (imported || Regex.IsMatch(file.Code, $@"\b{last}\.{name}\b"))
                {
                    uses.Add($"{file.Path} -> {name}");
                }
            }
        }

        return [.. uses.Distinct().Order(StringComparer.Ordinal)];
    }
}
