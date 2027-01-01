using Dream.Rendering.Mist;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Rendering.Mist;

public class MistLookTests
{
    private static float s_sink;

    [Fact]
    public void Edge_Loudness_Falls_From_Night_To_Day()
    {
        Assert.Equal(0.80f, MistLook.EdgeLoudness(0f));
        Assert.Equal(0.40f, MistLook.EdgeLoudness(1f));
        Assert.Equal(0.60f, MistLook.EdgeLoudness(0.5f), 5);

        float previous = MistLook.EdgeLoudness(0f);
        for (int i = 1; i <= 1000; i++)
        {
            float loudness = MistLook.EdgeLoudness(i / 1000f);
            Assert.True(loudness <= previous, $"loudness rises at daylight {i / 1000f}");
            previous = loudness;
        }
    }

    [Fact]
    public void Edge_Loudness_Clamps_And_Reads_Not_Finite_As_Day()
    {
        Assert.Equal(0.80f, MistLook.EdgeLoudness(-3f));
        Assert.Equal(0.40f, MistLook.EdgeLoudness(7f));
        Assert.Equal(0.40f, MistLook.EdgeLoudness(float.NaN));
        Assert.Equal(0.40f, MistLook.EdgeLoudness(float.PositiveInfinity));
        Assert.Equal(0.40f, MistLook.EdgeLoudness(float.NegativeInfinity));
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        AllocationAssert.AtMost(0, () =>
        {
            for (int i = 0; i < 1000; i++)
            {
                s_sink = MistLook.EdgeLoudness(i / 1000f);
            }
        });
    }
}
