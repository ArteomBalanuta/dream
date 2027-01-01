using System.Reflection;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Input;
using Dream.Client.Replication;
using Dream.Client.Scenes;
using Dream.Client.Skills;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Core;
using Dream.Rendering.Hud;
using Dream.Rendering.SkillContracts;
using Dream.Server;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;

namespace Dream.Tests.Client.Scenes;

// The key of a new skill with a real PlayScene (no GL) behind a loopback server.
public sealed class PlaySceneSkillCastsTests
{
    private const string Session = "skill-casts";
    private const string Dash = "skill.dash-strike";
    private const string Leap = "skill.leap-slam";
    private const string Bolt = "skill.bolt";
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    internal sealed class Fixture : IAsyncDisposable
    {
        private readonly MigrationTestDatabase _db = new();

        public WireLoopbackServer Server { get; private set; } = null!;

        public HeadlessPlayScene Client { get; private set; } = null!;

        public ClientCommandTickStream Ticks { get; } = new(PlayerSessionId.LocalDefault);

        public PlayScene Scene => Client.Scene;

        public ISkillMotion Motion => Client.World.Player.SkillMotion;

        public string? Line => Field<AuthoritativeActionFeedbackSystem>("_actionFeedback").CurrentRejectionMessage;

        public T Field<T>(string name) => (T)typeof(PlayScene).GetField(name, Fields)!.GetValue(Scene)!;

        public ServerSnapshotEnvelope Snapshot =>
            Field<ClientProtocolSession>("_clientProtocol").Context.LastSnapshot!.Value;

        // acknowledged: a snapshot that names one of this client's commands has arrived, as it has long before
        // anyone casts in the game. Without one nothing is ready.
        public static async Task<Fixture> StartAsync(bool acknowledged = true)
        {
            Fixture fixture = new();
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                fixture._db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            fixture.Server = await WireLoopbackServer.StartAsync(host);
            fixture.Client = await HeadlessPlayScene.JoinAsync(fixture.Server, Session);
            typeof(PlayScene).GetField("_commandTicks", Fields)!.SetValue(fixture.Scene, fixture.Ticks);
            if (acknowledged)
            {
                await fixture.Client.SendCommandAsync(default, Vector3.UnitZ, attack: false);
                await fixture.Server.TickAsync();
                Assert.True(await fixture.Client.FlushAsync());
                await fixture.Client.PumpUntilAsync(
                    client => client.Applied.OfType<ServerSnapshotMessage>()
                        .Any(message => message.Snapshot.LastAcceptedCommandSequences.ContainsKey(Session)),
                    "a snapshot that acknowledges a command");
            }

            fixture.Client.Quickbar.ApplyInventory(fixture.Client.Inventory!.Value with
            {
                Quickbar =
                [
                    new QuickbarSlotSnapshot(0, QuickbarEntryKind.Skill, Dash),
                    new QuickbarSlotSnapshot(1, QuickbarEntryKind.Skill, Leap),
                    new QuickbarSlotSnapshot(2, QuickbarEntryKind.Skill, Bolt)
                ]
            });
            fixture.Client.Quickbar.ApplyVitals(new ServerPlayerVitals(100, 100, []));
            Vector3 body = fixture.Client.World.Player.GetWorldPosition();
            fixture.Scene.SkillGroundPick = () => body + new Vector3(3f, -0.5f, 0f);
            return fixture;
        }

        public void Update() => Scene.UpdateSkillCasting(null, null, default(WorldPointerState), gateOpen: true);

        public void Bind(int slot, string skillKey) =>
            Client.Quickbar.ApplyInventory(Client.Inventory!.Value with
            {
                Quickbar = [new QuickbarSlotSnapshot(slot, QuickbarEntryKind.Skill, skillKey)]
            });

        public void AdvanceTicks(int count)
        {
            List<PlayerCommandFrame> commands = [];
            for (int i = 0; i < count; i++)
            {
                Ticks.Advance(1d / 64d, commands, static (list, command, _) => list.Add(command));
            }

            Assert.Equal(count, commands.Count);
        }

        public void Press(int slot)
        {
            Assert.True(Scene.PressQuickbarSlot(slot));
            Update();
        }

        // The requests the scene has made so far, and the last of them as the server read it. Read without taking
        // a number, so that it can be asked again.
        public ulong Requests => (ulong)typeof(Dream.Client.Networking.ClientActionSequenceTracker)
            .GetField("_nextActionSequence", Fields)!
            .GetValue(Field<Dream.Client.Networking.ClientActionSequenceTracker>("_actionSequences"))! - 1;

        public async Task<PlayerActionMessage> ReadAsync(ulong sequence)
        {
            Assert.True(await Client.Session.FlushOutboundAsync(WireLoopbackServer.Timeout));
            DateTime deadline = DateTime.UtcNow + WireLoopbackServer.Timeout;
            while (true)
            {
                if (Server.Host.TryGetConnectionContext(Client.Connection.ConnectionId, out ServerRoutingContext? context)
                    && context?.LastActionMessage is { } message
                    && message.ActionSequence >= sequence)
                {
                    return message;
                }

                Assert.True(DateTime.UtcNow < deadline, "The server never read the request.");
                await Task.Delay(1);
            }
        }

        public void Answer(ulong sequence, bool accepted, string session = Session) =>
            Scene.ApplyReplicatedMessage(new ServerActionMessage(new AuthoritativeActionResult(
                session, sequence, 100, accepted, null,
                Rejection: accepted ? null : new RejectedUseDelta("Refused by the server."))));

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await Server.DisposeAsync();
            _db.Dispose();
        }
    }

    [Theory]
    [InlineData(0, Dash)]
    [InlineData(1, Leap)]
    public async Task A_Press_Sends_One_Request_And_Begins_The_Motion(int slot, string key)
    {
        await using Fixture f = await Fixture.StartAsync();

        f.Press(slot);

        PlayerActionMessage message = await f.ReadAsync(1);
        SkillUseIntent intent = Assert.IsType<SkillUseIntent>(message.Payload);
        Assert.Equal(key, intent.SkillKey);
        Assert.Equal(1UL, intent.StartCommand);
        Assert.NotNull(intent.AimDirection);
        Assert.Equal(key == Leap, intent.AimPoint.HasValue);
        Assert.Equal(1UL, f.Requests);
        Assert.True(f.Motion.State.IsActive);
        Assert.Equal(1UL, f.Motion.State.StartSequence);

        // A held walking key goes out idle from the first command of the motion on.
        f.Ticks.CaptureInput(PlayerCommandFrame.CreateIdle(PlayerSessionId.LocalDefault, 0) with
        {
            MoveIntent = new PlayerMoveIntent(1f, 0f, 0f)
        });
        List<PlayerCommandFrame> commands = [];
        f.Ticks.Advance(1d / 64d, commands, static (list, command, _) => list.Add(command));
        Assert.Equal(1UL, Assert.Single(commands).Sequence);
        Assert.Equal(0f, commands[0].MoveIntent.ForwardAxis);
    }

    [Fact]
    public async Task The_Filled_Book_Is_Subscribed()
    {
        await using Fixture f = await Fixture.StartAsync();
        CastBook book = f.Field<CastBook>("_castBook");

        f.Press(0);
        f.Scene.Events.Publish(new CastStartReceived(
            new CastEventDelta(9999, SkillKind.DashStrike, Vector3.Zero, Vector3.UnitX, 5f, Dash, 100), 100, true));
        f.Scene.AdvanceRunningCasts(0f);

        Assert.Same(book, f.Field<CastBook>("_castBook"));
        Assert.Equal(2, book.Count);
    }

    [Fact]
    public async Task A_Refusing_Answer_Ends_The_Copy_And_Shows_The_Reason()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Press(0);
        f.Scene.AdvanceRunningCasts(0f);

        f.Answer(1, accepted: false, session: "someone-else");
        f.Scene.AdvanceRunningCasts(0f);
        Assert.False(f.Field<CastBook>("_castBook")[0].Ended);

        f.Answer(1, accepted: false);
        f.Scene.AdvanceRunningCasts(0f);

        Assert.True(f.Field<CastBook>("_castBook")[0].Ended);
        Assert.Equal("Refused by the server.", f.Line);
    }

    [Fact]
    public async Task Without_Mana_Nothing_Is_Sent_And_The_Line_Says_Why()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Client.Quickbar.ApplyVitals(new ServerPlayerVitals(0, 100, []));

        f.Press(0);

        Assert.Equal(CastChecks.Say(CastRefusal.NotEnoughMana), f.Line);
        Assert.Equal(0UL, f.Requests);
        Assert.False(f.Motion.State.IsActive);
    }

    [Fact]
    public async Task A_Cooling_Skill_Is_Not_Sent()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Client.Quickbar.ApplyVitals(new ServerPlayerVitals(100, 100, [new AbilityCooldown(Dash, ulong.MaxValue)]));

        f.Press(0);

        Assert.Equal(CastChecks.Say(CastRefusal.OnCooldown), f.Line);
        Assert.Equal(0UL, f.Requests);
    }

    [Fact]
    public async Task Before_Any_Data_Nothing_Is_Ready()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Client.Quickbar.Clear();

        Assert.True(f.Scene.PressSkill(0, Dash));
        f.Update();

        Assert.Equal(CastChecks.Say(CastRefusal.OnCooldown), f.Line);
        Assert.Equal(0UL, f.Requests);
    }

    [Fact]
    public async Task A_Second_Skill_During_A_Cast_Is_Not_Sent()
    {
        await using Fixture f = await Fixture.StartAsync();

        Assert.True(f.Scene.PressQuickbarSlot(0));
        Assert.True(f.Scene.PressQuickbarSlot(1));
        f.Update();

        Assert.Equal(CastChecks.Say(CastRefusal.StillCasting), f.Line);
        Assert.Equal(1UL, f.Requests);
    }

    [Fact]
    public async Task A_Mode_Asked_For_And_Not_Yet_Acknowledged_Counts()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Client.World.AdvancePredictionTick(
            1000,
            1f / 64f,
            PlayerCommandFrame.CreateIdle(PlayerSessionId.LocalDefault, 1000) with
            {
                RequestedMode = new PlayerModeSwitchIntent(PlayerInteractionMode.Building)
            },
            default(PlayerSimulationTuning).WithAuthoritativeMovement());
        // A snapshot from before the request says Combat again.
        f.Client.World.SetAuthoritativeInteractionMode(PlayerInteractionMode.Combat);

        f.Press(0);

        Assert.Equal(CastChecks.Say(CastRefusal.NotInCombat), f.Line);
        Assert.Equal(0UL, f.Requests);
    }

    [Fact]
    public async Task A_Cursor_Over_No_Ground_Sends_No_Leap()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Scene.SkillGroundPick = () => null;

        f.Press(1);

        Assert.Equal(CastChecks.Say(CastRefusal.NoGround), f.Line);
        Assert.Equal(0UL, f.Requests);
    }

    [Fact]
    public async Task The_Other_Keys_Go_Out_At_Once_Without_Aim()
    {
        await using Fixture f = await Fixture.StartAsync();

        Assert.True(f.Scene.PressQuickbarSlot(2));

        SkillUseIntent intent = Assert.IsType<SkillUseIntent>((await f.ReadAsync(1)).Payload);
        Assert.Equal(new SkillUseIntent(Bolt), intent);
        Assert.False(f.Motion.State.IsActive);
        Assert.Equal(AimPreview.None, f.Field<AimPreview>("_aimPreview"));
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task The_Cooldown_Counts_At_The_Start_Tick(int past, bool cast)
    {
        await using Fixture f = await Fixture.StartAsync();
        f.AdvanceTicks(10);
        ServerSnapshotEnvelope snapshot = f.Snapshot;
        ulong acknowledged = snapshot.LastAcceptedCommandSequences[Session];
        int starved = snapshot.Actors.Single(actor => actor.SessionId == Session).StarvedTicks;
        // The next command is number 11.
        ulong start = snapshot.ServerTick + (11UL - acknowledged) - (ulong)starved;
        f.Client.Quickbar.ApplyVitals(new ServerPlayerVitals(
            100, 100, [new AbilityCooldown(Dash, (ulong)((long)start + past))]));

        f.Press(0);

        Assert.Equal(cast ? 1UL : 0UL, f.Requests);
        Assert.Equal(cast ? null : CastChecks.Say(CastRefusal.OnCooldown), f.Line);
    }

    [Fact]
    public async Task Without_An_Acknowledged_Command_Nothing_Is_Ready()
    {
        await using Fixture f = await Fixture.StartAsync(acknowledged: false);

        f.Press(0);

        Assert.Equal(CastChecks.Say(CastRefusal.OnCooldown), f.Line);
        Assert.Equal(0UL, f.Requests);
    }

    [Fact]
    public async Task An_Unanswered_Cast_Holds_Its_Mana_And_Cools()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Client.Quickbar.ApplyVitals(new ServerPlayerVitals(20, 100, []));
        f.Press(0);
        f.AdvanceTicks(60);
        f.Client.World.EndSkillMotion(1);

        f.Press(0);
        Assert.Equal(CastChecks.Say(CastRefusal.OnCooldown), f.Line);

        // 20 less the 10 of the dash is too little for the 15 of the leap.
        f.Press(1);
        Assert.Equal(CastChecks.Say(CastRefusal.NotEnoughMana), f.Line);
        Assert.Equal(1UL, f.Requests);

        f.Answer(1, accepted: true);
        f.Press(1);
        Assert.Equal(2UL, f.Requests);
    }

    [Fact]
    public async Task The_Newest_Mode_Counts()
    {
        await using Fixture f = await Fixture.StartAsync();
        foreach ((ulong sequence, PlayerInteractionMode mode) in new[]
        {
            (1000UL, PlayerInteractionMode.Building), (1001UL, PlayerInteractionMode.Combat)
        })
        {
            f.Client.World.AdvancePredictionTick(
                sequence,
                1f / 64f,
                PlayerCommandFrame.CreateIdle(PlayerSessionId.LocalDefault, sequence) with
                {
                    RequestedMode = new PlayerModeSwitchIntent(mode)
                },
                default(PlayerSimulationTuning).WithAuthoritativeMovement());
        }

        // A snapshot from between the two requests.
        f.Client.World.SetAuthoritativeInteractionMode(PlayerInteractionMode.Building);

        f.Press(0);

        Assert.Equal(1UL, f.Requests);
    }

    [Theory]
    [InlineData("skill.whirlwind", ClickGoalKind.Walk)]
    [InlineData("skill.ground-slam", ClickGoalKind.None)]
    [InlineData(Dash, ClickGoalKind.None)]
    public async Task Whirlwind_Keeps_The_Walk(string key, ClickGoalKind after)
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Bind(0, key);
        ClickMoveController walk = (ClickMoveController)typeof(PlayScene)
            .GetProperty("_clickMove", Fields)!.GetValue(f.Scene)!;
        FieldInfo goal = typeof(ClickMoveController).GetField("_goal", Fields)!;
        goal.SetValue(walk, ClickGoalKind.Walk);

        f.Press(0);

        Assert.Equal(1UL, f.Requests);
        Assert.Equal(after, walk.Goal);
    }

    [Fact]
    public async Task Jump_And_Key_Questions()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Bind(0, "skill.whirlwind");
        Assert.False(f.Scene.SkillBarsJump());

        f.Press(0);
        Assert.True(f.Scene.SkillBarsJump());
        f.AdvanceTicks(60);
        Assert.False(f.Scene.SkillBarsJump());

        typeof(PlayScene).GetField("_commandTicks", Fields)!.SetValue(f.Scene, null);
        Assert.False(f.Scene.SkillBarsJump());

        foreach (string key in new[]
        {
            "skill.whirlwind", Leap, "skill.ground-slam", Dash,
            "skill.multishot", "skill.falling-star", "skill.frost-nova", "skill.war-cry"
        })
        {
            Assert.True(PlayScene.StartsWithKeyPress(key), key);
        }

        foreach (string key in new[] { "skill.cleave", Bolt, "skill.mend", "skill.nothing" })
        {
            Assert.False(PlayScene.StartsWithKeyPress(key), key);
        }
    }

    [Fact]
    public async Task A_New_Session_Starts_Empty()
    {
        await using Fixture f = await Fixture.StartAsync();
        f.Press(0);
        f.Scene.AdvanceRunningCasts(0f);
        Assert.Equal(1, f.Field<CastBook>("_castBook").Count);
        Assert.True(f.Scene.PressQuickbarSlot(1));

        await f.Client.Session.DisposeAsync();
        f.Update();
        f.Scene.AdvanceRunningCasts(0f);

        Assert.Equal(0, f.Field<CastBook>("_castBook").Count);
        Assert.Equal(1UL, f.Requests);
    }
}
