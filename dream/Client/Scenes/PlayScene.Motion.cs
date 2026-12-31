using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Client.Scenes;

// The scene's two hand-overs to actor motion. Both are empty until there is motion to feed, and
// neither reads a field, so a scene without Render can run them.
public partial class PlayScene
{
    // Once per drawn frame, after the remote players are placed and before audio, lights and shadows.
    private void AdvanceActorMotion(
        in WorldSessionPresentationState presentation,
        IReadOnlyList<RemotePlayerPresentationState> remotePlayers,
        float seconds)
    {
    }

    // Once for each accepted cast of the local player, with its skill key and the direction of its effect.
    internal void OnLocalSkill(string skillKey, Vector3 direction)
    {
    }

    // What the scene knows about the local player in one frame.
    internal readonly record struct LocalMotionFacts(
        string? Identity,
        Vector3 Position,
        Vector3 Facing,
        Vector3 Velocity,
        bool MoveIntent,
        bool Grounded,
        bool IsAlive,
        bool Discontinuity,
        int AttackSerial,
        float AttackIntervalSeconds,
        int HitSerial,
        bool InCombat,
        PlayerEquipmentVisuals Shown,
        int SkillSerial,
        SkillCast Cast,
        float CastAgeSeconds);

    internal static ActorMotionInputs LocalInputs(in LocalMotionFacts facts) => default;

    internal static ActorMotionInputs RemoteInputs(in RemotePlayerPresentationState remote) => default;

    // This frame's facts of the local player, first, and of every remote one; none with the old figure.
    internal ReadOnlySpan<ActorMotionInputs> CollectActorInputs(
        bool newFigure, IReadOnlyList<RemotePlayerPresentationState> remotePlayers) => default;

    internal void QueueLocalCast(bool newFigure, string skillKey, Vector3 direction)
    {
    }
}
