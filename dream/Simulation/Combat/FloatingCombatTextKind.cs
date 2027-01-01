namespace Dream.Simulation.Combat;

public enum FloatingCombatTextKind
{
    Regular,
    Critical,
    Incoming,

    // Client-only: the player's own heals and misses. Never sent over the wire.
    Heal,
    Miss
}
