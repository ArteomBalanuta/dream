using Dream.Rendering.Effects;
using Dream.Rendering.SkillEffects;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.SkillEffects;

public class HeldQuadsTests
{
    private static FxInstance Quad(float half = 0.5f, float stretch = 0f) => new()
    {
        HalfSize = half,
        Color = FxInstance.PackColor(1f, 0.8f, 0.4f, 0.2f),
        Stretch = stretch
    };

    [Fact]
    public void Refuses_What_Does_Not_Fit()
    {
        HeldQuads held = new();
        FxInstance[] quads = new FxInstance[600];

        // Before a Begin nothing is taken.
        Assert.False(held.TryAdd(Quad()));

        held.Begin(quads, 3);
        Assert.Equal((0, 0f, 3), (held.Count, held.Area, held.End));
        Assert.True(held.TryAdd(Quad(stretch: 3f)));
        Assert.Equal((1, 3f, 4), (held.Count, held.Area, held.End));
        Assert.True(held.TryAdd(Quad(stretch: FxInstance.GroundAligned)));
        Assert.Equal((2, 4f), (held.Count, held.Area));

        FxInstance broken = Quad();
        broken.Position.Y = float.NaN;
        Assert.False(held.TryAdd(broken));
        broken = Quad(half: float.PositiveInfinity);
        Assert.False(held.TryAdd(broken));
        broken = Quad();
        broken.Rotation = float.NaN;
        Assert.False(held.TryAdd(broken));
        broken = Quad();
        broken.Frame = float.PositiveInfinity;
        Assert.False(held.TryAdd(broken));
        broken = Quad();
        broken.DepthBias = float.NaN;
        Assert.False(held.TryAdd(broken));
        Assert.False(held.TryAdd(Quad(stretch: float.NaN)));
        Assert.Equal((2, 4f, 5), (held.Count, held.Area, held.End));

        // Strength scales all four channels, and 0 writes nothing.
        held.Strength = 0.5f;
        Assert.True(held.TryAdd(Quad()));
        Assert.Equal(FxInstance.PackColor(0.5f, 0.4f, 0.2f, 0.1f), quads[5].Color);
        held.Strength = 0f;
        Assert.False(held.TryAdd(Quad()));
        Assert.Equal(3, held.Count);
        held.Strength = 1f;

        // The 701st square metre.
        held.Begin(quads, 0);
        Assert.True(held.TryAdd(Quad(half: 13f)));      // 676
        Assert.False(held.TryAdd(Quad(half: 2.5f)));    // 25 more
        Assert.True(held.TryAdd(Quad(half: 2f)));       // 16 more
        Assert.Equal((2, 692f), (held.Count, held.Area));

        // The 513th quad.
        held.Begin(quads, 0);
        for (int i = 0; i < SkillFxDirector.HeldBudget; i++)
        {
            Assert.True(held.TryAdd(Quad(half: 0.1f)));
        }

        Assert.False(held.TryAdd(Quad(half: 0.1f)));
        Assert.Equal((512, 512), (held.Count, held.End));

        // A full array, and a start outside it.
        held.Begin(new FxInstance[4], 3);
        Assert.True(held.TryAdd(Quad()));
        Assert.False(held.TryAdd(Quad()));
        Assert.Equal(4, held.End);
        held.Begin(new FxInstance[4], 9);
        Assert.False(held.TryAdd(Quad()));
        Assert.Equal(9, held.End);
    }
}
