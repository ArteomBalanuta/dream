using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// The movement of the picture does not disturb picking: the pointer at the edges of an enemy picks the same.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R068_PickingIsNotDisturbedTests
{
    // The author's own reading: what the two runs give may differ by no more than nothing: the picked actor is the same or it is not.

    [WorldLookFact("R068")]
    public void The_Moved_Picture_Does_Not_Disturb_Picking()
    {
        Seen enemy = new(Vector3.Zero, Vector3.Zero, "Enemy 1", Vector3.Zero, "", [], Vector2.Zero);
        Seen ground = enemy with { Hover = "None" };
        Assert.True(Differences([enemy, ground], [enemy, ground]) == null, "R068: the measure must accept the same picks");
        Assert.True(Differences([enemy, ground], [enemy, enemy]) != null, "R068: the measure must refuse another pick");

        KickRecording recording = KickRecording.For("R068");
        foreach (Act act in new[] { Act.Watch })
        {
            Disturbance with = recording.While(act, shake: 1f);
            Disturbance without = recording.While(act, shake: 0f);

            // Without a moved picture there is nothing that could disturb.
            string? still = KickRules.SomeMovement(with.Frames);
            Assert.True(still == null, $"R068: looked for a moved picture after four hits and a hurt ({act}); {still}");

            string? problem = Differences(without.Seen, with.Seen);
            Assert.True(problem == null, $"R068: looked for the same picked actor with and without the movement ({act}); {problem}");
        }
    }

    private static string? Differences(IReadOnlyList<Seen> without, IReadOnlyList<Seen> with)
    {
        int picking = without.Count(s => s.Hover.Contains("Enemy", StringComparison.Ordinal));
        if (picking == 0 || picking == without.Count)
        {
            return $"the pointer picked the enemy in {picking} of {without.Count} frames, so its edge was not tried";
        }

        for (int i = 0; i < without.Count; i++)
        {
            if (with[i].Hover != without[i].Hover)
            {
                return $"in frame {i} the pick was '{with[i].Hover}' with and '{without[i].Hover}' without";
            }
        }

        return null;
    }
}
