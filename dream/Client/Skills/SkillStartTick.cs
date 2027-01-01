using Dream.Simulation.World;

namespace Dream.Client.Skills;

// The server tick on which the server will simulate a command: the one a cooldown is judged for.
internal static class SkillStartTick
{
    public static bool TryFor(ServerSnapshotEnvelope? last, string sessionId, ulong command, out ulong tick)
    {
        tick = 0;
        return false;
    }
}
