using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R038_FinalPictureHasGentleGradingTests
{
    // Bars: the requirements' table, "monotonically and by at most a tenth per channel". "Changes" is this test's
    // reading, lenient: somewhere by at least 0.01 (2.5 of 255) on the grey ramp, and somewhere on the colours.
    private const float Visible = 0.01f;
    private const float Gentle = 0.1f + (1f / 255f);
    private const float Step = 1f / 255f;

    [WorldLookFact("R038")]
    public void The_Last_Step_Grades_A_Grey_Ramp_And_A_Colour_Chart_Gently()
    {
        Assert.True(Fault((row, step) => Chart.Value(row, step) * 1.05f) == null, "R038: the measure refuses a gentle grade");
        Assert.False(Fault(Chart.Value) == null, "R038: the measure accepts a picture left as it was");
        Assert.False(Fault((row, step) => Chart.Value(row, step) * 1.3f) == null, "R038: the measure accepts a strong grade");
        Assert.False(Fault((row, step) => Chart.Value(row, step) + new Vector3(step % 2 == 0 ? 0.05f : -0.02f)) == null,
            "R038: the measure accepts a ramp that goes up and down");

        MistLooks.LastStep last = MistLooks.Finish("R038");
        string? fault = Fault((row, step) => Chart.Read(last.ChartDrawn, row, step));
        Assert.True(fault == null, $"R038: looked for a gentle grade in the last step; {fault}");
    }

    // What keeps the drawn chart from being a gentle grade of the input, or null.
    private static string? Fault(Func<int, int, Vector3> drawn)
    {
        float grey = 0f, colour = 0f, most = 0f;
        for (int row = 0; row < Chart.Rows; row++)
        {
            for (int step = 0; step < Chart.Steps; step++)
            {
                Vector3 change = drawn(row, step) - Chart.Value(row, step);
                float largest = MathF.Max(MathF.Abs(change.X), MathF.Max(MathF.Abs(change.Y), MathF.Abs(change.Z)));
                (grey, colour) = row == 0 ? (MathF.Max(grey, largest), colour) : (grey, MathF.Max(colour, largest));
                most = MathF.Max(most, largest);
                if (step == 0)
                {
                    continue;
                }

                Vector3 rise = drawn(row, step) - drawn(row, step - 1);
                if (MathF.Min(rise.X, MathF.Min(rise.Y, rise.Z)) < -Step)
                {
                    return $"measured a fall from step {step - 1} to {step} of row {row}";
                }
            }
        }

        return most > Gentle ? $"measured a change of {most:0.000}, more than a tenth"
            : grey < Visible || colour < Visible ? $"measured a largest change of {grey:0.000} on grey and {colour:0.000} on colours"
            : null;
    }
}
