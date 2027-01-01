using Dream.Rendering.Contracts;

namespace Dream.Rendering.Animation;

// Stage 7 of a frame: the reaction to a hit. There is no hit clip yet, so only the red flash follows it.
internal static class HitLayer
{
    private const float ReactionSeconds = .32f;
    private const float SoonestAgain = .15f;

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        if (state.Fresh)
        {
            state.HitSerial = inputs.HitSerial;
            state.HitAge = float.PositiveInfinity;
        }

        state.HitAge += seconds;
        if (inputs.HitSerial != state.HitSerial)
        {
            state.HitSerial = inputs.HitSerial;
            if (state.HitAge >= SoonestAgain)
            {
                state.HitAge = 0f;
            }
        }

        state.HitFlash = state.HitAge < ReactionSeconds ? 1f - (state.HitAge / ReactionSeconds) : 0f;
    }
}
