using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using static Dream.Tests.Acceptance.Motion.States.StateScenes;

namespace Dream.Tests.Acceptance.Motion.States;

/// <summary>A figure left standing breathes, and now and then does something else.</summary>
public sealed class IdleTests
{
    // A point on the front of the chest and both shoulders, seen from the body.
    private static Vector3[] Chest(Figure f) =>
    [
        f.Carried(HumanJoints.Spine2, new(0f, 1.85f, .22f)) - f.Model.Row3.Xyz,
        f.At(HumanJoints.UpperarmL) - f.Model.Row3.Xyz,
        f.At(HumanJoints.UpperarmR) - f.Model.Row3.Xyz,
    ];

    [AcceptanceFact("R163")]
    public Task R163_TheIdleBreathesWithoutAPause() => Timed(() =>
    {
        (MotionStage stage, Walker walker, _) = Settled(0f);
        Holds(StateMeasures.Breathing([.. walker.Run(stage, 12f).Select(Chest)]));
    });

    [AcceptanceFact("R164")]
    public Task R164_TheIdleVariesAndReturns() => Timed(() =>
    {
        (MotionStage stage, Walker walker, Figure plain) = Settled(0f);
        string Clips(Figure f) => $"{f.Report.Clip}+{f.Report.UpperClip}";
        List<(string, float)> frames = [];
        for (int i = 0; i < 120 * 60; i++)
        {
            Figure drawn = walker.Step(stage);
            frames.Add((Clips(drawn), StateMeasures.Body.Max(j => (drawn.At(j) - plain.At(j)).Length)));
        }

        Holds(StateMeasures.Variations(Clips(plain), frames));
    });
}
