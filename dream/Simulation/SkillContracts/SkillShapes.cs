using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using OpenTK.Mathematics;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillContracts;

public enum StrikeArea : byte { None, Ball, Cone, Lane }

public readonly record struct StrikeShape(
    StrikeArea Area,
    Vector3 Centre,        // Ball, Cone: the middle. Lane: its beginning
    Vector3 Direction,     // horizontal, length 1; zero for a Ball
    float Inner,           // Lane: metres along Direction where it begins
    float Outer,           // Ball, Cone: radius. Lane: where it ends
    float HalfWidth,       // Lane only
    float HalfHeight,      // Lane only: how far a target may lie above or below Centre
    float MinDot);         // Cone only

// Eye: the caster's eye now, or where it was at the release for wave, bolts and ring.
// PreviousEye: before the body's last step, used by Dash Strike only. Target: the checked place of Falling Star.
public readonly record struct StrikePlace(Vector3 Eye, Vector3 PreviousEye, Vector3 Direction, Vector3 Target);

// Which area a skill strikes at which age. Pure and allocation-free: the server, the pictures and the previews ask
// the same functions. Ages are ticks from the start of the cast and come from the marks of the skill.
public static class SkillShapes
{
    public const int MaxBolts = 8;

    // How far behind the front a wave and a bolt still hit, so that an enemy walking in does not step over the edge.
    private const float WaveSlack = 0.5f;
    private const float BoltSlack = 0.25f;

    // Keeps the middle line of an outermost bolt inside the whole of a fan despite rounding.
    private const float FanRounding = 1e-6f;

    // A horizontal direction shorter than this has none, as for the server's cone.
    private const double MinDirectionSquared = 0.0001;

    // What strikes at this age. False: nothing does. Multishot: ask once per bolt, 0 .. skill.Bolts - 1; else bolt 0.
    public static bool TryStrike(SkillDefinition skill, int age, in StrikePlace place, int bolt, out StrikeShape shape)
    {
        shape = default;
        if (bolt < 0 || (skill.Kind != SkillKind.BoltFan && bolt != 0) || !IsFinite(place) ||
            !StrikesAt(skill, age))
        {
            return false;
        }

        switch (skill.Kind)
        {
            case SkillKind.MeleeArc:
                return TryCone(place.Eye, place.Direction, skill.Range, MinDot(skill.ArcDegrees), out shape);

            case SkillKind.MeleeSpin:
            case SkillKind.LeapStrike:
                shape = Ball(place.Eye, skill.Radius);
                return true;

            case SkillKind.FallingStar:
                shape = Ball(place.Target + Vector3.UnitY, skill.Radius);
                return true;

            case SkillKind.RingBurst:
                shape = Ball(place.Eye, RingRadius(skill, age));
                return true;

            case SkillKind.GroundWave:
                return TryLane(
                    skill, place.Eye, place.Direction,
                    WaveFront(skill, age - 1f) - WaveSlack, WaveFront(skill, age), out shape);

            case SkillKind.DashStrike:
                return TryDashStep(skill, place, out shape);

            case SkillKind.BoltFan:
                if (bolt >= BoltCount(skill) || !TryBoltDirection(skill, place.Direction, bolt, out Vector3 along))
                {
                    return false;
                }

                return TryLane(
                    skill, place.Eye, along,
                    BoltDistance(skill, age - 1f) - BoltSlack, BoltDistance(skill, age), out shape);

            default:
                return false;
        }
    }

    // Everything the skill can reach from there, whenever; for pictures and previews. War Cry: false.
    // A fan is the cone of its middle lines: it leaves out the width of the lanes.
    public static bool TryWhole(SkillDefinition skill, in StrikePlace place, out StrikeShape shape)
    {
        shape = default;
        if (!IsFinite(place) || !EverStrikes(skill))
        {
            return false;
        }

        switch (skill.Kind)
        {
            case SkillKind.MeleeArc:
                return TryCone(place.Eye, place.Direction, skill.Range, MinDot(skill.ArcDegrees), out shape);

            case SkillKind.BoltFan:
                return TryCone(
                    place.Eye, place.Direction, skill.Range,
                    MathF.Max(MinDot(skill.SpreadDegrees) - FanRounding, -1f), out shape);

            case SkillKind.MeleeSpin:
            case SkillKind.LeapStrike:
            case SkillKind.RingBurst:
                shape = Ball(place.Eye, skill.Radius);
                return true;

            case SkillKind.FallingStar:
                shape = Ball(place.Target + Vector3.UnitY, skill.Radius);
                return true;

            case SkillKind.GroundWave:
                return TryLane(skill, place.Eye, place.Direction, -WaveSlack, skill.Range, out shape);

            case SkillKind.DashStrike:
                float half = skill.Width * 0.5f;
                return TryLane(skill, place.Eye, place.Direction, -half, skill.Range + half, out shape);

            default:
                return false;
        }
    }

    // slack widens every edge but the angle of a cone.
    public static bool Contains(in StrikeShape shape, Vector3 point, float slack = 0f)
    {
        if (!IsFinite(point) || !IsFinite(shape.Centre) || !float.IsFinite(slack))
        {
            return false;
        }

        switch (shape.Area)
        {
            case StrikeArea.Ball:
            {
                float radius = shape.Outer + slack;
                return radius >= 0f && (point - shape.Centre).LengthSquared <= radius * radius;
            }

            case StrikeArea.Cone:
            {
                float radius = shape.Outer + slack;
                return radius >= 0f &&
                    EnemyRegistry.TryMeasureArc(shape.Centre, shape.Direction, radius, shape.MinDot, point, out _);
            }

            case StrikeArea.Lane:
            {
                Vector3 offset = point - shape.Centre;
                float along = (offset.X * shape.Direction.X) + (offset.Z * shape.Direction.Z);
                float across = (offset.Z * shape.Direction.X) - (offset.X * shape.Direction.Z);
                return along >= shape.Inner - slack && along <= shape.Outer + slack &&
                    MathF.Abs(across) <= shape.HalfWidth + slack && MathF.Abs(offset.Y) <= shape.HalfHeight + slack;
            }

            default:
                return false;
        }
    }

    // Whirlwind, Leap Slam, Falling Star, Frost Nova, Cleave; else 0.
    public static float HitRadius(SkillDefinition skill) => skill.Kind switch
    {
        SkillKind.MeleeSpin or SkillKind.LeapStrike or SkillKind.FallingStar or SkillKind.RingBurst => skill.Radius,
        SkillKind.MeleeArc => skill.Range,
        _ => 0f
    };

    // Metres from the caster; 0 before the strike, half the width at it, the range from the wave's end on.
    public static float WaveFront(SkillDefinition skill, float age)
    {
        int strike = skill.Timing.TickOf(SkillMarkKind.Strike);
        int end = skill.Timing.TickOf(SkillMarkKind.WaveEnd);
        if (skill.Kind != SkillKind.GroundWave || !float.IsFinite(age) || strike < 0 || end < 0 || age < strike)
        {
            return 0f;
        }

        if (age >= end)
        {
            return skill.Range;
        }

        float start = MathF.Min(skill.Width * 0.5f, skill.Range);
        return start + ((skill.Range - start) * ((age - strike) / (end - strike)));
    }

    // Frost Nova; 0 before the burst.
    public static float RingRadius(SkillDefinition skill, float age)
    {
        int strike = skill.Timing.TickOf(SkillMarkKind.Strike);
        int full = skill.Timing.TickOf(SkillMarkKind.RingFull);
        if (skill.Kind != SkillKind.RingBurst || !float.IsFinite(age) || strike < 0 || full < 0 || age < strike)
        {
            return 0f;
        }

        return age >= full ? skill.Radius : skill.Radius * ((age - strike) / (full - strike));
    }

    // 0 at the release, the range after the flight.
    public static float BoltDistance(SkillDefinition skill, float age)
    {
        int release = skill.Timing.TickOf(SkillMarkKind.Release);
        if (skill.Kind != SkillKind.BoltFan || !float.IsFinite(age) || release < 0 || age <= release)
        {
            return 0f;
        }

        float flown = age - release;
        return flown >= skill.FlightTicks ? skill.Range : skill.Range * (flown / skill.FlightTicks);
    }

    // Left to right; returns how many: as many of the fan as the span holds.
    public static int BoltDirections(SkillDefinition skill, Vector3 direction, Span<Vector3> into)
    {
        int count = Math.Min(BoltCount(skill), into.Length);
        for (int i = 0; i < count; i++)
        {
            if (!TryBoltDirection(skill, direction, i, out into[i]))
            {
                return 0;
            }
        }

        return count;
    }

    private static int BoltCount(SkillDefinition skill) =>
        skill.Kind == SkillKind.BoltFan ? Math.Clamp(skill.Bolts, 0, MaxBolts) : 0;

    // bolt: 0 .. BoltCount - 1, from left to right.
    private static bool TryBoltDirection(SkillDefinition skill, Vector3 direction, int bolt, out Vector3 along)
    {
        along = default;
        if (!TryFlatten(direction, out Vector3 forward) || !float.IsFinite(skill.SpreadDegrees))
        {
            return false;
        }

        int count = BoltCount(skill);
        float degrees = count > 1 ? (skill.SpreadDegrees * ((float)bolt / (count - 1))) - (skill.SpreadDegrees * 0.5f) : 0f;
        float angle = MathHelper.DegreesToRadians(degrees);
        Vector3 right = new(-forward.Z, 0f, forward.X);
        along = (forward * MathF.Cos(angle)) + (right * MathF.Sin(angle));
        return true;
    }

    // The ticks of the plan's table. A mark the skill lacks is -1 and strikes at no age.
    private static bool StrikesAt(SkillDefinition skill, int age)
    {
        if (age < 0)
        {
            return false;
        }

        SkillTiming timing = skill.Timing;
        switch (skill.Kind)
        {
            case SkillKind.MeleeArc:
                int begin = timing.TickOf(SkillMarkKind.StrikeBegin);
                return begin >= 0 && age >= begin && age < timing.TickOf(SkillMarkKind.StrikeEnd);

            case SkillKind.MeleeSpin:
                foreach (SkillMark mark in timing.Marks.Span)
                {
                    if (mark.Kind == SkillMarkKind.Strike && mark.Tick == age)
                    {
                        return true;
                    }
                }

                return false;

            case SkillKind.LeapStrike:
                return age == timing.TickOf(SkillMarkKind.Arrive);

            case SkillKind.GroundWave:
                return Between(timing, SkillMarkKind.Strike, SkillMarkKind.WaveEnd, age);

            case SkillKind.DashStrike:
                return Between(timing, SkillMarkKind.Depart, SkillMarkKind.Arrive, age);

            case SkillKind.BoltFan:
                int release = timing.TickOf(SkillMarkKind.Release);
                return release >= 0 && age > release && age - release <= skill.FlightTicks;

            case SkillKind.FallingStar:
                return age == timing.TickOf(SkillMarkKind.Impact);

            case SkillKind.RingBurst:
                return Between(timing, SkillMarkKind.Strike, SkillMarkKind.RingFull, age);

            default:
                return false;
        }
    }

    // Both ends included.
    private static bool Between(SkillTiming timing, SkillMarkKind first, SkillMarkKind last, int age)
    {
        int from = timing.TickOf(first);
        return from >= 0 && age >= from && age <= timing.TickOf(last);
    }

    private static bool EverStrikes(SkillDefinition skill)
    {
        if (skill.Kind == SkillKind.BoltFan && BoltCount(skill) == 0)
        {
            return false;
        }

        // A bolt first strikes the tick after its mark.
        foreach (SkillMark mark in skill.Timing.Marks.Span)
        {
            if (StrikesAt(skill, mark.Tick) || StrikesAt(skill, mark.Tick + 1))
            {
                return true;
            }
        }

        return false;
    }

    // Along the body's last step, at the height of the eye now, half a width longer at both ends. A body that stood
    // still or was taken back is covered too.
    private static bool TryDashStep(SkillDefinition skill, in StrikePlace place, out StrikeShape shape)
    {
        shape = default;
        if (!TryFlatten(place.Direction, out Vector3 forward))
        {
            return false;
        }

        Vector3 from = new(place.PreviousEye.X, place.Eye.Y, place.PreviousEye.Z);
        float step = ((place.Eye.X - from.X) * forward.X) + ((place.Eye.Z - from.Z) * forward.Z);
        float half = skill.Width * 0.5f;
        return TryLane(skill, from, forward, MathF.Min(0f, step) - half, MathF.Max(0f, step) + half, out shape);
    }

    private static StrikeShape Ball(Vector3 centre, float radius) =>
        new(StrikeArea.Ball, centre, Vector3.Zero, 0f, radius, 0f, 0f, 0f);

    private static bool TryCone(Vector3 centre, Vector3 direction, float radius, float minDot, out StrikeShape shape)
    {
        if (!TryFlatten(direction, out Vector3 forward))
        {
            shape = default;
            return false;
        }

        shape = new StrikeShape(StrikeArea.Cone, centre, forward, 0f, radius, 0f, 0f, minDot);
        return true;
    }

    private static bool TryLane(
        SkillDefinition skill, Vector3 from, Vector3 direction, float inner, float outer, out StrikeShape shape)
    {
        if (!TryFlatten(direction, out Vector3 forward))
        {
            shape = default;
            return false;
        }

        shape = new StrikeShape(StrikeArea.Lane, from, forward, inner, outer, skill.Width * 0.5f, skill.Height, 0f);
        return true;
    }

    // As AuthoritativeCombatResolver computes it for Cleave.
    private static float MinDot(float degrees) =>
        Math.Clamp(MathF.Cos(MathHelper.DegreesToRadians(degrees * 0.5f)), -1f, 1f);

    // In double: the square of a far direction overflows a float.
    private static bool TryFlatten(Vector3 direction, out Vector3 flat)
    {
        double x = direction.X;
        double z = direction.Z;
        double squared = (x * x) + (z * z);
        if (!IsFinite(direction) || squared <= MinDirectionSquared)
        {
            flat = default;
            return false;
        }

        double length = Math.Sqrt(squared);
        flat = new Vector3((float)(x / length), 0f, (float)(z / length));
        return true;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool IsFinite(in StrikePlace place) =>
        IsFinite(place.Eye) && IsFinite(place.PreviousEye) && IsFinite(place.Direction) && IsFinite(place.Target);
}
