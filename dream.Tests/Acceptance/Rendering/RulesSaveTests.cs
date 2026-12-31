using System.Globalization;
using Dream.Server;
using Dream.Server.Persistence;
using Dream.Server.Persistence.Migrations;
using Dream.Simulation.Persistence;
using Dream.Tests.Server.Persistence.Migrations;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

public sealed class RulesSaveTests
{
    // The number of schema migrations that shipped at 1fbfac0d: a save of that day has this version.
    private const int SchemaVersionBefore = 18;

    // Added to Fixtures/v4-with-data.sql, which saves a character without a position, vitals or anything worn.
    private const string OldSaveAdditions = """
        UPDATE player_profiles SET strength = 14, agility = 12, vitality = 16, energy = 11, level = 7,
            experience = 345, current_hp = 77, max_hp = 130 WHERE player_name = 'alice';
        INSERT INTO player_world_state (world_id, player_name, position_x, position_y, position_z,
            facing_x, facing_y, facing_z, current_hp, current_energy)
        VALUES (1, 'alice', 12.5, 1.5, 9.25, 0, 0, 1, 77, 8);
        INSERT INTO item_instances (world_id, item_instance_id, item_kind, display_name, visual_id, owner_player_name, state)
        VALUES (1, 60, 'tool.field-blade', 'Field Blade', 'tool.field-blade', 'alice', 'Inventory');
        INSERT INTO player_inventory_slots (world_id, player_name, slot_index, item_instance_id, updated_utc)
        VALUES (1, 'alice', 100, 60, '2026-01-01T00:00:00.000Z');
        """;

    // A character as the schema of 1fbfac0d stores it: rolled and worn items, a wallet, a quickbar and a quest.
    private const string SaveOfBefore = """
        INSERT INTO player_profiles (player_name, display_name, interaction_mode, strength, agility, vitality, energy,
            movement_speed, attack_speed, level, experience, current_hp, max_hp)
        VALUES ('carol', 'Carol', 'Combat', 21, 17, 19, 13, 6.5, 2.25, 12, 4567, 101, 145);
        INSERT INTO player_world_state (world_id, player_name, position_x, position_y, position_z,
            facing_x, facing_y, facing_z, current_hp, current_energy)
        VALUES (1, 'carol', 31.25, 2.5, 18.75, 1, 0, 0, 101, 9);
        INSERT INTO item_instances (world_id, item_instance_id, item_kind, display_name, visual_id, owner_player_name,
            state, stack_count, rolled_modifiers)
        VALUES (1, 501, 'gear.long-sword', 'Long Sword', 'held.weapon.sword', 'carol', 'Inventory', 1,
                '{"v":1,"r":"Rare","m":[["Strength","Flat",6],["AttackSpeed","Flat",1.75]]}'),
               (1, 502, 'gear.plate-cuirass', 'Plate Cuirass', 'worn.body.plate-cuirass', 'carol', 'Inventory', 1,
                '{"v":1,"r":"Uncommon","m":[["Armor","Flat",11]]}'),
               (1, 503, 'gear.ward-lantern', 'Ward Lantern', 'held.gear.ward-lantern', 'carol', 'Inventory', 1, NULL),
               (1, 504, 'consumable.weak-heal', 'Weak Healing Draught', 'consumable.potion.heal', 'carol', 'Inventory', 3, NULL);
        INSERT INTO player_inventory_slots (world_id, player_name, slot_index, item_instance_id, updated_utc)
        VALUES (1, 'carol', 100, 501, '2026-01-01T00:00:00.000Z'),
               (1, 'carol', 103, 502, '2026-01-01T00:00:00.000Z'),
               (1, 'carol', 101, 503, '2026-01-01T00:00:00.000Z'),
               (1, 'carol', 4, 504, '2026-01-01T00:00:00.000Z');
        INSERT INTO player_starter_grants (world_id, player_name, kit_version, updated_utc)
        VALUES (1, 'carol', 4, '2026-01-01T00:00:00.000Z');
        INSERT INTO player_wallets (world_id, player_name, gold, updated_utc)
        VALUES (1, 'carol', 250, '2026-01-01T00:00:00.000Z');
        INSERT INTO player_quickbar_slots (world_id, player_name, slot, kind, ref_key, updated_utc)
        VALUES (1, 'carol', 2, 2, 'consumable.weak-heal', '2026-01-01T00:00:00.000Z');
        INSERT INTO player_quests (world_id, player_name, quest_key, state, progress, updated_utc)
        VALUES (1, 'carol', 'recorded-quest', 1, '2', '2026-01-01T00:00:00.000Z');
        """;

    [AcceptanceFact("R004")]
    public void ACharacterSavedBeforeLoadsWithTheSameData()
    {
        List<string> problems = [];
        problems.AddRange(RulesMeasure.LineDifferences(OldCharacter, Load(4, FixtureRows() + OldSaveAdditions, "alice")));
        problems.AddRange(RulesMeasure.LineDifferences(SavedCharacter, Load(SchemaVersionBefore, SaveOfBefore, "carol")));
        RulesMeasure.AssertNone("R004", problems);
    }

    private static string FixtureRows() => File.ReadAllText(Path.Combine(
        Dream.Tests.Integration.RepoRoot.Find(), "dream.Tests", "Server", "Persistence", "Migrations", "Fixtures",
        "v4-with-data.sql"));

    // Builds a database of that schema version, fills it, opens it as the server does and reads the character back.
    private static List<string> Load(int version, string rows, string player)
    {
        using MigrationTestDatabase database = new();
        IReadOnlyList<ISchemaMigration> shipped = SchemaMigrations.LoadFromDirectory(MigrationTestDatabase.MigrationsDirectory);
        database.Schema.EnsureSchema(new SqliteSchemaMigrator([.. shipped.Take(version)]));
        SqlitePools.Release(database.DatabasePath);
        database.ExecuteScript(rows);
        SqlitePools.Release(database.DatabasePath);

        using ServerPersistenceBundle bundle = ServerBootstrap.CreatePersistenceBundle(
            database.DatabasePath, MigrationTestDatabase.InitScriptPath);
        return Dump(bundle, player);
    }

    private static List<string> Dump(ServerPersistenceBundle bundle, string player)
    {
        List<string> lines = [];
        void Line(FormattableString text) => lines.Add(text.ToString(CultureInfo.InvariantCulture));

        if (bundle.PlayerProfiles.TryGet(player) is { } profile)
        {
            PersistedCreatureStats s = profile.Stats;
            Line($"profile {profile.PlayerName} '{profile.DisplayName}' {profile.InteractionMode} level {s.Level} xp {s.Experience}");
            Line($"stats hp {s.CurrentHealth}/{s.MaxHealth} str {s.Strength} agi {s.Agility} vit {s.Vitality} ene {s.Energy} move {s.MovementSpeed} attack {s.AttackSpeed}");
        }

        if (bundle.World.TryGetPlayerWorldState(player) is { } state)
        {
            Line($"at {state.Position.X} {state.Position.Y} {state.Position.Z} facing {state.Facing.X} {state.Facing.Y} {state.Facing.Z} hp {state.CurrentHealth} energy {state.CurrentEnergy}");
        }

        PersistedPlayerInventory inventory = bundle.World.LoadPlayerInventory(player);
        foreach (PersistedInventorySlot slot in inventory.Slots)
        {
            Line($"slot {slot.SlotIndex} item {slot.ItemInstanceId}");
        }

        foreach (PersistedItemInstance item in inventory.Items)
        {
            string roll = item.Roll is null
                ? "unrolled"
                : $"{item.Roll.Rarity} " + string.Join(',', item.Roll.Modifiers.Select(m =>
                    string.Create(CultureInfo.InvariantCulture, $"{m.Stat} {m.Op} {m.Value}")));
            Line($"item {item.ItemInstanceId} {item.ItemKind} '{item.DisplayName}' {item.VisualId} {item.OwnerPlayerName} {item.State} x{item.StackCount} {roll}");
        }

        Line($"kit {inventory.StarterKitVersion?.ToString(CultureInfo.InvariantCulture) ?? "none"} gold {inventory.Gold}");
        foreach (PersistedQuickbarSlot slot in inventory.Quickbar ?? [])
        {
            Line($"quickbar {slot.Slot} {slot.Kind} {slot.Key}");
        }

        foreach (var quest in inventory.Quests ?? [])
        {
            Line($"quest {quest.QuestKey} {quest.State} '{quest.Progress}'");
        }

        return lines;
    }

    // What 1fbfac0d reads from the two saves. Its migrations move bag slot 1 to the grid anchor 2, refill the
    // energy of a save older than schema 13 and rename the visual ids of the item kinds it knows.
    private static readonly string[] OldCharacter =
    [
        "profile alice 'Alice' Building level 7 xp 345",
        "stats hp 77/130 str 14 agi 12 vit 16 ene 11 move 6 attack 2",
        "at 12.5 1.5 9.25 facing 0 0 1 hp 77 energy 1000000",
        "slot 0 item 40",
        "slot 2 item 41",
        "slot 100 item 60",
        "item 40 tool.pick 'Pick' pick alice Inventory x1 unrolled",
        "item 41 tool.torch 'Torch' held.tool.torch alice Inventory x1 unrolled",
        "item 60 tool.field-blade 'Field Blade' held.tool.blade alice Inventory x1 unrolled",
        "kit none gold 0",
    ];

    private static readonly string[] SavedCharacter =
    [
        "profile carol 'Carol' Combat level 12 xp 4567",
        "stats hp 101/145 str 21 agi 17 vit 19 ene 13 move 6.5 attack 2.25",
        "at 31.25 2.5 18.75 facing 1 0 0 hp 101 energy 9",
        "slot 4 item 504",
        "slot 100 item 501",
        "slot 101 item 503",
        "slot 103 item 502",
        "item 501 gear.long-sword 'Long Sword' held.weapon.sword carol Inventory x1 Rare Strength Flat 6,AttackSpeed Flat 1.75",
        "item 502 gear.plate-cuirass 'Plate Cuirass' worn.body.plate-cuirass carol Inventory x1 Uncommon Armor Flat 11",
        "item 503 gear.ward-lantern 'Ward Lantern' held.gear.ward-lantern carol Inventory x1 unrolled",
        "item 504 consumable.weak-heal 'Weak Healing Draught' consumable.potion.heal carol Inventory x3 unrolled",
        "kit 4 gold 250",
        "quickbar 2 2 consumable.weak-heal",
        "quest recorded-quest 1 '2'",
    ];
}
