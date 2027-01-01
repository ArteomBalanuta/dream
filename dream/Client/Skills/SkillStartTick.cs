using Dream.Client.Replication;
using Dream.Simulation.World;

namespace Dream.Client.Skills;

// The server tick on which the server will simulate a command: the one a cooldown is judged for.
internal static class SkillStartTick
{
    // The newest snapshot's tick, plus the commands after the last one the server accepted, less the ticks it
    // reports as starved. False while it has accepted none.
    public static bool TryFor(ServerSnapshotEnvelope? last, string sessionId, ulong command, out ulong tick)
    {
        tick = 0;
        if (ClientCommandTickStream.AcknowledgedSequence(last, sessionId) is not { } acknowledged)
        {
            return false;
        }

        ServerSnapshotEnvelope snapshot = last!.Value;
        int starved = 0;
        for (int i = 0; i < (snapshot.Actors?.Count ?? 0); i++)
        {
            if (string.Equals(snapshot.Actors![i].SessionId, sessionId, StringComparison.Ordinal))
            {
                starved = snapshot.Actors[i].StarvedTicks;
                break;
            }
        }

        // In Int128: the numbers come from the wire.
        Int128 start = (Int128)snapshot.ServerTick + command - acknowledged - starved;
        tick = (ulong)Int128.Clamp(start, 0, ulong.MaxValue);
        return true;
    }
}
