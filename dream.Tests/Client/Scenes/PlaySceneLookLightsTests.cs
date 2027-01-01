using System.IO;
using System.Text.RegularExpressions;
using Dream.Client.Scenes;
using Dream.Rendering.Lighting;
using Dream.Rendering.LookContracts;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// Held lights and lamps give way to the sun. AddByDay is static, so it runs without a scene; where the
// scene calls it is checked through its sources.
public sealed class PlaySceneLookLightsTests
{
    private static readonly PointLight[] Fires =
    [
        new(new Vector3(1f, 2f, 3f), 8f, new Vector3(2f, 1f, 0.5f), FlickerSeed: 7, CarrierActorId: 7, Flicker: 0.9f),
        new(new Vector3(4f, 5f, 6f), 6f, new Vector3(1f, 0.8f, 0.4f), FlickerSeed: 11, Wander: new Vector3(0.1f, 0f, 0.05f)),
        new(new Vector3(-1f, 0f, 9f), 5f, new Vector3(0.6f, 0.7f, 1f), FlickerSeed: 13),
    ];

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(0.5f, 0.15f)]
    public void Only_The_Colour_Follows_The_Day(float timeOfDay01, float share)
    {
        LightCollector lights = new();

        PlayScene.AddByDay(lights, Fires, DayLook.At(timeOfDay01).FireShare);

        Assert.Equal(Fires.Length, lights.Count);
        for (int i = 0; i < Fires.Length; i++)
        {
            PointLight added = lights.Lights[i];
            Assert.Equal(Fires[i].Color.X * share, added.Color.X, 5);
            Assert.Equal(Fires[i].Color.Y * share, added.Color.Y, 5);
            Assert.Equal(Fires[i].Color.Z * share, added.Color.Z, 5);
            Assert.Equal(Fires[i], added with { Color = Fires[i].Color });
        }
    }

    [Fact]
    public void No_Light_Adds_Nothing()
    {
        LightCollector lights = new();

        PlayScene.AddByDay(lights, [], 0.15f);

        Assert.Equal(0, lights.Count);
        Assert.Equal(0, lights.Dropped);
    }

    [Fact]
    public void A_Full_Collector_Keeps_The_First_Lights()
    {
        LightCollector lights = new();
        for (int i = 0; i < LightCollector.Capacity - 2; i++)
        {
            lights.Add(new PointLight(Vector3.Zero, 1f, Vector3.One));
        }

        PlayScene.AddByDay(lights, Fires, 1f);

        Assert.Equal(LightCollector.Capacity, lights.Count);
        Assert.Equal(1, lights.Dropped);
        Assert.Equal(Fires[0], lights.Lights[^2]);
        Assert.Equal(Fires[1], lights.Lights[^1]);
    }

    [Fact]
    public void The_Frame_Dims_Held_Lights_And_Lamps_Only()
    {
        string frame = StripComments(ReadScene("PlayScene.Lights.cs"));
        string lamps = StripComments(ReadScene("PlayScene.LampLights.cs"));

        // Held lights and lamps go through the reused collector; braziers and effects go straight in, in the old order.
        Assert.Matches(
            @"lights\.Clear\(\);\s*_producedLights\.Clear\(\);\s*CollectHeldLights\(_producedLights, in presentation, remotePlayers\);\s*"
            + @"AddByDay\(lights, _producedLights\.Lights, _dayLook\.FireShare\);\s*CollectPlacedLights\(lights, in presentation\);\s*"
            + @"CollectLampLights\(lights, in presentation\);\s*CollectEffectLights\(lights, remotePlayers\);",
            frame);
        Assert.Matches(
            @"_producedLights\.Clear\(\);\s*_lampLights\.Collect\(presentation\.VisibleWorld, presentation\.Camera\.Position, _producedLights, FireClockSeconds\);\s*"
            + @"AddByDay\(lights, _producedLights\.Lights, _dayLook\.FireShare\);",
            lamps);
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        LightCollector lights = new();
        AllocationAssert.AtMost(0, () =>
        {
            for (int i = 0; i < 1000; i++)
            {
                lights.Clear();
                PlayScene.AddByDay(lights, Fires, 0.15f);
            }
        });
    }

    private static string ReadScene(string file) =>
        File.ReadAllText(Path.Combine(Dream.Tests.Integration.RepoRoot.Find(), "dream", "Client", "Scenes", file));

    private static string StripComments(string source) => Regex.Replace(source, @"//[^\n]*", string.Empty);
}
