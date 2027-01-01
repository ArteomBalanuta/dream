using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Skills;

// Where a cast of the own player goes.
internal static class SkillAim
{
    // Keeps rounding inside the server's tolerance for the range.
    private const float RangeMargin = 0.05f;

    // The point, or the farthest one towards it that is in range; a point that is no number gives the feet.
    public static Vector3 ClampToRange(Vector3 feet, Vector3 point, float range) =>
        LandingCheck.MoveIntoRange(feet, point, MathF.Max(0f, range - RangeMargin));

    // Horizontal, length 1. As the server does it (CastChecks): less than 1 cm away on the ground there is no way
    // to take a direction from, and the facing counts.
    public static Vector3 DirectionTo(Vector3 feet, Vector3 point, Vector3 facing)
    {
        Vector3 way = point - feet;
        way.Y = 0f;
        return CastWire.Flatten(way.LengthSquared > 0.0001f ? way : facing);
    }
}
