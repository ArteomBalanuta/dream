using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects;

// Which damage belongs to which cast, so that a skill's hits sound as its own.
public sealed class SkillHitSounds
{
    public SkillHitSounds(ISkillFxStage stage, ISkillFxWorld world)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(world);
    }

    // The index of the cast the damage belongs to, else -1.
    public int OnDamage(ReadOnlySpan<CastView> casts, int targetActorId, Vector3 place) => -1;
}
