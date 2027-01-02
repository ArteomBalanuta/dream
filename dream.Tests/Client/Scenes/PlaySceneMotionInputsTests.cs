using System.Reflection;
using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Server;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Tests.Integration;
using Dream.Tests.Server.Persistence.Migrations;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// The facts the scene hands to actor motion, on a real scene without Render.
public sealed class PlaySceneMotionInputsTests
{
    private const string Session = "motion-inputs";

    [Fact]
    public void RemoteInputs_CarryWhatThePresenterKnows()
    {
        RemotePlayerPresentationState remote = Remote(7) with
        {
            IsMoving = true,
            Airborne = true,
            HorizontalSpeed = 2f,
            TravelDirection = Vector3.UnitX,
            DrawnMotion = new TickMotion(new Vector3(0f, 1f, 3f), StillMovingAtNewest: false, RunDry: false),
            AttackSerial = 3,
            HitSerial = 4,
            Equipment = new PlayerEquipmentVisuals(MainHand: "held.weapon.sword", OffHand: "held.tool.torch", Body: "worn.body.plate-cuirass"),
        };

        ActorMotionInputs inputs = PlayScene.RemoteInputs(in remote, grounded: true);

        Assert.Equal(new ActorKey(ActorKind.RemotePlayer, 7), inputs.Actor);
        Assert.Equal("session-7", inputs.Identity);
        Assert.Equal(remote.Pose.Position, inputs.Position);
        Assert.Equal(remote.Pose.Facing, inputs.Facing);
        Assert.Equal(new Vector3(0f, 1f, 3f), inputs.Velocity);
        Assert.False(inputs.MoveIntent);
        Assert.True(inputs.Grounded);
        Assert.True(inputs.IsAlive);
        Assert.False(inputs.Discontinuity);
        Assert.Equal((3, 4, 0), (inputs.AttackSerial, inputs.HitSerial, inputs.SkillSerial));
        Assert.Null(inputs.SkillKey);
        Assert.Equal(float.PositiveInfinity, inputs.SkillAgeSeconds);
        Assert.Equal(("held.weapon.sword", "held.tool.torch"), (inputs.MainHand, inputs.OffHand));
        Assert.True(inputs.WearsCloth);
    }

    [Theory]
    [InlineData(null, null, null, "worn.head.helm", false)]
    [InlineData("worn.back.cloak", null, null, null, true)]
    [InlineData(null, "worn.body.robe", null, null, true)]
    [InlineData(null, null, "worn.legs.greaves", null, true)]
    public void WearsCloth_IsAnythingOnBackBodyOrLegs(string? back, string? body, string? legs, string? head, bool cloth)
    {
        RemotePlayerPresentationState remote = Remote(2) with
        {
            Equipment = new PlayerEquipmentVisuals(Back: back, Body: body, Legs: legs, Head: head),
        };

        ActorMotionInputs inputs = PlayScene.RemoteInputs(in remote, grounded: false);

        Assert.Equal((new ActorKey(ActorKind.RemotePlayer, 2), cloth), (inputs.Actor, inputs.WearsCloth));
    }

    [Fact]
    public async Task TheLocalPlayerComesFirst_ThenEveryRemoteOne()
    {
        await using Fixture fixture = await Fixture.StartAsync();

        ActorMotionInputs[] inputs = fixture.Collect([Remote(2), Remote(3)]);

        Assert.Equal(3, inputs.Length);
        ActorMotionInputs local = inputs[0];
        Assert.Equal(new ActorKey(ActorKind.LocalPlayer, 0), local.Actor);
        Assert.Equal(fixture.Client.SessionId, local.Identity);
        Assert.Equal(fixture.Client.World.LocalRenderPose.Position, local.Position);
        Assert.Equal(fixture.Client.World.LocalRenderPose.Facing, local.Facing);
        Assert.True(local.IsAlive);
        Assert.True(local.InCombat);
        Assert.True(local.AttackIntervalSeconds > 0f);
        Assert.Equal([2, 3], inputs[1..].Select(remote => remote.Actor.Id));
    }

    [Fact]
    public async Task WithTheOldFigure_NothingIsCollected_AndNoCastIsKept()
    {
        await using Fixture fixture = await Fixture.StartAsync();

        fixture.Client.Scene.QueueLocalCast(false, "skill.cleave", Vector3.UnitX);
        Assert.True(fixture.Client.Scene.CollectActorInputs(false, [Remote(2)]).IsEmpty);

        ActorMotionInputs local = fixture.Collect([])[0];
        Assert.Equal(0, local.SkillSerial);
    }

    [Fact]
    public async Task TheLocalPlayersItems_AreThoseShown_ThePreviewFirst()
    {
        await using Fixture fixture = await Fixture.StartAsync();
        fixture.Set("_localEquipmentVisuals", new PlayerEquipmentVisuals(MainHand: "held.weapon.axe", OffHand: "held.shield.kite"));

        ActorMotionInputs own = fixture.Collect([])[0];
        Assert.Equal(("held.weapon.axe", "held.shield.kite"), (own.MainHand, own.OffHand));

        GearPreview preview = new();
        preview.ShowGear(new PlayerEquipmentVisuals(MainHand: "held.weapon.sword"), Dream.Simulation.Inventory.HeldLightKind.None);
        fixture.Set("_gearPreview", preview);

        ActorMotionInputs shown = fixture.Collect([])[0];
        Assert.Equal(("held.weapon.sword", (string?)null), (shown.MainHand, shown.OffHand));
    }

    [Fact]
    public async Task AnAttackAndAHit_ReachMotionInTheirOwnFrame_AndAreCountedOnce()
    {
        await using Fixture fixture = await Fixture.StartAsync();
        ActorMotionInputs before = fixture.Collect([])[0];

        fixture.Set("_tickPrimaryUseTriggered", true);
        var health = fixture.Client.World.Player.Combatant.Health;
        health.SetAuthoritativeState(health.CurrentHealth - 5, health.MaxHealth);
        ActorMotionInputs first = fixture.Collect([])[0];
        ActorMotionInputs again = fixture.Collect([])[0];

        Assert.Equal((before.AttackSerial + 1, before.HitSerial + 1), (first.AttackSerial, first.HitSerial));
        Assert.Equal((first.AttackSerial, first.HitSerial), (again.AttackSerial, again.HitSerial));
    }

    [Fact]
    public async Task CastsOfOneFrame_AreHandedOverOneAFrame_WithTheirAge()
    {
        await using Fixture fixture = await Fixture.StartAsync();
        ActorMotionInputs none = fixture.Collect([])[0];
        Assert.Equal((0, (string?)null, float.PositiveInfinity), (none.SkillSerial, none.SkillKey, none.SkillAgeSeconds));

        fixture.Client.Scene.QueueLocalCast(true, "skill.cleave", Vector3.UnitX);
        fixture.Client.Scene.QueueLocalCast(true, "skill.mend", Vector3.UnitZ);
        fixture.Set("_clientPresentationTimeSeconds", Fixture.Now + 0.25);
        ActorMotionInputs first = fixture.Collect([])[0];
        fixture.Set("_clientPresentationTimeSeconds", Fixture.Now + 0.5);
        ActorMotionInputs second = fixture.Collect([])[0];
        fixture.Set("_clientPresentationTimeSeconds", Fixture.Now + 1.0);
        ActorMotionInputs after = fixture.Collect([])[0];

        Assert.Equal((1, "skill.cleave", 0.25f, Vector3.UnitX, true), (first.SkillSerial, first.SkillKey, first.SkillAgeSeconds, first.SkillDirection, first.SkillNeedsCombat));
        Assert.Equal(3, first.SkillMarks.Length);
        Assert.Equal((2, "skill.mend", 0.5f, Vector3.UnitZ, false), (second.SkillSerial, second.SkillKey, second.SkillAgeSeconds, second.SkillDirection, second.SkillNeedsCombat));
        Assert.True(second.SkillMarks.IsEmpty);
        // The cast handed over last stays described, and ages.
        Assert.Equal((2, "skill.mend", 1.0f), (after.SkillSerial, after.SkillKey, after.SkillAgeSeconds));
    }

    [Fact]
    public async Task LeavingCombat_DropsAWaitingCastThatNeedsIt()
    {
        await using Fixture fixture = await Fixture.StartAsync();
        fixture.Client.Scene.QueueLocalCast(true, "skill.bolt", Vector3.UnitX);
        fixture.Client.Scene.QueueLocalCast(true, "skill.mend", Vector3.UnitX);
        fixture.Client.World.SetAuthoritativeInteractionMode(PlayerInteractionMode.Building);

        ActorMotionInputs local = fixture.Collect([])[0];

        Assert.False(local.InCombat);
        Assert.Equal((1, "skill.mend"), (local.SkillSerial, local.SkillKey));
    }

    [Fact]
    public async Task Death_EmptiesTheCastLine_AndARespawnStartsFresh()
    {
        await using Fixture fixture = await Fixture.StartAsync();
        var health = fixture.Client.World.Player.Combatant.Health;
        fixture.Client.Scene.QueueLocalCast(true, "skill.bolt", Vector3.UnitX);
        ActorMotionInputs alive = fixture.Collect([])[0];
        fixture.Client.Scene.QueueLocalCast(true, "skill.mend", Vector3.UnitX);

        health.SetAuthoritativeState(0, health.MaxHealth);
        ActorMotionInputs dead = fixture.Collect([])[0];
        health.SetAuthoritativeState(health.MaxHealth, health.MaxHealth);
        ActorMotionInputs back = fixture.Collect([])[0];
        ActorMotionInputs next = fixture.Collect([])[0];

        Assert.False(dead.IsAlive);
        Assert.Equal((alive.SkillSerial, (string?)null), (dead.SkillSerial, dead.SkillKey));
        Assert.True(back.Discontinuity);
        Assert.Equal((alive.SkillSerial, (string?)null), (back.SkillSerial, back.SkillKey));
        Assert.False(next.Discontinuity);
    }

    [Fact]
    public async Task TheFirstFrameAndAJump_AreDiscontinuities_AndAWalkedStepIsNot()
    {
        await using Fixture fixture = await Fixture.StartAsync();

        Assert.True(fixture.Collect([])[0].Discontinuity);
        Assert.False(fixture.Collect([])[0].Discontinuity);

        fixture.MoveDrawnBody(new Vector3(0.5f, 0f, 0f));
        Assert.False(fixture.Collect([])[0].Discontinuity);

        fixture.MoveDrawnBody(new Vector3(10f, 0f, 0f));
        Assert.True(fixture.Collect([])[0].Discontinuity);
    }

    [Fact]
    public async Task EightFigures_AllocateNothingAfterWarmUp()
    {
        await using Fixture fixture = await Fixture.StartAsync();
        RemotePlayerPresentationState[] remotes = [.. Enumerable.Range(2, 7).Select(Remote)];
        int count = 0;

        AllocationAssert.AtMost(0, () =>
        {
            fixture.Client.Scene.QueueLocalCast(true, "skill.cleave", Vector3.UnitX);
            count = fixture.Client.Scene.CollectActorInputs(true, remotes).Length;
        });

        Assert.Equal(8, count);
    }

    private static RemotePlayerPresentationState Remote(int actorId) => new(
        actorId,
        $"session-{actorId}",
        $"Player {actorId}",
        new InterpolatedActorPose(new Vector3(actorId, 1f, 0f), Vector3.UnitZ),
        CurrentHealth: 100,
        MaxHealth: 100,
        IsAlive: true);

    internal sealed class Fixture : IAsyncDisposable
    {
        public const double Now = 100.0;

        private MigrationTestDatabase _db = null!;
        private WireLoopbackServer _server = null!;

        public HeadlessPlayScene Client { get; private set; } = null!;

        public static async Task<Fixture> StartAsync()
        {
            Fixture fixture = new() { _db = new MigrationTestDatabase() };
            DedicatedServerHost host = ServerBootstrap.CreateAuthoritativeHost(ServerBootstrap.CreatePersistenceBundle(
                fixture._db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)));
            fixture._server = await WireLoopbackServer.StartAsync(host);
            fixture.Client = await HeadlessPlayScene.JoinAsync(fixture._server, Session);
            fixture.Client.World.SetAuthoritativeInteractionMode(PlayerInteractionMode.Combat);
            fixture.Client.World.CapturePresentationState(64f, cameraViewMode: Dream.Application.CameraViewMode.ThirdPerson);
            // The fields an uninitialized scene leaves at zero.
            fixture.Set("_clientPresentationTimeSeconds", Now);
            fixture.Set("_localLastAttackSeconds", double.NegativeInfinity);
            fixture.Set("_localLastHealth", -1);
            return fixture;
        }

        public ActorMotionInputs[] Collect(
            IReadOnlyList<RemotePlayerPresentationState> remotes, IReadOnlyList<EnemyActor>? enemies = null) =>
            Client.Scene.CollectActorInputs(true, remotes, enemies).ToArray();

        public void Set(string field, object value) =>
            typeof(PlayScene).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Client.Scene, value);

        public void MoveDrawnBody(Vector3 by)
        {
            PropertyInfo pose = typeof(Dream.Client.World.ClientWorldSession).GetProperty(nameof(Client.World.LocalRenderPose))!;
            LocalPlayerRenderPose drawn = Client.World.LocalRenderPose;
            pose.SetValue(Client.World, drawn with { Position = drawn.Position + by });
        }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await _server.DisposeAsync();
            _db.Dispose();
        }
    }
}
