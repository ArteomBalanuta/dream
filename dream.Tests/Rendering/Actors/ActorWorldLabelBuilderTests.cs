using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Ui;
using Dream.Simulation.Enemies;

namespace Dream.Tests.Rendering.Actors;


public class ActorWorldLabelBuilderTests
{
    [Fact]
    public void CreateRemotePlayerLabels_UsesDisplayNameAndHealthLine()
    {
        IReadOnlyList<WorldActorLabelState> labels = ActorWorldLabelBuilder.CreateRemotePlayerLabels(
            [
                new RemotePlayerPresentationState(
                    7,
                    "remote-1",
                    "Remote One",
                    new InterpolatedActorPose(new Vector3(4f, 1.5f, 8f), -Vector3.UnitZ),
                    87,
                    100,
                    true)
            ]);

        WorldActorLabelState label = Assert.Single(labels);
        Assert.Equal("Remote One", label.DisplayName);
        Assert.Equal("Lv 1  87/100", label.HealthLabel);
    }

    [Fact]
    public void CreateRemotePlayerLabels_HidesDeadPlayers_UntilTheyRespawn()
    {
        IReadOnlyList<WorldActorLabelState> labels = ActorWorldLabelBuilder.CreateRemotePlayerLabels(
            [
                new RemotePlayerPresentationState(
                    8,
                    "remote-dead",
                    "Remote Dead",
                    new InterpolatedActorPose(new Vector3(6f, 1.5f, 8f), -Vector3.UnitZ),
                    0,
                    100,
                    false)
            ]);

        // Wave I (I-D27) reversed the old expectation on purpose: a dead remote player has no label.
        Assert.Empty(labels);
    }

    [Fact]
    public void CreateEnemyLabels_UsesEnemyDisplayNameAndHealthLine()
    {
        EnemyActor enemy = CreateEnemy("Wolf", new Vector3(2f, 0f, 3f), actorId: 2000, maxHealth: 100);
        enemy.Combatant.ApplyDamage(13);

        IReadOnlyList<WorldActorLabelState> labels = ActorWorldLabelBuilder.CreateEnemyLabels([enemy]);

        WorldActorLabelState label = Assert.Single(labels);
        Assert.Equal("Wolf", label.DisplayName);
        Assert.Equal("Lv 1  87/100", label.HealthLabel);
    }

    // The actor the hover info panel shows loses its floating label (the panel says the same thing);
    // only that one, and only when asked.
    [Fact]
    public void AppendEnemyLabels_SkipsOnlyTheHoveredEnemy()
    {
        EnemyActor wolf = CreateEnemy("Wolf", new Vector3(2f, 0f, 3f), actorId: 2000, maxHealth: 100);
        EnemyActor bear = CreateEnemy("Bear", new Vector3(6f, 0f, 3f), actorId: 2001, maxHealth: 100);
        List<WorldActorLabelState> labels = [];

        ActorWorldLabelBuilder.AppendEnemyLabels([wolf, bear], labels, healthLabels: null, skipActorId: 2000);
        Assert.Equal("Bear", Assert.Single(labels).DisplayName);

        labels.Clear();
        ActorWorldLabelBuilder.AppendEnemyLabels([wolf, bear], labels, healthLabels: null);
        Assert.Equal(2, labels.Count);
    }

    [Fact]
    public void AppendRemotePlayerLabels_CarryWhatThePlateNeeds()
    {
        RemotePlayerPresentationState player = new(
            7, "remote-1", "Remote One", new InterpolatedActorPose(Vector3.Zero, -Vector3.UnitZ), 87, 120, true, Level: 12);

        WorldActorLabelState label = Assert.Single(ActorWorldLabelBuilder.CreateRemotePlayerLabels([player]));

        Assert.Equal(7, label.ActorId);
        Assert.Equal(12, label.Level);
        Assert.Equal(87, label.CurrentHealth);
        Assert.Equal(120, label.MaxHealth);
        Assert.Equal(HoverDisposition.Friendly, label.Relation);
    }

    [Theory]
    [InlineData(int.MaxValue, ClientScenePresenter.MaxDisplayLevel)]
    [InlineData(int.MinValue, 1)]
    public void AppendRemotePlayerLabels_ClampTheLevel(int level, int expected)
    {
        RemotePlayerPresentationState player = new(
            7, "remote-1", "Remote One", new InterpolatedActorPose(Vector3.Zero, -Vector3.UnitZ), 1, 2, true, Level: level);

        Assert.Equal(expected, Assert.Single(ActorWorldLabelBuilder.CreateRemotePlayerLabels([player])).Level);
    }

    [Fact]
    public void AppendEnemyLabels_CarryWhatThePlateNeeds()
    {
        EnemyActor enemy = CreateEnemy("Wolf", new Vector3(2f, 0f, 3f), actorId: 2000, maxHealth: 100);
        enemy.Combatant.ApplyDamage(13);

        WorldActorLabelState label = Assert.Single(ActorWorldLabelBuilder.CreateEnemyLabels([enemy]));

        Assert.Equal(2000, label.ActorId);
        Assert.Equal(1, label.Level);
        Assert.Equal(87, label.CurrentHealth);
        Assert.Equal(100, label.MaxHealth);
        Assert.Equal(HoverDisposition.Hostile, label.Relation);
    }

    [Fact]
    public void AppendEnemyLabels_LeaveOutADeadEnemy()
    {
        EnemyActor enemy = CreateEnemy("Wolf", Vector3.Zero, actorId: 2000, maxHealth: 100);
        enemy.Combatant.ApplyDamage(1000);

        Assert.Empty(ActorWorldLabelBuilder.CreateEnemyLabels([enemy]));
    }

    private static EnemyActor CreateEnemy(string displayName, Vector3 position, int actorId, int maxHealth)
    {
        EnemyCombatant combatant = new(() => position, actorId: actorId, maxHealth: maxHealth, attackDamage: 10, attackIntervalSeconds: 1f);
        return new EnemyActor(combatant, position, aggroRange: 5f, attackRange: 1.25f, moveSpeed: 3f, displayName: displayName);
    }
}
