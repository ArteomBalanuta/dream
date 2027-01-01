using OpenTK.Mathematics;
using Dream.Multiplayer.Protocol;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.World;

namespace Dream.Simulation.Skills;

// One cast that has not reached its last mark. Runtime state only: never persisted, and lost with the
// runtime. Pooled, so that a cast allocates nothing in the steady state.
internal sealed class SkillCast
{
    // The request that started it; strikes roll by its session and action sequence.
    public PlayerActionMessage Message { get; set; } = null!;

    public SkillDefinition Skill { get; set; } = null!;

    // The combatant at the start: a seat that holds another one by now has lost this cast.
    public PlayerCombatant Caster { get; set; } = null!;

    public int ActorId { get; set; }

    public ulong StartTick { get; set; }

    // Horizontal, whatever the aim was.
    public Vector3 Direction { get; set; }

    // The checked place on the ground of a skill that has one.
    public Vector3 Target { get; set; }

    // The caster's eye at the release of a skill whose strike stays behind.
    public Vector3 HeldEye { get; set; }

    // One bit per bolt still on its way.
    public uint LiveBolts { get; set; }

    public bool Announced { get; set; }

    // The start as the clients were told it, sent again to whoever joins or resyncs while the cast runs.
    public CastEventDelta Started { get; set; }

    // Who this cast has hit; kept with its capacity when the cast goes back to the pool.
    public HashSet<long> HitSet { get; } = [];
}
