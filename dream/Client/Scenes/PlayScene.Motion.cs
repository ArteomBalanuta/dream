using Dream.Client.Presentation;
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
}
