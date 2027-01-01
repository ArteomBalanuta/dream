using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.SkillMovement;
using Dream.Simulation.World;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Skills;

// A cast start as the book takes it in: the skill of the content, the caster's feet and a flat direction.
public readonly record struct CastStart(
    int CasterActorId, SkillDefinition Skill, ulong StartTick, Vector3 Feet, Vector3 Direction, Vector3? Target);

// The only door between what a server says about casts and the book. A value it does not like is passed
// over without a word: this runs on the frame thread.
public static class CastWire
{
    public const ulong MaxTicksAhead = 64;

    // The wire carries the eye; the eye's height above the body's centre comes from the camera of a player.
    private const float EyeAboveCentre = 0.35f;
    private const float EyeAboveFeet = EyeAboveCentre + BodySpace.HalfHeight;

    public static bool TryReadStart(in CastStartReceived received, out CastStart start)
    {
        start = default;
        CastEventDelta cast = received.Cast;
        if (cast.ActorId == 0
            || !TryGetListed(cast.SkillKey, out SkillDefinition skill)
            || !IsFinite(cast.Origin)
            || !IsFinite(cast.Direction)
            || (cast.Target is { } target && !IsFinite(target))
            || IsTooFarAhead(cast.StartTick, received.SnapshotTick))
        {
            return false;
        }

        Vector3 feet = new(cast.Origin.X, cast.Origin.Y - EyeAboveFeet, cast.Origin.Z);
        start = new CastStart(cast.ActorId, skill, cast.StartTick, feet, Flatten(cast.Direction), cast.Target);
        return true;
    }

    public static bool TryReadEnd(in CastEndReceived received, out CastEndDelta end)
    {
        end = received.End;
        return end.ActorId != 0 && end.Reason is CastEndReason.Died or CastEndReason.LeftCombat;
    }

    // newestTick is the server's present as far as the client knows it; 0 while it knows none.
    public static bool TryReadStrengthening(in StrengthenReceived received, ulong newestTick, out StrengthenDelta strengthening)
    {
        strengthening = received.Strengthening;
        return strengthening.ActorId != 0 && (newestTick == 0 || !IsTooFarAhead(strengthening.StartTick, newestTick));
    }

    // One of the eight the book lists, by the content's own definition: Cleave, Bolt and Mend are shown
    // as soon as they are heard of and have no clock here. The returned key is the content's string.
    internal static bool TryGetListed(string? key, out SkillDefinition skill)
    {
        skill = null!;
        return key is not null
            && ContentCatalog.Shipped.TryGetSkill(key, out skill)
            && skill.Kind is not (SkillKind.MeleeArc or SkillKind.RangedBolt or SkillKind.SelfHeal)
            && skill.Timing.HasMarks;
    }

    // Horizontal and of length 1, or zero for no direction.
    internal static Vector3 Flatten(Vector3 direction)
    {
        // In double, so that a huge but finite part does not overflow to infinity and leave a zero.
        double length = Math.Sqrt(((double)direction.X * direction.X) + ((double)direction.Z * direction.Z));
        return length > 1e-3
            ? new Vector3((float)(direction.X / length), 0f, (float)(direction.Z / length))
            : Vector3.Zero;
    }

    internal static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool IsTooFarAhead(ulong startTick, ulong newestTick) =>
        startTick > newestTick && startTick - newestTick > MaxTicksAhead;
}
