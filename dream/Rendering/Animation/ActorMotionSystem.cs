using System.Diagnostics.CodeAnalysis;
using Dream.Rendering.Contracts;

namespace Dream.Rendering.Animation;

public sealed class ActorMotionSystem : IActorPoseSource, IEnemyPoseSource
{
    public void Advance(ReadOnlySpan<ActorMotionInputs> actors, float seconds) => throw new NotImplementedException();

    public bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose) => throw new NotImplementedException();

    public int PendingClips => throw new NotImplementedException();

    public ReadOnlySpan<EnemyPose> Enemies => throw new NotImplementedException();
}
