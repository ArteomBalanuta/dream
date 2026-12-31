using Dream.Simulation.Content;
using Dream.Simulation.World;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillContracts;

// Why a cast is refused. The order is the order of the checks: the first that fails is the answer, on both sides.
public enum CastRefusal : byte
{
    None, UnknownSkill, Dead, NotInCombat, BadAim, StillCasting, OnCooldown, FullHealth, NotEnoughMana,
    OutOfRange, NoGround, NoSight, NotOpenAbove, NotStanding, TooHigh, TooDeep, NoRoom, Flying, TooLate
}

public readonly record struct CastAim(Vector3? Direction, Vector3? Target);

public readonly record struct CastFacts(
    SkillDefinition? Skill, bool IsAlive, bool InCombatMode, bool Locked, bool CooldownReady,
    int CurrentMana, bool FullHealth, Vector3 Body, Vector3 Eye, Vector3 Facing);

public static class CastChecks
{
    public const float RangeTolerance = LandingCheck.RangeTolerance;

    // Everything but places. Also gives the direction to cast in: horizontal, length 1.
    public static CastRefusal Check(in CastFacts facts, in CastAim aim, out Vector3 direction) =>
        throw new NotImplementedException();

    // Falling Star: range, ground, sight and open sky. place is the ground there. Costs up to three rays;
    // call it only after Check said None, or while aiming.
    public static CastRefusal CheckStarPlace(
        SkillDefinition skill, Map map, Vector3 body, Vector3 eye, Vector3 target, out Vector3 place) =>
        throw new NotImplementedException();

    public static CastRefusal Of(LandingProblem problem) => throw new NotImplementedException();      // Leap Slam, after Player.CheckLeap

    public static CastRefusal Of(SkillMotionRefusal refusal) => throw new NotImplementedException();

    public static bool NeedsTarget(SkillKind kind) => throw new NotImplementedException();            // LeapStrike, FallingStar

    public static string Say(CastRefusal refusal) => throw new NotImplementedException();             // "" for None
}
