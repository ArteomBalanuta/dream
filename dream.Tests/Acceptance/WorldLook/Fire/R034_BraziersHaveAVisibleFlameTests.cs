using OpenTK.Mathematics;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R034_BraziersHaveAVisibleFlameTests
{
    [WorldLookFact("R034")]
    public void Every_Brazier_Has_A_Flame_Above_Its_Bowl_At_Every_Hour()
    {
        Assert.True(Dark(FireMeasures.Example(12f, Vector3.Zero)).Count == 0, "R034: the measure accepts a flame at its resting point");
        Assert.True(Dark(FireMeasures.Example(12f, Vector3.UnitY * -0.9f)).Count > 0, "R034: the measure refuses a flame down at the foot");

        List<List<FireFrame>> braziers = FireRun.For("R034").Braziers;
        Assert.True(braziers.Count >= 2, $"R034: looked at {braziers.Count} braziers, needed 2");
        foreach (List<FireFrame> brazier in braziers)
        {
            List<float> dark = Dark(brazier);
            Assert.True(dark.Count == 0,
                $"R034: looked for a visible flame above the bowl of the brazier at {brazier[0].Rest} in every frame, found none "
                + $"at {dark.Count} of the hours: {string.Join(", ", dark)}");
        }
    }

    // The hours at which some frame has no flame. "Above its bowl": not lower than 0.3 m under the resting point, which is
    // the author's reading with room for a taller bowl, and not beside it.
    private static List<float> Dark(IReadOnlyList<FireFrame> frames) =>
    [
        .. frames.Where(f => !f.Sprites.Any(s => FireMeasures.IsFlame(s) && s.Visible
                && (s.Position.Xz - f.Rest.Xz).Length <= 0.3f && s.Position.Y - f.Rest.Y is >= -0.3f and <= 0.6f))
            .Select(f => f.Hour % 24f).Distinct(),
    ];
}
