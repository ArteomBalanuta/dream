using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// What the cloth of one actor is told in one frame.
internal readonly ref struct ClothFrame
{
    // The figure's, as drawn, radians.
    public required float Yaw { get; init; }

    // Rig units the actor went since the last frame.
    public required Vector3 Moved { get; init; }

    // World units per second.
    public required Vector3 Velocity { get; init; }

    // Every joint in rig space.
    public required ReadOnlySpan<Quaternion> WorldTurns { get; init; }

    public required ReadOnlySpan<Vector3> WorldPlaces { get; init; }
}

// Cloaks, skirts and wings as chains of points that trail the body.
internal static class ClothSim
{
    // Writes the local turns of the cloth joints, and no others.
    public static void Advance(ClothState cloth, in ClothFrame frame, float seconds, Span<Quaternion> turns)
    {
    }
}
