using System.Text.RegularExpressions;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Bag;

// The contents of tooltips have an order: whatever two kinds of line two items both show, they show them in the same
// order. A kind is what the line tells: the name, the description, a line of the item's own text, the rarity, the
// count, and each stat for itself, as a player looks for a stat at its place. Which order it is stays free.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R117_TooltipContentsHaveAnOrderTests
{
    private static readonly string[] Stats = ["Strength", "AttackSpeed", "Agility", "Vitality", "Energy", "Armor"];

    [WorldLookFact("R117")]
    public void Every_Tooltip_Lists_Its_Kinds_Of_Line_In_The_Same_Order()
    {
        ProveTheMeasure();
        Stage.Run("R117", stage =>
        {
            BagScreen.OpenBag(stage);

            // Between them these name the stats in different orders in the shipped content.
            InventorySlotSnapshot[] items =
            [
                BagScreen.Give(stage, "gear.flanged-mace", "rare"),
                BagScreen.Give(stage, "gear.greathelm", "rare"),
                BagScreen.Give(stage, "gear.iron-dagger", "uncommon"),
                BagScreen.Give(stage, "gear.short-bow", "uncommon"),
                BagScreen.InBag(stage, "potion.health"),
                BagScreen.InBag(stage, "tool.field-blade")
            ];

            List<(string Item, List<string> Kinds)> tooltips = [];
            foreach (InventorySlotSnapshot slot in items)
            {
                InventoryItemSnapshot item = slot.Item!.Value;
                List<string> kinds = [];
                foreach (HudReader.Line line in BagScreen.Tooltip(stage, slot))
                {
                    if (Kind(line.Text, item) is { } kind && !kinds.Contains(kind))
                    {
                        kinds.Add(kind);
                    }
                }

                Assert.True(kinds.Contains("name"), $"R117: looked for the name in the tooltip of {item.ItemKind} and read {string.Join(", ", kinds)}");
                int statsOfItem = item.Modifiers?.Count(m => m.Value != 0f) ?? 0;
                int statsRead = kinds.Count(k => Stats.Contains(k));
                Assert.True(statsRead >= (item.IsRolled ? statsOfItem : 0),
                    $"R117: looked for the {statsOfItem} stats of {item.ItemKind} in its tooltip and read {statsRead}");
                tooltips.Add((item.ItemKind, kinds));
            }

            string? clash = Clash(tooltips);
            Assert.True(clash == null, $"R117: looked for one order of the kinds of line in all tooltips and measured {clash}");
        }, 1280, 1024);
    }

    // What a line of an item's tooltip tells; null for one this measure does not know, which it leaves free.
    private static string? Kind(string text, in InventoryItemSnapshot item)
    {
        if (HudReader.Squeeze(item.DisplayName).Contains(text, StringComparison.Ordinal)
            || text.Contains(HudReader.Squeeze(item.DisplayName), StringComparison.Ordinal))
        {
            return "name";
        }

        if (item.DetailLines?.Any(d => HudReader.Squeeze(d).Contains(text, StringComparison.Ordinal)) == true)
        {
            return "own text";
        }

        if (HudReader.Squeeze(item.Description ?? "").Contains(text, StringComparison.Ordinal))
        {
            return "description";
        }

        if (text.StartsWith("Count", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(text, @"^x\d+$"))
        {
            return "count";
        }

        string? stat = Stats.FirstOrDefault(s => text.Contains(s, StringComparison.OrdinalIgnoreCase));
        if (stat != null && text.Any(char.IsDigit))
        {
            return stat;
        }

        return Regex.IsMatch(text, "^(Common|Uncommon|Rare)") ? "rarity" : null;
    }

    // The first pair of kinds that two tooltips list the other way round, or null.
    private static string? Clash(List<(string Item, List<string> Kinds)> tooltips)
    {
        Dictionary<(string, string), string> seen = [];
        foreach ((string item, List<string> kinds) in tooltips)
        {
            for (int i = 0; i < kinds.Count; i++)
            {
                for (int j = i + 1; j < kinds.Count; j++)
                {
                    if (seen.TryGetValue((kinds[j], kinds[i]), out string? other))
                    {
                        return $"{kinds[i]} before {kinds[j]} on {item} and after it on {other}";
                    }

                    seen.TryAdd((kinds[i], kinds[j]), item);
                }
            }
        }

        return null;
    }

    private static void ProveTheMeasure()
    {
        Assert.Null(Clash(
        [
            ("a", ["name", "rarity", "Strength", "Vitality"]),
            ("b", ["name", "Vitality", "count"]),
            ("c", ["name", "rarity", "Strength"])
        ]));
        Assert.NotNull(Clash([("a", ["name", "Strength", "Vitality"]), ("b", ["name", "Vitality", "Strength"])]));
    }
}
