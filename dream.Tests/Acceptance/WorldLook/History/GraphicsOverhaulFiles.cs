using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.History;

// The files that D-01 leaves to graphics-overhaul, and the two actor files of the hit reaction: none may name a type
// or a uniform of this system, except the types of LookContracts.
internal static partial class GraphicsOverhaulFiles
{
    // Types that `done` of a slice gives and the base does not have.
    private static readonly string[] TypesOfDone =
    [
        "SkyHour", "MistLook", "LookPicture", "LookShadows", "PostPicture", "PictureLook", "LookPassSupport", "FxCells",
        "FeelEventBridge", "HitReactions", "KickMotion", "SkillImpacts", "FxTargetMatter", "FxStainList", "FxGroundMarks",
        "LevelWatch", "LootWatch", "FeelAudio", "FeelEnemyVoice", "UiFade", "UiClock", "GroundPlaces", "ContactSpots",
        "UiFontBook", "TargetTracker", "UiLayers", "UiButtonArt",
    ];

    // The base of the slices of this system.
    private const string Base = "7257adee";

    private static readonly Lazy<IReadOnlyList<string>> Names = new(ReadNames);

    // actorSurface.glsl is not there at the base: graphics-overhaul has yet to write it.
    private const string NotYetThere = "dream/shaders/actorSurface.glsl";

    private static readonly string[] Required =
    [
        "dream/shaders/enemyFragment.glsl",
        "dream/Rendering/Actors/PlayerPoseLayers.cs",
        "dream/Rendering/Actors/EnemyDeathLinger.cs",
    ];

    private const string Players = "dream/animations/players";

    // Null, or the files and the names of this system they hold.
    public static string? Fault(IReadOnlyList<SourceFile> files, IReadOnlyList<string> names)
    {
        string[] faults = (
            from file in files
            from name in names
            where Regex.IsMatch(file.Text, $@"\b{Regex.Escape(name)}\b")
            select $"{file.Path} names {name}").ToArray();
        return files.Count == 0 ? "no file to look at" : faults.Length == 0 ? null : string.Join("; ", faults);
    }

    public static void Check(string id)
    {
        SourceFile good = new("dream/Rendering/Actors/PlayerPoseLayers.cs", "DayLook day; ContactShades shades;");
        SourceFile bad = new("dream/shaders/enemyFragment.glsl", "uniform float uVeil; // MistLook");
        Assert.True(Fault([good], ["MistLook", "uVeil"]) == null, $"{id}: the measure refuses a file that names only contracts");
        Assert.True(Fault([bad], ["MistLook"]) != null, $"{id}: the measure accepts a type of this system");
        Assert.True(Fault([bad], ["uVeil"]) != null, $"{id}: the measure accepts a uniform of this system");
        Assert.True(Fault([], ["uVeil"]) != null, $"{id}: the measure accepts an empty list of files");

        IReadOnlyList<string> names = GitReader.Require(id, Names);
        List<string> missing = Required.Where(path => !File.Exists(Full(path))).ToList();
        string players = Full(Players);
        string[] models = Directory.Exists(players) ? Directory.GetFiles(players, "*", SearchOption.AllDirectories) : [];
        if (models.Length == 0)
        {
            missing.Add(Players);
        }

        Assert.True(missing.Count == 0, $"{id}: looked for the files left to graphics-overhaul, measured that these are missing: {string.Join(", ", missing)}");

        // Latin1 keeps every byte of a model, and the names are ASCII.
        List<SourceFile> files = Required.Append(NotYetThere).Select(Full).Where(File.Exists).Concat(models)
            .Select(path => new SourceFile(
                System.IO.Path.GetRelativePath(GitReader.Root, path).Replace('\\', '/'),
                File.ReadAllText(path, Encoding.Latin1)))
            .ToList();
        string? fault = Fault(files, names);

        // Origin of the list of files: decision D-01.
        Assert.True(fault == null, $"{id}: looked for no type or uniform of this system outside LookContracts in {files.Count} files left to graphics-overhaul, measured: {fault}");
    }

    private static string Full(string path) => System.IO.Path.Combine(GitReader.Root, path);

    // The types of `done`, the types added since the base in this system's folders, and the uniforms added to its shaders.
    private static IReadOnlyList<string> ReadNames()
    {
        HashSet<string> baseTypes = Types(GitReader.FilesAt(Base, "dream/*.cs")).ToHashSet();
        IEnumerable<SourceFile> own = new[] { "Sky", "Post", "Mist", "Effects" }
            .Select(folder => Full($"dream/Rendering/{folder}"))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Select(path => new SourceFile(path, File.ReadAllText(path)));

        HashSet<string> baseUniforms = Uniforms(GitReader.FilesAt(Base, "dream/shaders")).ToHashSet();
        IEnumerable<SourceFile> ownShaders = Directory.GetFiles(Full("dream/shaders"), "*.glsl")
            .Where(path => OwnShader().IsMatch(System.IO.Path.GetFileName(path)))
            .Select(path => new SourceFile(path, File.ReadAllText(path)));

        return TypesOfDone
            .Concat(Types(own).Where(name => !baseTypes.Contains(name)))
            .Concat(Uniforms(ownShaders).Where(name => !baseUniforms.Contains(name)))
            .Distinct()
            .ToList();
    }

    private static IEnumerable<string> Types(IEnumerable<SourceFile> files) =>
        files.SelectMany(file => TypeDeclaration().Matches(file.Text)).Select(match => match.Groups[1].Value);

    private static IEnumerable<string> Uniforms(IEnumerable<SourceFile> files) =>
        files.SelectMany(file => UniformDeclaration().Matches(file.Text)).Select(match => match.Groups[1].Value);

    // The shaders D-01 gives this system.
    [GeneratedRegex(@"^(sky|clouds|boundary|warMist|post|fx|pointLights|lighting|fireShadows|surface|cube)")]
    private static partial Regex OwnShader();

    [GeneratedRegex(@"^[^/\n]*\b(?:class|struct|record|enum|interface)\s+(?:(?:class|struct)\s+)?([A-Z]\w+)", RegexOptions.Multiline)]
    private static partial Regex TypeDeclaration();

    [GeneratedRegex(@"^\s*(?:layout\s*\([^)]*\)\s*)?uniform\s+(?:(?:lowp|mediump|highp)\s+)?\w+\s+(\w+)", RegexOptions.Multiline)]
    private static partial Regex UniformDeclaration();
}
