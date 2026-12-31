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

    // The ray down to the ground starts this far above the target and is this long.
    private const float GroundRayLift = 0.5f;
    private const float GroundRayLength = 2f;

    // Sight and open sky are measured from this far above the place.
    private const float PlaceLift = 0.5f;

    // Beyond these no ray is cast: a ray walks every part of the map within its length.
    private const float HeightMargin = 2f;
    private const double MaxSightDistance = 128d;

    // Everything but places. Also gives the direction to cast in: horizontal, length 1. Cleave, Bolt and Mend
    // get theirs back as it is. It is zero with every refusal.
    public static CastRefusal Check(in CastFacts facts, in CastAim aim, out Vector3 direction)
    {
        direction = Vector3.Zero;
        SkillDefinition? skill = facts.Skill;
        if (skill == null)
        {
            return CastRefusal.UnknownSkill;
        }

        if (!facts.IsAlive)
        {
            return CastRefusal.Dead;
        }

        // A heal is cast in any mode and during the lock of another skill.
        bool isHeal = skill.Kind == SkillKind.SelfHeal;
        if (!isHeal && !facts.InCombatMode)
        {
            return CastRefusal.NotInCombat;
        }

        if (!TryAim(skill.Kind, facts, aim, out Vector3 aimed))
        {
            return CastRefusal.BadAim;
        }

        if (!isHeal && facts.Locked)
        {
            return CastRefusal.StillCasting;
        }

        if (!facts.CooldownReady)
        {
            return CastRefusal.OnCooldown;
        }

        if (isHeal && facts.FullHealth)
        {
            return CastRefusal.FullHealth;
        }

        if (facts.CurrentMana < skill.ManaCost)
        {
            return CastRefusal.NotEnoughMana;
        }

        direction = aimed;
        return CastRefusal.None;
    }

    // Falling Star: range, ground, sight and open sky. place is the ground there. Costs up to three rays;
    // call it only after Check said None, or while aiming.
    public static CastRefusal CheckStarPlace(
        SkillDefinition skill, Map map, Vector3 body, Vector3 eye, Vector3 target, out Vector3 place)
    {
        place = Vector3.Zero;
        if (!IsFinite(body) || !IsFinite(eye) || !IsFinite(target))
        {
            return CastRefusal.BadAim;
        }

        // In double: the square of a far point overflows a float.
        double x = (double)target.X - body.X;
        double z = (double)target.Z - body.Z;
        if (Math.Sqrt((x * x) + (z * z)) > (double)skill.Range + RangeTolerance)
        {
            return CastRefusal.OutOfRange;
        }

        if (target.X < 0f || target.X >= map.Width || target.Z < 0f || target.Z >= map.Depth
            || target.Y < -HeightMargin || target.Y > map.Height + HeightMargin)
        {
            return CastRefusal.NoGround;
        }

        Vector3 above = target + new Vector3(0f, GroundRayLift, 0f);
        Cube? ground = map.TryGetFirstSolidCubeAlongRay(above, -Vector3.UnitY, GroundRayLength, includeFloor: true);
        if (ground == null)
        {
            return CastRefusal.NoGround;
        }

        // A top above the start of the ray: the target is inside the cube.
        float top = ground.Position.Y + (ground.Side * 0.5f);
        if (top > above.Y)
        {
            return CastRefusal.NoGround;
        }

        Vector3 landing = new(target.X, top, target.Z);
        Vector3 lifted = landing + new Vector3(0f, PlaceLift, 0f);

        double sightX = (double)lifted.X - eye.X;
        double sightY = (double)lifted.Y - eye.Y;
        double sightZ = (double)lifted.Z - eye.Z;
        if (Math.Sqrt((sightX * sightX) + (sightY * sightY) + (sightZ * sightZ)) > MaxSightDistance)
        {
            return CastRefusal.NoSight;
        }

        Vector3 sight = lifted - eye;
        if (map.TryGetFirstSolidCubeAlongRay(eye, sight, sight.Length) != null)
        {
            return CastRefusal.NoSight;
        }

        if (map.TryGetFirstSolidCubeAlongRay(lifted, Vector3.UnitY, skill.ClearAbove) != null)
        {
            return CastRefusal.NotOpenAbove;
        }

        place = landing;
        return CastRefusal.None;
    }

    // Leap Slam, after Player.CheckLeap.
    public static CastRefusal Of(LandingProblem problem) => problem switch
    {
        LandingProblem.None => CastRefusal.None,
        LandingProblem.OutOfRange => CastRefusal.OutOfRange,
        LandingProblem.OutsideWorld => CastRefusal.NoGround,
        LandingProblem.NotOnGround => CastRefusal.NotStanding,
        LandingProblem.TooHigh => CastRefusal.TooHigh,
        LandingProblem.TooDeep => CastRefusal.TooDeep,
        LandingProblem.NoRoom => CastRefusal.NoRoom,
        _ => CastRefusal.BadAim
    };

    public static CastRefusal Of(SkillMotionRefusal refusal) => refusal switch
    {
        SkillMotionRefusal.None => CastRefusal.None,
        SkillMotionRefusal.Busy => CastRefusal.StillCasting,
        SkillMotionRefusal.Flying => CastRefusal.Flying,
        _ => CastRefusal.BadAim
    };

    // Whether the cast names a place on the ground.
    public static bool NeedsTarget(SkillKind kind) => kind is SkillKind.LeapStrike or SkillKind.FallingStar;

    // The words for the player; "" for None.
    public static string Say(CastRefusal refusal) => refusal switch
    {
        CastRefusal.None => "",
        CastRefusal.UnknownSkill => "Skill rejected: unknown skill.",
        CastRefusal.Dead => "Action rejected because the player is dead.",
        CastRefusal.NotInCombat => "Skill rejected: switch to Combat mode (G).",
        CastRefusal.BadAim => "Skill rejected: invalid aim direction.",
        CastRefusal.StillCasting => "Skill rejected: still casting.",
        CastRefusal.OnCooldown => "Skill rejected: on cooldown.",
        CastRefusal.FullHealth => "Skill rejected: already at full health.",
        CastRefusal.NotEnoughMana => "Skill rejected: not enough mana.",
        CastRefusal.OutOfRange => "Skill rejected: that place is out of range.",
        CastRefusal.NoGround => "Skill rejected: there is no ground there.",
        CastRefusal.NoSight => "Skill rejected: a wall is in the way.",
        CastRefusal.NotOpenAbove => "Skill rejected: something is above that place.",
        CastRefusal.NotStanding => "Skill rejected: you have to stand on the ground.",
        CastRefusal.TooHigh => "Skill rejected: that place is too high.",
        CastRefusal.TooDeep => "Skill rejected: that place is too deep.",
        CastRefusal.NoRoom => "Skill rejected: there is no room to land.",
        CastRefusal.Flying => "Skill rejected: not while flying.",
        CastRefusal.TooLate => "Skill rejected: the cast came too late.",
        _ => "Skill rejected."
    };

    // The direction of a cast: towards the target for a skill that has one, else the given one, else the facing.
    // What a skill does not use is not looked at.
    private static bool TryAim(SkillKind kind, in CastFacts facts, in CastAim aim, out Vector3 direction)
    {
        direction = Vector3.Zero;
        bool asGiven = kind is SkillKind.MeleeArc or SkillKind.RangedBolt or SkillKind.SelfHeal;

        Vector3? wanted = aim.Direction;
        if (NeedsTarget(kind))
        {
            if (aim.Target is not Vector3 target || !IsFinite(target))
            {
                return false;
            }

            Vector3 way = target - facts.Body;
            if (!float.IsFinite(way.LengthSquared))
            {
                return false;
            }

            // Less than 1 cm away on the ground: there is no way to take a direction from.
            way.Y = 0f;
            wanted = way.LengthSquared > 0.0001f ? way : null;
        }

        Vector3 chosen = wanted ?? facts.Facing;
        if (!IsFinite(chosen))
        {
            return false;
        }

        if (!asGiven)
        {
            chosen.Y = 0f;
        }

        float lengthSquared = chosen.LengthSquared;
        if (!float.IsFinite(lengthSquared))
        {
            return false;
        }

        // Cleave, Bolt and Mend pass their facing on unchecked, as the server does.
        if (lengthSquared <= 0.0001f && (!asGiven || wanted != null))
        {
            return false;
        }

        direction = asGiven ? chosen : chosen.Normalized();
        return true;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
