using Dream.Configuration;
using Dream.Rendering.Core;
using Dream.Rendering.LookContracts;
using Dream.Rendering.Post;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Cost;

// The GPU time of the scene at the two window sizes of R125 and R126, from one stage. It reads the scene's own timer and
// sums the sections Actors (which holds sky, edge smoke and war mist), Effects and Post: more than the full-screen
// passes alone, and less than a frame with twenty enemies, as the sections of the world and the shadows are left out.
internal static class FrameCost
{
    // 144 frames a second (R125, R126).
    public const double BudgetMilliseconds = 1000d / 144d;

    public const int FewestSamples = 30;

    private const int Warmup = 60;
    private const int Frames = 90;

    internal sealed record AtSize(int Width, int Height, IReadOnlyList<double> Samples);

    internal sealed record Both(AtSize? Default, AtSize? Large, string? Error);

    private static readonly Lazy<Both> Scene = new(Measure);

    public static Both InTheScene => Scene.Value;

    // Null when the measurement meets the requirement, else what was wrong with it.
    public static string? Fault(IReadOnlyList<LookPass> missing, IReadOnlyList<double> samples)
    {
        string time = samples.Count < FewestSamples
            ? $"the GPU timer gave {samples.Count} results, fewer than {FewestSamples}"
            : $"the median GPU time of Actors+Effects+Post is {Median(samples):0.00} ms over {samples.Count} frames";
        if (missing.Count > 0)
        {
            return $"LookPassSupport does not yet have {string.Join(", ", missing)}; {time}";
        }

        return samples.Count < FewestSamples || !(Median(samples) < BudgetMilliseconds) ? time : null;
    }

    // The one test of R125 and R126 apart from the size.
    public static void Check(string id, int width, int height, AtSize? measured, string? error)
    {
        string looked = $"{id}: looked for every pass of this work on and under {BudgetMilliseconds:0.00} ms at {width}x{height}";
        Assert.True(measured != null, $"{looked}; the scene could not be measured: {error}");
        Assert.True(
            measured!.Width == width && measured.Height == height,
            $"{looked}; the scene was drawn at {measured.Width}x{measured.Height}");
        string? fault = Fault(PassSwitches.Unsupported(Late.Find("LookPassSupport")), measured.Samples);
        Assert.True(fault == null, $"{looked}; {fault}");
    }

    private static double Median(IReadOnlyList<double> samples)
    {
        double[] sorted = [.. samples.Order()];
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2d;
    }

    private static Both Measure()
    {
        AtSize? first = null;
        AtSize? second = null;
        try
        {
            // The game's own sample count, as it ships.
            Stage.Run(
                "R125",
                stage =>
                {
                    stage.Dev("clear");
                    stage.ShowHour(12f);
                    first = Sample(stage);
                    stage.Resize(2560, 1440);
                    second = Sample(stage);
                },
                1440,
                1024,
                MsaaSettings.Default);
            return new Both(first, second, null);
        }
        catch (Exception exception)
        {
            return new Both(first, second, exception.Message);
        }
    }

    private static AtSize Sample(Stage stage)
    {
        stage.Step(Warmup);
        GpuFrameTimer timer = stage.Late.Get<GpuFrameTimer>(stage.Scene, "_gpuTimer");
        List<double> samples = [];
        long seen = timer.Latest.FrameNumber;
        for (int frame = 0; frame < Frames; frame++)
        {
            stage.Step();
            GpuFrameTimings latest = timer.Latest;
            if (latest.FrameNumber > seen)
            {
                seen = latest.FrameNumber;
                samples.Add(latest.ActorsMilliseconds + latest.EffectsMilliseconds + latest.PostMilliseconds);
            }
        }

        SceneTarget target = stage.Late.Get<SceneTarget>(stage.Scene, "_sceneTarget");
        return new AtSize(target.Width, target.Height, samples);
    }
}
