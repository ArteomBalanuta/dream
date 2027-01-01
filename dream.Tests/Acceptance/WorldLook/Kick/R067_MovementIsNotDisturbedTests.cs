using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// The movement of the picture does not disturb movement, by the keys or by a right click on the ground.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R067_MovementIsNotDisturbedTests
{
    // The author's own reading: the routes may lie 40 cm apart and differ by a metre in length. Two runs of the same
    // input do not start walking or take off for a jump in the same frame, so the routes on the ground are compared and
    // not the places frame by frame.
    private const float RouteMetres = 0.4f;
    private const float LengthMetres = 1f;

    [WorldLookFact("R067")]
    public void The_Moved_Picture_Does_Not_Disturb_Movement()
    {
        Seen rest = new(Vector3.Zero, Vector3.Zero, "", Vector3.Zero, "Walk (1, 1)", [], Vector2.Zero);
        Seen walked = rest with { Player = new Vector3(2f, 0f, 0f) };
        Assert.True(Differences([rest, walked], [rest, walked]) == null, "R067: the measure must accept the same way");
        Assert.True(Differences([rest, walked], [rest, walked with { Player = new Vector3(2f, 0f, 0.5f) }]) != null, "R067: the measure must refuse another way");
        Assert.True(Differences([rest, walked], [rest with { Goal = "Walk (2, 1)" }, walked]) != null, "R067: the measure must refuse another goal");

        KickRecording recording = KickRecording.For("R067");
        foreach (Act act in new[] { Act.Walk, Act.Click })
        {
            Disturbance with = recording.While(act, shake: 1f);
            Disturbance without = recording.While(act, shake: 0f);

            // Without a moved picture there is nothing that could disturb.
            string? still = KickRules.SomeMovement(with.Frames);
            Assert.True(still == null, $"R067: looked for a moved picture after four hits and a hurt ({act}); {still}");

            string? problem = Differences(without.Seen, with.Seen);
            Assert.True(problem == null, $"R067: looked for the same way of the player with and without the movement ({act}); {problem}");
        }
    }

    private static string? Differences(IReadOnlyList<Seen> without, IReadOnlyList<Seen> with)
    {
        float walked = OnTheGround(without, without.Count - 1).Length;
        if (walked < 0.5f)
        {
            return $"the player walked only {walked:0.00} m, so there was no movement to disturb";
        }

        float other = OnTheGround(with, with.Count - 1).Length;
        if (MathF.Abs(other - walked) > LengthMetres)
        {
            return $"the player walked {other:0.00} m with and {walked:0.00} m without";
        }

        for (int i = 0; i < with.Count; i++)
        {
            Vector2 place = OnTheGround(with, i);
            float apart = Enumerable.Range(0, without.Count).Min(n => (OnTheGround(without, n) - place).Length);
            if (apart > RouteMetres)
            {
                return $"in frame {i} the player was {apart:0.00} m off the way walked without";
            }
        }

        // Where a click sent the player; when it arrives there may differ by a tick.
        string goalWith = Goal(with);
        string goalWithout = Goal(without);
        return goalWith == goalWithout ? null : $"the click goal was '{goalWith}' with and '{goalWithout}' without";

        static string Goal(IReadOnlyList<Seen> seen) =>
            seen.FirstOrDefault(s => !s.Goal.StartsWith("None", StringComparison.Ordinal))?.Goal ?? "none";

        // Where the player stood in a frame, from where the run began, without the height.
        static Vector2 OnTheGround(IReadOnlyList<Seen> seen, int frame) => (seen[frame].Player - seen[0].Player).Xz;
    }
}
