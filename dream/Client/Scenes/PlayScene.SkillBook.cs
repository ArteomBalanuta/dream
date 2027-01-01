using Dream.Rendering.SkillContracts;

namespace Dream.Client.Scenes;

// The list of running casts the scene offers, and what ends the own casts from the scene's side.
public partial class PlayScene
{
    private IRunningCasts _runningCasts => throw new NotImplementedException();

    internal void EndOwnCastsOutOfCombat()
    {
    }
}
