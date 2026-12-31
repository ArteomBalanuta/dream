using System.Text;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>
/// "Looks as today": a picture is reduced to the mean red, green and blue of 32 x 24 tiles and compared with the
/// means recorded from <c>1fbfac0d</c>.
/// </summary>
internal static class RestTiles
{
    public const int Columns = 32;

    public const int Rows = 24;

    /// <summary>
    /// How far a tile mean may move, in 8-bit steps of one channel. Chosen: below what an eye sees side by side,
    /// above rounding.
    /// </summary>
    public const int Limit = 2;

    private const int Bytes = Columns * Rows * 3;

    private const int Listed = 20;

    /// <summary>The rounded means of an 8-bit RGB picture whose first row is its top one, tile by tile.</summary>
    public static byte[] Means(byte[] rgb, int width, int height)
    {
        Assert.Equal(width * height * 3, rgb.Length);
        var means = new byte[Bytes];
        for (int row = 0; row < Rows; row++)
        {
            int top = row * height / Rows;
            int bottom = (row + 1) * height / Rows;
            for (int column = 0; column < Columns; column++)
            {
                int left = column * width / Columns;
                int right = (column + 1) * width / Columns;
                for (int channel = 0; channel < 3; channel++)
                {
                    long sum = 0;
                    for (int y = top; y < bottom; y++)
                    {
                        for (int x = left; x < right; x++)
                        {
                            sum += rgb[((y * width + x) * 3) + channel];
                        }
                    }

                    int count = (bottom - top) * (right - left);
                    means[(((row * Columns) + column) * 3) + channel] = (byte)((sum + (count / 2)) / count);
                }
            }
        }

        return means;
    }

    /// <summary>One line for every tile that moved by more than <see cref="Limit"/> in some channel.</summary>
    public static List<string> Differences(byte[] recorded, byte[] measured)
    {
        var lines = new List<string>();
        for (int i = 0; i < Bytes; i += 3)
        {
            bool moved = false;
            for (int channel = 0; channel < 3; channel++)
            {
                moved |= Math.Abs(recorded[i + channel] - measured[i + channel]) > Limit;
            }

            if (moved)
            {
                lines.Add(
                    $"tile {i / 3 % Columns},{i / 3 / Columns}: {recorded[i]} {recorded[i + 1]} {recorded[i + 2]} recorded, " +
                    $"{measured[i]} {measured[i + 1]} {measured[i + 2]} measured");
            }
        }

        return lines;
    }

    /// <summary>
    /// Compares every picture of one area with its recorded means. On a difference the whole data file with the
    /// measured values is written below <c>artifacts/acceptance/</c>, so that a wanted change is a copied file.
    /// </summary>
    public static void Check(
        string requirement,
        string dataClass,
        IReadOnlyDictionary<string, string> recorded,
        IReadOnlyList<(string Name, byte[] Means)> measured)
    {
        var problems = new List<string>();
        foreach ((string name, byte[] means) in measured)
        {
            if (!recorded.TryGetValue(name, out string? stored))
            {
                problems.Add($"{name}: no recorded values");
                continue;
            }

            List<string> moved = Differences(Convert.FromBase64String(stored), means);
            if (moved.Count > 0)
            {
                problems.Add($"{name}: {moved.Count} of {Columns * Rows} tiles moved by more than {Limit}/255");
                problems.AddRange(moved.Take(3));
            }
        }

        if (problems.Count == 0)
        {
            return;
        }

        string folder = Path.Combine(Dream.Tests.Integration.RepoRoot.Find(), "artifacts", "acceptance", "rest-of-picture");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, dataClass + ".cs");
        File.WriteAllText(path, DataFile(dataClass, measured));
        Assert.Fail(
            $"{requirement}: the picture is not as at 1fbfac0d.\n" + string.Join("\n", problems.Take(Listed)) +
            $"\nMeasured values: {path}");
    }

    private static string DataFile(string dataClass, IReadOnlyList<(string Name, byte[] Means)> measured)
    {
        var text = new StringBuilder()
            .Append("namespace Dream.Tests.Acceptance.Rendering;\n\n")
            .Append("// Tile means (32 x 24 tiles, red, green, blue, base64) of the pictures as 1fbfac0d draws them.\n")
            .Append("internal static class ").Append(dataClass).Append("\n{\n")
            .Append("    public static readonly Dictionary<string, string> Recorded = new()\n    {\n");
        foreach ((string name, byte[] means) in measured)
        {
            string all = Convert.ToBase64String(means);
            text.Append("        [\"").Append(name).Append("\"] =\n");
            for (int at = 0; at < all.Length; at += 96)
            {
                text.Append("            \"").Append(all, at, Math.Min(96, all.Length - at)).Append('"')
                    .Append(at + 96 < all.Length ? " +\n" : ",\n");
            }
        }

        return text.Append("    };\n}\n").ToString();
    }
}
