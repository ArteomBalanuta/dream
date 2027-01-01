using Dream.Simulation.World;
using Dream.Simulation.SkillContracts;

namespace Dream.Client.Skills;

// What a snapshot says about casts, one record per entry and for every actor, published by
// ClientSnapshotCastApplier: starts first, then early ends, then strengthenings, then the actors.

// SnapshotTick is the tick of the snapshot that brought it. FromResync marks an entry of runningCasts:
// a cast that was already running, not one that began now.
public readonly record struct CastStartReceived(CastEventDelta Cast, ulong SnapshotTick, bool FromResync);

public readonly record struct CastEndReceived(CastEndDelta End);

public readonly record struct StrengthenReceived(StrengthenDelta Strengthening);

// Published last, when the snapshot has an actor list. Complete: nobody was withheld, so an actor that is
// not listed is gone.
public readonly record struct CastActorsSeen(ulong Tick, IReadOnlyList<ActorSnapshot> Actors, bool Complete);
