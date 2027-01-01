using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillMovement;

// The size of a player's body in the world, a box of 1 m.
internal static class BodySpace
{
    public const float HalfHeight = 0.5f;
    public const float HalfWidth = 0.5f;

    public static Vector3 FeetOf(Vector3 centre) => centre with { Y = centre.Y - HalfHeight };
}
