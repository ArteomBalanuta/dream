using Dream.Client.CameraControl;
using Dream.Rendering.Ground;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

// One object under the camera: what it adds to the picture at each of the camera's sub-pixel places.
// Frames[k][y * Width + x] is how much the pixel differs from the same picture without any ground scatter.
internal sealed record Tracked(string Name, int Width, int Height, IReadOnlyList<float[]> Frames);

// Cut-outs (ground decals) and thin blades (grass tufts) of the real scene, drawn with 4 samples, while the camera moves
// by eighths of a pixel.
internal static class Shimmer
{
    private const int Places = 9;

    // Own bars, lenient. With 4 samples an edge that moves an eighth of a pixel changes a pixel's cover by a quarter or
    // a half, and by all of it where there is no smoothing. Measured at the base on the same grass tufts: without
    // smoothing (1 sample) 0.49 of the edge pixels jump, 0.37 to 0.70 by tuft; with 4 samples 0.14, at most 0.28. So
    // all objects together may have half the unsmoothed share, and no single one as much as the calmest unsmoothed.
    public const double JumpStep = 0.6;

    // A pixel is one of the edge when its cover ranges over more than this; less is the grain inside the object.
    public const float EdgeRange = 0.5f;
    public const double JumpShareBar = 0.25;
    public const double WorstJumpShareBar = 0.35;
    public const double SmallestCoverBar = 0.8;

    private static readonly Lazy<(IReadOnlyList<Tracked> CutOuts, IReadOnlyList<Tracked> Blades)> Shared = new(Take);

    public static IReadOnlyList<Tracked> CutOuts => Shared.Value.CutOuts;

    public static IReadOnlyList<Tracked> Blades => Shared.Value.Blades;

    // Of the pixels an object's edge passes over, the share that changes by more than JumpStep in one step; and the
    // smallest cover of the object over the places as a share of its largest.
    public static (double JumpShare, double SmallestCover, int Moving) Measure(Tracked tracked)
    {
        int moving = 0, jumping = 0;
        double[] total = new double[tracked.Frames.Count];
        for (int y = 0; y < tracked.Height; y++)
        {
            for (int x = 0; x < tracked.Width; x++)
            {
                float full = 0f;
                for (int dy = Math.Max(y - 1, 0); dy <= Math.Min(y + 1, tracked.Height - 1); dy++)
                {
                    for (int dx = Math.Max(x - 1, 0); dx <= Math.Min(x + 1, tracked.Width - 1); dx++)
                    {
                        foreach (float[] frame in tracked.Frames)
                        {
                            full = MathF.Max(full, frame[(dy * tracked.Width) + dx]);
                        }
                    }
                }

                // A difference this small cannot be seen.
                if (full < 0.015f)
                {
                    continue;
                }

                float low = 1f, high = 0f, step = 0f, before = 0f;
                for (int k = 0; k < tracked.Frames.Count; k++)
                {
                    float cover = tracked.Frames[k][(y * tracked.Width) + x] / full;
                    total[k] += cover;
                    low = MathF.Min(low, cover);
                    high = MathF.Max(high, cover);
                    step = k == 0 ? 0f : MathF.Max(step, MathF.Abs(cover - before));
                    before = cover;
                }

                if (high - low > EdgeRange)
                {
                    moving++;
                    jumping += step > JumpStep ? 1 : 0;
                }
            }
        }

        double largest = total.Max();
        return (moving == 0 ? 0 : (double)jumping / moving, largest == 0 ? 0 : total.Min() / largest, moving);
    }

    public static void AssertSmooth(string id, string what, IReadOnlyList<Tracked> objects)
    {
        Assert.True(objects.Count >= 3, $"{id}: looked for {what} to move the camera over, found {objects.Count}");
        var measured = objects.Select(o => (o.Name, Result: Measure(o))).ToList();
        int moving = measured.Sum(m => m.Result.Moving);
        Assert.True(moving >= 50, $"{id}: looked for edges of {what} that move, measured {moving} such pixels");
        double jumps = measured.Sum(m => m.Result.JumpShare * m.Result.Moving) / moving;
        double smallest = measured.Min(m => m.Result.SmallestCover);
        var worst = measured.Where(m => m.Result.Moving >= 50).DefaultIfEmpty(measured[0]).MaxBy(m => m.Result.JumpShare);
        Assert.True(jumps <= JumpShareBar && worst.Result.JumpShare <= WorstJumpShareBar && smallest >= SmallestCoverBar,
            $"{id}: looked for {what} whose cover changes smoothly (jumping pixels <= {JumpShareBar:0.00} and <= {WorstJumpShareBar:0.00} on each object, smallest cover >= {SmallestCoverBar:0.00} of the largest), measured jumping pixels {jumps:0.00} of {moving} and {worst.Result.JumpShare:0.00} on {worst.Name}, smallest cover {smallest:0.00}, over {objects.Count} objects");
    }

    // A slanted thin bar moving by eighths of a pixel, sampled n x n times a pixel.
    public static Tracked MadeUpBar(int samples, double thickness)
    {
        const int Side = 24;
        List<float[]> frames = [];
        for (int k = 0; k < Places; k++)
        {
            float[] frame = new float[Side * Side];
            for (int y = 0; y < Side; y++)
            {
                for (int x = 0; x < Side; x++)
                {
                    int inside = 0;
                    for (int sy = 0; sy < samples; sy++)
                    {
                        for (int sx = 0; sx < samples; sx++)
                        {
                            double px = x + ((sx + 0.5) / samples);
                            double py = y + ((sy + 0.5) / samples);
                            double across = px - 10.3 - (0.31 * py) - (k / 8d);
                            inside += across >= 0 && across < thickness ? 1 : 0;
                        }
                    }

                    frame[(y * Side) + x] = 0.2f * inside / (samples * samples);
                }
            }

            frames.Add(frame);
        }

        return new Tracked($"bar {thickness} x{samples}", Side, Side, frames);
    }

    private static (IReadOnlyList<Tracked>, IReadOnlyList<Tracked>) Take()
    {
        List<Tracked> cutOuts = [], blades = [];
        Stage.Run("R040", stage =>
        {
            stage.Late.Set(stage.Settings, "WarMistEnabled", false);
            stage.ShowHour(12f);
            stage.Dev("clear 200");
            cutOuts.AddRange(Track(stage, asset => asset.Layer == GroundLayer.Decal));
            blades.AddRange(Track(stage, asset => asset.Class == GroundAssetClass.Grass));
        }, samples: 4);
        return (cutOuts, blades);
    }

    private static List<Tracked> Track(Stage stage, Func<GroundAsset, bool> wanted)
    {
        GroundScatterRenderer scatter = stage.Render.Props.Scatter;
        IReadOnlyList<GroundAsset> assets = scatter.Index.Assets.Assets;
        List<GroundPlacement> found = [.. scatter.Index.Placements.Where(p => wanted(assets[p.Asset]))];
        Assert.True(found.Count > 0, $"{stage.Late.Id}: the ground scatter has nothing of the wanted kind");

        // Where most of them lie together, away from the map's edge.
        GroundPlacement middle = found
            .Where(p => p.Position.X is > 6f and < 40f && p.Position.Z is > 6f and < 40f)
            .OrderByDescending(p => found.Count(q => (q.Position.Xz - p.Position.Xz).Length < 5f))
            .First();
        Look.At(stage, middle.Position.X, middle.Position.Z);

        List<(GroundPlacement Placement, int X, int Y, int Width, int Height)> boxes = [];
        Vector2i size = stage.Render.ViewportSize;
        foreach (GroundPlacement p in found.OrderBy(p => (p.Position.Xz - stage.Player.Xz).Length))
        {
            GroundAsset asset = assets[p.Asset];
            float reach = asset.Radius * p.Scale;
            Vector2 low = new(float.MaxValue), high = new(float.MinValue);
            foreach (float dx in new[] { -reach, reach })
            {
                foreach (float dz in new[] { -reach, reach })
                {
                    foreach (float dy in new[] { 0f, (asset.Height * p.Scale) + 0.02f })
                    {
                        Vector2 pixel = stage.ToPixel(p.Position + new Vector3(dx, dy, dz));
                        low = Vector2.ComponentMin(low, pixel);
                        high = Vector2.ComponentMax(high, pixel);
                    }
                }
            }

            if (low.X > size.X * 0.1f && high.X < size.X * 0.9f && low.Y > size.Y * 0.1f && high.Y < size.Y * 0.8f
                && (p.Position.Xz - stage.Player.Xz).Length > reach + 0.8f && boxes.Count < 16)
            {
                boxes.Add((p, (int)low.X - 2, (int)low.Y - 2, (int)(high.X - low.X) + 5, (int)(high.Y - low.Y) + 5));
            }
        }

        TacticalCameraRig rig = stage.Late.Get<TacticalCameraRig>(stage.Scene, "_cameraRig");
        Vector3 focus = stage.Late.Get<Vector3>(stage.Late.Get<object>(stage.Scene, "_runtime"), "LastPlayerFocus");
        Vector3 across = Vector3.Normalize(rig.Pose.GroundRight + (rig.Pose.GroundForward * 0.6f));
        Vector3 probe = middle.Position;
        float metresPerPixel = 0.1f / (stage.ToPixel(probe + (across * 0.1f)) - stage.ToPixel(probe)).Length;
        Vector2 start = stage.ToPixel(probe);

        List<float[]>[] frames = [.. boxes.Select(_ => new List<float[]>())];
        for (int k = 0; k < Places; k++)
        {
            Vector3 offset = across * (metresPerPixel * k / 8f);
            rig.SnapTo(focus, null, null, offset.Xz, null);
            stage.Late.Set(scatter, "_enabled", true);
            stage.Step(2, 1e-6);
            Shot with = stage.WorldPicture();
            stage.Late.Set(scatter, "_enabled", false);
            stage.Step(1, 1e-6);
            Shot without = stage.WorldPicture();
            stage.Late.Set(scatter, "_enabled", true);
            for (int i = 0; i < boxes.Count; i++)
            {
                (_, int left, int top, int width, int height) = boxes[i];
                float[] frame = new float[width * height];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int px = Math.Clamp(left + x, 0, size.X - 1), py = Math.Clamp(top + y, 0, size.Y - 1);
                        frame[(y * width) + x] = MathF.Abs(Shot.Luma(with[px, py]) - Shot.Luma(without[px, py]));
                    }
                }

                frames[i].Add(frame);
            }
        }

        float moved = (stage.ToPixel(probe) - start).Length;
        Assert.True(moved is > 0.5f and < 2f, $"{stage.Late.Id}: the camera was to move by one pixel, it moved by {moved:0.00}");
        rig.SnapTo(focus, null, null, Vector2.Zero, null);
        return [.. boxes.Select((b, i) => new Tracked(assets[b.Placement.Asset].Id, b.Width, b.Height, frames[i]))];
    }
}
