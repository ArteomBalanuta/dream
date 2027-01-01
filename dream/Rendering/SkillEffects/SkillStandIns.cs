using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.SkillMovement;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

// The sounds the stand-ins use. This folder does not name the client's audio.
public enum StandInSound : byte { Swing, Jump, BlockBreak, Land, BlockCrack, Respawn }

public interface IStandInSounds
{
    void Play(StandInSound sound, Vector3 place, float volume, float pitch);
}

// Shows the running casts with effects and sounds the game already has, mostly Cleave's crescent, sent out as
// long before the hit as it takes to strike. Keeps no state: every moment is one the cast passes once, and what
// has not been sent out when a cast ends is never sent.
public sealed class SkillStandIns(SceneEventHub events, ISkillFxWorld world, IStandInSounds sounds)
{
    // Longer lanes than this are not covered by one crescent.
    private const float MaxLaneCrescent = 3.5f;

    // The crescent and Mend's ring lie this far below their origin when nothing says where the feet are.
    private const float FeetBelowOrigin = 0.9f;

    // Once per frame, after the casts were brought up to date.
    public void Advance(IRunningCasts casts)
    {
        for (int i = 0; i < casts.Count; i++)
        {
            ref readonly RunningCast cast = ref casts[i];
            if (!ContentCatalog.Shipped.TryGetSkill(cast.SkillKey, out SkillDefinition skill))
            {
                continue;
            }

            switch (cast.SkillKey)
            {
                case "skill.whirlwind":
                    ShowWhirlwind(in cast, skill);
                    break;
                case "skill.leap-slam":
                    ShowLeap(in cast, skill);
                    break;
                case "skill.ground-slam":
                    ShowGroundSlam(in cast, skill);
                    break;
                case "skill.dash-strike":
                    ShowDash(in cast, skill);
                    break;
                case "skill.multishot":
                    ShowMultishot(in cast, skill);
                    break;
                case "skill.falling-star":
                    ShowFallingStar(in cast, skill);
                    break;
                case "skill.frost-nova":
                    ShowFrostNova(in cast, skill);
                    break;
                case "skill.war-cry":
                    ShowWarCry(in cast, skill);
                    break;
            }
        }
    }

    private void ShowWhirlwind(in RunningCast cast, SkillDefinition skill)
    {
        for (int turn = 0; turn < 2; turn++)
        {
            if (cast.Passed(EventSeconds(in cast, skill, SkillMarkKind.Strike, turn)))
            {
                AllAround(in cast, BodyOf(in cast), SkillShapes.HitRadius(skill), cast.CasterActorId);
            }

            if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Strike, turn)))
            {
                Play(StandInSound.Swing, BodyOf(in cast), 0.9f);
            }
        }
    }

    private void ShowLeap(in RunningCast cast, SkillDefinition skill)
    {
        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Depart)))
        {
            Play(StandInSound.Jump, BodyOf(in cast), 0.9f);
        }

        if (cast.Passed(EventSeconds(in cast, skill, SkillMarkKind.Arrive)))
        {
            AllAround(in cast, BodyOf(in cast), SkillShapes.HitRadius(skill), cast.CasterActorId);
        }

        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Arrive)))
        {
            Play(StandInSound.BlockBreak, BodyOf(in cast), 1f);
        }
    }

    // Without a direction the wave strikes nothing, so no crescent is shown.
    private void ShowGroundSlam(in RunningCast cast, SkillDefinition skill)
    {
        if (cast.Passed(EventSeconds(in cast, skill, SkillMarkKind.Strike)))
        {
            Vector3 body = BodyOf(in cast);
            if (cast.Direction != Vector3.Zero)
            {
                Crescent(body, cast.Direction, MathF.Min(skill.Range, MaxLaneCrescent), cast.CasterActorId);
            }

            Play(StandInSound.Swing, body, 0.9f);
        }

        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Strike)))
        {
            Play(StandInSound.BlockBreak, BodyOf(in cast), 1f);
        }
    }

    // Its crescent strikes within the hits of the rush, so it goes out as the body departs or earlier.
    private void ShowDash(in RunningCast cast, SkillDefinition skill)
    {
        if (cast.Passed(EventSeconds(in cast, skill, SkillMarkKind.Depart)))
        {
            Vector3 body = BodyOf(in cast);
            Crescent(body, Ahead(in cast), skill.Range, cast.CasterActorId);
            Play(StandInSound.Swing, body, 0.9f);
        }
    }

    private void ShowMultishot(in RunningCast cast, SkillDefinition skill)
    {
        if (!cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Release)))
        {
            return;
        }

        Vector3 body = BodyOf(in cast);
        Span<Vector3> directions = stackalloc Vector3[SkillShapes.MaxBolts];
        int bolts = SkillShapes.BoltDirections(skill, cast.Direction, directions);
        for (int i = 0; i < bolts; i++)
        {
            events.Publish(new SkillCastEvent(SkillFxKind.Bolt, body, directions[i], skill.Range, cast.CasterActorId));
        }

        Play(StandInSound.Swing, body, 0.9f, 1.25f);
    }

    // The crescents lie on the target, so they belong to no caster and do not follow one.
    private void ShowFallingStar(in RunningCast cast, SkillDefinition skill)
    {
        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Release)))
        {
            Play(StandInSound.Land, BodyOf(in cast), 1f);
        }

        if (cast.Target is { } target && cast.Passed(EventSeconds(in cast, skill, SkillMarkKind.Impact)))
        {
            AllAround(in cast, target + new Vector3(0f, FeetBelowOrigin, 0f), SkillShapes.HitRadius(skill), 0);
        }

        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Impact)))
        {
            Play(StandInSound.BlockBreak, cast.Target ?? BodyOf(in cast), 1f);
        }
    }

    private void ShowFrostNova(in RunningCast cast, SkillDefinition skill)
    {
        if (cast.Passed(EventSeconds(in cast, skill, SkillMarkKind.Strike)))
        {
            Vector3 body = BodyOf(in cast);
            Vector3 ahead = Ahead(in cast);
            Vector3 right = new(-ahead.Z, 0f, ahead.X);
            float radius = SkillShapes.HitRadius(skill);
            for (int i = 0; i < 3; i++)
            {
                float angle = i * MathF.Tau / 3f;
                Crescent(body, (ahead * MathF.Cos(angle)) + (right * MathF.Sin(angle)), radius, cast.CasterActorId);
            }
        }

        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Strike)))
        {
            Play(StandInSound.BlockCrack, BodyOf(in cast), 1f, 1.35f);
        }
    }

    // Mend's ring asks nobody for the feet, so its origin is set that far above them.
    private void ShowWarCry(in RunningCast cast, SkillDefinition skill)
    {
        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Strike)))
        {
            Vector3 body = BodyOf(in cast);
            Vector3 origin = body + new Vector3(0f, FeetBelowOrigin - BodySpace.HalfHeight, 0f);
            events.Publish(new SkillCastEvent(SkillFxKind.Mend, origin, Vector3.Zero, 0f, cast.CasterActorId));
            Play(StandInSound.Respawn, body, 1f, 1.3f);
        }
    }

    private void AllAround(in RunningCast cast, Vector3 origin, float radius, int casterActorId)
    {
        Vector3 ahead = Ahead(in cast);
        Crescent(origin, ahead, radius, casterActorId);
        Crescent(origin, -ahead, radius, casterActorId);
    }

    private void Crescent(Vector3 origin, Vector3 direction, float range, int casterActorId) =>
        events.Publish(new SkillCastEvent(SkillFxKind.Arc, origin, direction, range, casterActorId));

    private void Play(StandInSound sound, Vector3 place, float volume, float pitch = 1f) =>
        sounds.Play(sound, place, volume, pitch);

    // A crescent needs a direction; a leap onto its own place has none.
    private static Vector3 Ahead(in RunningCast cast) => cast.Direction == Vector3.Zero ? Vector3.UnitZ : cast.Direction;

    private Vector3 BodyOf(in RunningCast cast) =>
        world.TryBody(cast.CasterActorId, out Vector3 centre)
            ? centre
            : cast.Origin + new Vector3(0f, BodySpace.HalfHeight, 0f);

    private static float EventSeconds(in RunningCast cast, SkillDefinition skill, SkillMarkKind mark, int nth = 0) =>
        MathF.Max(0f, MarkSeconds(in cast, skill, mark, nth) - MeleeArcSwing.WindupSeconds);

    // The nth mark of that kind, from the marks of the running cast itself; one the skill lacks is never passed.
    private static float MarkSeconds(in RunningCast cast, SkillDefinition skill, SkillMarkKind kind, int nth = 0)
    {
        ReadOnlySpan<SkillMark> marks = skill.Timing.Marks.Span;
        ReadOnlySpan<float> seconds = cast.Marks.Span;
        for (int i = 0; i < marks.Length && i < seconds.Length; i++)
        {
            if (marks[i].Kind == kind && nth-- == 0)
            {
                return seconds[i];
            }
        }

        return float.PositiveInfinity;
    }
}
