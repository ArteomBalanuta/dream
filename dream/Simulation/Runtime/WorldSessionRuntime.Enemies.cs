using OpenTK.Mathematics;
using Dream.Multiplayer.Diagnostics;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Persistence;
using Dream.Simulation.Players;
using Dream.Simulation.Rules;
using Dream.Simulation.World;

namespace Dream.Simulation.Runtime;

// Enemies: enemy actor id allocation, the wolf population step (day and night targets) and
// player/enemy separation.
public sealed partial class WorldSessionRuntime
{
    // Actor id of the first enemy a fresh world spawns; each later spawn takes the next id. Enemy
    // ids stay inside their own range, disjoint from cube ids (ReplicatedActorIdRanges).
    public const int FirstEnemyActorId = ReplicatedActorIdRanges.FirstEnemyId;

    // Every spawned enemy gets a fresh actor id, so a respawn is a different actor on the wire
    // and a client drops the dead enemy's interpolation buffer instead of sliding it to the new
    // spawn. Part of simulation state: same-seed servers with the same history allocate the same
    // ids. A restore gives persisted enemies fresh ids from it, in ObjectId order.
    private int _nextEnemyActorId = FirstEnemyActorId;
    private bool _enemyIdsExhaustedLogged;

    // Active wolves the population step keeps: one by day, two at night (WorldDayPhase.Night).
    public const int DayWolfTarget = 1;
    public const int NightWolfTarget = 2;

    CombatFormulaService IRuntimePersistenceHost.CombatFormulas => _combatFormulaService;

    // The content a new runtime spawns its enemies from. The shipped catalog; the test assembly swaps it once at
    // startup for the shipped content without its spawn camps, so the scenario tests written for the
    // world-wide wolf population keep their one wolf (the camp tests set EnemyContent themselves).
    internal static ContentCatalog DefaultEnemyContent { get; set; } = ContentCatalog.Shipped;

    // The content the population step spawns from; a test seam for catalogs with other templates (for
    // example none with the NightExtra role, or with other camps).
    internal ContentCatalog EnemyContent { get; set; } = DefaultEnemyContent;

    ContentCatalog IRuntimePersistenceHost.EnemyContent => EnemyContent;

    // The first wolf of a world (restore with no persisted enemy), at the day spawn.
    private void SpawnInitialWolf()
    {
        SpawnEnemy(FindTemplate(EnemySpawnRole.Primary) ?? EnemyContent.Wolf, WolfSpawnPolicy.ResolveInitialSpawn(Map.Width, Map.Depth));
    }

    // The first template with the role, in the catalog's file order. Null when none has it.
    private EnemyTemplate? FindTemplate(EnemySpawnRole role)
    {
        IReadOnlyList<EnemyTemplate> templates = EnemyContent.Enemies;
        for (int i = 0; i < templates.Count; i++)
        {
            if (templates[i].SpawnRole == role)
            {
                return templates[i];
            }
        }

        return null;
    }

    private bool IsNightExtra(EnemyActor enemy)
    {
        return EnemyContent.TryGetEnemy(enemy.EnemyKind, out EnemyTemplate template)
            && template.SpawnRole == EnemySpawnRole.NightExtra;
    }

    // A new, persisted enemy of template at spawnPosition with the next enemy id. Allocates (the actor,
    // its closure, the queued row write), so it only runs on a spawn tick.
    private void SpawnEnemy(EnemyTemplate template, Vector3 spawnPosition, string? campKey = null)
    {
        if (!TryAllocateEnemyActorId(out int actorId))
        {
            return;
        }

        // The stats come from enemies.json (loaded at startup, never parsed here); EnemyFactory derives
        // damage, health and the attack interval through the enemy.* formulas.
        EnemyActor enemy = EnemyFactory.Spawn(template, spawnPosition, actorId, _events, _combatFormulaService);
        _enemies.Add(enemy);
        _persistence.PersistEnemy(enemy, campKey);
    }

    // Monotonic and deterministic. Ids are never reused (a despawned or killed wolf's id stays
    // taken), so the id is never held by a live enemy. A persisted enemy's durable identity is its
    // ObjectId (ObjectIdentityMap), not this id.
    //
    // False once the enemy range (about a billion ids) is exhausted. Spawns run on the tick, where
    // a throw would stop the server, so the spawn is refused (logged once) instead: the world goes
    // on without that enemy.
    private bool TryAllocateEnemyActorId(out int actorId)
    {
        if (_nextEnemyActorId == ReplicatedActorIdRanges.ExhaustedCounter)
        {
            if (!_enemyIdsExhaustedLogged)
            {
                _enemyIdsExhaustedLogged = true;
                NetworkDiagnosticsLog.Write("server.ids.enemy-exhausted", "the replicated enemy id range is exhausted; enemy spawns are refused");
            }

            actorId = 0;
            return false;
        }

        actorId = ReplicatedActorIdRanges.TakeEnemyId(ref _nextEnemyActorId);
        return true;
    }

    // The wolf population step: authoritative only, once per tick inside the gameplay block, after
    // WorldClock.Advance and after the enemies acted and the dead were pruned. The clock is a
    // gameplay input here, so it is a pure function of (persisted world ticks, TicksPerDay, tick
    // count), which lockstep servers must share. At most one change per tick:
    // - fewer active enemies than the target (2 at night, else 1): spawn one. With none active, the
    //   first Primary template at the day spawn. With one active at night, the role that is missing
    //   at the night spawn (a Primary when the active one is a NightExtra, otherwise a NightExtra;
    //   a catalog with no NightExtra spawns another Primary, as before the Dire Wolf);
    // - not night and more than one active: remove the owned NightExtra with the highest actor id,
    //   else the owned enemy with the highest actor id, and queue its row delete like a kill does
    //   (checkpoints never delete rows). Not night with a lone owned NightExtra active: remove it,
    //   and the spawn step above brings a Primary next tick.
    // The per-tick scan only counts; the templates are consulted on spawn and despawn ticks. An ordinary day
    // tick with one owned wolf also runs HighestOwnedNightExtraId (a scan of the active enemies, no
    // allocation).
    // A restore that already holds the night's two wolves therefore spawns no third. Allocates
    // nothing except on the spawn and despawn ticks.
    //
    // Only enemies this runtime owns an id for are removed: ones it spawned or restored, whose ids
    // are all below the enemy id counter. On a server that is every enemy. An enemy added from
    // outside with an id the runtime never handed out (a test's scripted target) still counts as
    // active, so it suppresses a spawn as before, but the dawn step never removes it.
    // Named for its call site in WorldSessionRuntime.Commands.cs, which this step keeps unchanged.
    private void EnsureWolfExists()
    {
        // M3: claims lapse and old ground items despawn, whichever population step follows.
        StepGroundItems(CurrentServerTick);

        // A world whose content has camps is populated by them instead (M2-B).
        if (EnemyContent.Camps.Count > 0)
        {
            StepSpawnCamps();
            return;
        }

        int activeWolves = 0;
        int ownedWolves = 0;
        int highestOwnedActorId = 0;
        IReadOnlyList<EnemyActor> enemies = _enemies.ActiveActors;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyActor enemy = enemies[i];
            if (!enemy.IsActive)
            {
                continue;
            }

            activeWolves++;
            int actorId = enemy.Combatant.Actor.Id;
            if (actorId < ReplicatedActorIdRanges.FirstEnemyId || actorId >= _nextEnemyActorId)
            {
                continue;
            }

            if (ownedWolves == 0 || actorId > highestOwnedActorId)
            {
                highestOwnedActorId = actorId;
            }

            ownedWolves++;
        }

        bool night = WorldClock.Phase == WorldDayPhase.Night;
        int target = night ? NightWolfTarget : DayWolfTarget;
        if (activeWolves < target)
        {
            if (activeWolves == 0)
            {
                SpawnEnemy(FindTemplate(EnemySpawnRole.Primary) ?? EnemyContent.Wolf, WolfSpawnPolicy.ResolveInitialSpawn(Map.Width, Map.Depth));
            }
            else
            {
                SpawnEnemy(ChooseMissingRoleTemplate(), WolfSpawnPolicy.ResolveNightSpawn(Map.Width, Map.Depth));
            }

            return;
        }

        if (night || ownedWolves == 0)
        {
            return;
        }

        int removeId;
        if (ownedWolves > DayWolfTarget)
        {
            removeId = HighestOwnedNightExtraId();
            if (removeId == 0)
            {
                removeId = highestOwnedActorId;
            }
        }
        else if (activeWolves == ownedWolves)
        {
            // A lone NightExtra at dawn (its Primary died in the night) is removed; the next tick's
            // spawn step brings the day's Primary, so a Dire does not stay all day.
            removeId = HighestOwnedNightExtraId();
        }
        else
        {
            return;
        }

        if (removeId != 0 && _enemies.Remove(removeId))
        {
            DeletePersistedEnemy(removeId);
        }
    }

    // ---- spawn camps (M2-B) ----

    // Per camp: the respawn timers of its missing members, as due world ticks (ascending, since every
    // timer uses the same delay), and the ring slot of the next spawn. Seeded is false until the camp's
    // first fill (and again after a night camp's dawn despawn): a camp fills at once then, and only the
    // members that die afterwards wait RespawnTicks.
    private sealed class CampState(SpawnCamp camp, int respawnTicks)
    {
        public readonly SpawnCamp Camp = camp;
        public readonly int RespawnTicks = respawnTicks;
        public readonly long[] Due = new long[camp.Count];
        public int Pending;
        public int NextSlot;
        public bool Seeded;

        // Consecutive camp steps on which the day/out-of-band despawn wanted to remove a member and
        // could not. Reset on every successful removal and whenever the camp has no survivors left.
        public int DespawnBlockedTicks;
    }

    // How long the dawn despawn waits for a member that looks busy before it stops honouring that
    // member's damage ledger. Three seconds of simulation, the same patience as spawn protection.
    private const int DawnDespawnPatienceTicks = PlayerRespawnRules.SpawnProtectionTicks;

    private CampState[] _campStates = [];
    private readonly Dictionary<string, int> _campIndexByKey = new(StringComparer.Ordinal);
    private int[] _campAlive = [];
    private ContentCatalog? _campStatesFor;

    // Positions the camp spawn must keep clear of (the homes of the active enemies); reused per spawn tick.
    private readonly List<Vector3> _campOccupiedScratch = [];
    private readonly List<int> _legacyEnemyScratch = [];

    // True when the states were just (re)built: the first camp step for this content.
    private bool EnsureCampStates()
    {
        if (ReferenceEquals(_campStatesFor, EnemyContent))
        {
            return false;
        }

        IReadOnlyList<SpawnCamp> camps = EnemyContent.Camps;
        _campStates = new CampState[camps.Count];
        _campAlive = new int[camps.Count];
        _campIndexByKey.Clear();
        for (int i = 0; i < camps.Count; i++)
        {
            // Respawn is counted in simulation ticks, never wall time.
            int ticks = (int)Math.Max(1d, Math.Ceiling(camps[i].RespawnSeconds * (double)SimulationClock.AuthoritativeTicksPerSecond));
            _campStates[i] = new CampState(camps[i], ticks);
            _campIndexByKey[camps[i].Key] = i;
        }

        _campStatesFor = EnemyContent;
        return true;
    }

    // The camp population step: authoritative only, once per tick at the place the wolf step runs.
    // Counts the active members of each camp (through the bridge's actor id to camp key map, so a
    // restored enemy counts too), starts a respawn timer for each missing member, and spawns at most one
    // due member per camp per tick, in camp file order. A night camp exists only at night: by day its
    // members are removed one per tick (rows deleted like a kill) and its timers dropped.
    // Pure function of the persisted world ticks, the content and the tick count; allocates nothing
    // except on a spawn or despawn tick.
    private void StepSpawnCamps()
    {
        bool firstFill = EnsureCampStates();
        if (firstFill)
        {
            DropLegacyCamplessEnemies();
        }

        int[] alive = _campAlive;
        Array.Clear(alive);
        IReadOnlyList<EnemyActor> enemies = _enemies.ActiveActors;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyActor enemy = enemies[i];
            if (enemy.IsActive
                && _persistence.TryGetEnemyCampKey(enemy.Combatant.Actor.Id, out string campKey)
                && _campIndexByKey.TryGetValue(campKey, out int campIndex))
            {
                alive[campIndex]++;
            }
        }

        long now = WorldClock.WorldTicks;
        bool night = WorldClock.Phase == WorldDayPhase.Night;
        for (int c = 0; c < _campStates.Length; c++)
        {
            CampState state = _campStates[c];
            if (firstFill)
            {
                // A restart restores the camp's survivors in the first ring slots, so new members take the
                // next ones. The camp then refills at once (Seeded is false), which is accepted: a restart
                // does not preserve the respawn timers of the members that were dead.
                state.NextSlot = alive[c];
            }

            SpawnCamp camp = state.Camp;
            // A camp outside its world-size band behaves like a night camp by day: never filled, and its
            // survivors (if any) are removed one per tick.
            if (!camp.ExistsOn(Map.Width) || (camp.Night && !night))
            {
                state.Pending = 0;
                state.Seeded = false;
                if (alive[c] > 0)
                {
                    // The wait for a member in a fight has an end: once the despawn has been blocked for
                    // DawnDespawnPatienceTicks in a row, a lifetime damage ledger no longer holds the member
                    // back. Without an end the camp never finished despawning and accumulated night enemies
                    // across days (see RemoveHighestCampMember).
                    bool removed = RemoveHighestCampMember(
                        c,
                        ignoreContributors: state.DespawnBlockedTicks >= DawnDespawnPatienceTicks);
                    state.DespawnBlockedTicks = removed ? 0 : state.DespawnBlockedTicks + 1;
                }
                else
                {
                    state.DespawnBlockedTicks = 0;
                }

                continue;
            }

            long delay = state.Seeded ? state.RespawnTicks : 0;
            int missing = camp.Count - alive[c] - state.Pending;
            for (; missing > 0; missing--)
            {
                state.Due[state.Pending++] = now + delay;
            }

            state.Seeded = true;
            if (state.Pending > 0 && state.Due[0] <= now)
            {
                state.Pending--;
                Array.Copy(state.Due, 1, state.Due, 0, state.Pending);
                if (EnemyContent.TryGetEnemy(camp.Template, out EnemyTemplate template))
                {
                    // A member with no free place (solid terrain, the world spawn's aggro range, or the others
                    // standing there) is skipped; the camp retries after its respawn delay.
                    _campOccupiedScratch.Clear();
                    for (int i = 0; i < enemies.Count; i++)
                    {
                        if (enemies[i].IsActive)
                        {
                            _campOccupiedScratch.Add(enemies[i].HomePosition);
                        }
                    }

                    if (WolfSpawnPolicy.TryResolveCampSpawn(
                            Map,
                            camp,
                            state.NextSlot++,
                            _worldSpawn,
                            Math.Max(template.AggroRange, template.AttackRange),
                            _campOccupiedScratch,
                            out Vector3 spawnPosition))
                    {
                        SpawnEnemy(template, spawnPosition, camp.Key);
                    }
                }
            }
        }
    }

    // The first camp fill of a world drops the owned enemies with no camp key (rows from before the camps):
    // the camps populate the world now, so they would be extras, and a night wolf would last all day.
    private void DropLegacyCamplessEnemies()
    {
        _legacyEnemyScratch.Clear();
        IReadOnlyList<EnemyActor> enemies = _enemies.ActiveActors;
        for (int i = 0; i < enemies.Count; i++)
        {
            int actorId = enemies[i].Combatant.Actor.Id;
            if (enemies[i].IsActive
                && actorId >= ReplicatedActorIdRanges.FirstEnemyId
                && actorId < _nextEnemyActorId
                && !_persistence.TryGetEnemyCampKey(actorId, out _))
            {
                _legacyEnemyScratch.Add(actorId);
            }
        }

        for (int i = 0; i < _legacyEnemyScratch.Count; i++)
        {
            if (_enemies.Remove(_legacyEnemyScratch[i]))
            {
                DeletePersistedEnemy(_legacyEnemyScratch[i]);
            }
        }
    }

    // Dawn removes a night camp's highest-id member, but not one in a fight: with damage contributors, or
    // chasing or attacking, it stays and is removed on a later tick once it idles. Contributors are a
    // lifetime damage ledger, not a combat flag - nothing clears them outside a session detach - so the
    // caller stops honouring them once the despawn has been blocked for DawnDespawnPatienceTicks in a row.
    // The behaviour-state test is never waived: an enemy in an actual fight stops chasing on its own.
    // Returns true when a member was removed.
    private bool RemoveHighestCampMember(int campIndex, bool ignoreContributors = false)
    {
        int removeId = 0;
        IReadOnlyList<EnemyActor> enemies = _enemies.ActiveActors;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyActor enemy = enemies[i];
            int actorId = enemy.Combatant.Actor.Id;
            if (enemy.IsActive
                && actorId > removeId
                && (ignoreContributors || enemy.Contributors.Length == 0)
                && enemy.BehaviorState != EnemyBehaviorState.Chasing
                && enemy.BehaviorState != EnemyBehaviorState.Attacking
                && _persistence.TryGetEnemyCampKey(actorId, out string campKey)
                && _campIndexByKey.TryGetValue(campKey, out int index)
                && index == campIndex)
            {
                removeId = actorId;
            }
        }

        if (removeId != 0 && _enemies.Remove(removeId))
        {
            DeletePersistedEnemy(removeId);
            return true;
        }

        return false;
    }

    // The template for the night slot: a NightExtra unless an active enemy already is one.
    private EnemyTemplate ChooseMissingRoleTemplate()
    {
        IReadOnlyList<EnemyActor> enemies = _enemies.ActiveActors;
        bool hasNightExtra = false;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i].IsActive && IsNightExtra(enemies[i]))
            {
                hasNightExtra = true;
                break;
            }
        }

        EnemyTemplate? template = FindTemplate(hasNightExtra ? EnemySpawnRole.Primary : EnemySpawnRole.NightExtra);
        return template ?? FindTemplate(EnemySpawnRole.Primary) ?? EnemyContent.Wolf;
    }

    // The highest actor id among active, runtime-owned NightExtra enemies; 0 when there is none.
    private int HighestOwnedNightExtraId()
    {
        int highest = 0;
        IReadOnlyList<EnemyActor> enemies = _enemies.ActiveActors;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyActor enemy = enemies[i];
            int actorId = enemy.Combatant.Actor.Id;
            if (!enemy.IsActive
                || actorId < ReplicatedActorIdRanges.FirstEnemyId
                || actorId >= _nextEnemyActorId
                || actorId <= highest
                || !IsNightExtra(enemy))
            {
                continue;
            }

            highest = actorId;
        }

        return highest;
    }

    private void ResolvePlayerEnemySeparation(List<IAuthoritativePlayerTarget> playerTargets)
    {
        IReadOnlyList<EnemyActor> enemies = _enemies.ActiveActors;
        foreach (IAuthoritativePlayerTarget playerTarget in playerTargets)
        {
            // A noclipping seat is not displaced by world collision - any seat, not just the primary
            // one: every seat holds its own Player and its own noclip toggle.
            if (playerTarget.IsNoclipEnabled)
            {
                continue;
            }

            // A dash or a leap passes through enemies; the push works again once the way is over.
            Player? body = PlayerOf(playerTarget.SessionId);
            if (body is not null && body.BodyMotion.IsTravelling)
            {
                continue;
            }

            Vector3 resolvedPosition = playerTarget.Position;
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyActor actor = enemies[i];
                if (!actor.IsActive)
                {
                    continue;
                }

                // A wolf shoves only a player whose body overlaps its own vertically: a player standing on a
                // pillar or above a floor is not pushed off it by a wolf below.
                float playerBottom = resolvedPosition.Y - EnemyActor.PlayerHalfHeight - actor.Position.Y;
                float playerTop = resolvedPosition.Y + EnemyActor.PlayerHalfHeight - actor.Position.Y;
                if (playerBottom >= actor.CollisionHeight || playerTop <= 0f)
                {
                    continue;
                }

                resolvedPosition = EnemyPlayerCollisionResolver.ResolvePlayerPosition(
                    resolvedPosition,
                    actor.Position,
                    WolfDefinition.PlayerSeparationDistance,
                    -actor.Forward);
            }

            if ((resolvedPosition - playerTarget.Position).LengthSquared > 0.000001f)
            {
                // SetWorldPosition ends a motion, and a wolf within reach must not cancel a cast.
                if (body is not null && body.BodyMotion.IsActive)
                {
                    body.CorrectWorldPosition(resolvedPosition);
                }
                else
                {
                    playerTarget.SetWorldPosition(resolvedPosition);
                }
            }
        }
    }

    // The body of a seat; null for a target that is no seat of this runtime.
    private Player? PlayerOf(PlayerSessionId sessionId)
    {
        if (_secondaryRemotePlayers.TryGetValue(sessionId, out RemoteSessionPlayerState? secondary))
        {
            return secondary.PhysicsPlayer;
        }

        return sessionId == ResolvePrimaryControlledSessionId() ? Player : null;
    }
}
