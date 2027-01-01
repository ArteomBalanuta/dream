using System.Diagnostics.CodeAnalysis;
using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.Equipment;

// Every item the game can draw: those of animations/equipment with a model, every other id of today as its part
// model, and the plain form of each drawn slot. All of it is made at load; afterwards nothing changes or allocates.
public sealed class EquipmentCatalog : IEquipmentCatalog
{
    private const int MaxManifests = 512;

    private static readonly Lazy<IEquipmentCatalog> ShippedCatalog =
        new(() => Load(AssetPaths.Animation("equipment"), Console.WriteLine));

    private readonly EquipmentItem[] _items;
    private readonly EquipmentSet[] _sets;
    private readonly Dictionary<string, EquipmentItem> _byId;
    private readonly Dictionary<EquipmentItem, EquipmentItem> _withoutModel = [];

    // Indexed by slot; the generic form is null where nothing is drawn.
    private readonly EquipmentItem[][] _inSlot = new EquipmentItem[EquipmentSlots.Count][];
    private readonly EquipmentItem?[] _generic = new EquipmentItem?[EquipmentSlots.Count];

    private EquipmentCatalog(Dictionary<string, (EquipmentManifest Manifest, string ModelPath)> models)
    {
        // By id, how to make the item once its place in the order is known.
        SortedDictionary<string, Func<int, EquipmentItem>> makers = new(StringComparer.Ordinal);
        foreach (string id in PartEquipment.Ids)
        {
            makers[id] = index => Part(index, id);
        }

        foreach ((string id, (EquipmentManifest manifest, string path)) in models)
        {
            makers[id] = index => Model(index, manifest, path);
        }

        foreach ((EquipmentSlot slot, string id, string partsId) in GenericEquipment.Forms)
        {
            makers[id] = index => GenericEquipment.Item(index, slot, id, partsId);
        }

        _items = [.. makers.Values.Select((make, index) => make(index))];
        _byId = _items.ToDictionary(item => item.VisualId, StringComparer.Ordinal);

        foreach ((EquipmentSlot slot, string id, _) in GenericEquipment.Forms)
        {
            _generic[(int)slot] = _byId[id];
        }

        _generic[(int)EquipmentSlot.OffHand] = _generic[(int)EquipmentSlot.MainHand];

        for (int slot = 0; slot < _inSlot.Length; slot++)
        {
            _inSlot[slot] = [.. _items.Where(item => (int)item.Slot == slot)];
        }

        _sets = [.. PartEquipment.Sets.Select(set =>
            new EquipmentSet(set.Id, set.Title, _items.Where(item => item.SetId == set.Id).ToArray()))];

        foreach (EquipmentItem item in _items.Where(item => item.Form == EquipmentForm.Model))
        {
            _withoutModel[item] = Plain(item);
        }
    }

    // The folder of the game, read at the first use.
    public static IEquipmentCatalog Shipped => ShippedCatalog.Value;

    // Reads the manifests of a folder. A file that is broken or has no place there is logged once, here, and the
    // item stands as if it had none. No model file is opened.
    public static IEquipmentCatalog Load(string folder, Action<string> log) => new EquipmentCatalog(Read(folder, log));

    public IReadOnlyList<EquipmentItem> Items => _items;

    public IReadOnlyList<EquipmentSet> Sets => _sets;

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

    private static Dictionary<string, (EquipmentManifest, string)> Read(string folder, Action<string> log)
    {
        Dictionary<string, (EquipmentManifest, string)> models = new(StringComparer.Ordinal);
        string[] names;
        try
        {
            names = Directory.Exists(folder)
                ? [.. Directory.GetFiles(folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log($"equipment: {folder} cannot be read: {exception.Message}");
            return models;
        }

        if (names.Length == 0)
        {
            log($"equipment: no manifest in {folder}; part models are drawn");
            return models;
        }

        string[] manifests = [.. names.Where(name => name.EndsWith(".json", StringComparison.Ordinal))];
        HashSet<string> ids = new(manifests.Select(name => name[..^".json".Length]), StringComparer.Ordinal);
        foreach (string name in names.Except(manifests))
        {
            string? owner = Stem(name, ".drop.glb") ?? Stem(name, ".glb");
            if (owner is null)
            {
                log($"equipment: {name} is neither a manifest nor a model");
            }
            else if (!ids.Contains(owner))
            {
                log($"equipment:{owner}: {name} has no manifest");
            }
        }

        if (manifests.Length > MaxManifests)
        {
            log($"equipment: {manifests.Length} manifests, only the first {MaxManifests} are read");
        }

        foreach (string name in manifests.Take(MaxManifests))
        {
            string id = name[..^".json".Length];
            string model = Path.Combine(folder, id + ".glb");
            if (!EquipmentManifestReader.TryRead(Path.Combine(folder, name), out EquipmentManifest? manifest, out string why))
            {
                log($"equipment:{id}: {why}");
            }
            else if (!File.Exists(model))
            {
                log($"equipment:{id}: {id}.glb is missing");
            }
            else
            {
                models[id] = (manifest, model);
            }
        }

        return models;
    }

    private static string? Stem(string name, string ending) =>
        name.EndsWith(ending, StringComparison.Ordinal) ? name[..^ending.Length] : null;

    private static EquipmentItem Part(int index, string id)
    {
        bool worn = ArmourMeshCatalog.IsKnown(id);
        bool shield = WeaponMeshCatalog.IsShield(id);
        EquipmentSlot slot = worn
            ? Enum.Parse<EquipmentSlot>(id.Split('.')[1], ignoreCase: true)
            : shield ? EquipmentSlot.OffHand : EquipmentSlot.MainHand;
        (Vector3 min, Vector3 max) = PartEquipment.Bounds(id);
        return new EquipmentItem
        {
            Index = index,
            VisualId = id,
            Slot = slot,
            Form = EquipmentForm.Parts,
            PartsId = id,
            SetId = PartEquipment.SetOf(id),
            Tier = EquipmentTintCatalog.TierOf(id),
            Tint = EquipmentTintCatalog.Resolve(id),
            Draws = 1,
            Min = min,
            Max = max,
            Grip = worn ? HeldGrip.None : shield ? HeldGrip.Shield : HeldGrip.Hand,
            Socket = worn ? null : shield ? "shield" : "grip",
            IsRanged = WeaponMeshCatalog.IsRanged(id),
            LengthMetres = worn ? 0f : HeldItemScale.TargetLengthMetres(id),
            FlamePoint = PartEquipment.Flame(id),
        };
    }

    private static EquipmentItem Model(int index, EquipmentManifest manifest, string path) => new()
    {
        Index = index,
        VisualId = manifest.Id,
        Slot = manifest.Slot,
        Form = EquipmentForm.Model,
        ModelPath = path,
        PartsId = PartEquipment.IsKnown(manifest.Id) ? manifest.Id : GenericEquipment.PartsIdOf(manifest.Slot),
        SetId = manifest.SetId,
        Tier = manifest.Tier,
        Tint = EquipmentTintCatalog.TintFor(manifest.Tier),
        Draws = manifest.Draws,
        Min = manifest.Min,
        Max = manifest.Max,
        HiddenRegions = manifest.Hides,
        Grip = manifest.Held?.Grip ?? HeldGrip.None,
        Socket = manifest.Held?.Socket,
        Kind = manifest.Held?.Kind,
        IsRanged = manifest.Held?.Ranged ?? false,
        LengthMetres = manifest.Held?.LengthMetres ?? 0f,
        FlamePoint = manifest.Held?.Flame,
        SecondHand = manifest.Held?.SecondHand,
    };

    // The item as it is drawn without its model: the part model of its id, or the plain form of its slot.
    private static EquipmentItem Plain(EquipmentItem item)
    {
        bool parts = PartEquipment.IsKnown(item.VisualId);
        Vector3 offset = item.Grip == HeldGrip.Hanging ? PartEquipment.HangingOffset(item.PartsId) : Vector3.Zero;
        (Vector3 min, Vector3 max) = PartEquipment.Bounds(item.PartsId);
        Vector3? flame = null;
        if (parts && item.FlamePoint is not null)
        {
            // A part model that names no flame burns where the model did.
            flame = PartEquipment.Flame(item.PartsId) is Vector3 own ? own + offset : item.FlamePoint;
        }

        return new EquipmentItem
        {
            Index = item.Index,
            VisualId = item.VisualId,
            Slot = item.Slot,
            Form = parts ? EquipmentForm.Parts : EquipmentForm.Generic,
            PartsId = item.PartsId,
            SetId = item.SetId,
            Tier = item.Tier,
            Tint = item.Tint,
            Draws = 1,
            Min = min + offset,
            Max = max + offset,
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
}
