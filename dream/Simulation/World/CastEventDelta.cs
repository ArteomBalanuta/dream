using OpenTK.Mathematics;
using Dream.Simulation.Content;

namespace Dream.Simulation.World;

// A skill cast, replicated so other clients can draw it (protocol v22, trailing "castEvents").
// Presentation only: nothing in the simulation reads it, it is not sequenced and no checksum covers
// it. Origin is the server's cast origin and Direction its resolved, unnormalised cast direction;
// Range is the skill definition's range.
// Protocol v24: SkillKey names the skill, StartTick with ActorId names the cast, and Target is the
// checked place on the ground of a skill that has one.
public readonly record struct CastEventDelta(
    int ActorId,
    SkillKind Kind,
    Vector3 Origin,
    Vector3 Direction,
    float Range,
    string? SkillKey = null,
    ulong StartTick = 0,
    Vector3? Target = null);
