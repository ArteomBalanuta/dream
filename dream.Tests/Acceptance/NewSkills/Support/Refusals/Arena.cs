using System.Text;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Server;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Refusals;

// One hit as the server's world tells it: on which tick, whom, and how much.
internal readonly record struct Hit(ulong Tick, int TargetId, int Amount);

// What the server said to a cast. Start is the tick on which the cooldown began, 0 for a refused one: the ticks of the
// marks count from it. Raw is null when no answer came.
internal readonly record struct Answer(bool Accepted, string Reason, ulong Start, AuthoritativeActionResult? Raw);

// A real server on a database of its own, stepped by hand, with players connected over loopback (Fighter). It knows the
// game by what a client can send and what the world tells, so a test of the server's rules needs no name of a slice.
internal sealed class Arena : IDisposable
{
    // Where every enemy that a test did not ask for waits.
    private static readonly Vector3 Pen = new(50f, 1f, 50f);

    private readonly MigrationTestDatabase? _ownDatabase;
    private readonly List<Fighter> _fighters = [];
    private readonly Dictionary<int, Vector3> _held = [];

    public Arena(string id, MigrationTestDatabase? database = null, bool pvp = false)
    {
        Late = new Late(id);
        _ownDatabase = database == null ? new MigrationTestDatabase() : null;
        Server = WireLoopbackServer.StartAsync(ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
            (database ?? _ownDatabase!).DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)))).GetAwaiter().GetResult();
        Late = Late.With(World);

        // The tests' content has no camps, and such a world removes every spawned enemy but one by day.
        World.EnemyContent = ContentCatalog.Shipped;
        World.PvpEnabled = pvp;
        Events.Subscribe<DamageAppliedEvent>(hit => Hits.Add(new Hit(Tick, hit.Actor.Id, hit.Amount)));
    }

    public Late Late { get; }

    public WireLoopbackServer Server { get; }

    public WorldSessionRuntime World => Server.Runtime;

    public SceneEventHub Events => Late.Get<SceneEventHub>(World, "_events");

    public ulong Tick => World.CurrentServerTick;

    // Everything that lost health, enemies and players, in order.
    public List<Hit> Hits { get; } = [];

    // Runs before the server's tick in every step.
    public Action? BeforeTick { get; set; }

    // A test that shares its database between two arenas starts the second only after the first is disposed.
    public static void Run(string id, Action<Arena> act, MigrationTestDatabase? database = null, bool pvp = false)
    {
        using Arena arena = new(id, database, pvp);
        act(arena);
    }

    // Joins over loopback, in Combat mode. at: the body's centre, 0.5 m above the ground it stands on.
    public Fighter Join(string name, Vector3? at = null)
    {
        Fighter fighter = new(this, name, Server.ConnectAndJoinAsync(name).GetAwaiter().GetResult());
        _fighters.Add(fighter);
        Step();
        if (at is Vector3 place)
        {
            fighter.Place(place);
        }

        return fighter;
    }

    // One command of every player and one tick of the server at a time.
    public void Step(int ticks = 1)
    {
        for (int i = 0; i < ticks; i++)
        {
            foreach (Fighter fighter in _fighters)
            {
                fighter.SendCommand();
            }

            foreach (EnemyActor enemy in World.Enemies.ActiveActors)
            {
                enemy.SetPosition(_held.TryGetValue(enemy.Combatant.Actor.Id, out Vector3 at) ? at : Pen);
            }

            BeforeTick?.Invoke();
            Server.TickAsync().GetAwaiter().GetResult();
        }
    }

    // A living enemy that stands still at this place on the ground, with so much health that no hit kills it. A wolf by
    // default. Beside a protected player it does not bite.
    public EnemyActor Enemy(Vector3 ground, int health = 100_000, string kind = "wolf")
    {
        Assert.True(_fighters.Count > 0, $"{Late.Id}: an enemy needs a player to be spawned near");
        HashSet<int> before = [.. World.Enemies.ActiveActors.Select(e => e.Combatant.Actor.Id)];
        (bool ok, string message) = World.DevSpawn(_fighters[0].Session, kind, 1, 3f);
        Assert.True(ok, $"{Late.Id}: {message}");
        EnemyActor enemy = World.Enemies.ActiveActors.Single(e => !before.Contains(e.Combatant.Actor.Id));
        enemy.Combatant.Health.SetAuthoritativeState(health, Math.Max(health, enemy.Combatant.Health.MaxHealth));
        Hold(enemy, ground);
        return enemy;
    }

    public void Hold(EnemyActor enemy, Vector3 ground)
    {
        _held[enemy.Combatant.Actor.Id] = ground;
        enemy.SetPosition(ground);
    }

    // Puts solid blocks into the server's world, by the corner of their cells: (44, 1, 46) stands on flat ground. A client
    // that is already there does not learn of it from the server; a scene gets it by Stage.Block.
    public void Block(params Vector3[] cells)
    {
        foreach (Vector3 cell in cells)
        {
            Assert.True(World.Map.AddCube(cell), $"{Late.Id}: no block could be put at {cell}");
        }
    }

    public IEnumerable<Hit> HitsOn(EnemyActor enemy) => Hits.Where(hit => hit.TargetId == enemy.Combatant.Actor.Id);

    public IEnumerable<Hit> HitsOn(Fighter fighter) => Hits.Where(hit => hit.TargetId == fighter.ActorId);

    // Writes the world and its players into the database, for tests that start a second server on it.
    public void Save()
    {
        World.PersistCheckpoint();
        Assert.True(World.PersistenceWrites?.Flush(TimeSpan.FromSeconds(30)) ?? true, $"{Late.Id}: the database was not written");
    }

    public void Dispose()
    {
        Server.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _ownDatabase?.Dispose();
    }

    internal void Remove(Fighter fighter) => _fighters.Remove(fighter);
}

// A player connected over loopback who sends what a changed client could send, too.
internal sealed class Fighter
{
    private const int AnswerTicks = 40;

    private readonly Arena _arena;

    internal Fighter(Arena arena, string name, WireLoopbackClient wire)
    {
        _arena = arena;
        Wire = wire;
        Session = new PlayerSessionId(name);
    }

    public WireLoopbackClient Wire { get; }

    public PlayerSessionId Session { get; }

    // What every command says until it is changed.
    public PlayerMoveIntent Move { get; set; } = PlayerMoveIntent.None;

    public Vector3 Facing { get; set; } = Vector3.UnitZ;

    public bool Attack { get; set; }

    public PlayerInteractionMode Mode { get; set; } = PlayerInteractionMode.Combat;

    // Enemies and other players leave a protected player alone. An attack ends the protection, so it is renewed each tick.
    public bool Protected { get; set; } = true;

    public IAuthoritativePlayerTarget Body
    {
        get
        {
            Assert.True(_arena.World.TryGetSessionPlayerTarget(Session, out IAuthoritativePlayerTarget? body), $"{_arena.Late.Id}: {Session.Value} is not in the world");
            return body!;
        }
    }

    public Vector3 Position => Body.Position;

    public int ActorId => Body.ActorId;

    public PlayerCombatant Combatant => Body.Combatant;

    public ConnectedPlayer Seat
    {
        get
        {
            Assert.True(_arena.World.Sessions.TryGet(Session, out ConnectedPlayer? seat), $"{_arena.Late.Id}: {Session.Value} has no seat");
            return seat!;
        }
    }

    public void Place(Vector3 at)
    {
        Body.SetWorldPosition(at);
        _arena.Step(2);
    }

    // Full health and mana, and no cooldown.
    public void Refresh()
    {
        Combatant.Health.SetAuthoritativeState(Combatant.Health.MaxHealth, Combatant.Health.MaxHealth);
        Combatant.SetMana(Combatant.MaxMana);
        _arena.Late.Call(Seat.Cooldowns, "Clear");
    }

    // Every hit of this player rolls the same damage and none is critical, so a skill of 120 percent does 120. New equipment
    // or a new level takes it back.
    public void SteadyDamage(int damage = 100) => _arena.Late.Set(Combatant, nameof(PlayerCombatant.DerivedStats),
        Combatant.DerivedStats with { MinDamage = damage, MaxDamage = damage, CriticalChance = -1f });

    public bool IsReady(string skill) => (bool)_arena.Late.Call(Seat.Cooldowns, "IsReady", skill, _arena.Tick)!;

    // Asks for a cast and steps until the server has answered.
    public Answer Cast(string skill, Vector3? aim = null, Vector3? target = null) =>
        Send(Request(_arena.Late.Id, skill, aim, target), skill);

    // Any other action, answered in the same way. skill: whose cooldown tells the start.
    public Answer Send(IPlayerActionPayload payload, string? skill = null)
    {
        bool ready = skill == null || IsReady(skill);

        // A held attack is used by the server under the command's sequence, so the next action has to be past it,
        // as the game's own client is.
        if (Wire.SentCommandSequence > Wire.SentActionSequence)
        {
            _arena.Late.Set(Wire, "_actionSequence", Wire.SentCommandSequence);
        }

        Wire.SendActionAsync(payload).GetAwaiter().GetResult();
        ulong sequence = Wire.SentActionSequence;
        ulong start = 0;
        for (int i = 0; i < AnswerTicks; i++)
        {
            _arena.Step();
            if (skill != null && ready && start == 0 && !IsReady(skill))
            {
                start = _arena.Tick;
            }

            if (Received<ServerActionMessage>().Select(m => m.Result).LastOrDefault(r => r.ActionSequence == sequence && r.SessionId == Session.Value) is { } result)
            {
                return new Answer(result.Accepted, result.Rejection?.Reason ?? "", result.Accepted ? start : 0, result);
            }
        }

        return new Answer(false, "", 0, null);
    }

    // A cast that must be accepted. The message says what the server answered.
    public ulong MustCast(string skill, Vector3? aim = null, Vector3? target = null)
    {
        Answer answer = Cast(skill, aim, target);
        Assert.True(answer.Accepted, $"{_arena.Late.Id}: the server refused {skill}: {(answer.Raw == null ? "no answer" : answer.Reason)}");
        Assert.True(answer.Start > 0, $"{_arena.Late.Id}: {skill} was accepted and started no cooldown");
        return answer.Start;
    }

    // The request as the game's own client type. target goes into the place a request has beside its direction; a build
    // whose request has no such place is asked without it, and answers for itself.
    public static IPlayerActionPayload Request(string id, string skill, Vector3? aim = null, Vector3? target = null)
    {
        System.Reflection.ConstructorInfo made = typeof(SkillUseIntent).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        bool aimed = false;
        bool named = false;
        object?[] arguments = [.. made.GetParameters().Select(p =>
        {
            if (p.ParameterType == typeof(string) && !named)
            {
                named = true;
                return skill;
            }

            if (p.ParameterType == typeof(Vector3?))
            {
                Vector3? value = aimed ? target : aim;
                aimed = true;
                return value;
            }

            return p.HasDefaultValue ? p.DefaultValue : null;
        })];
        Assert.True(named, $"{id}: a cast request names no skill");
        return (IPlayerActionPayload)made.Invoke(arguments);
    }

    // Sends an action whose JSON was changed by hand: "1e39" reads as infinity, and a field can be left out or added.
    public void SendChanged(IPlayerActionPayload payload, Func<string, string> change)
    {
        Late late = _arena.Late;
        late.Set(Wire, "_actionSequence", Wire.SentActionSequence + 1);
        PlayerActionMessage message = new(Session, Wire.SentActionSequence, payload);
        ulong outbound = late.Get<ulong>(Wire, "_outboundSequence") + 1;
        late.Set(Wire, "_outboundSequence", outbound);
        byte[] bytes = late.Get<TransportJsonCodec>(Wire, "_codec").Encode(
            new TransportEnvelope(TransportEnvelope.CurrentProtocolVersion, message.MessageKind, outbound), message);
        byte[] changed = Encoding.UTF8.GetBytes(change(Encoding.UTF8.GetString(bytes)));
        late.Get<System.Net.Sockets.NetworkStream>(Wire, "_stream").Write(late.Get<LengthPrefixedMessageFramer>(Wire, "_framer").Frame(changed));
    }

    // Every message of this kind the client has been sent up to the last tick.
    public IReadOnlyList<T> Received<T>()
    {
        Wire.WaitForSnapshotTickAsync(_arena.Tick).GetAwaiter().GetResult();
        return [.. Wire.Frames.Select(frame => frame.Decoded.Message).OfType<T>()];
    }

    // Closes the connection as a lost one is closed; the same name can join again.
    public void Leave()
    {
        _arena.Remove(this);
        _arena.Server.DisconnectAsync(Wire).GetAwaiter().GetResult();
    }

    internal void SendCommand()
    {
        if (Protected)
        {
            Seat.ProtectedThroughTick = ulong.MaxValue;
        }

        Wire.SendCommandAsync(Mode, Move, Facing, Attack).GetAwaiter().GetResult();
    }
}
