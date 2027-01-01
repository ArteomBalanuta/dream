using Dream.Assets;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// Motion on the two shipped clips, through the system that reads a folder.
public sealed class ShippedMotionTests
{
    private const float WalkSpeed = .64f;

    private static readonly ActorKey Actor = new(ActorKind.RemotePlayer, 3);

    [Fact]
    public void ABrokenClipIsLoggedOnce_AndTheOthersPlay()
    {
        string root = Directory.CreateTempSubdirectory("dream-motion-").FullName;
        try
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, "clips", "human")).FullName;
            File.Copy(AssetPaths.Animation(Path.Combine("clips", "human", "idle.glb")), Path.Combine(folder, "idle.glb"));
            File.WriteAllText(Path.Combine(folder, "forward-walk.glb"), "no clip");
            List<string> log = [];

            Walker walker = new(new ActorMotionSystem(root, line => { lock (log) { log.Add(line); } }));
            walker.Speed = WalkSpeed;
            for (int i = 0; i < 30; i++)
            {
                walker.Step();
            }

            Assert.Equal("idle", walker.Pose.Report.Clip);
            lock (log)
            {
                Assert.Contains("forward-walk", Assert.Single(log), StringComparison.Ordinal);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void APlantedFootSlidesLessThanEightPercent_AndNoSoleSinks()
    {
        Walker walker = Walker.OnShippedClips(out HumanClipLibrary clips);
        int walk = clips.Find("forward-walk");
        walker.Speed = WalkSpeed;
        for (int i = 0; i < 120; i++)
        {
            walker.Step(1f / 120f);
        }

        float[] slid = new float[2], travelled = new float[2];
        Vector3[][] before = [MotionRig.Sole(walker.Pose, true), MotionRig.Sole(walker.Pose, false)];
        float phaseBefore = walker.Pose.Report.Phase;
        for (int i = 0; i < 480; i++)
        {
            ActorPose pose = walker.Step(1f / 120f);
            Assert.Equal("forward-walk", pose.Report.Clip);
            float phase = pose.Report.Phase;
            for (int foot = 0; foot < 2; foot++)
            {
                Vector3[] now = MotionRig.Sole(pose, foot == 0);
                Assert.True(now.Min(point => point.Y) >= -.005f, $"a sole sinks to {now.Min(point => point.Y)}");
                if (clips.InContact(walk, foot, phaseBefore) && clips.InContact(walk, foot, phase))
                {
                    // The point the foot stands on: heel, ball or tip as it rolls.
                    int on = Enumerable.Range(0, now.Length).MinBy(point => before[foot][point].Y);
                    slid[foot] += (now[on] - before[foot][on]).Xz.Length;
                    travelled[foot] += WalkSpeed / 120f;
                }

                before[foot] = now;
            }

            phaseBefore = phase;
        }

        for (int foot = 0; foot < 2; foot++)
        {
            Assert.True(travelled[foot] > .5f, $"foot {foot} stands over {travelled[foot]:0.###} only");
            Assert.True(
                slid[foot] < .08f * travelled[foot], $"foot {foot} slid {slid[foot]:0.####} of {travelled[foot]:0.###}");
        }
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
        Walker walker = Walker.OnShippedClips(out HumanClipLibrary clips);
        int idle = clips.Find("idle"), walk = clips.Find("forward-walk");
        float[] own = OwnSteps(clips, idle, walk);
        int Frames(int clip) => (int)MathF.Round(clips.Length(clip) / MotionRig.Frame);

        // Set off at this eighth of the idle, stop at this eighth of the stride.
        for (int i = 0; i < 30 + (eighth * Frames(idle) / 8); i++)
        {
            walker.Step();
        }

        List<Quaternion[]> frames = [MotionRig.Turns(walker.Pose)];
        walker.Speed = WalkSpeed;
        for (int i = 0; i < 60 + (eighth * Frames(walk) / 8); i++)
        {
            frames.Add(MotionRig.Turns(walker.Step()));
        }

        walker.Speed = 0f;
        for (int i = 0; i < 30; i++)
        {
            frames.Add(MotionRig.Turns(walker.Step()));
        }

        Assert.Equal("idle", walker.Pose.Report.Clip);
        for (int frame = 1; frame < frames.Count; frame++)
        {
            for (int joint = 0; joint < HumanJoints.Count; joint++)
            {
                float step = MotionRig.Degrees(frames[frame - 1][joint], frames[frame][joint]);
                Assert.True(step - own[joint] <= 12f, $"frame {frame}: {HumanJoints.Names[joint]} turns {step:0.#}");
            }
        }
    }

    private static float[] OwnSteps(HumanClipLibrary clips, int idle, int walk)
    {
        float[] largest = new float[HumanJoints.Count];
        Quaternion[] a = new Quaternion[HumanJoints.Count], b = new Quaternion[HumanJoints.Count];
        foreach (int clip in (int[])[idle, walk])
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

    // One actor on flat ground.
    private sealed class Walker
    {
        private readonly ActorMotionSystem _system;

        private ActorMotionInputs _facts = new(
            Actor, "someone", new Vector3(0f, .5f, 0f), Vector3.UnitZ, Vector3.Zero,
            MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false);

        public Walker(ActorMotionSystem system)
        {
            _system = system;
            Assert.True(SpinWait.SpinUntil(() => system.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
            Step();
        }

        public float Speed { get; set; }

        public ActorPose Pose
        {
            get
            {
                Assert.True(_system.TryGet(Actor, out ActorPose? pose));
                return pose!;
            }
        }

        // The library is the one the system reads, opened a second time to ask it about the clips.
        public static Walker OnShippedClips(out HumanClipLibrary clips)
        {
            HumanClipLibrary library = new(AssetPaths.Animation(Path.Combine("clips", "human")), Assert.Fail);
            Assert.True(SpinWait.SpinUntil(() => library.Pending == 0, TimeSpan.FromSeconds(30)), "clips still load");
            clips = library;
            string animations = Path.GetDirectoryName(AssetPaths.Animation("actions.json"))!;
            return new Walker(new ActorMotionSystem(animations, Assert.Fail));
        }

        public ActorPose Step(float seconds = MotionRig.Frame)
        {
            Vector3 velocity = Vector3.UnitZ * Speed;
            _facts = _facts with
            {
                Velocity = velocity,
                MoveIntent = Speed > 0f,
                Position = _facts.Position + (velocity * seconds),
            };
            _system.Advance([_facts], seconds);
            return Pose;
        }
    }
}
