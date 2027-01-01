using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Simulation.Content;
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
        : this(stage, world, new LookTable(), ContentCatalog.Shipped, RenderFaultLog.Shared)
    {
    }

    internal SkillFxDirector(
        ISkillFxStage stage, ISkillFxWorld world, ILooks looks, ContentCatalog content, IRenderFaultSink faults)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(world);
    }

    // Once per frame: cues, lights, kick, sound.
    public void Advance(IRunningCasts casts, in SkillFxFrame frame)
    {
    }

    // After Advance. Returns the end index of what was written.
    public int WriteHeld(FxInstance[] destination, int start, in AimPreview aim) => start;

    // For the sounds of hits.
    public void OnDamage(int targetActorId, Vector3 place)
    {
    }

    // On a join.
    public void Clear()
    {
    }
}
