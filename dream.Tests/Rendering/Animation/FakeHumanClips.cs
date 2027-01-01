using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.ActorAnimation;

// Two made-up clips. The walk moves a planted foot back exactly as far as the body goes forward, so any slide
// a test measures comes from the motion code.
internal sealed class FakeHumanClips : IHumanClips
{
    public const int Idle = 0;
    public const int Walk = 1;
    public const float IdleSeconds = 4f;
    public const float WalkSeconds = 1f;
    public const float WalkSpeed = .64f;

    // Rig units in one world unit.
    public const float RigPerWorld = HumanFigure.RestHeight / HumanFigure.TargetWorldHeight;

    public const float Stride = WalkSpeed * WalkSeconds * RigPerWorld;

    private static readonly string[] Names = ["idle", "forward-walk"];

    public int Pending { get; set; }

    public bool HasIdle { get; set; } = true;

    public bool HasWalk { get; set; } = true;

    public int Find(string name)
    {
        int clip = Array.IndexOf(Names, name);
        bool there = clip == Idle ? HasIdle : clip == Walk && HasWalk;
        return there ? clip : -1;
    }

    public string NameOf(int clip) => Names[clip];

    public float Length(int clip) => clip == Walk ? WalkSeconds : IdleSeconds;

    public float Speed(int clip) => clip == Walk ? WalkSpeed : 0f;

    public float Direction(int clip) => 0f;

    public float Landing(int clip) => 0f;

    public float StanceShare(int clip) => clip == Walk ? .5f : 1f;

    public bool LegsLed(int clip) => false;

    public bool Loops(int clip) => true;

    public bool InContact(int clip, int foot, float phase) => clip != Walk || (phase + (foot * .5f)) % 1f < .5f;

    public void Sample(int clip, float seconds, Span<Quaternion> turns, out Vector3 pelvis)
    {
        turns.Fill(Quaternion.Identity);
        float phase = seconds / Length(clip) % 1f;
        float wave = MathF.Sin(MathF.Tau * phase);
        if (clip == Idle)
        {
            Set(turns, HumanJoints.Spine1, Vector3.UnitY, .05f * wave);
            Set(turns, HumanJoints.UpperarmL, Vector3.UnitZ, .7f);
            Set(turns, HumanJoints.UpperarmR, Vector3.UnitZ, -.7f);
            pelvis = new Vector3(.01f, 0f, 0f);
            return;
        }

        Set(turns, HumanJoints.UpperarmL, Vector3.UnitX, .4f * wave);
        Set(turns, HumanJoints.UpperarmR, Vector3.UnitX, -.4f * wave);
        Set(turns, HumanJoints.ForearmL, Vector3.UnitX, -.6f);
        Leg(turns, phase, HumanJoints.ThighL, HumanJoints.ShinL, HumanJoints.FootL);
        Leg(turns, (phase + .5f) % 1f, HumanJoints.ThighR, HumanJoints.ShinR, HumanJoints.FootR);
        pelvis = Vector3.Zero;
    }

    // Stance in the first half, from a quarter stride ahead to a quarter behind; then the swing with a bent knee.
    private static void Leg(Span<Quaternion> turns, float phase, string thigh, string shin, string foot)
    {
        const float Quarter = Stride / 4f;
        float along;
        float bend = 0f;
        if (phase < .5f)
        {
            along = Quarter * (1f - (4f * phase));
        }
        else
        {
            float swing = (phase - .5f) * 2f;
            along = Quarter * ((2f * swing * swing * (3f - (2f * swing))) - 1f);
            bend = MathF.Sin(MathF.PI * swing);
        }

        // Where the ankle hangs below the hip at rest: down 1.135, back .03.
        const float Down = 1.135f;
        const float Back = .03f;
        float radius = MathF.Sqrt((Down * Down) + (Back * Back));

        // The stride lies evenly about the hip, so both feet stand equally high when they change over.
        float angle = MathF.Asin(-along / radius) - MathF.Atan(Back / Down);
        Set(turns, thigh, Vector3.UnitX, angle);
        Set(turns, shin, Vector3.UnitX, bend);
        Set(turns, foot, Vector3.UnitX, -(angle + bend));
    }

    private static void Set(Span<Quaternion> turns, string joint, Vector3 axis, float radians) =>
        turns[HumanJoints.IndexOf(joint)] = Quaternion.FromAxisAngle(axis, radians);
}

// One actor on flat ground, moved as the simulation would move it, and the system that solves it.
internal sealed class MotionRig
{
    public const float Frame = 1f / 60f;

    public ActorMotionInputs Facts = new(
        new ActorKey(ActorKind.RemotePlayer, 3), "someone", new Vector3(0f, .5f, 0f), Vector3.UnitZ, Vector3.Zero,
        MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false);

    private readonly IHumanClips _clips;

    public MotionRig(IHumanClips? clips = null)
    {
        _clips = clips ?? new FakeHumanClips();
        System = new ActorMotionSystem(_clips);
    }

    // The two made-up clips, of a rig that has them.
    public FakeHumanClips Clips => (FakeHumanClips)_clips;

    public ActorMotionSystem System { get; }

    public ActorPose Pose => Solved(Facts.Actor);

    public ActorPose Solved(ActorKey actor)
    {
        Xunit.Assert.True(System.TryGet(actor, out ActorPose? pose), $"no pose for {actor}");
        return pose!;
    }

    // Degrees from the facing, positive to the figure's left.
    public void Move(float speed, float degrees = 0f)
    {
        Vector3 forward = Facts.Facing.Normalized();
        Vector3 left = Vector3.Cross(Vector3.UnitY, forward);
        (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(degrees));
        Facts = Facts with { Velocity = ((forward * cos) + (left * sin)) * speed, MoveIntent = speed > 0f };
    }

    public ActorPose Step(float seconds = Frame)
    {
        Facts = Facts with { Position = Facts.Position + (Facts.Velocity * seconds) };
        System.Advance([Facts], seconds);
        Facts = Facts with { Discontinuity = false };
        return Pose;
    }

    public void Run(float duration, float seconds = Frame)
    {
        for (int i = 0; i < (int)MathF.Round(duration / seconds); i++)
        {
            Step(seconds);
        }
    }

    // A joint's turn against its parent, read back from the matrices.
    public static Quaternion Turn(ActorPose pose, int joint)
    {
        Quaternion own = pose.Joints[joint].ExtractRotation();
        int parent = HumanJoints.Parents[joint];
        return parent < 0 ? own : (pose.Joints[parent].ExtractRotation().Inverted() * own).Normalized();
    }

    public static Quaternion[] Turns(ActorPose pose) => [.. Enumerable.Range(0, HumanJoints.Count).Select(j => Turn(pose, j))];

    public static float Degrees(Quaternion before, Quaternion after)
    {
        Quaternion step = before.Inverted() * after;
        return MathHelper.RadiansToDegrees(2f * MathF.Atan2(step.Xyz.Length, MathF.Abs(step.W)));
    }

    // Heel, inner ball, outer ball and tip of a foot in the world.
    public static Vector3[] Sole(ActorPose pose, bool left)
    {
        float side = left ? 1f : -1f;
        (string Joint, float X, float Z)[] points =
        [
            (left ? HumanJoints.FootL : HumanJoints.FootR, .155f, -.08f),
            (left ? HumanJoints.ToeL : HumanJoints.ToeR, .12f, .13f),
            (left ? HumanJoints.ToeL : HumanJoints.ToeR, .215f, .13f),
            (left ? HumanJoints.ToeL : HumanJoints.ToeR, .17f, .18f),
        ];
        return
        [
            .. points.Select(p =>
            {
                int joint = HumanJoints.IndexOf(p.Joint);
                Vector3 local = new Vector3(side * p.X, 0f, p.Z) - HumanJoints.RestPositions[joint];
                return Vector3.TransformPosition(local, pose.Joints[joint] * pose.ModelMatrix);
            }),
        ];
    }
}
