using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Saves;
using Dream.Simulation.Inventory;
using Dream.Tests.Server.Persistence.Migrations;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R096: the stored quickbar of an existing character stays as it is.
public sealed class R096_StoredQuickbarStaysAsItIsTests
{
    // Not the default bar, and not the one the character was saved with: every kind of entry, out of the usual order.
    private const string WriteBar = """
        UPDATE player_quickbar_slots SET kind = 1, ref_key = 'skill.bolt' WHERE slot = 0;
        UPDATE player_quickbar_slots SET kind = 2, ref_key = 'potion.mana' WHERE slot = 1;
        UPDATE player_quickbar_slots SET kind = 1, ref_key = 'skill.cleave' WHERE slot = 2;
        UPDATE player_quickbar_slots SET kind = 0, ref_key = '' WHERE slot = 3;
        UPDATE player_quickbar_slots SET kind = 2, ref_key = 'potion.health' WHERE slot = 4;
        UPDATE player_quickbar_slots SET kind = 1, ref_key = 'skill.mend' WHERE slot = 5;
        """;

    private const string StoredRows = "SELECT slot, kind, ref_key FROM player_quickbar_slots ORDER BY slot;";

    private static readonly string[] Expected =
    [
        "bar 0 Skill skill.bolt", "bar 1 Item potion.mana", "bar 2 Skill skill.cleave",
        "bar 3 None ", "bar 4 Item potion.health", "bar 5 Skill skill.mend"
    ];

    [NewSkillsAcceptanceFact("R096")]
    public void ABarStoredByTheBaseLoadsAsItWasAndStaysStored()
    {
        using MigrationTestDatabase database = BaseSave.Restore();
        database.ExecuteScript(WriteBar);
        string[] stored = Facts.Rows(database, "row", StoredRows);
        Assert.True(stored.Length == Expected.Length, $"R096: {stored.Length} rows of the bar were written, not {Expected.Length}");

        // Twice, the second time from what the first server saved.
        for (int login = 1; login <= 2; login++)
        {
            Arena.Run("R096", arena =>
            {
                Fighter hero = arena.Join(BaseSave.Name);
                IReadOnlyList<QuickbarSlotSnapshot>? bar = arena.World.TryCaptureInventorySnapshot(hero.Session)?.Quickbar;
                Assert.True(bar != null, $"R096: login {login} has no stored bar");
                string missing = Facts.Missing(Expected, Facts.Bar(bar!));
                Assert.True(missing == "", $"R096: login {login} lost of the stored bar: {missing}; it has {string.Join(", ", Facts.Bar(bar!))}");
                arena.Save();
            }, database);
            SqlitePools.Release(database.Schema);

            string changed = Facts.Missing(stored, Facts.Rows(database, "row", StoredRows));
            Assert.True(changed == "", $"R096: after login {login} these stored rows are gone: {changed}");
        }
    }

    [NewSkillsAcceptanceFact("R096")]
    public void SwappedEntriesAreRefused()
    {
        string[] swapped =
        [
            "bar 0 Item potion.mana", "bar 1 Skill skill.bolt", "bar 2 Skill skill.cleave",
            "bar 3 None ", "bar 4 Item potion.health", "bar 5 Skill skill.mend"
        ];

        Assert.True(Facts.Missing(Expected, swapped) != "", "R096: a bar with two entries swapped passed");
    }
}
