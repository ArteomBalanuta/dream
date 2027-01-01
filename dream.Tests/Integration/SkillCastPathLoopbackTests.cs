using System.Reflection;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Presentation;
using Dream.Client.Replication;
using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Core;
using Dream.Rendering.SkillContracts;
using Dream.Server;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Simulation.Runtime;
using Dream.Tests.Utilities;

namespace Dream.Tests.Integration;

// Dash Strike and Leap Slam from the key to a second client: a real server over TCP, a caster whose PlayScene
// runs its own prediction tick and reconciliation, and a second PlayScene that watches. Host and clients are
// stepped by hand, one command to a server tick, so no run waits for real time.
public sealed class SkillCastPathLoopbackTests
{
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";
    private const float Deadband = 0.05f;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly Vector3 Start = new(14.5f, 1.5f, 23.5f);
    private static readonly Vector3 Ahead = Vector3.UnitX;

    [Fact]
    public async Task Dash_Strike_From_Key_To_Second_Client()
    {
        await using Path path = await Path.StartAsync();
        int atStart = path.Wolf(along: 0.7f, aside: 0.7f);
        int onTheWay = path.Wolf(along: 2.5f, aside: 0.8f);
        // Just outside the 0.95 m in which a wolf pushes the caster once the way has ended.
        int pastTheEnd = path.Wolf(along: 5.8f, aside: 0.7f);

        Cast cast = await path.CastAsync(slot: 0, ticks: 40);

        AssertShownToBoth(path, cast, Dash, target: null);
        Assert.InRange((cast.End - (cast.Feet + new Vector3(0f, 0.5f, 0f)) - (Ahead * 5f)).Length, 0f, Deadband);
        foreach (List<(int Age, int Actor)> hits in new[] { cast.CasterHits, cast.WatcherHits })
        {
            Assert.Equal([atStart, onTheWay, pastTheEnd], hits.Select(hit => hit.Actor));
            Assert.Equal(5, hits[0].Age);
            Assert.InRange(hits[1].Age, 8, 13);
            Assert.InRange(hits[2].Age, 19, 21);
        }
    }

    [Fact]
    public async Task Leap_Slam_From_Key_To_Second_Client()
    {
        await using Path path = await Path.StartAsync();
        int beside = path.Wolf(along: 7f, aside: 1.5f);
        int beyond = path.Wolf(along: 8.5f, aside: 0f);
        int shortOf = path.Wolf(along: 5.2f, aside: 1f);

        Cast cast = await path.CastAsync(slot: 1, ticks: 70);

        Vector3 landing = cast.Feet + (Ahead * 7f);
        AssertShownToBoth(path, cast, Leap, landing);
        Assert.InRange((cast.End - (landing + new Vector3(0f, 0.5f, 0f))).Length, 0f, Deadband);
        foreach (List<(int Age, int Actor)> hits in new[] { cast.CasterHits, cast.WatcherHits })
        {
            Assert.Equal(new[] { beside, beyond, shortOf }.Order(), hits.Select(hit => hit.Actor).Order());
            Assert.All(hits, hit => Assert.Equal(50, hit.Age));
        }
    }

    private static void AssertShownToBoth(Path path, Cast cast, string key, Vector3? target)
    {
        Assert.Equal(key, cast.Own.SkillKey);
        // Neither copy was cut short.
        Assert.Equal(float.PositiveInfinity, cast.Own.EndedAtSeconds);
        Assert.Equal(float.PositiveInfinity, cast.Seen.EndedAtSeconds);

        Assert.Equal(key, cast.Seen.SkillKey);
        Assert.False(cast.Seen.IsLocal);
        Assert.Equal(path.CasterActorId, cast.Seen.CasterActorId);
        Assert.Equal(cast.AnswerTick, cast.SeenStartTick);
        Assert.InRange((cast.Seen.Origin - cast.Feet).Length, 0f, Deadband);
        Assert.InRange((cast.Seen.Direction - Ahead).Length, 0f, 0.001f);
        Assert.Equal(target.HasValue, cast.Seen.Target.HasValue);
        if (target is { } place)
        {
            Assert.InRange((cast.Seen.Target!.Value - place).Length, 0f, Deadband);
        }

        Assert.InRange((cast.EndSeenByWatcher - cast.End).Length, 0f, Deadband);
    }

    private sealed record Cast(
        Vector3 Feet,
        Vector3 End,
        Vector3 EndSeenByWatcher,
        ulong AnswerTick,
        ulong SeenStartTick,
        RunningCast Own,
        RunningCast Seen,
        List<(int Age, int Actor)> CasterHits,
        List<(int Age, int Actor)> WatcherHits);

    private sealed class Path : IAsyncDisposable
    {
        private readonly MigrationTestDatabase _db = new();
        private readonly List<int> _wolves = [];
        private readonly List<PlayerCommandFrame> _sent = [];
        private WireLoopbackServer _server = null!;
        private HeadlessPlayScene _caster = null!;
        private HeadlessPlayScene _watcher = null!;
        private ClientCommandTickStream _ticks = null!;
        private Action<PlayerCommandFrame, float> _predict = null!;

        public int CasterActorId => Get<int>(_caster.Scene, "_serverLocalActorId");

        private IAuthoritativePlayerTarget ServerCaster => WaveIRuntimeKit.Target(_server.Runtime, _caster.SessionId);

        private Vector3 Predicted => _caster.World.Player.GetWorldPosition();

        public static async Task<Path> StartAsync()
        {
            Path path = new();
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                path._db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            path._server = await WireLoopbackServer.StartAsync(host);
            path._caster = await HeadlessPlayScene.JoinAsync(path._server, "path-caster");
            path._watcher = await HeadlessPlayScene.JoinAsync(path._server, "path-watcher");
            path._server.Runtime.Enemies.Clear();

            PlayScene scene = path._caster.Scene;
            path._ticks = new ClientCommandTickStream(PlayerSessionId.LocalDefault);
            Set(scene, "_commandTicks", path._ticks);
            Set(scene, "_tickTuning", PlayerSimulationTuning.AuthoritativeDefault);
            path._predict = typeof(PlayScene).GetMethod("RunPredictionTick", Fields)!
                .CreateDelegate<Action<PlayerCommandFrame, float>>(scene);

            path.Place(path._caster, Start);
            path.Place(path._watcher, Start + new Vector3(3f, 0f, 10f));
            path._caster.World.Player.SetFacing(Ahead);
            for (int i = 0; i < 40; i++)
            {
                await path.StepAsync();
            }

            path._caster.Quickbar.ApplyInventory(path._caster.Inventory!.Value with
            {
                Quickbar =
                [
                    new QuickbarSlotSnapshot(0, QuickbarEntryKind.Skill, Dash),
                    new QuickbarSlotSnapshot(1, QuickbarEntryKind.Skill, Leap)
                ]
            });
            path._caster.Quickbar.ApplyVitals(new ServerPlayerVitals(100, 100, []));
            return path;
        }

        // A wolf that only stands there, placed from the caster's eye along and across the way of the cast.
        public int Wolf(float along, float aside)
        {
            int id = 9600 + _wolves.Count;
            Vector3 position = ServerCaster.EyePosition + (Ahead * along) + new Vector3(0f, -WolfDefinition.CombatAnchorHeight, aside);
            EnemyCombatant combatant = new(() => position, new SceneEventHub(), actorId: id, maxHealth: 1_000_000, attackDamage: 1, attackIntervalSeconds: 1f);
            _server.Runtime.Enemies.Add(new EnemyActor(combatant, position, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1));
            _wolves.Add(id);
            return id;
        }

        // Presses the slot's key and steps the cast out, comparing the prediction with the server at every command.
        public async Task<Cast> CastAsync(int slot, int ticks)
        {
            await StepAsync();
            Vector3 feet = Predicted - new Vector3(0f, 0.5f, 0f);
            _caster.Scene.SkillGroundPick = () => feet + (Ahead * 7f);
            _caster.Scene.UpdateSkillCasting(null, null, default(WorldPointerState), gateOpen: true);
            _watcher.Scene.UpdateSkillCasting(null, null, default(WorldPointerState), gateOpen: true);
            int casterBefore = _caster.Applied.Count;
            int watcherBefore = _watcher.Applied.Count;

            Assert.True(_caster.Scene.PressQuickbarSlot(slot));
            _caster.Scene.UpdateSkillCasting(null, null, default(WorldPointerState), gateOpen: true);
            await SendAsync(context => context.LastActionMessage != null);

            ClientPredictionReconciler reconciler = Get<ClientPredictionReconciler>(_caster.Scene, "_predictionReconciler");
            CastBook own = Get<CastBook>(_caster.Scene, "_castBook");
            CastBook watched = Get<CastBook>(_watcher.Scene, "_castBook");
            long discarded = reconciler.DiscardedReplays;
            RunningCast? ownCast = null;
            RunningCast? seenCast = null;
            for (int i = 0; i < ticks; i++)
            {
                await StepAsync(reconciler);
                Assert.Equal(discarded, reconciler.DiscardedReplays);
                if (own.TryGetNewest(CasterActorId, out RunningCast mine))
                {
                    ownCast = mine;
                }

                if (watched.TryGetNewest(CasterActorId, out RunningCast theirs))
                {
                    seenCast = theirs;
                }
            }

            ServerActionMessage answer = Assert.Single(_caster.Applied.Skip(casterBefore).OfType<ServerActionMessage>());
            Assert.True(answer.Result.Accepted, answer.Result.Rejection?.Reason);
            Assert.NotNull(ownCast);
            Assert.NotNull(seenCast);
            CastEventDelta started = Assert.Single(Snapshots(_watcher, watcherBefore).SelectMany(snapshot => snapshot.CastEvents ?? []));

            ulong now = Snapshots(_watcher, watcherBefore).Last().ServerTick;
            Assert.True(
                Get<ClientScenePresenter>(_watcher.Scene, "_scenePresenter")
                    .TryGetRemotePlayerPosition(CasterActorId, now, out Vector3 endSeen));

            return new Cast(
                feet,
                ServerCaster.Position,
                endSeen,
                answer.Result.ServerTick,
                started.StartTick,
                ownCast.Value,
                seenCast.Value,
                Hits(_caster, casterBefore, started.StartTick),
                Hits(_watcher, watcherBefore, started.StartTick));
        }

        // One prediction tick of the caster, the server tick that takes its command, and the snapshot of that
        // tick on both clients. With a reconciler the step also asks that nothing was corrected.
        private async Task StepAsync(ClientPredictionReconciler? reconciler = null)
        {
            ClientPredictionReconciler smoothing = Get<ClientPredictionReconciler>(_caster.Scene, "_predictionReconciler");
            _caster.World.Player.NudgeWorldPosition(smoothing.TakeSmoothingStep(1f / 64f));
            ulong before = _ticks.LastTick;
            _ticks.CaptureInput(PlayerCommandFrame.CreateIdle(PlayerSessionId.LocalDefault, 0));
            _ticks.Advance(1d / 64d, _predict, static (predict, command, fixedDeltaSeconds) => predict(command, fixedDeltaSeconds));
            ulong command = _ticks.LastTick;
            Assert.Equal(before + 1, command);
            Vector3 predicted = Predicted;

            await _watcher.SendCommandAsync(PlayerMoveIntent.None, Vector3.UnitZ, attack: false);
            await SendAsync(context => context.LastCommandMessage?.CommandFrame.Sequence >= command);
            await _server.TickAsync();

            ulong tick = _server.Runtime.CurrentServerTick + 1 - (ulong)_server.Service.SnapshotIntervalTicks;
            foreach (HeadlessPlayScene client in new[] { _caster, _watcher })
            {
                Assert.True(await client.FlushAsync());
                await client.PumpToSnapshotAsync(tick);
                client.Scene.AdvanceRunningCasts(1f / 64f);
            }

            if (reconciler == null)
            {
                return;
            }

            ServerSnapshotEnvelope snapshot = Snapshots(_caster, 0).Last();
            Assert.Equal(command, snapshot.LastAcceptedCommandSequences[_caster.SessionId]);
            Vector3 server = snapshot.Actors.Single(actor => actor.SessionId == _caster.SessionId).Position;
            Assert.True(
                (server - predicted).Length <= Deadband,
                $"command {command}: predicted {predicted}, server {server}");
            Assert.True(
                reconciler.PendingOffset == Vector3.Zero && Predicted == predicted,
                $"command {command}: corrected from {predicted} to {Predicted}, pending {reconciler.PendingOffset}");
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

        private static IEnumerable<ServerSnapshotEnvelope> Snapshots(HeadlessPlayScene client, int from) =>
            client.Applied.Skip(from).OfType<ServerSnapshotMessage>().Select(message => message.Snapshot);

        private List<(int Age, int Actor)> Hits(HeadlessPlayScene client, int from, ulong startTick) =>
        [
            .. Snapshots(client, from).SelectMany(snapshot => (snapshot.DamageEvents ?? [])
                .Where(damage => _wolves.Contains(damage.ActorId))
                .Select(damage => ((int)(snapshot.ServerTick - startTick), damage.ActorId)))
        ];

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
