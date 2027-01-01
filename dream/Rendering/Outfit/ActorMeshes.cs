using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.World;
using OpenTK.Mathematics;

namespace Dream.Rendering.Outfit;

// The meshes of the game: actor files and stand-ins through the loader, drawn by the actor pass. It only
// joins the reader, the stand-in shapes, the loader and the pass. Render thread only.
internal sealed class ActorMeshes : IActorMeshes
{
    private readonly ActorAssetLoader _loader;
    private readonly ActorPass _pass = new();

    private readonly Func<EquipmentShape, StaticWorldChunkMesh> _shapes;

    // The shapes are a parameter so that a part that cannot be built can be tried.
    internal ActorMeshes(Action<string> log, Func<EquipmentShape, StaticWorldChunkMesh>? shapes = null)
    {
        _shapes = shapes ?? EquipmentShapeLibrary.Build;
        _loader = new ActorAssetLoader(Decode, StandInShapes, log);
    }

    public AsyncResourceState Request(string path, out IActorMesh? mesh)
    {
        AsyncResourceState state = _loader.Request(path, out ActorMesh? found);
        mesh = found;
        return state;
    }

    public IActorMesh StandIn(EquipmentItem? item) => _loader.StandIn(item);

    public void PreloadStandIns(IEnumerable<EquipmentItem?> items) => _loader.PreloadStandIns(items);

    public int PendingStandIns => _loader.PendingStandIns;

    public void Begin(Shader program, in Matrix4 view, in Matrix4 projection, Vector3 eye, ReadOnlySpan<Matrix4> palette, bool silhouette) =>
        _pass.Begin(program, in view, in projection, eye, palette, silhouette);

    public void Draw(IActorMesh mesh, in Matrix4 model, BodyRegions hidden, in EquipmentTint tint, Vector3 tintOffset, Vector3 rim, Vector3 rimEye) =>
        ((ActorMesh)mesh).Draw(in model, hidden, in tint, tintOffset, rim, rimEye);

    public void BeginDepth(Shader depth, ReadOnlySpan<Matrix4> palette) => _pass.BeginDepth(depth, palette);

    public void DrawDepth(IActorMesh mesh, in Matrix4 model, BodyRegions hidden) => ((ActorMesh)mesh).DrawDepth(in model, hidden);

    public void End() => _pass.End();

    public void Dispose()
    {
        _pass.Dispose();
        _loader.Dispose();
    }

    // On the thread pool. A path is below the animations folder, or rooted as the catalogue gives it. The
    // files are closed with their faces outwards, so their back faces are culled.
    private static Func<ActorMesh> Decode(string path)
    {
        ActorMeshData data = ActorAssetReader.Read(AssetPaths.Animation(path));
        bool skinned = ActorAssetReader.Kinds.First(kind => kind.Name == data.Kind).Skinned;
        return () => new ActorMesh(
            data.Vertices, data.Indices, data.Regions, data.BaseColour, data.Surface, data.Glow, skinned, cullBack: true);
    }

    // Runs on the thread pool for a preload, so only the upload it returns touches GL or the log.
    // Stand-ins are plain shapes whose winding nothing holds, so both sides are drawn.
    private Func<ActorMesh> StandInShapes(EquipmentItem? item)
    {
        Exception? fault = null;
        var shape = item is null ? StandInBuilder.Mannequin() : StandInBuilder.Build(item, _shapes, out fault);
        return () =>
        {
            if (fault is not null)
            {
                _loader.LogOnce("part-model:" + item!.VisualId, $"equipment:{item.VisualId}: part model: {fault.Message}");
            }

            return new ActorMesh(
                shape.Vertices, shape.Indices, [], shape.BaseColour, shape.Surface, shape.Glow, shape.Skinned, cullBack: false);
        };
    }
}
