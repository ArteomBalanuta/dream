using Dream.Rendering.Contracts;
using Dream.Rendering.Outfit;

namespace Dream.Tests.Acceptance.Figure;

/// <summary>The seams of the renderer: the members later work draws through, with their types.</summary>
public sealed class RigSeamTests
{
    [AcceptanceFact("R029")]
    public void RendererSeamsHaveTheirMembers()
    {
        var problems = new List<string>();

        problems.AddRange(RigSignatures.Missing(typeof(IEquipmentCatalog),
        [
            "IReadOnlyList<EquipmentItem> Items",
            "IReadOnlyList<EquipmentSet> Sets",
            "ReadOnlySpan<EquipmentItem> InSlot(EquipmentSlot)",
            "bool TryGet(string, out EquipmentItem)",
            "EquipmentItem Resolve(EquipmentSlot, string)",
            "EquipmentItem WithoutModel(EquipmentItem)",
        ]));

        problems.AddRange(RigSignatures.Missing(typeof(IActorPoseSource),
        [
            "bool TryGet(ActorKey, out ActorPose)",
            "int PendingClips",
        ]));

        string[] drawFacts =
        [
            "bool TryGetFlamePoint(ActorKey, string, in PlayerEquipmentVisuals, out Vector3)",
            "bool TryAppendBounds(ActorKey, List<Vector3>, out Matrix4)",
            "bool TryGetAnimation(ActorKey, out ActorAnimationReport)",
        ];
        problems.AddRange(RigSignatures.Missing(typeof(IActorDrawFacts), drawFacts));

        problems.AddRange(RigSignatures.Missing(typeof(FigureRenderer),
        [
            "implements IActorDrawFacts",
            "implements IDisposable",
            "constructor(IEquipmentCatalog, IActorPoseSource, Action<string>)",
            "void BeginFrame()",
            "bool Draw(Shader, in Matrix4, in Matrix4, Vector3, in FigureRequest)",
            "void DrawCasters(Shader, in ShadowCasterView)",
            "void ClearCasters()",
            "void Forget(ActorKey)",
            "int LastDrawCalls",
            "void Dispose()",
            .. drawFacts,
        ]));

        problems.AddRange(RigSignatures.Missing(typeof(FigureRequest),
        [
            "constructor(ActorKey, string, string, PlayerEquipmentVisuals, int, bool, Vector3, Vector3)",
            "ActorKey Actor",
            "string Identity",
            "string BodyPath",
            "PlayerEquipmentVisuals Equipment",
            "int ShadowOwnerId",
            "bool Silhouette",
            "Vector3 Rim",
            "Vector3 RimEye",
        ]));

        // Motion fills a pose through the internal members; drawing reads the public ones.
        problems.AddRange(RigSignatures.Missing(typeof(ActorPose),
        [
            "internal constructor(ActorKey, int, int)",
            "ActorKey Actor",
            "uint Revision",
            "Matrix4 ModelMatrix",
            "ReadOnlySpan<Matrix4> Joints",
            "ReadOnlySpan<Matrix4> Sockets",
            "float HitFlash",
            "bool IsDead",
            "bool MainHandInLeft",
            "ActorAnimationReport Report",
            "internal Span<Matrix4> WritableJoints",
            "internal Span<Matrix4> WritableSockets",
            "internal void Publish(in Matrix4, float, bool, bool, in ActorAnimationReport)",
        ]));

        RigMeasure.Refuse("R029", problems);
    }
}
