using Dream.Rendering.Models;
using OpenTK.Mathematics;

namespace Dream.Rendering.Contracts;

// Enemies keep their own skeletons and draw path, so they get their finished AnimatedModelInstance.
public readonly record struct EnemyPose(
    int ActorId, string ModelPath, AnimatedModelInstance Instance, Matrix4 ModelMatrix, Vector3 TintOffset, bool IsCorpse);

public interface IEnemyPoseSource
{
    // Living enemies with a loaded model, then corpses. Valid until the next Advance.
    ReadOnlySpan<EnemyPose> Enemies { get; }
}
