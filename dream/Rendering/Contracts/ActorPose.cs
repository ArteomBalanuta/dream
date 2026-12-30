using System.Diagnostics.CodeAnalysis;
using OpenTK.Mathematics;

namespace Dream.Rendering.Contracts;

public readonly record struct ActorAnimationReport(
    string Clip, float Phase, float PlaybackRate, string? UpperClip, float UpperSeconds, float StrideTurnRadians);

public sealed class ActorPose
{
    internal ActorPose(ActorKey actor, int jointCount, int socketCount) => throw new NotImplementedException();

    public ActorKey Actor { get; }
    public uint Revision { get; }
    public Matrix4 ModelMatrix { get; }
    public ReadOnlySpan<Matrix4> Joints => throw new NotImplementedException();
    public ReadOnlySpan<Matrix4> Sockets => throw new NotImplementedException();
    public float HitFlash { get; }
    public bool IsDead { get; }
    public bool MainHandInLeft { get; }
    public ActorAnimationReport Report { get; }

    internal Span<Matrix4> WritableJoints => throw new NotImplementedException();
    internal Span<Matrix4> WritableSockets => throw new NotImplementedException();

    internal void Publish(in Matrix4 modelMatrix, float hitFlash, bool isDead, bool mainHandInLeft, in ActorAnimationReport report) =>
        throw new NotImplementedException();

    internal void Assign(ActorKey actor) => throw new NotImplementedException();
}

public interface IActorPoseSource
{
    // False: no pose was solved for this actor in the current frame. Never throws, allocates nothing.
    bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose);

    // Clips still loading; 0 when all are there or refused. For the readiness gate.
    int PendingClips { get; }
}
