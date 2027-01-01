using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;

namespace Dream.Tests.Simulation.Runtime;

// Two seats in Combat mode and enemies that only stand there, placed from where the caster stands at the cast.
// A cast goes west; "along" is metres that way and "aside" metres across it.
internal sealed class StrikeRig : IDisposable
{
    private int _nextEnemyId = 9600;
    private ulong _sequence = 10;

    public StrikeRig(PlayerSessionId first, PlayerSessionId second, bool secondary = false)
    {
        Rig = new CastRig(first, second);
        Caster = secondary ? second : first;
        Other = secondary ? first : second;
        // The other seat waits far off.
        IAuthoritativePlayerTarget other = Rig.Target(Other);
        other.SetWorldPosition(other.Position + new Vector3(0f, 0f, 10f));
        Rig.Tick(10);
        Feet = Rig.Target(Caster).Position;
        Eye = Rig.Target(Caster).EyePosition;
        Start = Rig.Now;
    }

    public CastRig Rig { get; }

    public PlayerSessionId Caster { get; }

    public PlayerSessionId Other { get; }

    // The caster's body and eye at the cast.
    public Vector3 Feet { get; }

    public Vector3 Eye { get; }

    public ulong Start { get; private set; }

    // Age of the cast and the actor, for every drop of an enemy's or a player's health.
    public List<(int Age, int Actor)> Hits { get; } = [];

    private readonly List<EnemyActor> _enemies = [];

    public Vector3 Place(float along, float aside = 0f, float up = 0f) => Eye + new Vector3(-along, up, aside);

    public EnemyActor Enemy(float along, float aside = 0f, float up = 0f, int health = 1_000_000)
    {
        Vector3 position = Place(along, aside, up) - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f);
        EnemyCombatant combatant = new(() => position, new SceneEventHub(), actorId: _nextEnemyId++, maxHealth: health, attackDamage: 1, attackIntervalSeconds: 1f);
        EnemyActor enemy = new(combatant, position, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1);
        Rig.Runtime.Enemies.Add(enemy);
        _enemies.Add(enemy);
        return enemy;
    }

    public void Move(EnemyActor enemy, float along, float aside = 0f, float up = 0f)
        => enemy.SetPosition(Place(along, aside, up) - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f));

    // A request without a start command, queued: it starts in the next tick, which is age 0.
    public void Cast(string key)
    {
        Start = Rig.Now + 1;
        AuthoritativeActionResult result = Assert.Single(Rig.Send(Rig.Request(Caster, ++_sequence, key)));
        Assert.True(result.Accepted, result.Rejection?.Reason);
    }

    // Ticks until the cast has the age.
    public void Until(int age)
    {
        while (Rig.Now < Start + (ulong)age)
        {
            int[] before = Healths();
            Rig.Tick([]);
            int[] after = Healths();
            for (int i = 0; i < before.Length; i++)
            {
                if (after[i] < before[i])
                {
                    Hits.Add(((int)(Rig.Now - Start), i < _enemies.Count ? _enemies[i].Combatant.Actor.Id : Rig.Target(Other).ActorId));
                }
            }
        }
    }

    private int[] Healths()
        => [.. _enemies.Select(enemy => enemy.Combatant.Health.CurrentHealth), Rig.Target(Other).CurrentHealth()];

    public static int Id(EnemyActor enemy) => enemy.Combatant.Actor.Id;

    public void Dispose() => Rig.Dispose();
}

internal static class StrikeRigTargets
{
    public static int CurrentHealth(this IAuthoritativePlayerTarget target) => target.Combatant.Health.CurrentHealth;
}

// Who a Dash Strike and a Leap Slam hit.
public sealed class CastHitTests
{
    private static readonly PlayerSessionId A = new("hit-a");
    private static readonly PlayerSessionId B = new("hit-b");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dash_Strike_Hits_What_Its_Way_Touches(bool secondary)
    {
        using StrikeRig rig = new(A, B, secondary);
        // In the lane from the first striking tick on.
        EnemyActor atStart = rig.Enemy(0.7f, aside: 0.7f);
        EnemyActor onTheWay = rig.Enemy(2.5f, aside: 0.8f);
        EnemyActor pastTheEnd = rig.Enemy(5.8f);
        rig.Enemy(6.5f);
        rig.Enemy(-1.5f);
        rig.Enemy(2.5f, aside: 1.5f);
        rig.Enemy(3.5f, up: 2f);
        EnemyActor tooLate = rig.Enemy(3f, aside: 8f);

        rig.Cast(CastRig.Dash);
        rig.Until(4);
        Assert.Empty(rig.Hits);
        rig.Until(21);
        rig.Move(tooLate, 5f);
        rig.Until(30);

        Assert.Equal(
            [StrikeRig.Id(atStart), StrikeRig.Id(onTheWay), StrikeRig.Id(pastTheEnd)],
            rig.Hits.Select(hit => hit.Actor));
        Assert.Equal(5, rig.Hits[0].Age);
        Assert.InRange(rig.Hits[1].Age, 8, 13);
        Assert.InRange(rig.Hits[2].Age, 19, 21);
    }

    // One enemy that walks along with the dash is hit once.
    [Fact]
    public void Dash_Strike_Hits_Each_Target_Once()
    {
        using StrikeRig rig = new(A, B);
        EnemyActor wolf = rig.Enemy(0.7f, aside: 0.7f);
        rig.Cast(CastRig.Dash);
        for (int age = 6; age <= 21; age++)
        {
            rig.Until(age);
            float gone = rig.Feet.X - rig.Rig.Target(A).Position.X;
            rig.Move(wolf, gone + 0.5f, aside: 0.8f);
        }

        Assert.Equal([(5, StrikeRig.Id(wolf))], rig.Hits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Leap_Slam_Hits_Around_The_Landing(bool secondary)
    {
        using StrikeRig rig = new(A, B, secondary);
        // The leap of the rig lands 3 m along.
        EnemyActor beside = rig.Enemy(3f, aside: 1.5f);
        EnemyActor beyond = rig.Enemy(4.5f);
        EnemyActor short_ = rig.Enemy(1.2f, aside: 1f);
        rig.Enemy(0f);
        rig.Enemy(3f, aside: 3f);
        rig.Enemy(3f, up: 2.8f);
        Assert.NotNull(rig.Rig.Runtime.Map.TryAddCube(
            new Vector3(rig.Place(3f).X, rig.Eye.Y, rig.Eye.Z - 1.5f), isStatic: true, withPhysics: false));
        rig.Enemy(3f, aside: -2.2f);
        EnemyActor tooLate = rig.Enemy(3f, aside: 8f);

        rig.Cast(CastRig.Leap);
        rig.Until(49);
        Assert.Empty(rig.Hits);
        rig.Until(50);
        rig.Move(tooLate, 3f, aside: 1f);
        rig.Until(60);

        Assert.Equal(
            new[] { StrikeRig.Id(beside), StrikeRig.Id(beyond), StrikeRig.Id(short_) }.Order(),
            rig.Hits.Select(hit => hit.Actor).Order());
        Assert.All(rig.Hits, hit => Assert.Equal(50, hit.Age));
    }

    [Theory]
    [InlineData(CastRig.Dash, false, false)]
    [InlineData(CastRig.Dash, true, false)]
    [InlineData(CastRig.Dash, true, true)]
    [InlineData(CastRig.Leap, false, false)]
    [InlineData(CastRig.Leap, true, false)]
    [InlineData(CastRig.Leap, true, true)]
    public void Players_Only_Where_The_Host_Allows_It(string key, bool pvp, bool guarded)
    {
        using StrikeRig rig = new(A, B);
        rig.Rig.Runtime.PvpEnabled = pvp;
        WaveIRuntimeKit.EndProtection(rig.Rig.Runtime, A);
        if (guarded)
        {
            rig.Rig.Seat(B).ProtectedThroughTick = rig.Rig.Now + 1000;
        }
        else
        {
            WaveIRuntimeKit.EndProtection(rig.Rig.Runtime, B);
        }

        IAuthoritativePlayerTarget victim = rig.Rig.Target(B);
        victim.SetWorldPosition(rig.Feet + new Vector3(-3f, 0f, 0.8f));

        rig.Cast(key);
        rig.Until(60);

        Assert.Equal(pvp && !guarded ? [victim.ActorId] : [], rig.Hits.Select(hit => hit.Actor));
    }

    [Theory]
    [InlineData(CastRig.Dash)]
    [InlineData(CastRig.Leap)]
    public void Blocks_Stay_Whole(string key)
    {
        using StrikeRig rig = new(A, B);
        Cube? cube = rig.Rig.Runtime.Map.TryAddCube(
            new Vector3(rig.Place(3f).X, rig.Feet.Y, rig.Eye.Z - 1.5f), isStatic: true, withPhysics: false);
        Assert.NotNull(cube);

        rig.Cast(key);
        rig.Until(60);

        Assert.True(rig.Rig.Runtime.Map.TryGetCellForCube(cube!, out _));
    }
}
