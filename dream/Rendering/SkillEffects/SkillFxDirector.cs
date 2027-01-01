using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

public readonly record struct SkillFxFrame(
    float DeltaSeconds, Vector3 ViewCentre, FxViewBasis Basis, float Night, float Flashes, bool Still, double ClockSeconds);

// Turns the running casts into particles, light, push, sound and held pictures.
public sealed class SkillFxDirector
{
    public const int MaxCasts = 64;
    public const int HeldBudget = 512;

    public SkillFxDirector(ISkillFxStage stage, ISkillFxWorld world)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(world);
    }

    // Once per frame: cues, lights, kick, sound.
    public void Advance(IRunningCasts casts, in SkillFxFrame frame) => throw new NotImplementedException();

    // After Advance. Returns the end index of what was written.
    public int WriteHeld(FxInstance[] destination, int start, in AimPreview aim) => throw new NotImplementedException();

    // For the sounds of hits.
    public void OnDamage(int targetActorId, Vector3 place) => throw new NotImplementedException();

    // On a join.
    public void Clear() => throw new NotImplementedException();
}
