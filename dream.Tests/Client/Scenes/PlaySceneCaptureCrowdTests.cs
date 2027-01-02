using System.Reflection;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Presentation;
using Dream.Client.Replication;
using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Client.World;
using Dream.Multiplayer.Protocol;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Effects;
using Dream.Rendering.Equipment;
using Dream.Server;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Acceptance.Toolkit.Captures;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;

namespace Dream.Tests.Client.Scenes;

// The made-up players a capture adds for the presenter: CaptureCrowd by itself.
public sealed class PlaySceneCaptureCrowdTests : IDisposable
{
    private readonly ClientWorldSession _world =
        new(WorldDefaults.StartupFloorSize, new Vector3(5f, 1.5f, 5f), new SceneEventHub());
    private readonly CaptureCrowd _crowd = new();

    public PlaySceneCaptureCrowdTests() => Centre = OpenFloor(Map);

    private Map Map => _world.Map;

    // The middle of a cell of bare floor with nothing built or sculpted within four cells of it.
    private Vector3 Centre { get; }

    private static Vector3 OpenFloor(Map map)
    {
        bool Bare(int x, int z) => Enumerable.Range(-4, 9).All(dx => Enumerable.Range(-4, 9).All(dz =>
            map.TryGetCubeAtCell(x + dx, 0, z + dz) != null
            && Enumerable.Range(1, 8).All(y => map.TryGetGeometryCellAtCell(x + dx, y, z + dz) == null)));
        for (int x = 4; x < WorldDefaults.StartupFloorSize - 4; x++)
        {
            for (int z = 4; z < WorldDefaults.StartupFloorSize - 4; z++)
            {
                if (Bare(x, z))
                {
                    return new Vector3(x + 0.5f, 1.5f, z + 0.5f);
                }
            }
        }

        throw new InvalidOperationException("no open floor in the world");
    }

    public void Dispose() => _world.Dispose();

    private static ServerSnapshotEnvelope Envelope(ulong tick, params ActorSnapshot[] actors) => new(
        tick,
        new Dictionary<string, ulong>(),
        actors,
        PlayerInteractionMode.Combat,
        null,
        Array.Empty<WorldMutationDelta>(),
        Array.Empty<DamageEventDelta>());

    private ActorSnapshot[] Added(ulong tick) =>
        _crowd.AddTo(Envelope(tick), Map).Actors.OrderByDescending(actor => actor.ActorId).ToArray();

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length;

    [Fact]
    public void Without_A_Crowd_The_Snapshot_Itself_Comes_Back_And_Nothing_Is_Allocated()
    {
        ServerSnapshotEnvelope snapshot = Envelope(7);
        Map map = Map;
        Assert.Equal(0, _crowd.Count);
        Assert.Equal(snapshot, _crowd.AddTo(snapshot, map));
        Assert.Same(snapshot.Actors, _crowd.AddTo(snapshot, map).Actors);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _crowd.AddTo(snapshot, map);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void The_Received_Actors_Stay_First_And_Unchanged()
    {
        ActorSnapshot real = new(4, CreatureKind.Player, "real", Centre, Vector3.UnitZ, 40, 90, true);
        ServerSnapshotEnvelope snapshot = Envelope(7, real);
        _crowd.Show(8, Centre);

        ServerSnapshotEnvelope added = _crowd.AddTo(snapshot, Map);

        Assert.Equal(9, added.Actors.Count);
        Assert.Equal(real, added.Actors[0]);
        Assert.Single(snapshot.Actors);
        Assert.Equal(snapshot with { Actors = added.Actors }, added);
    }

    [Fact]
    public void Eight_Figures_Have_Ids_Sessions_Names_And_No_Stance()
    {
        _crowd.Show(8, Centre);

        ActorSnapshot[] actors = Added(100);

        Assert.Equal(8, _crowd.Count);
        Assert.Equal([-1, -2, -3, -4, -5, -6, -7, -8], actors.Select(actor => actor.ActorId));
        for (int i = 0; i < actors.Length; i++)
        {
            ActorSnapshot actor = actors[i];
            Assert.Equal(CreatureKind.Player, actor.Kind);
            Assert.StartsWith("capture-crowd-", actor.SessionId);
            Assert.EndsWith($"-{i}", actor.SessionId);
            Assert.Equal($"Crowd {i + 1}", actor.DisplayName);
            Assert.True(actor.IsAlive);
            Assert.Equal(100, actor.CurrentHealth);
            Assert.Equal(100, actor.MaxHealth);
            Assert.Null(actor.InteractionMode);
            Assert.Equal(HeldLightKind.None, actor.HeldLight);
        }

        string guid = actors[0].SessionId!["capture-crowd-".Length..^2];
        Assert.True(Guid.TryParse(guid, out _), guid);
        Assert.All(actors, actor => Assert.Contains(guid, actor.SessionId));
    }

    [Fact]
    public void Two_Figures_Wear_Each_Set_And_Hold_Its_Weapons()
    {
        (string Set, string Main, string Off)[] kits =
        [
            ("leather", "held.weapon.dagger", "held.shield.buckler"),
            ("iron", "held.weapon.mace", "held.shield.kite"),
            ("plate", "held.weapon.sword", "held.shield.kite"),
            ("sorcerer", "held.weapon.short-sword", "held.shield.tower"),
        ];
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;
        _crowd.Show(8, Centre);

        ActorSnapshot[] actors = Added(100);

        for (int i = 0; i < actors.Length; i++)
        {
            (string setId, string main, string off) = kits[i % 4];
            PlayerEquipmentVisuals shown = PlayerEquipmentVisuals.Parse(actors[i].VisualKey);
            foreach (string id in PlayerEquipmentVisuals.KeyFields.Select(shown.Get).OfType<string>())
            {
                Assert.True(catalog.TryGet(id, out _), $"the catalogue does not know {id}");
            }

            Assert.Equal(main, shown.MainHand);
            Assert.Equal(off, shown.OffHand);
            EquipmentSet set = catalog.Sets.Single(candidate => candidate.Id == setId);
            Dictionary<EquipmentSlot, string> expected = [];
            foreach (EquipmentItem item in set.Items.ToArray().OrderBy(item => item.VisualId, StringComparer.Ordinal))
            {
                expected.TryAdd(item.Slot, item.VisualId);
            }

            Assert.NotEmpty(expected);
            foreach (EquipmentSlot slot in PlayerEquipmentVisuals.KeyFields)
            {
                if (slot is not (EquipmentSlot.MainHand or EquipmentSlot.OffHand))
                {
                    Assert.Equal(expected.GetValueOrDefault(slot), shown.Get(slot));
                }
            }
        }
    }

    [Fact]
    public void The_Place_Comes_From_The_Server_Tick_On_A_Closed_Circle()
    {
        const ulong Start = 5000;
        // One lap: 2 pi * 3 m at 0.64 m/s, 64 ticks a second.
        const ulong Lap = 1885;
        _crowd.Show(8, Centre);
        ActorSnapshot[] first = Added(Start);

        for (ulong tick = Start; tick <= Start + Lap; tick += 2)
        {
            ActorSnapshot[] now = Added(tick);
            ActorSnapshot[] next = Added(tick + 2);
            for (int i = 0; i < 8; i++)
            {
                Assert.Equal(3f, Flat(now[i].Position, Centre), 3);
                Vector3 step = next[i].Position - now[i].Position;
                Assert.Equal(PlayerSimulationTuning.DefaultWalkSpeed * 2f / 64f, step.Length, 3);
                // It looks where it goes.
                Assert.Equal(1f, now[i].Facing.Length, 3);
                Assert.True(Vector3.Dot(now[i].Facing, step.Normalized()) > 0.99f);
                // Each at its own place: an eighth of the circle to the next.
                Assert.Equal(6f * MathF.Sin(MathF.PI / 8f), Flat(now[i].Position, now[(i + 1) % 8].Position), 3);
            }
        }

        // The same tick gives the same place, whatever came in between; a lap later they are back.
        ActorSnapshot[] again = Added(Start);
        ActorSnapshot[] lapped = Added(Start + Lap);
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(first[i].Position, again[i].Position);
            Assert.True(Flat(first[i].Position, lapped[i].Position) < 0.01f);
        }
    }

    [Fact]
    public void The_Centre_Stays_While_The_Number_Changes_And_A_New_Crowd_Is_New()
    {
        Vector3 elsewhere = Centre + new Vector3(6f, 0f, 0f);
        _crowd.Show(8, Centre);
        ActorSnapshot[] eight = Added(100);

        _crowd.Show(3, elsewhere);
        ActorSnapshot[] three = Added(100);

        Assert.Equal(3, _crowd.Count);
        Assert.Equal(eight.Take(3), three);

        _crowd.Show(0, elsewhere);
        Assert.Equal(0, _crowd.Count);
        Assert.Empty(Added(100));

        _crowd.Show(3, elsewhere);
        ActorSnapshot[] again = Added(100);
        Assert.All(again, actor => Assert.Equal(3f, Flat(actor.Position, elsewhere), 3));
        Assert.Empty(again.Select(actor => actor.SessionId).Intersect(eight.Select(actor => actor.SessionId)));

        _crowd.Clear();
        Assert.Equal(0, _crowd.Count);
        Assert.Empty(Added(100));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(9)]
    public void A_Number_Outside_0_To_8_Is_Refused_And_Changes_Nothing(int players)
    {
        _crowd.Show(3, Centre);
        ActorSnapshot[] before = Added(100);

        Assert.Throws<ArgumentOutOfRangeException>(() => _crowd.Show(players, Centre + new Vector3(6f, 0f, 0f)));

        Assert.Equal(3, _crowd.Count);
        Assert.Equal(before, Added(100));
    }

    // At tick 0 the first figure is 3 m along x from the centre, the fifth 3 m the other way.
    [Fact]
    public void Feet_Follow_The_Ground_Below()
    {
        _crowd.Show(8, Centre);
        Assert.All(Added(0), actor => Assert.Equal(1.5f, actor.Position.Y, 3));

        // A block on the path is stood on; the others stay on the floor.
        Vector3 ahead = new(MathF.Floor(Centre.X) + 3f, 1f, MathF.Floor(Centre.Z));
        Assert.True(Map.AddCube(ahead));
        ActorSnapshot[] stepped = Added(0);
        Assert.Equal(2.5f, stepped[0].Position.Y, 3);
        Assert.Equal(1.5f, stepped[4].Position.Y, 3);

        // A wall higher than the probe: the centre's height.
        for (int y = 2; y <= 4; y++)
        {
            Assert.True(Map.AddCube(ahead with { Y = y }));
        }

        Assert.Equal(1.5f, Added(0)[0].Position.Y, 3);
    }

    [Theory]
    [InlineData(4.5f, 1.5f)]    // a ledge: down to the floor
    [InlineData(12.5f, 12.5f)]  // no ground within reach: the centre's height
    public void Above_The_Floor_Feet_Drop_To_The_Ground_Or_Keep_The_Centres_Height(float centreY, float expected)
    {
        _crowd.Show(8, new Vector3(Centre.X, centreY, Centre.Z));

        Assert.All(Added(0), actor => Assert.Equal(expected, actor.Position.Y, 3));
    }
}

// The crowd in a real PlayScene (no GL) behind a loopback server, set through the scene's own field.
public sealed class PlaySceneCaptureCrowdSceneTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    private sealed class Stage : IAsyncDisposable
    {
        private readonly MigrationTestDatabase _database = new();

        public WireLoopbackServer Server { get; private set; } = null!;

        public HeadlessPlayScene Client { get; private set; } = null!;

        public HeadlessPlayScene Friend { get; private set; } = null!;

        public CaptureCrowd Crowd => Field<CaptureCrowd>("_captureCrowd");

        public ClientScenePresenter Presenter => Field<ClientScenePresenter>("_scenePresenter");

        public ClientPredictionReconciler Predictions => Field<ClientPredictionReconciler>("_predictionReconciler");

        public ServerSnapshotEnvelope Last => Client.Applied.OfType<ServerSnapshotMessage>().Last().Snapshot;

        public Vector3 Body => Client.World.Player.GetWorldPosition();

        private T Field<T>(string name) => (T)typeof(PlayScene).GetField(name, Fields)!.GetValue(Client.Scene)!;

        public static async Task<Stage> StartAsync()
        {
            Stage stage = new();
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                stage._database.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            // The game's own snapshot rate, not the per-tick one of the wire tests: one tick of walking is
            // too short a step for the presenter to call a figure moving.
            stage.Server = await WireLoopbackServer.StartAsync(host, WireLoopbackServer.WireClientOptions with
            {
                SnapshotIntervalTicks = ServerConnectionOptions.DefaultSnapshotIntervalTicks,
            });
            stage.Server.Runtime.EnemyContent = ContentCatalog.Shipped;
            stage.Server.Runtime.SpawnContentNpcs();
            stage.Client = await M4AKit.JoinAsync(stage.Server, "crowd");
            stage.Friend = await M4AKit.JoinAsync(stage.Server, "friend");
            await stage.StepAsync(4);
            return stage;
        }

        public Task StepAsync(int ticks = 2) => M4AKit.StepManyAsync(Server, ticks, Client, Friend);

        // What the next frame would draw of the other players, as of the newest snapshot.
        public IReadOnlyList<RemotePlayerPresentationState> Drawn() =>
            Presenter.BuildRemotePlayerStates(Last.ServerTick);

        public RemotePlayerPresentationState[] DrawnCrowd() =>
            Drawn().Where(state => state.ActorId < 0).OrderByDescending(state => state.ActorId).ToArray();

        public void Apply(ServerSnapshotEnvelope snapshot) =>
            Client.Scene.ApplyReplicatedMessage(new ServerSnapshotMessage(snapshot));

        public async ValueTask DisposeAsync()
        {
            await Friend.DisposeAsync();
            await Client.DisposeAsync();
            await Server.DisposeAsync();
            _database.Dispose();
        }
    }

    [Fact]
    public async Task Eight_Geared_Figures_Walk_Beside_The_Player_Over_Many_Snapshots()
    {
        await using Stage stage = await Stage.StartAsync();
        Vector3 centre = stage.Body;
        stage.Crowd.Show(8, centre);
        await stage.StepAsync();
        Dictionary<int, Vector3> before = stage.DrawnCrowd().ToDictionary(state => state.ActorId, state => state.Pose.Position);
        ulong tick = stage.Last.ServerTick;

        for (int snapshot = 0; snapshot < 30; snapshot++)
        {
            await stage.StepAsync();
            RemotePlayerPresentationState[] drawn = stage.DrawnCrowd();
            float walked = PlayerSimulationTuning.DefaultWalkSpeed * (stage.Last.ServerTick - tick) / 64f;

            Assert.Equal(8, drawn.Length);
            foreach (RemotePlayerPresentationState state in drawn)
            {
                Vector3 position = state.Pose.Position;
                Assert.Equal(3f, new Vector2(position.X - centre.X, position.Z - centre.Z).Length, 3);
                Vector3 step = position - before[state.ActorId];
                Assert.Equal(walked, new Vector2(step.X, step.Z).Length, 3);
                Assert.True(state.IsMoving);
                Assert.True(state.IsAlive);
                Assert.False(state.Equipment.IsEmpty);
                Assert.Equal(0, state.AttackSerial);
                Vector3 probe = new(position.X, centre.Y - 0.5f + 2f, position.Z);
                float ground = FxGroundProbe.TryFindGroundY(stage.Client.World.Map, probe, out float y) ? y + 0.5f : centre.Y;
                Assert.Equal(ground, position.Y, 3);
                before[state.ActorId] = position;
            }

            tick = stage.Last.ServerTick;
        }

        Assert.Contains(stage.Drawn(), state => state.SessionId == "friend");
        // The received snapshot, which every other reader gets, holds no made-up player.
        Assert.DoesNotContain(stage.Last.Actors, actor => actor.ActorId < 0);
    }

    [Fact]
    public async Task The_World_Stays_The_Servers_While_A_Crowd_Walks()
    {
        await using Stage stage = await Stage.StartAsync();
        EnemyCombatant combatant = new(
            () => M4AKit.Pen, new SceneEventHub(), actorId: ReplicatedActorIdRanges.FirstEnemyId + 500,
            maxHealth: 100, attackDamage: 1, attackIntervalSeconds: 1f);
        stage.Server.Runtime.Enemies.Add(new EnemyActor(
            combatant, M4AKit.Pen, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1));
        await stage.StepAsync(4);
        int enemies = stage.Client.World.Enemies.ActiveActors.Count;
        int npcs = stage.Client.Npcs.Count;
        Assert.True(enemies > 0 && npcs > 0, $"{enemies} enemies, {npcs} NPCs");

        stage.Crowd.Show(8, stage.Body);
        await stage.StepAsync(4);

        Assert.Equal(8, stage.DrawnCrowd().Length);
        Assert.Equal(9, stage.Drawn().Count);
        Assert.Equal(enemies, stage.Client.World.Enemies.ActiveActors.Count);
        Assert.Equal(enemies, stage.Presenter.RemoteEnemyBufferCount);
        Assert.Equal(npcs, stage.Client.Npcs.Count);

        // A correction and damage are the server's.
        IAuthoritativePlayerTarget local = M4AKit.Target(stage.Server, "crowd");
        Vector3 moved = local.Position + new Vector3(8f, 0f, 0f);
        stage.Predictions.RecordPrediction(1, stage.Body);
        local.SetWorldPosition(moved);
        local.Combatant.Health.ApplyDamage(30);
        await stage.StepAsync(4);
        // The replay keeps the little the server moved on its own since the prediction.
        Assert.InRange(stage.Body.X, moved.X - 0.5f, moved.X + 0.5f);
        Assert.Equal(local.Combatant.Health.CurrentHealth, stage.Client.World.Player.Combatant.Health.CurrentHealth);
        Assert.False(stage.Client.Death.IsDead);

        // So is a real player's cast.
        int friend = stage.Drawn().Single(state => state.SessionId == "friend").ActorId;
        int heard = 0;
        using IDisposable casts = stage.Client.Scene.Events.Subscribe<CastStartReceived>(_ => heard++);
        stage.Apply(stage.Last with
        {
            ServerTick = stage.Last.ServerTick + 1,
            ActorFrame = null,
            CastEvents =
            [
                new CastEventDelta(friend, SkillKind.MeleeArc, stage.Body, Vector3.UnitX, 3f, "skill.cleave", stage.Last.ServerTick)
            ]
        });
        Assert.Equal(1, heard);
        Assert.Equal(1, stage.Drawn().Single(state => state.ActorId == friend).SkillSwingSerial);

        local.Combatant.Health.ApplyDamage(1_000_000);
        await stage.StepAsync(2);
        Assert.True(stage.Client.Death.IsDead);
        Assert.Equal(8, stage.DrawnCrowd().Length);
    }

    [Fact]
    public async Task A_Snapshot_That_Withholds_Actors_Is_Judged_As_Received()
    {
        await using Stage stage = await Stage.StartAsync();
        stage.Crowd.Show(8, stage.Body);
        await stage.StepAsync(4);
        int npcs = stage.Client.Npcs.Count;
        Assert.True(npcs > 0);

        // A keyframe, then a delta on a chain the cache does not hold: every actor of it is withheld.
        ServerSnapshotEnvelope last = stage.Last;
        ActorSnapshot[] actors = last.Actors.Where(actor => actor.Kind != CreatureKind.Enemy).ToArray();
        Assert.InRange(actors.Length, 1, 8);
        ActorStateCache cache = new();
        cache.Apply(new ServerSnapshotMessage(last with
        {
            ActorFrame = new ActorWireFrame(1, 0, actors.Select(actor => ActorWireRecord.Full(actor)).ToArray())
        }));
        ServerSnapshotEnvelope broken = cache.Apply(new ServerSnapshotMessage(last with
        {
            ServerTick = last.ServerTick + 1,
            Actors = null!,
            DamageEvents = [],
            ActorFrame = new ActorWireFrame(
                9, 7, actors.Select(actor => new ActorWireRecord(actor.ActorId, ActorFieldGroups.None)).ToArray())
        })).Snapshot;

        // Eight more players in the list hide the shortfall, so the question must not be asked about that list.
        Assert.True(ClientSnapshotActorCompleteness.WithholdsActors(broken));
        Assert.False(ClientSnapshotActorCompleteness.WithholdsActors(
            stage.Crowd.AddTo(broken, stage.Client.World.Map)));

        stage.Apply(broken);

        Assert.Equal(npcs, stage.Client.Npcs.Count);
        Assert.Equal(8, stage.DrawnCrowd().Length);
    }

    [Fact]
    public async Task The_Number_Follows_The_Step_And_A_Later_Join_Starts_Without_A_Crowd()
    {
        await using Stage stage = await Stage.StartAsync();
        Vector3 centre = stage.Body;

        foreach (int players in new[] { 8, 3, 0 })
        {
            stage.Crowd.Show(players, centre);
            await stage.StepAsync();
            Assert.Equal(players, stage.DrawnCrowd().Length);
            Assert.Equal(players, stage.Presenter.BuildPlayerRoster().Count(entry => entry.ActorId < 0));
        }

        // Off and on again between two snapshots: the new figures appear where they are, none slides over.
        stage.Crowd.Show(8, centre);
        await stage.StepAsync();
        ulong old = stage.Last.ServerTick;
        stage.Crowd.Clear();
        stage.Crowd.Show(8, centre + new Vector3(6f, 0f, 0f));
        await stage.StepAsync();
        // At a render time before the switch too: every sample is on the new circle, none on the way to it.
        Vector3 moved = centre + new Vector3(6f, 0f, 0f);
        foreach (double renderTick in new double[] { old - 1, old, stage.Last.ServerTick })
        {
            RemotePlayerPresentationState[] crowd = stage.Presenter.BuildRemotePlayerStates(renderTick)
                .Where(state => state.ActorId < 0)
                .ToArray();
            Assert.Equal(8, crowd.Length);
            Assert.All(crowd, state => Assert.Equal(
                3f, new Vector2(state.Pose.Position.X - moved.X, state.Pose.Position.Z - moved.Z).Length, 2));
        }

        stage.Client.Scene.ApplyReplicatedMessage(stage.Client.Applied.OfType<JoinAcceptedMessage>().First());
        Assert.Equal(0, stage.Crowd.Count);
        await stage.StepAsync();
        Assert.Empty(stage.DrawnCrowd());
    }
}

// The crowd: step as a capture script takes it in a joined scene.
[Collection(CaptureConsole.Name)]
public sealed class PlaySceneCaptureCrowdStepTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Fact]
    public async Task The_Step_Sets_The_Number_Around_The_Player_And_Changes_Nothing_Else()
    {
        await using CaptureScene scene = await CaptureScene.OpenAsync();
        object client = typeof(CaptureScene).GetField("_client", Members)!.GetValue(scene)!;
        PlayScene play = (PlayScene)client.GetType().GetProperty("Scene", Members)!.GetValue(client)!;
        T Field<T>(string name) => (T)typeof(PlayScene).GetField(name, Members)!.GetValue(play)!;
        string inventory = CaptureMeasures.Fingerprint(scene.Inventory);

        // Without its session the scene cannot send: a step that tried would throw, which Run reports.
        FieldInfo remote = typeof(PlayScene).GetField("_remoteClient", Members)!;
        object session = remote.GetValue(play)!;

        void Step(string step, string line, int players)
        {
            remote.SetValue(play, null);
            StepRun run = scene.Run(step);
            remote.SetValue(play, session);
            Assert.True(run.Read && run.Error is null, run.Describe(step));
            Assert.Equal($"[hud-capture] {line}", run.Log.Trim());
            Assert.Equal(players, Field<CaptureCrowd>("_captureCrowd").Count);
        }

        Step("crowd:8", "crowd 8", 8);

        await scene.StepServerAsync();
        Vector3 centre = Field<ClientWorldSession>("_runtime").Player.GetWorldPosition();
        RemotePlayerPresentationState[] crowd = Field<ClientScenePresenter>("_scenePresenter")
            .BuildRemotePlayerStates(double.MaxValue / 2)
            .Where(state => state.ActorId < 0)
            .ToArray();
        Assert.Equal(8, crowd.Length);
        Assert.All(crowd, state => Assert.Equal(
            3f, new Vector2(state.Pose.Position.X - centre.X, state.Pose.Position.Z - centre.Z).Length, 2));

        Step("crowd:9", "crowd failed: 9 is not 0 to 8", 8);
        Step("crowd:3", "crowd 3", 3);
        Step("crowd:0", "crowd 0", 0);

        await scene.StepServerAsync();
        Assert.Equal(inventory, CaptureMeasures.Fingerprint(scene.Inventory));
    }
}
