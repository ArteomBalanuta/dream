using Dream.Client.Input;
using Dream.Multiplayer.Protocol;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;

namespace Dream.Client.Replication;

public enum ActionNumberKind
{
    None,
    Heal,
    Miss
}

public readonly record struct ActionNumber(ActionNumberKind Kind, int Amount);

// Which number the local player's own action result puts in the world. Only what the server already
// says to this client is read.
public static class ActionNumberRule
{
    public static ActionNumber Resolve(AuthoritativeActionResult result, string localSessionId, ContentCatalog content) => default;

    // The live enemy of the attack goal, else the hovered one, else null.
    public static EnemyActor? MissTarget(IClickTarget? attackTarget, EnemyActor? hovered) => null;
}
