using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.States;

/// <summary>The measures of this folder on made-up figures: a good example passes, a bad one per rule fails.</summary>
public sealed class StateMeasureTests
{
    // Well over two pixels: .05 model units.
    private const float Far = .15f;

    private static readonly Figure Stand = Figure.Rest();

    private static Figure Moved(Figure figure, Vector3 by, params string[] joints)
    {
        Matrix4[] moved = [.. figure.Joints];
        foreach (string joint in joints) moved[Figure.Index(joint)] *= Matrix4.CreateTranslation(by);
        return figure with { Joints = moved };
    }

    private static Figure All(Figure figure, Vector3 by) => Moved(figure, by, [.. HumanJoints.Names]);

    // Knees bent: all but the feet come down.
    private static Figure Sunk(float by) => Moved(Stand, new(0f, -by, 0f),
        [.. HumanJoints.Names.Where(n => n != HumanJoints.FootL && n != HumanJoints.FootR)]);

    private static Figure Tucked(params string[] feet) => Moved(Stand, new(0f, Far, 0f), feet);

    [Fact]
    public void TakeOffNeedsACrouchAndAPush()
    {
        Assert.Null(StateMeasures.TakeOff(Stand, [Sunk(Far), Stand]));
        Assert.Contains("no crouch", StateMeasures.TakeOff(Stand, [Stand, Stand]));
        Assert.Contains("no push", StateMeasures.TakeOff(Stand, [Stand, Sunk(Far)]));
        // A tuck deeper than the crouch comes after the push and takes nothing from it.
        Assert.Null(StateMeasures.TakeOff(Stand, [Sunk(Far), Stand, Sunk(2 * Far)]));
    }

    [Fact]
    public void RiseAndFallMustDiffer()
    {
        Vector3 up = new(0f, 1f, 0f);
        Figure high = All(Stand, up / Figure.Scale);
        Assert.Null(StateMeasures.RiseAndFall(high, up, Tucked(HumanJoints.FootL), Vector3.Zero));
        Assert.NotNull(StateMeasures.RiseAndFall(high, up, Stand, Vector3.Zero));
    }

    [Fact]
    public void LandingGivesAndComesUp()
    {
        Assert.Null(StateMeasures.Landing(Stand, [Stand, Sunk(Far), Stand]));
        Assert.Contains("pelvis sinks", StateMeasures.Landing(Stand, [Stand, Stand]));
        Figure dropped = All(Stand, new(0f, -Far, 0f));
        Assert.Contains("knees give", StateMeasures.Landing(Stand, [dropped, Stand]));
        Assert.Contains("stays", StateMeasures.Landing(Stand, [Stand, Sunk(Far)]));
    }

    [Fact]
    public void TuckNeedsBothLegs()
    {
        Assert.Null(StateMeasures.Tuck(Stand, [Stand, Tucked(HumanJoints.FootL, HumanJoints.FootR)]));
        Assert.NotNull(StateMeasures.Tuck(Stand, [Tucked(HumanJoints.FootL), Tucked(HumanJoints.FootR)]));
    }

    private static Vector3[][] Shifts(int frames, Func<int, float> back) =>
        StateMeasures.Shift(
            [.. Enumerable.Repeat(Stand, frames)],
            [.. Enumerable.Range(0, frames).Select(i => Moved(Stand, new(0f, 0f, -back(i)), HumanJoints.Head))]);

    [Fact]
    public void FlinchShowsAndEnds()
    {
        Assert.Null(StateMeasures.Flinch(Shifts(120, i => i is > 2 and < 20 ? Far : 0f)));
        Assert.Contains("no flinch", StateMeasures.Flinch(Shifts(120, i => i > 40 && i < 50 ? Far : 0f)));
        Assert.Contains("does not end", StateMeasures.Flinch(Shifts(120, _ => Far)));
    }

    [Fact]
    public void DirectionsMustDiffer()
    {
        Assert.Null(StateMeasures.ByDirection(Shifts(10, _ => Far), Shifts(10, _ => -Far), "front and back"));
        Assert.NotNull(StateMeasures.ByDirection(Shifts(10, _ => Far), Shifts(10, _ => Far), "front and back"));
    }

    [Fact]
    public void TimelineTellsAHeldClip()
    {
        ActorAnimationReport run = new("run", .99f, 1f, "swing", .2f, 0f);
        Assert.Null(StateMeasures.SameTimeline([run], [run with { Phase = .005f }]));
        Assert.NotNull(StateMeasures.SameTimeline([run], [run with { Phase = .9f }]));
        Assert.NotNull(StateMeasures.SameTimeline([run], [run with { Clip = "hit" }]));
        Assert.NotNull(StateMeasures.SameTimeline([run], [run with { UpperClip = null }]));
        Assert.NotNull(StateMeasures.SameTimeline([run], [run with { UpperSeconds = .1f }]));
    }

    private static Figure[] Striding(params float[] z) =>
        [.. z.Select(at => Moved(Stand, new(0f, 0f, at), HumanJoints.FootL, HumanJoints.FootR))];

    [Fact]
    public void StrideTellsAStoppedFoot()
    {
        Assert.Null(StateMeasures.SameStride(Striding(-.3f, .3f), Striding(-.3f, .3f)));
        Assert.Contains("leaves its stride", StateMeasures.SameStride(Striding(-.3f, .3f), Striding(-.3f, -.3f)));
        Assert.Contains("does not stride", StateMeasures.SameStride(Striding(0f, 0f), Striding(0f, 0f)));
    }

    [Fact]
    public void ActionTellsAHaltedHand()
    {
        float swung = StateMeasures.HandWay([Stand, Moved(Stand, new(0f, 0f, .5f), HumanJoints.HandR)]);
        Assert.Equal(.5f, swung, .001f);
        // A figure that only walks or turns carries its hands along.
        Assert.Equal(0f, StateMeasures.HandWay([Stand, All(Stand, new(1f, 0f, 1f))]), .001f);
        Assert.Null(StateMeasures.ActionMoves(swung, swung));
        Assert.NotNull(StateMeasures.ActionMoves(swung, swung / 4f));
        Assert.NotNull(StateMeasures.ActionMoves(0f, 0f));
    }

    private static Vector3[][] Chest(Func<float, float> rise) =>
        [.. Enumerable.Range(0, 600).Select(i => new[] { new Vector3(0f, rise(i / 60f), 0f) })];

    [Fact]
    public void BreathingHasNoPause()
    {
        Assert.Null(StateMeasures.Breathing(Chest(t => Figure.Visible * MathF.Sin(MathF.Tau * t / 4f))));
        Assert.NotNull(StateMeasures.Breathing(Chest(t => .4f * Figure.Pixel * MathF.Sin(MathF.Tau * t / 4f))));
        Assert.NotNull(StateMeasures.Breathing(Chest(t => t is > 4f and < 6f ? 0f : Figure.Visible * MathF.Sin(MathF.Tau * t / 4f))));
    }

    private static List<(string, float)> Rest(params (string Clips, float Away)[] parts) =>
        [.. parts.SelectMany(p => Enumerable.Repeat((p.Clips, p.Away), 60))];

    [Fact]
    public void VariationsAreTwoAndGiveWayToTheIdle()
    {
        const float seen = 3f * Figure.Pixel;
        Assert.Null(StateMeasures.Variations("idle", Rest(("idle", 0f), ("look", seen), ("idle", 0f), ("shrug", seen), ("idle", 0f))));
        Assert.NotNull(StateMeasures.Variations("idle", Rest(("idle", 0f), ("look", seen), ("idle", 0f), ("look", seen), ("idle", 0f))));
        Assert.NotNull(StateMeasures.Variations("idle", Rest(("idle", 0f), ("look", seen), ("shrug", seen), ("idle", 0f))));
        Assert.NotNull(StateMeasures.Variations("idle", Rest(("idle", 0f), ("look", seen), ("idle", 0f), ("shrug", seen))));
        Assert.NotNull(StateMeasures.Variations("idle", Rest(("idle", 0f), ("look", 0f), ("idle", 0f), ("shrug", 0f), ("idle", 0f))));
    }

    // Four seconds of a fall from standing, the pelvis at the share of the way down that `fallen` gives.
    private static Figure[] Fall(Func<float, float> fallen, Func<float, Vector3>? then = null) =>
        [.. Enumerable.Range(0, 241).Select(i =>
        {
            float t = i / 60f;
            float down = Math.Clamp(fallen(t), 0f, 1f) * 1.15f;
            return All(Stand, new Vector3(0f, -down, 0f) + (then?.Invoke(t) ?? Vector3.Zero));
        })];

    [Fact]
    public void DeathFallsFasterAndRests()
    {
        static float Gravity(float t) => t * t;
        Assert.Null(StateMeasures.Death(Fall(Gravity)));
        Assert.Contains("ends", StateMeasures.Death(Fall(_ => 0f)));
        Assert.Contains("only after", StateMeasures.Death(Fall(t => t * t / 14f)));
        Assert.Contains("no fall", StateMeasures.Death(Fall(t => t > 0f ? 1f : 0f)));
        Assert.Contains("gain speed", StateMeasures.Death(Fall(t => t)));
        Assert.Contains("slides", StateMeasures.Death(Fall(Gravity, t => new(MathF.Max(0f, t - 1f), 0f, 0f))));
        Assert.Contains("rises", StateMeasures.Death(Fall(Gravity, t => new(0f, t is > 1.5f and < 2f ? .3f : 0f, 0f))));
        Assert.Contains("rest", StateMeasures.Death(Fall(Gravity, t => new(0f, 0f, t > 3.5f ? .03f : 0f))));
    }
}
