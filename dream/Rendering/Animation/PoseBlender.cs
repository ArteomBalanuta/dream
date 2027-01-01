using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 2 of a frame: cross-fades of whole poses.
internal static class PoseBlender
{
    // The rows of "blends" in contracts/clip_format.json; a test compares them.
    public const float IdleToGaitSeconds = .2f;
    public const float GaitToIdleSeconds = .2f;
    public const float IdleToGaitPhase = .67f;
    public const float IdleToGaitRightPhase = .17f;
    public const float GaitSeconds = .25f;
    public const float ReversalSeconds = .25f;
    public const float ReversalDegrees = 100f;
    public const float LandingRunSeconds = .16f;
    public const float LandingRunPhase = .02f;
    public const float TakeOffSeconds = .18f;
    public const float FallSeconds = .2f;
    public const float LandingSeconds = .12f;
    public const float LandingOutSeconds = .2f;
    public const float DeathSeconds = .18f;

    // How much longer a fade takes for the arms.
    public const float ArmFade = 1.7f;

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        Sample(state, state.Clip, state.Turns, out state.Pelvis);
        state.FadeAge += seconds;
        if (state.Fading)
        {
            if (!state.FromFrozen)
            {
                Sample(state, state.FromClip, state.From, out state.FromPelvis);
            }

            float weight = Weight(state);
            for (int joint = 0; joint < state.Turns.Length; joint++)
            {
                state.Turns[joint] = Between(state.From[joint], state.Turns[joint], weight);
            }

            state.Pelvis = Vector3.Lerp(state.FromPelvis, state.Pelvis, weight);
        }

        state.Turns.CopyTo(state.Shown, 0);
        state.ShownPelvis = state.Pelvis;
    }

    // How much of the newest clip is shown, smoothstep over the fade.
    public static float Weight(HumanMotionState state)
    {
        if (!state.Fading)
        {
            return 1f;
        }

        float t = state.FadeAge / state.FadeSeconds;
        return t * t * (3f - (2f * t));
    }

    private static void Sample(HumanMotionState state, int clip, Quaternion[] turns, out Vector3 pelvis)
    {
        if (clip < 0)
        {
            Array.Fill(turns, Quaternion.Identity);
            pelvis = Vector3.Zero;
            return;
        }

        state.Clips.Sample(clip, state.ClipSeconds(clip), turns, out pelvis);
    }

    // The shorter way round.
    private static Quaternion Between(Quaternion from, Quaternion to, float weight)
    {
        if (Vector3.Dot(from.Xyz, to.Xyz) + (from.W * to.W) < 0f)
        {
            to = new Quaternion(-to.X, -to.Y, -to.Z, -to.W);
        }

        return Quaternion.Slerp(from, to, weight);
    }
}
