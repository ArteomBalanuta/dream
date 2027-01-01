using Dream.Simulation.Players;

namespace Dream.Multiplayer.Sessions;

public interface IPlayerCommandInbox
{
    void Enqueue(PlayerCommandFrame commandFrame);

    IReadOnlyList<PlayerCommandFrame> Drain(IEnumerable<PlayerSessionId> sessionIds);

    // The session is to start a cast with the command of this sequence: do not skip or trim it.
    void KeepStart(PlayerSessionId sessionId, ulong sequence) { }
}
