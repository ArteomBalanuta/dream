using Xunit;

namespace Dream.Tests.Acceptance.Motion.Swings;

/// <summary>Which parts of the body an attack or a cast moves, against a twin that does neither.</summary>
public sealed class SwingBodyTests
{
    // The player's walk and run, world units a second.
    private const float Walk = .64f, Run = 1.72f;
    private const string Blade = "held.weapon.sword";

    public static TheoryData<string, float> KindsAtBothSpeeds()
    {
        TheoryData<string, float> rows = [];
        foreach (string kind in Arsenal.Kinds)
        {
            rows.Add(kind, Walk);
            rows.Add(kind, Run);
        }

        return rows;
    }

    public static TheoryData<string> KindsAndSkills() => [.. Arsenal.Kinds, "skill.bolt", "skill.mend", "skill.cleave"];

    [AcceptanceTheory("R166", "R282")]
    [MemberData(nameof(KindsAtBothSpeeds))]
    public void R166_R282_AnAttackLeavesTheLegsToTheGait(string kind, float speed)
    {
        Fighter attacking = new(Arsenal.Item(kind), speed), walking = new(Arsenal.Item(kind), speed);
        attacking.Attack();
        LegsKeepTheGait($"{kind} at {speed}", attacking.Record(Fighter.Interval), walking.Record(Fighter.Interval));
    }

    // Cleave is a full-body clip and may own the legs; Bolt and Mend are casts of the upper body.
    [AcceptanceTheory("R282")]
    [InlineData("skill.bolt", Walk)]
    [InlineData("skill.bolt", Run)]
    [InlineData("skill.mend", Walk)]
    [InlineData("skill.mend", Run)]
    public void R282_ACastLeavesTheLegsToTheGait(string skill, float speed)
    {
        Fighter casting = new(Blade, speed), walking = new(Blade, speed);
        casting.Cast(skill);
        LegsKeepTheGait($"{skill} at {speed}", casting.Record(1f), walking.Record(1f));
    }

    [AcceptanceTheory("R283")]
    [MemberData(nameof(KindsAndSkills))]
    public void R283_AnActionAtRestMovesHipsOrLegs(string action)
    {
        bool skill = action.StartsWith("skill.", StringComparison.Ordinal);
        string? item = skill ? Blade : Arsenal.Item(action);
        Fighter acting = new(item), resting = new(item);
        if (skill) acting.Cast(action);
        else acting.Attack();

        float apart = SwingMeasures.Apart(acting.Record(1f), resting.Record(1f), SwingMeasures.Hips);

        Assert.True(apart >= Figure.Visible,
            $"{action} at rest: pelvis and legs are at most {apart:0.0000} from the idle, want {Figure.Visible:0.0000} (2 px)");
    }

    // "Keeps" is taken as: less than the 2 px that would be a visible movement.
    private static void LegsKeepTheGait(string what, List<Figure> acting, List<Figure> moving)
    {
        float gait = SwingMeasures.Moves(moving, SwingMeasures.Legs);
        float legs = SwingMeasures.Apart(acting, moving, SwingMeasures.Legs);
        float arms = SwingMeasures.Apart(acting, moving, SwingMeasures.Arms);
        Assert.True(gait >= Figure.Visible, $"{what}: the legs move only {gait:0.0000} without the action, so there is no gait");
        Assert.True(arms >= Figure.Visible,
            $"{what}: the arms are at most {arms:0.0000} from the gait alone, want {Figure.Visible:0.0000} (2 px)");
        Assert.True(legs < Figure.Visible,
            $"{what}: the legs leave the gait by {legs:0.0000}, want under {Figure.Visible:0.0000} (2 px)");
    }
}
