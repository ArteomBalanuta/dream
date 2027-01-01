using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Clips;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

public class R008_EachSkillHasAFullBodyClipTests
{
    // Degrees a joint has to turn for its part of the body to count as moving: the author's own lenient bar.
    private const float Moving = 8f;

    [NewSkillsAcceptanceFact("R008")]
    public void Every_skill_has_a_clip_that_moves_legs_trunk_and_arms()
    {
        Assert.True(StillGroups([("legs", 30f), ("legs", 0f), ("trunk", 20f), ("arms", 40f)]).Length == 0,
            "R008: the measure refuses a clip in which all three move");
        Assert.True(StillGroups([("legs", 0f), ("legs", 1f), ("trunk", 20f), ("arms", 40f)]) is ["legs"],
            "R008: the measure accepts a clip whose legs stand");

        SkillClipTable.CheckClips("R008", SkillClipTable.Eight, (_, name) =>
        {
            ClipFile clip = SkillClipTable.Open("R008", name);
            Func<float, Vector3[]> Frame(Part part) => t =>
                [clip.Axis(part, Vector3.UnitX, t), clip.Axis(part, Vector3.UnitY, t), clip.Axis(part, Vector3.UnitZ, t)];
            static Vector3[] World(float t) => [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];
            (string Group, float Degrees) Turn(string group, Func<float, Vector3[]> parent, Part child) =>
                (group, ClipMotion.Bend(parent, Frame(child), clip.Seconds));

            return StillGroups(
            [
                Turn("legs", Frame(Part.Pelvis), Part.LeftHip), Turn("legs", Frame(Part.Pelvis), Part.RightHip),
                Turn("legs", Frame(Part.LeftHip), Part.LeftKnee), Turn("legs", Frame(Part.RightHip), Part.RightKnee),
                Turn("trunk", World, Part.Pelvis), Turn("trunk", Frame(Part.Pelvis), Part.Chest),
                Turn("arms", Frame(Part.Chest), Part.LeftShoulder), Turn("arms", Frame(Part.Chest), Part.RightShoulder),
                Turn("arms", Frame(Part.LeftShoulder), Part.LeftElbow), Turn("arms", Frame(Part.RightShoulder), Part.RightElbow)
            ]).Select(group => $"its {group} do not move");
        });
    }

    // The parts of the body in which no joint turns enough.
    private static string[] StillGroups((string Group, float Degrees)[] turns) =>
        [.. turns.GroupBy(turn => turn.Group).Where(group => group.Max(turn => turn.Degrees) < Moving).Select(group => group.Key)];
}
