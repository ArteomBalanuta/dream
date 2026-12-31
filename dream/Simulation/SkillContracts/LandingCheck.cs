using Dream.Simulation.World;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillContracts;

public enum LandingProblem
{
    None,
    Invalid,       // a number that is not finite
    OutOfRange,    // farther than range + RangeTolerance, measured on the ground plane
    OutsideWorld,
    NotOnGround,   // the caster is in the air
    TooHigh,       // more than MaxRise above the caster's feet
    TooDeep,       // more than MaxDrop below them, or no ground at all
    NoRoom         // inside a block, or no room to stand
}

// Place: body centre at the landing. Ground: the point below it, for the mark and for the request.
// Shortened: something is in the way, and Place is the last free one before it. Meaningful only when Problem is None.
public readonly record struct LandingResult(LandingProblem Problem, Vector3 Place, bool Shortened)
{
    public Vector3 Ground => throw new NotImplementedException();
}

public static class LandingCheck
{
    public const float RangeTolerance = 0.25f;
    public const float MaxRise = 1.2f;
    public const float MaxDrop = 3f;

    // point: a place on the ground. body: the caster's body centre now.
    public static LandingResult ForLeap(
        Map map, Vector3 body, Vector3 point, float range, SkillFigureSet figures, int ownActorId) =>
        throw new NotImplementedException();

    // The farthest point in range in the same direction; height unchanged. For Falling Star too.
    public static Vector3 MoveIntoRange(Vector3 body, Vector3 point, float range) => throw new NotImplementedException();
}
