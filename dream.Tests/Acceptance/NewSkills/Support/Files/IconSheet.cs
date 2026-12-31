using Dream.Rendering.Ui;
using Dream.Tests.Integration;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Files;

// One sprite of the shipped sheets as pixels, with what the style bars measure.
internal sealed class Icon(int width, int height, Rgba32[] pixels)
{
    private const int Grid = 64;

    public int Width { get; } = width;

    public int Height { get; } = height;

    private Rgba32 At(int x, int y) => pixels[(y * Width) + x];

    private static bool Opaque(Rgba32 p) => p.A > 127;

    private static float Luma(Rgba32 p) => ((0.2126f * p.R) + (0.7152f * p.G) + (0.0722f * p.B)) / 255f;

    // The share of the sprite that is drawn.
    public float Cover => pixels.Count(Opaque) / (float)pixels.Length;

    // The share of the outermost ring of pixels that is drawn.
    public float Border
    {
        get
        {
            List<Rgba32> ring = [];
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    if (x == 0 || y == 0 || x == Width - 1 || y == Height - 1)
                    {
                        ring.Add(At(x, y));
                    }
                }
            }

            return ring.Count(Opaque) / (float)ring.Count;
        }
    }

    // How many of twelve hues each take more than a twentieth of the drawn pixels; grey and black ones have no hue.
    public int Hues
    {
        get
        {
            int[] bins = new int[12];
            Rgba32[] drawn = [.. pixels.Where(Opaque)];
            foreach (Rgba32 p in drawn)
            {
                System.Drawing.Color colour = System.Drawing.Color.FromArgb(p.R, p.G, p.B);
                int max = Math.Max(p.R, Math.Max(p.G, p.B));
                int min = Math.Min(p.R, Math.Min(p.G, p.B));
                if (max > 0.25f * 255 && max - min > 0.35f * max)
                {
                    bins[(int)(colour.GetHue() / 30f) % 12]++;
                }
            }

            return bins.Count(count => count > drawn.Length * 0.05f);
        }
    }

    // The standard deviation of the brightness of the drawn pixels: 0 for a flat shape.
    public float Contrast
    {
        get
        {
            float[] luma = [.. pixels.Where(Opaque).Select(Luma)];
            if (luma.Length == 0)
            {
                return 0f;
            }

            float mean = luma.Average();
            return MathF.Sqrt(luma.Average(l => (l - mean) * (l - mean)));
        }
    }

    // The same picture, whatever its size: the mean difference of the colours weighted by alpha is under 1 of 100.
    public bool SameAs(Icon other)
    {
        float difference = 0f;
        for (int y = 0; y < Grid; y++)
        {
            for (int x = 0; x < Grid; x++)
            {
                Rgba32 a = At(x * Width / Grid, y * Height / Grid);
                Rgba32 b = other.At(x * other.Width / Grid, y * other.Height / Grid);
                float alphaA = a.A / 255f, alphaB = b.A / 255f;
                difference += (MathF.Abs((a.R * alphaA) - (b.R * alphaB)) + MathF.Abs((a.G * alphaA) - (b.G * alphaB))
                    + MathF.Abs((a.B * alphaA) - (b.B * alphaB)) + MathF.Abs(a.A - b.A)) / (4f * 255f);
            }
        }

        return difference / (Grid * Grid) < 0.01f;
    }
}

internal sealed class IconSheet
{
    private readonly string _ui = Path.Combine(RepoRoot.Find(), "dream", "ui");
    private readonly Dictionary<UiPage, Image<Rgba32>> _pages = [];

    public IconSheet(string id)
    {
        Assert.True(UiSpriteTable.TryLoad(_ui, out UiSpriteTable? table, out string error), $"{id}: the sheets do not load: {error}");
        Table = table!;
    }

    public UiSpriteTable Table { get; }

    public Icon? Find(string name)
    {
        if (!Table.TryGet(name, out UiSprite sprite))
        {
            return null;
        }

        if (!_pages.TryGetValue(sprite.Page, out Image<Rgba32>? page))
        {
            page = _pages[sprite.Page] = Image.Load<Rgba32>(Path.Combine(_ui, UiSpriteTable.PagePngPath(sprite.Page)!));
        }

        int width = (int)sprite.W, height = (int)sprite.H;
        Rgba32[] pixels = new Rgba32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                pixels[(y * width) + x] = page[(int)sprite.X + x, (int)sprite.Y + y];
            }
        }

        return new Icon(width, height, pixels);
    }

    // Icons that are no new skill's own: the default one and those of the three old skills, as far as they exist.
    public IEnumerable<(string Name, Icon Icon)> OldSkillIcons()
    {
        foreach (string name in new[] { UiSpriteNames.SkillIconDefault, "skill.cleave", "skill.bolt", "skill.mend" })
        {
            if (Find(name) is { } icon)
            {
                yield return (name, icon);
            }
        }
    }

    // What makes the named icons not each their own: two alike, or one like an old skill's.
    public List<string> Alike(IReadOnlyList<(string Skill, Icon Icon)> icons)
    {
        List<string> failures = [];
        (string Name, Icon Icon)[] old = [.. OldSkillIcons()];
        for (int i = 0; i < icons.Count; i++)
        {
            failures.AddRange(icons.Skip(i + 1).Where(other => icons[i].Icon.SameAs(other.Icon))
                .Select(other => $"{icons[i].Skill} and {other.Skill} have the same icon"));
            failures.AddRange(old.Where(o => icons[i].Icon.SameAs(o.Icon)).Select(o => $"{icons[i].Skill} has the icon of {o.Name}"));
        }

        return failures;
    }
}
