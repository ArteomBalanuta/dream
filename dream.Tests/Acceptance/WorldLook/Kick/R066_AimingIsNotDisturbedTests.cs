using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// The movement of the picture does not disturb aiming.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R066_AimingIsNotDisturbedTests
{
    // The author's own reading: what the two runs give may differ by no more than a centimetre of aim.
    private const float ToleranceMetres = 0.01f;

    [WorldLookFact("R066")]
    public void The_Moved_Picture_Does_Not_Disturb_Aiming()
    {
        Seen rest = new(Vector3.UnitX, Vector3.UnitZ, "", Vector3.Zero, "", [], Vector2.Zero);
        Assert.True(Differences([rest], [rest]) == null, "R066: the measure must accept an aim that stays");
        Assert.True(Differences([rest], [rest with { AimPoint = new Vector3(1.05f, 0f, 0f) }]) != null, "R066: the measure must refuse an aim that moved");

        KickRecording recording = KickRecording.For("R066");
        foreach (Act act in new[] { Act.Watch })
        {
            Disturbance with = recording.While(act, shake: 1f);
            Disturbance without = recording.While(act, shake: 0f);

            // Without a moved picture there is nothing that could disturb.
            string? still = KickRules.SomeMovement(with.Frames);
            Assert.True(still == null, $"R066: looked for a moved picture after four hits and a hurt ({act}); {still}");

            string? problem = Differences(without.Seen, with.Seen);
            Assert.True(problem == null, $"R066: looked for the same aim with and without the movement ({act}); {problem}");
        }
    }

    private static string? Differences(IReadOnlyList<Seen> without, IReadOnlyList<Seen> with)
    {
        for (int i = 0; i < without.Count; i++)
        {
            float point = (with[i].AimPoint - without[i].AimPoint).Length;
            float facing = (with[i].Facing - without[i].Facing).Length;
            if (point > ToleranceMetres || facing > ToleranceMetres)
            {
                return $"in frame {i} the aim point lay {point:0.000} m off and the facing differed by {facing:0.000}";
            }
        }

        return null;
    }
}
