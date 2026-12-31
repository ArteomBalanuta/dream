using System.Diagnostics.CodeAnalysis;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Tests.Support.Figure;

// A catalogue made in memory: the plain form of each drawn slot and a few items of every form and grip.
internal sealed class StandInEquipmentCatalog : IEquipmentCatalog
{
    private static readonly string[] SetIds = ["leather", "iron", "plate", "sorcerer"];

    private readonly EquipmentItem[] _items;
    private readonly EquipmentSet[] _sets;
    private readonly EquipmentItem[][] _inSlot = new EquipmentItem[EquipmentSlots.Count][];
    private readonly EquipmentItem?[] _generic = new EquipmentItem?[EquipmentSlots.Count];
    private readonly Dictionary<string, EquipmentItem> _byId;
    private readonly Dictionary<EquipmentItem, EquipmentItem> _withoutModel = [];

    public StandInEquipmentCatalog(params EquipmentItem[] more)
    {
        Dictionary<string, EquipmentItem> chosen = new(StringComparer.Ordinal);
        foreach (EquipmentItem item in BuiltIn().Concat(more))
        {
            chosen[item.VisualId] = item;
        }

        _items = [.. chosen.Values.OrderBy(item => item.VisualId, StringComparer.Ordinal).Select((item, index) => Copy(item, index))];
        _byId = _items.ToDictionary(item => item.VisualId, StringComparer.Ordinal);
        _sets = [.. SetIds.Select(id => new EquipmentSet(id, $"The {id} set", _items.Where(item => item.SetId == id).ToArray()))];
        for (int slot = 0; slot < _inSlot.Length; slot++)
        {
            _inSlot[slot] = [.. _items.Where(item => (int)item.Slot == slot)];
        }

        EquipmentItem held = _byId["held.generic"];
        _generic[(int)EquipmentSlot.MainHand] = held;
        _generic[(int)EquipmentSlot.OffHand] = held;
        _generic[(int)EquipmentSlot.Head] = _byId["worn.head.leather-cap"];
        _generic[(int)EquipmentSlot.Body] = _byId["worn.body.leather-vest"];
        _generic[(int)EquipmentSlot.Hands] = _byId["worn.hands.leather-gloves"];
        _generic[(int)EquipmentSlot.Legs] = _byId["worn.legs.leather-leggings"];
        _generic[(int)EquipmentSlot.Feet] = _byId["worn.feet.leather-boots"];
        _generic[(int)EquipmentSlot.Back] = _byId["worn.back.travel-cloak"];
        _generic[(int)EquipmentSlot.Companion] = _byId["worn.companion.ember-wisp"];

        foreach (EquipmentItem item in _items.Where(item => item.Form == EquipmentForm.Model))
        {
            _withoutModel[item] = PartsForm(item);
        }
    }

    public IReadOnlyList<EquipmentItem> Items => _items;

    public IReadOnlyList<EquipmentSet> Sets => _sets;

    // A held item without a grip takes the usual one of its hand.
    public static EquipmentItem Item(
        string visualId,
        EquipmentSlot slot,
        EquipmentForm form = EquipmentForm.Model,
        HeldGrip grip = HeldGrip.None) => Make(visualId, slot, form, grip);

    public ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot slot) => (int)slot < _inSlot.Length ? _inSlot[(int)slot] : [];

    public bool TryGet(string? visualId, [NotNullWhen(true)] out EquipmentItem? item)
    {
        item = null;
        return visualId is not null && _byId.TryGetValue(visualId, out item);
    }

    public EquipmentItem Resolve(EquipmentSlot slot, string visualId)
    {
        EquipmentItem generic = ((int)slot < _generic.Length ? _generic[(int)slot] : null)
            ?? throw new ArgumentOutOfRangeException(nameof(slot), slot, "Nothing is drawn in this slot.");
        return TryGet(visualId, out EquipmentItem? item) ? item : generic;
    }

    public EquipmentItem WithoutModel(EquipmentItem item) => _withoutModel.GetValueOrDefault(item, item);

    private static IEnumerable<EquipmentItem> BuiltIn()
    {
        yield return Make("held.generic", EquipmentSlot.MainHand, EquipmentForm.Generic);
        yield return Make("worn.head.leather-cap", EquipmentSlot.Head, EquipmentForm.Generic);
        yield return Make("worn.body.leather-vest", EquipmentSlot.Body, EquipmentForm.Generic);
        yield return Make("worn.hands.leather-gloves", EquipmentSlot.Hands, EquipmentForm.Generic);
        yield return Make("worn.legs.leather-leggings", EquipmentSlot.Legs, EquipmentForm.Generic);
        yield return Make("worn.feet.leather-boots", EquipmentSlot.Feet, EquipmentForm.Generic);
        yield return Make("worn.back.travel-cloak", EquipmentSlot.Back, EquipmentForm.Generic);
        yield return Make("worn.companion.ember-wisp", EquipmentSlot.Companion, EquipmentForm.Generic);

        yield return Make("worn.head.stitched-hood", EquipmentSlot.Head, EquipmentForm.Parts, setId: "leather");
        yield return Make("worn.feet.soft-boots", EquipmentSlot.Feet, EquipmentForm.Parts, setId: "leather");
        yield return Make("worn.head.iron-helm", EquipmentSlot.Head, EquipmentForm.Model, setId: "iron", hidden: ["scalp"]);
        yield return Make("worn.legs.chain-chausses", EquipmentSlot.Legs, EquipmentForm.Parts, setId: "iron");
        yield return Make(
            "worn.body.plate-cuirass", EquipmentSlot.Body, EquipmentForm.Model, setId: "plate", hidden: ["chest", "belly"]);
        yield return Make("worn.hands.plate-gauntlets", EquipmentSlot.Hands, EquipmentForm.Model, setId: "plate");
        yield return Make("worn.head.sorcerer-crown", EquipmentSlot.Head, EquipmentForm.Model, setId: "sorcerer");
        yield return Make("worn.body.sorcerer-regalia", EquipmentSlot.Body, EquipmentForm.Parts, setId: "sorcerer");

        yield return Make("held.weapon.sword", EquipmentSlot.MainHand, EquipmentForm.Model, kind: "one-hand-blade");
        yield return Make("held.weapon.bow", EquipmentSlot.MainHand, EquipmentForm.Parts, kind: "bow", ranged: true);
        yield return Make("held.shield.kite", EquipmentSlot.OffHand, EquipmentForm.Model, kind: "shield");
        yield return Make(
            "held.tool.torch", EquipmentSlot.MainHand, EquipmentForm.Model, kind: "light", flame: new Vector3(0f, 0.617f, 0f));
        yield return Make(
            "held.tool.lantern",
            EquipmentSlot.MainHand,
            EquipmentForm.Model,
            HeldGrip.Hanging,
            kind: "light",
            flame: new Vector3(0f, -0.31f, 0f));
    }

    private static EquipmentItem Make(
        string visualId,
        EquipmentSlot slot,
        EquipmentForm form,
        HeldGrip grip = HeldGrip.None,
        string? setId = null,
        string[]? hidden = null,
        string? kind = null,
        bool ranged = false,
        Vector3? flame = null)
    {
        bool held = slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand;
        if (held && grip == HeldGrip.None)
        {
            grip = slot == EquipmentSlot.OffHand ? HeldGrip.Shield : HeldGrip.Hand;
        }

        return new EquipmentItem
        {
            Index = 0,
            VisualId = visualId,
            Slot = slot,
            Form = form,
            ModelPath = form == EquipmentForm.Model ? $"equipment/{visualId}.glb" : null,
            PartsId = visualId,
            SetId = setId,
            Tier = EquipmentTier.Common,
            Tint = EquipmentTint.Neutral,
            Draws = 1,
            Min = new Vector3(-0.1f),
            Max = new Vector3(0.1f),
            HiddenRegions = form == EquipmentForm.Model ? hidden : null,
            Grip = grip,
            Socket = !held ? null : grip == HeldGrip.Shield ? "shield" : "grip",
            Kind = kind,
            IsRanged = ranged,
            LengthMetres = held ? 0.5f : 0f,
            FlamePoint = flame,
        };
    }

    // The part model of a Model item. That of a hanging one has its hand inside it, so it moves down.
    private static EquipmentItem PartsForm(EquipmentItem item)
    {
        Vector3 offset = item.Grip == HeldGrip.Hanging ? new Vector3(0f, -0.36f, 0f) : Vector3.Zero;
        Vector3 flame = item.Grip == HeldGrip.Hanging ? new Vector3(0f, 0.05f, 0f) : new Vector3(0f, 0.6f, 0f);
        return Copy(
            item,
            item.Index,
            EquipmentForm.Parts,
            offset,
            item.FlamePoint is null ? null : flame + offset);
    }

    private static EquipmentItem Copy(EquipmentItem item, int index) =>
        Copy(item, index, item.Form, item.PartsOffset, item.FlamePoint);

    private static EquipmentItem Copy(EquipmentItem item, int index, EquipmentForm form, Vector3 offset, Vector3? flame) => new()
    {
        Index = index,
        VisualId = item.VisualId,
        Slot = item.Slot,
        Form = form,
        ModelPath = form == EquipmentForm.Model ? item.ModelPath : null,
        PartsId = item.PartsId,
        SetId = item.SetId,
        Tier = item.Tier,
        Tint = item.Tint,
        Draws = item.Draws,
        Min = item.Min + offset,
        Max = item.Max + offset,
        HiddenRegions = form == EquipmentForm.Model ? item.HiddenRegions : null,
        Grip = item.Grip,
        Socket = item.Socket,
        Kind = item.Kind,
        IsRanged = item.IsRanged,
        LengthMetres = item.LengthMetres,
        FlamePoint = flame,
        SecondHand = item.SecondHand,
        PartsOffset = offset,
    };
}
