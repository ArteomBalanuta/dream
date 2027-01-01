using System.Globalization;
using Dream.Tests.Server.Persistence.Migrations;
using Microsoft.Data.Sqlite;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

// A database as lines of SQL: what made each table, index and trigger, then every row. The lines run again as a script.
internal static class SaveDump
{
    public static List<string> Lines(string databasePath)
    {
        using SqliteConnection connection = MigrationTestDatabase.OpenFile(databasePath);
        List<(string Type, string Name, string Sql)> made = [];
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = "SELECT type, name, sql FROM sqlite_master WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite_%' "
                + "ORDER BY CASE type WHEN 'table' THEN 0 WHEN 'index' THEN 1 ELSE 2 END, name";
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                made.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
            }
        }

        // One line each, so that a line ending of the checkout or the platform does not count.
        List<string> lines = [.. made.Where(m => m.Type != "trigger").Select(m => OneLine(m.Sql) + ";")];
        foreach ((string _, string table, string _) in made.Where(m => m.Type == "table"))
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\"";
            using SqliteDataReader reader = command.ExecuteReader();
            List<string> rows = [];
            while (reader.Read())
            {
                string columns = string.Join(",", Enumerable.Range(0, reader.FieldCount).Select(reader.GetName));
                string values = string.Join(",", Enumerable.Range(0, reader.FieldCount).Select(i => Literal(reader.GetValue(i))));
                rows.Add($"INSERT INTO {table} ({columns}) VALUES ({values});");
            }

            rows.Sort(StringComparer.Ordinal);
            lines.AddRange(rows);
        }

        // Triggers come last, so that running the script does not fire them.
        lines.AddRange(made.Where(m => m.Type == "trigger").Select(m => OneLine(m.Sql) + ";"));
        return lines;
    }

    private static string OneLine(string sql) =>
        string.Join(' ', sql.Split('\n').Select(part => part.Split("--")[0].Trim()).Where(part => part.Length > 0));

    private static string Literal(object value) => value switch
    {
        DBNull => "NULL",
        long whole => whole.ToString(CultureInfo.InvariantCulture),
        double real => real.ToString("R", CultureInfo.InvariantCulture),
        byte[] bytes => $"X'{Convert.ToHexString(bytes)}'",
        _ => $"'{Convert.ToString(value, CultureInfo.InvariantCulture)!.Replace("'", "''")}'"
    };
}
