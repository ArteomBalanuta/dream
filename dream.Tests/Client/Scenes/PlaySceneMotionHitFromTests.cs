using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Contracts;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.World;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// Where a hit comes from, as the scene tells it: towards the nearest living enemy in reach of each player.
public sealed class PlaySceneMotionHitFromTests(PlaySceneMotionHitFromTests.SharedScene shared)
    : IClassFixture<PlaySceneMotionHitFromTests.SharedScene>
{
    public sealed class SharedScene : IAsyncLifetime
    {
        internal PlaySceneMotionInputsTests.Fixture Scene { get; private set; } = null!;

        public async Task InitializeAsync() => Scene = await PlaySceneMotionInputsTests.Fixture.StartAsync();

        public async Task DisposeAsync() => await Scene.DisposeAsync();
    }

    private Vector3 Local => shared.Scene.Client.World.LocalRenderPose.Position;

    // Far from the local player, so that each player has enemies of its own.
    private Vector3 Away => Local + new Vector3(20f, 0f, 0f);

    [Theory]
    [InlineData(0f, 1.5f)]
    [InlineData(0f, -1.5f)]
    [InlineData(1.5f, 0f)]
    [InlineData(-1.5f, 0f)]
    [InlineData(-1.2f, 1.2f)]
    public void AnEnemyInReach_GivesItsDirection_ToLocalAndRemotePlayers(float x, float z)
    {
        Vector3 way = new(x, 0f, z);

        ActorMotionInputs[] inputs = Collect(Enemy(1, Local + way), Enemy(2, Away - way));

        AssertDirection(way.Normalized(), inputs[0].HitFrom);
        AssertDirection(-way.Normalized(), inputs[1].HitFrom);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OfTwoEnemies_TheNearerOneCounts(bool nearerFirst)
    {
        EnemyActor near = Enemy(1, Local + new Vector3(1f, 0f, 0f));
        EnemyActor far = Enemy(2, Local + new Vector3(0f, 0f, 2f));

        ActorMotionInputs local = Collect(nearerFirst ? [near, far] : [far, near])[0];

        AssertDirection(Vector3.UnitX, local.HitFrom);
    }

    [Fact]
    public void ADeadEnemy_IsNoAttacker()
    {
        EnemyActor dead = Enemy(1, Local + new Vector3(1f, 0f, 0f));
        dead.Combatant.Health.SetAuthoritativeState(0, dead.Combatant.Health.MaxHealth);

        Assert.Equal(Vector3.Zero, Collect(dead)[0].HitFrom);
        AssertDirection(Vector3.UnitZ, Collect(dead, Enemy(2, Local + new Vector3(0f, 0f, 2f)))[0].HitFrom);
    }

    [Theory]
    [InlineData(2.4f, true)]
    [InlineData(2.6f, false)]
    public void TheReachIsTwoAndAHalfUnits(float away, bool reached)
    {
        ActorMotionInputs local = Collect(Enemy(1, Local + new Vector3(0f, 0f, away)))[0];

        AssertDirection(reached ? Vector3.UnitZ : Vector3.Zero, local.HitFrom);
    }

    [Fact]
    public void HeightIsLeftOut_OfTheReachAndOfTheDirection()
    {
        AssertDirection(Vector3.UnitZ, Collect(Enemy(1, Local + new Vector3(0f, 3f, 2f)))[0].HitFrom);
        AssertDirection(-Vector3.UnitX, Collect(Enemy(1, Local + new Vector3(-2f, -3f, 0f)))[0].HitFrom);
    }

    [Fact]
    public void AnEnemyAtThePlayersOwnPlace_GivesZero_AndNeverNaN()
    {
        Assert.Equal(Vector3.Zero, Collect(Enemy(1, Local))[0].HitFrom);
        Assert.Equal(Vector3.Zero, Collect(Enemy(1, Local + new Vector3(0f, 2f, 0f)))[0].HitFrom);
    }

    [Fact]
    public void AnEnemyNowhere_IsLeftOut()
    {
        EnemyActor nowhere = Enemy(1, new Vector3(float.NaN, float.NaN, float.NaN));

        ActorMotionInputs local = Collect(nowhere, Enemy(2, Local + new Vector3(0f, 0f, 2f)))[0];

        AssertDirection(Vector3.UnitZ, local.HitFrom);
    }

    [Fact]
    public void EveryFrameIsFilled_AndForgetsTheEnemiesOfTheLast()
    {
        EnemyActor enemy = Enemy(1, Local + new Vector3(1f, 0f, 0f));

        // No hit and no death in either frame.
        AssertDirection(Vector3.UnitX, Collect(enemy)[0].HitFrom);
        AssertDirection(Vector3.UnitX, Collect(enemy)[0].HitFrom);
        Assert.Equal(Vector3.Zero, Collect()[0].HitFrom);
        AssertDirection(Vector3.UnitX, Collect(enemy)[0].HitFrom);
        Assert.Equal(Vector3.Zero, shared.Scene.Collect([])[0].HitFrom);
    }

    [Fact]
    public void AtTheKillingBlow_TheDirectionIsThere()
    {
        var health = shared.Scene.Client.World.Player.Combatant.Health;
        health.SetAuthoritativeState(0, health.MaxHealth);
        try
        {
            RemotePlayerPresentationState fallen = Remote(Away) with { IsAlive = false, CurrentHealth = 0 };

            ActorMotionInputs[] inputs = shared.Scene.Collect(
                [fallen], [Enemy(1, Local - Vector3.UnitZ), Enemy(2, Away + Vector3.UnitX)]);

            Assert.False(inputs[0].IsAlive);
            AssertDirection(-Vector3.UnitZ, inputs[0].HitFrom);
            Assert.False(inputs[1].IsAlive);
            AssertDirection(Vector3.UnitX, inputs[1].HitFrom);
        }
        finally
        {
            health.SetAuthoritativeState(health.MaxHealth, health.MaxHealth);
        }
    }

    [Fact]
    public async Task AnEnemyStandsWhereItIsDrawn()
    {
        await using PlaySceneMotionInputsTests.Fixture fixture = await PlaySceneMotionInputsTests.Fixture.StartAsync();
        Vector3 local = fixture.Client.World.LocalRenderPose.Position;
        ClientScenePresenter presenter = new("me");
        // The registry has it ahead; the picture still shows it to the side.
        presenter.ApplySnapshot(new ServerSnapshotEnvelope(
            10,
            new Dictionary<string, ulong>(),
            [new ActorSnapshot(1, CreatureKind.Enemy, null, local + Vector3.UnitX, Vector3.UnitZ, 80, 80, true, DisplayName: "Wolf")],
            PlayerInteractionMode.Combat,
            null,
            [],
            []));
        fixture.Set("_scenePresenter", presenter);

        ActorMotionInputs own = fixture.Collect([], [Enemy(1, local + Vector3.UnitZ)])[0];

        AssertDirection(Vector3.UnitX, own.HitFrom);
    }

    [Fact]
    public void EightPlayersAmongEnemies_AllocateNothingAfterWarmUp()
    {
        RemotePlayerPresentationState[] remotes = [.. Enumerable.Range(2, 7).Select(id => Remote(Away) with { ActorId = id })];
        EnemyActor[] enemies = [.. Enumerable.Range(1, 12).Select(id => Enemy(id, (id % 2 == 0 ? Local : Away) + Vector3.UnitX))];
        ActorMotionInputs last = default;

        AllocationAssert.AtMost(0, () => last = shared.Scene.Client.Scene.CollectActorInputs(true, remotes, enemies)[7]);

        AssertDirection(Vector3.UnitX, last.HitFrom);
    }

    private ActorMotionInputs[] Collect(params EnemyActor[] enemies) => shared.Scene.Collect([Remote(Away)], enemies);

    private static void AssertDirection(Vector3 expected, Vector3 actual) =>
        Assert.True((expected - actual).Length < 1e-4f, $"HitFrom is {actual}, expected {expected}.");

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
