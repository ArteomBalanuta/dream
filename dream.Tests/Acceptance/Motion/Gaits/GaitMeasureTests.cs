using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Gaits;

// The measures on made-up frames: a good example passes and a bad one of each rule is seen.
public sealed class GaitMeasureTests
{
    private const float Dt = 1f / 60f;

    // The rest pose carried forward at 1 unit/s for a second. The left foot, moved as a whole, stands from frame 5
    // to 29 at `height` model units, sliding by `share` of the ground, and is elsewhere lifted and carried along.
    private static List<Figure> Stands(float share = 0f, float height = 0f, int dips = 0)
    {
        List<Figure> frames = [];
        for (int i = 0; i < 60; i++)
        {
            bool stands = i is >= 5 and < 30;
            float back = stands ? -(1f - share) * (i - 5) * Dt / Figure.Scale : 0f;
            float up = !stands ? .3f : i < 5 + dips ? 0f : height;
            frames.Add(Posed(i * Dt, (HumanJoints.FootL, new(0f, up, back)), (HumanJoints.ToeL, new(0f, up, back))));
        }

        return frames;
    }

    private static Figure Posed(float travelled, params (string Joint, Vector3 By)[] moved)
    {
        Figure rest = Figure.Rest();
        foreach ((string joint, Vector3 by) in moved) rest.Joints[Figure.Index(joint)] *= Matrix4.CreateTranslation(by);
        return rest with { Model = rest.Model * Matrix4.CreateTranslation(0f, 0f, travelled) };
    }

    // A walk in place: the feet go round an ellipse of the stride and lift, the pelvis bobs.
    private static List<Figure> Gait(float cycles, float stride = .3f, float lift = .15f, float turn = 1f)
    {
        List<Figure> frames = [];
        for (int i = 0; i < 960; i++)
        {
            float at = turn * MathF.Tau * cycles * i * Cycle.Seconds;
            Vector3 Foot(float phase) => new(0f, lift * MathF.Max(MathF.Sin(at + phase), 0f), stride * MathF.Cos(at + phase));
            frames.Add(Posed(0f, (HumanJoints.FootL, Foot(0f)), (HumanJoints.ToeL, Foot(0f)),
                (HumanJoints.FootR, Foot(MathF.PI)), (HumanJoints.ToeR, Foot(MathF.PI)),
                (HumanJoints.Pelvis, new(0f, .03f * MathF.Sin(2f * at), 0f))));
        }

        return frames;
    }

    [Fact]
    public void EveryStanceIsHeldToTheSlideLimit()
    {
        // The right foot of these frames goes with the body and never stands, which is its own fault.
        Assert.DoesNotContain(Ground.Slides(Stands(), "good"), f => f.Contains("left"));
        Assert.Contains(Ground.Slides(Stands(.1f), "bad"), f => f.Contains("left foot slid"));
        Assert.Contains(Ground.Slides(Stands(), "good"), f => f.Contains("right foot never stands"));
        // A good stance does not average a bad one away.
        List<Figure> both = [.. Stands(), .. Stands(.2f)];
        Assert.Single(Ground.Slides(both, "mixed"), f => f.Contains("left foot slid"));
    }

    [Fact]
    public void APlantedFootAboveTheGroundFloats()
    {
        Assert.Empty(Ground.Floats(Stands(), Dt, .2f, "good"));
        Assert.Empty(Ground.Floats(Stands(height: .02f), Dt, .2f, "under a pixel"));
        Assert.Contains(Ground.Floats(Stands(height: .06f), Dt, .2f, "bad"), f => f.Contains("never comes down"));
        Assert.Contains(Ground.Floats(Stands(height: .06f, dips: 3), Dt, .2f, "bad"), f => f.Contains("planted 2.4 px above"));
    }

    [Fact]
    public void SinkingRestingAndSupportAreEachSeen()
    {
        Figure rest = Figure.Rest();
        Figure sunk = Posed(0f, (HumanJoints.FootL, new(0f, -.05f, 0f)), (HumanJoints.ToeL, new(0f, -.05f, 0f)));
        Figure lifted = Posed(0f, (HumanJoints.FootL, new(0f, .1f, 0f)), (HumanJoints.ToeL, new(0f, .1f, 0f)));
        Figure air = Posed(0f, (HumanJoints.FootL, new(0f, .1f, 0f)), (HumanJoints.ToeL, new(0f, .1f, 0f)),
            (HumanJoints.FootR, new(0f, .1f, 0f)), (HumanJoints.ToeR, new(0f, .1f, 0f)));

        Assert.Empty(Ground.Sinks([rest, lifted], "good"));
        Assert.Contains("2.0 px below", Assert.Single(Ground.Sinks([rest, sunk], "bad")));
        Assert.Empty(Ground.Rests([rest], "good"));
        Assert.Contains("4.0 px above", Assert.Single(Ground.Rests([rest, lifted], "bad")));
        Assert.Empty(Ground.Supported([rest, lifted], "good"));
        Assert.Single(Ground.Supported([rest, air], "bad"));
    }

    [Fact]
    public void OneClipAtTwoRatesIsNotTwoClips()
    {
        Cycle walk = Cycle.Of(Gait(1f))!;
        Assert.True(walk.Apart(Cycle.Of(Gait(1.73f))!) < Figure.Visible);
        Assert.True(walk.Apart(Cycle.Of(Gait(1f, stride: .45f))!) >= Figure.Visible);
        Assert.True(walk.Apart(Cycle.Of(Gait(1.3f, lift: .3f))!) >= Figure.Visible);
        Assert.True(walk.Apart(Cycle.Of(Gait(1f, turn: -1f))!) >= Figure.Visible);
        Assert.True(walk.Reversed().Apart(Cycle.Of(Gait(1f, turn: -1f))!) < Figure.Visible);
    }

    [Fact]
    public void FeetThatDoNotMoveHaveNoCycle()
    {
        Assert.Null(Cycle.Of(Gait(1f, stride: 0f, lift: 0f)));
        Assert.Null(Cycle.Of(Gait(.1f)));
    }

    [Fact]
    public void EachLandingWantsItsOwnSound()
    {
        Feet.Stance Lands(bool left, int frame) => new(left, frame, frame + 2, frame + 10, 0f, 1f);
        Feet.Stance[] stances = [Lands(true, 10), Lands(false, 30), Lands(true, 50), Lands(false, 70)];

        Assert.Empty(Landings.Faults(stances, [10, 31, 52, 70], "good"));
        Assert.Empty(Landings.Faults(stances, [3, 10, 31, 52, 70, 90], "outside the landings"));
        Assert.NotEmpty(Landings.Faults(stances, [10, 31, 70], "missing"));
        Assert.NotEmpty(Landings.Faults(stances, [13, 31, 52, 70], "late"));
        Assert.NotEmpty(Landings.Faults(stances, [10, 11, 31, 52, 70], "twice"));
        Assert.NotEmpty(Landings.Faults(stances, [10, 20, 31, 52, 70], "between"));
        Assert.NotEmpty(Landings.Faults([], [], "no landing"));
    }
}
