using Dream.Assets;
using Dream.Rendering.Core;
using Dream.Rendering.Ui;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pages;

// Looks in a picture for the corners of the shipped panel and button sprites. The corners of a nine-slice sprite are
// drawn unstretched whatever code draws them, so this needs no name from the code that does. The art has 4 pixels for a
// unit of the layout, so at the scales 4, 2 and 1 one screen pixel is a block of 1, 2 or 4 texels (a mip level).
internal static class ShippedArt
{
    private const float Tolerance = 4f / 255f;

    // The share of a corner's detail pixels that must match; the rest may lie under a label or the cursor.
    private const double Share = 0.9;

    // A wrong place is left as soon as this many of the first Probe pixels differ.
    private const int Probe = 16;
    private const int ProbeMisses = 4;

    // Only pixels that stand out from the corner's middle colour are compared: a flat ground matches the others anywhere.
    private const float Detail = 8f / 255f;

    private static readonly Lazy<List<Corner>> Corners = new(Load);

    public static (bool Panel, bool Button) In(Shot shot)
    {
        bool Has(bool button) => Corners.Value.AsParallel().Any(corner => corner.Button == button && Contains(shot, corner));
        return (Has(false), Has(true));
    }

    private static bool Contains(Shot shot, Corner corner)
    {
        int allowed = (int)(corner.Pixels.Length * (1 - Share));
        for (int y = 0; y <= shot.Height - corner.Height; y++)
        {
            for (int x = 0; x <= shot.Width - corner.Width; x++)
            {
                int misses = 0;
                bool left = false;
                for (int i = 0; i < corner.Pixels.Length; i++)
                {
                    Pixel pixel = corner.Pixels[i];
                    Vector3 seen = shot[x + pixel.X, y + pixel.Y];
                    if (MathF.Abs(seen.X - pixel.Colour.X) > Tolerance || MathF.Abs(seen.Y - pixel.Colour.Y) > Tolerance
                        || MathF.Abs(seen.Z - pixel.Colour.Z) > Tolerance)
                    {
                        if (++misses > allowed || (i < Probe && misses >= ProbeMisses))
                        {
                            left = true;
                            break;
                        }
                    }
                }

                if (!left)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Every nine-slice panel and button of the front end's two pages, at those three sizes.
    private static List<Corner> Load()
    {
        UiPage[] pages = [UiPage.Window, UiPage.Menu];
        Assert.True(UiSpriteTable.TryLoadPages(AssetPaths.UiDirectory, pages, out UiSpriteTable? table, out string error), error);
        Dictionary<UiPage, DecodedTexture> images = pages.ToDictionary(page => page,
            page => TextureDecoder.DecodeRgba(Path.Combine(AssetPaths.UiDirectory, UiSpriteTable.PagePngPath(page)!)));
        List<Corner> corners = [];
        foreach (string name in table!.Names)
        {
            UiSprite sprite = table.Get(name);
            bool button = name.Contains("button", StringComparison.Ordinal) || name.StartsWith("btn.", StringComparison.Ordinal);
            if (!sprite.HasSlice || sprite.SliceT == 0 || sprite.SliceL == 0 || !(button || name.EndsWith(".panel", StringComparison.Ordinal)))
            {
                continue;
            }

            DecodedTexture image = images[sprite.Page];
            int right = sprite.X + sprite.W - sprite.SliceR;
            int bottom = sprite.Y + sprite.H - sprite.SliceB;
            foreach ((int left, int top, int width, int height) in new[]
            {
                (sprite.X, sprite.Y, sprite.SliceL, sprite.SliceT), (right, sprite.Y, sprite.SliceR, sprite.SliceT),
                (sprite.X, bottom, sprite.SliceL, sprite.SliceB), (right, bottom, sprite.SliceR, sprite.SliceB),
            })
            {
                foreach (int texels in new[] { 1, 2, 4 })
                {
                    if (Cut(image, left, top, width, height, texels, button) is { } corner)
                    {
                        corners.Add(corner);
                    }
                }
            }
        }

        Assert.True(corners.Any(c => c.Button) && corners.Any(c => !c.Button), "the shipped pages give no panel or button corner to look for");
        return corners;
    }

    private static Corner? Cut(DecodedTexture image, int left, int top, int width, int height, int texels, bool button)
    {
        List<Pixel> pixels = [];
        for (int y = 0; y < height / texels; y++)
        {
            for (int x = 0; x < width / texels; x++)
            {
                if (Average(image, left + (x * texels), top + (y * texels), texels) is { } colour)
                {
                    pixels.Add(new Pixel(x, y, colour));
                }
            }
        }

        if (pixels.Count == 0)
        {
            return null;
        }

        float Middle(Func<Vector3, float> channel) => pixels.Select(p => channel(p.Colour)).Order().ElementAt(pixels.Count / 2);
        Vector3 middle = new(Middle(c => c.X), Middle(c => c.Y), Middle(c => c.Z));
        pixels = [.. pixels.Where(p => Vector3.Distance(p.Colour, middle) > Detail)];

        // A corner with little detail, or with detail mostly of one colour, would be found on a flat ground of that colour.
        bool Near(Vector3 a, Vector3 b) => MathF.Abs(a.X - b.X) <= Tolerance && MathF.Abs(a.Y - b.Y) <= Tolerance
            && MathF.Abs(a.Z - b.Z) <= Tolerance;
        if (pixels.Count < 40 || pixels.Select(p => p.Colour).Distinct()
                .Any(colour => pixels.Count(p => Near(p.Colour, colour)) > pixels.Count / 2))
        {
            return null;
        }

        // Spread the first comparisons over the corner, so a wrong place is left after a few pixels.
        Pixel[] spread = [.. pixels.Select((pixel, i) => (pixel, i)).OrderBy(p => p.i * 7919L % pixels.Count).Select(p => p.pixel)];
        return new Corner(button, width / texels, height / texels, spread);
    }

    // A block of texels as one pixel; null where one of them is not opaque.
    private static Vector3? Average(DecodedTexture image, int left, int top, int texels)
    {
        Vector3 sum = Vector3.Zero;
        for (int row = 0; row < texels; row++)
        {
            for (int column = 0; column < texels; column++)
            {
                int i = (((top + row) * image.Width) + left + column) * 4;
                if (image.Rgba[i + 3] < 250)
                {
                    return null;
                }

                sum += new Vector3(image.Rgba[i], image.Rgba[i + 1], image.Rgba[i + 2]);
            }
        }

        return sum / (255f * texels * texels);
    }

    private readonly record struct Pixel(int X, int Y, Vector3 Colour);

    private sealed record Corner(bool Button, int Width, int Height, Pixel[] Pixels);
}
