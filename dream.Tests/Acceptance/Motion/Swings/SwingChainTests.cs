using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Swings;

/// <summary>Attacks that follow each other, come on top of other actions, or belong to another player.</summary>
public sealed class SwingChainTests
{
    private const float Pause = 2f;

    public static TheoryData<string> Melee() => [.. Arsenal.Kinds.Where(k => k != "bow")];

    public static TheoryData<string, float> KindsAtIntervals()
    {
        TheoryData<string, float> rows = [];
        foreach (string kind in Arsenal.Kinds)
        {
            foreach (float interval in new[] { .21f, .40f, Fighter.Interval }) rows.Add(kind, interval);
        }

        return rows;
    }

    // A light is no kind of its own to look at, but other players swing it too.
    public static TheoryData<string> Held() => [.. Arsenal.Kinds, "light"];

    [AcceptanceTheory("R274")]
    [MemberData(nameof(Melee))]
    public void R274_TheSecondAttackSwingsAnotherWayFromWhereTheFirstEnded(string kind)
    {
        Fighter fighter = new(Arsenal.Item(kind));
        List<Figure> stance = [fighter.Step()];
        List<Figure> first = Swing(fighter), second = Swing(fighter);

        SecondIsAnother(kind, first, second);

        bool left = stance[0].MainHandInLeft;
        Vector3 start = SwingMeasures.Hand(stance, left)[0], end = SwingMeasures.Hand(first, left)[^1];
        // The contract cross-fades a chain in .06 s: by then the hand has left the first end pose little.
        Vector3 soon = SwingMeasures.Hand(second, left)[(int)MathF.Round(.06f / MotionStage.Frame)];
        Assert.True((end - start).Length >= Figure.Visible,
            $"{kind}: the first swing ends {(end - start).Length:0.0000} from the stance, so nothing can chain from its end");
        Assert.True((soon - end).Length < (soon - start).Length,
            $"{kind}: the second swing is {(soon - end).Length:0.0000} from the first one's end and "
            + $"{(soon - start).Length:0.0000} from the stance after .06 s");
    }

    [AcceptanceTheory("R275")]
    [MemberData(nameof(Melee))]
    public void R275_AfterAPauseTheFirstSwingPlaysAgain(string kind)
    {
        Fighter fighter = new(Arsenal.Item(kind));
        List<Figure> first = Swing(fighter), second = Swing(fighter);
        fighter.Record(Pause);
        List<Figure> again = Swing(fighter);

        SecondIsAnother(kind, first, second);

        float differ = SwingMeasures.PathsDiffer(PathOf(first), PathOf(again));
        Assert.True(differ < Figure.Visible && Last(kind, again) == Last(kind, first),
            $"{kind}: after {Pause} s the swing {Last(kind, again)} differs {differ:0.0000} from the first, {Last(kind, first)}");
    }

    // Scenario 9: each event is left out once. One that is seen changes what is drawn.
    [AcceptanceFact("R276")]
    public void R276_EveryAttackAndCastIsDrawn()
    {
        const int cleave = 90; // 1.5 s, when what came before is over
        (int Frame, string? Skill)[] events =
        [
            (0, null), (6, "skill.bolt"), (13, null),
            (cleave, "skill.cleave"), (cleave + 1, "skill.bolt"), (cleave + 12, null),
        ];
        List<Figure> all = Play(events, omit: -1);
        string[] joints = [.. SwingMeasures.Arms, .. SwingMeasures.Hips];

        List<string> unseen =
        [
            .. Enumerable.Range(0, events.Length)
                .Where(i => SwingMeasures.Apart(all, Play(events, i), joints) < Figure.Visible)
                .Select(i => $"{events[i].Skill ?? "attack"} in frame {events[i].Frame}"),
        ];

        Assert.True(unseen.Count == 0, "leaving these out changes nothing that shows: " + string.Join(", ", unseen));
    }

    [AcceptanceTheory("R277")]
    [MemberData(nameof(KindsAtIntervals))]
    public void R277_EachSwingOfAChainPlaysInItsOwnInterval(string kind, float interval)
    {
        Fighter fighter = new(Arsenal.Item(kind)), resting = new(Arsenal.Item(kind));
        Figure before = fighter.Step();
        resting.Step();
        bool left = kind != "bow" && before.MainHandInLeft;

        // Four attacks on the frames nearest to the interval.
        int frames = 0;
        for (int i = 0; i < 4; i++)
        {
            int until = (int)MathF.Round((i + 1) * interval / MotionStage.Frame);
            fighter.Attack(interval);
            List<Figure> window = [before];
            for (; frames < until; frames++) window.Add(fighter.Step());
            before = window[^1];

            var (step, way) = SwingMeasures.Travel(SwingMeasures.Hand(window, left));
            Assert.True(step >= Figure.Visible && way >= 10f * Figure.Pixel,
                $"{kind} every {interval} s, swing {i + 1}: the hand moves at most {step:0.0000} a frame "
                + $"(want {Figure.Visible:0.0000}, 2 px) and {way:0.0000} in all (want {10f * Figure.Pixel:0.0000}, 10 px)");
        }

        // The last swing is over: after a pause the figure is as one that never attacked.
        for (int i = 0; i < frames; i++) resting.Step();
        float apart = SwingMeasures.Apart(fighter.Record(Pause)[^1..], resting.Record(Pause)[^1..], SwingMeasures.Arms);
        Assert.True(apart < Figure.Visible, $"{kind} every {interval} s: {Pause} s later the arms are {apart:0.0000} from rest");
    }

    [AcceptanceTheory("R285")]
    [MemberData(nameof(Held))]
    public void R285_AnotherPlayersSwingIsOfTheKindInTheirMainHand(string kind)
    {
        string[] swings = Arsenal.Swings(kind);
        foreach (string? item in Arsenal.Items(kind))
        {
            Fighter other = new(item, kind: ActorKind.RemotePlayer);
            // What a client knows of another player's swing: no interval, and when its damage is drawn.
            other.Attack(interval: 0f, strikeIn: .2f);

            string[] shown = SwingMeasures.Attacks(other.Record(Fighter.Interval));

            Assert.True(shown.Length > 0 && shown.All(swings.Contains),
                $"{item ?? "empty hands"}: shows [{string.Join(", ", shown)}], want one of {string.Join(", ", swings)}");
        }
    }

    private static List<Figure> Swing(Fighter fighter)
    {
        fighter.Attack();
        return fighter.Record(Fighter.Interval);
    }

    private static List<Vector3> PathOf(List<Figure> swing) => SwingMeasures.Hand(swing, swing[0].MainHandInLeft);

    // The clip a swing ends in: its first frames may still report the one it fades out of.
    private static string Last(string kind, List<Figure> swing)
    {
        string[] shown = SwingMeasures.Attacks(swing);
        Assert.True(shown.Length > 0, $"{kind}: no frame reports an attack clip");
        return shown[^1];
    }

    private static void SecondIsAnother(string kind, List<Figure> first, List<Figure> second)
    {
        float differ = SwingMeasures.PathsDiffer(PathOf(first), PathOf(second));
        Assert.True(differ >= Figure.Visible && Last(kind, first) != Last(kind, second),
            $"{kind}: the second swing {Last(kind, second)} differs {differ:0.0000} from the first, {Last(kind, first)} "
            + $"(want another, {Figure.Visible:0.0000} apart, 2 px)");
    }

    // The events in their frames over 3 s of strafing, without the one to omit.
    private static List<Figure> Play((int Frame, string? Skill)[] events, int omit)
    {
        Fighter fighter = new(Arsenal.Item("dagger"), speed: 1.72f, degrees: 90f);
        List<Figure> frames = [];
        for (int frame = 0; frame < 180; frame++)
        {
            for (int i = 0; i < events.Length; i++)
            {
                if (i == omit || events[i].Frame != frame) continue;
                if (events[i].Skill is string skill) fighter.Cast(skill);
                else fighter.Attack(.21f);
            }

            frames.Add(fighter.Step());
        }

        return frames;
    }
}
