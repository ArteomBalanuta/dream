using Dream.Multiplayer.Sessions;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.Skills;
using Dream.Simulation.World;

namespace Dream.Simulation.Runtime;

// What the clients are told about casts: the ends, which go out with the next snapshot, and what still runs,
// for whoever joins or resyncs.
public sealed partial class WorldSessionRuntime
{
    // Exported on the next snapshot and cleared with it, like the starts.
    private readonly List<CastEndDelta> _pendingCastEnds = [];

    private const int MaxPendingCastEnds = 256;

    internal void QueueCastEnd(in CastEndDelta end)
    {
        if (_pendingCastEnds.Count < MaxPendingCastEnds)
        {
            _pendingCastEnds.Add(end);
        }
    }

    // Null when there is none, so the wire carries no list at all.
    private CastEndDelta[]? TakePendingCastEnds()
    {
        if (_pendingCastEnds.Count == 0)
        {
            return null;
        }

        CastEndDelta[] ends = _pendingCastEnds.ToArray();
        _pendingCastEnds.Clear();
        return ends;
    }

    internal void QueueStrengthening(in StrengthenDelta delta)
    {
    }

    // Each running cast as the start the clients were told; null when none runs.
    internal IReadOnlyList<CastEventDelta>? CaptureRunningCasts()
    {
        List<CastEventDelta>? running = null;
        foreach (SkillCast cast in _casts)
        {
            (running ??= []).Add(cast.Started);
        }

        return running;
    }

    // The strengthenings that are not over yet; null when there is none.
    internal IReadOnlyList<StrengthenDelta>? CaptureStrengthenings()
    {
        List<StrengthenDelta>? running = null;
        foreach (ConnectedPlayer player in _sessions.Players)
        {
            if (player.IsSpawned && player.StrengthenEndTick > CurrentServerTick)
            {
                (running ??= []).Add(new StrengthenDelta(
                    player.ActorId,
                    player.StrengthenStartTick,
                    player.StrengthenEndTick,
                    player.StrengthenPercent));
            }
        }

        return running;
    }
}
