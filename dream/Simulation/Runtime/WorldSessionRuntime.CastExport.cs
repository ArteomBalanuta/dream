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

    // Exported and cleared like the ends.
    private readonly List<StrengthenDelta> _pendingStrengthenings = [];

    private const int MaxPendingStrengthenings = 256;

    internal void QueueStrengthening(in StrengthenDelta delta)
    {
        if (_pendingStrengthenings.Count < MaxPendingStrengthenings)
        {
            _pendingStrengthenings.Add(delta);
        }
    }

    // For a seat that is given up: a start or renewal not yet told must not reach the next one on its actor id.
    // An end that a death queued stays, for the clients that know the start.
    private void DropUntoldStrengthenings(int actorId) =>
        _pendingStrengthenings.RemoveAll(delta => delta.ActorId == actorId && delta.EndTick > CurrentServerTick);

    // Null when there is none, so the wire carries no list at all.
    private StrengthenDelta[]? TakePendingStrengthenings()
    {
        if (_pendingStrengthenings.Count == 0)
        {
            return null;
        }

        StrengthenDelta[] strengthenings = _pendingStrengthenings.ToArray();
        _pendingStrengthenings.Clear();
        return strengthenings;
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
