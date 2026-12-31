using System.Collections;
using System.Text.RegularExpressions;
using Dream.Rendering.Core;
using Dream.Tests.Support;
using Dream.Tests.Integration;
using OpenTK.Graphics.OpenGL4;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// R129: OpenGL 3.3 core is enough. Every program compiles in a core context and no shader asks for more. A driver may
// still let a later feature through under "#version 330", which only a 3.3 machine would show.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R129_ShadersNeedOnlyOpenGl33Tests
{
    private static readonly Regex Version = new(@"^\s*#\s*version\s+(\d+)(?:\s+(\w+))?", RegexOptions.Multiline);
    private static readonly Regex Extension = new(@"^\s*#\s*extension\b.*", RegexOptions.Multiline);

    // What a source asks for beyond 3.3 core; empty when nothing.
    internal static IReadOnlyList<string> Beyond33(string name, string source)
    {
        string text = source.TrimStart('\uFEFF');
        List<string> faults = [];
        foreach (Match match in Version.Matches(text))
        {
            if (int.Parse(match.Groups[1].Value) > 330 || match.Groups[2].Value is not ("" or "core"))
            {
                faults.Add($"{name}: {match.Value.Trim()}");
            }
        }

        faults.AddRange(Extension.Matches(text).Select(match => $"{name}: {match.Value.Trim()}"));
        return faults;
    }

    // Null when the program compiles and links.
    private static string? CompileFault(string vertex, string fragment, string? define)
    {
        try
        {
            object?[] arguments = define == null ? [vertex, fragment] : [vertex, fragment, define];
            ((IDisposable)new Late("R129").Make(typeof(Shader), arguments)).Dispose();
            return null;
        }
        catch (Exception exception)
        {
            return exception.Message;
        }
    }

    [WorldLookFact("R129")]
    public void Every_Shipped_Shader_Compiles_In_A_Core_Context_And_Asks_For_No_More()
    {
        string directory = Path.Combine(RepoRoot.Find(), "dream", "shaders");
        string[] files = Directory.GetFiles(directory);
        Assert.True(files.Length > 0, $"R129: looked for shaders in {directory}; found none");
        List<string> faults = [.. files.SelectMany(file => Beyond33(Path.GetFileName(file), File.ReadAllText(file)))];

        // The table of the game's programs, read by name as its owner may change it.
        object? table = typeof(RepoRoot).Assembly.GetType("Dream.Tests.Rendering.Core.ShaderCompileTests")
            ?.GetField("Programs", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?.GetValue(null);
        Assert.True(table is IEnumerable, "R129: looked for the table ShaderCompileTests.Programs; it is not there");
        Late late = new("R129");
        (string Name, string Vertex, string Fragment, string? Define)[] programs =
        [
            .. ((IEnumerable)table!).Cast<object>().Select(program => (
                (string)late.Get(program, "Name")!,
                (string)late.Get(program, "Vertex")!,
                (string)late.Get(program, "Fragment")!,
                (string?)late.Get(program, "Define")))
        ];
        foreach (string file in files.Where(file => Version.IsMatch(File.ReadAllText(file).TrimStart('\uFEFF'))).Select(f => Path.GetFileName(f)))
        {
            if (!programs.Any(p => p.Vertex == file || p.Fragment == file))
            {
                faults.Add($"{file}: is in no program of the table, so it was not compiled");
            }
        }

        HiddenGlContext.Run(() =>
        {
            AssertCoreContext();
            foreach ((string name, string vertex, string fragment, string? define) in programs)
            {
                if (CompileFault(Path.Combine(directory, vertex), Path.Combine(directory, fragment), define) is { } fault)
                {
                    faults.Add($"{name}: {fault}");
                }
            }
        });

        Assert.True(faults.Count == 0, $"R129: looked for every shader compiling under 3.3 core; {string.Join("; ", faults)}");
    }

    [WorldLookFact("R129")]
    public void The_Measure_Refuses_A_Later_Version_An_Extension_And_A_Broken_Program()
    {
        Assert.Empty(Beyond33("good", "#version 330 core\nvoid main() {}\n"));
        Assert.NotEmpty(Beyond33("late", "#version 430 core\nvoid main() {}\n"));
        Assert.NotEmpty(Beyond33("compatibility", "#version 330 compatibility\n"));
        Assert.NotEmpty(Beyond33("extension", "#version 330 core\n#extension GL_ARB_compute_shader : enable\n"));

        string directory = Path.Combine(Path.GetTempPath(), "dream-world-look-r129-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string vertex = Path.Combine(directory, "a.vert");
            string fragment = Path.Combine(directory, "a.frag");
            File.WriteAllText(vertex, "#version 330 core\nvoid main() { gl_Position = vec4(0.0); }\n");
            File.WriteAllText(fragment, "#version 330 core\nbuffer Data { float values[]; };\nvoid main() {}\n");
            HiddenGlContext.Run(() => Assert.NotNull(CompileFault(vertex, fragment, null)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void AssertCoreContext()
    {
        int mask = GL.GetInteger((GetPName)All.ContextProfileMask);
        Assert.True(
            (mask & (int)All.ContextCoreProfileBit) != 0,
            $"R129: looked for a core context; the context's profile mask is {mask}");
    }
}
