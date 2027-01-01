using Dream.Rendering.Ui;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// The movement of the picture does not disturb the HUD: it is drawn the same, and stays where it is on the screen.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R069_HudIsNotDisturbedTests
{
    // The author's own reading: a quarter of a pixel for the bar on the screen. Damage numbers and the like hang on
    // places in the world, which two runs do not find to the pixel; they may differ by one and a half.
    private const float TolerancePixels = 0.25f;
    private const float DrawnTolerancePixels = 1.5f;

    [WorldLookFact("R069")]
    public void The_Moved_Picture_Does_Not_Disturb_The_Hud()
    {
        HudReader.Quad quad = new(UiPage.Font, new UiRect(1f, 2f, 3f, 4f), Vector4.Zero, UiColor.White, 0);
        Seen rest = new(Vector3.Zero, Vector3.Zero, "", Vector3.Zero, "", [quad], Vector2.Zero);
        Assert.True(Differences([rest], [rest]) == null, "R069: the measure must accept a HUD that stays");
        Assert.True(Differences([rest], [rest with { Hud = [quad with { Rect = new UiRect(3f, 2f, 3f, 4f) }] }]) != null, "R069: the measure must refuse moved draw commands");
        Assert.True(Differences([rest], [rest with { HudShift = new Vector2(2f, 0f) }]) != null, "R069: the measure must refuse a HUD shifted with the picture");

        KickRecording recording = KickRecording.For("R069");
        foreach (Act act in new[] { Act.Watch })
        {
            Disturbance with = recording.While(act, shake: 1f);
            Disturbance without = recording.While(act, shake: 0f);

            // Without a moved picture there is nothing that could disturb.
            string? still = KickRules.SomeMovement(with.Frames);
            Assert.True(still == null, $"R069: looked for a moved picture after four hits and a hurt ({act}); {still}");

            string? problem = Differences(without.Seen, with.Seen);
            Assert.True(problem == null, $"R069: looked for the same HUD with and without the movement ({act}); {problem}");
        }
    }

    private static string? Differences(IReadOnlyList<Seen> without, IReadOnlyList<Seen> with)
    {
        for (int i = 0; i < without.Count; i++)
        {
            if (!with[i].Hud.SequenceEqual(without[i].Hud, new SameDrawing()))
            {
                int piece = with[i].Hud.Zip(without[i].Hud).TakeWhile(p => new SameDrawing().Equals(p.First, p.Second)).Count();
                return $"in frame {i} the HUD drew {with[i].Hud.Length} pieces with and {without[i].Hud.Length} without; "
                    + $"piece {piece} was {with[i].Hud.ElementAtOrDefault(piece)} with and {without[i].Hud.ElementAtOrDefault(piece)} without";
            }

            if (with[i].HudShift.Length > TolerancePixels)
            {
                return $"in frame {i} the bar at the foot of the screen lay {with[i].HudShift.Length:0.00} px off its place";
            }
        }

        return null;
    }

    // The same piece of art in the same colour at the same place; places worked out through the camera differ by
    // parts of a pixel from run to run.
    private sealed class SameDrawing : IEqualityComparer<HudReader.Quad>
    {
        public bool Equals(HudReader.Quad a, HudReader.Quad b) =>
            a with { Rect = b.Rect } == b
            && Math.Abs(a.Rect.X - b.Rect.X) <= DrawnTolerancePixels && Math.Abs(a.Rect.Y - b.Rect.Y) <= DrawnTolerancePixels
            && Math.Abs(a.Rect.W - b.Rect.W) <= DrawnTolerancePixels && Math.Abs(a.Rect.H - b.Rect.H) <= DrawnTolerancePixels;

        public int GetHashCode(HudReader.Quad quad) => quad.Page.GetHashCode();
    }
}
