using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// With screen shake at off, heavy hits, Cleave and being hurt do not move the picture.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R151_ShakeAtZeroKeepsThePictureStillTests
{
    [WorldLookFact("R151")]
    public void With_Shake_At_Zero_Nothing_Moves_The_Picture()
    {
        // The measure: it accepts a picture at rest and refuses one that shakes.
        Assert.True(KickRules.NoMovement(KickRules.Shake(0f, 18)) == null, "R151: the measure must accept a picture at rest");
        Assert.True(KickRules.NoMovement(KickRules.Shake(3f, 18)) != null, "R151: the measure must refuse a shake");

        KickRecording recording = KickRecording.For("R151");
        foreach (Cause cause in Enum.GetValues<Cause>())
        {
            // Without a movement at 1 there is nothing the setting could take away.
            string? atOne = KickRules.SomeMovement(recording.After(cause, shake: 1f));
            Assert.True(atOne == null, $"R151: looked for a movement after {cause} with shake at 1, for the setting to take away; {atOne}");

            string? atZero = KickRules.NoMovement(recording.After(cause, shake: 0f));
            Assert.True(atZero == null, $"R151: looked for no movement after {cause} with shake at 0; {atZero}");
        }
    }
}
