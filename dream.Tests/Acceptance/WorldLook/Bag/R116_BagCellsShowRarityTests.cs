using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// A filled cell shows the rarity of its item: the cells of an uncommon or rare item draw that rarity's present colour
// outside the icon. The icons already differ by rarity, so they are left out: the requirement is about the cell. The
// common colour is nearly white, which no measure can tell from a highlight, so a common cell only has to draw neither
// of the other two.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R116_BagCellsShowRarityTests
{
    // Own reading, lenient: a fiftieth of the pixels outside the icon carries the colour, about what a thin line along one
    // side of a cell takes. What an empty cell already has of that hue is taken off.
    private const float MinShare = 0.02f;

    [WorldLookFact("R116")]
    public void Cells_Of_Each_Rarity_Draw_Its_Present_Colour()
    {
        // Present colours, pinned at the base.
        Assert.Equal(new UiColor(0xF0, 0x8F, 0xB0, 255), ItemTierStyle.Uncommon);
        Assert.Equal(new UiColor(0x5F, 0xD6, 0xA0, 255), ItemTierStyle.Rare);
        ProveTheMeasure();
        Stage.Run("R116", stage =>
        {
            BagScreen.OpenBag(stage);
            (string Rarity, InventorySlotSnapshot Slot)[] items =
            [
                ("common", BagScreen.Give(stage, "gear.iron-helm", "common")),
                ("uncommon", BagScreen.Give(stage, "gear.iron-helm", "uncommon")),
                ("rare", BagScreen.Give(stage, "gear.iron-helm", "rare"))
            ];

            HashSet<int> filled = [.. BagScreen.Inventory(stage)!.Value.Slots.SelectMany(s => BagScreen.Cells(stage, s))];
            int bare = Enumerable.Range(0, 64).Last(cell => !filled.Contains(cell));
            Shot picture = stage.Picture();
            UiRect empty = BagScreen.CellRect(stage, bare);
            (float Rose, float Mint) floor = Shares(Pixels(picture, empty, null));

            List<string> failed = [];
            foreach ((string rarity, InventorySlotSnapshot slot) in items)
            {
                List<Vector3> pixels =
                [
                    .. BagScreen.Cells(stage, slot)
                        .Select(cell => BagScreen.CellRect(stage, cell))
                        .SelectMany(rect => Pixels(picture, rect, BagScreen.IconMask(stage, rect)))
                ];
                (float rose, float mint) = Shares(pixels);
                (rose, mint) = (rose - floor.Rose, mint - floor.Mint);
                if (!Shows(rarity, rose, mint))
                {
                    failed.Add($"{rarity}: rose {rose:P1}, mint {mint:P1}");
                }
            }

            Assert.True(failed.Count == 0,
                $"R116: looked for each item's rarity colour on its cells outside the icon (at least {MinShare:P0} of the pixels) and measured {string.Join("; ", failed)}");
        }, 1280, 1024);
    }

    private static bool Shows(string rarity, float rose, float mint) => rarity switch
    {
        "uncommon" => rose >= MinShare && mint < MinShare,
        "rare" => mint >= MinShare && rose < MinShare,
        _ => rose < MinShare && mint < MinShare
    };

    private static List<Vector3> Pixels(Shot picture, UiRect rect, bool[,]? covered)
    {
        List<Vector3> pixels = [];
        for (int y = 0; y < (int)rect.H; y++)
        {
            for (int x = 0; x < (int)rect.W; x++)
            {
                if (covered?[x, y] != true)
                {
                    pixels.Add(picture[(int)rect.X + x, (int)rect.Y + y]);
                }
            }
        }

        return pixels;
    }

    private static (float Rose, float Mint) Shares(List<Vector3> pixels) =>
        (Share(pixels, ItemTierStyle.Uncommon), Share(pixels, ItemTierStyle.Rare));

    // The share of pixels with the hue of a colour: dark tinted stone and iron count too, grey and the bag's own browns
    // do not.
    private static float Share(List<Vector3> pixels, UiColor colour)
    {
        Vector3 wanted = Hue(new Vector3(colour.R, colour.G, colour.B) / 255f).Normalized();
        int count = pixels.Count(p =>
        {
            float high = MathF.Max(p.X, MathF.Max(p.Y, p.Z));
            float low = MathF.Min(p.X, MathF.Min(p.Y, p.Z));
            return high > 0.12f && high - low > 0.2f * high && Vector3.Dot(Hue(p).Normalized(), wanted) > 0.85f;
        });
        return pixels.Count == 0 ? 0f : (float)count / pixels.Count;
    }

    private static Vector3 Hue(Vector3 rgb) => rgb - new Vector3((rgb.X + rgb.Y + rgb.Z) / 3f);

    // Made-up cells: a rim in the rare colour is taken, the warm grey of the bag is not.
    private static void ProveTheMeasure()
    {
        Vector3 stone = new(0.24f, 0.19f, 0.15f);
        Vector3 rim = new Vector3(ItemTierStyle.Rare.R, ItemTierStyle.Rare.G, ItemTierStyle.Rare.B) / 255f * 0.6f;
        List<Vector3> framed = [.. Enumerable.Repeat(stone, 90), .. Enumerable.Repeat(rim, 10)];
        (float rose, float mint) = Shares(framed);
        Assert.True(Shows("rare", rose, mint), $"R116: the measure refuses a rim in the rare colour ({mint:P1})");
        (rose, mint) = Shares([.. Enumerable.Repeat(stone, 100)]);
        Assert.False(Shows("rare", rose, mint), "R116: the measure takes plain stone for the rare colour");
        Assert.False(Shows("uncommon", rose, mint), "R116: the measure takes plain stone for the uncommon colour");
    }
}
