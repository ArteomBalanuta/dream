using System.Diagnostics.CodeAnalysis;
using OpenTK.Mathematics;

namespace Dream.Rendering.Contracts;

public readonly record struct ActorAnimationReport(
    string Clip, float Phase, float PlaybackRate, string? UpperClip, float UpperSeconds, float StrideTurnRadians);

// One actor's finished pose. Matrices are in rig space, in OpenTK's row-vector order, without an inverse
// bind: world = ModelMatrix applied after them. Motion creates, fills and pools the object; its contents
// last until the next advance. Render thread only.
public sealed class ActorPose
{
    private static readonly ActorAnimationReport NoReport = new(string.Empty, 0f, 0f, null, 0f, 0f);

    private readonly Matrix4[] _joints;
    private readonly Matrix4[] _sockets;

    internal ActorPose(ActorKey actor, int jointCount, int socketCount)
    {
        _joints = new Matrix4[jointCount];
        _sockets = new Matrix4[socketCount];
        Actor = actor;
        Rest();
    }

    public ActorKey Actor { get; private set; }

    // Changes with every solved frame.
    public uint Revision { get; private set; }

    // Rig units to world. Locked feet are solved for it, so draw with exactly this one.
    public Matrix4 ModelMatrix { get; private set; }

    public ReadOnlySpan<Matrix4> Joints => _joints;

    public ReadOnlySpan<Matrix4> Sockets => _sockets;

    // 0 to 1, the red flash.
    public float HitFlash { get; private set; }

    public bool IsDead { get; private set; }

    // The main hand's item sits on the left socket.
    public bool MainHandInLeft { get; private set; }

    public ActorAnimationReport Report { get; private set; }

    internal Span<Matrix4> WritableJoints => _joints;

    internal Span<Matrix4> WritableSockets => _sockets;

    internal void Publish(in Matrix4 modelMatrix, float hitFlash, bool isDead, bool mainHandInLeft, in ActorAnimationReport report)
    {
        ModelMatrix = modelMatrix;
        HitFlash = hitFlash;
        IsDead = isDead;
        MainHandInLeft = mainHandInLeft;
        Report = report;
        Revision++;
    }

    // The pooled object serves another actor, from the rest pose.
    internal void Assign(ActorKey actor)
    {
        Actor = actor;
        Rest();
        Revision++;
    }

    private void Rest()
    {
        Array.Fill(_joints, Matrix4.Identity);
        Array.Fill(_sockets, Matrix4.Identity);
        ModelMatrix = Matrix4.Identity;
        HitFlash = 0f;
        IsDead = false;
        MainHandInLeft = false;
        Report = NoReport;
    }
}

public interface IActorPoseSource
{
    // False: no pose was solved for this actor in the current frame. Never throws, allocates nothing.
    bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose);

    // Clips still loading; 0 when all are there or refused. For the readiness gate.
    int PendingClips { get; }
}
