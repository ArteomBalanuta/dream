using System.Runtime.InteropServices;
using Dream.Tests.Integration;
using ImGuiNET;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

// The coverage of one letter, 0..1, row by row from the top.
internal sealed class Ink(int width, int height)
{
    private readonly float[] _values = new float[width * height];

    public int Width { get; } = width;

    public int Height { get; } = height;

    public float this[int x, int y]
    {
        get => _values[(y * Width) + x];
        set => _values[(y * Width) + x] = value;
    }

    // Cut to the rows and columns that hold ink.
    public (Ink Cut, float WidthShare, float HeightShare) Trim()
    {
        int left = Width, top = Height, right = -1, bottom = -1;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (this[x, y] > 0.15f)
                {
                    (left, right) = (Math.Min(left, x), Math.Max(right, x));
                    (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
                }
            }
        }

        if (right < 0)
        {
            return (this, 1f, 1f);
        }

        Ink cut = new(right - left + 1, bottom - top + 1);
        for (int y = 0; y < cut.Height; y++)
        {
            for (int x = 0; x < cut.Width; x++)
            {
                cut[x, y] = this[left + x, top + y];
            }
        }

        return (cut, (float)cut.Width / Width, (float)cut.Height / Height);
    }

    // The same picture on another grid, each new pixel the mean of the area it covers.
    public Ink Resample(int newWidth, int newHeight)
    {
        Ink result = new(newWidth, newHeight);
        float stepX = (float)Width / newWidth, stepY = (float)Height / newHeight;
        for (int y = 0; y < newHeight; y++)
        {
            for (int x = 0; x < newWidth; x++)
            {
                float sum = 0f;
                for (int row = (int)(y * stepY); row < Math.Min(Height, MathF.Ceiling((y + 1) * stepY)); row++)
                {
                    float tall = MathF.Min(row + 1, (y + 1) * stepY) - MathF.Max(row, y * stepY);
                    for (int column = (int)(x * stepX); column < Math.Min(Width, MathF.Ceiling((x + 1) * stepX)); column++)
                    {
                        sum += this[column, row] * tall * (MathF.Min(column + 1, (x + 1) * stepX) - MathF.Max(column, x * stepX));
                    }
                }

                result[x, y] = sum / (stepX * stepY);
            }
        }

        return result;
    }
}

// Tells which face drew a letter by holding its picture against the same letter of the two font files of the game
// and of ImGui's built-in pixel face, all rasterised by the same ImGui.
internal static class Faces
{
    public const string Cinzel = "Cinzel";
    public const string Garamond = "EB Garamond";
    public const string Pixel = "the built-in pixel face";

    // The layout of ImGui 1.91.6's glyph: a word of bit fields, the advance, the box and the texture coordinates.
    private const int GlyphBytes = 40;

    private const float LargeReference = 64f;

    private static readonly Lazy<Dictionary<(string, char), Glyph>> References = new(() => Rasterise(
        (Cinzel, "Cinzel.ttf", LargeReference), (Garamond, "EBGaramond.ttf", LargeReference), (Pixel, null, 13f)));

    // A letter as the game would draw it from one of these faces at this size; for the made-up examples.
    public static List<HudLetters.Letter> Sample(string face, float pixels)
    {
        string? file = face == Cinzel ? "Cinzel.ttf" : face == Garamond ? "EBGaramond.ttf" : null;
        return [.. Rasterise((face, file, pixels)).Where(g => char.IsAsciiLetter(g.Key.Item2))
            .Select(g => new HudLetters.Letter(g.Key.Item2, new(0f, 0f, g.Value.Width, g.Value.Height), g.Value.Ink.Width, g.Value.Ink.Height, g.Value.Ink))];
    }

    // The nearest face and how far it is: the mean difference of coverage, plus a share of the difference in shape.
    public static (string Face, float Distance) Nearest(HudLetters.Letter letter)
    {
        (Ink drawn, float widthShare, float heightShare) = letter.Ink.Trim();
        float wide = MathF.Max(1f, letter.Rect.W * widthShare), tall = MathF.Max(1f, letter.Rect.H * heightShare);
        int columns = Math.Max(3, (int)MathF.Round(wide)), rows = Math.Max(3, (int)MathF.Round(tall));
        Ink target = drawn.Resample(columns, rows);
        return new[] { Cinzel, Garamond, Pixel }.Select(face =>
        {
            Glyph glyph = References.Value[(face, letter.Character)];
            (Ink cut, float w, float h) = glyph.Ink.Trim();
            Ink reference = cut.Resample(columns, rows);
            float difference = 0f;
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    difference += MathF.Abs(target[x, y] - reference[x, y]);
                }
            }

            float shape = MathF.Abs(MathF.Log((wide / tall) / ((glyph.Width * w) / (glyph.Height * h))));
            return (face, (difference / (columns * rows)) + (0.25f * shape));
        }).MinBy(f => f.Item2);
    }

    // Bar: a letter is of a file of the game when that file is its nearest face and no further than this. At least
    // 48 of the 52 letters rasterised from either file at 11 to 38 px lie within it.
    private const float Alike = 0.2f;

    // Bar: the requirement speaks of all small text; one letter in ten is left for shapes too alike at 11 px to tell.
    private const float Share = 0.9f;

    // Bar: a letter this close to the built-in face is a copy of it: the pixel face read from the HUD lies at 0 as
    // baked and under 0.03 stretched, and no letter of the two files comes that close. Not one may remain, as the
    // share alone would hide a pixel chat line beside a large window that already has a real face.
    private const float Copy = 0.035f;

    // Null when the letters and digits are drawn with Cinzel or EB Garamond.
    public static string? Fault(IReadOnlyList<HudLetters.Letter> letters)
    {
        List<(string Face, float Distance)> measured = [.. letters.Where(l => char.IsAsciiLetter(l.Character)).Select(Nearest)];
        if (measured.Count == 0)
        {
            return "looked for letters of small text, found none";
        }

        int good = measured.Count(m => m.Face != Pixel && m.Distance <= Alike);
        int copies = measured.Count(m => m.Face == Pixel && m.Distance <= Copy);
        if (good >= Share * measured.Count && copies == 0)
        {
            return null;
        }

        string nearest = string.Join(", ", measured.GroupBy(m => m.Face).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"));
        return $"looked for small text drawn with Cinzel or EB Garamond, {good} of {measured.Count} letters are of one of them and {copies} are copies of the built-in pixel face (nearest face: {nearest})";
    }

    // The letters of all window sizes.
    public static List<HudLetters.Letter> OnScreen(string id)
    {
        List<HudLetters.Letter> letters = [.. HudLetters.Frames(id).SelectMany(f => f.Letters)];
        Assert.True(letters.Count > 0, $"{id}: looked for letters on the HUD, found none");
        return letters;
    }

    private static Dictionary<(string, char), Glyph> Rasterise(params (string Face, string? File, float Pixels)[] faces)
    {
        IntPtr before = ImGui.GetCurrentContext();
        IntPtr context = ImGui.CreateContext();
        try
        {
            ImGui.SetCurrentContext(context);
            ImFontAtlasPtr atlas = ImGui.GetIO().Fonts;
            foreach ((_, string? file, float pixels) in faces)
            {
                if (file == null)
                {
                    // ProggyClean is a bitmap of 13 px, the size AddFontDefault gives.
                    atlas.AddFontDefault();
                }
                else
                {
                    string path = Path.Combine(RepoRoot.Find(), "dream", "fonts", file);
                    Assert.True(File.Exists(path), $"the font file {file} is missing from dream/fonts");
                    atlas.AddFontFromFileTTF(path, pixels);
                }
            }

            atlas.GetTexDataAsRGBA32(out IntPtr texels, out int width, out int height, out _);
            byte[] rgba = new byte[width * height * 4];
            Marshal.Copy(texels, rgba, 0, rgba.Length);
            Dictionary<(string, char), Glyph> glyphs = [];
            for (int i = 0; i < faces.Length; i++)
            {
                ImFontPtr font = atlas.Fonts[i];
                for (int g = 0; g < font.Glyphs.Size; g++)
                {
                    IntPtr at = font.Glyphs.Data + (g * GlyphBytes);
                    char character = (char)((uint)Marshal.ReadInt32(at) >> 2);
                    if (!char.IsAsciiLetterOrDigit(character))
                    {
                        continue;
                    }

                    float Value(int offset) => BitConverter.Int32BitsToSingle(Marshal.ReadInt32(at, offset));
                    int left = (int)MathF.Round(Value(24) * width), top = (int)MathF.Round(Value(28) * height);
                    Ink ink = new((int)MathF.Round(Value(32) * width) - left, (int)MathF.Round(Value(36) * height) - top);
                    for (int y = 0; y < ink.Height; y++)
                    {
                        for (int x = 0; x < ink.Width; x++)
                        {
                            ink[x, y] = rgba[((((top + y) * width) + left + x) * 4) + 3] / 255f;
                        }
                    }

                    glyphs[(faces[i].Face, character)] = new Glyph(Value(16) - Value(8), Value(20) - Value(12), ink);
                }
            }

            Assert.True(glyphs.Count >= faces.Length * 62, $"only {glyphs.Count} glyphs could be read from {faces.Length} faces");
            return glyphs;
        }
        finally
        {
            ImGui.SetCurrentContext(before);
            ImGui.DestroyContext(context);
        }
    }

    // Width and Height in pixels of the face's size; Ink may hold more texels than that.
    private sealed record Glyph(float Width, float Height, Ink Ink);
}
