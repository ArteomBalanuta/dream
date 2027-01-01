using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Dream.Rendering.Actors;
using Dream.Rendering.Models;
using Dream.Simulation.Content;
using Dream.Tests.Acceptance.WorldLook.Places;
using SharpGLTF.Schema2;
using Xunit;

namespace Dream.Tests.Rendering.Models;

// Which draws of a model carry the light of a figure. GL cannot open in a test, so the uploads are pinned in the
// source; the mean paint is computed without a graphics context and checked against the shipped files.
public sealed class AnimatedModelFigureLightTests
{
    private const string Write = "SetVector3(\"uFigureLight\"";

    [Fact]
    public void TheMeanPaintOfEveryShippedFigureIsThatOfItsFile()
    {
        List<string> paths =
        [
            PlayerModelAssetDefinition.ModelPath,
            NpcAssetDefinition.VendorModelPath,
            NpcAssetDefinition.SmithModelPath,
            NpcAssetDefinition.WardenModelPath,
            .. ContentCatalog.Shipped.Enemies.Select(e => EnemyVisualCatalog.Resolve(e.VisualKey).ModelPath),
        ];

        foreach (string path in paths.Distinct())
        {
            Vector3 expected = ModelFile.MeanColour(ModelFile.Load(path));
            OpenTK.Mathematics.Vector3 mean = AnimatedModel.MeanPaint(AnimatedModelData.Load(path));

            Assert.True(
                Vector3.Distance(expected, new Vector3(mean.X, mean.Y, mean.Z)) <= 0.002f,
                $"{Path.GetFileName(path)}: {mean} for {expected}");
        }
    }

    [Fact]
    public void APrimitiveWithoutAMaterialCountsAsWhite()
    {
        ModelRoot model = ModelRoot.CreateModel();
        Mesh mesh = model.CreateMesh("bare");
        float[] corners = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f];
        Accessor positions = model.CreateAccessor();
        positions.SetVertexData(
            model.UseBufferView(MemoryMarshal.AsBytes<float>(corners).ToArray()), 0, 3, DimensionType.VEC3, EncodingType.FLOAT, false);
        Accessor indices = model.CreateAccessor();
        indices.SetIndexData(
            model.UseBufferView(MemoryMarshal.AsBytes<int>(new[] { 0, 1, 2 }).ToArray()), 0, 3, IndexEncodingType.UNSIGNED_INT);
        MeshPrimitive primitive = mesh.CreatePrimitive();
        primitive.SetVertexAccessor("POSITION", positions);
        primitive.SetIndexAccessor(indices);
        primitive.DrawPrimitiveType = PrimitiveType.TRIANGLES;
        model.UseScene(0).CreateNode("bare").Mesh = mesh;
        string path = Path.Combine(Path.GetTempPath(), $"dream-bare-{Guid.NewGuid():N}.glb");
        try
        {
            model.SaveGLB(path);

            OpenTK.Mathematics.Vector3 mean = AnimatedModel.MeanPaint(AnimatedModelData.Load(path));

            Assert.Equal(OpenTK.Mathematics.Vector3.One, mean);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheMeanPaintIsWorkedOutAtTheUploadOnlyAndOnlyForAModelWithClips()
    {
        string model = Model();

        // The declaration and one call.
        Assert.Equal(2, Regex.Matches(model, @"\bMeanPaint\(").Count);
        Assert.Matches(
            @"if \(data\.Skeleton\.Clips\.Count > 0\)\s*\{\s*_meanPaint = MeanPaint\(data\);\s*\}",
            Body(model, "public AnimatedModel(AnimatedModelData data)"));
    }

    [Fact]
    public void BeginRenderSetsNoLight()
    {
        string begin = Body(Model(), "public void BeginRender(");

        Assert.Contains("_figureLight = Vector3.Zero;", begin, StringComparison.Ordinal);
        Assert.Contains("shader." + Write + ", _figureLight);", begin, StringComparison.Ordinal);
        Assert.True(
            begin.IndexOf("shader.Use();", StringComparison.Ordinal) < begin.IndexOf(Write, StringComparison.Ordinal),
            "the light is written before the program is bound");
    }

    [Fact]
    public void TheDrawOfAnInstanceSetsTheLightByThePaintItWasGivenElseTheMeanPaint()
    {
        string draw = Body(Model(), "public void RenderPrepared(\n        Shader shader,\n        AnimatedModelInstance instance,");

        Assert.Matches(
            @"if \(GetsFigureLight && !_depthOnly && _renderView != Matrix4\.Identity\)\s*\{\s*" +
            @"_figureLight = FigureLight\.For\(\(FigurePaint \?\? _meanPaint\) \* Vector3\.ComponentMax\(Vector3\.One \+ FigureTint, Vector3\.Zero\)\);\s*" +
            @"shader\.SetVector3\(""uFigureLight"", _figureLight\);\s*\}",
            draw);
        Assert.True(
            draw.IndexOf(Write, StringComparison.Ordinal) < draw.IndexOf("RenderPose(", StringComparison.Ordinal),
            "the light is set after the draw");
    }

    // All players share one uploaded model, so each renderer sets the paint anew for every player it draws.
    [Fact]
    public void BothPlayerRenderersSetTheDressedPaintBeforeTheFirstDraw()
    {
        const string Set = "FigurePaint = ";
        string sources = Path.Combine(RepoRoot(), "dream");
        string[] setters =
        [
            .. Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories)
                .SelectMany(file => Enumerable.Repeat(Path.GetFileName(file), Regex.Matches(File.ReadAllText(file), Set).Count))
                .Order(StringComparer.Ordinal),
        ];
        Assert.Equal(["LocalPlayerRenderer.cs", "RemotePlayerRenderer.cs"], setters);

        string local = Read("dream", "Rendering", "Actors", "LocalPlayerRenderer.cs");
        Assert.True(
            local.IndexOf(Set, StringComparison.Ordinal) < local.IndexOf("if (silhouette)", StringComparison.Ordinal),
            "the local player's paint is set after the silhouette is drawn");

        string remote = Read("dream", "Rendering", "Actors", "RemotePlayerRenderer.cs");
        int set = remote.IndexOf(Set, StringComparison.Ordinal);
        Assert.InRange(
            set,
            remote.IndexOf("remotePlayer.Equipment;", StringComparison.Ordinal),
            remote.IndexOf("model.BeginRender(", StringComparison.Ordinal));
    }

    [Fact]
    public void AMaskedPartIsDrawnWithTheSameLight()
    {
        Assert.Contains("program." + Write + ", _figureLight);", Body(Model(), "private void BindProgram("), StringComparison.Ordinal);
    }

    // BeginRender, the draw of an instance and the switch to the MASK program are all: the rest pose, the instanced
    // draws and the depth pass write nothing, and EndRender leaves the light to the items held and worn, which are
    // drawn right after their body with its program.
    [Fact]
    public void NothingElseWritesTheLight()
    {
        string model = Model();

        Assert.Equal(3, Regex.Matches(model, "\"uFigureLight\"").Count);
        foreach (string signature in new[]
                 {
                     "public void RenderPrepared(\n        Shader shader,\n        Matrix4 modelMatrix,",
                     "public void RenderPreparedInstanced(\n        Shader shader,\n        IReadOnlyList<Matrix4>",
                     "public void RenderPreparedInstanced(\n        Shader shader,\n        Matrix4[]",
                     "public void BeginDepthRender(",
                     "public void EndRender()",
                 })
        {
            string body = Body(model, signature);
            Assert.DoesNotContain("uFigureLight", body, StringComparison.Ordinal);
            Assert.DoesNotContain("_figureLight", body, StringComparison.Ordinal);
        }
    }

    // The terrain program shares dreamPointLights, so nobody else may give it a value. ActorPass, which draws the new
    // figure with the same program, only takes away what the last model left.
    [Fact]
    public void NoOtherFileWritesTheLight()
    {
        string sources = Path.Combine(RepoRoot(), "dream");
        string[] writers =
        [
            .. Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories)
                .Where(file => File.ReadAllText(file).Contains("uFigureLight", StringComparison.Ordinal))
                .Select(file => Path.GetFileName(file))
                .Order(StringComparer.Ordinal),
        ];

        Assert.Equal(["ActorPass.cs", "AnimatedModel.cs"], writers);
        string pass = Read("dream", "Rendering", "Outfit", "ActorPass.cs");
        Assert.Single(Regex.Matches(pass, "uFigureLight"));
        Assert.Contains("program." + Write + ", Vector3.Zero);", Body(pass, "internal void Begin("), StringComparison.Ordinal);
    }

    // A villager's pale paint turns flat white under the light, and villagers stand out without it. Their draws keep the
    // zero BeginRender wrote; players and enemies are drawn with the switch as it starts, on.
    [Fact]
    public void AVillagerGetsNoLightAndPlayersAndEnemiesStillDo()
    {
        Assert.Contains("public bool GetsFigureLight { get; set; } = true;", Model(), StringComparison.Ordinal);

        string villagers = Read("dream", "Rendering", "Actors", "NpcModelRenderer.cs");
        int off = villagers.IndexOf("model.GetsFigureLight = false;", StringComparison.Ordinal);
        Assert.True(off >= 0, "the villagers' renderer does not turn the light off");
        Assert.True(off < villagers.IndexOf("model.RenderPrepared(", StringComparison.Ordinal), "the light is turned off after the draw");

        string sources = Path.Combine(RepoRoot(), "dream");
        string[] switchers =
        [
            .. Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories)
                .Where(file => File.ReadAllText(file).Contains("GetsFigureLight", StringComparison.Ordinal))
                .Select(file => Path.GetFileName(file))
                .Order(StringComparer.Ordinal),
        ];
        Assert.Equal(["AnimatedModel.cs", "NpcModelRenderer.cs"], switchers);
    }

    [Fact]
    public void TheEnemysOwnTintReachesTheLightAndThatOfHoverOrHitDoesNot()
    {
        string renderer = Read("dream", "Rendering", "Actors", "EnemyRenderer.cs");

        Assert.Matches(
            @"model\.FigureTint = visual\.TintOffset;\s*model\.RenderPrepared\(shader, instance, ",
            renderer);
        Assert.Matches(
            @"model\.FigureTint = dying\.Last\.TintOffset;\s*model\.RenderPrepared\(shader, dying\.Instance, ",
            renderer);
        // Living, dying and the reset: none of them takes the highlighted tint.
        Assert.Equal(3, Regex.Matches(renderer, @"FigureTint = ").Count);
        string reset = Body(renderer, "private void ResetTint()");
        int cleared = reset.IndexOf("_tintModel.FigureTint = Vector3.Zero;", StringComparison.Ordinal);
        Assert.True(cleared >= 0 && cleared < reset.IndexOf("return;", StringComparison.Ordinal),
            "ResetTint returns before it clears the figure's tint");
    }

    private static string Model() => Read("dream", "Rendering", "Models", "AnimatedModel.cs");

    // The source without its comments, with Unix line ends.
    private static string Read(params string[] parts)
    {
        string source = File.ReadAllText(Path.Combine([RepoRoot(), .. parts])).Replace("\r\n", "\n");
        return Regex.Replace(source, @"//[^\n]*|/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }

    // From the signature to the brace that closes the member.
    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"not found: {signature}");
        int end = source.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start, $"no end of: {signature}");
        return source[start..end];
    }

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "dream", "dream.csproj")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
