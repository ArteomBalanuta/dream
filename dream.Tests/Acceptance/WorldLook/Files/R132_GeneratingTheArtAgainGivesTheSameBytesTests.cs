using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Files;

// Runs the generators in a temporary copy without their shipped output and compares what they write with the shipped
// files: those are the first run, this is the second. A generator that takes less than 10 s runs once more.
//
// Three are too slow for this folder (about 200 s and more each) and are not run here; R140 checks their output. From the
// repository root, on a clean tree, after which `git status` has to show no change under dream/:
//   python tools/ui-assets/gen_hud.py
//   python tools/ui-assets/gen_window.py
//   python -c "import sys, pathlib; sys.path.insert(0, 'tools/audio'); import sfx_wolf; sfx_wolf.build(pathlib.Path('dream/audio'))"
[Collection(Tool.LongRuns)]
public class R132_GeneratingTheArtAgainGivesTheSameBytesTests
{
    private const string Sounds = "dream/audio/sfx/";

    // What sfx_wolf, which is not run, writes.
    private const string WolfSounds = Sounds + "wolf_";

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(300);

    // Calls the build of a sound module, which has no command line of its own.
    private const string BuildSounds =
        "import importlib, pathlib, sys; sys.path.insert(0, 'tools/audio'); "
        + "importlib.import_module(sys.argv[1]).build(pathlib.Path('dream/audio'))";

    // gen_props takes minutes in one process (277 s on a loaded machine), so it runs in parts with its own --only.
    private const int PropParts = 3;

    private const string ListProps =
        "import sys; sys.path.insert(0, 'tools/ui-assets'); import gen_props; print(*gen_props.PROPS)";

    private sealed record Generator(string Name, string Output, string[] Command);

    [WorldLookFact("R132")]
    public void Every_Generator_Writes_The_Shipped_Bytes_Again()
    {
        List<string> scripts = Repository.Files("tools/ui-assets", "tools/audio");
        using Scratch scratch = new();
        ToolRun listed = Tool.Run(scratch, Repository.Root, TimeSpan.FromSeconds(60), Tool.Python, "-B", "-c", ListProps);
        string[] props = listed.Output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Assert.True(listed.Passed && props.Length >= PropParts, $"R132: looked for the props gen_props builds: {listed.Tail()}");
        List<Generator> generators = Generators(scripts, props);
        List<string> outputs = [.. generators.Select(generator => generator.Output).Distinct()];
        List<string> shipped = [.. Repository.Files("dream")
            .Where(file => outputs.Any(output => file.StartsWith(output, StringComparison.Ordinal))
                && !file.StartsWith(WolfSounds, StringComparison.Ordinal))];
        Assert.True(generators.Count >= 10 && outputs.All(output => shipped.Any(file => file.StartsWith(output, StringComparison.Ordinal))),
            $"R132: looked for the generators and their shipped files, found {generators.Count} generators and {shipped.Count} files");

        // Without the shipped output, so a generator that writes nothing is seen.
        Func<string, bool> inputs = file => !outputs.Any(output => file.StartsWith(output, StringComparison.Ordinal));
        string first = Path.Combine(scratch.Folder, "first");
        ArtCopy.Make(first, inputs);
        ToolRun[] runs = RunAll(scratch, first, generators);
        List<string> problems = [.. Failures(generators, runs)];
        problems.AddRange(Differences(Read(Repository.Root, shipped), Written(first, outputs)));

        List<Generator> quick = [.. generators.Where((_, i) => runs[i].Passed && runs[i].Elapsed < TimeSpan.FromSeconds(10))];
        string second = Path.Combine(scratch.Folder, "second");
        ArtCopy.Make(second, inputs);
        problems.AddRange(Failures(quick, RunAll(scratch, second, quick)));
        Dictionary<string, byte[]> again = Written(second, outputs);
        problems.AddRange(Differences(Written(first, outputs).Where(file => again.ContainsKey(file.Key)).ToDictionary(), again)
            .Select(problem => "in a second run " + problem));

        Assert.True(problems.Count == 0,
            $"R132: looked for the shipped bytes from each generator; measured {problems.Count} problems after "
            + $"{string.Join(", ", generators.Select((g, i) => $"{g.Name} {runs[i].Elapsed.TotalSeconds:0} s"))}: "
            + string.Join("; ", problems.Take(20)));
    }

    [WorldLookFact("R132")]
    public void The_Measure_Refuses_A_Changed_A_Missing_And_An_Extra_File()
    {
        Dictionary<string, byte[]> shipped = new() { ["a.png"] = [1, 2, 3], ["b.wav"] = [4] };
        Assert.Empty(Differences(shipped, new() { ["a.png"] = [1, 2, 3], ["b.wav"] = [4] }));
        Assert.Single(Differences(shipped, new() { ["a.png"] = [1, 2, 9], ["b.wav"] = [4] }));
        Assert.Single(Differences(shipped, new() { ["a.png"] = [1, 2, 3] }));
        Assert.Single(Differences(shipped, new() { ["a.png"] = [1, 2, 3], ["b.wav"] = [4], ["c.glb"] = [5] }));
    }

    // Slowest first, as measured at the base; one a slice adds comes after them.
    private static List<Generator> Generators(IReadOnlyList<string> scripts, string[] props)
    {
        static Generator Script(string name, string output) =>
            new(name, output, [Tool.Python, "-B", $"tools/ui-assets/{name}.py"]);

        List<Generator> generators =
        [
            .. Enumerable.Range(0, PropParts).Select(part => new Generator(
                $"gen_props part {part + 1}", "dream/animations/props/",
                [
                    Tool.Python, "-B", "tools/ui-assets/gen_props.py",
                    "--only", string.Join(',', props.Where((_, i) => i % PropParts == part))
                ])),
            // Writes the terrain tiles and copies them to where the game loads them.
            Script("regen_terrain", "dream/animations/library/forge/"),
            Script("gen_ground_flora", "dream/animations/ground/"),
            Script("gen_ground_stone", "dream/animations/ground/"),
            Script("gen_ground_decals", "dream/animations/ground/"),
            Script("gen_drops", "dream/animations/drops/"),
            Script("gen_particles", "dream/ui/particles/")
        ];
        generators.AddRange(scripts.Select(Path.GetFileNameWithoutExtension)
            .Where(name => name == "gen_sfx" || (name!.StartsWith("sfx_", StringComparison.Ordinal) && name != "sfx_wolf"))
            .Select(name => new Generator(name!, Sounds, [Tool.Python, "-B", "-c", BuildSounds, name!])));
        return generators;
    }

    // At most four at a time, started in the order given.
    private static ToolRun[] RunAll(Scratch scratch, string copy, IReadOnlyList<Generator> generators)
    {
        ToolRun[] runs = new ToolRun[generators.Count];
        using SemaphoreSlim free = new(4);
        List<Task> running = [];
        for (int i = 0; i < generators.Count; i++)
        {
            free.Wait();
            int index = i;
            running.Add(Task.Factory.StartNew(() =>
            {
                try
                {
                    runs[index] = Tool.Run(scratch, copy, Deadline, generators[index].Command);
                }
                finally
                {
                    free.Release();
                }
            }, TaskCreationOptions.LongRunning));
        }

        Task.WaitAll([.. running]);
        return runs;
    }

    private static IEnumerable<string> Failures(IReadOnlyList<Generator> generators, ToolRun[] runs) =>
        generators.Select((generator, i) => runs[i].Passed
                ? ""
                : $"{generator.Name} {(runs[i].TimedOut ? "did not end" : $"ended with {runs[i].ExitCode}")}: {runs[i].Tail(300)}")
            .Where(problem => problem.Length > 0);

    private static Dictionary<string, byte[]> Read(string root, IEnumerable<string> files) =>
        files.ToDictionary(file => file, file => File.ReadAllBytes(Path.Combine(root, file)));

    private static Dictionary<string, byte[]> Written(string copy, IEnumerable<string> outputs) =>
        Read(copy, outputs.Select(output => Path.Combine(copy, output))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(copy, file).Replace('\\', '/')));

    private static List<string> Differences(Dictionary<string, byte[]> expected, Dictionary<string, byte[]> measured) =>
        [.. expected.Keys.Union(measured.Keys).Order(StringComparer.Ordinal)
            .Select(file => !measured.TryGetValue(file, out byte[]? bytes) ? $"{file} was not written"
                : !expected.TryGetValue(file, out byte[]? shipped) ? $"{file} is not shipped"
                : bytes.AsSpan().SequenceEqual(shipped) ? "" : $"{file} differs")
            .Where(problem => problem.Length > 0)];
}
