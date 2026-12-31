using System.Text.Json.Nodes;
using Dream.Rendering.Contracts;
using Dream.Tests.Integration;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Stances;

// The made-up clips are clips by the contract, and the folder that takes them is a copy.
public sealed class MadeClipTests
{
    private static readonly JsonNode Format = JsonNode.Parse(
        File.ReadAllText(Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "contracts", "clip_format.json")))!;

    [Fact]
    public void EveryMadeUpClipIsValidByTheContract()
    {
        Assert.All(MadeSkills.All, type => Assert.Empty(ClipRules.Problems(MadeSkills.Clip(type).Glb(), Format, "skill")));
        Assert.Empty(ClipRules.Problems(MadeSkills.Hold().Glb(), Format, "hold"));
        Assert.Empty(ClipRules.Problems(MadeSkills.Swing("made-up-swing").Glb(), Format, "swing"));
    }

    [Fact]
    public void ABrokenClipIsRefused()
    {
        static List<string> Problems(MadeClip clip) => ClipRules.Problems(clip.Glb(), Format, "skill");
        static MadeClip Clip() => MadeClip.Skill("broken", 1.5f, .5f, "gait");

        Assert.Contains(Problems(Clip().Turn(HumanJoints.ForearmL, _ => MadeClip.Flex(30f))), p => p.Contains("out of range"));
        Assert.Contains(Problems(Clip().Turn(HumanJoints.Cloak1, _ => MadeClip.Flex(0f))), p => p.Contains("never keyed"));
        Assert.Contains(Problems(Clip().Turn(HumanJoints.Root, t => MadeClip.Yaw(t < .7f ? 0f : 180f))), p => p.Contains("too fast"));
        Assert.Contains(Problems(Clip().Turn(HumanJoints.Root, t => MadeClip.Yaw(30f * t))), p => p.Contains("end at rest"));
        Assert.Contains(Problems(Clip().Root(_ => new Vector3(0f, -1f, 0f))), p => p.Contains("room"));
        Assert.Contains(Problems(MadeClip.Skill("Broken Name", 5f, .5f, "gait")), p => p == "name");
        Assert.Contains(Problems(MadeClip.Skill("broken", 5f, .5f, "gait")), p => p == "seconds");
        Assert.Contains(ClipRules.Problems(MadeSkills.Hold().Glb(), Format, "swing"), p => p == "strike is missing");
    }

    [Fact]
    public void RowsAndClipsGoIntoACopyOnly()
    {
        using StageFolder folder = new();
        folder.Add(MadeSkills.Hold());
        folder.EditTable(table => table["items"]!["held.weapon.made-up"] = "made-up");

        Assert.True(File.Exists(Path.Combine(folder.Root, "clips", "human", "made-up-hold.glb")));
        Assert.True(Directory.Exists(Path.Combine(folder.Root, "players")));
        Assert.False(Directory.Exists(Path.Combine(folder.Root, "library")));
        Assert.Contains("held.weapon.made-up", File.ReadAllText(Path.Combine(folder.Root, "actions.json")));
        Assert.DoesNotContain("made-up", File.ReadAllText(Dream.Assets.AssetPaths.Animation("actions.json")));
        Assert.False(File.Exists(Dream.Assets.AssetPaths.Animation(Path.Combine("clips", "human", "made-up-hold.glb"))));
    }
}
