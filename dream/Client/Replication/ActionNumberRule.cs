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
    public static ActionNumber Resolve(AuthoritativeActionResult result, string localSessionId, ContentCatalog content)
    {
        if (!result.Accepted || !string.Equals(result.SessionId, localSessionId, StringComparison.Ordinal))
        {
            return default;
        }

        return result.Payload switch
        {
            CombatResolutionResult { TargetActorId: null } => new ActionNumber(ActionNumberKind.Miss, 0),
            AbilityUsedResult used => ResolveSkill(used, content),
            _ => default
        };
    }

    // The live enemy of the attack goal, else the hovered one, else null.
    public static EnemyActor? MissTarget(IClickTarget? attackTarget, EnemyActor? hovered) =>
        attackTarget is EnemyClickTarget { IsAlive: true } enemy ? enemy.Actor : hovered;

    // A cleave is left out: its swing lands later, so its result always says that it hit nothing.
    private static ActionNumber ResolveSkill(AbilityUsedResult used, ContentCatalog content)
    {
        if (!content.TryGetSkill(used.Key, out SkillDefinition? skill))
        {
            return default;
        }

        return skill.Kind switch
        {
            SkillKind.SelfHeal when used.HealthRestored > 0 => new ActionNumber(ActionNumberKind.Heal, used.HealthRestored),
            SkillKind.RangedBolt when used.TargetsHit == 0 => new ActionNumber(ActionNumberKind.Miss, 0),
            _ => default
        };
    }
}
