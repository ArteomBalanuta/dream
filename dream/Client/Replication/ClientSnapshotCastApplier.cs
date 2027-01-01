using Dream.Client.Skills;
using Dream.Rendering.Effects;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;

namespace Dream.Client.Replication;

// Turns what a snapshot says about casts into events. A peer's Cleave, Bolt or Mend becomes a SkillCastEvent,
// so it draws here: the same event the local player's own cast publishes (ClientSkillCastPublisher), and
// FxEventBridge stays the only consumer. Every start, early end and strengthening, of every actor, becomes
// a record of CastEvents.cs for the cast book, and so does the actor list. Presentation only.
// Runs on the frame thread, so nothing here throws: a bad event is skipped. Plain for loop, no LINQ,
// no closures; the apply path is held to 0 bytes by ApplierAllocationTests.
public static class ClientSnapshotCastApplier
{
    // A merged backlog or a hostile server cannot flood the FX pool from one frame.
    public const int MaxCastEventsPerSnapshot = 64;

    // localServerActorId is the server's actor id for the local player, 0 when not yet known (suppress
    // nothing). The caster already drew its own cast from the unicast AbilityUsedResult, and the shared
    // broadcast body cannot omit it per recipient, so an event naming the local actor is skipped here.
    // Returns the number of SkillCastEvents published. Absent (null) and empty both mean no casts.
    public static int Apply(SceneEventHub events, ServerSnapshotEnvelope snapshot, int localServerActorId)
    {
        if (events == null)
        {
            return 0;
        }

        int published = PublishSkillCastEvents(events, snapshot.CastEvents, localServerActorId);

        // Starts first, then ends, so that an end finds a start that came in the same snapshot.
        PublishStarts(events, snapshot.CastEvents, snapshot.ServerTick, fromResync: false);
        PublishStarts(events, snapshot.RunningCasts, snapshot.ServerTick, fromResync: true);
        PublishEnds(events, snapshot.CastEnds);
        PublishStrengthenings(events, snapshot.Strengthenings);

        // Last, so that a start of an actor who is gone is there to be removed, and a real end of a dead one
        // is there before the death.
        if (snapshot.Actors is { } actors)
        {
            events.Publish(new CastActorsSeen(
                snapshot.ServerTick, actors, !ClientSnapshotActorCompleteness.WithholdsActors(snapshot)));
        }

        return published;
    }

    private static int PublishSkillCastEvents(
        SceneEventHub events, IReadOnlyList<CastEventDelta>? casts, int localServerActorId)
    {
        if (casts == null)
        {
            return 0;
        }

        int published = 0;
        int count = Math.Min(casts.Count, MaxCastEventsPerSnapshot);
        for (int i = 0; i < count; i++)
        {
            CastEventDelta cast = casts[i];
            if (localServerActorId != 0 && cast.ActorId == localServerActorId)
            {
                continue;
            }

            if (ClientSkillCastPublisher.Publish(events, cast.Kind, cast.Origin, cast.Direction, cast.Range, cast.ActorId))
            {
                published++;
            }
        }

        return published;
    }

    private static void PublishStarts(
        SceneEventHub events, IReadOnlyList<CastEventDelta>? casts, ulong snapshotTick, bool fromResync)
    {
        int count = casts == null ? 0 : Math.Min(casts.Count, MaxCastEventsPerSnapshot);
        for (int i = 0; i < count; i++)
        {
            events.Publish(new CastStartReceived(casts![i], snapshotTick, fromResync));
        }
    }

    private static void PublishEnds(SceneEventHub events, IReadOnlyList<CastEndDelta>? ends)
    {
        int count = ends == null ? 0 : Math.Min(ends.Count, MaxCastEventsPerSnapshot);
        for (int i = 0; i < count; i++)
        {
            events.Publish(new CastEndReceived(ends![i]));
        }
    }

    private static void PublishStrengthenings(SceneEventHub events, IReadOnlyList<StrengthenDelta>? strengthenings)
    {
        int count = strengthenings == null ? 0 : Math.Min(strengthenings.Count, MaxCastEventsPerSnapshot);
        for (int i = 0; i < count; i++)
        {
            events.Publish(new StrengthenReceived(strengthenings![i]));
        }
    }
}
