using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// Where an additive clip meets another pose, every joint stays in jointRange and the legs go on.
public sealed class MotionSumTests
{
    // Degrees of a turn as a swing about X and Z after a twist about Y, as clip_format.json measures.
    private static Vector3 Angles(Quaternion turn)
    {
        float scale = (turn.W < 0f ? -1f : 1f) / turn.Length;
        float x = turn.X * scale, y = turn.Y * scale, z = turn.Z * scale, w = turn.W * scale;
        float length = MathF.Sqrt((y * y) + (w * w));
        (float ty, float tw) = length > 1e-9f ? (y / length, w / length) : (0f, 1f);
        float sx = (x * tw) + (z * ty), sz = (z * tw) - (x * ty), sw = (w * tw) + (y * ty);
        float across = MathF.Sqrt((sx * sx) + (sz * sz));
        float per = across > 1e-12f ? MathHelper.RadiansToDegrees(2f * MathF.Atan2(across, sw)) / across : 0f;
        return new Vector3(sx * per, MathHelper.RadiansToDegrees(2f * MathF.Atan2(ty, tw)), sz * per);
    }

    private static void AssertInRange(ActorPose pose)
    {
        Vector3 spine = default;
        for (int joint = 0; joint < HumanJoints.Count; joint++)
        {
            string name = HumanJoints.Names[joint];
            bool left = name.EndsWith("-l", StringComparison.Ordinal), right = name.EndsWith("-r", StringComparison.Ordinal);
            if (!HumanClipLibrary.JointRanges.TryGetValue(left || right ? name[..^2] : name, out JointRange range))
            {
                continue;
            }

            Vector3 angles = Angles(MotionRig.Turn(pose, joint));
            float side = right ? -1f : 1f;
            Assert.InRange(angles.X, (float)range.FlexMin - .5f, (float)range.FlexMax + .5f);
            Assert.InRange(angles.Y * side, (float)range.TwistMin - .5f, (float)range.TwistMax + .5f);
            Assert.InRange(angles.Z * side, (float)range.SideMin - .5f, (float)range.SideMax + .5f);
            spine += name is HumanJoints.Spine1 or HumanJoints.Spine2 ? angles : default;
        }

        Assert.InRange(MathF.Abs(spine.Y), 0f, (float)HumanClipLibrary.SpineTwist + .5f);
        Assert.InRange(spine.Xz.Length, 0f, float.MaxValue);
        Assert.InRange(new Vector2(spine.X, spine.Z).Length, 0f, (float)HumanClipLibrary.SpineBend + .5f);
    }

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
    [InlineData(1.72f, 45f)]
    public void AHitFromAnySideKeepsTheJointsInRangeAndTheLegsAsTheyWere(float speed, float way)
    {
        MadeUpMoves clips = new();
        foreach (Vector3 from in (Vector3[])[Vector3.UnitZ, -Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitX])
        {
            MotionCourse struck = new(clips), calm = new(clips);
            foreach (MotionCourse course in (MotionCourse[])[struck, calm])
            {
                course.Go(speed, way);
                course.Run(1f);
            }

            struck.Facts = struck.Facts with { HitSerial = 1, HitFrom = from };
            for (int frame = 0; frame < 22; frame++)
            {
                ActorPose hit = struck.Step(), twin = calm.Step();
                AssertInRange(hit);
                foreach (string joint in (string[])[
                    HumanJoints.ThighL, HumanJoints.ShinL, HumanJoints.FootL, HumanJoints.ThighR, HumanJoints.ShinR,
                    HumanJoints.FootR])
                {
                    int index = HumanJoints.IndexOf(joint);
                    Assert.InRange(MotionRig.Degrees(MotionRig.Turn(twin, index), MotionRig.Turn(hit, index)), 0f, .6f);
                }
            }
        }
    }

    // A forearm adds flex and twist apart: no elbow ever bends sideways.
    [Fact]
    public void AForearmAddsFlexAndTwistAndNeverBendsSideways()
    {
        MotionCourse struck = new(), calm = new();
        struck.Run(1f);
        calm.Run(1f);
        struck.Facts = struck.Facts with { HitSerial = 1 };
        int forearm = HumanJoints.IndexOf(HumanJoints.ForearmL);
        Vector3 most = default;
        for (int frame = 0; frame < 16; frame++)
        {
            Vector3 added = Angles(MotionRig.Turn(struck.Step(), forearm)) - Angles(MotionRig.Turn(calm.Step(), forearm));
            Assert.InRange(Angles(MotionRig.Turn(struck.Pose, forearm)).Z, -.1f, .1f);
            most = added.LengthSquared > most.LengthSquared ? added : most;
        }

        Assert.InRange(most.X, -26f, -22f);
        Assert.InRange(most.Y, 17f, 21f);
    }

    [Theory]
    [InlineData(1.72f, 0f)]
    [InlineData(4f, 90f)]
    [InlineData(4f, -90f)]
    [InlineData(1.72f, 180f)]
    public void StartStopAndLandingOverAGaitStayInRange(float speed, float way)
    {
        MotionCourse course = new();
        course.Run(.5f);
        course.Go(speed, way);
        for (int frame = 0; frame < 40; frame++)
        {
            AssertInRange(course.Step());
        }

        course.Jump();
        for (int frame = 0; frame < 100; frame++)
        {
            AssertInRange(course.Step());
        }

        course.Go(0f, way);
        for (int frame = 0; frame < 45; frame++)
        {
            AssertInRange(course.Step());
        }
    }
}
