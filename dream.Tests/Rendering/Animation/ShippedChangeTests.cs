using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Rendering.ActorAnimation;

// Every change among idle, the gaits, air and death on the shipped clips, at 8 phases of the first (AC-7, 8, 9).
public sealed class ShippedChangeTests(ITestOutputHelper output)
{
    private static readonly (string Name, float Speed, float Way)[] Movements =
    [
        ("idle", 0f, 0f),
        ("forward-walk", .64f, 0f), ("forward-run", 1.72f, 0f), ("forward-sprint", 4f, 0f),
        ("left-walk", .64f, 90f), ("left-run", 1.72f, 90f), ("left-sprint", 4f, 90f),
        ("back-walk", .64f, 180f), ("back-run", 1.72f, 180f), ("back-sprint", 4f, 180f),
        ("right-walk", .64f, -90f), ("right-run", 1.72f, -90f), ("right-sprint", 4f, -90f),
    ];

    public static TheoryData<string> Firsts => [.. Movements.Select(m => m.Name)];

    [Theory]
    [MemberData(nameof(Firsts))]
    public void NoChangeFromThisMovementJerksOrSlips(string first)
    {
        (_, float speed, float way) = Movements.Single(m => m.Name == first);
        float[] before = new float[HumanJoints.Count];
        float cycle = MotionMeasures.Steady(ShippedClips.Library, before, speed, way);
        List<string> wrong = [];
        float worstJerk = 0f, worstStart = 0f, worstTurn = 0f;
        foreach ((string name, float nextSpeed, float nextWay) in Movements)
        {
            if (name == first)
            {
                continue;
            }

            float[] own = [.. before];
            MotionMeasures.Steady(ShippedClips.Library, own, nextSpeed, nextWay);
            (float over, string where, float slipped) = Change(speed, way, cycle, own, c => c.Go(nextSpeed, nextWay));
            bool startOrStop = speed == 0f || nextSpeed == 0f;
            worstJerk = MathF.Max(worstJerk, over);
            worstStart = MathF.Max(worstStart, startOrStop ? slipped : 0f);
            worstTurn = MathF.Max(worstTurn, startOrStop ? 0f : slipped);
            if (over > MotionMeasures.Jerk)
            {
                wrong.Add($"to {name}: {over:0.0} degrees beyond the clips, {where}");
            }

            float most = startOrStop ? MotionMeasures.StartSlip : MotionMeasures.TurnSlip;
            if (slipped > most)
            {
                wrong.Add($"to {name}: the carrying foot slips {slipped:0.000}, limit {most}");
            }
        }

        // Into the air and into death, whose own steps are those of their clips.
        foreach ((string name, Action<MotionCourse> change, string[] clips) in (ReadOnlySpan<(string, Action<MotionCourse>, string[])>)
            [
                ("a jump", c => c.Jump(), ["jump-takeoff", "jump-rise", "jump-fall", "jump-land"]),
                ("death", c => c.Facts = c.Facts with { IsAlive = false }, ["die-back"]),
            ])
        {
            float[] own = [.. before];
            foreach (string clip in clips)
            {
                Widen(own, clip);
            }

            (float over, string where, _) = Change(speed, way, cycle, own, change);
            worstJerk = MathF.Max(worstJerk, over);
            if (over > MotionMeasures.Jerk)
            {
                wrong.Add($"to {name}: {over:0.0} degrees beyond the clips, {where}");
            }
        }

        output.WriteLine($"{first}: {worstJerk:0.0} degrees, slips {worstStart:0.000} at starts and stops, {worstTurn:0.000} at turns");
        Assert.True(wrong.Count == 0, $"from {first}: {string.Join("; ", wrong)}");
    }

    // A late snapshot of a remote player changes the speed in one frame: a lock pulled too far lets go over some frames,
    // and what the legs cannot keep out of the ground the hips do.
    [Theory]
    [MemberData(nameof(Firsts))]
    public void ASpeedThatJumpsInOneFrameNeitherJerksNorSinks(string first)
    {
        (_, float speed, float way) = Movements.Single(m => m.Name == first);
        float[] before = new float[HumanJoints.Count];
        float cycle = MotionMeasures.Steady(ShippedClips.Library, before, speed, way);
        List<string> wrong = [];
        float worst = 0f, lowest = 0f;
        foreach ((string name, float nextSpeed, float nextWay) in Movements)
        {
            float[] own = [.. before];
            MotionMeasures.Steady(ShippedClips.Library, own, nextSpeed, nextWay);
            float deepest = 0f;
            (float over, string where, _) = Change(speed, way, cycle, own, AtOnce, pose => deepest = MathF.Min(
                deepest, MotionRig.Sole(pose, true).Concat(MotionRig.Sole(pose, false)).Min(point => point.Y)));
            (worst, lowest) = (MathF.Max(worst, over), MathF.Min(lowest, deepest));
            if (over > MotionMeasures.Jerk || deepest < ShippedLimitTests.Below)
            {
                wrong.Add($"to {name}: {over:0.0} degrees beyond the clips, {where}; a sole at {deepest:0.0000}");
            }

            void AtOnce(MotionCourse course)
            {
                course.Go(nextSpeed, nextWay);
                course.Facts = course.Facts with { Velocity = new Vector3(course.Wanted.X, 0f, course.Wanted.Y) };
            }
        }

        output.WriteLine($"{first}: {worst:0.0} degrees, the lowest sole at {lowest:0.0000}");
        Assert.True(wrong.Count == 0, $"from {first}: {string.Join("; ", wrong)}");
    }

    // The idle's variations come after 8 to 20 seconds of standing.
    [Fact]
    public void TheIdleAndItsVariationsChangeWithoutAJump()
    {
        float[] own = new float[HumanJoints.Count];
        foreach (string clip in (string[])["idle", "idle-shift", "idle-look", "idle-roll"])
        {
            Widen(own, clip);
        }

        MotionCourse course = ShippedClips.Course();
        course.Run(1f);
        Quaternion[] before = MotionRig.Turns(course.Pose);
        HashSet<string> played = [];
        for (int frame = 0; frame < 90 * 60; frame++)
        {
            ActorPose pose = course.Step();
            played.Add(pose.Report.Clip);
            Quaternion[] now = MotionRig.Turns(pose);
            (float over, int joint) = MotionMeasures.Over(own, before, now);
            Assert.True(over <= MotionMeasures.Jerk, $"{over:0.0} degrees at {HumanJoints.Names[joint]}, frame {frame}, {pose.Report.Clip}");
            before = now;
        }

        output.WriteLine(string.Join(", ", played));
        Assert.True(played.Count > 1, "no variation came in 90 s");
    }

    // A foot that stands before a change of direction stands after it (AC-9).
    [Theory]
    [InlineData(90f, -90f)]
    [InlineData(-90f, 90f)]
    [InlineData(0f, -90f)]
    [InlineData(-90f, 0f)]
    [InlineData(180f, -90f)]
    [InlineData(-90f, 180f)]
    public void AFootThatStandsBeforeAChangeStandsAfterIt(float from, float to)
    {
        float[] steps = new float[HumanJoints.Count];
        float cycle = MotionMeasures.Steady(ShippedClips.Library, steps, 1.72f, from);
        for (int eighth = 0; eighth < 8; eighth++)
        {
            MotionCourse course = At(eighth), twin = At(eighth);
            bool[] stood = Standing(course);
            Standing(twin);

            // A foot at the end of its stance lifts without any change: the twin that goes on says which one does.
            bool[] goesOn = Standing(twin);
            course.Go(1.72f, to);
            bool[] stands = Standing(course);
            for (int foot = 0; foot < 2; foot++)
            {
                Assert.True(!stood[foot] || !goesOn[foot] || stands[foot], $"foot {foot} lifts at phase {eighth}/8");
            }
        }

        MotionCourse At(int eighth)
        {
            MotionCourse course = ShippedClips.Course();
            course.Go(1.72f, from);
            course.Run(1.5f + (eighth * cycle / 8f));
            return course;
        }
    }

    // Whether each foot is on the ground and keeps its place through the next two frames.
    private static bool[] Standing(MotionCourse course)
    {
        Vector3[][] before = [MotionRig.Sole(course.Step(), true), MotionRig.Sole(course.Pose, false)];
        Vector3[][] now = [MotionRig.Sole(course.Step(), true), MotionRig.Sole(course.Pose, false)];
        return
        [
            .. Enumerable.Range(0, 2).Select(foot => Enumerable.Range(0, 4).Any(point =>
                now[foot][point].Y < MotionMeasures.OnGround && before[foot][point].Y < MotionMeasures.OnGround
                && (now[foot][point] - before[foot][point]).Xz.Length < .004f)),
        ];
    }

    private static (float Over, string Where, float Slipped) Change(
        float speed, float way, float cycle, float[] own, Action<MotionCourse> change,
        Action<ActorPose>? look = null)
    {
        float worst = 0f, slipped = 0f;
        string where = string.Empty;
        for (int eighth = 0; eighth < 8; eighth++)
        {
            MotionCourse course = ShippedClips.Course();
            course.Go(speed, way);
            course.Run(1.5f + (eighth * (cycle > 0f ? cycle : 4f) / 8f));
            Quaternion[] before = MotionRig.Turns(course.Pose);
            MotionMeasures.Slide slide = new(course.Pose);
            change(course);
            for (int frame = 0; frame < 60; frame++)
            {
                ActorPose pose = course.Step();
                slide.Add(pose);
                look?.Invoke(pose);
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

        return (worst, where, slipped);
    }

    // The largest turn of each joint in one frame of a clip at its own speed.
    private static void Widen(float[] largest, string name)
    {
        HumanClipLibrary clips = ShippedClips.Library;
        int clip = clips.Find(name);
        Assert.Equal(name, clips.NameOf(clip));
        Quaternion[] a = new Quaternion[HumanJoints.Count], b = new Quaternion[HumanJoints.Count];
        for (float time = 0f; time < clips.Length(clip); time += 1f / 240f)
        {
            clips.Sample(clip, time, a, out _);
            clips.Sample(clip, time + (1f / 60f), b, out _);
            for (int joint = 0; joint < a.Length; joint++)
            {
                largest[joint] = MathF.Max(largest[joint], MotionRig.Degrees(a[joint], b[joint]));
            }
        }

        // Half joints are not keyed; they move at half the rate of the joint they follow.
        foreach (HumanHalfJoint half in HumanJoints.Halves)
        {
            largest[half.Joint] = MathF.Max(largest[half.Joint], largest[half.Follows] / 2f);
        }
    }
}
