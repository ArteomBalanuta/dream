using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// Hits over every movement, and the two falls, on the shipped clips (AC-13, AC-14).
public sealed class ShippedSumTests
{
    private static readonly string[] Legs =
    [
        HumanJoints.ThighL, HumanJoints.ShinL, HumanJoints.FootL, HumanJoints.ThighR, HumanJoints.ShinR, HumanJoints.FootR,
    ];

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(.64f, 0f)]
    [InlineData(1.72f, 0f)]
    [InlineData(4f, 0f)]
    [InlineData(.64f, 90f)]
    [InlineData(1.72f, 90f)]
    [InlineData(4f, 90f)]
    [InlineData(.64f, 180f)]
    [InlineData(1.72f, 180f)]
    [InlineData(4f, 180f)]
    [InlineData(.64f, -90f)]
    [InlineData(1.72f, -90f)]
    [InlineData(4f, -90f)]
    public void AHitFromAnySideKeepsTheJointsInRangeAndTheLegsAsTheyWere(float speed, float way)
    {
        foreach (Vector3 from in (Vector3[])[Vector3.UnitZ, -Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitX])
        {
            MotionCourse struck = ShippedClips.Course(), calm = ShippedClips.Course();
            foreach (MotionCourse course in (MotionCourse[])[struck, calm])
            {
                course.Go(speed, way);
                course.Run(1f);
            }

            struck.Facts = struck.Facts with { HitSerial = 1, HitFrom = from };
            float most = 0f;
            for (int frame = 0; frame < 24; frame++)
            {
                ActorPose hit = struck.Step(), twin = calm.Step();
                AssertInRange(hit, $"hit from {from}, frame {frame}");
                for (int joint = 0; joint < HumanJoints.Count; joint++)
                {
                    if (!MotionMeasures.IsCloth(joint))
                    {
                        most = MathF.Max(most, MotionRig.Degrees(MotionRig.Turn(twin, joint), MotionRig.Turn(hit, joint)));
                    }
                }

                foreach (string leg in Legs)
                {
                    int index = HumanJoints.IndexOf(leg);
                    float apart = MotionRig.Degrees(MotionRig.Turn(twin, index), MotionRig.Turn(hit, index));
                    Assert.True(apart <= .6f, $"hit from {from}: {leg} is {apart:0.0} degrees off its twin in frame {frame}");
                }
            }

            Assert.True(most > 5f, $"the hit from {from} does not show: {most:0.0} degrees");
        }
    }

    [Theory]
    [InlineData(1.72f, 0f)]
    [InlineData(1.72f, 90f)]
    [InlineData(1.72f, -90f)]
    [InlineData(1.72f, 180f)]
    [InlineData(4f, 0f)]
    [InlineData(4f, 90f)]
    public void StartStopAndLandingOverAGaitStayInRange(float speed, float way)
    {
        MotionCourse course = ShippedClips.Course();
        course.Run(.5f);
        course.Go(speed, way);
        for (int frame = 0; frame < 40; frame++)
        {
            AssertInRange(course.Step(), $"setting off, frame {frame}");
        }

        course.Jump();
        for (int frame = 0; frame < 100; frame++)
        {
            AssertInRange(course.Step(), $"jumping, frame {frame}");
        }

        course.Go(0f, way);
        for (int frame = 0; frame < 45; frame++)
        {
            AssertInRange(course.Step(), $"stopping, frame {frame}");
        }
    }

    [Theory]
    [InlineData(1f, "die-back", 0f)]
    [InlineData(-1f, "die-front", 0f)]
    [InlineData(1f, "die-back", 2.5f)]
    [InlineData(-1f, "die-front", 2.5f)]
    public void TheDeadFallFasterAndFasterWithoutAPauseAndLieThere(float ahead, string clip, float speed)
    {
        MotionCourse course = ShippedClips.Course();
        course.Go(speed);
        course.Run(1f);
        course.Go(0f);
        course.Facts = course.Facts with { IsAlive = false, HitFrom = Vector3.UnitZ * ahead };
        List<float> heights = [];
        for (int frame = 0; frame < 150; frame++)
        {
            heights.Add(Height(course.Step(), HumanJoints.Pelvis));
        }

        ActorPose pose = course.Pose;
        Assert.Equal(clip, pose.Report.Clip);
        Assert.Equal(1f, pose.Report.Phase, 3);
        for (int frame = 1; frame < heights.Count; frame++)
        {
            Assert.True(heights[frame] <= heights[frame - 1] + .002f, $"the pelvis rises in frame {frame}");
        }

        // From the first frame that falls to the contact, after which the body comes to rest.
        int from = heights.FindIndex(height => height < heights[0] - .005f), last = heights.FindIndex(height => height <= heights[^1] + .03f);
        Assert.True(
            MotionMeasures.Gathers(heights[from..(last + 1)]),
            "the fall does not gather speed: " + string.Join(" ", heights.Take(last + 1).Select(h => h.ToString("0.000"))));
        Assert.InRange(Height(pose, HumanJoints.Head), 0f, .3f);
        Assert.InRange(Height(course.Step(), HumanJoints.Pelvis), heights[^1] - 1e-4f, heights[^1] + 1e-4f);
    }

    private static float Height(ActorPose pose, string joint) =>
        (pose.Joints[HumanJoints.IndexOf(joint)] * pose.ModelMatrix).Row3.Y;

    private static void AssertInRange(ActorPose pose, string when)
    {
        Vector2 bend = default;
        float twisted = 0f;
        for (int joint = 0; joint < HumanJoints.Count; joint++)
        {
            string name = HumanJoints.Names[joint];
            bool left = name.EndsWith("-l", StringComparison.Ordinal), right = name.EndsWith("-r", StringComparison.Ordinal);
            if (!HumanClipLibrary.JointRanges.TryGetValue(left || right ? name[..^2] : name, out JointRange range))
            {
                continue;
            }

            (float flex, float side, float twist) = Rotations.SwingTwist(MotionRig.Turn(pose, joint));
            float mirror = right ? -1f : 1f;
            Assert.True(
                flex >= range.FlexMin - .5f && flex <= range.FlexMax + .5f
                && mirror * side >= range.SideMin - .5f && mirror * side <= range.SideMax + .5f
                && mirror * twist >= range.TwistMin - .5f && mirror * twist <= range.TwistMax + .5f,
                $"{when}: {name} is out of range: flex {flex:0.0}, side {mirror * side:0.0}, twist {mirror * twist:0.0}");
            if (name is HumanJoints.Spine1 or HumanJoints.Spine2)
            {
                bend += new Vector2(flex, side);
                twisted += twist;
            }
        }

        Assert.True(MathF.Abs(twisted) <= HumanClipLibrary.SpineTwist + .5f, $"{when}: the spine twists {twisted:0.0}");
        Assert.True(bend.Length <= HumanClipLibrary.SpineBend + .5f, $"{when}: the spine bends {bend.Length:0.0}");
    }
}
