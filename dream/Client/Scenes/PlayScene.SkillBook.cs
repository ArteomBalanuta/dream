using Dream.Client.Skills;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Players;

namespace Dream.Client.Scenes;

// The list of running casts the scene offers, and what ends the own casts from the scene's side.
public partial class PlayScene
{
    // Never null, also in a scene whose initialisers did not run; the same book as _castBook.
    private IRunningCasts _runningCasts => _castBook ??= new CastBook();

    // Once an Update. A mode asked for ends the own casts before the server answers.
    internal void EndOwnCastsOutOfCombat()
    {
        if (_runtime.LastModeRequest is { } request && request.Mode != PlayerInteractionMode.Combat)
        {
            _castBook?.LeaveCombat(request.Sequence);
        }
    }
}
