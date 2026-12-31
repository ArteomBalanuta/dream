using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R126_TheFrameHoldsAt2560x1440Tests
{
    [WorldLookFact("R126")]
    public void The_Passes_Of_This_Work_Leave_144_Frames_A_Second_At_2560x1440()
    {
        FrameCost.Both measured = FrameCost.InTheScene;
        FrameCost.Check("R126", 2560, 1440, measured.Large, measured.Error);
    }

    [WorldLookFact("R126")]
    public void The_Measure_Accepts_A_Quick_Frame_And_Refuses_A_Slow_One()
    {
        // Just under and just over 1000/144 ms.
        Assert.Null(FrameCost.Fault([], [.. Enumerable.Repeat(6.9d, 40)]));
        Assert.NotNull(FrameCost.Fault([], [.. Enumerable.Repeat(7d, 40)]));
    }
}
