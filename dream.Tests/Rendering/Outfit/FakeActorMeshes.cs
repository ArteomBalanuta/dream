using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
using Dream.Tests.Support.Figure;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.Outfit;

internal sealed class FakeMesh(string name) : IActorMesh
{
    public string Name { get; } = name;

    public Vector3 Min { get; init; } = new(-.1f, -.2f, -.3f);

    public Vector3 Max { get; init; } = new(.1f, .2f, .3f);
}

internal sealed record MeshDraw(
    string Mesh, Matrix4 Model, BodyRegions Hidden, EquipmentTint Tint,
    Vector3 TintOffset, Vector3 Rim, Vector3 RimEye, bool Silhouette);

internal sealed record DepthDraw(string Mesh, Matrix4 Model, BodyRegions Hidden);

// Every file is ready unless a test says otherwise. Meshes are named after the path, "mannequin" or
// "standin:<id>". With Recording off, nothing is kept and nothing is allocated once a mesh is known.
internal sealed class FakeActorMeshes : IActorMeshes
{
    private readonly Dictionary<string, AsyncResourceState> _states = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FakeMesh> _files = new(StringComparer.Ordinal);
    private readonly Dictionary<EquipmentItem, FakeMesh> _standIns = [];
    private readonly FakeMesh _mannequin = new("mannequin");
    private bool _silhouette;

    public bool Recording { get; set; } = true;

    public List<string> Requests { get; } = [];

    public List<MeshDraw> Draws { get; } = [];

    public List<DepthDraw> DepthDraws { get; } = [];

    // The palette handed to each Begin and BeginDepth.
    public List<Matrix4[]> Palettes { get; } = [];

    public List<Matrix4[]> DepthPalettes { get; } = [];

    public List<bool> Passes { get; } = [];

    // The eye handed to each Begin.
    public List<Vector3> Eyes { get; } = [];

    // Passes begun and not ended.
    public int Open { get; private set; }

    public bool ThrowOnDraw { get; set; }

    // Begin and BeginDepth open their pass and then throw.
    public bool ThrowOnBegin { get; set; }

    // What PreloadStandIns was handed, in order.
    public List<EquipmentItem?> Preloaded { get; } = [];

    public int PendingStandIns { get; set; }

    public void PreloadStandIns(IEnumerable<EquipmentItem?> items) => Preloaded.AddRange(items);

    public int Disposals { get; private set; }

    public void Set(string path, AsyncResourceState state) => _states[path] = state;

    public void ClearRecords()
    {
        Requests.Clear();
        Draws.Clear();
        DepthDraws.Clear();
        Palettes.Clear();
        DepthPalettes.Clear();
        Passes.Clear();
        Eyes.Clear();
    }

    public AsyncResourceState Request(string path, out IActorMesh? mesh)
    {
        if (Recording)
        {
            Requests.Add(path);
        }

        AsyncResourceState state = _states.GetValueOrDefault(path, AsyncResourceState.Ready);
        mesh = null;
        if (state == AsyncResourceState.Ready)
        {
            if (!_files.TryGetValue(path, out FakeMesh? file))
            {
                _files.Add(path, file = new FakeMesh(path));
            }

            mesh = file;
        }

        return state;
    }

    public IActorMesh StandIn(EquipmentItem? item)
    {
        if (item is null)
        {
            return _mannequin;
        }

        if (!_standIns.TryGetValue(item, out FakeMesh? standIn))
        {
            _standIns.Add(item, standIn = new FakeMesh($"standin:{item.VisualId}"));
        }

        return standIn;
    }

    public void Begin(Shader program, in Matrix4 view, in Matrix4 projection, Vector3 eye, ReadOnlySpan<Matrix4> palette, bool silhouette)
    {
        Open++;
        ThrowIfBeginFails();
        _silhouette = silhouette;
        if (Recording)
        {
            Passes.Add(silhouette);
            Eyes.Add(eye);
            Palettes.Add(palette.ToArray());
        }
    }

    public void Draw(IActorMesh mesh, in Matrix4 model, BodyRegions hidden, in EquipmentTint tint, Vector3 tintOffset, Vector3 rim, Vector3 rimEye)
    {
        if (ThrowOnDraw)
        {
            throw new InvalidOperationException("draw failed");
        }

        if (Recording)
        {
            Draws.Add(new MeshDraw(((FakeMesh)mesh).Name, model, hidden, tint, tintOffset, rim, rimEye, _silhouette));
        }
    }

    public void BeginDepth(Shader depth, ReadOnlySpan<Matrix4> palette)
    {
        Open++;
        ThrowIfBeginFails();
        if (Recording)
        {
            DepthPalettes.Add(palette.ToArray());
        }
    }

    public void DrawDepth(IActorMesh mesh, in Matrix4 model, BodyRegions hidden)
    {
        if (ThrowOnDraw)
        {
            throw new InvalidOperationException("draw failed");
        }

        if (Recording)
        {
            DepthDraws.Add(new DepthDraw(((FakeMesh)mesh).Name, model, hidden));
        }
    }

    public void End() => Open--;

    public void Dispose() => Disposals++;

    private void ThrowIfBeginFails()
    {
        if (ThrowOnBegin)
        {
            throw new InvalidOperationException("begin failed");
        }
    }
}

// A renderer over stand-in poses, the in-memory catalogue and recorded meshes. No OpenGL: the fakes
// never touch the shader handed through to them.
internal sealed class FigureStage
{
    public const string Sword = "held.weapon.sword", Torch = "held.tool.torch", Lantern = "held.tool.lantern",
        Kite = "held.shield.kite", Bow = "held.weapon.bow", Cuirass = "worn.body.plate-cuirass",
        Helm = "worn.head.iron-helm", Gauntlets = "worn.hands.plate-gauntlets", Boots = "worn.feet.soft-boots";

    public static readonly ActorKey Actor = new(ActorKind.RemotePlayer, 7);

    // The camera of a Draw that gives none.
    public static readonly Vector3 Eye = new(4f, 5f, 6f);

    public FigureStage(params EquipmentItem[] more)
    {
        Catalog = new StandInEquipmentCatalog(more);
        Renderer = new FigureRenderer(Catalog, Poses, Log.Add, Meshes);
    }

    public StandInEquipmentCatalog Catalog { get; }

    public StandInActorPoses Poses { get; } = new();

    public FakeActorMeshes Meshes { get; } = new();

    public List<string> Log { get; } = [];

    public FigureRenderer Renderer { get; }

    public static string PathOf(string visualId) => $"equipment/{visualId}.glb";

    public static string Body => HumanFigure.PlayerModelPath;

    public static FigureRequest Request(
        ActorKey actor,
        PlayerEquipmentVisuals equipment = default,
        string identity = "session",
        int owner = 0,
        bool silhouette = false,
        Vector3 rim = default,
        Vector3 rimEye = default) =>
        new(actor, identity, HumanFigure.PlayerModelPath, equipment, owner, silhouette, rim, rimEye);

    // The rest pose of the rig, moved by offset, as motion publishes it.
    public static void Pose(ActorPose pose, Vector3 offset, Matrix4 model, float hitFlash = 0f, bool mainHandInLeft = false)
    {
        for (int i = 0; i < HumanJoints.Count; i++)
        {
            pose.WritableJoints[i] = Matrix4.CreateTranslation(HumanJoints.RestPositions[i] + offset);
        }

        for (int i = 0; i < HumanJoints.Sockets.Length; i++)
        {
            HumanSocket socket = HumanJoints.Sockets[i];
            pose.WritableSockets[i] = socket.Local * pose.WritableJoints[socket.Joint];
        }

        pose.Publish(model, hitFlash, false, mainHandInLeft, new ActorAnimationReport("idle", .5f, 1f, null, 0f, 0f));
    }

    // One frame with one solved actor, drawn once.
    public bool Frame(in FigureRequest request)
    {
        Poses.Advance(request.Actor);
        Renderer.BeginFrame();
        Meshes.ClearRecords();
        return Draw(in request);
    }

    public static Matrix4 ViewFrom(Vector3 eye) => Matrix4.LookAt(eye, Vector3.Zero, Vector3.UnitY);

    public bool Draw(in FigureRequest request, Vector3? eye = null)
    {
        Vector3 from = eye ?? Eye;
        Matrix4 view = ViewFrom(from), projection = Matrix4.Identity;
        return Renderer.Draw(null!, in view, in projection, from, in request);
    }

    public IEnumerable<string> Drawn => Meshes.Draws.Select(draw => draw.Mesh);
}
