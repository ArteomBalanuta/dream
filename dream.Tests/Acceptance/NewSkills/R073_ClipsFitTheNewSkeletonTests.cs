using System.Text.Json;
using Dream.Tests.Acceptance.NewSkills.Support.Clips;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R073_ClipsFitTheNewSkeletonTests
{
    // The skeleton contract of graphics-overhaul.
    private const string Rig = "tools/ui-assets/contracts/human_rig.json";

    // Joints of that skeleton without which a figure's clip cannot be for it.
    private static readonly string[] Needed =
    [
        "pelvis", "spine2", "head", "upperarm-l", "upperarm-r", "forearm-l", "forearm-r", "hand-l", "hand-r",
        "thigh-l", "thigh-r", "shin-l", "shin-r", "foot-l", "foot-r"
    ];

    [NewSkillsAcceptanceFact("R073")]
    public void Every_clip_has_the_joints_of_the_new_skeleton_and_a_tool_of_its_name()
    {
        string[] rig = [.. Needed, "root"];
        Assert.True(Misfits([.. Needed], rig).Length == 0, "R073: the measure refuses a clip on the skeleton");
        Assert.True(Misfits(["torso", "head", "arm-l"], rig).Length > 0 && Misfits([.. Needed, "tail"], rig).Length > 0,
            "R073: the measure accepts the joints of another skeleton");

        string[]? joints = null;
        SkillClipTable.CheckClips("R073", SkillClipTable.Eight, (_, name) =>
        {
            joints ??= [.. SkillClipTable.Json("R073", Rig).GetProperty("joints").EnumerateArray()
                .Select((JsonElement joint) => joint.GetProperty("name").GetString()!)];
            List<string> wrong = [.. Misfits(ClipGlb.Read("R073", SkillClipTable.ClipPath(name)).Nodes, joints)];
            string tool = $"{SkillClipTable.ToolFolder}/{name}.py";
            if (!File.Exists(Path.Combine(SkillClipTable.Root, tool)))
            {
                wrong.Add($"no clip tool writes it: there is no {tool}");
            }

            return wrong;
        });
    }

    private static string[] Misfits(string[] nodes, string[] rig)
    {
        string[] unknown = [.. nodes.Except(rig)];
        string[] missing = [.. Needed.Except(nodes)];
        List<string> wrong = [];
        if (unknown.Length > 0)
        {
            wrong.Add($"its joints {string.Join(", ", unknown)} are not in the skeleton");
        }

        if (missing.Length > 0)
        {
            wrong.Add($"it lacks the joints {string.Join(", ", missing)}");
        }

        return [.. wrong];
    }
}
