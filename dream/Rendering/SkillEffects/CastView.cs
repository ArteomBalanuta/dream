using Dream.Rendering.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

// One cast as the effects see it: the only file of them that knows the form of RunningCast.
public readonly record struct CastView(
    int Serial,
    int CasterActorId,
    bool IsLocal,
    string SkillKey,
    float AgeSeconds,
    ReadOnlyMemory<float> Marks,
    Vector3 Direction,
    Vector3? Target,
    Vector3 Feet,
    float EndedAtSeconds,
    float BodyStopsAtSeconds)
{
    public static CastView From(in RunningCast cast) => new(
        cast.Serial, cast.CasterActorId, cast.IsLocal, cast.SkillKey, cast.AgeSeconds, cast.Marks,
        cast.Direction, cast.Target, cast.Origin, cast.EndedAtSeconds, cast.BodyStopsAtSeconds);
}
