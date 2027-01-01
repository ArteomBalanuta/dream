using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.Skills;

namespace Dream.Simulation.Runtime;

// What a running cast hits at its age.
public sealed partial class WorldSessionRuntime
{
    private void StrikeCast(SkillCast cast, IAuthoritativePlayerTarget caster, int age, ulong tick)
    {
        SkillTiming timing = cast.Skill.Timing;
        // Cleave: every tick of the window [StrikeBegin, StrikeEnd) sweeps the whole cone from where the
        // caster stands then, in the direction fixed at the cast; the hit set gives each target one hit.
        if (cast.Skill.Kind == SkillKind.MeleeArc
            && age >= timing.TickOf(SkillMarkKind.StrikeBegin)
            && age < timing.TickOf(SkillMarkKind.StrikeEnd))
        {
            _combatResolver.ResolveMeleeArcSweep(
                cast.Message,
                cast.Skill,
                caster.EyePosition,
                cast.Direction,
                cast.Caster,
                tick,
                cast.HitSet,
                out _);
        }
    }
}
