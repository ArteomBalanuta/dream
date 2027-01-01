using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Rendering.ActorAnimation;

// The feet: steady movement, changes, turning on the spot, led legs, corrections.
public sealed class MotionFeetTests(ITestOutputHelper output)
{
    private const float Frame = 1f / 60f;

    [Theory]
    [InlineData(.35f)]
    [InlineData(.64f)]
    [InlineData(1.2f)]
    [InlineData(1.72f)]
    [InlineData(2.8f)]
    [InlineData(4f)]
    public void InSixteenDirectionsThePlantedFootNeitherSlidesNorLeavesTheGround(float speed)
    {
        MadeUpMoves clips = new();
        for (int i = 0; i < 16; i++)
        {
            MotionCourse course = new(clips);

            // A gait starts above .35, so the slowest is reached from a little faster.
            course.Go(speed + .05f, i * 22.5f);
            course.Run(.3f);
            course.Go(speed, i * 22.5f);
            course.Run(1.2f);
            MotionMeasures.Slide slide = new(course.Pose);
            int standing = 0;
            for (int frame = 0; frame < 120; frame++)
            {
                standing += slide.Add(course.Step()) ? 1 : 0;
            }

            output.WriteLine($"{i * 22.5f} degrees: {slide.Share(speed):P1}, lowest {slide.Lowest:0.0000}, stands {standing}");
            Assert.NotEqual("idle", course.Pose.Report.Clip);
            Assert.True(standing > (speed > 3f ? 20 : speed > 1.2f ? 40 : 110), $"{i * 22.5f} degrees: a foot stands in {standing} frames only");
            Assert.True(slide.Share(speed) < .08f, $"{i * 22.5f} degrees: a planted foot slides {slide.Share(speed):P1}");
            Assert.True(slide.Lowest >= -.005f, $"{i * 22.5f} degrees: a sole sinks to {slide.Lowest}");
        }
    }

    [Fact]
    public void TheMeasureRefusesASkimmingAndASinkingFoot()
    {
        Vector3[] Sole(float x, float y) => [new(x, y, 0f)];
        MotionMeasures.Slide slide = new(Sole(0f, 0f), Sole(1f, .1f));
        for (int frame = 1; frame <= 30; frame++)
        {
            // It goes a fifth of the ground speed along, and under the ground.
            slide.Add(Sole(frame * .2f * Frame, frame == 30 ? -.02f : 0f), Sole(1f, .1f));
        }

        Assert.True(slide.Share(1f) > .08f);
        Assert.True(slide.Lowest < -.005f);
    }

    public static TheoryData<string, float, float, float, float> Changes => new()
    {
        // name, speed and direction before and after
        { "idle to walk", 0f, 0f, .64f, 0f },
        { "idle to run", 0f, 0f, 1.72f, 0f },
        { "idle to sprint", 0f, 0f, 4f, 0f },
        { "idle to left", 0f, 0f, 1.72f, 90f },
        { "idle to right", 0f, 0f, 1.72f, -90f },
        { "idle to back", 0f, 0f, 1.72f, 180f },
        { "walk to idle", .64f, 0f, 0f, 0f },
        { "run to idle", 1.72f, 0f, 0f, 0f },
        { "sprint to idle", 4f, 0f, 0f, 0f },
        { "left to idle", 1.72f, 90f, 0f, 90f },
        { "back to idle", 1.72f, 180f, 0f, 180f },
        { "walk to run", .64f, 0f, 1.72f, 0f },
        { "run to sprint", 1.72f, 0f, 4f, 0f },
        { "sprint to walk", 4f, 0f, .64f, 0f },
        { "run to left", 1.72f, 0f, 1.72f, 90f },
        { "run to right", 1.72f, 0f, 1.72f, -90f },
        { "left to run", 1.72f, 90f, 1.72f, 0f },
        { "left to back", 1.72f, 90f, 1.72f, 180f },
        { "back to right", 1.72f, 180f, 1.72f, -90f },
        { "run to back", 1.72f, 0f, 1.72f, 180f },
        { "back to run", 1.72f, 180f, 1.72f, 0f },
        { "sprint to back", 4f, 0f, 4f, 180f },
        { "left to right", 1.72f, 90f, 1.72f, -90f },
        { "right to left", 1.72f, -90f, 1.72f, 90f },
    };

    // What a joint turns in a frame beyond what the two movements make (D-17), and how far the carrying foot slips,
    // from 8 phases of the stride.
    [Theory]
    [MemberData(nameof(Changes))]
    public void AChangeNeitherJerksNorSlips(string name, float speed, float way, float nextSpeed, float nextWay)
    {
        MadeUpMoves clips = new();
        float[] own = new float[HumanJoints.Count];
        float cycle = MathF.Max(
            MotionMeasures.Steady(clips, own, speed, way), MotionMeasures.Steady(clips, own, nextSpeed, nextWay));
        float worst = 0f, slipped = 0f;
        string where = string.Empty;
        for (int eighth = 0; eighth < 8; eighth++)
        {
            MotionCourse course = new(clips);
            course.Go(speed, way);
            course.Run(1.5f + (eighth * cycle / 8f));
            Quaternion[] before = MotionRig.Turns(course.Pose);
            MotionMeasures.Slide slide = new(course.Pose);
            course.Go(nextSpeed, nextWay);
            for (int frame = 0; frame < 60; frame++)
            {
                ActorPose pose = course.Step();
                slide.Add(pose);
                Quaternion[] now = MotionRig.Turns(pose);
                (float over, int joint) = MotionMeasures.Over(own, before, now);
                if (over > worst)
                {
                    (worst, where) = (over, $"{HumanJoints.Names[joint]}, phase {eighth}/8, frame {frame}");
                }

                before = now;
            }

            slipped = MathF.Max(slipped, slide.Slipped);
        }

        output.WriteLine($"{name}: {worst:0.0} degrees ({where}), slip {slipped:0.000}");
        Assert.True(worst <= MotionMeasures.Jerk, $"{name}: {worst:0.0} degrees beyond the clips, {where}");
        float most = speed == 0f || nextSpeed == 0f ? MotionMeasures.StartSlip : MotionMeasures.TurnSlip;
        Assert.True(slipped <= most, $"{name}: the carrying foot slips {slipped:0.00}");
    }

    [Fact]
    public void TheMeasureRefusesAPoppingJoint()
    {
        float[] own = new float[HumanJoints.Count];
        Quaternion[] before = [.. Enumerable.Repeat(Quaternion.Identity, HumanJoints.Count)];
        Quaternion[] now = [.. before];
        now[HumanJoints.IndexOf(HumanJoints.ShinL)] = Quaternion.FromAxisAngle(Vector3.UnitX, MathHelper.DegreesToRadians(13f));

        Assert.True(MotionMeasures.Over(own, before, now).Degrees > MotionMeasures.Jerk);
    }

    [Theory]
    [InlineData(45f)]
    [InlineData(-90f)]
    [InlineData(90f)]
    [InlineData(179f)]
    public void ATurnOnTheSpotStepsOneFootAfterTheOtherAndIsOverInSixTenths(float degrees)
    {
        MotionCourse course = new();
        course.Run(1f);
        course.Facing = degrees;
        bool[] stepped = new bool[2];
        for (int frame = 0; frame < 36; frame++)
        {
            ActorPose pose = course.Step();
            bool left = MotionRig.Sole(pose, true).Min(p => p.Y) > .004f, right = MotionRig.Sole(pose, false).Min(p => p.Y) > .004f;
            Assert.False(left && right, $"both feet are off the ground in frame {frame}");
            stepped[0] |= left;
            stepped[1] |= right;
        }

        Assert.True(stepped[0] && stepped[1], "a foot did not step");
        Vector3[] soles = [.. MotionRig.Sole(course.Pose, true), .. MotionRig.Sole(course.Pose, false)];
        course.Run(.5f);
        Vector3[] later = [.. MotionRig.Sole(course.Pose, true), .. MotionRig.Sole(course.Pose, false)];
        for (int i = 0; i < soles.Length; i++)
        {
            Assert.True((soles[i] - later[i]).Length < .03f, $"a foot still moves by {(soles[i] - later[i]).Length:0.000}");
        }

        // The feet point where the body looks.
        foreach (string foot in (string[])[HumanJoints.FootL, HumanJoints.FootR])
        {
            Vector3 toes = (course.Pose.Joints[HumanJoints.IndexOf(foot)] * course.Pose.ModelMatrix).Row2.Xyz;
            float off = MathF.IEEERemainder(MathHelper.RadiansToDegrees(MathF.Atan2(toes.X, toes.Z)) - degrees, 360f);
            Assert.InRange(off, -15f, 15f);
        }
    }

    // A server correction of 2 units over .1 s takes the planted feet along; the same way at a pace the figure could
    // have gone leaves them in the world.
    [Theory]
    [InlineData(2f, .1f, true)]
    [InlineData(.2f, .1f, false)]
    public void OnlyAFastCorrectionCarriesThePlantedFeet(float far, float seconds, bool carried)
    {
        MotionRig rig = new(new MadeUpMoves());
        rig.Run(.5f);
        Vector3[] before = [MotionRig.Sole(rig.Pose, true)[0], MotionRig.Sole(rig.Pose, false)[0]];
        for (int i = 0; i < (int)MathF.Round(seconds / Frame); i++)
        {
            rig.Facts = rig.Facts with { Position = rig.Facts.Position + new Vector3(far * Frame / seconds, 0f, 0f) };
            rig.Step();
        }

        float[] moved = [(MotionRig.Sole(rig.Pose, true)[0] - before[0]).X, (MotionRig.Sole(rig.Pose, false)[0] - before[1]).X];
        if (carried)
        {
            Assert.All(moved, way => Assert.InRange(way, far * .9f, far * 1.1f));
        }
        else
        {
            // One foot may already step after the body; the other stands where it stood.
            Assert.InRange(moved.Min(MathF.Abs), 0f, .01f);
        }
    }

    // legs: led. One actor whose legs an action has, solved stage by stage as ActionSlot will set it up.
    private sealed class Skill
    {
        private readonly MadeUpMoves _clips = new();
        private readonly HumanMotionState _state;
        private ActorMotionInputs _facts = new(
            new ActorKey(ActorKind.LocalPlayer, 0), "someone", new Vector3(0f, .5f, 0f), Vector3.UnitZ, Vector3.Zero,
            MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false);
        private float _time = -1f;

        public Skill()
        {
            _state = new HumanMotionState(_clips, _facts.Actor);
            for (int i = 0; i < 30; i++)
            {
                Step(Vector3.Zero);
            }
        }

        public ActorPose Pose => _state.Pose;

        public void Cast() => _time = 0f;

        public void Step(Vector3 velocity)
        {
            _facts = _facts with
            {
                Velocity = velocity, MoveIntent = velocity != Vector3.Zero, Position = _facts.Position + (velocity * Frame),
            };
            if (_time >= 0f)
            {
                _state.LegsClip = _clips.Find(MadeUpMoves.Led);
                _state.LegsSeconds = _time;
                _time += Frame;
            }

            HumanMotion.Solve(_state, in _facts, Frame);
        }
    }

    [Theory]
    [InlineData(.64f)]
    [InlineData(1.72f)]
    public void ALedFootStaysWhereItStandsAndLandsWhereTheVelocityLeads(float speed)
    {
        Skill skill = new();
        skill.Cast();
        MotionMeasures.Slide slide = new(skill.Pose);
        float start = skill.Pose.ModelMatrix.Row3.Z, ahead = 0f;
        for (int frame = 0; frame < 55; frame++)
        {
            // It sets off along +Z and turns to +X half way through.
            skill.Step(speed * (frame < 25 ? Vector3.UnitZ : Vector3.UnitX));
            slide.Add(skill.Pose);
            foreach (bool left in (bool[])[true, false])
            {
                ahead = MathF.Max(ahead, MotionRig.Sole(skill.Pose, left)[1].X - skill.Pose.ModelMatrix.Row3.X);
            }
        }

        output.WriteLine($"{speed}: slides {slide.Share(speed):P1}, ahead {ahead:0.000}, went {skill.Pose.ModelMatrix.Row3.Z - start:0.00}");
        Assert.True(slide.Share(speed) < .12f, $"a planted foot slides {slide.Share(speed):P1}");
        Assert.True(slide.Lowest >= -.005f, $"a sole sinks to {slide.Lowest}");

        // After the turn a foot lands ahead of the body on the new way, the further the faster it goes. The clip alone
        // keeps it .054 to the side.
        Assert.True(ahead > .05f + (speed * .1f), $"no foot lands ahead: {ahead}");
    }
}
