using Dream.Simulation.SkillContracts;

namespace Dream.Rendering.SkillClips;

// Which swing a skill shows and where its strike belongs: between the first and the last of two marks, which
// are one and the same for a single blow. A blow would become a shot with a bow in the hand, so there the cut
// is used.
internal readonly record struct CastStandInPlan(OldFigureSwing Swing, SkillMarkKind First, SkillMarkKind Last)
{
    // From the start of a clip to its strike, in ticks of the authoritative clock.
    private const int CutStrikeTicks = 11;
    private const int BlowStrikeTicks = 12;

    // False for a skill without a row: it shows nothing.
    public static bool TryGet(string skillKey, out CastStandInPlan plan)
    {
        CastStandInPlan? row = skillKey switch
        {
            "skill.leap-slam" => new(OldFigureSwing.Blow, SkillMarkKind.Arrive, SkillMarkKind.Arrive),
            "skill.dash-strike" => new(OldFigureSwing.Cut, SkillMarkKind.Depart, SkillMarkKind.Arrive),
            _ => null
        };
        plan = row.GetValueOrDefault();
        return row.HasValue;
    }

    public static int StrikeTicks(OldFigureSwing swing) => swing == OldFigureSwing.Cut ? CutStrikeTicks : BlowStrikeTicks;
}
