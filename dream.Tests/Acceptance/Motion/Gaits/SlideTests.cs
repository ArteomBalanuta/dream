using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;
using Xunit.Abstractions;

namespace Dream.Tests.Acceptance.Motion.Gaits;

// Section 6.2: a planted foot slides less than 8% of ground speed at every speed the player reaches. Speeds are walk,
// cruise and Shift with what lies between; degrees are from the facing, positive to the figure's left.
public sealed class SlideTests(ITestOutputHelper output)
{
    // Contacts are measured at twice the drawn rate.
    private const float Seconds = 1f / 120f;

    /// <summary>The frames of a steady movement, after a second to get into it.</summary>
    private static List<Figure> Steady(float speed, float degrees)
    {
        MotionStage stage = MotionStage.Open();
        Walker walker = new();
        walker.Move(speed, degrees);
        walker.Run(stage, 1f, Seconds);
        return walker.Run(stage, 4f, Seconds);
    }

    private static void Planted(float speed, float degrees)
    {
        List<string> faults = Ground.Slides(Steady(speed, degrees), $"{speed} units/s at {degrees} degrees");
        Assert.True(faults.Count == 0, string.Join('\n', faults));
    }

    [AcceptanceTheory("R138")]
    [InlineData(.64f)]
    [InlineData(1f)]
    [InlineData(1.72f)]
    [InlineData(2.5f)]
    [InlineData(4f)]
    public void R138_APlantedFootStaysGoingForward(float speed) => Planted(speed, 0f);

    [AcceptanceTheory("R139")]
    [InlineData(.64f, 90f)]
    [InlineData(1f, 90f)]
    [InlineData(1.72f, 90f)]
    [InlineData(2.5f, 90f)]
    [InlineData(4f, 90f)]
    [InlineData(.64f, -90f)]
    [InlineData(1f, -90f)]
    [InlineData(1.72f, -90f)]
    [InlineData(2.5f, -90f)]
    [InlineData(4f, -90f)]
    public void R139_APlantedFootStaysInAStrafe(float speed, float degrees) => Planted(speed, degrees);

    [AcceptanceTheory("R140")]
    [InlineData(.64f)]
    [InlineData(1f)]
    [InlineData(1.72f)]
    [InlineData(2.5f)]
    [InlineData(4f)]
    public void R140_APlantedFootStaysInABackpedal(float speed) => Planted(speed, 180f);

    // Every reading of R153 asks for the limit at the Shift speed of 4.0, which has no clip of its own sideways or back.
    [AcceptanceTheory("R153")]
    [InlineData(90f)]
    [InlineData(-90f)]
    [InlineData(180f)]
    public void R153_APlantedFootStaysAtShiftSpeed(float degrees) => Planted(4f, degrees);

    // The limit binds steady speeds only (D-32). Through a change the slide is measured and printed, not judged.
    [AcceptanceTheory("R271")]
    [InlineData("start")]
    [InlineData("stop")]
    [InlineData("turn")]
    [InlineData("blend")]
    public void R271_TheSlideThroughAChangeIsReported(string change)
    {
        MotionStage stage = MotionStage.Open();
        Walker walker = new();
        if (change != "start") walker.Move(1.72f);
        List<Figure> frames = walker.Run(stage, 1.5f, Seconds);
        int changed = frames.Count;
        switch (change)
        {
            case "start": walker.Move(1.72f); break;
            case "stop": walker.Move(0f); break;
            case "blend": walker.Move(.64f); break;
        }

        for (int i = 0; i < 180; i++)
        {
            // A quarter turn in a quarter of a second, going where the figure faces.
            if (change == "turn" && i < 30)
            {
                float angle = MathHelper.DegreesToRadians(3f * (i + 1));
                walker.Facts = walker.Facts with { Facing = new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) };
                walker.Move(1.72f);
            }

            frames.Add(walker.Step(stage, Seconds));
        }

        List<Feet.Stance> stances = [.. Feet.Stances(frames, true), .. Feet.Stances(frames, false)];
        Assert.True(stances.Count > 0, $"{change}: no foot ever stands on the ground, so there is no slide to measure");
        // Half a second from the change on; a stance outside it is steady movement.
        List<Feet.Stance> through = [.. stances.Where(s => s.Last >= changed && s.First < changed + 60)];
        if (through.Count == 0) output.WriteLine($"{change}: no stance in the half second of the change");
        foreach (Feet.Stance stance in through)
        {
            output.WriteLine($"{change}: the {(stance.Left ? "left" : "right")} foot slid {stance.Slid:0.000} units of "
                + $"{stance.Travelled:0.000} in frames {stance.First} to {stance.Last}");
        }
    }
}
