using OpenTK.Mathematics;
using Xunit;
using Dream.Rendering.Actors;
using Dream.Rendering.Ui;

namespace Dream.Tests.Rendering.Actors;


public class ActorPlateRuleTests
{
    private const int EnemyId = 2000;
    private const int PlayerId = 7;

    private static readonly PlateFocus Nothing = new(HoveredEnemyId: null, TargetedEnemyId: null, LocalActorId: 1);

    [Fact]
    public void AnEnemyAtFullHealth_NeitherHoveredNorTargeted_ShowsNothing()
    {
        ActorPlate plate = ActorPlateRule.Resolve(Enemy(100, 100), Nothing);

        Assert.False(plate.ShowName);
        Assert.False(plate.ShowBar);
        Assert.True(plate.IsEmpty);
    }

    [Theory]
    [InlineData(99, 100)]
    [InlineData(1, 100)]
    public void ADamagedEnemy_ShowsTheBarOnly(int current, int max)
    {
        ActorPlate plate = ActorPlateRule.Resolve(Enemy(current, max), Nothing);

        Assert.Equal(new ActorPlate(ShowName: false, ShowBar: true), plate);
        Assert.False(plate.IsEmpty);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(40)]
    public void AHoveredEnemy_ShowsNameAndBar(int current)
    {
        ActorPlate plate = ActorPlateRule.Resolve(Enemy(current, 100), Nothing with { HoveredEnemyId = EnemyId });

        Assert.Equal(new ActorPlate(ShowName: true, ShowBar: true), plate);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(40)]
    public void ATargetedEnemy_ShowsNameAndBar(int current)
    {
        ActorPlate plate = ActorPlateRule.Resolve(Enemy(current, 100), Nothing with { TargetedEnemyId = EnemyId });

        Assert.Equal(new ActorPlate(ShowName: true, ShowBar: true), plate);
    }

    [Fact]
    public void AnotherEnemyHoveredOrTargeted_ChangesNothing()
    {
        PlateFocus elsewhere = Nothing with { HoveredEnemyId = EnemyId + 1, TargetedEnemyId = EnemyId + 2 };

        Assert.True(ActorPlateRule.Resolve(Enemy(100, 100), elsewhere).IsEmpty);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ADeadEnemy_ShowsNothing_EvenWhileHoveredAndTargeted(int current)
    {
        PlateFocus onIt = Nothing with { HoveredEnemyId = EnemyId, TargetedEnemyId = EnemyId };

        Assert.True(ActorPlateRule.Resolve(Enemy(current, 100), Nothing).IsEmpty);
        Assert.True(ActorPlateRule.Resolve(Enemy(current, 100), onIt).IsEmpty);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(-20, -10)]
    public void AMaximumHealthOfZeroOrBelow_ShowsABarOnlyWhenHoveredOrTargeted(int current, int max)
    {
        Assert.True(ActorPlateRule.Resolve(Enemy(current, max), Nothing).IsEmpty);
        Assert.Equal(
            new ActorPlate(ShowName: true, ShowBar: true),
            ActorPlateRule.Resolve(Enemy(current, max), Nothing with { HoveredEnemyId = EnemyId }));
        Assert.Equal(
            new ActorPlate(ShowName: true, ShowBar: true),
            ActorPlateRule.Resolve(Enemy(current, max), Nothing with { TargetedEnemyId = EnemyId }));
    }

    [Theory]
    [InlineData(HoverDisposition.Friendly)]
    [InlineData(HoverDisposition.Party)]
    public void AnotherPlayer_ShowsTheNameAndNoBar(HoverDisposition relation)
    {
        ActorPlate plate = ActorPlateRule.Resolve(Player(PlayerId, relation), Nothing);

        Assert.Equal(new ActorPlate(ShowName: true, ShowBar: false), plate);
    }

    [Fact]
    public void TheLocalPlayersOwnId_ShowsNothing()
    {
        PlateFocus focus = Nothing with { LocalActorId = PlayerId };

        Assert.True(ActorPlateRule.Resolve(Player(PlayerId), focus).IsEmpty);
        Assert.False(ActorPlateRule.Resolve(Player(PlayerId + 1), focus).IsEmpty);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AnUnknownLocalId_MatchesNobody(int actorId)
    {
        PlateFocus focus = Nothing with { LocalActorId = 0 };

        Assert.Equal(new ActorPlate(ShowName: true, ShowBar: false), ActorPlateRule.Resolve(Player(actorId), focus));
    }

    private static WorldActorLabelState Enemy(int current, int max) =>
        new(Vector3.Zero, "Wolf", "Lv 1", EnemyId, 1, current, max, HoverDisposition.Hostile);

    private static WorldActorLabelState Player(int actorId, HoverDisposition relation = HoverDisposition.Friendly) =>
        new(Vector3.Zero, "Zed", "Lv 1", actorId, 1, 50, 100, relation);
}
