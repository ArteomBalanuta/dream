using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;

namespace Dream.Simulation.Skills;

// The requests that wait for the movement command they start with.
internal sealed class CastRequests
{
    public const int MaxWaiting = 4;

    public bool TryAdd(PlayerActionMessage message, SkillDefinition skill, ulong takenTick) =>
        throw new NotImplementedException();

    public bool IsNewer(PlayerSessionId sessionId, ulong actionSequence) => throw new NotImplementedException();

    public bool WasTaken(PlayerActionMessage message) => throw new NotImplementedException();

    public bool TryTakeOne(
        PlayerSessionId sessionId,
        ulong? lastCommand,
        ulong tick,
        out PlayerActionMessage message,
        out SkillDefinition skill,
        out bool tooLate) =>
        throw new NotImplementedException();

    public void Remove(PlayerSessionId sessionId) => throw new NotImplementedException();
}
