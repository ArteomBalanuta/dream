namespace Dream.Rendering.LookContracts;

public enum CombatFocusKind : byte { None, Enemy, Npc, Player }

public enum CombatRelation : byte { Neutral, Hostile, Friendly }

// The actor the player is fighting or pointing at. default is None.
public readonly record struct CombatFocus
{
    public const float MinGroundRadius = 0.2f;
    public const float MaxGroundRadius = 4f;

    private CombatFocus(CombatFocusKind kind, int actorId, CombatRelation relation, float groundRadius)
    {
        Kind = kind;
        ActorId = actorId;
        Relation = relation;
        GroundRadius = groundRadius;
    }

    public static CombatFocus None => default;

    public static CombatFocus On(CombatFocusKind kind, int actorId, CombatRelation relation, float groundRadius)
    {
        bool known = kind is CombatFocusKind.Enemy or CombatFocusKind.Npc or CombatFocusKind.Player;
        if (!known || !float.IsFinite(groundRadius))
        {
            return None;
        }

        return new CombatFocus(kind, actorId, relation, Math.Clamp(groundRadius, MinGroundRadius, MaxGroundRadius));
    }

    public CombatFocusKind Kind { get; }
    public int ActorId { get; }
    public CombatRelation Relation { get; }
    public float GroundRadius { get; }   // metres
    public bool IsNone => Kind == CombatFocusKind.None;
}
