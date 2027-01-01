using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillMovement;

// The way of a leap, behind LandingCheck.ForLeap. It reads neither the map nor the figures yet: every point in range is
// reached, whatever the map holds.
internal static class LeapRoute
{
    public static LandingResult Find(Map map, Vector3 body, Vector3 point, float range, SkillFigureSet figures, int ownActorId)
    {
        if (!float.IsFinite(body.X) || !float.IsFinite(body.Y) || !float.IsFinite(body.Z) ||
            !float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z) || !float.IsFinite(range))
        {
            return new LandingResult(LandingProblem.Invalid, default, false);
        }

        double x = (double)point.X - body.X;
        double z = (double)point.Z - body.Z;
        return Math.Sqrt((x * x) + (z * z)) > (double)range + LandingCheck.RangeTolerance
            ? new LandingResult(LandingProblem.OutOfRange, default, false)
            : new LandingResult(LandingProblem.None, point + new Vector3(0f, 0.5f, 0f), false);
    }

    // The arc: a free throw on the flat, which rises 4.9 * T * T / 4. A higher landing adds its height evenly, so the
    // body starts faster; a lower one with the square, so it rises as on the flat and falls faster. Either way it
    // lands on its step. step: 0 at the take-off, steps at the landing.
    public static Vector3 PlaceAt(Vector3 from, Vector3 to, int step, int steps, float tickSeconds)
    {
        float s = (float)step / steps;
        float time = steps * tickSeconds;
        float height = to.Y - from.Y;
        float rise = (4.9f * time * time * s * (1f - s)) + (height * (height >= 0f ? s : s * s));
        return new Vector3(from.X + ((to.X - from.X) * s), from.Y + rise, from.Z + ((to.Z - from.Z) * s));
    }
}
