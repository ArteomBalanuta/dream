using System.Security.Cryptography;
using System.Text;
using Dream.Rendering.Ui;

namespace Dream.Tests.Acceptance.Equipment;

/// <summary>The measures of the item icons and of the HUD's rectangles.</summary>
internal static class DesignMeasure
{
    /// <summary>
    /// sha256 of the pixels of one rectangle of an RGBA sheet, with its size; a fully transparent pixel counts as
    /// black, whatever colour is left under it.
    /// </summary>
    internal static string PictureHash(byte[] sheet, int sheetWidth, int x, int y, int width, int height)
    {
        byte[] head = Encoding.ASCII.GetBytes($"{width}x{height}:");
        byte[] data = new byte[head.Length + (width * height * 4)];
        head.CopyTo(data, 0);
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                int from = (((y + row) * sheetWidth) + x + column) * 4;
                if (sheet[from + 3] != 0)
                {
                    Array.Copy(sheet, from, data, head.Length + (((row * width) + column) * 4), 4);
                }
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    /// <summary>A line for each rectangle that is not the recorded one.</summary>
    internal static IEnumerable<string> Moved(string what, IReadOnlyList<UiRect> recorded, IReadOnlyList<UiRect> now)
    {
        if (recorded.Count != now.Count)
        {
            yield return $"{what}: {recorded.Count} rectangles expected, {now.Count} found";
            yield break;
        }

        for (int i = 0; i < recorded.Count; i++)
        {
            if (recorded[i] != now[i])
            {
                yield return $"{what} {i}: {now[i]}, recorded {recorded[i]}";
            }
        }
    }
}
