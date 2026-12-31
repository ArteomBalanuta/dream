using System.Diagnostics.CodeAnalysis;
using Dream.Rendering.Contracts;

namespace Dream.Tests.Support.Figure;

// Poses a test sets by hand: Advance says who is solved in the frame, Solved gives the pose to write.
internal sealed class StandInActorPoses : IActorPoseSource
{
    // One pose per actor, never handed to another: a returning actor's Revision goes on from its own.
    private readonly Dictionary<ActorKey, ActorPose> _poses = [];
    private HashSet<ActorKey> _frame = [];
    private HashSet<ActorKey> _lastFrame = [];

    public int PendingClips { get; set; }

    // A new frame: these are solved, all others are gone. An actor that stays keeps what was written to its
    // pose; a new or returning one is at rest.
    public void Advance(params ReadOnlySpan<ActorKey> actors)
    {
        (_lastFrame, _frame) = (_frame, _lastFrame);
        _frame.Clear();

        foreach (ActorKey actor in actors)
        {
            if (!_frame.Add(actor))
            {
                continue;
            }

            if (!_poses.TryGetValue(actor, out ActorPose? pose))
            {
                pose = new ActorPose(actor, HumanJoints.Count, HumanJoints.Sockets.Length);
                _poses.Add(actor, pose);
            }

            if (_lastFrame.Contains(actor))
            {
                pose.Publish(pose.ModelMatrix, pose.HitFlash, pose.IsDead, pose.MainHandInLeft, pose.Report);
            }
            else
            {
                pose.Assign(actor);
            }
        }
    }

    // To write joints, sockets and Publish.
    public ActorPose Solved(ActorKey actor) =>
        TryGet(actor, out ActorPose? pose) ? pose : throw new InvalidOperationException($"{actor} is not in the frame.");

    public bool TryGet(ActorKey actor, [NotNullWhen(true)] out ActorPose? pose)
    {
        pose = _frame.Contains(actor) ? _poses[actor] : null;
        return pose is not null;
    }
}
