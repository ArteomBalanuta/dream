using Dream.Simulation.Content;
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

    // What strikes at this age. False: nothing does. Multishot: ask once per bolt, 0 .. skill.Bolts - 1; else bolt 0.
    public static bool TryStrike(SkillDefinition skill, int age, in StrikePlace place, int bolt, out StrikeShape shape) =>
        throw new NotImplementedException();

    // Everything the skill can reach from there, whenever; for pictures and previews. War Cry: false.
    // A fan is the cone of its middle lines: it leaves out the width of the lanes.
    public static bool TryWhole(SkillDefinition skill, in StrikePlace place, out StrikeShape shape) =>
        throw new NotImplementedException();

    // slack widens every edge but the angle of a cone.
    public static bool Contains(in StrikeShape shape, Vector3 point, float slack = 0f) =>
        throw new NotImplementedException();

    // Whirlwind, Leap Slam, Falling Star, Frost Nova, Cleave; else 0.
    public static float HitRadius(SkillDefinition skill) => throw new NotImplementedException();

    // Metres from the caster; 0 before the strike, half the width at it, the range from the wave's end on.
    public static float WaveFront(SkillDefinition skill, float age) => throw new NotImplementedException();

    // Frost Nova; 0 before the burst.
    public static float RingRadius(SkillDefinition skill, float age) => throw new NotImplementedException();

    // 0 at the release, the range after the flight.
    public static float BoltDistance(SkillDefinition skill, float age) => throw new NotImplementedException();

    // Left to right; returns how many: as many of the fan as the span holds.
    public static int BoltDirections(SkillDefinition skill, Vector3 direction, Span<Vector3> into) =>
        throw new NotImplementedException();
}
