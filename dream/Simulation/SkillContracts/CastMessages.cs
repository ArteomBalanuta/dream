namespace Dream.Simulation.SkillContracts;

public enum CastEndReason : byte { Died = 1, LeftCombat = 2 }

// A cast ended before its last mark. StartTick with ActorId names the cast; Tick is the first tick whose strikes no longer fell.
public readonly record struct CastEndDelta(int ActorId, ulong StartTick, ulong Tick, CastEndReason Reason);

// The newest one for an actor holds. EndTick <= the snapshot's tick: it is over.
public readonly record struct StrengthenDelta(int ActorId, ulong StartTick, ulong EndTick, int Percent);
