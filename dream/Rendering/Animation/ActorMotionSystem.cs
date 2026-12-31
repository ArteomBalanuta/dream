using System.Diagnostics.CodeAnalysis;
using Dream.Rendering.Contracts;

namespace Dream.Rendering.Animation;

// The source of every actor's pose. It solves nothing yet: it takes the frame's facts and offers no
// pose and no enemy, so the figures keep their old drawing.
public sealed class ActorMotionSystem : IActorPoseSource, IEnemyPoseSource
{
    public ActorMotionSystem()
    {
    }

    internal ActorMotionSystem(IHumanClips clips)
    {
    }

    internal ReadOnlySpan<FootContact> Contacts => default;

    public void Advance(ReadOnlySpan<ActorMotionInputs> actors, float seconds)
    {
    }

    public bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose)
    {
        pose = null;
        return false;
    }

    public int PendingClips => 0;

    public ReadOnlySpan<EnemyPose> Enemies => default;
}
