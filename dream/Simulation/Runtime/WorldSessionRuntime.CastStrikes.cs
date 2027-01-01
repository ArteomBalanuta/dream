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

    // Wave, ring and bolts strike from where the caster's eye was at their release, Dash Strike along the body's
    // last step, and everything else around the eye as it is then.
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
        else if (ReleaseAge(cast.Skill) is int release)
        {
            // Followed up to the release rather than taken on it, so that it cannot be missed.
            if (age <= release)
            {
                cast.HeldEye = eye;
            }

            eye = cast.HeldEye;
        }

        StrikePlace place = new(eye, previousEye, cast.Direction, cast.Target);
        if (cast.Skill.Kind == SkillKind.BoltFan)
        {
            StrikeBolts(cast, place, age, tick);
        }
        else if (SkillShapes.TryStrike(cast.Skill, age, place, bolt: 0, out StrikeShape shape))
        {
            // Each turn of the blade may hit the same target again.
            if (cast.Skill.Kind == SkillKind.MeleeSpin)
            {
                cast.HitSet.Clear();
            }

            Strike(cast, shape, tick, cast.Skill.MaxTargets - cast.HitSet.Count);
        }
    }

    // One target for each bolt, which is spent on it. The shared hit set gives each target one bolt.
    private void StrikeBolts(SkillCast cast, in StrikePlace place, int age, ulong tick)
    {
        for (int bolt = 0; bolt < SkillShapes.MaxBolts; bolt++)
        {
            uint bit = 1u << bolt;
            if ((cast.LiveBolts & bit) != 0
                && SkillShapes.TryStrike(cast.Skill, age, place, bolt, out StrikeShape shape)
                && Strike(cast, shape, tick, Math.Min(1, cast.Skill.MaxTargets - cast.HitSet.Count)) > 0)
            {
                cast.LiveBolts &= ~bit;
            }
        }
    }

    // Walls are seen from the middle of a ball and the start of a lane.
    private int Strike(SkillCast cast, in StrikeShape shape, ulong tick, int maxNew) =>
        _combatResolver.ResolveStrike(
            cast.Message,
            cast.Skill,
            shape,
            shape.Centre,
            cast.Caster,
            tick,
            cast.HitSet,
            maxNew);

    // The age at which a wave, a ring or the bolts are let go; null for what stays with the caster or its place.
    private static int? ReleaseAge(SkillDefinition skill) => skill.Kind switch
    {
        SkillKind.GroundWave or SkillKind.RingBurst => skill.Timing.TickOf(SkillMarkKind.Strike),
        SkillKind.BoltFan => skill.Timing.TickOf(SkillMarkKind.Release),
        _ => null
    };
}
