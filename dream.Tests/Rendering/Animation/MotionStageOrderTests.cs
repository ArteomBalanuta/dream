using Dream.Rendering.Contracts;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

internal static class MotionSources
{
    public static string Root
    {
        get
        {
            for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "tools", "ui-assets", "contracts", "clip_format.json")))
                {
                    return folder.FullName;
                }
            }

            throw new DirectoryNotFoundException("The repository was not found above the test's folder.");
        }
    }

    public static string Read(string file) =>
        File.ReadAllText(Path.Combine(Root, "dream", "Rendering", "Animation", file + ".cs"));
}

public sealed class MotionStageOrderTests
{
    // motion.md 2 names them, 5 orders them.
    private static readonly string[] Stages =
    [
        "LocomotionSelector", "PoseBlender", "StrideTurn", "LeanLayer", "OverlayLayer", "HoldLayer", "ActionSlot",
        "AttackLayer", "HitLayer", "HandSolver", "FootSolver", "HelperJoints", "ClothSolver", "ContactFeed",
    ];

    [Fact]
    public void EveryStageHasAFileAndIsCalledInOrder()
    {
        string motion = MotionSources.Read("HumanMotion");
        int last = -1;
        foreach (string stage in Stages)
        {
            Assert.Contains("static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)", MotionSources.Read(stage));
            int at = motion.IndexOf(stage + ".Apply(state, in inputs, seconds);", StringComparison.Ordinal);
            Assert.True(at > last, $"{stage} is not called after the stage before it");
            last = at;
        }
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.64f)]
    public void AttacksCastsJumpsAndHitsLeaveThePoseAsItIs(float speed)
    {
        MotionRig calm = new(), busy = new();
        calm.Move(speed);
        busy.Move(speed);
        calm.Run(.5f);
        busy.Run(.5f);

        busy.Facts = busy.Facts with
        {
            AttackSerial = 1, AttackIntervalSeconds = .4f, SkillSerial = 1, SkillKey = "made-up", SkillAgeSeconds = 0f,
            HitSerial = 1, Grounded = false, MainHand = "held.weapon.sword", OffHand = "held.shield.buckler", WearsCloth = true,
        };
        // Only the busy one wears cloth, whose chains hang and swing on their own joints.
        int[] body = [.. Enumerable.Range(0, HumanJoints.Count).Where(joint => !IsCloth(joint))];
        for (int i = 0; i < 20; i++)
        {
            ActorPose still = calm.Step(), hit = busy.Step();
            foreach (int joint in body)
            {
                Assert.Equal(still.Joints[joint], hit.Joints[joint]);
            }
        }
    }

    private static bool IsCloth(int joint) =>
        ((string[])["cloak", "skirt", "wing"]).Any(chain => HumanJoints.Names[joint].StartsWith(chain, StringComparison.Ordinal));

    [Fact]
    public void AHitFlashesAndFades_AndStartsAgainAtMostEveryFifteenHundredths()
    {
        MotionRig rig = new();
        rig.Facts = rig.Facts with { HitSerial = 5 };
        Assert.Equal(0f, rig.Step().HitFlash);

        rig.Facts = rig.Facts with { HitSerial = 6 };
        Assert.Equal(1f, rig.Step().HitFlash, 3);
        rig.Run(.1f);
        float fading = rig.Pose.HitFlash;
        Assert.InRange(fading, .5f, .8f);

        rig.Facts = rig.Facts with { HitSerial = 7 };
        Assert.True(rig.Step().HitFlash < fading);

        rig.Run(.1f);
        rig.Facts = rig.Facts with { HitSerial = 8 };
        Assert.Equal(1f, rig.Step().HitFlash, 3);

        rig.Run(.5f);
        Assert.Equal(0f, rig.Pose.HitFlash);
    }
}
