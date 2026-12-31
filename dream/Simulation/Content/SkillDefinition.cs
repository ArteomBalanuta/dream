using Dream.Simulation.SkillContracts;

namespace Dream.Simulation.Content;

// The numbers are on the wire: a new kind is appended.
public enum SkillKind
{
    MeleeArc, RangedBolt, SelfHeal, MeleeSpin, LeapStrike, GroundWave, DashStrike, BoltFan, FallingStar, RingBurst, Shout
}

// A skill as authored in skills.json (M4). Keys are looked up case-insensitively. Cooldowns are server
// ticks. Range is how far in metres the skill goes from the caster: place, way, wave or bolts. ArcDegrees
// is the full width of a MeleeArc cone. DamagePercent scales the caster's normal attack damage (100 =
// exactly one primary attack); HealAmount is health restored by a SelfHeal. Fields a kind does not use are
// 0 (MaxTargets 1). A RangedBolt and a SelfHeal that omit maxTargets take 1; every other kind then hits
// every target it reaches: MaxTargets is AllTargets.
public sealed record SkillDefinition(
    string Key,
    string DisplayName,
    string Description,
    string IconKey,
    SkillKind Kind,
    int ManaCost,
    int CooldownTicks,
    float Range,
    float ArcDegrees,
    int MaxTargets,
    int DamagePercent,
    int HealAmount)
{
    // MaxTargets of a skill with no cap on how many targets it hits.
    public const int AllTargets = int.MaxValue;

    public SkillTiming Timing { get; init; } = SkillTiming.None;

    // Of a ball, in metres.
    public float Radius { get; init; }

    // The whole width of a lane, and how far above or below it still hits.
    public float Width { get; init; }
    public float Height { get; init; }

    // A fan of bolts: how many, the angle from the first to the last, and the ticks one takes for the whole range.
    public int Bolts { get; init; }
    public float SpreadDegrees { get; init; }
    public int FlightTicks { get; init; }

    // Free height over the target, in metres.
    public float ClearAbove { get; init; }

    public int StrengthenPercent { get; init; }
    public int StrengthenTicks { get; init; }
}

// The "use" object of a consumable item (M4). Restores are applied through the player's vitals, capped
// at their maximum; the cooldown is shared by a cooldown group, in server ticks. The group is the optional
// "cooldownGroup" of items.json; without it every health potion shares "potion.health" and every mana
// potion "potion.mana", so drinking different kinds of one pool cannot chain past the cooldown.
public sealed record ItemUseDefinition(int RestoreHealth, int RestoreMana, int CooldownTicks, string? CooldownGroup = null)
{
    public const string HealthGroup = "potion.health";
    public const string ManaGroup = "potion.mana";

    public string EffectiveCooldownGroup => !string.IsNullOrEmpty(CooldownGroup)
        ? CooldownGroup
        : RestoreHealth > 0 ? HealthGroup : ManaGroup;
}
