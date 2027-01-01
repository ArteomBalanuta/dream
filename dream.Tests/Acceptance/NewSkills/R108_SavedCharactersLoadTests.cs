using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Saves;
using Dream.Simulation.Inventory;
using Dream.Tests.Server.Persistence.Migrations;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R108: characters saved today load and play on.
public sealed class R108_SavedCharactersLoadTests
{
    // What the saved file of BaseSave holds for its character.
    private static readonly string[] Expected =
    [
        "level 7", "position 44.5 1.5 44.5", "gold 250",
        "bag 0 potion.health 1", "bag 1 potion.health 1", "bag 2 tool.field-blade 1", "bag 4 tool.stone-maul 1",
        "bag 6 tool.survey-lantern 1", "bag 7 potion.health 1", "bag 22 consumable.weak-heal 1", "bag 24 potion.health 1",
        "bag 25 potion.mana 1", "bag 40 consumable.minor-heal 1",
        "worn 100 tool.builder-hammer 1", "worn 101 tool.torch 1", "worn 108 gear.iron-band 1",
        "bar 0 Item potion.mana", "bar 1 Skill skill.mend", "bar 2 None ", "bar 3 Skill skill.bolt",
        "bar 4 Skill skill.cleave", "bar 5 Item potion.health",
        "profile 40 40 40 40 7 0 250 250"
    ];

    [NewSkillsAcceptanceFact("R108")]
    public void ACharacterWrittenByTheBaseLoadsWithTheSameDataAndPlaysOn()
    {
        using MigrationTestDatabase database = BaseSave.Restore();

        // Twice: as the base wrote it, and as this build saved it again.
        for (int login = 1; login <= 2; login++)
        {
            Arena.Run("R108", arena =>
            {
                Fighter hero = arena.Join(BaseSave.Name);
                string[] loaded = Loaded(arena, hero);
                arena.Save();
                string[] saved = Facts.Rows(database, "profile",
                    "SELECT strength, agility, vitality, energy, level, experience, current_hp, max_hp FROM player_profiles;");

                string missing = Facts.Missing(Expected, [.. loaded, .. saved]);
                Assert.True(missing == "", $"R108: login {login} lost: {missing}; it has {string.Join(", ", loaded.Concat(saved))}");

                Vector3 aim = Vector3.UnitZ;
                hero.MustCast("skill.cleave", aim);
            }, database);
            SqlitePools.Release(database.Schema);
        }
    }

    [NewSkillsAcceptanceFact("R108")]
    public void ALostItemOrAResetLevelIsRefused()
    {
        string[] reset = [.. Expected.Select(line => line == "level 7" ? "level 1" : line)];
        string[] lost = [.. Expected.Where(line => !line.StartsWith("worn 108 ", StringComparison.Ordinal))];

        Assert.True(Facts.Missing(Expected, reset) != "", "R108: a character back at level 1 passed");
        Assert.True(Facts.Missing(Expected, lost) != "", "R108: a character without a worn ring passed");
    }

    private static string[] Loaded(Arena arena, Fighter hero)
    {
        PlayerInventorySnapshot? captured = arena.World.TryCaptureInventorySnapshot(hero.Session);
        Assert.True(captured != null, "R108: the saved character has no inventory");
        PlayerInventorySnapshot inventory = captured!.Value;
        Vector3 at = hero.Position;
        return
        [
            $"level {hero.Combatant.Level}",
            $"position {Facts.Number(at.X)} {Facts.Number(at.Y)} {Facts.Number(at.Z)}",
            $"gold {inventory.Gold}",
            .. inventory.Slots.Where(s => s.Item != null).Select(s => $"bag {s.SlotIndex} {s.Item!.Value.ItemKind} {s.Item.Value.StackCount}"),
            .. (inventory.Equipment ?? []).Append(inventory.EquippedSlot ?? default).Where(s => s.Item != null).DistinctBy(s => s.SlotIndex).Select(s => $"worn {s.SlotIndex} {s.Item!.Value.ItemKind} {s.Item.Value.StackCount}"),
            .. Facts.Bar(inventory.Quickbar ?? []),
        ];
    }
}
