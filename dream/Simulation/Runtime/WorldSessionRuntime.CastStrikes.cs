using OpenTK.Mathematics;
using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.SkillMovement;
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
        else if (IsCastable(cast.Skill.Kind))
        {
            StrikeAlongTheWay(cast, caster, age, tick);
        }
    }

    // Leap Slam strikes around the caster's eye as it is then; Dash Strike along the body's last step.
    private void StrikeAlongTheWay(SkillCast cast, IAuthoritativePlayerTarget caster, int age, ulong tick)
    {
        Vector3 eye = caster.EyePosition;
        Vector3 previousEye = eye;
        if (cast.Skill.Kind == SkillKind.DashStrike && PlayerOf(cast.Message.SessionId) is { } body)
        {
            SkillMotionState motion = body.BodyMotion.State;
            // A motion that did not step now (noclip, a teleport) leaves the body standing. One step behind is a
            // cast that was started between two ticks.
            if (motion.Step == age || (motion.IsActive && motion.Step == age - 1))
            {
                // The places of the step itself: a wolf at the end of the way may have pushed the body since.
                Vector3 eyeOffset = eye - body.GetWorldPosition();
                eye = motion.LastStepTo + eyeOffset;
                previousEye = motion.LastStepFrom + eyeOffset;
            }
        }

        StrikePlace place = new(eye, previousEye, cast.Direction, cast.Target);
        if (SkillShapes.TryStrike(cast.Skill, age, place, bolt: 0, out StrikeShape shape))
        {
            _combatResolver.ResolveStrike(
                cast.Message,
                cast.Skill,
                shape,
                shape.Centre,
                cast.Caster,
                tick,
                cast.HitSet,
                cast.Skill.MaxTargets - cast.HitSet.Count);
        }
    }
}
