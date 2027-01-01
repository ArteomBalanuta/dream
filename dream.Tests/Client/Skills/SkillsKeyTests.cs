using Dream.Client.CameraControl;
using Dream.Client.Skills;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Client.Skills;

public class SkillsKeyTests
{
    [Theory]
    [InlineData(Keys.Comma, Keys.Period, Keys.Semicolon, Keys.K)]
    [InlineData(Keys.K, Keys.Period, Keys.Semicolon, Keys.L)]
    [InlineData(Keys.L, Keys.K, Keys.Semicolon, Keys.O)]
    [InlineData(Keys.O, Keys.L, Keys.K, Keys.J)]
    [InlineData(Keys.L, Keys.O, Keys.J, Keys.K)]
    public void The_First_Free_Key(Keys left, Keys right, Keys drag, Keys expected)
    {
        TacticalCameraSettings settings = TacticalCameraSettings.Default with
        {
            RotateLeftBinding = CameraBinding.Of(left),
            RotateRightBinding = CameraBinding.Of(right),
            RotateDragBinding = CameraBinding.Of(drag)
        };

        Assert.Equal(expected, SkillsKey.For(settings));
    }

    [Fact]
    public void A_Mouse_Button_Holds_No_Key()
    {
        Assert.Equal(Keys.K, SkillsKey.For(TacticalCameraSettings.Default));
    }
}
