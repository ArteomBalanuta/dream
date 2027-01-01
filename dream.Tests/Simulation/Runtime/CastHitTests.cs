using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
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

// Who a cast hits.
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

    // Where a skill reaches from a cast that goes west, and where it does not. Along, aside and up in metres from
    // the eye at the cast; the leap lands and the star falls 3 m along.
    public static TheoryData<string, float[][], float[][]> Areas => new()
    {
        {
            "skill.whirlwind",
            [[2f, 0f, 0f], [-2f, 0f, 0f], [0f, 2f, 0f], [0f, -2f, 0f]],
            [[3.5f, 0f, 0f], [0f, 3.5f, 0f], [0f, 0f, 3.5f]]
        },
        {
            "skill.leap-slam",
            [[3f, 1.5f, 0f], [4.5f, 0f, 0f], [1.2f, 1f, 0f]],
            [[0f, 0f, 0f], [3f, 3f, 0f], [3f, 0f, 2.8f]]
        },
        {
            "skill.ground-slam",
            [[1f, 0f, 0f], [4f, 0.8f, 0f], [7.8f, -1f, 0f]],
            [[-1f, 0f, 0f], [2f, 1.5f, 0f], [2f, -1.5f, 0f], [8.4f, 0f, 0f], [3f, 0f, 2.5f]]
        },
        {
            "skill.dash-strike",
            [[0.7f, 0.7f, 0f], [2.5f, 0.8f, 0f], [5.8f, 0f, 0f]],
            [[6.5f, 0f, 0f], [-1.5f, 0f, 0f], [2.5f, 1.5f, 0f], [3.5f, 0f, 2f]]
        },
        {
            "skill.multishot",
            [[3f, 0f, 0f], [9f, 0f, 0f]],
            [[-1f, 0f, 0f], [0f, 2f, 0f], [3f, 3f, 0f], [15.5f, 0f, 0f], [5f, 0f, 2f]]
        },
        {
            "skill.falling-star",
            [[3f, 0f, 0f], [1f, 0f, 0f], [5.5f, 0f, 0f], [3f, 2.5f, 0f]],
            [[-0.5f, 0f, 0f], [6.5f, 0f, 0f], [3f, 3.5f, 0f], [3f, 0f, 3.5f]]
        },
        {
            "skill.frost-nova",
            [[2f, 0f, 0f], [-4f, 0f, 0f], [0f, 4.5f, 0f], [0f, -2f, 0f]],
            [[5.5f, 0f, 0f], [0f, -5.5f, 0f], [0f, 0f, 5.5f]]
        }
    };

    [Theory]
    [MemberData(nameof(Areas))]
    public void Each_Skill_Hits_What_Its_Area_Covers(string key, float[][] inside, float[][] outside)
    {
        using StrikeRig rig = new(A, B);
        int[] expected = [.. inside.Select(at => StrikeRig.Id(rig.Enemy(at[0], at[1], at[2])))];
        foreach (float[] at in outside)
        {
            rig.Enemy(at[0], at[1], at[2]);
        }

        rig.Cast(key);
        rig.Until(70);

        Assert.Equal(expected.Order(), rig.Hits.Select(hit => hit.Actor).Distinct().Order());
    }

    // An enemy the skill would reach, and the cells of a wall between it and where the strike comes from.
    [Theory]
    [InlineData("skill.whirlwind", 0f, -2.5f, 0f, -1.5f)]
    [InlineData("skill.leap-slam", 3f, -2.2f, 3f, -1.5f)]
    [InlineData("skill.ground-slam", 6f, -0.8f, 4f, -1f)]
    [InlineData("skill.multishot", 6f, -0.8f, 4f, -1f)]
    [InlineData("skill.falling-star", 3f, -2.2f, 3f, -1.5f)]
    [InlineData("skill.frost-nova", 0f, -2.5f, 0f, -1.5f)]
    public void A_Wall_Covers_What_Is_Behind_It(string key, float along, float aside, float wallAlong, float wallAside)
    {
        foreach (bool walled in new[] { false, true })
        {
            using StrikeRig rig = new(A, B);
            EnemyActor wolf = rig.Enemy(along, aside);
            if (walled)
            {
                Vector3 wall = rig.Place(wallAlong, wallAside);
                Assert.NotNull(rig.Rig.Runtime.Map.TryAddCube(wall, isStatic: true, withPhysics: false));
            }

            rig.Cast(key);
            rig.Until(70);

            Assert.Equal(walled ? [] : [StrikeRig.Id(wolf)], rig.Hits.Select(hit => hit.Actor).Distinct());
        }
    }

    [Fact]
    public void Whirlwind_Hits_Once_Per_Turn_Around_The_Caster_Now()
    {
        using (StrikeRig rig = new(A, B))
        {
            EnemyActor stays = rig.Enemy(0f, aside: 2f);
            rig.Cast("skill.whirlwind");
            rig.Until(72);

            Assert.Equal([(10, StrikeRig.Id(stays)), (30, StrikeRig.Id(stays))], rig.Hits);
        }

        using (StrikeRig rig = new(A, B))
        {
            EnemyActor left = rig.Enemy(0f, aside: 2f);
            EnemyActor met = rig.Enemy(12f, aside: 2f);
            rig.Cast("skill.whirlwind");
            rig.Until(20);
            IAuthoritativePlayerTarget caster = rig.Rig.Target(A);
            caster.SetWorldPosition(caster.Position + new Vector3(-12f, 0f, 0f));
            rig.Until(72);

            Assert.Equal([(10, StrikeRig.Id(left)), (30, StrikeRig.Id(met))], rig.Hits);
        }
    }

    // Wave, bolts and ring go on from the eye at the release.
    [Theory]
    [InlineData("skill.ground-slam", 20, 4f, 30, 6f, 37)]
    [InlineData("skill.frost-nova", 14, 2f, 18, 4f, 21)]
    [InlineData("skill.multishot", 14, 3f, 16, 8f, 19)]
    public void What_Is_Let_Go_Stays_Where_It_Was(
        string key, int release, float near, int nearAge, float far, int farAge)
    {
        using StrikeRig rig = new(A, B);
        EnemyActor nearWolf = rig.Enemy(near);
        EnemyActor farWolf = rig.Enemy(far);
        // Beside where the caster will stand afterwards.
        rig.Enemy(near, aside: 15f);
        rig.Cast(key);
        rig.Until(release);
        IAuthoritativePlayerTarget caster = rig.Rig.Target(A);
        caster.SetWorldPosition(caster.Position + new Vector3(0f, 0f, 15f));
        rig.Until(60);

        Assert.Equal([(nearAge, StrikeRig.Id(nearWolf)), (farAge, StrikeRig.Id(farWolf))], rig.Hits);
    }

    // Flying, where no motion holds the body, and moved away before the release: the six start and lock all the
    // same, and wave, ring and bolts go from where the caster is when they are let go.
    [Theory]
    [InlineData("skill.whirlwind", 52, 0)]
    [InlineData("skill.ground-slam", 20, 20)]
    [InlineData("skill.multishot", 14, 14)]
    [InlineData("skill.falling-star", 32, 0)]
    [InlineData("skill.frost-nova", 14, 14)]
    [InlineData("skill.war-cry", 14, 0)]
    public void A_Caster_Moved_Before_The_Release_Strikes_From_There(string key, int locked, int release)
    {
        using StrikeRig rig = new(A, B);
        rig.Rig.Tick([CastRig.Command(A, 5, move: new PlayerMoveIntent(0f, 0f, ToggleNoclipPressed: true))]);
        EnemyActor atStart = rig.Enemy(2f);
        EnemyActor afterwards = rig.Enemy(2f, aside: 15f);
        rig.Cast(key);
        if (release > 0)
        {
            rig.Until(release - 1);
            IAuthoritativePlayerTarget caster = rig.Rig.Target(A);
            caster.SetWorldPosition(caster.Position + new Vector3(0f, 0f, 15f));
        }

        rig.Until(locked);
        Assert.True(rig.Rig.Runtime.IsSeatLocked(A));
        rig.Until(locked + 1);
        Assert.False(rig.Rig.Runtime.IsSeatLocked(A));
        rig.Until(70);

        if (release > 0)
        {
            Assert.Equal([StrikeRig.Id(afterwards)], rig.Hits.Select(hit => hit.Actor));
            Assert.NotEqual(StrikeRig.Id(atStart), rig.Hits[0].Actor);
        }
    }

    [Fact]
    public void One_Bolt_One_Target()
    {
        // On the line of an outermost bolt, 20 degrees aside, where no other bolt reaches.
        using (StrikeRig rig = new(A, B))
        {
            float cos = MathF.Cos(MathHelper.DegreesToRadians(20f));
            float sin = MathF.Sin(MathHelper.DegreesToRadians(20f));
            EnemyActor near = rig.Enemy(8f * cos, aside: 8f * sin);
            rig.Enemy(10f * cos, aside: 10f * sin);
            rig.Cast("skill.multishot");
            rig.Until(40);

            Assert.Equal([StrikeRig.Id(near)], rig.Hits.Select(hit => hit.Actor));
        }

        using (StrikeRig rig = new(A, B))
        {
            for (int row = 0; row < 4; row++)
            {
                for (int column = -3; column <= 3; column++)
                {
                    rig.Enemy(3f + (row * 2f), aside: column * 0.5f);
                }
            }

            rig.Cast("skill.multishot");
            rig.Until(40);

            Assert.Equal(5, rig.Hits.Count);
            Assert.Equal(5, rig.Hits.Select(hit => hit.Actor).Distinct().Count());
        }
    }

    [Fact]
    public void The_Star_Falls_Where_It_Was_Called()
    {
        using StrikeRig rig = new(A, B);
        EnemyActor there = rig.Enemy(3f, aside: 1f);
        rig.Enemy(3f, aside: 15f);
        rig.Cast("skill.falling-star");
        rig.Until(33);
        IAuthoritativePlayerTarget caster = rig.Rig.Target(A);
        caster.SetWorldPosition(caster.Position + new Vector3(0f, 0f, 15f));
        rig.Until(70);

        Assert.Equal([(56, StrikeRig.Id(there))], rig.Hits);
    }

    [Theory]
    [InlineData("skill.whirlwind", -2f)]
    [InlineData("skill.leap-slam", -3f)]
    [InlineData("skill.ground-slam", -2f)]
    [InlineData("skill.dash-strike", -3f)]
    [InlineData("skill.multishot", -2f)]
    [InlineData("skill.falling-star", -2f)]
    [InlineData("skill.frost-nova", -2f)]
    public void Players_Only_Where_The_Host_Allows_It(string key, float along)
    {
        // PvP, the other one protected, the two in one party; a party mate is hit, as by Cleave.
        foreach ((bool pvp, bool guarded, bool party) in new[]
        {
            (false, false, false), (true, false, false), (true, true, false), (true, false, true)
        })
        {
            Assert.Equal(pvp && !guarded, Struck(key, along, pvp, guarded, party));
        }
    }

    private static bool Struck(string key, float along, bool pvp, bool guarded, bool party)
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

        if (party)
        {
            string first = rig.Rig.Seat(A).CharacterKey.Value;
            string second = rig.Rig.Seat(B).CharacterKey.Value;
            rig.Rig.Runtime.Parties.Invite(first, second, rig.Rig.Now);
            rig.Rig.Runtime.Parties.Respond(second, accept: true, rig.Rig.Now, out _);
            Assert.True(rig.Rig.Runtime.Parties.AreInSameParty(first, second));
        }

        IAuthoritativePlayerTarget victim = rig.Rig.Target(B);
        victim.SetWorldPosition(rig.Feet + new Vector3(along, 0f, 0.8f));

        rig.Cast(key);
        rig.Until(70);

        Assert.All(rig.Hits, hit => Assert.Equal(victim.ActorId, hit.Actor));
        return rig.Hits.Count > 0;
    }

    [Theory]
    [InlineData("skill.whirlwind")]
    [InlineData("skill.leap-slam")]
    [InlineData("skill.ground-slam")]
    [InlineData("skill.dash-strike")]
    [InlineData("skill.multishot")]
    [InlineData("skill.falling-star")]
    [InlineData("skill.frost-nova")]
    public void Blocks_Stay_Whole(string key)
    {
        using StrikeRig rig = new(A, B);
        Cube? cube = rig.Rig.Runtime.Map.TryAddCube(
            new Vector3(rig.Place(3f).X, rig.Feet.Y, rig.Eye.Z - 1.5f), isStatic: true, withPhysics: false);
        Assert.NotNull(cube);

        rig.Cast(key);
        rig.Until(70);

        Assert.True(rig.Rig.Runtime.Map.TryGetCellForCube(cube!, out _));
    }
}
