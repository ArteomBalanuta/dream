using OpenTK.Mathematics;
using Xunit;
using Dream.Rendering.Hud;
using Dream.Simulation.Combat;
using Dream.Simulation.Runtime;

namespace Dream.Tests.Rendering.Hud;


public class FloatingCombatTextMotionTests
{
    [Fact]
    public void EvaluateScale_StartsSmall_Peaks_Then_Settles()
    {
        float start = FloatingCombatTextMotion.EvaluateScale(0f, 1f);
        float peak = FloatingCombatTextMotion.EvaluateScale(0.075f, 1f);
        float settled = FloatingCombatTextMotion.EvaluateScale(0.15f, 1f);

        Assert.Equal(0.2f, start, 3);
        Assert.True(peak > 1f);
        Assert.Equal(1f, settled, 3);
    }

    [Fact]
    public void EvaluateVerticalOffset_Uses_EaseOut_Progression()
    {
        float start = FloatingCombatTextMotion.EvaluateVerticalOffset(0f);
        float middle = FloatingCombatTextMotion.EvaluateVerticalOffset(0.30f);
        float end = FloatingCombatTextMotion.EvaluateVerticalOffset(0.60f);

        Assert.Equal(0f, start, 3);
        Assert.True(middle > 0.5f);
        Assert.Equal(1f, end, 3);
    }

    [Fact]
    public void EvaluateAlpha_Remains_Opaque_Before_Fade_Then_Reaches_Zero()
    {
        Assert.Equal(1f, FloatingCombatTextMotion.EvaluateAlpha(0.59f), 3);
        Assert.True(FloatingCombatTextMotion.EvaluateAlpha(0.80f) < 1f);
        Assert.Equal(0f, FloatingCombatTextMotion.EvaluateAlpha(1.0f), 3);
    }

    [Fact]
    public void EvaluateDepthOffset_Bursts_Forward_Then_Settles_Back()
    {
        float start = FloatingCombatTextMotion.EvaluateDepthOffset(0f);
        float middle = FloatingCombatTextMotion.EvaluateDepthOffset(0.05f);
        float end = FloatingCombatTextMotion.EvaluateDepthOffset(FloatingCombatTextMotion.BurstDuration);

        Assert.Equal(0f, start, 3);
        Assert.True(middle > 0f);
        Assert.Equal(0f, end, 3);
    }

    [Fact]
    public void ResolveLifetimeSeconds_Extends_Real_Time_For_Slower_Motion()
    {
        float resolved = FloatingCombatTextMotion.ResolveLifetimeSeconds(0.5f);

        Assert.Equal(2f, resolved, 3);
    }
}

public class FloatingCombatTextSystemTests
{
    // The ImGui fallback draws the state's text with its scale, style colour and alpha.
    [Fact]
    public void HealsAndMisses_CarryTextSizeColourAndAlpha()
    {
        FloatingCombatTextSystem system = new();
        CombatFeedbackSystem feedback = new(new SceneEventHub(), system);
        feedback.ShowHeal(1, Vector3.Zero, 10);
        feedback.ShowMiss(2, Vector3.Zero);
        system.Update(0.2f);

        List<FloatingCombatTextRenderState> states = new();
        system.CollectRenderStates(states);

        Assert.Equal(["+10", "Miss"], states.Select(state => state.Text).Order());
        Assert.All(states, state =>
        {
            Assert.True(state.Scale >= 1f);
            Assert.True(state.Style.Color.W > 0f);
            Assert.True(state.Alpha > 0f);
        });
    }

    [Fact]
    public void Spawn_Respects_Maximum_Active_Count_Per_Target()
    {
        FloatingCombatTextSystem system = new();

        for (int i = 0; i < FloatingCombatTextSystem.MaxActivePerTarget + 2; i++)
        {
            system.Spawn(7, new Vector3(1f, 2f, 3f), 100 + i, FloatingCombatTextKind.Regular);
        }

        List<FloatingCombatTextRenderState> states = new();
        system.CollectRenderStates(states);

        Assert.Equal(FloatingCombatTextSystem.MaxActivePerTarget, states.Count);
    }

    [Fact]
    public void Update_Expires_Entries_After_Resolved_Lifetime()
    {
        FloatingCombatTextSystem system = new();
        system.Spawn(1, Vector3.Zero, 123, FloatingCombatTextKind.Regular);
        FloatingCombatTextTuning tuning = new(
            SizeMultiplier: FloatingCombatTextTuning.Default.SizeMultiplier,
            MotionSpeedMultiplier: 0.5f,
            CriticalDepthMultiplier: FloatingCombatTextTuning.Default.CriticalDepthMultiplier);

        system.Update(FloatingCombatTextMotion.ResolveLifetimeSeconds(tuning.MotionSpeedMultiplier) + 0.01f, tuning);

        List<FloatingCombatTextRenderState> states = new();
        system.CollectRenderStates(states, tuning);

        Assert.Empty(states);
    }
}
