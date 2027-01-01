using Dream.Rendering.Contracts;

namespace Dream.Rendering.Animation;

// Stage 2 of a frame: chooses idle or the gait, starts the fade between them and runs their clocks. Every
// direction of travel uses the forward walk, and the dead and the airborne have no clips of their own yet.
internal static class LocomotionSelector
{
    private const string IdleClip = "idle";
    private const string WalkClip = "forward-walk";

    // Moving starts above the one speed and ends below the other, world units per second.
    private const float StartSpeed = .35f;
    private const float EndSpeed = .21f;

    // How long a wanted movement outlasts a body below the end speed. A reversal passes through zero in about
    // .02 s; a body that stands longer is held by a wall, or by a key that moves nothing.
    private const float BridgeSeconds = .15f;

    // The most ground the stride follows, world units per second: a correction does not whirl the legs.
    private const float FastestStride = 6f;

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        state.SlowSeconds = state.Speed < EndSpeed ? state.SlowSeconds + seconds : 0f;
        bool bridged = inputs.MoveIntent && state.SlowSeconds < BridgeSeconds;
        state.Moving = inputs.IsAlive
            && (state.Moving ? bridged || state.Speed >= EndSpeed : state.Speed > StartSpeed);

        IHumanClips clips = state.Clips;
        int walk = clips.Find(WalkClip);
        bool gait = state.Moving && state.IsGait(walk);
        int idle = clips.Find(IdleClip);
        int clip = gait ? walk : idle;

        // Idle breathes on under the fade into the walk.
        state.IdleSeconds = state.Fresh ? 0f : state.IdleSeconds + seconds;
        if (idle >= 0 && clips.Loops(idle))
        {
            state.IdleSeconds %= clips.Length(idle);
        }

        if (state.Fresh)
        {
            state.Clip = clip;
            state.GaitPhase = PoseBlender.IdleToGaitPhase;
        }
        else if (clip != state.Clip)
        {
            Change(state, in inputs, clip, gait);
            if (!gait)
            {
                // Idle starts at its beginning when it is shown anew, as "gait-to-idle" has it.
                state.IdleSeconds = seconds;
            }
        }

        int stride = state.IsGait(state.Clip) ? state.Clip
            : state.Fading && !state.FromFrozen && state.IsGait(state.FromClip) ? state.FromClip
            : -1;
        if (stride >= 0)
        {
            float length = clips.Speed(stride) * clips.Length(stride);
            state.GaitPhase = (state.GaitPhase + (MathF.Min(state.Step, FastestStride * seconds) / length)) % 1f;
        }
    }

    private static void Change(HumanMotionState state, in ActorMotionInputs inputs, int clip, bool gait)
    {
        state.FromFrozen = state.Fading;
        if (state.FromFrozen)
        {
            state.Shown.CopyTo(state.From, 0);
            state.FromPelvis = state.ShownPelvis;
        }
        else
        {
            state.FromClip = state.Clip;
        }

        state.Clip = clip;
        state.FadeAge = 0f;
        state.FadeSeconds = gait ? PoseBlender.IdleToGaitSeconds : PoseBlender.GaitToIdleSeconds;
        if (gait)
        {
            // Idle rests on one leg, so the other one steps out; to the right it is the other way round.
            float travel = MathF.Atan2(inputs.Velocity.X, inputs.Velocity.Z) - state.Yaw;
            float degrees = OpenTK.Mathematics.MathHelper.RadiansToDegrees(MathF.IEEERemainder(travel, MathF.Tau));
            state.GaitPhase = degrees is >= -135f and <= -45f
                ? PoseBlender.IdleToGaitRightPhase
                : PoseBlender.IdleToGaitPhase;
        }
    }
}
