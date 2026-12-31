using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 10 of a frame: each half joint takes half the final turn of the joint whose pivot it shares.
internal static class HelperJoints
{
    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        foreach (HumanHalfJoint half in HumanJoints.Halves)
        {
            Quaternion whole = state.Turns[half.Follows];
            float sign = whole.W < 0f ? -1f : 1f;
            state.Turns[half.Joint] = new Quaternion(sign * whole.X, sign * whole.Y, sign * whole.Z, (sign * whole.W) + 1f).Normalized();
        }
    }
}
