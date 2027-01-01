using System.IO;
using System.Text.RegularExpressions;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Lighting;
using Dream.Rendering.Look;
using Dream.Rendering.Models;
using Dream.Rendering.Sky;
using Dream.Simulation.Content;
using Dream.Tests.Acceptance.WorldLook.Places;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Look;

// The light a figure gets by day: pure numbers, no graphics context. Every brightness is worked out under the noon of
// the sky with the share of the figure light set to 1, as the acceptance tests of R015 and R016 work it out.
public sealed class FigureLightTests
{
    // Share of a figure's own pixels brighter than .80 at noon, in percent, without the light and with it. Measured in
    // the picture of a real scene on open grass with the carried light off, so no test here asserts it.
    //   player 0 and 1.0        wolf 0 and 0.5          dire wolf, prowler, howler 0 and 0
    //   skeleton 6 and 18       warden 8 and 23         smith 14 and 21        vendor 3 and 31 to 32, by the pose
    // Decided on 2027-01-01: the vendor's 31 and the wolf's .5 are accepted as the bounds. A fade of the light by the
    // texel's own paint was tried at three settings, and none kept every pair of figure and ground at 1.21 or more
    // with the vendor at 24 or less.

    private static readonly Vector3 TowardCamera = IsometricView.FocusToCamera.Normalized();

    [Fact]
    public void NoPaintFromBlackToWhiteIsLeftAsBrightAsAGround()
    {
        float[] grounds = Grounds();
        for (int i = 0; i < 1000; i++)
        {
            AssertTellsFromEveryGround(new Vector3(i / 999f), grounds, $"grey {i}");
        }
    }

    [Fact]
    public void NoShippedFigureIsLeftAsBrightAsAGround()
    {
        float[] grounds = Grounds();
        foreach ((string who, Vector3 paint) in ShippedFigures())
        {
            AssertTellsFromEveryGround(paint, grounds, who);
        }
    }

    [Fact]
    public void TheTwoBoundsLieOutsideTheShippedGrounds()
    {
        float[] grounds = Grounds();

        Assert.True(FigureLight.DarkerThanEveryGround * Contrast.Bar <= grounds.Min(),
            $"a figure at {FigureLight.DarkerThanEveryGround} is not told from the darkest ground {grounds.Min()}");
        Assert.True(FigureLight.BrighterThanEveryGround >= Contrast.Bar * grounds.Max(),
            $"a figure at {FigureLight.BrighterThanEveryGround} is not told from the brightest ground {grounds.Max()}");
    }

    [Theory]
    [InlineData(0.20f, 0.20f, 0.20f)]
    [InlineData(0.45f, 0.20f, 0.12f)]
    [InlineData(0.12f, 0.25f, 0.45f)]
    public void APaintBetweenTheBoundsIsLiftedToTheUpperOne(float r, float g, float b)
    {
        Vector3 paint = new(r, g, b);
        float without = FigureLight.NoonBrightness(paint);
        Assert.InRange(without, FigureLight.DarkerThanEveryGround, FigureLight.BrighterThanEveryGround);

        float with = Contrast.Figure(Noon(1f), paint, TowardCamera);

        Assert.Equal(FigureLight.BrighterThanEveryGround, with, 4);
    }

    [Fact]
    public void TheLightHasTheHueOfTheDaysSky()
    {
        Vector3 light = FigureLight.For(new Vector3(0.2f));
        Vector3 sky = SkyModelKeyframes.DayAmbientSky;

        Assert.True(light.Y > 0f);
        Assert.Equal(sky.X / sky.Y, light.X / light.Y, 4);
        Assert.Equal(sky.Z / sky.Y, light.Z / light.Y, 4);
    }

    [Fact]
    public void APaintDarkerOrBrighterThanEveryGroundGetsNothing()
    {
        Assert.Equal(Vector3.Zero, FigureLight.For(Vector3.Zero));
        Assert.Equal(Vector3.Zero, FigureLight.For(Vector3.One));
        Assert.Equal(Vector3.Zero, FigureLight.For(new Vector3(0.05f)));
        Assert.Equal(Vector3.Zero, FigureLight.For(new Vector3(0.9f)));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void APaintThatIsNotFiniteGetsNothing(float bad)
    {
        Assert.Equal(Vector3.Zero, FigureLight.For(new Vector3(bad, 0.3f, 0.3f)));
        Assert.Equal(Vector3.Zero, FigureLight.For(new Vector3(0.3f, bad, 0.3f)));
        Assert.Equal(Vector3.Zero, FigureLight.For(new Vector3(0.3f, 0.3f, bad)));
    }

    [Fact]
    public void TheNoonBrightnessIsThatOfTheAcceptanceMeasureWithoutTheLight()
    {
        foreach (Vector3 paint in new[]
                 {
                     Vector3.Zero, Vector3.One, new Vector3(0.3f), new Vector3(0.6f, 0.2f, 0.1f), new Vector3(0.05f, 0.4f, 0.9f),
                 })
        {
            Assert.Equal(Contrast.Figure(Noon(0f), paint, TowardCamera), FigureLight.NoonBrightness(paint), 5);
        }
    }

    [Fact]
    public void AFaceLookingUpGetsTheWholeLightAndOneThatDoesNotLookUpTheFloorShare()
    {
        Assert.Equal(1f, FigureLight.FromAbove(Vector3.UnitY), 5);
        Assert.Equal(FigureLight.FloorShare, FigureLight.FromAbove(Vector3.UnitX), 5);
        Assert.Equal(FigureLight.FloorShare, FigureLight.FromAbove(Vector3.UnitZ), 5);
        Assert.Equal(FigureLight.FloorShare, FigureLight.FromAbove(-Vector3.UnitY), 5);
        Assert.InRange(FigureLight.FromAbove(new Vector3(0.6f, 0.8f, 0f)), FigureLight.FloorShare, 1f);
    }

    [Fact]
    public void TheShaderSharesTheLightOverTheFacesAsTheRuleDoes()
    {
        string shader = ReadRepoFile("dream", "shaders", "pointLights.glsl");

        Assert.Equal(FigureLight.FloorShare, ShaderConstant(shader, "FigureLightFloor"));
        Assert.Equal(FigureLight.AbovePower, ShaderConstant(shader, "FigureLightPower"));
        Assert.Contains("uniform vec3 uFigureLight;", shader, StringComparison.Ordinal);
        Assert.Contains(
            "vec3 sum = uFigureLight * (uLightingParams.w * mix(FigureLightFloor, 1.0, pow(max(n.y, 0.0), FigureLightPower)));",
            shader,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AThousandRoundsAllocateNothing()
    {
        float sink = 0f;
        for (int i = 0; i < 1000; i++)
        {
            sink += Round(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            sink += Round(i);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.True(sink > 0f);

        static float Round(int i) => FigureLight.For(new Vector3(i / 999f)).Y + FigureLight.FromAbove(Vector3.UnitY);
    }

    private static void AssertTellsFromEveryGround(Vector3 paint, float[] grounds, string who)
    {
        float without = Contrast.Figure(Noon(0f), paint, TowardCamera);
        float with = Contrast.Figure(Noon(1f), paint, TowardCamera);

        Assert.True(with >= without, $"{who} is darker with the light: {with} against {without}");
        Assert.All(grounds, ground => Assert.True(Contrast.Tells(with, ground), $"{who}: {with} against a ground of {ground}"));
    }

    private static FrameLighting Noon(float share)
    {
        FrameLighting noon = SkyModelKeyframes.Noon;
        noon.Params.W = share;
        return noon;
    }

    private static float[] Grounds() => [.. NoonScene.Grounds.Select(g => Contrast.Ground(Noon(1f), g))];

    private static IEnumerable<(string Who, Vector3 Paint)> ShippedFigures()
    {
        yield return ("player", Contrast.Paint(PlayerModelAssetDefinition.ModelPath, Vector3.Zero));
        foreach (EnemyTemplate enemy in ContentCatalog.Shipped.Enemies)
        {
            EnemyVisual visual = EnemyVisualCatalog.Resolve(enemy.VisualKey);
            yield return (enemy.Key, Contrast.Paint(visual.ModelPath, visual.TintOffset));
        }

        yield return ("vendor", Contrast.Paint(NpcAssetDefinition.VendorModelPath, Vector3.Zero));
        yield return ("smith", Contrast.Paint(NpcAssetDefinition.SmithModelPath, Vector3.Zero));
        yield return ("warden", Contrast.Paint(NpcAssetDefinition.WardenModelPath, Vector3.Zero));
    }

    private static float ShaderConstant(string shader, string name)
    {
        Match match = Regex.Match(shader, $@"const float {name} = ([0-9.]+);");
        Assert.True(match.Success, $"pointLights.glsl declares no {name}");
        return float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string ReadRepoFile(params string[] parts)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "dream", "dream.csproj")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return File.ReadAllText(Path.Combine([directory.FullName, .. parts]));
    }
}
