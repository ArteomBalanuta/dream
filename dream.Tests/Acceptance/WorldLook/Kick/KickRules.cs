using System.Globalization;
using Dream.Rendering.LookContracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Kick;

// One frame after a cause: how far the finished picture lies from the world as drawn (pixels) and the shift the scene
// holds (fractions of the height).
internal readonly record struct Moved(Vector2 Picture, Vector2 Kick);

// What "moves the picture slightly and briefly" and "does not move" ask of the frames after a cause, one a sixtieth of a
// second. Each rule gives null when it holds, else what was measured.
internal static class KickRules
{
    public const int Frames = 100;
    public const int Height = 640;

    // The author's own reading, lenient: under half a pixel nobody sees a movement.
    private const float SeenPixels = 0.5f;

    // The author's own reading of "at rest": the measure's own noise, a quarter of a pixel.
    private const float RestPixels = 0.25f;

    // The requirements (REQ-008, R063-R065): at rest within half a second.
    private const int BriefFrames = 30;

    // The author's own reading, lenient: a skill may wind up, so the movement may begin up to a second after its cause.
    private const int LatestStart = 60;

    // The specification's "slightly", as the contract ScreenKick.MaxShift states it, plus the measure's noise.
    private const float LargestPixels = (ScreenKick.MaxShift * Height) + SeenPixels;

    public static string? BriefMovement(IReadOnlyList<Moved> frames)
    {
        float largest = frames.Max(f => f.Picture.Length);
        float largestKick = frames.Max(f => f.Kick.Length);
        int start = Start(frames);
        if (start < 0 || start > LatestStart)
        {
            return Say($"no movement of {SeenPixels} px or more began within {LatestStart} frames; the largest was {largest:0.00} px, the largest ScreenKick.Shift {largestKick:0.00000}");
        }

        if (largestKick <= 0f)
        {
            return Say($"the picture moved {largest:0.00} px, but ScreenKick.Shift stayed zero");
        }

        if (largest > LargestPixels || largestKick > ScreenKick.MaxShift + 1e-6f)
        {
            return Say($"the movement reached {largest:0.00} px and ScreenKick.Shift {largestKick:0.00000}; the limit is {LargestPixels:0.00} px and {ScreenKick.MaxShift}");
        }

        for (int i = start + BriefFrames; i < frames.Count; i++)
        {
            if (frames[i].Picture.Length > RestPixels || frames[i].Kick.Length * Height > RestPixels)
            {
                return Say($"the movement began in frame {start} and in frame {i} the picture still lay {frames[i].Picture.Length:0.00} px off (ScreenKick.Shift {frames[i].Kick.Length:0.00000}); it must rest after {BriefFrames} frames");
            }
        }

        return null;
    }

    public static string? NoMovement(IReadOnlyList<Moved> frames)
    {
        for (int i = 0; i < frames.Count; i++)
        {
            if (frames[i].Kick != Vector2.Zero || frames[i].Picture.Length > RestPixels)
            {
                return Say($"in frame {i} the picture lay {frames[i].Picture.Length:0.00} px off and ScreenKick.Shift was {frames[i].Kick.Length:0.00000}; both must be zero");
            }
        }

        return null;
    }

    // Whether the picture moved at all, which the rules about what a movement must not disturb ask first.
    public static string? SomeMovement(IReadOnlyList<Moved> frames)
    {
        float largest = frames.Max(f => f.Picture.Length);
        return Start(frames) >= 0 ? null : Say($"the largest movement of the picture was {largest:0.00} px, under {SeenPixels} px");
    }

    private static int Start(IReadOnlyList<Moved> frames)
    {
        for (int i = 0; i < frames.Count; i++)
        {
            if (frames[i].Picture.Length >= SeenPixels)
            {
                return i;
            }
        }

        return -1;
    }

    private static string Say(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    // Made-up frames: a shake of the given size in pixels that begins in frame 2, swings and dies over the given frames.
    public static Moved[] Shake(float pixels, int lasting)
    {
        Moved[] frames = new Moved[Frames];
        for (int i = 0; i < lasting; i++)
        {
            float size = pixels * (1f - ((float)i / lasting)) * (i % 2 == 0 ? 1f : -1f);
            frames[i + 2] = new Moved(new Vector2(size, 0f), new Vector2(Math.Min(Math.Abs(size) / Height, ScreenKick.MaxShift), 0f));
        }

        return frames;
    }

    public static void CheckBriefMovement(string id)
    {
        Assert.True(BriefMovement(Shake(3f, 18)) == null, $"{id}: the measure must accept a short, small shake: {BriefMovement(Shake(3f, 18))}");
        Assert.True(BriefMovement(Shake(0f, 18)) != null, $"{id}: the measure must refuse a picture at rest");
        Assert.True(BriefMovement(Shake(9f, 18)) != null, $"{id}: the measure must refuse a movement past the limit");
        Assert.True(BriefMovement(Shake(3f, 80)) != null, $"{id}: the measure must refuse a movement that lasts");
    }
}
