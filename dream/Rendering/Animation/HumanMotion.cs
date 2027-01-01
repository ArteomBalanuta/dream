using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// One frame of one human actor: the reset check, the drawn step, the stages in their fixed order, and the
// matrices. Each stage reads what the one before it left in the state.
internal static class HumanMotion
{
    // A longer frame, or a longer time without one, starts the figure fresh.
    public const float LongestSeconds = .25f;

    // A longer drawn step is a jump to another place.
    private const float LongestStep = 3f;

    // The most of one tick's way at the fastest stride that later frames still take.
    public const float MostOwed = LocomotionSelector.FastestStride / 64f;

    // A drawn correction faster than this carries feet and cloth along, world units per second.
    private const float FastestCorrection = 6f;

    // The figure takes the facing at once. The hips stay behind and catch up by at most 14 degrees in a frame of 60 Hz,
    // never further behind than the spine can twist.
    private const float MostHipLag = (float)HumanClipLibrary.SpineTwist * MathF.PI / 180f;

    private const float FastestTurn = 840f * MathF.PI / 180f;

    private const float RigToWorld = HumanFigure.TargetWorldHeight / HumanFigure.RestHeight;

    public static void Solve(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        // Stage 0: reset check.
        Vector3 drawn = inputs.Position - state.LastPosition;
        if (state.Fresh
            || !string.Equals(state.Identity, inputs.Identity, StringComparison.Ordinal)
            || inputs.Discontinuity
            || seconds > LongestSeconds
            || drawn.Length > LongestStep
            || (inputs.IsAlive && !state.WasAlive))
        {
            state.StartFresh();
        }

        // Stage 1: drawn step.
        seconds = MathF.Min(seconds, LongestSeconds);
        state.Seconds = seconds;
        state.Step = state.Fresh ? 0f : drawn.Xz.Length;
        state.Moved = state.Fresh ? Vector3.Zero : WithoutCorrection(drawn, inputs.Velocity * seconds, seconds) / RigToWorld;
        state.Speed = inputs.Velocity.Xz.Length;
        state.Identity = inputs.Identity;
        state.LastPosition = inputs.Position;
        state.WasAlive = inputs.IsAlive;
        if (inputs.Facing.Xz.LengthSquared > 1e-6f)
        {
            float turn = Rotations.Wrap(MathF.Atan2(inputs.Facing.X, inputs.Facing.Z) - state.Yaw);
            state.YawStep = state.Fresh ? 0f : turn;
            state.Yaw = Rotations.Wrap(state.Yaw + turn);
        }
        else
        {
            state.YawStep = 0f;
        }

        float behind = Math.Clamp(state.HipLag - state.YawStep, -MostHipLag, MostHipLag);
        state.HipLag = behind - Math.Clamp(behind, -FastestTurn * seconds, FastestTurn * seconds);

        LocomotionSelector.Apply(state, in inputs, seconds);
        PoseBlender.Apply(state, in inputs, seconds);
        StrideTurn.Apply(state, in inputs, seconds);
        LeanLayer.Apply(state, in inputs, seconds);
        OverlayLayer.Apply(state, in inputs, seconds);
        HoldLayer.Apply(state, in inputs, seconds);
        ActionSlot.Apply(state, in inputs, seconds);
        AttackLayer.Apply(state, in inputs, seconds);
        HitLayer.Apply(state, in inputs, seconds);
        HandSolver.Apply(state, in inputs, seconds);
        FootSolver.Apply(state, in inputs, seconds);
        HelperJoints.Apply(state, in inputs, seconds);
        ClothSolver.Apply(state, in inputs, seconds);
        Publish(state, in inputs);
        ContactFeed.Apply(state, in inputs, seconds);
        state.Fresh = false;
    }

    // A server correction moves the whole figure: what would trail behind comes along.
    private static Vector3 WithoutCorrection(Vector3 drawn, Vector3 own, float seconds) =>
        new(
            (drawn.Xz - own.Xz).Length > FastestCorrection * seconds ? own.X : drawn.X,
            MathF.Abs(drawn.Y - own.Y) > FastestCorrection * seconds ? own.Y : drawn.Y,
            (drawn.Xz - own.Xz).Length > FastestCorrection * seconds ? own.Z : drawn.Z);

    // World matrices, sockets and the report.
    private static void Publish(HumanMotionState state, in ActorMotionInputs inputs)
    {
        state.SolveChain();
        Span<Matrix4> joints = state.Pose.WritableJoints;
        for (int joint = 0; joint < joints.Length; joint++)
        {
            Matrix4 matrix = Matrix4.CreateFromQuaternion(state.WorldTurns[joint]);
            matrix.Row3 = new Vector4(state.WorldPlaces[joint], 1f);
            joints[joint] = matrix;
        }

        Span<Matrix4> sockets = state.Pose.WritableSockets;
        for (int socket = 0; socket < sockets.Length; socket++)
        {
            sockets[socket] = HumanJoints.Sockets[socket].Local * joints[HumanJoints.Sockets[socket].Joint];
        }

        Matrix4 model = Matrix4.CreateScale(RigToWorld)
            * Matrix4.CreateRotationY(state.Yaw)
            * Matrix4.CreateTranslation(inputs.Position + HumanFigure.BodyCenterToFootOffset);
        int clip = state.ReportedClip;
        ActorAnimationReport report = new(
            clip < 0 ? string.Empty : state.Clips.NameOf(clip), state.ReportedPhase, state.ReportedRate, null, 0f, state.StrideTurn);
        state.Pose.Publish(in model, state.HitFlash, !inputs.IsAlive, false, in report);
    }
}
