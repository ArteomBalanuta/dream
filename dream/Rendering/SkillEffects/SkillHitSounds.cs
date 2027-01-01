using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

// Which damage belongs to which cast, so that a skill's hits sound as its own.
public sealed class SkillHitSounds
{
    public SkillHitSounds(ISkillFxStage stage) => ArgumentNullException.ThrowIfNull(stage);

    public void OnDamage(ReadOnlySpan<CastView> casts, int targetActorId, Vector3 place) => throw new NotImplementedException();
}
