using System.Text.Json;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Files;

public class R131_ArtComesFromScriptsWithNumpyAndPillowTests
{
    private const string ScriptFolder = "tools/ui-assets";

    // The pictures and models the slices touch: the folder of the shipped files, the kind, and the word by which a script
    // says that it writes there.
    private static readonly (string Folder, string Kind, string Word)[] Art =
    [
        ("dream/ui/hud/", ".png", "hud"),
        ("dream/ui/window/", ".png", "window"),
        ("dream/ui/particles/", ".png", "particles"),
        ("dream/animations/ground/decals/", ".glb", "decals"),
        ("dream/animations/ground/flora/", ".glb", "flora"),
        ("dream/animations/ground/stone/", ".glb", "stone"),
        ("dream/animations/props/", ".glb", "props"),
        ("dream/animations/drops/", ".glb", "drops"),
        ("dream/animations/library/forge/", ".png", "forge")
    ];

    // Reads each script's imports and texts with Python's own parser.
    private const string Parser =
        """
        import ast, json, pathlib, sys
        scripts = {}
        for path in sorted(pathlib.Path(sys.argv[1]).glob('*.py')):
            imports, texts = set(), set()
            for node in ast.walk(ast.parse(path.read_text(encoding='utf-8-sig'))):
                if isinstance(node, ast.Import):
                    imports.update(a.name for a in node.names)
                elif isinstance(node, ast.ImportFrom):
                    imports.update([node.module] if node.module else [a.name for a in node.names])
                elif isinstance(node, ast.Call) and getattr(node.func, 'attr', getattr(node.func, 'id', '')) in ('import_module', '__import__'):
                    imports.update(a.value for a in node.args[:1] if isinstance(a, ast.Constant))
                elif isinstance(node, ast.Constant) and isinstance(node.value, str):
                    texts.add(node.value)
            scripts[path.stem] = {'imports': sorted(imports), 'texts': sorted(texts)}
        print(json.dumps({'stdlib': sorted(sys.stdlib_module_names), 'scripts': scripts}))
        """;

    private sealed record Script(string[] Imports, string[] Texts);

    private sealed record Parsed(string[] Stdlib, Dictionary<string, Script> Scripts);

    [WorldLookFact("R131")]
    public void Every_Picture_And_Model_Is_Written_By_A_Script_That_Needs_Only_Numpy_And_Pillow()
    {
        using Scratch scratch = new();
        ToolRun run = Tool.Run(scratch, Repository.Root, TimeSpan.FromSeconds(60), Tool.Python, "-B", "-c", Parser, ScriptFolder);
        Assert.True(run.Passed, $"R131: looked for the imports of the scripts in {ScriptFolder}, the parser failed: {run.Tail()}");
        Parsed parsed = JsonSerializer.Deserialize<Parsed>(run.Output, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        List<string> shipped = [.. Repository.Files("dream/ui", "dream/animations")
            .Where(file => Art.Any(art => file.StartsWith(art.Folder, StringComparison.Ordinal) && file.EndsWith(art.Kind, StringComparison.Ordinal)))];
        string[] empty = [.. Art.Where(art => !shipped.Any(file => file.StartsWith(art.Folder, StringComparison.Ordinal))).Select(art => art.Folder)];
        Assert.True(parsed.Scripts.Count > 0 && empty.Length == 0,
            $"R131: looked for scripts and shipped art, found {parsed.Scripts.Count} scripts and nothing under {string.Join(' ', empty)}");

        List<string> problems = Problems(parsed, shipped);

        Assert.True(problems.Count == 0,
            $"R131: looked for a script that writes each shipped picture and model, with no import beyond numpy, Pillow and the "
            + $"standard library; measured {problems.Count} problems: {string.Join("; ", problems.Take(20))}");
    }

    [WorldLookFact("R131")]
    public void The_Measure_Refuses_A_Third_Package_And_A_File_No_Script_Writes()
    {
        Dictionary<string, Script> scripts = new()
        {
            ["gen_hud"] = new(["numpy", "PIL.Image", "json", "forge"], ["hud"]),
            ["forge"] = new(["math"], [])
        };
        Assert.Empty(Problems(new(["json", "math"], scripts), ["dream/ui/hud/hud.png"]));
        Assert.Single(Problems(new(["json", "math"], scripts), ["dream/ui/hud/painted.png"]));

        scripts["forge"] = new(["math", "scipy.ndimage"], []);
        Assert.Single(Problems(new(["json", "math"], scripts), ["dream/ui/hud/hud.png"]));
    }

    private static List<string> Problems(Parsed parsed, IEnumerable<string> shipped)
    {
        List<string> problems = [];
        foreach ((string name, Script script) in parsed.Scripts)
        {
            problems.AddRange(script.Imports.Select(module => module.Split('.')[0])
                .Where(module => module is not ("numpy" or "PIL") && !parsed.Stdlib.Contains(module) && !parsed.Scripts.ContainsKey(module))
                .Select(module => $"{name}.py imports {module}"));
        }

        // A script writes a file when it, or a script it imports, has both the file's name and its folder's word.
        List<HashSet<string>> writers = [.. parsed.Scripts.Keys.Select(name => TextsOf(parsed, name))];
        foreach (string file in shipped)
        {
            string word = Art.First(art => file.StartsWith(art.Folder, StringComparison.Ordinal)).Word;
            string stem = Path.GetFileName(file).Split('.')[0];
            if (!writers.Any(texts => texts.Contains(stem) && texts.Any(text => text.Contains(word, StringComparison.Ordinal))))
            {
                problems.Add($"no script writes {file}");
            }
        }

        return problems;
    }

    private static HashSet<string> TextsOf(Parsed parsed, string script)
    {
        HashSet<string> seen = [];
        HashSet<string> texts = [];
        Stack<string> open = new([script]);
        while (open.Count > 0)
        {
            string name = open.Pop();
            if (seen.Add(name) && parsed.Scripts.TryGetValue(name, out Script? found))
            {
                texts.UnionWith(found.Texts);
                foreach (string module in found.Imports)
                {
                    open.Push(module);
                }
            }
        }

        return texts;
    }
}
