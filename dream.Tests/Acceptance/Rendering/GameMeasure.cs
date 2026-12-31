using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Inventory;

namespace Dream.Tests.Acceptance.Rendering;

internal static class GameMeasure
{
    // The bytes this thread allocated while the step ran.
    public static long Allocated(Action step)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        step();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    public static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2.0;
    }

    // What the first #version line of a shader says; null for a file without one, which is only ever included.
    public static string? ShaderVersion(string source)
    {
        Match match = Regex.Match(source, @"^\uFEFF?\s*#[ \t]*version[ \t]+(\S+)", RegexOptions.Multiline);
        return match.Success ? match.Groups[1].Value : null;
    }

    // The source with every #include "file" replaced by that file's text.
    public static string Included(string source, Func<string, string> read, int depth = 0) =>
        depth > 8
            ? throw new InvalidOperationException("shader includes nest too deep")
            : Regex.Replace(source, "^[ \\t]*#[ \\t]*include[ \\t]*\"([^\"]+)\"[^\\n]*",
                match => Included(read(match.Groups[1].Value), read, depth + 1), RegexOptions.Multiline);
}

// The shipped catalogue with the named items in their part-model form, as if their new model were missing.
internal sealed class GameStandIns(IEquipmentCatalog shipped, IReadOnlyCollection<string> ids) : IEquipmentCatalog
{
    public IReadOnlyList<EquipmentItem> Items => shipped.Items.Select(Stand).ToArray();

    public IReadOnlyList<EquipmentSet> Sets => shipped.Sets;

    public ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot slot) => shipped.InSlot(slot).ToArray().Select(Stand).ToArray();

    public bool TryGet(string? visualId, [NotNullWhen(true)] out EquipmentItem? item)
    {
        bool known = shipped.TryGet(visualId, out EquipmentItem? found);
        item = known ? Stand(found!) : null;
        return known;
    }

    public EquipmentItem Resolve(EquipmentSlot slot, string visualId) => Stand(shipped.Resolve(slot, visualId));

    public EquipmentItem WithoutModel(EquipmentItem item) => shipped.WithoutModel(item);

    private EquipmentItem Stand(EquipmentItem item) => ids.Contains(item.VisualId) ? shipped.WithoutModel(item) : item;
}

// The sets of D-28, a held weapon and a shield with each.
internal static class GameGear
{
    public const string Sword = "held.weapon.sword";
    public const string Shield = "held.shield.kite";

    public static readonly PlayerEquipmentVisuals Plate = new(
        Sword, Shield, "worn.head.greathelm", "worn.body.plate-cuirass", "worn.hands.plate-gauntlets",
        "worn.feet.plate-sabatons", "worn.legs.plate-greaves", "worn.back.grave-mantle");

    public static readonly (string Set, PlayerEquipmentVisuals Gear)[] Sets =
    [
        ("leather", new(Sword, Shield, "worn.head.leather-cap", "worn.body.leather-vest", "worn.hands.leather-gloves",
            "worn.feet.leather-boots", "worn.legs.leather-leggings", "worn.back.travel-cloak")),
        ("iron", new(Sword, Shield, "worn.head.iron-helm", "worn.body.chain-hauberk", "worn.hands.iron-gauntlets",
            "worn.feet.iron-boots", "worn.legs.chain-chausses", "worn.back.hooded-cloak")),
        ("plate", Plate),
        ("sorcerer", new(Sword, Shield, "worn.head.sorcerer-crown", "worn.body.sorcerer-regalia", "worn.hands.sorcerer-gauntlets",
            "worn.feet.sorcerer-sabatons", "worn.legs.sorcerer-greaves", "worn.back.sorcerer-mantle")),
    ];

    public static string[] Ids(PlayerEquipmentVisuals gear) =>
        PlayerEquipmentVisuals.KeyFields.Select(gear.Get).OfType<string>().ToArray();
}
