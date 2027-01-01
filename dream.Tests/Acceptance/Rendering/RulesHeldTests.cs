using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Combat;
using Dream.Simulation.Content;
using Dream.Simulation.Stats;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// Flame points and the rest of what the game reads of a held item. The catalogue is asked first. While it does not
// know an item, today's tables are asked by name, so that this file still builds once they are gone.
public sealed class RulesHeldTests
{
    // 0.05 model units are 2 px at 1440 x 1024 and 18 m: a flame that far off leaves its wick.
    private const float FlameTolerance = 0.05f;

    // The tolerance of held.lengthMetres in tools/ui-assets/contracts/item_manifest.json.
    private const float LengthTolerance = 0.02f;

    // At 1fbfac0d: the point of WeaponMeshCatalog.TryGetFlamePoint, the scale of HeldItemScale.Resolve, and where the
    // point lies for a model that hangs, whose origin is the top of its bail (IEquipmentCatalog.WithoutModel).
    private static readonly (string VisualId, float Y, float Scale, float? HangingY)[] Flames =
    [
        ("held.tool.torch", 0.62f, 0.99509f, null),
        ("held.tool.lantern", 0f, 0.87487f, -0.346f),
        ("held.gear.ward-lantern", -0.02f, 0.896f, -0.376f),
    ];

    // At 1fbfac0d: HeldItemScale.TargetLengthMetres, WeaponMeshCatalog.IsRanged and IsShield of the 23 held models.
    private static readonly (string VisualId, float Metres, bool Ranged, bool Shield)[] Models =
    [
        ("held.weapon.dagger", 0.35f, false, false),
        ("held.weapon.short-sword", 0.75f, false, false),
        ("held.weapon.sword", 0.95f, false, false),
        ("held.weapon.greatsword", 1.55f, false, false),
        ("held.weapon.axe", 0.90f, false, false),
        ("held.weapon.hand-axe", 0.55f, false, false),
        ("held.weapon.mace", 0.75f, false, false),
        ("held.weapon.hammer", 1.00f, false, false),
        ("held.weapon.spear", 2.10f, false, false),
        ("held.weapon.bow", 1.70f, true, false),
        ("held.weapon.short-bow", 1.10f, true, false),
        ("held.weapon.staff", 1.80f, false, false),
        ("held.weapon.bone-staff", 1.65f, false, false),
        ("held.weapon.iron-blade", 0.90f, false, false),
        ("held.gear.ward-lantern", 0.35f, false, false),
        ("held.shield.buckler", 0.40f, false, true),
        ("held.shield.kite", 0.95f, false, true),
        ("held.shield.tower", 1.15f, false, true),
        ("held.tool.blade", 0.80f, false, false),
        ("held.tool.maul", 1.00f, false, false),
        ("held.tool.builder", 0.55f, false, false),
        ("held.tool.torch", 0.55f, false, false),
        ("held.tool.lantern", 0.32f, false, false),
    ];

    [AcceptanceFact("R125")]
    public void FlamesBurnWhereTheyDid()
    {
        List<string> problems = [];
        foreach ((string id, float y, float scale, float? hangingY) in Flames)
        {
            Vector3 expected = new(0f, y * scale, 0f);
            Vector3? actual;
            if (EquipmentCatalog.Shipped.TryGet(id, out EquipmentItem? item) && item.Form == EquipmentForm.Model)
            {
                if (item.Grip == HeldGrip.Hanging && hangingY is { } hanging)
                {
                    expected = new Vector3(0f, hanging, 0f);
                }

                actual = item.FlamePoint;
            }
            else
            {
                actual = TodaysFlame(id);
            }

            string? difference = actual is { } point
                ? RulesMeasure.PointDifference(
                    new(expected.X, expected.Y, expected.Z), new(point.X, point.Y, point.Z), FlameTolerance)
                : "neither the catalogue nor today's table has a flame point";
            if (difference != null)
            {
                problems.Add($"{id}: {difference}");
            }
        }

        RulesMeasure.AssertNone("R125", problems);
    }

    [AcceptanceFact("R127")]
    public void HeldItemsKeepWhatTheSimulationUses()
    {
        var held = RulesMeasure.RecordedItems()
            .Where(item => ((string)item.Item["visualId"]!).StartsWith("held.", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(23, held.Count);
        Assert.Equal(23, Models.Length);

        List<string> problems = [];
        foreach ((string key, JsonObject recorded) in held)
        {
            if (!ContentCatalog.Shipped.TryGetItem(key, out ItemDefinition item))
            {
                problems.Add($"{key}: no item of this id");
                continue;
            }

            foreach (string line in RulesMeasure.LineDifferences(Recorded(recorded), Shipped(item)))
            {
                problems.Add($"{key} {line}");
            }
        }

        foreach ((string id, float metres, bool ranged, bool shield) in Models)
        {
            (float Metres, bool Ranged, bool Shield)? now =
                EquipmentCatalog.Shipped.TryGet(id, out EquipmentItem? item)
                    ? (item.LengthMetres, item.IsRanged, item.Grip == HeldGrip.Shield)
                    : TodaysModel(id);
            if (now is not { } model)
            {
                problems.Add($"{id}: neither the catalogue nor today's tables know it");
                continue;
            }

            if (MathF.Abs(model.Metres - metres) > LengthTolerance)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{id}: length was {metres} m, now {model.Metres} m"));
            }

            if (model.Ranged != ranged || model.Shield != shield)
            {
                problems.Add($"{id}: ranged/shield was {ranged}/{shield}, now {model.Ranged}/{model.Shield}");
            }
        }

        RulesMeasure.AssertNone("R127", problems);
    }

    // Slots, held light, reach and everything that changes a speed, of the recorded line.
    private static List<string> Recorded(JsonObject item)
    {
        List<string> lines =
        [
            "slots " + string.Join(',', item["equipSlots"]!.AsArray().Select(slot => (string)slot!)),
            $"light {(string?)item["heldLight"] ?? "None"}",
            Text($"reach {(float?)item["attackRange"] ?? 1.4f}"),
        ];
        lines.AddRange((item["modifiers"]?.AsArray() ?? [])
            .Where(m => ((string)m!["stat"]!).EndsWith("Speed", StringComparison.Ordinal))
            .Select(m => Text($"modifier {(string)m!["stat"]!} {(float)m["value"]!}")));
        foreach ((string rarity, JsonNode? ranges) in item["rolls"]?.AsObject() ?? [])
        {
            lines.AddRange(ranges!.AsArray()
                .Where(r => ((string)r!["stat"]!).EndsWith("Speed", StringComparison.Ordinal))
                .Select(r => Text($"roll {rarity} {(string)r!["stat"]!} {(float)r["min"]!} {(float)r["max"]!}")));
        }

        return lines;
    }

    // The same lines as the game reads them now.
    private static List<string> Shipped(ItemDefinition item)
    {
        List<string> lines =
        [
            "slots " + string.Join(',', item.EquipSlots),
            $"light {item.HeldLight}",
            Text($"reach {WeaponReach.ForItem(item)}"),
        ];
        lines.AddRange(item.Modifiers
            .Where(m => m.Stat.ToString().EndsWith("Speed", StringComparison.Ordinal))
            .Select(m => Text($"modifier {m.Stat} {m.Value}")));
        if (item.Rolls is { } rolls)
        {
            foreach ((string rarity, IReadOnlyList<ItemRollRange> ranges) in
                new[] { ("common", rolls.Common), ("uncommon", rolls.Uncommon), ("rare", rolls.Rare) })
            {
                lines.AddRange(ranges
                    .Where(r => r.Stat.ToString().EndsWith("Speed", StringComparison.Ordinal))
                    .Select(r => Text($"roll {rarity} {r.Stat} {r.Min} {r.Max}")));
            }
        }

        return lines;
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static Vector3? TodaysFlame(string id)
    {
        object?[] arguments = [id, null];
        return Today("WeaponMeshCatalog", "TryGetFlamePoint", arguments) is true
            && Today("HeldItemScale", "Resolve", [id]) is float scale
                ? (Vector3)arguments[1]! * scale
                : null;
    }

    private static (float, bool, bool)? TodaysModel(string id) =>
        Today("HeldItemScale", "TargetLengthMetres", [id]) is float metres
        && Today("WeaponMeshCatalog", "IsRanged", [id]) is bool ranged
        && Today("WeaponMeshCatalog", "IsShield", [id]) is bool shield
            ? (metres, ranged, shield)
            : null;

    // Null when the type or the method is gone.
    private static object? Today(string type, string method, object?[] arguments) =>
        Type.GetType($"Dream.Rendering.Actors.{type}, dream")
            ?.GetMethod(method, BindingFlags.Public | BindingFlags.Static)
            ?.Invoke(null, arguments);
}
