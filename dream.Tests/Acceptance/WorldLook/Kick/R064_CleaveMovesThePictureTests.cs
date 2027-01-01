using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// Cleave moves the picture slightly and briefly.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R064_CleaveMovesThePictureTests
{
    [WorldLookFact("R064")]
    public void Cleave_Moves_The_Picture_Slightly_And_Briefly()
    {
        KickRules.CheckBriefMovement("R064");

        KickRecording recording = KickRecording.For("R064");
        foreach (Cause cause in new[] { Cause.Cleave })
        {
            string? problem = KickRules.BriefMovement(recording.After(cause, shake: 1f));
            Assert.True(problem == null, $"R064: looked for a slight, brief movement of the picture after {cause}; {problem}");
        }
    }
}
