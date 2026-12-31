using OpenTK.Mathematics;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Shadows;

namespace Dream.Rendering.Outfit;

public readonly record struct FigureRequest(
    ActorKey Actor, string? Identity,
    string BodyPath,                        // player body or a villager's own model
    PlayerEquipmentVisuals Equipment,       // default for villagers
    int ShadowOwnerId,                      // the id whose held light this body must not shade
    bool Silhouette, Vector3 Rim, Vector3 RimEye);

// The one drawing sequence of the new figure. It draws nothing yet, so it keeps none of its arguments
// and answers no draw fact. Render thread only.
public sealed class FigureRenderer : IActorDrawFacts, IDisposable
{
    public FigureRenderer(IEquipmentCatalog catalog, IActorPoseSource poses, Action<string> logOnce)
    {
    }

    internal FigureRenderer(IEquipmentCatalog catalog, IActorPoseSource poses, Action<string> logOnce, IActorMeshes meshes)
    {
    }

    // False records nothing to cast from.
    internal bool RecordsShadows { get; set; } = ShadowSettings.Enabled;

    public void Preload()
    {
    }

    // Once, before the first Draw of a frame.
    public void BeginFrame()
    {
    }

    public bool Draw(Shader actor, in Matrix4 view, in Matrix4 projection, Vector3 eye, in FigureRequest request) => false;

    // Last frame's figures.
    public void DrawCasters(Shader depth, in ShadowCasterView view)
    {
    }

    public void ClearCasters()
    {
    }

    // The actor left.
    public void Forget(ActorKey actor)
    {
    }

    // Of the last Draw, visible pass only.
    public int LastDrawCalls => 0;

    public bool TryGetFlamePoint(ActorKey actor, string? identity, in PlayerEquipmentVisuals shown, out Vector3 point)
    {
        point = Vector3.Zero;
        return false;
    }

    public bool TryAppendBounds(ActorKey actor, List<Vector3> corners, out Matrix4 modelMatrix)
    {
        modelMatrix = Matrix4.Identity;
        return false;
    }

    public bool TryGetAnimation(ActorKey actor, out ActorAnimationReport report)
    {
        report = default;
        return false;
    }

    public void Dispose()
    {
    }
}
