using Dream.Assets;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Rendering.ActorAnimation;

// The library of the clips that ship, loaded once for the tests that hold motion's limits on them.
internal static class ShippedClips
{
    private static readonly Lazy<HumanClipLibrary> Loaded = new(() =>
    {
        HumanClipLibrary clips = new(AssetPaths.Animation(Path.Combine("clips", "human")), Console.Error.WriteLine);
        Assert.True(SpinWait.SpinUntil(() => clips.Pending == 0, TimeSpan.FromSeconds(30)), "clips still load");
        return clips;
    });

    public static HumanClipLibrary Library => Loaded.Value;

    // One actor who has stood long enough to be at rest.
    public static MotionCourse Course(float seconds = 1f / 60f, IHumanClips? clips = null) =>
        new(clips ?? Library) { Seconds = seconds };
}

// Steady movement, standing, turns and landings on the shipped clips (AC-5, AC-6, AC-10).
public sealed class ShippedLimitTests(ITestOutputHelper output)
{
    private const float Frame = 1f / 60f;

    // How far above and below the ground a planted sole may be, world units.
    private const float Above = .010f;
    internal const float Below = -.005f;

    [Theory]
    [InlineData(.35f)]
    [InlineData(.64f)]
    [InlineData(1.2f)]
    [InlineData(1.72f)]
    [InlineData(2.8f)]
    [InlineData(4f)]
    public void InSixteenDirectionsThePlantedFootNeitherSlidesNorLeavesTheGround(float speed)
    {
        List<string> wrong = [];
        for (int i = 0; i < 16; i++)
        {
            (float share, float lowest, int standing) = Steady(ShippedClips.Library, speed, i * 22.5f);
            output.WriteLine($"{i * 22.5f} degrees: {share:P1}, lowest {lowest:0.0000}, stands {standing}");
            if (share >= .08f || lowest < Below || standing <= (speed > 3f ? 20 : speed > 1.2f ? 40 : 100))
            {
                wrong.Add($"{i * 22.5f} degrees: slides {share:P1}, lowest {lowest:0.0000}, stands {standing} of 120 frames");
            }
        }

        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    [Fact]
    public void StandingTheSolesAreOnTheGround()
    {
        MotionCourse course = ShippedClips.Course();
        course.Run(1f);
        for (int frame = 0; frame < 600; frame++)
        {
            AssertOnTheGround(course.Step(), $"frame {frame}");
        }
    }

    [Theory]
    [InlineData(45f)]
    [InlineData(-45f)]
    [InlineData(90f)]
    [InlineData(-90f)]
    [InlineData(179f)]
    public void ATurnOnTheSpotIsOverInSixTenths_AndThePlantedFootIsStill(float degrees)
    {
        MotionCourse course = ShippedClips.Course();
        course.Run(1f);
        course.Facing = degrees;
        Vector3[][] before = Soles(course.Pose);
        for (int frame = 0; frame < 36; frame++)
        {
            Vector3[][] now = Soles(course.Step());
            bool left = Lowest(now[0]) > Above, right = Lowest(now[1]) > Above;
            Assert.False(left && right, $"both feet are off the ground in frame {frame}");
            for (int foot = 0; foot < 2; foot++)
            {
                Assert.True(Lowest(now[foot]) >= Below, $"a sole sinks to {Lowest(now[foot]):0.0000} in frame {frame}");

                // A foot that stays down: its stillest point has not gone.
                if (Lowest(now[foot]) < MotionMeasures.OnGround && Lowest(before[foot]) < MotionMeasures.OnGround)
                {
                    float went = Enumerable.Range(0, 4)
                        .Where(p => now[foot][p].Y < MotionMeasures.OnGround && before[foot][p].Y < MotionMeasures.OnGround)
                        .Select(p => (now[foot][p] - before[foot][p]).Xz.Length).DefaultIfEmpty(0f).Min();
                    Assert.True(went < .006f, $"planted foot {foot} goes {went:0.0000} in frame {frame}");
                }
            }

            before = now;
        }

        Vector3[][] settled = Soles(course.Pose);
        course.Run(.5f);
        Vector3[][] later = Soles(course.Pose);
        for (int foot = 0; foot < 2; foot++)
        {
            for (int point = 0; point < 4; point++)
            {
                float moves = (settled[foot][point] - later[foot][point]).Length;
                Assert.True(moves < .03f, $"foot {foot} still moves by {moves:0.000} after .6 s");
            }
        }

        AssertOnTheGround(course.Pose, "after the turn");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(.64f)]
    [InlineData(1.72f)]
    [InlineData(4f)]
    public void AfterALandingNoSoleSinks_AndTheSolesStandOnTheGround(float speed)
    {
        MotionCourse course = ShippedClips.Course();
        course.Run(.5f);
        course.Go(speed);
        course.Run(1f);
        course.Jump();
        bool left = false;
        int down = 0;
        for (int frame = 0; frame < 120; frame++)
        {
            ActorPose pose = course.Step();
            left |= course.Facts.Position.Y > .8f;
            if (!left || course.Facts.Position.Y > .5f)
            {
                continue;
            }

            down++;
            Vector3[][] soles = Soles(pose);
            Assert.True(MathF.Min(Lowest(soles[0]), Lowest(soles[1])) >= Below, $"a sole sinks in frame {frame}");
            if (speed == 0f)
            {
                AssertOnTheGround(pose, $"frame {frame}");
            }
        }

        Assert.True(down > 20, $"on the ground again for {down} frames only");
    }

    // In a strafe the feet point up to 60 degrees and more away from where they stand in the idle.
    [Theory]
    [InlineData(90f)]
    [InlineData(-90f)]
    public void AFootThatHasFarToTurnWhenTheBodyStopsStandsAsInTheIdle(float way)
    {
        MotionCourse course = ShippedClips.Course();
        course.Run(2f);
        float[] idle = Headings(course.Pose);
        float farthest = 0f;
        List<string> wrong = [];
        for (int late = 0; late < 60; late += 4)
        {
            course = ShippedClips.Course();
            course.Go(1.72f, way);
            course.Run(1.5f + (late / 60f));
            float[] moving = Headings(course.Pose);
            course.Go(0f);
            course.Facts = course.Facts with { Velocity = Vector3.Zero };
            course.Run(1f);
            float[] stands = Headings(course.Pose);
            for (int foot = 0; foot < 2; foot++)
            {
                farthest = MathF.Max(farthest, Apart(moving[foot], idle[foot]));
                if (Apart(stands[foot], idle[foot]) is var apart and > 3f)
                {
                    wrong.Add($"stopped {late} frames later: foot {foot} stands {apart:0.0} degrees off");
                }
            }
        }

        output.WriteLine($"the farthest foot had {farthest:0} degrees to turn");
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
        Assert.True(farthest > 55f, $"no foot had far to turn, the farthest {farthest:0} degrees");
    }

    private static (float Share, float Lowest, int Standing) Steady(IHumanClips clips, float speed, float way)
    {
        MotionCourse course = new(clips);

        // A gait starts above .35, so the slowest is reached from a little faster.
        course.Go(speed + .05f, way);
        course.Run(.3f);
        course.Go(speed, way);
        course.Run(1.2f);
        MotionMeasures.Slide slide = new(course.Pose);
        int standing = 0;
        for (int frame = 0; frame < 120; frame++)
        {
            standing += slide.Add(course.Step()) ? 1 : 0;
        }

        return (slide.Share(speed), slide.Lowest, standing);
    }

    private static Vector3[][] Soles(ActorPose pose) => [MotionRig.Sole(pose, true), MotionRig.Sole(pose, false)];

    // Where each foot points, from the heel to the tip, in degrees about the vertical.
    private static float[] Headings(ActorPose pose) =>
        [.. Soles(pose).Select(sole => MathHelper.RadiansToDegrees(MathF.Atan2(sole[3].X - sole[0].X, sole[3].Z - sole[0].Z)))];

    private static float Apart(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, 360f));

    // Heights are over the ground under the actor, which the course keeps at 0 in the world.
    private static float Lowest(Vector3[] sole) => sole.Min(point => point.Y);

    private static void AssertOnTheGround(ActorPose pose, string when)
    {
        Vector3[][] soles = Soles(pose);
        foreach (Vector3[] sole in soles)
        {
            Assert.True(Lowest(sole) is >= Below and <= Above, $"{when}: a sole is at {Lowest(sole):0.0000}");
        }
    }
}
