using System.Globalization;
using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.World;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

public sealed class R135_CombatTimingIsUnchangedTests
{
    private static readonly PlayerSessionId Seat = new("timing-a");

    // Every value here is what the base 7257adee gives: skills.json, items.json and enemies.json as shipped, the
    // swing's own ticks, and what the authoritative runtime did. 64 ticks are one second.
    private static readonly string[] ContentAtTheBase =
    [
        "ticks per second = 64",
        "swing windup, active, recovery = 8, 6, 16",
        "skill.cleave cooldown ticks = 96",
        "skill.bolt cooldown ticks = 64",
        "skill.mend cooldown ticks = 320",
        "consumable.weak-heal cooldown ticks = 320",
        "consumable.minor-heal cooldown ticks = 320",
        "consumable.greater-heal cooldown ticks = 320",
        "consumable.minor-mana cooldown ticks = 320",
        "consumable.greater-mana cooldown ticks = 320",
        "potion.health cooldown ticks = 320",
        "potion.mana cooldown ticks = 320",
        "Wolf attack interval = 1.8",
        "DireWolf attack interval = 1.6",
        "AshenProwler attack interval = 1.5",
        "GraveHowler attack interval = 1.4",
        "RisenSkeleton attack interval = 1.45"
    ];

    private static readonly string[] RuntimeAtTheBase =
    [
        "attack: ticks to hit = 0",
        "attack: ticks until it may be used again = 31",
        "cleave: ticks to hit = 8",
        "cleave: ticks until it may be used again = 96",
        "bolt: ticks to hit = 0",
        "bolt: ticks until it may be used again = 64"
    ];

    [WorldLookFact("R135")]
    public void ShippedCooldownsSwingTimesAndAttackIntervalsEqualTheBase() => Same(ContentAtTheBase, Content());

    [WorldLookFact("R135")]
    public void TheAuthoritativeRuntimeHitsAndReadiesAgainAfterTheSameTicksAsTheBase() => Same(RuntimeAtTheBase, Runtime());

    // The measure is a list compared with a list: the pinned one passes, one changed, missing or new value does not.
    // A new skill, item or enemy is allowed, as only the pinned lines are asked for.
    [WorldLookFact("R135")]
    public void TheMeasureRefusesAChangedAndAMissingTime()
    {
        Assert.Empty(Differences(ContentAtTheBase, ContentAtTheBase));
        Assert.Empty(Differences(ContentAtTheBase, [.. ContentAtTheBase, "new.skill cooldown ticks = 10"]));
        Assert.Single(Differences(ContentAtTheBase, ContentAtTheBase.Select(v => v.Replace("= 96", "= 95")).ToArray()));
        Assert.Single(Differences(ContentAtTheBase, ContentAtTheBase.Skip(1).ToArray()));
    }

    private static void Same(string[] pinned, IReadOnlyList<string> measured)
    {
        List<string> differences = Differences(pinned, measured);
        Assert.True(differences.Count == 0, $"R135: looked for the combat times of the base, found {differences.Count} not met: {string.Join("; ", differences)}");
    }

    private static List<string> Differences(string[] pinned, IReadOnlyList<string> measured) =>
    [
        .. pinned.Except(measured).Select(want =>
        {
            string name = want[..(want.IndexOf(" = ", StringComparison.Ordinal) + 3)];
            return $"wanted {want}, measured {measured.FirstOrDefault(m => m.StartsWith(name, StringComparison.Ordinal)) ?? "nothing"}";
        })
    ];

    private static List<string> Content()
    {
        ContentCatalog catalog = ContentCatalog.Shipped;
        List<string> values =
        [
            $"ticks per second = {SimulationClock.AuthoritativeTicksPerSecond}",
            $"swing windup, active, recovery = {MeleeArcSwing.WindupTicks}, {MeleeArcSwing.ActiveTicks}, {MeleeArcSwing.RecoveryTicks}"
        ];
        values.AddRange(catalog.Skills.Select(skill => $"{skill.Key} cooldown ticks = {skill.CooldownTicks}"));
        values.AddRange(catalog.Items.Where(item => item.Use != null).Select(item => $"{item.Key} cooldown ticks = {item.Use!.CooldownTicks}"));
        values.AddRange(catalog.Enemies.Select(enemy =>
            string.Create(CultureInfo.InvariantCulture, $"{enemy.Key} attack interval = {enemy.AttackIntervalSeconds}")));
        return values;
    }

    private static List<string> Runtime() =>
    [
        .. Times("attack", target => new CombatUseIntent(target.EyePosition, target.Facing)),
        .. Times("cleave", _ => new SkillUseIntent("skill.cleave")),
        .. Times("bolt", _ => new SkillUseIntent("skill.bolt"))
    ];

    // One use on a dummy in front of a fresh character, then the same use again every tick until it is accepted.
    private static string[] Times(string name, Func<IAuthoritativePlayerTarget, IPlayerActionPayload> use)
    {
        SceneEventHub events = new();
        // Far from the spawns of the wolves, so that nothing else takes part.
        using WorldSessionRuntime runtime = new(WorldDefaults.StartupFloorSize, new Vector3(40f, 1.5f, 40f), events);
        runtime.AttachRemoteSession(Seat, "Alice");
        ulong now = 0;

        void Tick() => runtime.AdvanceAuthoritativeTick(++now, SimulationClock.FixedDeltaSeconds, default, PlayerSimulationTuning.AuthoritativeDefault);

        for (int i = 0; i < 10; i++)
        {
            Tick();
        }

        runtime.SetAuthoritativeInteractionMode(PlayerInteractionMode.Combat);
        Assert.True(runtime.TryGetSessionPlayerTarget(Seat, out IAuthoritativePlayerTarget? target), "R135: found no character for the seat");

        Vector3 facing = new(target!.Facing.X, 0f, target.Facing.Z);
        Vector3 position = target.EyePosition + (Vector3.Normalize(facing) * 1.2f) - new Vector3(0f, WolfDefinition.CombatAnchorHeight, 0f);
        EnemyCombatant combatant = new(() => position, events, actorId: 9100, maxHealth: 1_000_000, attackDamage: 1, attackIntervalSeconds: 1f);
        runtime.Enemies.Add(new EnemyActor(combatant, position, aggroRange: 0f, attackRange: 0f, moveSpeed: 0f, displayName: "Dummy", level: 1));

        ulong? hit = null;
        events.Subscribe<DamageAppliedEvent>(damage => hit ??= damage.Actor.Id == 9100 ? now : null);

        ulong sequence = 0;
        bool Use() => runtime.ProcessAuthoritativeAction(new PlayerActionMessage(Seat, ++sequence, use(target))).Accepted;

        ulong first = now;
        Assert.True(Use(), $"R135: {name} was refused on a fresh character");
        ulong? again = null;
        for (int i = 1; i <= 400 && again == null; i++)
        {
            Tick();
            if (Use())
            {
                again = now - first;
            }
        }

        return
        [
            $"{name}: ticks to hit = {(hit == null ? "no hit" : (hit.Value - first).ToString(CultureInfo.InvariantCulture))}",
            $"{name}: ticks until it may be used again = {again?.ToString(CultureInfo.InvariantCulture) ?? "over 400"}"
        ];
    }
}
