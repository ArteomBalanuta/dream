using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Acceptance.WorldLook.Files;

public partial class R124_NothingUnusedShipsInUiTests(ITestOutputHelper output)
{
    private static readonly string[] Sheets = ["dream/ui/hud/hud.json", "dream/ui/window/window.json"];

    // The sheet art of the chat box as it shipped at the base. A requirement of its own (R121, chat uses the shipped art,
    // brought by slice S10) gives it a use, so it is not moved out before that. Written out name by name, so that a new
    // chat sprite nothing names is still found; the list can shrink once the chat box draws them.
    private static readonly string[] Reserved =
    [
        "chat.bracket", "chat.btn.hover", "chat.btn.normal", "chat.btn.pressed", "chat.field.main", "chat.field.whisper",
        "chat.input.frame", "chat.post.left", "chat.post.right", "chat.postbar", "chat.rail", "chat.rock",
        "chat.scroll.down.hover", "chat.scroll.down.normal", "chat.scroll.down.pressed", "chat.scroll.thumb",
        "chat.scroll.track", "chat.scroll.up.hover", "chat.scroll.up.normal", "chat.scroll.up.pressed"
    ];

    [WorldLookFact("R124")]
    public void Every_Sprite_And_File_Of_The_Ui_Is_Named_By_Code_Or_Data_That_Ships()
    {
        List<string> sources = Repository.Files("dream");
        Names names = Names.Of(sources
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal)
                || (file.StartsWith("dream/config/", StringComparison.Ordinal) && file.EndsWith(".json", StringComparison.Ordinal)))
            .Select(file => Repository.Code(Repository.Read(file))));
        List<string> sprites = [.. Sheets.SelectMany(SpriteNames)];
        // .gitattributes tells git how to store the art; it is not art.
        List<string> files = [.. sources.Where(file => file.StartsWith("dream/ui/", StringComparison.Ordinal)
            && !file.EndsWith("/.gitattributes", StringComparison.Ordinal)).Select(file => file["dream/ui/".Length..])];
        Assert.True(sprites.Count > 0 && files.Count > 0 && names.Count > 0,
            $"R124: looked for sprites, files and names in code, found {sprites.Count}, {files.Count} and {names.Count}");

        List<string> unusedSprites = UnusedSprites(sprites, names);
        string waiting = string.Join(' ', Reserved.Where(sprite => sprites.Contains(sprite) && !names.Holds(sprite)));
        output.WriteLine($"Not counted, still unused until the chat box draws them: {waiting}");
        List<string> unusedFiles = Unused(files, names, file => ImageOf(Repository.Read("dream/ui/" + file)));

        Assert.True(unusedSprites.Count == 0 && unusedFiles.Count == 0,
            $"R124: looked for a use of every sprite of the HUD and window sheets and of every file of dream/ui; "
            + $"measured {unusedSprites.Count} sprites that nothing names ({string.Join(' ', unusedSprites)}) and "
            + $"{unusedFiles.Count} files that nothing loads ({string.Join(' ', unusedFiles)}); not counted, waiting for the chat box: {waiting}");
    }

    [WorldLookFact("R124")]
    public void The_Measure_Accepts_A_Ui_In_Which_All_Is_Used_And_Refuses_A_Leftover()
    {
        Names names = Names.Of([Repository.Code(
            """
            const string Page = "hud/hud.json";
            const string Art = "hud/hud.png";
            string icon = "item." + kind;
            string digit = $"dmg.{value}";
            string state = button + ".hover";
            const string Button = "btn.close";
            // "hud.left.over" is only remembered here
            """)]);
        Assert.All(new[] { "item.tool.torch", "dmg.7", "btn.close", "btn.close.hover" }, sprite => Assert.True(names.Holds(sprite), sprite));
        Assert.False(names.Holds("hud.left.over"));
        Assert.Equal(["chat.new"], UnusedSprites(["chat.rail", "chat.new", "btn.close"], names));
        Assert.Empty(Unused(["hud/hud.json", "hud/hud.png"], names, _ => null));
        Assert.Equal(["hud/old.png", "hud/old.json"], Unused(["hud/hud.png", "hud/old.png", "hud/old.json"], names, _ => null));
    }

    private static List<string> UnusedSprites(IEnumerable<string> sprites, Names names) =>
        [.. sprites.Where(sprite => !Reserved.Contains(sprite) && !names.Holds(sprite))];

    private static IEnumerable<string> SpriteNames(string sheet)
    {
        using JsonDocument document = JsonDocument.Parse(Repository.Read(sheet));
        return [.. document.RootElement.GetProperty("sprites").EnumerateObject().Select(sprite => sprite.Name)];
    }

    private static string? ImageOf(string manifest)
    {
        using JsonDocument document = JsonDocument.Parse(manifest);
        return document.RootElement.TryGetProperty("image", out JsonElement image) ? image.GetString() : null;
    }

    // A file is used when code names it; a manifest also when its picture is used, and a picture when a used manifest
    // names it as its own image. A variant a manifest only lists (a mask nothing reads) is not used by that.
    private static List<string> Unused(IReadOnlyList<string> files, Names names, Func<string, string?> imageOf)
    {
        HashSet<string> used = [.. files.Where(file => names.Holds(file)
            || (names.Holds(Path.GetFileName(file)) && names.Holds(Path.GetDirectoryName(file)!)))];
        foreach (string manifest in files.Where(file => file.EndsWith(".json", StringComparison.Ordinal)))
        {
            string picture = Path.ChangeExtension(manifest, ".png");
            if (used.Contains(picture))
            {
                used.Add(manifest);
            }

            if (used.Contains(manifest) && imageOf(manifest) is { } image)
            {
                used.Add(manifest[..(manifest.LastIndexOf('/') + 1)] + image);
            }
        }

        return [.. files.Where(file => !used.Contains(file))];
    }

    // The texts of code and data, and the names that are built from parts: "item." + kind, $"dmg.{n}", name + ".hover".
    private sealed partial class Names
    {
        private readonly HashSet<string> _whole = new(StringComparer.Ordinal);
        private readonly List<Regex> _built = [];

        public int Count => _whole.Count;

        public static Names Of(IEnumerable<string> sources)
        {
            Names names = new();
            foreach (Match match in sources.SelectMany(source => Text().Matches(source)))
            {
                string text = match.Groups["text"].Value;
                names._whole.Add(text);
                bool interpolated = match.Groups["dollar"].Success && text.Contains('{');
                bool prefix = match.Groups["plus"].Success && text.EndsWith('.');
                // Only a name that starts with a word and a dot, or any text would be a "name" of everything.
                if ((interpolated || prefix) && WordAndDot().IsMatch(text))
                {
                    IEnumerable<string> parts = Hole().Split(prefix ? text + "{}" : text).Select(Regex.Escape);
                    names._built.Add(new Regex("^" + string.Join("[a-z0-9_.]+", parts) + "$"));
                }
            }

            return names;
        }

        public bool Holds(string name) =>
            _whole.Contains(name)
            || _built.Any(pattern => pattern.IsMatch(name))
            || Enumerable.Range(1, Math.Max(0, name.Length - 1))
                .Any(i => name[i] == '.' && _whole.Contains(name[..i]) && _whole.Contains(name[i..]));

        [GeneratedRegex("""(?<dollar>\$)?@?"(?<text>(?:[^"\\\n]|\\.)*)"(?<plus>\s*\+)?""")]
        private static partial Regex Text();

        [GeneratedRegex(@"^[a-z0-9_]+\.")]
        private static partial Regex WordAndDot();

        [GeneratedRegex(@"\{[^{}]*\}")]
        private static partial Regex Hole();
    }
}
