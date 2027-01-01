using System.Text.Json;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

public sealed class MotionFadeTests
{
    [Fact]
    public void TheFadeConstantsAreThoseOfTheClipFormat()
    {
        using JsonDocument format = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            MotionSources.Root, "tools", "ui-assets", "contracts", "clip_format.json")));
        JsonElement blends = format.RootElement.GetProperty("blends");
        float Value(string blend, string field) => blends.GetProperty(blend).GetProperty(field).GetSingle();

        Assert.Equal(Value("idle-to-gait", "seconds"), PoseBlender.IdleToGaitSeconds);
        Assert.Equal(Value("gait-to-idle", "seconds"), PoseBlender.GaitToIdleSeconds);
        Assert.Equal(Value("idle-to-gait", "startPhase"), PoseBlender.IdleToGaitPhase);
        Assert.Equal(Value("idle-to-gait-right", "startPhase"), PoseBlender.IdleToGaitRightPhase);
        Assert.Equal(Value("gait", "seconds"), PoseBlender.GaitSeconds);
        Assert.Equal(Value("gait-reversal", "seconds"), PoseBlender.ReversalSeconds);
        Assert.Equal(Value("gait-reversal", "overDegrees"), PoseBlender.ReversalDegrees);
        Assert.Equal(Value("landing-run", "seconds"), PoseBlender.LandingRunSeconds);
        Assert.Equal(Value("landing-run", "startPhase"), PoseBlender.LandingRunPhase);
        Assert.Equal(Value("takeoff", "seconds"), PoseBlender.TakeOffSeconds);
        Assert.Equal(Value("fall", "seconds"), PoseBlender.FallSeconds);
        Assert.Equal(Value("landing", "seconds"), PoseBlender.LandingSeconds);
        Assert.Equal(Value("landing-out", "seconds"), PoseBlender.LandingOutSeconds);
        Assert.Equal(Value("death-in", "seconds"), PoseBlender.DeathSeconds);
        Assert.Equal(format.RootElement.GetProperty("crossFade").GetProperty("maxClips").GetInt32(), HumanMotionState.MostSources);
    }

    [Theory]
    [InlineData(0f, .67f)]
    [InlineData(90f, .67f)]
    [InlineData(-90f, .17f)]
    public void SettingOffStartsTheStrideBesideTheFreeFoot(float degrees, float phase)
    {
        MotionRig rig = new();
        rig.Run(1f);

        rig.Move(.64f, degrees);
        rig.Step();

        float step = MotionRig.Frame * .64f / (FakeHumanClips.WalkSpeed * FakeHumanClips.WalkSeconds);
        Assert.Equal((phase + step) % 1f, rig.Pose.Report.Phase, 3);
    }

    [Fact]
    public void AFigureFirstSeenWalkingIsInItsStrideAtOnce()
    {
        MotionRig rig = new();
        rig.Move(.64f);
        rig.Step();

        Assert.Equal("forward-walk", rig.Pose.Report.Clip);
        Assert.Equal(.67f, rig.Pose.Report.Phase, 1);
    }

    // What a joint turns in a frame beyond the larger turn the two clips make by themselves (D-17).
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void NoJointJumpsBetweenIdleAndWalk(int eighth)
    {
        MotionRig rig = new();
        float[] own = OwnSteps();
        rig.Run(.5f);
        List<Quaternion[]> frames = [MotionRig.Turns(rig.Pose)];

        rig.Move(.64f);
        for (int i = 0; i < 60 + (eighth * 60 / 8); i++)
        {
            frames.Add(MotionRig.Turns(rig.Step()));
        }

        rig.Move(0f);
        for (int i = 0; i < 30; i++)
        {
            frames.Add(MotionRig.Turns(rig.Step()));
        }

        AssertNoJump(frames, own);
    }

    [Fact]
    public void AChangeDuringAFadeGoesOnFromWhatIsShown()
    {
        MotionRig rig = new();
        float[] own = OwnSteps();
        rig.Run(.5f);
        List<Quaternion[]> frames = [MotionRig.Turns(rig.Pose)];
        for (int i = 0; i < 120; i++)
        {
            // A tapped key: a change every 5 frames, inside the fade of 12.
            rig.Move(i / 5 % 2 == 0 ? .64f : 0f);
            frames.Add(MotionRig.Turns(rig.Step()));
        }

        AssertNoJump(frames, own);
    }

    [Fact]
    public void AFadeTakesItsTimeAndEndsOnTheNewClip()
    {
        MotionRig rig = new();
        int arm = HumanJoints.IndexOf(HumanJoints.UpperarmL);
        rig.Run(.5f);

        // Arms take 1.7 times as long as the body.
        float whole = PoseBlender.IdleToGaitSeconds * PoseBlender.ArmFade;
        rig.Move(.64f);
        rig.Run(whole / 2f);
        float halfway = MotionRig.Degrees(Quaternion.FromAxisAngle(Vector3.UnitZ, .7f), MotionRig.Turn(rig.Pose, arm));
        Assert.InRange(halfway, 10f, 30f);

        rig.Run((whole / 2f) + (2f * MotionRig.Frame));
        Quaternion[] walk = new Quaternion[HumanJoints.Count];
        rig.Clips.Sample(FakeHumanClips.Walk, rig.Pose.Report.Phase * FakeHumanClips.WalkSeconds, walk, out _);
        Assert.InRange(MotionRig.Degrees(walk[arm], MotionRig.Turn(rig.Pose, arm)), 0f, .1f);
    }

    private static void AssertNoJump(List<Quaternion[]> frames, float[] own)
    {
        for (int frame = 1; frame < frames.Count; frame++)
        {
            for (int joint = 0; joint < HumanJoints.Count; joint++)
            {
                float step = MotionRig.Degrees(frames[frame - 1][joint], frames[frame][joint]);
                Assert.True(step - own[joint] <= 12f, $"frame {frame}: {HumanJoints.Names[joint]} turns {step:0.#}");
            }
        }
    }

    // The largest turn of each joint in one frame of either clip at its own speed.
    private static float[] OwnSteps()
    {
        FakeHumanClips clips = new();
        float[] largest = new float[HumanJoints.Count];
        Quaternion[] a = new Quaternion[HumanJoints.Count], b = new Quaternion[HumanJoints.Count];
        foreach (int clip in (int[])[FakeHumanClips.Idle, FakeHumanClips.Walk])
        {
            for (float time = 0f; time < clips.Length(clip); time += MotionRig.Frame / 4f)
            {
                clips.Sample(clip, time, a, out _);
                clips.Sample(clip, time + MotionRig.Frame, b, out _);
                for (int joint = 0; joint < a.Length; joint++)
                {
                    largest[joint] = MathF.Max(largest[joint], MotionRig.Degrees(a[joint], b[joint]));
                }
            }
        }

        // Half joints are not keyed; they move at half the rate of the joint they follow.
        foreach (HumanHalfJoint half in HumanJoints.Halves)
        {
            largest[half.Joint] = largest[half.Follows] / 2f;
        }

        return largest;
    }
}
