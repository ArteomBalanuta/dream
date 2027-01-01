using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Server;
using Dream.Server.Persistence;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.Players;
using Dream.Simulation.Rules;
using Dream.Simulation.Runtime;
using Dream.Tests.Server.Persistence.Migrations;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

public sealed class R136_DamageIsUnchangedTests
{
    // Every line is what the base 7257adee gives: skills.json, items.json and enemies.json as shipped, the formulas
    // that the migrations seed, and AuthoritativeCombatResolver.ResolveSeededAttack for 24 seeds.
    private static readonly string[] AtTheBase =
    [
        "skill.cleave damage percent, heal = 80, 0",
        "skill.bolt damage percent, heal = 120, 0",
        "skill.mend damage percent, heal = 0, 35",
        "tool.builder-hammer modifiers = Strength:Flat:2 AttackSpeed:Flat:0.25",
        "tool.field-blade modifiers = Strength:Flat:4 AttackSpeed:Flat:1.5",
        "tool.stone-maul modifiers = Strength:Flat:8 AttackSpeed:Flat:-0.75",
        "tool.survey-lantern modifiers = Strength:Flat:1 AttackSpeed:Flat:0.1",
        "gear.iron-blade rolls = Strength 4..5 AttackSpeed 1..1.5 | Strength 5..7 AttackSpeed 1.25..1.75 | Strength 7..9 AttackSpeed 1.5..2",
        "gear.ward-lantern rolls = Armor 1..2 | Armor 2..4 | Armor 4..6",
        "gear.leather-cap rolls = Armor 1..3 Vitality 0..1 | Armor 3..5 Vitality 1..2 | Armor 5..8 Vitality 2..4",
        "gear.leather-vest rolls = Armor 2..4 Vitality 1..2 | Armor 4..7 Vitality 2..4 | Armor 7..11 Vitality 4..6",
        "gear.iron-gauntlets rolls = Armor 1..2 AttackSpeed 0.1..0.25 | Armor 2..4 AttackSpeed 0.2..0.4 | Armor 4..6 AttackSpeed 0.35..0.6",
        "gear.iron-boots rolls = Armor 1..3 Vitality 0..1 | Armor 3..5 Vitality 1..2 | Armor 5..7 Vitality 2..3",
        "gear.plated-leggings rolls = Armor 2..3 Vitality 1..1 | Armor 3..6 Vitality 1..3 | Armor 6..9 Vitality 3..5",
        "gear.ward-pendant rolls = Vitality 1..2 | Vitality 2..4 | Vitality 4..6",
        "gear.iron-band rolls = Strength 1..1 | Strength 1..2 | Strength 2..3",
        "gear.travel-cloak rolls = Armor 1..2 Vitality 0..1 | Armor 2..3 Vitality 1..2 | Armor 3..5 Vitality 2..3",
        "gear.gossamer-wings rolls = AttackSpeed 0.1..0.2 | AttackSpeed 0.2..0.35 | AttackSpeed 0.35..0.5",
        "gear.ember-wisp rolls = Strength 1..1 | Strength 1..2 | Strength 2..4",
        "gear.hunting-spear rolls = Strength 5..6 AttackSpeed 0.5..0.9 | Strength 6..8 AttackSpeed 0.75..1.1 | Strength 8..10 AttackSpeed 1..1.4",
        "gear.iron-dagger rolls = Strength 2..3 AttackSpeed 1.5..2 Agility 0..1 | Strength 3..4 AttackSpeed 1.7..2.3 Agility 1..2 | Strength 3..5 AttackSpeed 1.9..2.6 Agility 1..3",
        "gear.short-sword rolls = Strength 3..4 AttackSpeed 1..1.5 | Strength 4..5 AttackSpeed 1.2..1.8 | Strength 5..7 AttackSpeed 1.4..2.1",
        "gear.long-sword rolls = Strength 5..7 AttackSpeed 0.75..1.25 | Strength 7..9 AttackSpeed 0.95..1.55 | Strength 9..12 AttackSpeed 1.15..1.85",
        "gear.greatsword rolls = Strength 8..11 AttackSpeed -0.5..0 | Strength 10..15 AttackSpeed -0.3..0.3 | Strength 14..19 AttackSpeed -0.1..0.6",
        "gear.hand-axe rolls = Strength 4..6 AttackSpeed 0.75..1.1 | Strength 5..8 AttackSpeed 0.95..1.4 | Strength 7..10 AttackSpeed 1.15..1.7",
        "gear.battle-axe rolls = Strength 7..10 AttackSpeed 0..0.5 | Strength 9..14 AttackSpeed 0.2..0.8 | Strength 12..17 AttackSpeed 0.4..1.1",
        "gear.flanged-mace rolls = Strength 5..7 AttackSpeed 0.5..0.9 Vitality 0..1 | Strength 7..9 AttackSpeed 0.7..1.2 Vitality 1..2 | Strength 9..12 AttackSpeed 0.9..1.5 Vitality 1..3",
        "gear.war-hammer rolls = Strength 8..11 AttackSpeed -0.25..0.25 | Strength 10..15 AttackSpeed -0.05..0.55 | Strength 14..19 AttackSpeed 0.15..0.85",
        "gear.short-bow rolls = Strength 2..3 Agility 2..4 AttackSpeed 1..1.5 | Strength 3..4 Agility 3..5 AttackSpeed 1.2..1.8 | Strength 3..5 Agility 3..7 AttackSpeed 1.4..2.1",
        "gear.long-bow rolls = Strength 3..5 Agility 4..7 AttackSpeed 0.5..1 | Strength 4..7 Agility 5..9 AttackSpeed 0.7..1.3 | Strength 5..9 Agility 7..12 AttackSpeed 0.9..1.6",
        "gear.ash-staff rolls = Strength 1..2 Energy 3..5 AttackSpeed 0.25..0.6 | Strength 2..3 Energy 4..7 AttackSpeed 0.45..0.9 | Strength 2..4 Energy 5..9 AttackSpeed 0.65..1.2",
        "gear.bone-staff rolls = Energy 5..8 Vitality 1..2 AttackSpeed 0..0.4 | Energy 7..11 Vitality 2..3 AttackSpeed 0.2..0.7 | Energy 9..14 Vitality 2..4 AttackSpeed 0.4..1",
        "gear.wooden-buckler rolls = Armor 2..4 Agility 0..1 | Armor 3..5 Agility 1..2 | Armor 3..7 Agility 1..3",
        "gear.kite-shield rolls = Armor 4..7 Vitality 0..2 | Armor 5..9 Vitality 1..3 | Armor 7..12 Vitality 1..4",
        "gear.tower-shield rolls = Armor 7..11 Strength 1..2 AttackSpeed -0.5..-0.25 | Armor 9..15 Strength 2..3 AttackSpeed -0.3..0.05 | Armor 12..19 Strength 2..4 AttackSpeed -0.1..0.35",
        "gear.iron-helm rolls = Armor 3..5 Vitality 1..2 | Armor 4..7 Vitality 2..3 | Armor 5..9 Vitality 2..4",
        "gear.greathelm rolls = Armor 5..8 Vitality 2..3 Strength 0..1 | Armor 7..11 Vitality 3..4 Strength 1..2 | Armor 9..14 Vitality 3..5 Strength 1..3",
        "gear.chain-hauberk rolls = Armor 4..7 Vitality 2..3 | Armor 5..9 Vitality 3..4 | Armor 7..12 Vitality 3..5",
        "gear.plate-cuirass rolls = Armor 7..11 Vitality 3..5 Strength 0..1 | Armor 9..15 Vitality 4..7 Strength 1..2 | Armor 12..19 Vitality 5..9 Strength 1..3",
        "gear.leather-gloves rolls = Armor 1..2 Agility 0..1 | Armor 2..3 Agility 1..2 | Armor 2..4 Agility 1..3",
        "gear.plate-gauntlets rolls = Armor 3..5 Strength 1..2 AttackSpeed 0.1..0.3 | Armor 4..7 Strength 2..3 AttackSpeed 0.3..0.6 | Armor 5..9 Strength 2..4 AttackSpeed 0.5..0.9",
        "gear.leather-boots rolls = Armor 1..2 Agility 0..1 | Armor 2..3 Agility 1..2 | Armor 2..4 Agility 1..3",
        "gear.plate-sabatons rolls = Armor 3..6 Vitality 1..3 | Armor 4..8 Vitality 2..4 | Armor 5..10 Vitality 2..5",
        "gear.leather-leggings rolls = Armor 1..3 Vitality 0..1 | Armor 2..4 Vitality 1..2 | Armor 2..5 Vitality 1..3",
        "gear.chain-chausses rolls = Armor 3..5 Vitality 1..2 | Armor 4..7 Vitality 2..3 | Armor 5..9 Vitality 2..4",
        "gear.plate-greaves rolls = Armor 5..8 Vitality 2..4 | Armor 7..11 Vitality 3..5 | Armor 9..14 Vitality 3..7",
        "gear.bone-amulet rolls = Energy 1..3 | Energy 2..4 | Energy 2..5",
        "gear.iron-torc rolls = Strength 1..2 Vitality 1..2 | Strength 2..3 Vitality 2..3 | Strength 2..4 Vitality 2..4",
        "gear.hollow-locket rolls = Agility 1..3 | Agility 2..4 | Agility 2..5",
        "gear.silver-ring rolls = Agility 1..2 | Agility 2..3 | Agility 2..4",
        "gear.bone-ring rolls = Energy 1..2 | Energy 2..3 | Energy 2..4",
        "gear.blood-ring rolls = Vitality 1..2 | Vitality 2..3 | Vitality 2..4",
        "gear.hooded-cloak rolls = Armor 1..3 Agility 0..1 | Armor 2..4 Agility 1..2 | Armor 2..5 Agility 1..3",
        "gear.grave-mantle rolls = Armor 3..5 Vitality 1..3 | Armor 4..7 Vitality 2..4 | Armor 5..9 Vitality 2..5",
        "gear.sorcerer-crown rolls = Armor 4..7 Energy 3..5 Vitality 1..2 | Armor 6..10 Energy 4..7 Vitality 2..3 | Armor 8..13 Energy 6..10 Vitality 2..4",
        "gear.sorcerer-regalia rolls = Armor 6..10 Energy 4..7 Vitality 3..5 | Armor 9..14 Energy 6..9 Vitality 4..7 | Armor 12..19 Energy 8..13 Vitality 5..9",
        "gear.sorcerer-gauntlets rolls = Armor 3..6 Energy 2..4 AttackSpeed 0.1..0.3 | Armor 5..8 Energy 3..6 AttackSpeed 0.3..0.6 | Armor 6..11 Energy 5..8 AttackSpeed 0.5..0.9",
        "gear.sorcerer-greaves rolls = Armor 5..9 Energy 3..5 Vitality 2..4 | Armor 7..12 Energy 4..7 Vitality 3..5 | Armor 10..16 Energy 6..10 Vitality 3..7",
        "gear.sorcerer-sabatons rolls = Armor 3..7 Energy 2..4 Agility 1..2 | Armor 5..9 Energy 3..6 Agility 1..3 | Armor 7..12 Energy 5..8 Agility 2..4",
        "gear.sorcerer-mantle rolls = Armor 3..6 Energy 3..5 Vitality 1..3 | Armor 5..8 Energy 4..7 Vitality 2..4 | Armor 6..11 Energy 6..10 Vitality 2..5",
        "Wolf attack damage, health = 12, 100",
        "DireWolf attack damage, health = 18, 200",
        "AshenProwler attack damage, health = 26, 400",
        "GraveHowler attack damage, health = 42, 700",
        "RisenSkeleton attack damage, health = 32, 520",
        "new character damage min, max, critical = 25, 50, 75",
        "new character critical chance = 0.15",
        "new character damage taken of 100 = 98",
        "new character seeded attacks = 42 48 27 38 75! 50 48 75! 29 42 40 75! 30 75! 34 43 40 75! 46 27 75! 34 26 46",
        "strong character damage min, max, critical = 125, 250, 375",
        "strong character critical chance = 0.15",
        "strong character damage taken of 100 = 93",
        "strong character seeded attacks = 240 242 143 192 375! 162 218 375! 227 206 132 375! 198 375! 138 209 156 375! 226 247 375! 212 226 146"
    ];

    [WorldLookFact("R136")]
    public void DamageFromShippedContentAndTheAuthoritativeResolverEqualsTheBase()
    {
        List<string> differences = Differences(AtTheBase, Measure());

        Assert.True(differences.Count == 0, $"R136: looked for the damage values of the base, found {differences.Count} not met: {string.Join("; ", differences)}");
    }

    // A new skill, item or enemy is allowed, as only the pinned lines are asked for; a changed or missing one is not.
    [WorldLookFact("R136")]
    public void TheMeasureRefusesAChangedAndAMissingDamage()
    {
        Assert.Empty(Differences(AtTheBase, AtTheBase));
        Assert.Empty(Differences(AtTheBase, [.. AtTheBase, "new.skill damage percent, heal = 10, 0"]));
        string[] oneMore = [.. AtTheBase];
        oneMore[0] += "1";
        Assert.Single(Differences(AtTheBase, oneMore));
        Assert.Single(Differences(AtTheBase, AtTheBase.Skip(1).ToArray()));
    }

    private static List<string> Differences(string[] pinned, IReadOnlyList<string> measured) =>
    [
        .. pinned.Except(measured).Select(want =>
        {
            string name = want[..(want.IndexOf(" = ", StringComparison.Ordinal) + 3)];
            return $"wanted {want}, measured {measured.FirstOrDefault(m => m.StartsWith(name, StringComparison.Ordinal)) ?? "nothing"}";
        })
    ];

    internal static List<string> Measure()
    {
        using MigrationTestDatabase db = new();
        CombatFormulaService formulas;
        using (ServerBootstrap.CreatePersistenceBundle(db.DatabasePath, MigrationTestDatabase.InitScriptPath, start: new ServerStartOptions(null)))
        {
            formulas = CombatFormulaService.Create(new SqliteCombatFormulaRepository(db.Schema));
        }

        SqlitePools.Release(db.DatabasePath);

        ContentCatalog catalog = ContentCatalog.Shipped;
        List<string> values = [];
        values.AddRange(catalog.Skills.Select(s => $"{s.Key} damage percent, heal = {s.DamagePercent}, {s.HealAmount}"));
        values.AddRange(catalog.Items.Where(i => i.Modifiers.Count > 0).Select(i =>
            FormattableString.Invariant($"{i.Key} modifiers = {string.Join(" ", i.Modifiers.Select(m => FormattableString.Invariant($"{m.Stat}:{m.Op}:{m.Value}")))}")));
        foreach (ItemDefinition item in catalog.Items.Where(i => i.Rolls != null && i.Rolls.Common.Count > 0))
        {
            string Tier(IReadOnlyList<ItemRollRange> ranges) =>
                string.Join(" ", ranges.Select(r => FormattableString.Invariant($"{r.Stat} {r.Min}..{r.Max}")));
            values.Add($"{item.Key} rolls = {Tier(item.Rolls!.Common)} | {Tier(item.Rolls.Uncommon)} | {Tier(item.Rolls.Rare)}");
        }

        foreach (EnemyTemplate template in catalog.Enemies)
        {
            EnemyActor enemy = EnemyFactory.Spawn(template, Vector3.Zero, 9000, new SceneEventHub(), formulas);
            values.Add($"{template.Key} attack damage, health = {enemy.Combatant.AttackDamage}, {enemy.Combatant.Health.MaxHealth}");
        }

        foreach ((string name, int strength, int vitality, int agility) in new[] { ("new character", 10, 10, 10), ("strong character", 60, 40, 30) })
        {
            PlayerCombatant combatant = new(() => Vector3.Zero, combatFormulaService: formulas);
            PlayerCombatStats stats = new() { Strength = strength, Vitality = vitality, Agility = agility };
            combatant.ApplyBaseStats(stats);
            values.Add($"{name} damage min, max, critical = {combatant.DerivedStats.MinDamage}, {combatant.DerivedStats.MaxDamage}, {combatant.DerivedStats.CriticalDamage}");
            values.Add(FormattableString.Invariant($"{name} critical chance = {combatant.DerivedStats.CriticalChance}"));
            values.Add($"{name} damage taken of 100 = {combatant.MitigateDamage(100)}");

            List<string> rolls = [];
            for (int seed = 1; seed <= 24; seed++)
            {
                PlayerActionMessage message = new(new PlayerSessionId("damage-a"), (ulong)seed, new CombatUseIntent(Vector3.Zero, Vector3.UnitZ));
                PlayerAttackResolution attack = AuthoritativeCombatResolver.ResolveSeededAttack(
                    simulationSeed: 12345, combatant, message, tick: 1000 + (ulong)seed, targetSeed: 9000);
                rolls.Add($"{attack.Damage}{(attack.IsCritical ? "!" : string.Empty)}");
            }

            values.Add($"{name} seeded attacks = {string.Join(" ", rolls)}");
        }

        return values;
    }
}
