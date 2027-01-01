using System.Security.Cryptography;
using Dream.Simulation.Content;
using Dream.Tests.Acceptance.NewSkills.Support.Files;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public sealed class R098_IconsComeFromTheGeneratorTests
{
    private const string Id = "R098";
    private const string Generator = "skill_icons.py";

    // Runs one generator module as a script, then calls what it offers without arguments, with a folder to write
    // into, or with a skill's key, and writes a hash of every picture it gets back. gen_hud itself is not run: it
    // takes over 200 s.
    private const string Driver = """
        import hashlib, importlib, inspect, pathlib, runpy, sys

        def pictures(value, label, found):
            if value is None:
                return
            if isinstance(value, dict):
                for key in sorted(value, key=repr):
                    pictures(value[key], f"{label}.{key}", found)
            elif isinstance(value, (list, tuple)):
                for index, item in enumerate(value):
                    pictures(item, f"{label}.{index}", found)
            elif isinstance(value, (bytes, bytearray)):
                found.append(f"{label} {hashlib.sha256(value).hexdigest()}")
            elif hasattr(value, "tobytes"):
                size = getattr(value, "shape", None) or getattr(value, "size", None)
                found.append(f"{label} {size} {hashlib.sha256(value.tobytes()).hexdigest()}")

        def main():
            folder, out, record = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]), pathlib.Path(sys.argv[3])
            sys.path.insert(0, str(folder))
            name = sys.argv[4]
            sys.argv = [str(folder / name)]
            try:
                runpy.run_path(str(folder / name), run_name="__main__")
            except SystemExit as stop:
                if stop.code:
                    raise
            module = importlib.import_module(name[:-3])
            keys = ["whirlwind", "leap-slam", "ground-slam", "dash-strike", "multishot", "falling-star", "frost-nova", "war-cry"]
            found = []
            for label, function in sorted(inspect.getmembers(module, inspect.isfunction)):
                if label.startswith("_") or function.__module__ != module.__name__:
                    continue
                needed = [p for p in inspect.signature(function).parameters.values()
                          if p.default is p.empty and p.kind in (p.POSITIONAL_ONLY, p.POSITIONAL_OR_KEYWORD)]
                if not needed:
                    calls = [()]
                elif len(needed) == 1 and any(word in needed[0].name for word in ("out", "root", "dir", "path")):
                    calls = [(out,)]
                elif len(needed) == 1:
                    calls = [(key,) for key in keys] + [("skill." + key,) for key in keys]
                else:
                    continue
                for arguments in calls:
                    try:
                        pictures(function(*arguments), f"{label}{arguments if arguments != (out,) else ''}", found)
                    except Exception as error:
                        print(f"{label}{arguments}: {error}")
            record.write_text("\n".join(found))

        if __name__ == "__main__":
            main()
        """;

    [NewSkillsAcceptanceFact(Id)]
    public void TheGeneratorOfTheIconsDrawsTheNewOnesTheSameEveryTime()
    {
        // A made-up generator that draws the same bytes twice is taken; one that draws chance is not.
        Assert.True(MadeUp("return bytearray(b'icon')") is { Count: > 0 } once && once.SequenceEqual(MadeUp("return bytearray(b'icon')")),
            $"{Id}: the measure refuses a generator that draws the same twice");
        Assert.False(MadeUp("import os; return bytearray(os.urandom(8))").SequenceEqual(MadeUp("import os; return bytearray(os.urandom(8))")),
            $"{Id}: the measure takes a generator that draws by chance");

        IconSheet sheet = new(Id);
        List<string> failures = [];
        List<(string Skill, Icon Icon)> icons = [];
        foreach (SkillDefinition row in Eight.Rows(Id))
        {
            if (sheet.Find(row.IconKey) is { } icon)
            {
                icons.Add((row.Key, icon));
            }
            else
            {
                failures.Add($"the sheets have no icon {row.IconKey}");
            }
        }

        failures.AddRange(sheet.Alike(icons));

        string tools = Path.Combine(RepoRoot.Find(), "tools", "ui-assets");
        if (!File.Exists(Path.Combine(tools, Generator)))
        {
            failures.Add($"tools/ui-assets has no {Generator}");
            Eight.NoneFails(Id, failures);
        }

        // The sheet's generator is what draws the existing icons, so it has to take the new ones from there.
        if (!File.ReadAllText(Path.Combine(tools, "gen_hud.py")).Contains("skill_icons", StringComparison.Ordinal))
        {
            failures.Add($"gen_hud.py, the generator of the existing icons, does not use {Generator}");
        }

        using GeneratorCopy copy = new(Id, Path.Combine("tools", "ui-assets"), Path.Combine("dream", "ui"));
        List<string> first = Draw(copy, "first", Generator);
        List<string> second = Draw(copy, "second", Generator);
        if (first.Count == 0)
        {
            failures.Add($"running {Generator} drew nothing that could be compared");
        }
        else if (!first.SequenceEqual(second))
        {
            failures.Add($"two runs of {Generator} gave different bytes: {string.Join(", ", first.Except(second).Take(5))}");
        }

        Eight.NoneFails(Id, failures);
    }

    private static List<string> MadeUp(string body)
    {
        using GeneratorCopy copy = new(Id);
        string folder = Directory.CreateDirectory(Path.Combine(copy.Root, "tools", "ui-assets")).FullName;
        File.WriteAllText(Path.Combine(folder, "made_up.py"), $"def icon():\n    {body}\n");
        return Draw(copy, "out", "made_up.py");
    }

    // The pictures the module hands back and the files of the copy it wrote or changed, each with its hash.
    private static List<string> Draw(GeneratorCopy copy, string run, string module)
    {
        Dictionary<string, string> before = Hashes(copy.Root);
        string output = copy.NewFolder(run);
        string record = Path.Combine(output, "..", run + ".txt");
        copy.Run(Driver, TimeSpan.FromSeconds(60), Path.Combine(copy.Root, "tools", "ui-assets"), output, record, module);
        List<string> drawn = [.. File.ReadAllLines(record)];
        drawn.AddRange(Hashes(output).Select(file => $"{file.Key} {file.Value}"));
        drawn.AddRange(Hashes(copy.Root).Where(file => !before.TryGetValue(file.Key, out string? hash) || hash != file.Value)
            .Select(file => $"{file.Key} {file.Value}"));
        drawn.Sort(StringComparer.Ordinal);
        return drawn;
    }

    private static Dictionary<string, string> Hashes(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
        .ToDictionary(file => Path.GetRelativePath(folder, file), file => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))));
}
