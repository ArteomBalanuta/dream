using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 4 of a frame: the body leans into starts and stops, and into turns of its travel. The pelvis tilts least; the
// feet stay where they are.
internal static class LeanLayer
{
    private const float Lag = .1f;

    // Degrees for each world unit per second squared, and the most: along the travel and across it.
    private const float AlongEach = .85f, MostAlong = 9f;
    private const float AcrossEach = 1f, MostAcross = 7.5f;

    private const float LeastDegrees = .02f;

    // The share of the lean each joint of the trunk shows, from the pelvis to the head.
    private static readonly float[] Shares = [.45f, .75f, 1f, .6f, .35f];

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        Vector2 change = state.Fresh || seconds <= 0f
            ? Vector2.Zero
            : (inputs.Velocity.Xz - state.LastVelocity.Xz) / seconds;
        state.LastVelocity = inputs.Velocity;
        if (state.Airborne || !inputs.IsAlive)
        {
            change = Vector2.Zero;
        }

        state.Acceleration += (change - state.Acceleration) * Rotations.Follow(seconds, Lag);
        (float sin, float cos) = MathF.SinCos(state.TravelYaw);
        float along = (state.Acceleration.X * sin) + (state.Acceleration.Y * cos);
        float across = (state.Acceleration.X * cos) - (state.Acceleration.Y * sin);
        along = Math.Clamp(along * AlongEach, -MostAlong, MostAlong);
        across = Math.Clamp(across * AcrossEach, -MostAcross, MostAcross);
        if (MathF.Abs(along) + MathF.Abs(across) < LeastDegrees)
        {
            return;
        }

        // The way of the lean in the figure's own axes: forward is a turn about +X, to the left one about -Z.
        (sin, cos) = MathF.SinCos(Rotations.Wrap(state.TravelYaw - state.Yaw));
        float forward = (along * cos) - (across * sin), left = (along * sin) + (across * cos);
        Vector3 lean = new(Rotations.Radians(forward), 0f, -Rotations.Radians(left));
        Span<Quaternion> turns = stackalloc Quaternion[Trunk.Count];
        for (int i = 0; i < turns.Length; i++)
        {
            turns[i] = Rotations.FromVector(lean * Shares[i]);
        }

        Trunk.Turn(state, turns);
        Trunk.Clamp(state);
    }
}
