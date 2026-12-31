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

    private const float RigToWorld = HumanFigure.TargetWorldHeight / HumanFigure.RestHeight;

    public static void Solve(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        // Stage 0: reset check.
        Vector2 step = inputs.Position.Xz - state.LastPosition.Xz;
        if (state.Fresh
            || !string.Equals(state.Identity, inputs.Identity, StringComparison.Ordinal)
            || inputs.Discontinuity
            || seconds > LongestSeconds
            || step.Length > LongestStep
            || (inputs.IsAlive && !state.WasAlive))
        {
            state.StartFresh();
        }

        // Stage 1: drawn step.
        seconds = MathF.Min(seconds, LongestSeconds);
        state.Step = state.Fresh ? 0f : step.Length;
        state.Speed = inputs.Velocity.Xz.Length;
        state.Identity = inputs.Identity;
        state.LastPosition = inputs.Position;
        state.WasAlive = inputs.IsAlive;
        if (inputs.Facing.Xz.LengthSquared > 1e-6f)
        {
            state.Yaw = MathF.Atan2(inputs.Facing.X, inputs.Facing.Z);
        }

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
        int clip = state.Clip;
        ActorAnimationReport report = new(
            clip < 0 ? string.Empty : state.Clips.NameOf(clip),
            state.Phase,
            clip < 0 ? 0f : state.IsGait(clip) ? state.Speed / state.Clips.Speed(clip) : 1f,
            null,
            0f,
            0f);
        state.Pose.Publish(in model, state.HitFlash, !inputs.IsAlive, false, in report);
    }
}
