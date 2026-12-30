using System.Text.RegularExpressions;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// Render needs a GL context, so where and how often the scene calls its two motion hooks is checked
// in the source.
public sealed class PlaySceneMotionHookTests
{
    private const string Advance = "AdvanceActorMotion(";
    private const string LocalSkill = "OnLocalSkill(";

    [Fact]
    public void Render_AdvancesActorMotionOnce_BetweenTheRemoteStatesAndTheAudio()
    {
        string render = Body(ReadScene("PlayScene.Render.cs"), "public void Render(FrameEventArgs args");

        const string call = "AdvanceActorMotion(in presentation, remotePlayerStates, (float)args.Time);";
        int states = IndexOf(render, "_scenePresenter.BuildRemotePlayerStates(");
        int motion = IndexOf(render, call);
        int audio = IndexOf(render, "UpdateAudioFrame(");
        Assert.True(states < motion && motion < audio, "Motion goes between the remote states and the audio.");
    }

    [Fact]
    public void TheScene_CallsEachHookInOnePlace()
    {
        string scene = AllSceneSources();

        // One declaration and one call.
        Assert.Equal(2, Regex.Matches(scene, Regex.Escape(Advance)).Count);
        Assert.Equal(2, Regex.Matches(scene, Regex.Escape(LocalSkill)).Count);
    }

    [Fact]
    public void AnAcceptedCast_IsHandedOver_WhateverItsKind_WithTheEffectsDirection()
    {
        string source = ReadScene("PlayScene.Replication.cs");
        string accepted = Body(source, "actionMessage.Result.Payload is AbilityUsedResult used)");

        const string call = "OnLocalSkill(used.Key, _runtime.Player.Camera.HorizontalForward);";
        int at = IndexOf(accepted, call);
        // The effect takes the same direction.
        Assert.Matches(
            @"ClientSkillCastPublisher\.Publish\(\s*_events,\s*used,\s*_runtime\.Player\.GetWorldPosition\(\),\s*_runtime\.Player\.Camera\.HorizontalForward,",
            accepted);
        // Directly in the accepted branch: no look-up of the key, and no kind of skill, is in its way.
        Assert.Equal(1, accepted[..at].Count(c => c == '{') - accepted[..at].Count(c => c == '}'));
    }

    private static string AllSceneSources() =>
        string.Concat(Directory.GetFiles(SceneFolder(), "PlayScene*.cs").Select(File.ReadAllText));

    private static string ReadScene(string file) => File.ReadAllText(Path.Combine(SceneFolder(), file));

    private static string SceneFolder()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            string scenes = Path.Combine(folder.FullName, "dream", "Client", "Scenes");
            if (Directory.Exists(scenes))
            {
                return scenes;
            }
        }

        throw new DirectoryNotFoundException("dream/Client/Scenes was not found above the test's folder.");
    }

    // The braces that follow the marker, with everything between them.
    private static string Body(string source, string marker)
    {
        int open = source.IndexOf('{', IndexOf(source, marker));
        int depth = 0;
        for (int i = open; i < source.Length; i++)
        {
            depth += source[i] == '{' ? 1 : source[i] == '}' ? -1 : 0;
            if (depth == 0)
            {
                return source[open..(i + 1)];
            }
        }

        throw new InvalidOperationException($"No closing brace after '{marker}'.");
    }

    private static int IndexOf(string source, string text)
    {
        int at = source.IndexOf(text, StringComparison.Ordinal);
        Assert.True(at >= 0, $"Missing: {text}");
        return at;
    }
}
