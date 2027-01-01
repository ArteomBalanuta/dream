using Dream.Assets;
using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

// The Ring and Slash cells are measured in the shipped PNG: the rings of the looks are built on these numbers.
public class SkillRingGeometryTests
{
    private const int Cell = 64;

    private static readonly Lazy<DecodedTexture> Atlas =
        new(() => TextureDecoder.DecodeRgba(AssetPaths.Ui("particles/particles.png")));

    // Both cells only add light: their picture is in the colour channels.
    private static int Light(int frame, int px, int py)
    {
        int x = (frame % 8 * Cell) + px;
        int y = (frame / 8 * Cell) + py;
        return Atlas.Value.Rgba[((y * Atlas.Value.Width) + x) * 4];
    }

    [Fact]
    public void The_Cells_Carry_Their_Line_Where_The_Rings_Expect_It()
    {
        // The ring, outwards from the centre along +X.
        int[] profile = [.. Enumerable.Range(0, Cell / 2).Select(i => Light(26, (Cell / 2) + i, Cell / 2))];
        int peak = profile.Max();
        int bright = Array.IndexOf(profile, peak);
        int fifth = Array.FindLastIndex(profile, value => value >= peak / 5);
        Assert.InRange(bright + 0.5f, 15f, 17f);
        Assert.InRange(fifth + 0.5f, 20f, 22f);

        HeldQuads held = new();
        FxInstance[] quads = new FxInstance[1];
        held.Begin(quads, 0);
        GroundFigures.AddRing(held, Vector3.Zero, 2f, Vector3.One, 0f);
        Assert.Equal(1, held.Count);
        Assert.InRange(quads[0].HalfSize * (fifth + 0.5f) / (Cell / 2f), 1.9f, 2.1f);

        // The slash: a bow over 48 of 64 px whose middle lies 3 px below its tips.
        (int Row, int Light)[] columns =
        [
            .. Enumerable.Range(0, Cell).Select(x =>
                Enumerable.Range(0, Cell).Select(y => (Row: y, Light: Light(29, x, y))).MaxBy(p => p.Light))
        ];
        int[] painted = [.. Enumerable.Range(0, Cell).Where(x => columns[x].Light > 0)];
        Assert.InRange(painted[^1] - painted[0] + 1, 45, 51);
        float tips = (columns[8].Row + columns[55 - 3].Row) / 2f;
        float middle = columns[Cell / 2].Row;
        Assert.InRange(middle - tips, 2f, 4f);
        Assert.InRange((middle + 0.5f - (Cell / 2f)) / (Cell / 2f), (3.5f - 1f) / 32f, (3.5f + 1f) / 32f);
    }
}
