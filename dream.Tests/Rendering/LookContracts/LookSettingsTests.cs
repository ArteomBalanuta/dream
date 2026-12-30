using Dream.Rendering.LookContracts;
using Dream.Tests.Utilities;
using Xunit;

namespace Dream.Tests.Rendering.LookContracts;

public sealed class LookSettingsTests
{
    [Fact]
    public void Look_Pass_Values_Are_Fixed()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(LookPass)));
        Assert.Equal(
            ["None=0", "AmbientLife=1", "WarMist=2", "Shadows=4", "Bloom=8", "EdgeSmoke=16"],
            Enum.GetValues<LookPass>().Select(pass => $"{pass}={(byte)pass}"));
    }

    [Fact]
    public void Full_Is_Everything_As_Designed()
    {
        AssertFull(LookSettings.Full);
    }

    [Fact]
    public void Current_Is_Full_On_A_Thread_That_Published_Nothing()
    {
        try
        {
            LookSettings.Publish(LookSettings.Create(0.5f, 0.25f, 0.75f, LookPass.Bloom, false));

            LookSettings seen = default;
            var other = new Thread(() => seen = LookSettings.Current);
            other.Start();
            other.Join();

            AssertFull(seen);
        }
        finally
        {
            LookSettings.Reset();
        }
    }

    [Fact]
    public void Publish_Holds_Until_Reset()
    {
        try
        {
            LookSettings published = LookSettings.Create(0.5f, 0.25f, 0.75f, LookPass.Bloom, false);
            LookSettings.Publish(published);

            Assert.Equal(published, LookSettings.Current);
            Assert.Equal(published, LookSettings.Current);

            LookSettings.Reset();

            AssertFull(LookSettings.Current);
        }
        finally
        {
            LookSettings.Reset();
        }
    }

    [Theory]
    [InlineData(0.5f, 0.25f, -0.5f, 0.5f, 0.25f, -0.5f)]
    [InlineData(0f, 0f, -1f, 0f, 0f, -1f)]
    [InlineData(1f, 1f, 1f, 1f, 1f, 1f)]
    [InlineData(-3f, -0.1f, -5f, 0f, 0f, -1f)]
    [InlineData(2f, 1.1f, 5f, 1f, 1f, 1f)]
    [InlineData(float.NaN, float.NaN, float.NaN, 1f, 1f, 0f)]
    [InlineData(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity, 1f, 1f, 0f)]
    [InlineData(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity, 1f, 1f, 0f)]
    public void Create_Replaces_And_Clamps_Bad_Values(
        float shake, float flashes, float brightness, float expectedShake, float expectedFlashes, float expectedBrightness)
    {
        LookSettings settings = LookSettings.Create(shake, flashes, brightness, (LookPass)0xE1, false);

        Assert.Equal(expectedShake, settings.Shake);
        Assert.Equal(expectedFlashes, settings.Flashes);
        Assert.Equal(expectedBrightness, settings.Brightness);
        Assert.Equal(LookPass.AmbientLife, settings.Off);
        Assert.False(settings.Still);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(float.NaN)]
    public void Still_Stops_The_Shake_Only(float shake)
    {
        LookSettings settings = LookSettings.Create(shake, 0.5f, 0.25f, LookPass.Shadows, true);

        Assert.Equal(0f, settings.Shake);
        Assert.Equal(0.5f, settings.Flashes);
        Assert.Equal(0.25f, settings.Brightness);
        Assert.Equal(LookPass.Shadows, settings.Off);
        Assert.True(settings.Still);
    }

    [Theory]
    [InlineData((LookPass)1)]
    [InlineData((LookPass)2)]
    [InlineData((LookPass)4)]
    [InlineData((LookPass)8)]
    [InlineData((LookPass)16)]
    public void IsOn_Follows_Off_For_Every_Pass(LookPass pass)
    {
        LookSettings off = LookSettings.Create(1f, 1f, 0f, pass, false);
        LookSettings others = LookSettings.Create(1f, 1f, 0f, (LookPass)31 & ~pass, false);

        Assert.False(off.IsOn(pass));
        Assert.True(others.IsOn(pass));
        Assert.True(LookSettings.Full.IsOn(pass));
    }

    [Fact]
    public void Members_Allocate_Nothing()
    {
        try
        {
            float sink = 0f;
            AllocationAssert.AtMost(0, () =>
            {
                LookSettings.Publish(LookSettings.Create(0.5f, 0.5f, 0.5f, LookPass.WarMist, false));
                LookSettings current = LookSettings.Current;
                sink += current.Shake + current.Flashes + current.Brightness + (float)current.Off;
                sink += current.Still || current.IsOn(LookPass.Bloom) ? 1f : 0f;
                LookSettings.Reset();
                sink += LookSettings.Current.Shake + LookSettings.Full.Flashes;
            });
            Assert.True(sink > 0f);
        }
        finally
        {
            LookSettings.Reset();
        }
    }

    private static void AssertFull(LookSettings settings)
    {
        Assert.Equal(1f, settings.Shake);
        Assert.Equal(1f, settings.Flashes);
        Assert.Equal(0f, settings.Brightness);
        Assert.Equal(LookPass.None, settings.Off);
        Assert.False(settings.Still);
    }
}
