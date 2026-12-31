using Dream.Rendering.Contracts;
using Dream.Tests.Support.Figure;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

// What every IEnemyPoseSource promises. A version joins by deriving and saying how a frame comes about.
public abstract class EnemyPoseSourceContractTests
{
    protected abstract IEnemyPoseSource Create();

    // A new frame with exactly these enemies, each living or a corpse and each with its model loaded.
    protected abstract void Advance(IEnemyPoseSource source, params ReadOnlySpan<(int ActorId, bool IsCorpse)> enemies);

    // A version that needs a GL context runs the body on one.
    protected virtual void Run(Action test) => test();

    [Fact]
    public virtual void BeforeTheFirstFrameThereAreNoEnemies() => Run(() =>
    {
        Assert.True(Create().Enemies.IsEmpty);
    });

    [Fact]
    public virtual void AFrameWithoutEnemiesIsEmpty() => Run(() =>
    {
        IEnemyPoseSource source = Create();

        Advance(source);

        Assert.True(source.Enemies.IsEmpty);
    });

    [Fact]
    public virtual void TheLivingComeFirstThenTheCorpses() => Run(() =>
    {
        IEnemyPoseSource source = Create();

        Advance(source, (1, true), (2, false), (3, true), (4, false));

        EnemyPose[] enemies = source.Enemies.ToArray();
        Assert.Equal([false, false, true, true], enemies.Select(enemy => enemy.IsCorpse));
        Assert.Equal([2, 4], enemies.Take(2).Select(enemy => enemy.ActorId).Order());
        Assert.Equal([1, 3], enemies.Skip(2).Select(enemy => enemy.ActorId).Order());
    });

    [Fact]
    public virtual void EveryEnemyCanBeDrawn() => Run(() =>
    {
        IEnemyPoseSource source = Create();

        Advance(source, (1, false), (2, false), (3, true));

        EnemyPose[] enemies = source.Enemies.ToArray();
        Assert.Equal(3, enemies.Length);
        foreach (EnemyPose enemy in enemies)
        {
            Assert.False(string.IsNullOrWhiteSpace(enemy.ModelPath));
            Assert.NotNull(enemy.Instance);
            foreach (Vector4 row in (Vector4[])
                [enemy.ModelMatrix.Row0, enemy.ModelMatrix.Row1, enemy.ModelMatrix.Row2, enemy.ModelMatrix.Row3])
            {
                Assert.True(float.IsFinite(row.X + row.Y + row.Z + row.W), $"Not finite: {enemy.ModelMatrix}");
            }

            Assert.True(float.IsFinite(enemy.TintOffset.X + enemy.TintOffset.Y + enemy.TintOffset.Z));
        }

        // Each has a pose of its own.
        Assert.Equal(3, enemies.Select(enemy => enemy.Instance).Distinct().Count());
    });

    [Fact]
    public virtual void TheNextFrameReplacesTheEnemies() => Run(() =>
    {
        IEnemyPoseSource source = Create();
        Advance(source, (1, false), (2, false));

        Advance(source, (2, true));

        EnemyPose only = Assert.Single(source.Enemies.ToArray());
        Assert.Equal(2, only.ActorId);
        Assert.True(only.IsCorpse);

        Advance(source);

        Assert.True(source.Enemies.IsEmpty);
    });

    [Fact]
    public virtual void ReadingTheEnemiesAllocatesNothing() => Run(() =>
    {
        IEnemyPoseSource source = Create();
        Advance(source, (1, false), (2, true));
        int sum = 0;

        long bytes = AllocationAssert.AtMost(0, () =>
        {
            foreach (ref readonly EnemyPose enemy in source.Enemies)
            {
                sum += enemy.ActorId;
            }
        });

        Assert.Equal(0L, bytes);
        Assert.True(sum > 0);
    });
}

public sealed class StandInEnemyPosesTests : EnemyPoseSourceContractTests
{
    protected override IEnemyPoseSource Create() => new StandInEnemyPoses();

    protected override void Advance(IEnemyPoseSource source, params ReadOnlySpan<(int ActorId, bool IsCorpse)> enemies)
    {
        EnemyPose[] poses = new EnemyPose[enemies.Length];
        for (int i = 0; i < enemies.Length; i++)
        {
            poses[i] = StandInEnemyPoses.Enemy(enemies[i].ActorId, enemies[i].IsCorpse);
        }

        ((StandInEnemyPoses)source).Advance(poses);
    }

    [Fact]
    public void AnEnemyNeedsOnlyItsId()
    {
        EnemyPose enemy = StandInEnemyPoses.Enemy(5);

        Assert.Equal(5, enemy.ActorId);
        Assert.False(enemy.IsCorpse);
        Assert.Equal("enemies/wolf.glb", enemy.ModelPath);
        Assert.Equal(Matrix4.Identity, enemy.ModelMatrix);
        Assert.Equal(Vector3.Zero, enemy.TintOffset);
    }

    [Fact]
    public void ATestSaysWhichModelAndThatItIsACorpse()
    {
        EnemyPose enemy = StandInEnemyPoses.Enemy(5, corpse: true, modelPath: "enemies/hound.glb");

        Assert.True(enemy.IsCorpse);
        Assert.Equal("enemies/hound.glb", enemy.ModelPath);
    }

    [Fact]
    public void TheGivenPosesAreHandedOn()
    {
        StandInEnemyPoses source = new();
        EnemyPose moved = StandInEnemyPoses.Enemy(1) with
        {
            ModelMatrix = Matrix4.CreateTranslation(1f, 2f, 3f),
            TintOffset = new(.5f, 0f, 0f),
        };

        source.Advance(moved);

        Assert.Equal(moved, Assert.Single(source.Enemies.ToArray()));
    }
}
