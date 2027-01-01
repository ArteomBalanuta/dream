using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.Outfit;

// The meshes of one figure as one frame draws them: the body first, then what is worn, then what is held.
internal sealed class FigurePieces
{
    internal const int Capacity = 1 + PlayerEquipmentVisuals.FieldCount;

    private readonly IActorMesh[] _meshes = new IActorMesh[Capacity];
    private readonly Matrix4[] _models = new Matrix4[Capacity];
    private readonly Matrix4[] _inRig = new Matrix4[Capacity];
    private readonly EquipmentTint[] _tints = new EquipmentTint[Capacity];

    internal int Count { get; private set; }

    // The regions the body leaves out.
    internal BodyRegions Hidden { get; private set; }

    internal IActorMesh Mesh(int piece) => _meshes[piece];

    internal ref readonly Matrix4 Model(int piece) => ref _models[piece];

    internal ref readonly EquipmentTint Tint(int piece) => ref _tints[piece];

    internal BodyRegions HiddenOf(int piece) => piece == 0 ? Hidden : BodyRegions.None;

    internal void Start(BodyRegions hidden)
    {
        Count = 0;
        Hidden = hidden;
    }

    // inRig takes the mesh's rest box to where the piece is in rig space; model is what it is drawn with.
    internal void Add(IActorMesh mesh, in Matrix4 model, in Matrix4 inRig, in EquipmentTint tint)
    {
        _meshes[Count] = mesh;
        _models[Count] = model;
        _inRig[Count] = inRig;
        _tints[Count] = tint;
        Count++;
    }

    internal void CopyFrom(FigurePieces other)
    {
        Start(other.Hidden);
        for (int i = 0; i < other.Count; i++)
        {
            Add(other._meshes[i], in other._models[i], in other._inRig[i], in other._tints[i]);
        }
    }

    // Eight corners for each piece, in rig space.
    internal void AppendCorners(List<Vector3> corners)
    {
        for (int i = 0; i < Count; i++)
        {
            Vector3 min = _meshes[i].Min;
            Vector3 max = _meshes[i].Max;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 at = new(
                    (corner & 1) == 0 ? min.X : max.X,
                    (corner & 2) == 0 ? min.Y : max.Y,
                    (corner & 4) == 0 ? min.Z : max.Z);
                corners.Add(Vector3.TransformPosition(at, _inRig[i]));
            }
        }
    }
}

// What one actor wears, resolved to meshes, and what was last drawn of it. Pooled; holds no GL object.
internal sealed class ActorOutfit
{
    // One entry per slot of PlayerEquipmentVisuals.KeyFields.
    private readonly EquipmentItem?[] _forms = new EquipmentItem?[PlayerEquipmentVisuals.FieldCount];
    private readonly IActorMesh?[] _meshes = new IActorMesh?[PlayerEquipmentVisuals.FieldCount];
    private readonly string?[] _waiting = new string?[PlayerEquipmentVisuals.FieldCount];
    private PlayerEquipmentVisuals _equipment;

    internal string? Identity { get; set; }

    // The regions that the forms drawn now cover.
    internal BodyRegions Hidden { get; private set; }

    internal Matrix4[] Palette { get; } = new Matrix4[HumanJoints.Count];

    // The frame and pose revision the palette was made for.
    internal int PaletteFrame { get; set; } = -1;

    internal uint PaletteRevision { get; set; }

    internal FigurePieces Pieces { get; } = new();

    // The frame it was last drawn in, with the matrix and report of the pose it was drawn from.
    internal int DrawnFrame { get; set; } = -1;

    internal Matrix4 ModelMatrix { get; set; }

    internal ActorAnimationReport Report { get; set; }

    internal EquipmentItem? Form(int field) => _forms[field];

    internal IActorMesh? Mesh(int field) => _meshes[field];

    // The form of an item that can be drawn now: its model once that is loaded, else the form without one.
    internal static EquipmentItem DrawnForm(
        IEquipmentCatalog catalog, IActorMeshes meshes, EquipmentItem item, out IActorMesh? model, out bool loading)
    {
        model = null;
        loading = false;
        if (item is { Form: EquipmentForm.Model, ModelPath: { } path })
        {
            AsyncResourceState state = meshes.Request(path, out model);
            if (state == AsyncResourceState.Ready && model is not null)
            {
                return item;
            }

            model = null;
            loading = IsLoading(state);
        }

        return catalog.WithoutModel(item);
    }

    internal static bool IsLoading(AsyncResourceState state) =>
        state is AsyncResourceState.Pending or AsyncResourceState.NotRequested;

    // Resolves every slot again when the equipment changed or a model it waits for has finished.
    internal void Refresh(IEquipmentCatalog catalog, IActorMeshes meshes, in PlayerEquipmentVisuals equipment)
    {
        if (_equipment == equipment && !AnyFinished(meshes))
        {
            return;
        }

        _equipment = equipment;
        Hidden = BodyRegions.None;
        for (int field = 0; field < PlayerEquipmentVisuals.FieldCount; field++)
        {
            Clear(field);
            EquipmentSlot slot = PlayerEquipmentVisuals.KeyFields[field];
            string? id = equipment.Get(slot);
            if (string.IsNullOrEmpty(id))
            {
                continue;
            }

            EquipmentItem item = catalog.Resolve(slot, id);
            EquipmentItem form = DrawnForm(catalog, meshes, item, out IActorMesh? model, out bool loading);
            _forms[field] = form;
            _meshes[field] = model ?? meshes.StandIn(form);
            _waiting[field] = loading ? item.ModelPath : null;
            foreach (string name in form.HiddenRegions.Span)
            {
                if (HumanJoints.TryParseRegion(name, out BodyRegions region))
                {
                    Hidden |= region;
                }
            }
        }
    }

    internal void Reset()
    {
        for (int field = 0; field < PlayerEquipmentVisuals.FieldCount; field++)
        {
            Clear(field);
        }

        _equipment = default;
        Identity = null;
        Hidden = BodyRegions.None;
        PaletteFrame = -1;
        DrawnFrame = -1;
    }

    private void Clear(int field)
    {
        _forms[field] = null;
        _meshes[field] = null;
        _waiting[field] = null;
    }

    private bool AnyFinished(IActorMeshes meshes)
    {
        foreach (string? path in _waiting)
        {
            if (path is not null && !IsLoading(meshes.Request(path, out _)))
            {
                return true;
            }
        }

        return false;
    }
}
