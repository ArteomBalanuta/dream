using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Rules;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Dream.Simulation.World.Geometry;

namespace Dream.Tests.Simulation.Combat;

// The hits of one strike area, at the resolver with no runtime.
public sealed class ResolveStrikeTests
{
    private static readonly PlayerSessionId Caster = new("strike-caster");
    private static readonly Vector3 Middle = new(5.5f, 1.5f, 8.5f);

    private sealed class Host : IAuthoritativeCombatHost
    {
        public PlayerCombatant Attacker { get; set; } = null!;

        public int Percent { get; set; } = 100;

        public bool PvpEnabled { get; set; }

        public List<CombatTargetCandidate> Players { get; } = [];

        public Dictionary<int, PlayerCombatant> Victims { get; } = [];

        public bool TryGetSessionCombatant(PlayerSessionId sessionId, out PlayerCombatant? combatant)
        {
            combatant = Attacker;
            return true;
        }

        public void PersistPlayerProgression(PlayerSessionId sessionId, PlayerCombatant combatant) { }

        public void DeletePersistedEnemy(int enemyId) { }

        public void GrantLoot(PlayerSessionId killer, string enemyKind, int enemyActorId, ulong tick, Vector3 deathPosition) { }

        public WorldObjectRecord RepairCubeRecord(WorldObjectRecord record) => record;

        public void UpdatePersistedCubeHealth(WorldObjectRecord record) { }

        public void DeletePersistedPlacedCube(int cubeId) { }

        public void PersistFracturePieces(WorldObjectRecord record, GeometryCellKey cell) { }

        public void PersistTerrainCellRemoved(WorldObjectRecord record, GeometryCellKey cell) { }

        public CombatTargetPolicy TargetPolicy => new(PvpEnabled);

        public void FillPvpTargets(PlayerSessionId attacker, List<CombatTargetCandidate> into) => into.AddRange(Players);

        public PlayerCombatant? ResolvePvpVictim(int actorId) => Victims.GetValueOrDefault(actorId);

        public int DamageDealtPercent(PlayerSessionId attacker, ulong tick) => Percent;
    }

    private sealed class Rig
    {
        public Rig()
        {
            Resolver = new AuthoritativeCombatResolver(
                77UL, () => Map, Enemies, new WorldObjectRegistry(), Events, CombatFormulaService.Default, Host);
            Host.Attacker = new PlayerCombatant(() => Vector3.Zero, Events, actorId: 1);
            Events.Subscribe<DamageAppliedEvent>(damage => Damage.Add(damage));
        }

        public Map Map { get; } = new(physics: null, generateStartupTerrain: false, width: 12, height: 8, depth: 12, headless: true);

        public EnemyRegistry Enemies { get; } = new();

        public SceneEventHub Events { get; } = new();

        public Host Host { get; } = new();

        public AuthoritativeCombatResolver Resolver { get; }

        public List<DamageAppliedEvent> Damage { get; } = [];

        public int[] Hit => [.. Damage.Select(damage => damage.Actor.Id)];

        public EnemyActor AddEnemy(int id, Vector3 anchorOffset, int health = 1_000_000)
        {
            Vector3 position = Middle + anchorOffset - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f);
            EnemyCombatant combatant = new(() => position, Events, actorId: id, maxHealth: health, attackDamage: 1, attackIntervalSeconds: 1f);
            EnemyActor enemy = new(combatant, position, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1);
            Enemies.Add(enemy);
            return enemy;
        }

        // Another player standing at the offset from the middle.
        public PlayerCombatant AddPlayer(int id, Vector3 offset)
        {
            Vector3 anchor = Middle + offset;
            PlayerCombatant victim = new(() => anchor, Events, actorId: id);
            Host.Victims[id] = victim;
            Host.Players.Add(new CombatTargetCandidate(victim.Actor, anchor, Priority: 20));
            return victim;
        }

        public int Strike(in StrikeShape shape, HashSet<long> hitSet, int maxNew = int.MaxValue, int skillPercent = 100)
        {
            SkillDefinition skill = Skill with { DamagePercent = skillPercent };
            PlayerActionMessage message = new(Caster, 1, new SkillUseIntent(skill.Key));
            return Resolver.ResolveStrike(message, skill, shape, shape.Centre, Host.Attacker, 10, hitSet, maxNew);
        }
    }

    private static SkillDefinition Skill => ContentCatalog.Shipped.TryGetSkill("skill.leap-slam", out SkillDefinition? skill)
        ? skill!
        : throw new InvalidOperationException("skill.leap-slam");

    private static StrikeShape Ball(float radius = 2.5f)
        => new(StrikeArea.Ball, Middle, Vector3.Zero, 0f, radius, 0f, 0f, 0f);

    // West from the middle, 4 m long and 2 m wide.
    private static StrikeShape Lane()
        => new(StrikeArea.Lane, Middle, -Vector3.UnitX, -1f, 4f, 1f, 1.5f, 0f);

    [Fact]
    public void Order_Cap_And_Hit_Set()
    {
        Rig rig = new();
        rig.Host.PvpEnabled = true;
        rig.AddEnemy(103, new Vector3(-2f, 0f, 0f));
        // Dies at once, and leaves the registry while the others still wait for their hit.
        rig.AddEnemy(102, new Vector3(-1.5f, 0f, 0f), health: 1);
        rig.AddEnemy(101, new Vector3(-1f, 0f, 0f));
        rig.AddEnemy(100, new Vector3(-2f, 0f, 0f));
        rig.AddEnemy(104, new Vector3(-3f, 0f, 0f));
        // A player who shares an actor id with an enemy.
        rig.AddPlayer(101, new Vector3(0f, 0f, 1f));
        HashSet<long> hitSet = [];

        Assert.Equal(2, rig.Strike(Ball(), hitSet, maxNew: 2));
        Assert.Equal([101, 102], rig.Hit);

        // The rest, nearest first with the actor id breaking a tie; enemies before players.
        Assert.Equal(3, rig.Strike(Ball(), hitSet));
        Assert.Equal([101, 102, 100, 103, 101], rig.Hit);
        Assert.Equal(5, hitSet.Count);

        Assert.Equal(0, rig.Strike(Ball(), hitSet));
        Assert.Equal(0, rig.Strike(Ball(5f), [], maxNew: 0));
        Assert.Equal(5, rig.Damage.Count);
    }

    [Fact]
    public void Players_Need_The_Host_To_Allow_Them()
    {
        Rig rig = new();
        rig.AddPlayer(7, new Vector3(-1f, 0f, 0f));

        Assert.Equal(0, rig.Strike(Ball(), []));

        rig.Host.PvpEnabled = true;
        Assert.Equal(1, rig.Strike(Ball(), []));
        Assert.Equal([7], rig.Hit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Walls_Shield_Enemies_And_Players(bool lane)
    {
        Rig rig = new();
        rig.Host.PvpEnabled = true;
        Assert.NotNull(rig.Map.TryAddCube(new Vector3(4.5f, Middle.Y, 8.5f), isStatic: true, withPhysics: false));
        rig.AddEnemy(100, new Vector3(-2.5f, 0f, 0f));
        rig.AddPlayer(7, new Vector3(-3f, 0f, 0f));
        rig.AddEnemy(101, new Vector3(0.5f, 0f, 0f));

        Assert.Equal(1, rig.Strike(lane ? Lane() : Ball(4f), []));

        Assert.Equal([101], rig.Hit);
    }

    [Fact]
    public void The_Hosts_Percent_Comes_Last()
    {
        int Dealt(int skillPercent, int hostPercent, bool player)
        {
            Rig rig = new();
            rig.Host.PvpEnabled = true;
            rig.Host.Percent = hostPercent;
            if (player)
            {
                rig.AddPlayer(7, new Vector3(-1f, 0f, 0f));
            }
            else
            {
                rig.AddEnemy(100, new Vector3(-1f, 0f, 0f));
            }

            Assert.Equal(1, rig.Strike(Ball(), [], skillPercent: skillPercent));
            return rig.Damage[0].Amount;
        }

        foreach (bool player in new[] { false, true })
        {
            // A player's armour comes off after both, so only the order of the enemy's is exact.
            int plain = Dealt(110, 100, player);
            Assert.True(Dealt(110, 125, player) > plain);
            if (!player)
            {
                Assert.Equal(plain * 125 / 100, Dealt(110, 125, player));
            }
        }
    }

    // The host's percent counts for the primary attack as for skills.
    [Fact]
    public void The_Hosts_Percent_Counts_For_Attacks_Too()
    {
        int Dealt(int hostPercent)
        {
            Rig rig = new();
            rig.Host.Percent = hostPercent;
            rig.AddEnemy(100, new Vector3(-1f, 0f, 0f));
            PlayerActionMessage message = new(Caster, 1, new CombatUseIntent(Middle, -Vector3.UnitX));
            AuthoritativeActionResult result = rig.Resolver.ProcessCombatUse(
                message, new CombatUseIntent(Middle, -Vector3.UnitX), PlayerInteractionMode.Combat, rig.Host.Attacker, 10);
            return Assert.IsType<CombatResolutionResult>(result.Payload).DamageApplied;
        }

        Assert.Equal(Dealt(100) * 200 / 100, Dealt(200));
    }
}
