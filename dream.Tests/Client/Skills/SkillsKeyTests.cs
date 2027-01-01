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

    [Theory]
    [InlineData(Keys.Comma, Keys.Period, "K")]
    [InlineData(Keys.K, Keys.Period, "L")]
    [InlineData(Keys.L, Keys.K, "O")]
    public void The_Name_For_The_Controls(Keys left, Keys right, string expected)
    {
        TacticalCameraSettings settings = TacticalCameraSettings.Default with
        {
            RotateLeftBinding = CameraBinding.Of(left),
            RotateRightBinding = CameraBinding.Of(right)
        };

        Assert.Equal(expected, SkillsKey.NameFor(new CameraBindingEditor(() => settings, _ => { })));
        Assert.Equal("Skills", SkillsKey.Effect);
    }

    [Fact]
    public void The_Name_For_Three_Bound_Keys_Is_J()
    {
        TacticalCameraSettings settings = TacticalCameraSettings.Default with
        {
            RotateLeftBinding = CameraBinding.Of(Keys.O),
            RotateRightBinding = CameraBinding.Of(Keys.L),
            RotateDragBinding = CameraBinding.Of(Keys.K)
        };

        Assert.Equal("J", SkillsKey.NameFor(new CameraBindingEditor(() => settings, _ => { })));
    }

    [Fact]
    public void A_Mouse_Button_Holds_No_Key()
    {
        Assert.Equal(Keys.K, SkillsKey.For(TacticalCameraSettings.Default));
    }
}
