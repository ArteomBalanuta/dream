using System.Collections.Concurrent;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Swings;

/// <summary>
/// The path of the striking hand. Where a swing is judged by the eye, the user looks at its film strip from the picture
/// tool of <c>tools/ui-assets/contracts/picture_tool.md</c>.
/// </summary>
public sealed class SwingShapeTests
{
    // Seconds until a remote player's damage is drawn, and how far from it the fastest step may lie: "around" is taken
    // as 3 frames of 60 Hz.
    private const float StrikeIn = .25f, Around = .05f;

    private static readonly ConcurrentDictionary<string, List<Vector3>> Paths = new();

    public static TheoryData<string> Kinds() => [.. Arsenal.Kinds];

    public static TheoryData<string, string> Pairs()
    {
        TheoryData<string, string> rows = [];
        for (int i = 0; i < Arsenal.Kinds.Length; i++)
        {
            for (int j = i + 1; j < Arsenal.Kinds.Length; j++) rows.Add(Arsenal.Kinds[i], Arsenal.Kinds[j]);
        }

        return rows;
    }

    // A bow's string hand moves farther in the draw than at the release, so it is judged by the next test.
    [AcceptanceTheory("R167")]
    [MemberData(nameof(Kinds))]
    public void R167_AnAttackWindsUpStrikesAndFollowsThrough(string kind)
    {
        if (kind == "bow")
        {
            BowDrawsAndFollowsThrough();
            return;
        }

        var swing = SwingMeasures.Strike(Record(kind, ActorKind.LocalPlayer, strikeIn: 0f).Hand);

        Assert.True(swing.Step >= Figure.Pixel, $"{kind}: the hand's fastest step is {swing.Step:0.0000}, so nothing strikes");
        Assert.True(swing.Back >= Figure.Visible,
            $"{kind}: the hand goes back {swing.Back:0.0000} before it strikes, want {Figure.Visible:0.0000} (2 px)");
        Assert.True(swing.Past >= Figure.Visible,
            $"{kind}: the hand runs {swing.Past:0.0000} past its fastest step, want {Figure.Visible:0.0000} (2 px)");

        // Only a remote player's facts say when the strike falls.
        var timed = SwingMeasures.Strike(Record(kind, ActorKind.RemotePlayer, StrikeIn).Hand);
        float fastest = timed.Peak * MotionStage.Frame;
        Assert.True(timed.Step >= Figure.Pixel && MathF.Abs(fastest - StrikeIn) <= Around,
            $"{kind}: the hand is fastest {fastest:0.000} s after the attack, the strike falls at {StrikeIn} s (+-{Around})");
    }

    [AcceptanceTheory("R168", "R273")]
    [MemberData(nameof(Pairs))]
    public void R168_R273_TwoKindsStrikeAlongDifferentPaths(string one, string other)
    {
        List<Vector3> a = PathOf(one), b = PathOf(other);

        float differ = SwingMeasures.PathsDiffer(a, b);

        Assert.True(differ >= Figure.Visible,
            $"{one} and {other}: the paths of the striking hand differ by {differ:0.0000}, want {Figure.Visible:0.0000} (2 px)");
    }

    // The local swing of a kind, from the pose before it, and red when the hand stays where it is.
    private static List<Vector3> PathOf(string kind)
    {
        List<Vector3> path = Paths.GetOrAdd(kind, k => Record(k, ActorKind.LocalPlayer, strikeIn: 0f).Hand);
        float moved = path.Max(p => (p - path[0]).Length);
        Assert.True(moved >= Figure.Visible, $"{kind}: the striking hand moves {moved:0.0000} in an attack");
        return path;
    }

    private static void BowDrawsAndFollowsThrough()
    {
        var (frames, hand) = Record("bow", ActorKind.RemotePlayer, StrikeIn);
        float[] apart = [.. frames.Select(f => (f.Socket(HumanJoints.GripL).Row3.Xyz - f.Socket(HumanJoints.GripR).Row3.Xyz).Length)];
        int release = (int)MathF.Round(StrikeIn / MotionStage.Frame);

        float draw = apart.Take(release + 1).Max() - apart[0];
        float past = hand.Skip(release).Max(p => (p - hand[release]).Length);

        Assert.True(draw >= Figure.Visible,
            $"bow: the hands draw {draw:0.0000} apart before the release, want {Figure.Visible:0.0000} (2 px)");
        Assert.True(past >= Figure.Visible,
            $"bow: the drawing hand runs {past:0.0000} on after the release, want {Figure.Visible:0.0000} (2 px)");
    }

    // One attack over its interval: the frames from the pose before it, and the path of the striking hand in them.
    private static (List<Figure> Frames, List<Vector3> Hand) Record(string kind, ActorKind actor, float strikeIn)
    {
        Fighter fighter = new(Arsenal.Item(kind), kind: actor);
        List<Figure> frames = [fighter.Step()];
        fighter.Attack(actor == ActorKind.LocalPlayer ? Fighter.Interval : 0f, strikeIn);
        frames.AddRange(fighter.Record(Fighter.Interval));
        bool left = kind != "bow" && frames[0].MainHandInLeft;
        return (frames, SwingMeasures.Hand(frames, left));
    }
}
