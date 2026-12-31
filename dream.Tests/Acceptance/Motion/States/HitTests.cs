using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;
using static Dream.Tests.Acceptance.Motion.States.StateScenes;

namespace Dream.Tests.Acceptance.Motion.States;

/// <summary>A hit moves the body and holds nothing up. The red flash is not part of it.</summary>
public sealed class HitTests
{
    private static readonly Vector3 Front = Vector3.UnitZ, Left = Vector3.UnitX;

    private static Vector3[][] Shift(float speed, Vector3 from)
    {
        (var calm, var hit) = Twins(speed, from, seconds: 2f);
        return StateMeasures.Shift(calm, hit);
    }

    private static void Flinches(float speed, Vector3 from)
    {
        string? verdict = StateMeasures.Flinch(Shift(speed, from));
        Assert.True(verdict is null, $"at {speed} units/s, hit from {from}: {verdict}");
    }

    [AcceptanceFact("R061")]
    public Task R061_AHitMakesTheFigureFlinch() => Timed(() =>
    {
        Flinches(0f, Front);
        Flinches(2.5f, Front);
    });

    // R075 is open between the old layers kept and authored motion alone. Both show a flinch and a tuck.
    [AcceptanceFact("R075")]
    public Task R075_AHitShowsAFlinchAndAJumpATuck() => Timed(() =>
    {
        Flinches(0f, Front);
        (var before, var air, _) = Jump(speed: 0f);
        Holds(StateMeasures.Tuck(before, [.. air.Where(f => f.Time is >= .25f and <= .8f).Select(f => f.Figure)]));
    });

    [AcceptanceFact("R161")]
    public Task R161_TheReactionFollowsTheDirectionOfTheHit() => Timed(() =>
    {
        // Zero is "attacker unknown": the body still reacts.
        foreach (Vector3 from in new[] { Front, -Front, Left, -Left, Vector3.Zero }) Flinches(0f, from);
        Holds(StateMeasures.ByDirection(Shift(0f, Front), Shift(0f, -Front), "front and back"));
        Holds(StateMeasures.ByDirection(Shift(0f, Left), Shift(0f, -Left), "left and right"));
    });

    private static List<ActorAnimationReport> Reports(List<Figure> frames) => [.. frames.Select(f => f.Report)];

    private static bool Shows(List<Figure> calm, List<Figure> hit) =>
        StateMeasures.Shift(calm, hit).Any(frame => frame.Any(v => v.Length >= Figure.Visible));

    [AcceptanceFact("R162")]
    public Task R162_TheGaitGoesOnThroughAHit() => Timed(() =>
    {
        (var calm, var hit) = Twins(2.5f, Front, seconds: 1f);
        Assert.True(Shows(calm, hit), "the hit does not show on the running figure");
        Holds(StateMeasures.SameTimeline(Reports(calm), Reports(hit)));
        Holds(StateMeasures.SameStride(calm, hit));
    });

    // Needs the swings and casts of S12 besides the hit of S11.
    [AcceptanceTheory("R162")]
    [InlineData("swing")]
    [InlineData("cast")]
    public Task R162_AnActionGoesOnThroughAHit(string action) => Timed(() =>
    {
        // Running, so that the action is on the upper body; hit .15 s into it.
        (var calm, var hit) = Twins(2.5f, Front, seconds: .8f, hitAfter: .15f, action: facts => action == "swing"
            ? facts with { AttackSerial = facts.AttackSerial + 1, AttackIntervalSeconds = .8f }
            : facts with
            {
                SkillSerial = facts.SkillSerial + 1, SkillKey = "skill.bolt", SkillAgeSeconds = 0f, SkillDirection = Vector3.UnitZ,
            });

        Assert.True(calm.Any(f => f.Report.UpperClip is not null), $"no upper clip plays for the {action}");
        Assert.True(Shows(calm, hit), $"the hit does not show during the {action}");
        Holds(StateMeasures.SameTimeline(Reports(calm), Reports(hit)));
        Holds(StateMeasures.ActionMoves(StateMeasures.HandWay(calm), StateMeasures.HandWay(hit)));
    });
}
