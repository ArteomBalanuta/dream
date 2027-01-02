using OpenTK.Mathematics;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Shadows;
using Dream.Simulation.Inventory;

namespace Dream.Rendering.Outfit;

public readonly record struct FigureRequest(
    ActorKey Actor, string? Identity,
    string BodyPath,                        // player body or a villager's own model
    PlayerEquipmentVisuals Equipment,       // default for villagers
    int ShadowOwnerId,                      // the id whose held light this body must not shade
    bool Silhouette, Vector3 Rim, Vector3 RimEye);

// The one drawing sequence of the new figure: body, worn and held items of an actor from its one pose and
// one palette, in the visible pass and in the shadows. Render thread only.
public sealed class FigureRenderer : IActorDrawFacts, IDisposable
{
    // Fields of PlayerEquipmentVisuals.KeyFields: the two hands come first, what is worn follows.
    private const int MainHandField = 0, OffHandField = 1, FirstWornField = 2;

    private static readonly Matrix4[] InverseBind =
        [.. HumanJoints.RestPositions.Select(rest => Matrix4.CreateTranslation(-rest))];

    private static readonly int GripL = HumanJoints.SocketIndexOf(HumanJoints.GripL);
    private static readonly int GripR = HumanJoints.SocketIndexOf(HumanJoints.GripR);
    private static readonly int ShieldL = HumanJoints.SocketIndexOf(HumanJoints.ShieldL);
    private static readonly int ShieldR = HumanJoints.SocketIndexOf(HumanJoints.ShieldR);
    private static readonly int OldShieldL = HumanJoints.SocketIndexOf(HumanJoints.OldShieldL);
    private static readonly int OldShieldR = HumanJoints.SocketIndexOf(HumanJoints.OldShieldR);

    private readonly IEquipmentCatalog _catalog;
    private readonly IActorPoseSource _poses;
    private readonly Action<string> _logOnce;
    private readonly IActorMeshes _meshes;
    private readonly FigureCasters _casters = new();

    // Bounds and animation are looked up in these before anything else is read: a capture may ask a renderer
    // that was made without its constructor and has only its collections.
    private readonly Dictionary<ActorKey, ActorOutfit> _outfits = [];
    private readonly Stack<ActorOutfit> _pool = new();
    private readonly HashSet<ActorKind> _unposed = [];
    private int _frame;
    private bool _disposed;

    // Draws the actor files of the game. An actor is left out while its body loads.
    public FigureRenderer(IEquipmentCatalog catalog, IActorPoseSource poses, Action<string> logOnce)
        : this(catalog, poses, logOnce, new ActorMeshes(logOnce))
    {
    }

    internal FigureRenderer(IEquipmentCatalog catalog, IActorPoseSource poses, Action<string> logOnce, IActorMeshes meshes)
    {
        _catalog = catalog;
        _poses = poses;
        _logOnce = logOnce;
        _meshes = meshes;
    }

    // False records nothing to cast from.
    internal bool RecordsShadows { get; set; } = ShadowSettings.Enabled;

    // Starts the load of the player's body and the building of every stand-in: the mannequin, and the form
    // without a model of each item, which is what is drawn while there is no model.
    public void Preload()
    {
        _meshes.Request(HumanFigure.PlayerModelPath, out _);
        _meshes.PreloadStandIns([null, .. _catalog.Items.Select(_catalog.WithoutModel)]);
    }

    // Preloaded stand-ins that are still to come.
    internal int PendingStandIns => _disposed ? 0 : _meshes.PendingStandIns;

    // Once, before the first Draw of a frame.
    public void BeginFrame() => _frame++;

    // False, and nothing drawn: the actor has no pose. An actor whose body is still loading is left out.
    public bool Draw(Shader actor, in Matrix4 view, in Matrix4 projection, Vector3 eye, in FigureRequest request)
    {
        LastDrawCalls = 0;
        if (_disposed)
        {
            return false;
        }

        if (!_poses.TryGet(request.Actor, out ActorPose? pose))
        {
            if (_unposed.Add(request.Actor.Kind))
            {
                _logOnce($"figure: no pose for a {request.Actor.Kind}; it is not drawn");
            }

            return false;
        }

        ActorOutfit outfit = OutfitOf(request.Actor, request.Identity);
        AsyncResourceState state = _meshes.Request(request.BodyPath, out IActorMesh? body);
        if (state == AsyncResourceState.Failed)
        {
            body = _meshes.StandIn(null);
        }

        if (body is null)
        {
            // The gear loads beside the body; stand-ins are made once there is a figure to put them on.
            RequestGear(request.Equipment);
            outfit.DrawnFrame = -1;
            return true;
        }

        outfit.Refresh(_catalog, _meshes, request.Equipment);
        SolvePalette(outfit, pose);
        Assemble(outfit, pose, body);

        if (request.Silhouette)
        {
            Pass(actor, in view, in projection, eye, outfit, silhouette: true, ActorPass.SilhouetteTint, Vector3.Zero, Vector3.Zero);
        }

        Pass(actor, in view, in projection, eye, outfit, silhouette: false,
            ActorFlash.Offset(pose.HitFlash), request.Rim, request.RimEye);

        LastDrawCalls = outfit.Pieces.Count;
        outfit.DrawnFrame = _frame;
        outfit.ModelMatrix = pose.ModelMatrix;
        outfit.Report = pose.Report;
        if (RecordsShadows)
        {
            Matrix4 root = outfit.Palette[0] * pose.ModelMatrix;
            _casters.Add(request.Actor, request.ShadowOwnerId, in root, outfit.Palette, outfit.Pieces);
        }

        return true;
    }

    private void RequestGear(in PlayerEquipmentVisuals equipment)
    {
        for (int field = 0; field < PlayerEquipmentVisuals.FieldCount; field++)
        {
            EquipmentSlot slot = PlayerEquipmentVisuals.KeyFields[field];
            string? id = equipment.Get(slot);
            if (!string.IsNullOrEmpty(id)
                && _catalog.Resolve(slot, id) is { Form: EquipmentForm.Model, ModelPath: { } path })
            {
                _meshes.Request(path, out _);
            }
        }
    }

    // Last frame's figures.
    public void DrawCasters(Shader depth, in ShadowCasterView view) => _casters.Draw(_meshes, depth, in view);

    public void ClearCasters() => _casters.Clear();

    // The actor left.
    public void Forget(ActorKey actor)
    {
        if (_outfits.Remove(actor, out ActorOutfit? outfit))
        {
            outfit.Reset();
            _pool.Push(outfit);
        }

        _casters.Remove(actor);
    }

    // Of the last Draw, visible pass only.
    public int LastDrawCalls { get; private set; }

    public bool TryGetFlamePoint(ActorKey actor, string? identity, in PlayerEquipmentVisuals shown, out Vector3 point)
    {
        point = Vector3.Zero;
        // Only two identities that are both named can disagree. The local player is drawn without one and asked
        // for by session, and may be asked for before its first draw: neither may lose its flame.
        return !_disposed
            && !(identity is not null
                && _outfits.TryGetValue(actor, out ActorOutfit? drawn)
                && drawn.Identity is not null
                && !string.Equals(drawn.Identity, identity, StringComparison.Ordinal))
            && _poses.TryGet(actor, out ActorPose? pose)
            && (TryGetFlame(pose, EquipmentSlot.OffHand, shown.OffHand, out point)
                || TryGetFlame(pose, EquipmentSlot.MainHand, shown.MainHand, out point));
    }

    public bool TryAppendBounds(ActorKey actor, List<Vector3> corners, out Matrix4 modelMatrix)
    {
        if (!_outfits.TryGetValue(actor, out ActorOutfit? outfit) || outfit.DrawnFrame != _frame)
        {
            modelMatrix = Matrix4.Identity;
            return false;
        }

        outfit.Pieces.AppendCorners(corners);
        modelMatrix = outfit.ModelMatrix;
        return true;
    }

    public bool TryGetAnimation(ActorKey actor, out ActorAnimationReport report)
    {
        if (!_outfits.TryGetValue(actor, out ActorOutfit? outfit) || outfit.DrawnFrame != _frame)
        {
            report = default;
            return false;
        }

        report = outfit.Report;
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _outfits.Clear();
        _pool.Clear();
        _casters.Clear();
        _meshes.Dispose();
    }

    // The off hand's item goes left; the main hand's goes right unless the pose says otherwise. A shield that
    // has its model sits on the new shield socket, its stand-in where the old figure carried it.
    private static int SocketOf(EquipmentItem form, bool offHand, bool mainHandInLeft)
    {
        bool left = offHand || mainHandInLeft;
        if (form.Grip != HeldGrip.Shield)
        {
            return left ? GripL : GripR;
        }

        if (form.Form == EquipmentForm.Model)
        {
            return left ? ShieldL : ShieldR;
        }

        return left ? OldShieldL : OldShieldR;
    }

    private ActorOutfit OutfitOf(ActorKey actor, string? identity)
    {
        if (!_outfits.TryGetValue(actor, out ActorOutfit? outfit))
        {
            outfit = _pool.TryPop(out ActorOutfit? pooled) ? pooled : new ActorOutfit();
            outfit.Identity = identity;
            _outfits.Add(actor, outfit);
        }
        else if (!string.Equals(outfit.Identity, identity, StringComparison.Ordinal))
        {
            // Another actor under the same key inherits neither outfit nor shadow.
            outfit.Reset();
            outfit.Identity = identity;
            _casters.Remove(actor);
        }

        return outfit;
    }

    // Once per actor and frame.
    private void SolvePalette(ActorOutfit outfit, ActorPose pose)
    {
        if (outfit.PaletteFrame == _frame && outfit.PaletteRevision == pose.Revision)
        {
            return;
        }

        ReadOnlySpan<Matrix4> joints = pose.Joints;
        for (int i = 0; i < outfit.Palette.Length; i++)
        {
            outfit.Palette[i] = InverseBind[i] * joints[i];
        }

        outfit.PaletteFrame = _frame;
        outfit.PaletteRevision = pose.Revision;
    }

    private static void Assemble(ActorOutfit outfit, ActorPose pose, IActorMesh body)
    {
        FigurePieces pieces = outfit.Pieces;
        Matrix4 model = pose.ModelMatrix;
        Matrix4 root = outfit.Palette[0];
        EquipmentTint neutral = EquipmentTint.Neutral;
        pieces.Start(outfit.Hidden);
        pieces.Add(body, in model, in root, in neutral);

        for (int field = FirstWornField; field < PlayerEquipmentVisuals.FieldCount; field++)
        {
            if (outfit.Mesh(field) is { } worn)
            {
                EquipmentTint tint = outfit.Form(field)!.Tint;
                pieces.Add(worn, in model, in root, in tint);
            }
        }

        for (int field = MainHandField; field <= OffHandField; field++)
        {
            if (outfit.Mesh(field) is { } held)
            {
                EquipmentItem form = outfit.Form(field)!;
                Matrix4 socket = pose.Sockets[SocketOf(form, field == OffHandField, pose.MainHandInLeft)];
                Matrix4 inWorld = socket * model;
                EquipmentTint tint = form.Tint;
                pieces.Add(held, in inWorld, in socket, in tint);
            }
        }
    }

    private void Pass(
        Shader actor, in Matrix4 view, in Matrix4 projection, Vector3 eye, ActorOutfit outfit, bool silhouette,
        Vector3 tintOffset, Vector3 rim, Vector3 rimEye)
    {
        FigurePieces pieces = outfit.Pieces;
        try
        {
            // Inside: a pass that fails half-way through its beginning is ended too.
            _meshes.Begin(actor, in view, in projection, eye, outfit.Palette, silhouette);
            for (int piece = 0; piece < pieces.Count; piece++)
            {
                _meshes.Draw(pieces.Mesh(piece), in pieces.Model(piece), pieces.HiddenOf(piece), in pieces.Tint(piece),
                    tintOffset, rim, rimEye);
            }
        }
        finally
        {
            _meshes.End();
        }
    }

    // The flame of the form that is drawn, carried by the socket that form hangs on.
    private bool TryGetFlame(ActorPose pose, EquipmentSlot slot, string? id, out Vector3 point)
    {
        point = Vector3.Zero;
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        EquipmentItem form = ActorOutfit.DrawnForm(_catalog, _meshes, _catalog.Resolve(slot, id), out _, out _);
        if (form.FlamePoint is not { } flame)
        {
            return false;
        }

        int socket = SocketOf(form, slot == EquipmentSlot.OffHand, pose.MainHandInLeft);
        point = Vector3.TransformPosition(flame, pose.Sockets[socket]);
        return true;
    }
}
