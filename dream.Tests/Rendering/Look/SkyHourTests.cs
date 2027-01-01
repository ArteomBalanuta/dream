using Dream.Rendering.Look;
using Dream.Rendering.Sky;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Look;

public class SkyHourTests
{
    private const float SecondsPerDay = 86_400f;

    private static float s_sink;

    [Fact]
    public void Every_Tenth_Of_A_Minute_Comes_Back()
    {
        const int Steps = 24 * 60 * 10;
        for (int i = 0; i < Steps; i++)
        {
            float time = i / (float)Steps;

            float read = SkyHour.TimeOfDay01(SkyModel.SunDirectionAt(time));

            Assert.True(read >= 0f && read < 1f, $"{read} is outside the day at {time}");
            float apart = MathF.Abs(read - time);
            float seconds = MathF.Min(apart, 1f - apart) * SecondsPerDay;
            Assert.True(seconds <= 1f, $"{time * 24f} h reads as {read * 24f} h, {seconds} s apart");
        }
    }

    [Theory]
    [InlineData(0f, 0f, 0f)]
    [InlineData(float.NaN, 0f, 0f)]
    [InlineData(0f, float.NaN, 0f)]
    [InlineData(0f, 0f, float.NaN)]
    [InlineData(float.PositiveInfinity, 0f, 0f)]
    [InlineData(float.PositiveInfinity, float.PositiveInfinity, 0f)]
    [InlineData(float.NegativeInfinity, float.PositiveInfinity, float.NegativeInfinity)]
    public void No_Direction_Is_Noon(float x, float y, float z)
    {
        Assert.Equal(0.5f, SkyHour.TimeOfDay01(new Vector3(x, y, z)));
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        Vector3 sun = SkyModel.SunDirectionAt(0.3125f);
        AllocationAssert.AtMost(0, () =>
        {
            for (int i = 0; i < 1000; i++)
            {
                s_sink = SkyHour.TimeOfDay01(sun);
            }
        });
    }
}
