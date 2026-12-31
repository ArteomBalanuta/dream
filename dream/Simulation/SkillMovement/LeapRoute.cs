using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillMovement;

// The way of a leap, behind LandingCheck.ForLeap.
internal static class LeapRoute
{
    public static LandingResult Find(Map map, Vector3 body, Vector3 point, float range, SkillFigureSet figures, int ownActorId) =>
        throw new NotImplementedException();
}
