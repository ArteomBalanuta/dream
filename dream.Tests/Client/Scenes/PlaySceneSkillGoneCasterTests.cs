using System.Reflection;
using Dream.Client.Presentation;
using Dream.Client.Replication;
using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillContracts;
using Dream.Rendering.SkillEffects;
using Dream.Server;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Simulation.Runtime;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// A watcher's copy of a Leap Slam whose caster is lost in the air: a real server over TCP, a caster whose
// PlayScene runs its own prediction tick, and a second PlayScene that watches, both stepped by hand.
public sealed class PlaySceneSkillGoneCasterTests
{
    private const string Leap = "skill.leap-slam";
    private const float ArriveSeconds = 50f / 64f;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly Vector3 Start = new(14.5f, 1.5f, 23.5f);

    [Fact]
    public async Task A_Caster_Who_Left_In_The_Air_Does_Not_Land()
    {
        await using Path path = await Path.StartAsync();
        await path.LeapAsync(ticks: 30);
        CastBook book = path.Watched;
        Assert.True(book.TryGetNewest(path.CasterActorId, out RunningCast before));
        Assert.False(before.Ended);

        // What the watcher would draw and play for the copy, by a second pair of stand-ins beside the scene's.
        SceneEventHub own = new();
        Recorder recorder = new();
        own.Subscribe<SkillCastEvent>(recorder.Effects.Add);
        path.WatcherEvents.Subscribe<SkillCastEvent>(recorder.Effects.Add);
        SkillStandIns standIns = new(own, recorder, recorder);

        int caster = path.CasterActorId;
        await path.LeaveAsync();
        bool goneFromSnapshot = false;
        float endedAt = float.PositiveInfinity;
        float age = before.AgeSeconds;
        bool listed = true;
        for (int i = 0; i < 300 && listed; i++)
        {
            ServerSnapshotEnvelope snapshot = await path.StepWatcherAsync();
            goneFromSnapshot |= !snapshot.Actors.Any(actor => actor.ActorId == caster);
            path.Watcher.AdvanceRunningCasts(1f / 64f);
            standIns.Advance(book);

            listed = book.TryGetNewest(caster, out RunningCast copy);
            if (!listed)
            {
                break;
            }

            age = copy.AgeSeconds;
            Assert.False(copy.Passed(ArriveSeconds), "The copy arrived.");
            if (goneFromSnapshot)
            {
                Assert.True(copy.Ended, $"The copy still runs at age {age}.");
                endedAt = copy.EndedAtSeconds;
                Assert.True(copy.BodyStopsAtSeconds < ArriveSeconds);
            }
        }

        Assert.True(goneFromSnapshot);
        Assert.False(listed, "The copy never left the list.");
        Assert.InRange(age, endedAt + RunningCast.LingerSeconds - (4f / 64f), endedAt + RunningCast.LingerSeconds);
        Assert.Empty(recorder.Effects);
        Assert.DoesNotContain(StandInSound.BlockBreak, recorder.Sounds);
    }

    [Fact]
    public async Task A_Withheld_Caster_Runs_On()
    {
        await using Path path = await Path.StartAsync();
        await path.LeapAsync(ticks: 30);
        int caster = path.CasterActorId;

        // The watcher's last snapshot again, as a delta frame that could not rebuild the caster.
        ServerSnapshotEnvelope last = path.LastWatcherSnapshot;
        ActorWireRecord[] records = [.. last.Actors.Select(actor => new ActorWireRecord(actor.ActorId, ActorFieldGroups.None))];
        path.Watcher.ApplyReplicatedMessage(new ServerSnapshotMessage(last with
        {
            Actors = [.. last.Actors.Where(actor => actor.ActorId != caster)],
            ActorFrame = new ActorWireFrame(1_000_001, 1_000_000, records),
            CastEvents = null
        }));
        path.Watcher.AdvanceRunningCasts(1f / 64f);

        Assert.True(path.Watched.TryGetNewest(caster, out RunningCast copy));
        Assert.False(copy.Ended);
        Assert.Equal(float.PositiveInfinity, copy.EndedAtSeconds);
    }

    private sealed class Recorder : ISkillFxWorld, IStandInSounds
    {
        public List<SkillCastEvent> Effects { get; } = [];

        public List<StandInSound> Sounds { get; } = [];

        public bool TryBody(int actorId, out Vector3 centre)
        {
            centre = default;
            return false;
        }

        public bool TryGround(Vector3 near, out float y)
        {
            y = 0f;
            return false;
        }

        public float FreeLength(Vector3 origin, Vector3 direction, float range) => range;

        public bool HoldsBow(int actorId) => false;

        public void Play(StandInSound sound, Vector3 place, float volume, float pitch) => Sounds.Add(sound);
    }

    private sealed class Path : IAsyncDisposable
    {
        private readonly MigrationTestDatabase _db = new();
        private WireLoopbackServer _server = null!;
        private HeadlessPlayScene _caster = null!;
        private HeadlessPlayScene _watcher = null!;
        private ClientCommandTickStream _ticks = null!;
        private Action<PlayerCommandFrame, float> _predict = null!;

        public int CasterActorId { get; private set; }

        public PlayScene Watcher => _watcher.Scene;

        public SceneEventHub WatcherEvents => _watcher.Scene.Events;

        public CastBook Watched => Get<CastBook>(_watcher.Scene, "_castBook");

        public ServerSnapshotEnvelope LastWatcherSnapshot =>
            _watcher.Applied.OfType<ServerSnapshotMessage>().Last().Snapshot;

        public static async Task<Path> StartAsync()
        {
            Path path = new();
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                path._db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            path._server = await WireLoopbackServer.StartAsync(host);
            path._caster = await HeadlessPlayScene.JoinAsync(path._server, "gone-caster");
            path._watcher = await HeadlessPlayScene.JoinAsync(path._server, "gone-watcher");
            path._server.Runtime.Enemies.Clear();

            PlayScene scene = path._caster.Scene;
            path._ticks = new ClientCommandTickStream(PlayerSessionId.LocalDefault);
            Set(scene, "_commandTicks", path._ticks);
            Set(scene, "_tickTuning", PlayerSimulationTuning.AuthoritativeDefault);
            path._predict = typeof(PlayScene).GetMethod("RunPredictionTick", Fields)!
                .CreateDelegate<Action<PlayerCommandFrame, float>>(scene);

            path.Place(path._caster, Start);
            path.Place(path._watcher, Start + new Vector3(3f, 0f, 10f));
            path._caster.World.Player.SetFacing(Vector3.UnitX);
            for (int i = 0; i < 40; i++)
            {
                await path.StepAsync();
            }

            path._caster.Quickbar.ApplyInventory(path._caster.Inventory!.Value with
            {
                Quickbar = [new QuickbarSlotSnapshot(0, QuickbarEntryKind.Skill, Leap)]
            });
            path._caster.Quickbar.ApplyVitals(new ServerPlayerVitals(100, 100, []));
            path.CasterActorId = Get<int>(scene, "_serverLocalActorId");
            return path;
        }

        // Casts Leap Slam seven metres ahead from the key and steps it into the air.
        public async Task LeapAsync(int ticks)
        {
            await StepAsync();
            Vector3 feet = _caster.World.Player.GetWorldPosition() - new Vector3(0f, 0.5f, 0f);
            _caster.Scene.SkillGroundPick = () => feet + (Vector3.UnitX * 7f);
            _caster.Scene.UpdateSkillCasting(null, null, default(WorldPointerState), gateOpen: true);
            _watcher.Scene.UpdateSkillCasting(null, null, default(WorldPointerState), gateOpen: true);

            Assert.True(_caster.Scene.PressQuickbarSlot(0));
            _caster.Scene.UpdateSkillCasting(null, null, default(WorldPointerState), gateOpen: true);
            await SendAsync(context => context.LastActionMessage != null);
            for (int i = 0; i < ticks; i++)
            {
                await StepAsync();
            }
        }

        public Task LeaveAsync() => _caster.LeaveAsync();

        // One server tick after the caster is gone, and the watcher's newest snapshot.
        public async Task<ServerSnapshotEnvelope> StepWatcherAsync()
        {
            await _server.TickAsync();
            Assert.True(await _watcher.FlushAsync());
            await _watcher.PumpToSnapshotAsync(SentTick);
            Get<ServerTickClock>(_watcher.Scene, "_serverTickClock").Advance(1d / 64d);
            return LastWatcherSnapshot;
        }

        private ulong SentTick => _server.Runtime.CurrentServerTick + 1 - (ulong)_server.Service.SnapshotIntervalTicks;

        // One prediction tick of the caster, the server tick that takes its command, and the snapshot of that
        // tick on both clients.
        private async Task StepAsync()
        {
            ClientPredictionReconciler smoothing = Get<ClientPredictionReconciler>(_caster.Scene, "_predictionReconciler");
            _caster.World.Player.NudgeWorldPosition(smoothing.TakeSmoothingStep(1f / 64f));
            _ticks.CaptureInput(PlayerCommandFrame.CreateIdle(PlayerSessionId.LocalDefault, 0));
            _ticks.Advance(1d / 64d, _predict, static (predict, command, fixedDeltaSeconds) => predict(command, fixedDeltaSeconds));
            ulong command = _ticks.LastTick;

            await _watcher.SendCommandAsync(PlayerMoveIntent.None, Vector3.UnitZ, attack: false);
            await SendAsync(context => context.LastCommandMessage?.CommandFrame.Sequence >= command);
            await _server.TickAsync();

            ulong tick = SentTick;
            foreach (HeadlessPlayScene client in new[] { _caster, _watcher })
            {
                Assert.True(await client.FlushAsync());
                await client.PumpToSnapshotAsync(tick);
                Get<ServerTickClock>(client.Scene, "_serverTickClock").Advance(1d / 64d);
                client.Scene.AdvanceRunningCasts(1f / 64f);
            }
        }

        private async Task SendAsync(Func<ServerRoutingContext, bool> read)
        {
            Assert.True(await _caster.Session.FlushOutboundAsync(WireLoopbackServer.Timeout));
            DateTime deadline = DateTime.UtcNow + WireLoopbackServer.Timeout;
            while (!_server.Host.TryGetConnectionContext(_caster.Connection.ConnectionId, out ServerRoutingContext? context)
                || context == null
                || !read(context))
            {
                Assert.True(DateTime.UtcNow < deadline, "The server never read the caster's last message.");
                await Task.Delay(1);
            }
        }

        private void Place(HeadlessPlayScene who, Vector3 position)
        {
            WaveIRuntimeKit.Target(_server.Runtime, who.SessionId).SetWorldPosition(position);
            who.World.Player.SetWorldPosition(position);
        }

        private static T Get<T>(PlayScene scene, string field) => (T)typeof(PlayScene).GetField(field, Fields)!.GetValue(scene)!;

        private static void Set(PlayScene scene, string field, object value) =>
            typeof(PlayScene).GetField(field, Fields)!.SetValue(scene, value);

        public async ValueTask DisposeAsync()
        {
            await _caster.DisposeAsync();
            await _watcher.DisposeAsync();
            await _server.DisposeAsync();
            _db.Dispose();
        }
    }
}
