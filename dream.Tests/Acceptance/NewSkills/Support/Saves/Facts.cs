using System.Globalization;
using Dream.Simulation.Inventory;
using Dream.Tests.Server.Persistence.Migrations;

namespace Dream.Tests.Acceptance.NewSkills.Support.Saves;

// What was saved, as lines of text, so that one comparison serves bars, characters and worlds.
internal static class Facts
{
    // The expected lines that are not there, empty when all are. Every line names its place, so a swap misses two.
    public static string Missing(IEnumerable<string> expected, IEnumerable<string> actual) =>
        string.Join("; ", expected.Except(actual));

    public static string[] Bar(IEnumerable<QuickbarSlotSnapshot> bar) =>
        [.. bar.Select(entry => $"bar {entry.Slot} {entry.Kind} {entry.Key}")];

    public static string Number(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    // Every row of a query, one line each.
    public static string[] Rows(MigrationTestDatabase database, string label, string sql)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        List<string> rows = [];
        while (reader.Read())
        {
            object[] values = new object[reader.FieldCount];
            reader.GetValues(values);
            rows.Add($"{label} {string.Join(' ', values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)))}");
        }

        return [.. rows];
    }
}
