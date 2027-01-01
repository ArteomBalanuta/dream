using OpenTK.Mathematics;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Players;
using Dream.Simulation.SkillMovement;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.Skills;
using Dream.Simulation.World;

namespace Dream.Simulation.Runtime;

// A request for one of the castable skills waits for its command. The casts that run: an accepted one stays listed until its last mark has passed, unless its caster dies,
// leaves Combat mode or goes. Mana and cooldown are spent at the start and never refunded.
public sealed partial class WorldSessionRuntime
{
    // In the order of starting. The pool keeps finished casts and their hit sets.
    private readonly List<SkillCast> _casts = [];
    private readonly SkillCastPool _castPool = new();

    private readonly CastRequests _castRequests = new();

    // The answers of the casts that were started or refused in this tick, until the host takes them.
    private readonly List<AuthoritativeActionResult> _castResults = [];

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
        cast.Target = started.Target ?? default;
        cast.HeldEye = started.Origin;
        cast.LiveBolts = skill.Kind == SkillKind.BoltFan
            ? (1u << Math.Clamp(skill.Bolts, 0, SkillShapes.MaxBolts)) - 1u
            : 0u;
        _casts.Add(cast);
    }

    // Everything but Cleave, Bolt and Mend, which the action step resolves itself.
    private static bool IsCastable(SkillKind kind) =>
        kind is not (SkillKind.MeleeArc or SkillKind.RangedBolt or SkillKind.SelfHeal);

    // The content is looked up whatever the case of the key. A castable skill is asked for by its exact key.
    private static bool TryGetRequestedSkill(
        string? key,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SkillDefinition? skill) =>
        ContentCatalog.Shipped.TryGetSkill(key ?? string.Empty, out skill)
        && skill != null
        && (!IsCastable(skill.Kind) || string.Equals(skill.Key, key, StringComparison.Ordinal));

    // Takes the requests of castable skills out of the queued actions before the tick moves anybody, so that
    // a cast starts in the tick of its command. The action step only accepts their numbers.
    internal void TakeCastRequests(ulong serverTick, IReadOnlyList<QueuedPlayerAction> queuedActions)
    {
        _castRequests.BeginTick();
        if (queuedActions.Count == 0)
        {
            return;
        }

        _orderedQueuedActions.Clear();
        for (int i = 0; i < queuedActions.Count; i++)
        {
            _orderedQueuedActions.Add((queuedActions[i], i));
        }

        _orderedQueuedActions.Sort(CompareQueuedActions);
        foreach ((QueuedPlayerAction action, _) in _orderedQueuedActions)
        {
            TakeCastRequest(serverTick, action.Message);
        }

        _orderedQueuedActions.Clear();
    }

    // A message that is not taken here is answered by the action step, as stale or as an unknown skill.
    private void TakeCastRequest(ulong serverTick, PlayerActionMessage message)
    {
        if (message.Payload is not SkillUseIntent intent
            || !TryGetRequestedSkill(intent.SkillKey, out SkillDefinition? skill)
            || !IsCastable(skill.Kind)
            || !_sessions.TryGet(message.SessionId, out ConnectedPlayer? player)
            || player == null
            || !player.IsSpawned
            || message.ActionSequence <= player.LastAcceptedActionSequence
            || !_castRequests.IsNewer(message.SessionId, message.ActionSequence))
        {
            return;
        }

        // The bound comes before anything is worked out, so a flood stays cheap.
        if (!_castRequests.TryAdd(message, skill, serverTick))
        {
            _castResults.Add(CreateRejectedActionResult(message, CastChecks.Say(CastRefusal.StillCasting)) with
            {
                ServerTick = serverTick
            });
        }
    }

    // One request per session and tick, sessions in ordinal order.
    private void StartDueCasts()
    {
        ulong tick = CurrentServerTick;
        for (int i = 0; i < _castRequests.SeatCount; i++)
        {
            PlayerSessionId sessionId = _castRequests.SeatAt(i);
            if (!_sessions.TryGet(sessionId, out ConnectedPlayer? player)
                || player == null
                || !_castRequests.TryTakeOne(
                    sessionId,
                    player.LastAcceptedCommandSequence,
                    tick,
                    out PlayerActionMessage message,
                    out SkillDefinition skill,
                    out bool tooLate))
            {
                continue;
            }

            _castResults.Add(tooLate
                ? CreateRejectedActionResult(message, CastChecks.Say(CastRefusal.TooLate))
                : StartCast(message, skill, player, player.LastAcceptedCommandSequence ?? 0));
        }
    }

    internal bool HasCastResults => _castResults.Count > 0;

    internal void DrainCastResults(List<AuthoritativeActionResult> into)
    {
        into.AddRange(_castResults);
        _castResults.Clear();
    }

    // Whether a cast of the session still refuses attacks and other skills. The motion still holds when its cast
    // is gone, and the cast holds alone where the motion does nothing, as in noclip.
    internal bool IsSeatLocked(PlayerSessionId sessionId)
    {
        ulong tick = CurrentServerTick;
        foreach (SkillCast cast in _casts)
        {
            if (cast.Message.SessionId == sessionId && cast.Skill.Timing.Locks((int)(tick - cast.StartTick)))
            {
                return true;
            }
        }

        return PlayerOf(sessionId)?.BodyMotion.IsActive == true;
    }

    // Checks a cast of a castable skill and starts it. The first refusal is the answer and has
    // cost nothing; startSequence is the command that is step 0 of the motion.
    internal AuthoritativeActionResult StartCast(
        PlayerActionMessage message,
        SkillDefinition skill,
        ConnectedPlayer player,
        ulong startSequence)
    {
        if (!TryResolveActionContext(message.SessionId, out AuthoritativeSessionActionContext? context)
            || context == null
            || PlayerOf(message.SessionId) is not { } body)
        {
            return CreateRejectedActionResult(message, "Unknown player session.");
        }

        var intent = (SkillUseIntent)message.Payload;
        ulong tick = CurrentServerTick;
        PlayerCombatant combatant = context.Combatant;
        CastFacts facts = new(
            skill,
            combatant.Health.IsAlive,
            context.SupportsCombatActions && context.InteractionMode == PlayerInteractionMode.Combat,
            IsSeatLocked(message.SessionId),
            player.Cooldowns.IsReady(skill.Key, tick),
            combatant.CurrentMana,
            combatant.Health.CurrentHealth >= combatant.Health.MaxHealth,
            body.GetWorldPosition(),
            context.CombatRayOrigin,
            context.CombatRayDirection);
        CastRefusal refusal = CastChecks.Check(facts, new CastAim(intent.AimDirection, intent.AimPoint), out Vector3 direction);

        LandingResult landing = default;
        if (refusal == CastRefusal.None && skill.Kind == SkillKind.LeapStrike)
        {
            // Check has refused a leap that names no place.
            landing = body.CheckLeap(intent.AimPoint!.Value, skill.Range);
            refusal = CastChecks.Of(landing.Problem);
        }

        Vector3 starPlace = default;
        if (refusal == CastRefusal.None && skill.Kind == SkillKind.FallingStar)
        {
            refusal = CastChecks.CheckStarPlace(
                skill, Map, body.GetWorldPosition(), context.CombatRayOrigin, intent.AimPoint!.Value, out starPlace);
        }

        if (refusal == CastRefusal.None)
        {
            // The last refusal, and it moves nobody when it refuses.
            refusal = CastChecks.Of(body.SkillMotion.Begin(
                new SkillMotionStart(skill.Timing.Motion!.Value, startSequence, direction, landing.Place)));
        }

        if (refusal != CastRefusal.None)
        {
            return CreateRejectedActionResult(message, CastChecks.Say(refusal));
        }

        combatant.TrySpendMana(skill.ManaCost);
        StartCooldown(player, skill.Key, tick + (ulong)Math.Max(0, skill.CooldownTicks), tick);
        player.VitalsDirty = true;
        // A join's hold ends first, or its release would hand the window back after the attack spent it.
        ReleaseSpawnProtectionHold(player);
        SpendSpawnProtection(player);

        CastEventDelta started = new(
            combatant.Actor.Id,
            skill.Kind,
            context.CombatRayOrigin,
            direction,
            skill.Range,
            skill.Key,
            tick,
            skill.Kind switch
            {
                SkillKind.LeapStrike => landing.Ground,
                SkillKind.FallingStar => starPlace,
                _ => null
            });
        AddCast(message, skill, combatant, direction, started);
        QueueCastEvent(started);
        return new AuthoritativeActionResult(
            message.SessionId.Value,
            message.ActionSequence,
            tick,
            Accepted: true,
            Payload: new AbilityUsedResult(skill.Key, 0, 0, 0));
    }

    // Strikes every cast that is due at this tick, oldest first. Each caster is looked at just before their
    // strike, since an earlier cast of the same pass may have killed them.
    private void AdvanceCasts(ulong tick)
    {
        // Before any strike, so that an older wave of a shouter is raised on the tick of the shout.
        BeginStrengthenings(tick);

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

    // A shout strengthens its caster from the tick its strike is due, if they still stand there to shout it.
    // Whoever does not is left to KeepCast, which drops the cast and tells its end.
    private void BeginStrengthenings(ulong tick)
    {
        foreach (SkillCast cast in _casts)
        {
            int age = (int)(tick - cast.StartTick);
            if (cast.Skill.Kind != SkillKind.Shout
                || cast.Announced
                || age < cast.Skill.Timing.TickOf(SkillMarkKind.Strike)
                || cast.Skill.Timing.IsOver(age)
                || !_sessions.TryGet(cast.Message.SessionId, out ConnectedPlayer? player)
                || player == null
                || !TryResolveAuthoritativePlayerTarget(
                    cast.Message.SessionId, out _, out IAuthoritativePlayerTarget? target)
                || target == null
                || !ReferenceEquals(target.Combatant, cast.Caster)
                || !target.IsSpawned
                || !target.IsAlive
                || !cast.Caster.Health.IsAlive
                || target.InteractionMode != PlayerInteractionMode.Combat)
            {
                continue;
            }

            // A second shout sets start and end anew.
            player.StrengthenStartTick = tick;
            player.StrengthenEndTick = tick + (ulong)Math.Max(0, cast.Skill.StrengthenTicks);
            player.StrengthenPercent = cast.Skill.StrengthenPercent;
            QueueStrengthening(new StrengthenDelta(
                cast.ActorId, player.StrengthenStartTick, player.StrengthenEndTick, player.StrengthenPercent));
            cast.Announced = true;
        }
    }

    // Drops the casts of whoever died or left Combat mode, except that a cut that has not struck yet is left to
    // AdvanceCasts, which knows from which age leaving counts for it.
    internal void EndLostCasts()
    {
        ulong tick = CurrentServerTick;
        ulong endTick = _struckCastTick == tick ? tick + 1 : tick;
        int write = 0;
        for (int read = 0; read < _casts.Count; read++)
        {
            SkillCast cast = _casts[read];
            if (KeepCast(cast, tick, endTick, modeCounts: cast.Skill.Kind != SkillKind.MeleeArc, out _))
            {
                _casts[write++] = cast;
            }
            else
            {
                _castPool.Return(cast);
            }
        }

        _casts.RemoveRange(write, _casts.Count - write);
        EndMotionsOfTheDead();
        EndStrengtheningsOfTheDead();
    }

    // With or without a cast; leaving Combat mode does not end a strengthening. A walk by index allocates nothing.
    private void EndStrengtheningsOfTheDead()
    {
        ulong tick = CurrentServerTick;
        var players = _sessions.Players;
        for (int i = 0; i < players.Count; i++)
        {
            ConnectedPlayer player = players[i];
            if (player.StrengthenEndTick <= tick
                || !TryResolveAuthoritativePlayerTarget(player.SessionId, out _, out IAuthoritativePlayerTarget? target)
                || target == null
                || target.IsAlive)
            {
                continue;
            }

            QueueStrengthening(new StrengthenDelta(
                player.ActorId, player.StrengthenStartTick, tick, player.StrengthenPercent));
            player.StrengthenStartTick = 0;
            player.StrengthenEndTick = 0;
            player.StrengthenPercent = 0;
        }
    }

    // Also of a caster whose cast is gone already: a way goes on after leaving Combat mode.
    private void EndMotionsOfTheDead()
    {
        if (!Player.Combatant.Health.IsAlive)
        {
            Player.BodyMotion.End(SkillMotionEnd.Died);
        }

        foreach (RemoteSessionPlayerState secondary in _orderedSecondaryRemotePlayers)
        {
            if (!secondary.IsAlive)
            {
                secondary.PhysicsPlayer.BodyMotion.End(SkillMotionEnd.Died);
            }
        }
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
        SkillMotionEnd motionEnd;
        if (!target.IsAlive || !cast.Caster.Health.IsAlive)
        {
            reason = CastEndReason.Died;
            motionEnd = SkillMotionEnd.Died;
        }
        else if (modeCounts && target.InteractionMode != PlayerInteractionMode.Combat)
        {
            reason = CastEndReason.LeftCombat;
            motionEnd = SkillMotionEnd.CombatLeft;
        }
        else
        {
            caster = target;
            return true;
        }

        QueueCastEnd(new CastEndDelta(cast.ActorId, cast.StartTick, endTick, reason));
        PlayerOf(cast.Message.SessionId)?.BodyMotion.End(motionEnd);
        return false;
    }

    // A session whose action numbers start anew keeps no request that was counted in the old ones.
    internal void ForgetCastRequests(PlayerSessionId sessionId) => _castRequests.Remove(sessionId);

    // A seat that is given up takes its casts along, with no message: its actor leaves the snapshot. The
    // primary seat's combatant is used again, so a rejoin would otherwise pass for the same caster.
    private void RemoveCasts(PlayerSessionId sessionId)
    {
        _castRequests.Remove(sessionId);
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
