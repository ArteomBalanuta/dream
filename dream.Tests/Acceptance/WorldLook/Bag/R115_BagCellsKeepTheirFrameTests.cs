using Dream.Rendering.Ui;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// A filled cell still draws its frame. The frame is what an empty cell shows along its rim: the measure is how well
// the light and dark along the rim of a filled cell follow that of an empty one, outside the item's icon. Following
// the pattern and not the colour leaves a tinted or brightened frame free.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R115_BagCellsKeepTheirFrameTests
{
    // Own reading: the rim is the outer eighth of a cell on each side, where the shipped bag cell has its bezel (2.5 of
    // 20 units).
    private const float RimShare = 0.125f;

    // Own reading: three quarters of the rim's light and dark has to follow the empty cell's. A tinted frame follows it
    // wholly; a flat tile that only shares the dark outer edge reaches about two thirds.
    private const float MinLikeness = 0.75f;

    [WorldLookFact("R115")]
    public void A_Filled_Cell_Still_Draws_The_Frame_Of_An_Empty_One()
    {
        ProveTheMeasure();
        Stage.Run("R115", stage =>
        {
            BagScreen.OpenBag(stage);
            InventorySlotSnapshot[] items =
            [
                BagScreen.Give(stage, "gear.ash-staff", "common"),
                BagScreen.Give(stage, "gear.iron-helm", "common"),
                BagScreen.Give(stage, "gear.iron-band", "common")
            ];

            HashSet<int> filled = [.. BagScreen.Inventory(stage)!.Value.Slots.SelectMany(s => BagScreen.Cells(stage, s))];
            int[] empty = [.. Enumerable.Range(0, 64).Where(cell => !filled.Contains(cell)).TakeLast(2)];
            Assert.True(empty.Length == 2, $"R115: looked for two empty cells and found {empty.Length}");
            Shot picture = stage.Picture();
            float[,] frame = Luma(picture, BagScreen.CellRect(stage, empty[0]));
            float alike = Likeness(frame, Luma(picture, BagScreen.CellRect(stage, empty[1])), null);
            Assert.True(alike >= 0.8f, $"R115: looked for one frame on two empty cells and measured a likeness of {alike:0.00}");

            List<string> failed = [];
            foreach (InventorySlotSnapshot item in items)
            {
                float[] found =
                [
                    .. BagScreen.Cells(stage, item)
                        .Select(cell => BagScreen.CellRect(stage, cell))
                        .Select(rect => Likeness(frame, Luma(picture, rect), BagScreen.IconMask(stage, rect)))
                        .Order()
                ];
                float median = found[found.Length / 2];
                if (median < MinLikeness)
                {
                    failed.Add($"{item.Item!.Value.ItemKind} {median:0.00}");
                }
            }

            Assert.True(failed.Count == 0,
                $"R115: looked for the empty cell's frame on filled cells (likeness of the rim at least {MinLikeness}) and measured {string.Join(", ", failed)}");
        }, 1280, 1024);
    }

    private static float[,] Luma(Shot picture, UiRect rect)
    {
        int width = (int)MathF.Round(rect.W);
        int height = (int)MathF.Round(rect.H);
        float[,] luma = new float[width, height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                luma[x, y] = Shot.Luma(picture[(int)MathF.Round(rect.X) + x, (int)MathF.Round(rect.Y) + y]);
            }
        }

        return luma;
    }

    // Pearson's correlation of the two rims; a flat rim is like nothing.
    private static float Likeness(float[,] frame, float[,] cell, bool[,]? covered)
    {
        int width = Math.Min(frame.GetLength(0), cell.GetLength(0));
        int height = Math.Min(frame.GetLength(1), cell.GetLength(1));
        int rim = Math.Max(2, (int)MathF.Round(width * RimShare));
        List<Vector2> pairs = [];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool onRim = x < rim || y < rim || x >= width - rim || y >= height - rim;
                if (onRim && covered?[x, y] != true)
                {
                    pairs.Add(new Vector2(frame[x, y], cell[x, y]));
                }
            }
        }

        Assert.True(pairs.Count >= rim * width, $"R115: the icon leaves only {pairs.Count} pixels of the rim to look at");
        Vector2 mean = new(pairs.Average(p => p.X), pairs.Average(p => p.Y));
        float together = pairs.Sum(p => (p.X - mean.X) * (p.Y - mean.Y));
        float first = pairs.Sum(p => (p.X - mean.X) * (p.X - mean.X));
        float second = pairs.Sum(p => (p.Y - mean.Y) * (p.Y - mean.Y));
        return first * second > 0f ? together / MathF.Sqrt(first * second) : 0f;
    }

    // A made-up bezel: the measure takes it tinted and dimmed, and refuses a flat tile with a groove on its edges.
    private static void ProveTheMeasure()
    {
        float[,] bezel = new float[40, 40];
        float[,] tinted = new float[40, 40];
        float[,] grooved = new float[40, 40];
        for (int y = 0; y < 40; y++)
        {
            for (int x = 0; x < 40; x++)
            {
                int edge = Math.Min(Math.Min(x, y), Math.Min(39 - x, 39 - y));
                bezel[x, y] = edge is >= 1 and <= 3 ? 0.6f : 0.15f;
                tinted[x, y] = (bezel[x, y] * 0.7f) + 0.05f;
                grooved[x, y] = edge == 0 ? 0.05f : 0.3f;
            }
        }

        Assert.True(Likeness(bezel, tinted, null) >= MinLikeness, "R115: the measure refuses a tinted frame");
        Assert.True(Likeness(bezel, grooved, null) < MinLikeness, "R115: the measure takes a flat tile for the frame");
    }
}
