using System.IO;
using System.Text.RegularExpressions;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// PlayScene needs a GL context, so the way it feeds the look of the day is checked through its sources.
public sealed class PlaySceneLookTests
{
    [Fact]
    public void The_Edge_Smoke_Asks_The_Variable_And_The_Setting()
    {
        string scene = ReadScene("PlayScene.cs");
        string render = ReadScene("PlayScene.Render.cs");

        Assert.Matches(@"private bool LookEdgeSmoke =>\s*_boundaryMistSettings\.Enabled && LookSettings\.Current\.IsOn\(LookPass\.EdgeSmoke\);", scene);
        Assert.Matches(@"private float LookEdgeLoudness =>\s*MistLook\.EdgeLoudness\(_dayLook\.Daylight\);", scene);
        // The one switch is the input's Enabled and guards the void pass.
        Assert.Matches(@"_clientPresentationTimeSeconds,\s*LookEdgeSmoke,\s*LookEdgeLoudness\);", render);
        Assert.Matches(@"if \(LookEdgeSmoke\)\s*\{\s*_boundaryMist\?\.Draw\(", render);
        Assert.DoesNotContain("_boundaryMistSettings.Enabled", render);
    }

    [Fact]
    public void The_Day_Look_Is_Set_First_From_The_Sun_Of_The_Frame()
    {
        string scene = ReadScene("PlayScene.cs");
        string render = ReadScene("PlayScene.Render.cs");

        int start = scene.IndexOf("private void CollectFrameLights(", StringComparison.Ordinal);
        Assert.True(start >= 0, "CollectFrameLights");
        string body = scene[(scene.IndexOf('{', start) + 1)..];
        Assert.StartsWith("UpdateDayLook();", body.TrimStart());
        Assert.Matches(
            @"private void UpdateDayLook\(\) =>\s*_dayLook = DayLook\.At\(SkyHour\.TimeOfDay01\(_render\.CurrentFrameLighting\.SunDirection\.Xyz\)\);",
            scene);
        // The lights are collected after this frame's sky was set.
        Match lighting = Regex.Match(render, @"_render\.SetFrameLighting\(in sky\.Lighting\);");
        Match collect = Regex.Match(render, @"CollectFrameLights\(in presentation, remotePlayerStates\);");
        Assert.True(lighting.Success && collect.Success && lighting.Index < collect.Index);
    }

    private static string ReadScene(string file) =>
        PartialClassSource.Read(Path.Combine(Dream.Tests.Integration.RepoRoot.Find(), "dream", "Client", "Scenes", file));
}
