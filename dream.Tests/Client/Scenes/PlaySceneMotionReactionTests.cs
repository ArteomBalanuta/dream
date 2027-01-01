using Dream.Assets;
using Dream.Client.Presentation;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// A struck player shows it: from what the scene tells about the enemy in reach to the figure that reacts and falls.
public sealed class PlaySceneMotionReactionTests(PlaySceneMotionReactionTests.SharedScene shared)
    : IClassFixture<PlaySceneMotionReactionTests.SharedScene>
{
    public sealed class SharedScene : IAsyncLifetime
    {
        internal PlaySceneMotionInputsTests.Fixture Scene { get; private set; } = null!;

        public async Task InitializeAsync() => Scene = await PlaySceneMotionInputsTests.Fixture.StartAsync();

        public async Task DisposeAsync() => await Scene.DisposeAsync();
    }

    private const float Frame = 1f / 60f;

    private static readonly int Head = HumanJoints.IndexOf(HumanJoints.Head);

    // Which way from the player's facing the enemy stands, in degrees, and the fall that answers it: one struck from
    // the front falls on its back. Right beside, either fall answers.
    [Theory]
    [InlineData(0f, "die-back")]
    [InlineData(180f, "die-front")]
    [InlineData(90f, "die-")]
    [InlineData(-90f, "die-")]
    public void AnEnemyThere_GivesTheReaction_AndAtTheKillingBlowTheFall(float degrees, string fall)
    {
        var world = shared.Scene.Client.World;
        var health = world.Player.Combatant.Health;
        health.SetAuthoritativeState(health.MaxHealth, health.MaxHealth);

        Vector3 local = world.LocalRenderPose.Position;
        Vector3 away = local + new Vector3(20f, 0f, 0f);
        Vector3 localWay = Turned(world.LocalRenderPose.Facing, degrees);
        Vector3 remoteWay = Turned(Vector3.UnitZ, degrees);
        EnemyActor[] enemies = [Enemy(1, local + localWay), Enemy(2, away + remoteWay)];
        RemotePlayerPresentationState remote = Remote(away);

        ActorMotionSystem struck = Loaded(), calm = Loaded();
        ActorMotionInputs[] before = [];
        for (int i = 0; i < 90; i++)
        {
            before = shared.Scene.Collect([remote], enemies);
            struck.Advance(before, Frame);
            calm.Advance(before, Frame);
        }

        health.SetAuthoritativeState(health.MaxHealth - 10, health.MaxHealth);
        ActorMotionInputs[] hit = shared.Scene.Collect([remote with { HitSerial = 1 }], enemies);
        for (int i = 0; i < 6; i++)
        {
            struck.Advance(hit, Frame);
            calm.Advance(before, Frame);
        }

        // The head is thrown away from the enemy.
        AssertThrown(struck, calm, ActorKind.LocalPlayer, 0, localWay);
        AssertThrown(struck, calm, ActorKind.RemotePlayer, remote.ActorId, remoteWay);

        health.SetAuthoritativeState(0, health.MaxHealth);
        try
        {
            ActorMotionInputs[] killed = shared.Scene.Collect(
                [remote with { HitSerial = 2, IsAlive = false, CurrentHealth = 0 }], enemies);
            for (int i = 0; i < 120; i++)
            {
                struck.Advance(killed, Frame);
            }

            Assert.StartsWith(fall, Pose(struck, ActorKind.LocalPlayer, 0).Report.Clip);
            Assert.StartsWith(fall, Pose(struck, ActorKind.RemotePlayer, remote.ActorId).Report.Clip);
        }
        finally
        {
            health.SetAuthoritativeState(health.MaxHealth, health.MaxHealth);
        }
    }

    [Fact]
    public void WithoutALivingEnemyInReach_NoSideIsGiven()
    {
        Vector3 local = shared.Scene.Client.World.LocalRenderPose.Position;
        EnemyActor dead = Enemy(1, local + Vector3.UnitX);
        dead.Combatant.Health.SetAuthoritativeState(0, dead.Combatant.Health.MaxHealth);

        Assert.All(shared.Scene.Collect([Remote(local)], [dead]), inputs => Assert.Equal(Vector3.Zero, inputs.HitFrom));
        Assert.All(shared.Scene.Collect([Remote(local)], []), inputs => Assert.Equal(Vector3.Zero, inputs.HitFrom));
    }

    private static void AssertThrown(
        ActorMotionSystem struck, ActorMotionSystem calm, ActorKind kind, int id, Vector3 way)
    {
        Vector3 moved = HeadAt(Pose(struck, kind, id)) - HeadAt(Pose(calm, kind, id));
        float back = -Vector3.Dot(moved, way);
        Assert.True(back > .02f, $"{kind}: the head moves {back:0.000} away from the enemy");
    }

    private static Vector3 HeadAt(ActorPose pose) => (pose.Joints[Head] * pose.ModelMatrix).ExtractTranslation();

    private static ActorPose Pose(ActorMotionSystem motion, ActorKind kind, int id)
    {
        Assert.True(motion.TryGet(new ActorKey(kind, id), out ActorPose? pose));
        return pose;
    }

    private static ActorMotionSystem Loaded()
    {
        ActorMotionSystem motion = new(AssetPaths.AnimationsDirectory, line => Assert.Fail(line));
        Assert.True(SpinWait.SpinUntil(() => motion.PendingClips == 0, TimeSpan.FromSeconds(30)), "The clips are still loading.");
        return motion;
    }

    private static Vector3 Turned(Vector3 facing, float degrees) =>
        Vector3.Transform(facing, Quaternion.FromAxisAngle(Vector3.UnitY, MathHelper.DegreesToRadians(degrees)));

    private static EnemyActor Enemy(int actorId, Vector3 at)
    {
        EnemyCombatant combatant = new(() => at, actorId: actorId, maxHealth: 80);
        return new EnemyActor(combatant, at, aggroRange: 5f, attackRange: 1.25f, moveSpeed: 3f);
    }

    private static RemotePlayerPresentationState Remote(Vector3 at) => new(
        2,
        "session-2",
        "Player 2",
        new InterpolatedActorPose(at, Vector3.UnitZ),
        CurrentHealth: 100,
        MaxHealth: 100,
        IsAlive: true);
}
