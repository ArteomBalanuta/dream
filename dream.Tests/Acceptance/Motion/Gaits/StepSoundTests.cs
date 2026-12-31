using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Gaits;

// Section 6.2: footstep sounds fall on the frames in which feet land. Frames are drawn frames of 1/60 s, and the
// sounds are those of the scene's own step audio, fed with where the body is drawn.
public sealed class StepSoundTests
{
    private static Vector3 FeetOf(Walker walker) => walker.Facts.Position - new Vector3(0f, Walker.BodyCentre, 0f);

    /// <summary>One drawn frame: the body moves, is posed, and the scene plays what it plays.</summary>
    private static Figure Frame(MotionStage stage, Walker walker, StepSounds sounds)
    {
        Figure drawn = walker.Step(stage);
        sounds.Frame(FeetOf(walker), MotionStage.Frame);
        return drawn;
    }

    [AcceptanceTheory("R143", Timeout = 60_000)]
    [InlineData(.64f, 0f)]
    [InlineData(1f, 0f)]
    [InlineData(1.72f, 0f)]
    [InlineData(2.5f, 0f)]
    [InlineData(4f, 0f)]
    [InlineData(1.72f, 90f)]
    [InlineData(1.72f, 180f)]
    public Task R143_AStepSoundsWhenAFootLands(float speed, float degrees) => Task.Run(() =>
    {
        Assert.True(FigureSwitch.UseNew, "the new figure is off: DREAM_NEW_FIGURE is set to something else than 1");
        MotionStage stage = MotionStage.Open();
        using StepSounds sounds = new(stage);
        Walker walker = new();
        walker.Move(speed, degrees);
        for (int i = 0; i < 60; i++) Frame(stage, walker, sounds);

        List<Figure> frames = [];
        List<int> heard = [];
        for (int i = 0; i < 240; i++)
        {
            int before = sounds.Heard;
            frames.Add(Frame(stage, walker, sounds));
            for (int n = before; n < sounds.Heard; n++) heard.Add(i);
        }

        List<Feet.Stance> stances = [.. Feet.Stances(frames, true), .. Feet.Stances(frames, false)];
        List<string> faults = Landings.Faults(stances, heard, $"{speed} units/s at {degrees} degrees");
        Assert.True(faults.Count == 0, string.Join('\n', faults));
    });

    [AcceptanceFact("R143", Timeout = 60_000)]
    public Task R143_NoStepSoundsAtRestOrInTheAir() => Task.Run(() =>
    {
        Assert.True(FigureSwitch.UseNew, "the new figure is off: DREAM_NEW_FIGURE is set to something else than 1");
        MotionStage stage = MotionStage.Open();
        using StepSounds sounds = new(stage);
        Walker walker = new();
        for (int i = 0; i < 240; i++) Frame(stage, walker, sounds);
        Assert.True(sounds.Heard == 0, $"{sounds.Heard} step sounds in 4 s at rest, none wanted");

        // Running, then a jump of a unit: from .4 units up the figure is clearly in the air.
        walker.Move(1.72f);
        for (int i = 0; i < 120; i++) Frame(stage, walker, sounds);
        // Silence in the air says nothing when no step is ever heard.
        Assert.True(sounds.Heard > 0, "no step sounds in 2 s of running");
        Vector3 along = walker.Facts.Velocity;
        int inTheAir = 0, clearly = 0;
        for (int i = 1; i <= 48; i++)
        {
            float part = i / 48f, height = 4f * part * (1f - part);
            float up = height + Walker.BodyCentre - walker.Facts.Position.Y;
            walker.Facts = walker.Facts with { Velocity = along + new Vector3(0f, up / MotionStage.Frame, 0f), Grounded = i == 48 };
            int before = sounds.Heard;
            Frame(stage, walker, sounds);
            if (height <= .4f) continue;
            clearly++;
            inTheAir += sounds.Heard - before;
        }

        Assert.True(clearly > 0 && inTheAir == 0, $"{inTheAir} step sounds in {clearly} frames in the air, none wanted");
    });
}
