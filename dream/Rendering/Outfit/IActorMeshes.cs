using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using OpenTK.Mathematics;

namespace Dream.Rendering.Outfit;

// One drawable mesh of a figure, with its bounds in its rest frame.
internal interface IActorMesh
{
    Vector3 Min { get; }

    Vector3 Max { get; }
}

// What the renderer asks for. Render thread only. Meshes are drawn between Begin or BeginDepth and End.
internal interface IActorMeshes : IDisposable
{
    // Starts the load the first time; never throws, allocates nothing once the file is known.
    AsyncResourceState Request(string path, out IActorMesh? mesh);

    // Never null; a null item asks for the mannequin.
    IActorMesh StandIn(EquipmentItem? item);

    // Starts building the stand-ins on the thread pool; null is the mannequin, known ones are skipped.
    void PreloadStandIns(IEnumerable<EquipmentItem?> items);

    // Preloaded stand-ins that are not built or not uploaded yet.
    int PendingStandIns { get; }

    void Begin(Shader program, in Matrix4 view, in Matrix4 projection, Vector3 eye, ReadOnlySpan<Matrix4> palette, bool silhouette);

    void Draw(IActorMesh mesh, in Matrix4 model, BodyRegions hidden, in EquipmentTint tint, Vector3 tintOffset, Vector3 rim, Vector3 rimEye);

    void BeginDepth(Shader depth, ReadOnlySpan<Matrix4> palette);

    void DrawDepth(IActorMesh mesh, in Matrix4 model, BodyRegions hidden);

    void End();
}
