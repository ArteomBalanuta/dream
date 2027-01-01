using Dream.Rendering.LookContracts;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R125_TheFrameHoldsAt1440x1024Tests
{
    [WorldLookFact("R125")]
    public void The_Passes_Of_This_Work_Leave_144_Frames_A_Second_At_1440x1024()
    {
        FrameCost.Both measured = FrameCost.InTheScene;
        FrameCost.Check("R125", 1440, 1024, measured.Default, measured.Error);
    }

    [WorldLookFact("R125")]
    public void The_Measure_Accepts_A_Quick_Frame_And_Refuses_A_Slow_Or_Unmeasured_One()
    {
        double[] quick = [.. Enumerable.Repeat(2d, 40)];
        double[] slow = [.. Enumerable.Repeat(8d, 40)];

        Assert.Null(FrameCost.Fault([], quick));
        Assert.NotNull(FrameCost.Fault([], slow));
        Assert.NotNull(FrameCost.Fault([], quick[..10]));
        Assert.NotNull(FrameCost.Fault([LookPass.Shadows], quick));
    }
}
