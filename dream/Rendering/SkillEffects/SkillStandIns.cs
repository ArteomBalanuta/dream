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

// Shows the running casts with effects and sounds the game already has: Cleave's crescent, sent out as long
// before the hit as it takes to strike. Keeps no state: every moment is one the cast passes once.
public sealed class SkillStandIns(SceneEventHub events, ISkillFxWorld world, IStandInSounds sounds)
{
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";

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

            if (cast.SkillKey == Dash)
            {
                ShowDash(in cast, skill);
            }
            else if (cast.SkillKey == Leap)
            {
                ShowLeap(in cast, skill);
            }
        }
    }

    // Its crescent strikes within the hits of the rush, so it goes out as the body departs or earlier.
    private void ShowDash(in RunningCast cast, SkillDefinition skill)
    {
        if (cast.Passed(EventSeconds(in cast, skill, SkillMarkKind.Depart)))
        {
            Vector3 body = BodyOf(in cast);
            events.Publish(new SkillCastEvent(SkillFxKind.Arc, body, Ahead(in cast), skill.Range, cast.CasterActorId));
            sounds.Play(StandInSound.Swing, body, 0.9f, 1f);
        }
    }

    private void ShowLeap(in RunningCast cast, SkillDefinition skill)
    {
        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Depart)))
        {
            sounds.Play(StandInSound.Jump, BodyOf(in cast), 0.9f, 1f);
        }

        // All around: one crescent ahead and one behind.
        if (cast.Passed(EventSeconds(in cast, skill, SkillMarkKind.Arrive)))
        {
            Vector3 body = BodyOf(in cast);
            Vector3 ahead = Ahead(in cast);
            float radius = SkillShapes.HitRadius(skill);
            events.Publish(new SkillCastEvent(SkillFxKind.Arc, body, ahead, radius, cast.CasterActorId));
            events.Publish(new SkillCastEvent(SkillFxKind.Arc, body, -ahead, radius, cast.CasterActorId));
        }

        if (cast.Passed(MarkSeconds(in cast, skill, SkillMarkKind.Arrive)))
        {
            sounds.Play(StandInSound.BlockBreak, BodyOf(in cast), 1f, 1f);
        }
    }

    // A crescent needs a direction; a leap onto its own place has none.
    private static Vector3 Ahead(in RunningCast cast) => cast.Direction == Vector3.Zero ? Vector3.UnitZ : cast.Direction;

    private Vector3 BodyOf(in RunningCast cast) =>
        world.TryBody(cast.CasterActorId, out Vector3 centre)
            ? centre
            : cast.Origin + new Vector3(0f, BodySpace.HalfHeight, 0f);

    private static float EventSeconds(in RunningCast cast, SkillDefinition skill, SkillMarkKind mark) =>
        MathF.Max(0f, MarkSeconds(in cast, skill, mark) - MeleeArcSwing.WindupSeconds);

    // From the marks of the running cast itself; one the skill lacks is never passed.
    private static float MarkSeconds(in RunningCast cast, SkillDefinition skill, SkillMarkKind kind)
    {
        ReadOnlySpan<SkillMark> marks = skill.Timing.Marks.Span;
        ReadOnlySpan<float> seconds = cast.Marks.Span;
        for (int i = 0; i < marks.Length && i < seconds.Length; i++)
        {
            if (marks[i].Kind == kind)
            {
                return seconds[i];
            }
        }

        return float.PositiveInfinity;
    }
}
