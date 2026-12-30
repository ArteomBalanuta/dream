namespace Dream.Rendering.Actors;


// Ids are combat actor ids; LocalActorId is the server's id of the local player (0: unknown, never the client registry's id).
public readonly record struct PlateFocus(int? HoveredEnemyId, int? TargetedEnemyId, int LocalActorId);

public readonly record struct ActorPlate(bool ShowName, bool ShowBar)
{
    public bool IsEmpty => !ShowName && !ShowBar;
}

public static class ActorPlateRule
{
    public static ActorPlate Resolve(in WorldActorLabelState label, in PlateFocus focus)
    {
        return default;
    }
}
