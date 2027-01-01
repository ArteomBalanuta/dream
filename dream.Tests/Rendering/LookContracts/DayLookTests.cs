using Dream.Rendering.LookContracts;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Rendering.LookContracts;

public class DayLookTests
{
    private const float Tolerance = 1e-5f;

    [Fact]
    public void Weights_Sum_To_One_And_Never_Jump()
    {
        const int Times = 20000;
        DayLook previous = DayLook.At((Times - 1) / (float)Times);

        for (int i = 0; i < Times; i++)
        {
            float time = i / (float)Times;
            DayLook look = DayLook.At(time);

            Assert.InRange(look.Dawn, 0f, 1f);
            Assert.InRange(look.Noon, 0f, 1f);
            Assert.InRange(look.Dusk, 0f, 1f);
            Assert.InRange(look.Night, 0f, 1f);
            Assert.InRange(look.Daylight, 0f, 1f);
            Assert.InRange(look.Dawn + look.Noon + look.Dusk + look.Night, 1f - Tolerance, 1f + Tolerance);
            Assert.True(CountAboveZero(look) <= 2, $"More than two weights at time {time}: {look}");
            Assert.True(LargestStep(previous, look) <= 0.002f, $"Jump at time {time}: {previous} to {look}");

            previous = look;
        }
    }

    [Theory]
    // hour, dawn, noon, dusk, night, daylight
    [InlineData(0f, 0f, 0f, 0f, 1f, 0f)]
    [InlineData(4f, 0f, 0f, 0f, 1f, 0f)]
    [InlineData(5f, 0.5f, 0f, 0f, 0.5f, 0f)]
    [InlineData(5.5f, 0.84375f, 0f, 0f, 0.15625f, 0f)]
    [InlineData(6f, 1f, 0f, 0f, 0f, 2f / 27f)]
    [InlineData(7.25f, 0.5f, 0.5f, 0f, 0f, 0.623843f)]
    [InlineData(8.5f, 0f, 1f, 0f, 0f, 1f)]
    [InlineData(12f, 0f, 1f, 0f, 0f, 1f)]
    [InlineData(15.5f, 0f, 1f, 0f, 0f, 1f)]
    [InlineData(16.75f, 0f, 0.5f, 0.5f, 0f, 0.623843f)]
    [InlineData(18f, 0f, 0f, 1f, 0f, 2f / 27f)]
    [InlineData(18.5f, 0f, 0f, 0.84375f, 0.15625f, 0f)]
    [InlineData(19f, 0f, 0f, 0.5f, 0.5f, 0f)]
    [InlineData(20f, 0f, 0f, 0f, 1f, 0f)]
    public void Values_At_The_Hour_Constants(float hour, float dawn, float noon, float dusk, float night, float daylight)
    {
        DayLook look = DayLook.At(hour / 24f);

        Assert.Equal(dawn, look.Dawn, 1e-4f);
        Assert.Equal(noon, look.Noon, 1e-4f);
        Assert.Equal(dusk, look.Dusk, 1e-4f);
        Assert.Equal(night, look.Night, 1e-4f);
        Assert.Equal(daylight, look.Daylight, 1e-4f);
    }

    [Fact]
    public void Fire_Share_Falls_By_Day()
    {
        Assert.Equal(1f, DayLook.At(0f).FireShare, Tolerance);
        Assert.Equal(0.15f, DayLook.At(0.5f).FireShare, Tolerance);
    }

    [Fact]
    public void Time_Wraps_And_Not_Finite_Is_Noon()
    {
        DayLook night = new(0f, 0f, 0f, 1f, 0f);
        DayLook noon = new(0f, 1f, 0f, 0f, 1f);

        Assert.Equal(DayLook.At(0.25f), DayLook.At(1.25f));
        Assert.Equal(DayLook.At(0.5f), DayLook.At(-0.5f));
        Assert.Equal(night, DayLook.At(1f));
        Assert.Equal(night, DayLook.At(-1e-9f));
        Assert.Equal(noon, DayLook.At(float.NaN));
        Assert.Equal(noon, DayLook.At(float.PositiveInfinity));
        Assert.Equal(noon, DayLook.At(float.NegativeInfinity));
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        float sum = 0f;
        float time = 0f;

        AllocationAssert.AtMost(0, () =>
        {
            for (int i = 0; i < 1000; i++)
            {
                time += 0.00137f;
                DayLook look = DayLook.At(time);
                sum += look.FireShare + look.Dawn + look.Noon + look.Dusk + look.Night + look.Daylight;
            }
        });

        Assert.True(sum > 0f);
    }

    private static int CountAboveZero(in DayLook look) =>
        (look.Dawn > 0f ? 1 : 0) + (look.Noon > 0f ? 1 : 0) + (look.Dusk > 0f ? 1 : 0) + (look.Night > 0f ? 1 : 0);

    private static float LargestStep(in DayLook from, in DayLook to) =>
        MathF.Max(
            MathF.Max(MathF.Abs(to.Dawn - from.Dawn), MathF.Abs(to.Noon - from.Noon)),
            MathF.Max(MathF.Abs(to.Dusk - from.Dusk), MathF.Abs(to.Night - from.Night)));
}
