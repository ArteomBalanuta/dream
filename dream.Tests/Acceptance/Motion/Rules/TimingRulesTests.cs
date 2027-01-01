using OpenTK.Mathematics;
using Xunit;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using Dream.Tests.Simulation.Runtime;

namespace Dream.Tests.Acceptance.Motion.Rules;

/// <summary>
/// R005: combat timing stays as it is. Attack intervals, cooldowns and the ticks at which casts and hits take effect
/// equal those of commit <c>1fbfac0d</c>. A red case names the item, skill or enemy and both values.
/// </summary>
public sealed class TimingRulesTests
{
    private const int TimeLimit = 60_000;
    private static readonly PlayerSessionId Session = new("rules-timing");

    // Seconds between two attacks of a new character holding each item that goes into the main hand.
    private static readonly Dictionary<string, float> Intervals = new()
    {
        ["tool.builder-hammer"] = 0.42553192f,
        ["tool.field-blade"] = 0.2777778f,
        ["tool.stone-maul"] = 0.7407407f,
        ["tool.survey-lantern"] = 0.4545455f,
        ["tool.torch"] = 0.4761905f,
        ["gear.iron-blade"] = 0.4761905f,
        ["gear.hunting-spear"] = 0.4761905f,
        ["gear.iron-dagger"] = 0.4761905f,
        ["gear.short-sword"] = 0.4761905f,
        ["gear.long-sword"] = 0.4761905f,
        ["gear.greatsword"] = 0.4761905f,
        ["gear.hand-axe"] = 0.4761905f,
        ["gear.battle-axe"] = 0.4761905f,
        ["gear.flanged-mace"] = 0.4761905f,
        ["gear.war-hammer"] = 0.4761905f,
        ["gear.short-bow"] = 0.4761905f,
        ["gear.long-bow"] = 0.4761905f,
        ["gear.ash-staff"] = 0.4761905f,
        ["gear.bone-staff"] = 0.4761905f,
    };

    private static readonly Dictionary<string, int> ItemCooldowns = new()
    {
        ["consumable.weak-heal"] = 320,
        ["consumable.minor-heal"] = 320,
        ["consumable.greater-heal"] = 320,
        ["consumable.minor-mana"] = 320,
        ["consumable.greater-mana"] = 320,
        ["potion.health"] = 320,
        ["potion.mana"] = 320,
    };

    private static readonly Dictionary<string, float> EnemyIntervals = new()
    {
        ["Wolf"] = 1.8f,
        ["DireWolf"] = 1.6f,
        ["AshenProwler"] = 1.5f,
        ["GraveHowler"] = 1.4f,
        ["RisenSkeleton"] = 1.45f,
    };

    [AcceptanceFact("R005")]
    public void R005_EveryWeaponAttacksAtTheSameInterval()
    {
        Dictionary<string, float> shipped = ContentCatalog.Shipped.Items
            .Where(item => (item.EquipSlotMask & (1 << (int)EquipmentSlot.MainHand)) != 0)
            .ToDictionary(item => item.Key, item =>
            {
                EquipmentLoadout loadout = new();
                loadout.Set(EquipmentSlot.MainHand, item.Modifiers);
                PlayerCombatant combatant = new(() => Vector3.Zero);
                combatant.ApplyEquipment(loadout);
                return combatant.DerivedStats.AttackIntervalSeconds;
            });

        AssertSame(Intervals, shipped);
    }

    [AcceptanceFact("R005")]
    public void R005_SkillsAndItemsCoolDownForAsLong()
    {
        // The skills of that commit; those added since have no earlier timing to keep.
        Dictionary<string, int> skills = new() { ["skill.cleave"] = 96, ["skill.bolt"] = 64, ["skill.mend"] = 320 };
        AssertSame(
            skills,
            ContentCatalog.Shipped.Skills.Where(skill => skills.ContainsKey(skill.Key)).ToDictionary(skill => skill.Key, skill => skill.CooldownTicks));
        AssertSame(
            ItemCooldowns,
            ContentCatalog.Shipped.Items.Where(item => item.Use != null).ToDictionary(item => item.Key, item => item.Use!.CooldownTicks));
    }

    [AcceptanceFact("R005")]
    public void R005_EnemiesAttackAtTheSameInterval() =>
        AssertSame(EnemyIntervals, ContentCatalog.Shipped.Enemies.ToDictionary(enemy => enemy.Key, enemy => enemy.AttackIntervalSeconds ?? 0f));

    [AcceptanceFact("R005")]
    public void R005_TheTicksOfASecondAndOfASwingAreTheSame()
    {
        Assert.Equal(64, SimulationClock.AuthoritativeTicksPerSecond);
        Assert.Equal((8, 6, 16), (MeleeArcSwing.WindupTicks, MeleeArcSwing.ActiveTicks, MeleeArcSwing.RecoveryTicks));
    }

    // The window is ticks 8 to 13 after the cast: who is already there is hit at 8, who arrives for 13 still is,
    // who arrives for 14 no longer is.
    [AcceptanceTheory("R005", Timeout = TimeLimit)]
    [InlineData(1, 8)]
    [InlineData(13, 13)]
    [InlineData(14, null)]
    public Task R005_CleaveHitsOnTheSameTicks(int arrivesAt, int? hitAt) => Task.Run(() =>
    {
        using Rig rig = new();
        EnemyActor enemy = rig.AddEnemy(30f);
        ulong cast = rig.Now;
        rig.Accept(new SkillUseIntent("skill.cleave"));

        rig.Tick(arrivesAt - 1);
        rig.Move(enemy, 1.5f);
        rig.Tick(30);

        Assert.Equal(hitAt is { } tick ? [cast + (ulong)tick] : Array.Empty<ulong>(), rig.Hits);
    });

    [AcceptanceFact("R005", Timeout = TimeLimit)]
    public Task R005_BoltAndABasicAttackHitOnTheTickTheyAreUsed() => Task.Run(() =>
    {
        using Rig rig = new();
        rig.AddEnemy(1.5f);

        rig.Accept(new SkillUseIntent("skill.bolt"));
        Assert.Equal([rig.Now], rig.Hits);

        rig.Accept(new CombatUseIntent(rig.Player.EyePosition, rig.Player.Facing));
        Assert.Equal([rig.Now, rig.Now], rig.Hits);
    });

    [AcceptanceFact("R005", Timeout = TimeLimit)]
    public Task R005_MendHealsOnTheTickItIsCast() => Task.Run(() =>
    {
        using Rig rig = new();
        rig.Player.Combatant.Health.SetAuthoritativeState(10, rig.Player.Combatant.Health.MaxHealth);

        rig.Accept(new SkillUseIntent("skill.mend"));

        Assert.Equal(45, rig.Player.Combatant.Health.CurrentHealth);
    });

    [AcceptanceTheory("R005", Timeout = TimeLimit)]
    [InlineData("skill.cleave", 96)]
    [InlineData("skill.bolt", 64)]
    [InlineData("skill.mend", 320)]
    public Task R005_ASkillIsReadyAgainOnTheSameTick(string skill, int cooldown) => Task.Run(() =>
    {
        using Rig rig = new();
        rig.Player.Combatant.Health.SetAuthoritativeState(10, rig.Player.Combatant.Health.MaxHealth);
        rig.Accept(new SkillUseIntent(skill));
        rig.Player.Combatant.Health.SetAuthoritativeState(10, rig.Player.Combatant.Health.MaxHealth);

        rig.Tick(cooldown - 1);
        Assert.False(rig.Use(new SkillUseIntent(skill)).Accepted, $"{skill} was ready after {cooldown - 1} ticks");

        rig.Tick(1);
        rig.Accept(new SkillUseIntent(skill));
    });

    private static void AssertSame<T>(IReadOnlyDictionary<string, T> expected, IReadOnlyDictionary<string, T> actual)
    {
        Assert.NotEmpty(actual);
        Assert.Equal(
            expected.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"),
            actual.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}"));
    }

    // One player in a runtime far from every spawned enemy, in Combat mode.
    private sealed class Rig : IDisposable
    {
        private readonly WorldSessionRuntime _runtime;
        private ulong _sequence;
        public ulong Now;

        public Rig()
        {
            SceneEventHub events = new();
            _runtime = new WorldSessionRuntime(WorldDefaults.StartupFloorSize, WaveIRuntimeKit.FarStart, events);
            _runtime.AttachRemoteSession(Session, "Rules");
            WaveIRuntimeKit.Tick(_runtime, ref Now, 10);
            Player = WaveIRuntimeKit.Target(_runtime, Session.Value);
            WaveIRuntimeKit.EnterCombat(_runtime, Session);
            events.Subscribe<DamageAppliedEvent>(_ => Hits.Add(Now));
            Events = events;
        }

        private SceneEventHub Events { get; }

        public IAuthoritativePlayerTarget Player { get; }

        // The tick of each damage dealt.
        public List<ulong> Hits { get; } = [];

        public EnemyActor AddEnemy(float ahead)
        {
            Vector3 position = Ahead(ahead);
            EnemyCombatant combatant = new(() => position, Events, actorId: 9100, maxHealth: 1_000_000, attackDamage: 1, attackIntervalSeconds: 1f);
            EnemyActor enemy = new(combatant, position, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Wolf", level: 1);
            _runtime.Enemies.Add(enemy);
            return enemy;
        }

        public void Move(EnemyActor enemy, float ahead) => enemy.SetPosition(Ahead(ahead));

        public AuthoritativeActionResult Use(IPlayerActionPayload payload) =>
            _runtime.ProcessAuthoritativeAction(new PlayerActionMessage(Session, ++_sequence, payload));

        public void Accept(IPlayerActionPayload payload)
        {
            AuthoritativeActionResult result = Use(payload);
            Assert.True(result.Accepted, $"{payload}: {result.Rejection}");
        }

        public void Tick(int count) => WaveIRuntimeKit.Tick(_runtime, ref Now, count);

        public void Dispose() => _runtime.Dispose();

        private Vector3 Ahead(float distance)
        {
            Vector3 facing = new(Player.Facing.X, 0f, Player.Facing.Z);
            return Player.EyePosition + (facing.Normalized() * distance) - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f);
        }
    }
}
