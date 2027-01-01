using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// Being hurt moves the picture slightly and briefly, also in the frame in which four heavy hits land.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R065_BeingHurtMovesThePictureTests
{
    [WorldLookFact("R065")]
    public void Being_Hurt_Moves_The_Picture_Slightly_And_Briefly()
    {
        KickRules.CheckBriefMovement("R065");

        KickRecording recording = KickRecording.For("R065");
        foreach (Cause cause in new[] { Cause.Hurt, Cause.AllAtOnce })
        {
            string? problem = KickRules.BriefMovement(recording.After(cause, shake: 1f));
            Assert.True(problem == null, $"R065: looked for a slight, brief movement of the picture after {cause}; {problem}");
        }
    }
}
