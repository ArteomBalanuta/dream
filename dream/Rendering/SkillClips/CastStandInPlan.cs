using Dream.Simulation.SkillContracts;

namespace Dream.Rendering.SkillClips;

// One swing of a skill and where its strike belongs: between the Nth marks of two kinds, counted from 0, which
// are one and the same for a single blow.
internal readonly record struct StandInSwing(OldFigureSwing Swing, SkillMarkKind First, SkillMarkKind Last, int Nth);

// Which swings a skill shows.
internal static class CastStandInPlan
{
    // From the start of a clip to its strike, in ticks of the authoritative clock.
    private const int CutStrikeTicks = 11;
    private const int BlowStrikeTicks = 12;
    private const int ShotStrikeTicks = 3;

    private static readonly StandInSwing[] Whirlwind =
        [Single(OldFigureSwing.Cut, SkillMarkKind.Strike), Single(OldFigureSwing.Cut, SkillMarkKind.Strike, 1)];

    private static readonly StandInSwing[] LeapSlam = [Single(OldFigureSwing.Blow, SkillMarkKind.Arrive)];

    // A blow would be nearer, but the figure drops an attack that comes while another runs.
    private static readonly StandInSwing[] GroundSlam = [Single(OldFigureSwing.Cut, SkillMarkKind.Strike)];

    private static readonly StandInSwing[] DashStrike =
        [new(OldFigureSwing.Cut, SkillMarkKind.Depart, SkillMarkKind.Arrive, 0)];

    private static readonly StandInSwing[] Multishot = [Single(OldFigureSwing.Shot, SkillMarkKind.Release)];

    private static readonly StandInSwing[] FallingStar = [Single(OldFigureSwing.Blow, SkillMarkKind.Release)];

    // Frost Nova and War Cry.
    private static readonly StandInSwing[] Burst = [Single(OldFigureSwing.Cut, SkillMarkKind.Strike)];

    // Empty for a skill without a row: it shows nothing.
    public static ReadOnlySpan<StandInSwing> Of(string skillKey) => skillKey switch
    {
        "skill.whirlwind" => Whirlwind,
        "skill.leap-slam" => LeapSlam,
        "skill.ground-slam" => GroundSlam,
        "skill.dash-strike" => DashStrike,
        "skill.multishot" => Multishot,
        "skill.falling-star" => FallingStar,
        "skill.frost-nova" or "skill.war-cry" => Burst,
        _ => default
    };

    private static StandInSwing Single(OldFigureSwing swing, SkillMarkKind mark, int nth = 0) =>
        new(swing, mark, mark, nth);

    // A blow would become a shot with a bow in the hand, and a shot needs one: else the cut is used.
    public static OldFigureSwing With(OldFigureSwing planned, bool bow) =>
        (planned == OldFigureSwing.Blow && bow) || (planned == OldFigureSwing.Shot && !bow)
            ? OldFigureSwing.Cut
            : planned;

    public static int StrikeTicks(OldFigureSwing swing) => swing switch
    {
        OldFigureSwing.Cut => CutStrikeTicks,
        OldFigureSwing.Blow => BlowStrikeTicks,
        _ => ShotStrikeTicks
    };
}
