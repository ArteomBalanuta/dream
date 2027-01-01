using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 7 of a frame: the reaction to a hit, over whatever the body does, and the red flash that goes with it. It
// never touches the legs.
internal static class HitLayer
{
    private const float ReactionSeconds = .32f;
    private const float SoonestAgain = .15f;

    // In which a reaction that runs makes way for the next one.
    private const float LeaveSeconds = .08f;

    // A blow from further round than this is one from the side, and than that one from behind.
    private const float FrontEdge = 45f;
    private const float BackEdge = 135f;

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        if (state.Fresh)
        {
            state.HitSerial = inputs.HitSerial;
            state.HitAge = float.PositiveInfinity;
        }

        state.HitAge += seconds;
        state.HitClipAge += seconds;
        state.LastHitClipAge += seconds;
        if (inputs.HitSerial != state.HitSerial)
        {
            state.HitSerial = inputs.HitSerial;
            state.HitFrom = inputs.HitFrom;
            if (state.HitAge >= SoonestAgain)
            {
                state.HitAge = 0f;
                (state.LastHitClip, state.LastHitClipAge) = (state.HitClip, state.HitClipAge);
                (state.HitClip, state.HitClipAge) = (ClipOf(state), 0f);
            }
        }

        state.HitFlash = state.HitAge < ReactionSeconds ? 1f - (state.HitAge / ReactionSeconds) : 0f;
        if (!inputs.IsAlive)
        {
            state.HitClip = state.LastHitClip = -1;
            return;
        }

        float present = Rotations.Smoothstep(1f - (state.HitClipAge / LeaveSeconds));
        Show(state, ref state.LastHitClip, state.LastHitClipAge, present);
        Show(state, ref state.HitClip, state.HitClipAge, 1f);
    }

    private static void Show(HumanMotionState state, ref int clip, float age, float weight)
    {
        if (clip >= 0 && (age >= state.Clips.Length(clip) || weight <= 0f))
        {
            clip = -1;
        }

        AdditiveClip.Add(state, clip, age, weight, 0f);
    }

    private static int ClipOf(HumanMotionState state)
    {
        Vector3 from = state.HitFrom;
        if (from.Xz.LengthSquared < 1e-6f)
        {
            return state.Moves.HitFront;
        }

        float degrees = Rotations.Degrees(Rotations.Wrap(MathF.Atan2(from.X, from.Z) - state.Yaw));
        return MathF.Abs(degrees) <= FrontEdge ? state.Moves.HitFront
            : MathF.Abs(degrees) >= BackEdge ? state.Moves.HitBack
            : degrees > 0f ? state.Moves.HitLeft
            : state.Moves.HitRight;
    }
}
