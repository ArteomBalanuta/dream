using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Dream.Assets;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Inventory;
using Xunit;
using EquipmentTier = Dream.Rendering.Actors.EquipmentTier;
using EquipmentTint = Dream.Rendering.Actors.EquipmentTint;
using PlayerEquipmentVisuals = Dream.Rendering.Actors.PlayerEquipmentVisuals;

namespace Dream.Tests.Acceptance.Rendering;

/// <summary>The item ids the look tests wear, typed in from the game's lists, and what each test expects to find.</summary>
internal static class LookItems
{
    public const string Cuirass = "worn.body.plate-cuirass";
    public const string Sword = "held.weapon.sword";
    public const string Leggings = "worn.legs.leather-leggings";
    public const string Boots = "worn.feet.leather-boots";
    public const string Axe = "held.weapon.axe";

    public static readonly EquipmentSlot[] WornSlots =
    [
        EquipmentSlot.Head, EquipmentSlot.Body, EquipmentSlot.Hands, EquipmentSlot.Legs, EquipmentSlot.Feet,
        EquipmentSlot.Back, EquipmentSlot.Companion,
    ];

    /// <summary>The 27 worn items.</summary>
    public static readonly string[] Worn =
    [
        .. Ids("worn.head.", "leather-cap", "iron-helm", "greathelm", "sorcerer-crown"),
        .. Ids("worn.body.", "leather-vest", "chain-hauberk", "plate-cuirass", "sorcerer-regalia"),
        .. Ids("worn.hands.", "leather-gloves", "iron-gauntlets", "plate-gauntlets", "sorcerer-gauntlets"),
        .. Ids("worn.legs.", "leather-leggings", "chain-chausses", "plated-leggings", "plate-greaves", "sorcerer-greaves"),
        .. Ids("worn.feet.", "leather-boots", "iron-boots", "plate-sabatons", "sorcerer-sabatons"),
        .. Ids("worn.back.", "travel-cloak", "hooded-cloak", "grave-mantle", "sorcerer-mantle", "gossamer-wings"),
        "worn.companion.ember-wisp",
    ];

    /// <summary>The 23 held items.</summary>
    public static readonly string[] Held =
    [
        .. Ids("held.weapon.", "dagger", "short-sword", "iron-blade", "sword", "greatsword", "axe", "hand-axe", "mace",
            "hammer", "spear", "bow", "short-bow", "staff", "bone-staff"),
        .. Ids("held.shield.", "buckler", "kite", "tower"),
        .. Ids("held.tool.", "blade", "maul", "builder", "torch", "lantern"),
        "held.gear.ward-lantern",
    ];

    public static string[] WornIn(EquipmentSlot slot) =>
        Worn.Where(id => id.StartsWith(PlayerEquipmentVisuals.PrefixFor(slot), StringComparison.Ordinal)).ToArray();

    /// <summary>The visuals wearing or holding these; a shield goes to the off hand, any other held item to the main hand.</summary>
    public static PlayerEquipmentVisuals Wearing(params string?[] ids)
    {
        PlayerEquipmentVisuals gear = default;
        foreach (string? id in ids)
        {
            if (id is null)
            {
                continue;
            }

            string part = id.Split('.')[1];
            gear = id.StartsWith("held.shield.", StringComparison.Ordinal) ? gear with { OffHand = id }
                : id.StartsWith("held.", StringComparison.Ordinal) ? gear with { MainHand = id }
                : part switch
                {
                    "head" => gear with { Head = id },
                    "body" => gear with { Body = id },
                    "hands" => gear with { Hands = id },
                    "legs" => gear with { Legs = id },
                    "feet" => gear with { Feet = id },
                    "back" => gear with { Back = id },
                    _ => gear with { Companion = id },
                };
        }

        return gear;
    }

    public static void AssertKnown(string requirement, IEquipmentCatalog catalog, params string[] ids)
    {
        string[] missing = ids.Where(id => !catalog.TryGet(id, out _)).ToArray();
        Assert.True(missing.Length == 0,
            $"{requirement}: {ids.Length} items expected in the catalogue, {ids.Length - missing.Length} found; missing {string.Join(", ", missing.Take(8))}");
    }

    public static void AssertBody(string requirement)
    {
        string body = AssetPaths.Animation(HumanFigure.PlayerModelPath);
        Assert.True(File.Exists(body), $"{requirement}: the body {body} expected, none found");
    }

    /// <summary>The body and these items are shipped as models.</summary>
    public static void AssertModels(string requirement, params string[] ids)
    {
        AssertBody(requirement);
        foreach (string id in ids)
        {
            string file = AssetPaths.Animation(Path.Combine("equipment", id + ".glb"));
            Assert.True(File.Exists(file), $"{requirement}: the model {file} expected, none found");
            Assert.True(EquipmentCatalog.Shipped.TryGet(id, out EquipmentItem? item) && item.Form == EquipmentForm.Model,
                $"{requirement}: the catalogue's {id} expected to be a model, it is {item?.Form.ToString() ?? "unknown"}");
        }
    }

    private static IEnumerable<string> Ids(string prefix, params string[] names) => names.Select(name => prefix + name);
}

/// <summary>The shipped catalogue, with chosen items swapped for their part stand-ins or for other tints.</summary>
internal sealed class LookCatalog : IEquipmentCatalog
{
    private readonly IEquipmentCatalog _inner;
    private readonly Func<EquipmentItem, EquipmentItem> _swap;
    private readonly Dictionary<string, EquipmentItem> _swapped = new(StringComparer.Ordinal);

    private LookCatalog(Func<EquipmentItem, EquipmentItem> swap)
    {
        _inner = EquipmentCatalog.Shipped;
        _swap = swap;
    }

    /// <summary>These ids answer with <see cref="IEquipmentCatalog.WithoutModel"/>.</summary>
    public static LookCatalog StandIns(params string[] ids) =>
        new(item => ids.Contains(item.VisualId) ? EquipmentCatalog.Shipped.WithoutModel(item) : item);

    /// <summary>This id wears the given tier and tint.</summary>
    public static LookCatalog Retinted(string id, EquipmentTier tier, EquipmentTint tint) =>
        new(item => item.VisualId != id ? item : new EquipmentItem
        {
            Index = item.Index,
            VisualId = item.VisualId,
            Slot = item.Slot,
            Form = item.Form,
            ModelPath = item.ModelPath,
            PartsId = item.PartsId,
            SetId = item.SetId,
            Tier = tier,
            Tint = tint,
            Draws = item.Draws,
            Min = item.Min,
            Max = item.Max,
            HiddenRegions = item.HiddenRegions,
            Grip = item.Grip,
            Socket = item.Socket,
            Kind = item.Kind,
            IsRanged = item.IsRanged,
            LengthMetres = item.LengthMetres,
            FlamePoint = item.FlamePoint,
            SecondHand = item.SecondHand,
            PartsOffset = item.PartsOffset,
        });

    public IReadOnlyList<EquipmentItem> Items => _inner.Items.Select(Swap).ToArray();

    public IReadOnlyList<EquipmentSet> Sets => _inner.Sets;

    public ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot slot) => _inner.InSlot(slot).ToArray().Select(Swap).ToArray();

    public bool TryGet(string? visualId, [NotNullWhen(true)] out EquipmentItem? item)
    {
        bool known = _inner.TryGet(visualId, out item);
        if (known)
        {
            item = Swap(item!);
        }

        return known;
    }

    public EquipmentItem Resolve(EquipmentSlot slot, string visualId) => Swap(_inner.Resolve(slot, visualId));

    public EquipmentItem WithoutModel(EquipmentItem item) => _inner.WithoutModel(item);

    private EquipmentItem Swap(EquipmentItem item)
    {
        lock (_swapped)
        {
            if (!_swapped.TryGetValue(item.VisualId, out EquipmentItem? swapped))
            {
                _swapped[item.VisualId] = swapped = _swap(item);
            }

            return swapped;
        }
    }
}
