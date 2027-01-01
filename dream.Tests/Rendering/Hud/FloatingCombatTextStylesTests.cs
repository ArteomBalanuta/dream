using Xunit;
using Dream.Rendering.Hud;
using Dream.Simulation.Combat;

namespace Dream.Tests.Rendering.Hud;


public class FloatingCombatTextStylesTests
{
    [Fact]
    public void Resolve_RegularDamage_Uses_Larger_Than_Default_Scale()
    {
        FloatingCombatTextStyle style = FloatingCombatTextStyles.Resolve(FloatingCombatTextKind.Regular);

        Assert.True(style.ScaleMultiplier > 1f);
    }

    [Fact]
    public void Resolve_CriticalDamage_Uses_Red_High_Priority_Style()
    {
        FloatingCombatTextStyle style = FloatingCombatTextStyles.Resolve(FloatingCombatTextKind.Critical);

        Assert.Equal(1.0f, style.Color.X, 3);
        Assert.Equal(0.15f, style.Color.Y, 3);
        Assert.Equal(0.15f, style.Color.Z, 3);
        Assert.Equal(0, style.LayerPriority);
    }

    [Fact]
    public void Resolve_Heal_IsGreen_AtTheRegularSize()
    {
        FloatingCombatTextStyle style = FloatingCombatTextStyles.Resolve(FloatingCombatTextKind.Heal);

        Assert.True(style.Color.Y > style.Color.X + 0.4f && style.Color.Y > style.Color.Z + 0.4f);
        Assert.Equal(1f, style.Color.W, 3);
        Assert.Equal(FloatingCombatTextStyles.Resolve(FloatingCombatTextKind.Regular).ScaleMultiplier, style.ScaleMultiplier);
    }

    [Fact]
    public void Resolve_Miss_IsLightGrey_AtTheRegularSize()
    {
        FloatingCombatTextStyle style = FloatingCombatTextStyles.Resolve(FloatingCombatTextKind.Miss);

        Assert.Equal(style.Color.X, style.Color.Y, 3);
        Assert.Equal(style.Color.Y, style.Color.Z, 3);
        Assert.InRange(style.Color.X, 0.6f, 0.95f);
        Assert.Equal(1f, style.Color.W, 3);
        Assert.Equal(FloatingCombatTextStyles.Resolve(FloatingCombatTextKind.Regular).ScaleMultiplier, style.ScaleMultiplier);
    }
}
