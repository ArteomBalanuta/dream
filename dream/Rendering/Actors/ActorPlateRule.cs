using Dream.Rendering.Ui;

namespace Dream.Rendering.Actors;


// Ids are combat actor ids; LocalActorId is the server's id of the local player (0: unknown, never the client registry's id).
public readonly record struct PlateFocus(int? HoveredEnemyId, int? TargetedEnemyId, int LocalActorId);

public readonly record struct ActorPlate(bool ShowName, bool ShowBar)
{
    public bool IsEmpty => !ShowName && !ShowBar;
}

// Which parts of the plate over an actor are drawn.
public static class ActorPlateRule
{
    public static ActorPlate Resolve(in WorldActorLabelState label, in PlateFocus focus)
    {
        switch (label.Relation)
        {
            case HoverDisposition.Hostile:
                bool hasHealth = label.MaxHealth > 0;
                if (hasHealth && label.CurrentHealth <= 0)
                {
                    return default;
                }

                bool pointedOut = focus.HoveredEnemyId == label.ActorId || focus.TargetedEnemyId == label.ActorId;
                bool damaged = hasHealth && label.CurrentHealth < label.MaxHealth;
                return new ActorPlate(ShowName: pointedOut, ShowBar: pointedOut || damaged);

            case HoverDisposition.Friendly:
            case HoverDisposition.Party:
                bool isLocalPlayer = focus.LocalActorId != 0 && label.ActorId == focus.LocalActorId;
                return new ActorPlate(ShowName: !isLocalPlayer, ShowBar: false);

            default:
                return default;
        }
    }
}
