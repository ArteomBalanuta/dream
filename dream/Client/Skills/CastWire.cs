using Dream.Simulation.Content;
using Dream.Simulation.SkillContracts;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Skills;

// A cast start as the book takes it in: the skill of the content, the caster's feet and a flat direction.
public readonly record struct CastStart(
    int CasterActorId, SkillDefinition Skill, ulong StartTick, Vector3 Feet, Vector3 Direction, Vector3? Target);

public static class CastWire
{
    public static bool TryReadStart(in CastStartReceived received, out CastStart start)
    {
        start = default;
        return false;
    }

    public static bool TryReadEnd(in CastEndReceived received, out CastEndDelta end)
    {
        end = default;
        return false;
    }

    public static bool TryReadStrengthening(in StrengthenReceived received, ulong newestTick, out StrengthenDelta strengthening)
    {
        strengthening = default;
        return false;
    }
}
