using OpenTK.Mathematics;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.Skills;
using Dream.Simulation.World;

namespace Dream.Simulation.Runtime;

// The casts that run: an accepted one stays listed until its last mark has passed, unless its caster dies,
// leaves Combat mode or goes. Mana and cooldown are spent at the start and never refunded.
public sealed partial class WorldSessionRuntime
{
    // In the order of starting. The pool keeps finished casts and their hit sets.
    private readonly List<SkillCast> _casts = [];
    private readonly SkillCastPool _castPool = new();

    // The tick whose strikes have already fallen: a caster found lost after them ends with the next one.
    private ulong? _struckCastTick;

    // direction is the cast's own, flattened; started keeps the one the clients were told.
    private void AddCast(
        PlayerActionMessage message,
        SkillDefinition skill,
        PlayerCombatant caster,
        Vector3 direction,
        in CastEventDelta started)
    {
        SkillCast cast = _castPool.Rent();
        cast.Message = message;
        cast.Skill = skill;
        cast.Caster = caster;
        cast.ActorId = started.ActorId;
        cast.StartTick = started.StartTick;
        cast.Direction = direction;
        cast.Started = started;
        _casts.Add(cast);
    }

    // Strikes every cast that is due at this tick, oldest first. Each caster is looked at just before their
    // strike, since an earlier cast of the same pass may have killed them.
    private void AdvanceCasts(ulong tick)
    {
        // A strike publishes events but never adds a cast, so the list is stable while walking it.
        int write = 0;
        for (int read = 0; read < _casts.Count; read++)
        {
            SkillCast cast = _casts[read];
            int age = (int)(tick - cast.StartTick);
            // Leaving Combat mode before the first strike of a cut and coming back in time costs nothing.
            bool modeCounts = age >= cast.Skill.Timing.TickOf(SkillMarkKind.StrikeBegin);
            if (KeepCast(cast, tick, tick, modeCounts, out IAuthoritativePlayerTarget? caster))
            {
                StrikeCast(cast, caster, age, tick);
                _casts[write++] = cast;
            }
            else
            {
                _castPool.Return(cast);
            }
        }

        _casts.RemoveRange(write, _casts.Count - write);
        _struckCastTick = tick;
    }

    // Drops the casts of whoever died. Leaving Combat mode is left to AdvanceCasts, which knows from which
    // age it counts.
    internal void EndLostCasts()
    {
        ulong tick = CurrentServerTick;
        ulong endTick = _struckCastTick == tick ? tick + 1 : tick;
        int write = 0;
        for (int read = 0; read < _casts.Count; read++)
        {
            SkillCast cast = _casts[read];
            if (KeepCast(cast, tick, endTick, modeCounts: false, out _))
            {
                _casts[write++] = cast;
            }
            else
            {
                _castPool.Return(cast);
            }
        }

        _casts.RemoveRange(write, _casts.Count - write);
    }

    // False drops the cast. A cast that is over goes without a word, and so does one whose seat is gone or
    // holds another combatant by now; death and leaving Combat mode are told, with endTick.
    private bool KeepCast(
        SkillCast cast,
        ulong tick,
        ulong endTick,
        bool modeCounts,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IAuthoritativePlayerTarget? caster)
    {
        caster = null;
        if (cast.Skill.Timing.IsOver((int)(tick - cast.StartTick))
            || !TryResolveAuthoritativePlayerTarget(cast.Message.SessionId, out _, out IAuthoritativePlayerTarget? target)
            || target == null
            || !ReferenceEquals(target.Combatant, cast.Caster)
            || !target.IsSpawned)
        {
            return false;
        }

        CastEndReason reason;
        if (!target.IsAlive || !cast.Caster.Health.IsAlive)
        {
            reason = CastEndReason.Died;
        }
        else if (modeCounts && target.InteractionMode != PlayerInteractionMode.Combat)
        {
            reason = CastEndReason.LeftCombat;
        }
        else
        {
            caster = target;
            return true;
        }

        QueueCastEnd(new CastEndDelta(cast.ActorId, cast.StartTick, endTick, reason));
        return false;
    }

    // A seat that is given up takes its casts along, with no message: its actor leaves the snapshot. The
    // primary seat's combatant is used again, so a rejoin would otherwise pass for the same caster.
    private void RemoveCasts(PlayerSessionId sessionId)
    {
        int write = 0;
        for (int read = 0; read < _casts.Count; read++)
        {
            SkillCast cast = _casts[read];
            if (cast.Message.SessionId != sessionId)
            {
                _casts[write++] = cast;
            }
            else
            {
                _castPool.Return(cast);
            }
        }

        _casts.RemoveRange(write, _casts.Count - write);
    }
}
