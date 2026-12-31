using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Places;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R036_ThingsHaveASoftShadeAtTheGroundTests
{
    private const string Id = "R036";

    [WorldLookFact(Id)]
    public void APropHasASoftShadeThatIsDarkestTowardsItsMiddle()
    {
        CheckMeasure();
        NoonScene.Data data = NoonScene.Get();
        Assert.True(data.StageError == null, $"{Id}: the stage could not be used: {data.StageError}");
        Assert.True(data.ShadeError == null, $"{Id}: no prop could be looked at: {data.ShadeError}");
        Assert.True(data.Shades.Count > 0, $"{Id}: no prop was looked at");
        List<string> wanting = [];
        foreach (NoonScene.Shade shade in data.Shades)
        {
            if (Fault(shade.Rings) is { } fault)
            {
                string rings = string.Join(", ", shade.Rings.Select((r, i) => FormattableString.Invariant(
                    $"{NoonScene.RingOffsets[i]:0.00} m {r.Average():0.000}")));
                wanting.Add($"{shade.Prop}: {fault} (darkening by distance from its outline: {rings})");
            }
        }

        Assert.True(wanting.Count == 0,
            $"{Id}: looked for a soft shade on the ground around each prop at noon, without cast shadows; measured {string.Join("; ", wanting)}");
    }

    // Rings of samples outward from the outline of a thing; each sample is the share of light the thing takes. The
    // middle lies under the thing and cannot be seen, so "darkest in the middle" is read as never darker further out.
    // The numbers are the author's own lenient reading: at least 5 % darker beside the thing, fading to less than half
    // of that 1 m out, no single step of more than 60 %, and even around (a dotted disc is not a soft shade).
    private static string? Fault(float[][] rings)
    {
        float[] mean = [.. rings.Select(r => r.Average())];
        float near = (mean[0] + mean[1]) / 2f;
        if (near < 0.05f)
        {
            return "no shade beside it";
        }

        for (int i = 1; i < mean.Length; i++)
        {
            if (mean[i] > mean[i - 1] + 0.03f)
            {
                return "it grows darker outwards";
            }

            if (mean[i - 1] - mean[i] > 0.6f * near)
            {
                return "its edge is hard";
            }
        }

        if (mean[^1] > 0.5f * near)
        {
            return "it does not fade out";
        }

        float[] first = rings[0];
        return first.Count(s => s < 0.3f * mean[0]) > first.Length / 4 ? "it is patchy" : null;
    }

    private static void CheckMeasure()
    {
        static float[][] Rings(Func<int, int, float> darkening) =>
            [.. Enumerable.Range(0, NoonScene.RingOffsets.Length).Select(r => Enumerable.Range(0, 20).Select(a => darkening(r, a)).ToArray())];

        float[] soft = [0.3f, 0.26f, 0.21f, 0.16f, 0.1f, 0.05f, 0.02f, 0f, 0f];
        Assert.True(Fault(Rings((r, _) => soft[r])) == null, $"{Id}: the measure refuses a soft shade");
        Assert.True(Fault(Rings((_, _) => 0f)) != null, $"{Id}: the measure accepts bare ground");
        Assert.True(Fault(Rings((r, _) => r < 3 ? 0.4f : 0f)) != null, $"{Id}: the measure accepts a disc with a hard edge");
        Assert.True(Fault(Rings((r, a) => a % 2 == 0 ? soft[r] * 2f : 0f)) != null, $"{Id}: the measure accepts a dotted disc");
    }
}
