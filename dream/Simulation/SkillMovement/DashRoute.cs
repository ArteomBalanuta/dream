using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillMovement;

// The way of a dash: straight ahead at the height of the take-off. It reads neither the map nor the figures yet.
internal static class DashRoute
{
    // direction: horizontal and of length 1. step: 0 at the take-off, steps at the end of the way.
    public static Vector3 PlaceAt(Vector3 from, Vector3 direction, float distance, int step, int steps)
    {
        return from + (direction * (distance * step / steps));
    }
}
