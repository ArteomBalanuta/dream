using Dream.Rendering.Ui;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Quickbar;

// One look at the screen with an enemy under the pointer: the words that name it and where the pointer was.
internal sealed record FrameLook(IReadOnlyList<UiRect> Named, Vector2 Pointer);

// The target frame is what names the enemy and stays where it is: for two pointer positions over the same enemy, and
// after the enemy has gone elsewhere. Nothing that names it may move by as much as the pointer did.
internal static class FrameMeasures
{
    // Words drawn at the same place, within rounding.
    private const float Same = 1.5f;

    // The place of the frame's words in the first look, or null and why there is none.
    public static (UiRect? Frame, string? Fault) Find(FrameLook first, FrameLook moved, FrameLook elsewhere)
    {
        foreach (FrameLook other in new[] { moved, elsewhere })
        {
            Vector2 way = other.Pointer - first.Pointer;
            if (first.Named.Any(a => other.Named.Any(b => Near(new Vector2(b.X - a.X, b.Y - a.Y), way))
                    && !other.Named.Any(b => Near(new Vector2(b.X - a.X, b.Y - a.Y), Vector2.Zero))))
            {
                return (null, "no target frame found: words naming the enemy move with the pointer, so a panel still follows it");
            }
        }

        foreach (UiRect a in first.Named)
        {
            if (Stays(a, moved) && Stays(a, elsewhere))
            {
                return (a, null);
            }
        }

        return (null, $"no target frame found: no words naming the enemy keep their place (looked at {first.Named.Count}, {moved.Named.Count} and {elsewhere.Named.Count})");
    }

    // Health is shown by the number appearing at the frame, or by a frame that holds still changing when the enemy is hurt.
    public static bool ShowsHealth(bool numberAppeared, IReadOnlyList<string> unhurt, string hurt) =>
        numberAppeared || (unhurt.Distinct().Count() == 1 && hurt != unhurt[0]);

    private static bool Stays(UiRect a, FrameLook look) => look.Named.Any(b => Near(new Vector2(b.X - a.X, b.Y - a.Y), Vector2.Zero));

    private static bool Near(Vector2 a, Vector2 b) => Math.Abs(a.X - b.X) <= Same && Math.Abs(a.Y - b.Y) <= Same;
}
