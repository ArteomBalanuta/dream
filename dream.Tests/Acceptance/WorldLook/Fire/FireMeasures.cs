using Dream.Rendering.Effects;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

// One billboard of a frame.
internal readonly record struct Sprite(Vector3 Position, float HalfSize, int Frame, float Stretch, uint Color)
{
    public static Sprite Of(in FxInstance i) => new(i.Position, i.HalfSize, (int)i.Frame, i.Stretch, i.Color);

    public bool Flat => Stretch < 0f;

    private uint Brightest => Math.Max(Color & 255, Math.Max((Color >> 8) & 255, (Color >> 16) & 255));

    // Drawn at all, however faint: a halo by day is one.
    public bool Present => Brightest >= 8;

    // Plainly seen: a byte of 32 is an eighth of full.
    public bool Visible => Brightest >= 32;
}

// One frame around one holder: the resting point of its fire and every billboard of that frame.
internal sealed record FireFrame(float Hour, Vector3 Rest, Sprite[] Sprites);

// What a billboard is and how far it lies from the resting point. A new cell of a larger atlas (32 and up) may be a
// flame or a halo, which its size tells apart; the old cells keep their meaning.
internal static class FireMeasures
{
    // REQ-008: flame, halo and ember source stay within 0.1 m of the resting point. The rest is rounding.
    public const float Reach = 0.105f;

    private const int FirstNewCell = 32;

    // The author's reading: a halo is at least this large, the flames of the base are about 0.2 m half.
    private const float HaloHalfSize = 0.35f;

    private const float SmallestFlame = 0.08f;

    public static bool IsHalo(in Sprite s) =>
        !s.Flat && (s.Frame is (int)FxFrame.Halo or (int)FxFrame.HaloCore || (s.Frame >= FirstNewCell && s.HalfSize >= HaloHalfSize));

    public static bool IsFlame(in Sprite s) =>
        !s.Flat && s.HalfSize >= SmallestFlame
        && ((s.Frame >= (int)FxFrame.Flame0 && s.Frame < (int)FxFrame.Flame0 + 4) || s.Frame >= FirstNewCell);

    public static bool IsEmber(in Sprite s) => s.Frame >= (int)FxFrame.Ember0 && s.Frame < (int)FxFrame.Ember0 + 4;

    // REQ-007, R029: the fire's light "never goes from full to none or back". A steady fire flickers by a quarter either
    // way, which keeps the darkest moment above half of the brightest; the author's reading of "none" is below 0.3.
    private const float Gone = 0.3f;

    // The author's reading: at midnight a point the fire never brings above this has no fire light (unlit ground is 0.02).
    private const float Lit = 0.03f;

    public static bool IsLit(float[] brightness) => brightness.Max() >= Lit;

    public static bool Switches(float[] brightness) => IsLit(brightness) && brightness.Min() < brightness.Max() * Gone;

    // Close enough to the holder to be its own fire, also when it hangs too high.
    private static bool Belongs(Vector3 position, Vector3 rest) =>
        (position.Xz - rest.Xz).Length <= 0.8f && position.Y - rest.Y is > -0.6f and < 1.6f;

    // For each frame that has a sprite of the kind at this holder, the distance of the nearest one.
    public static List<(float Hour, float Distance)> Nearest(IEnumerable<FireFrame> frames, Func<Sprite, bool> kind)
    {
        List<(float, float)> found = [];
        foreach (FireFrame frame in frames)
        {
            float best = float.MaxValue;
            foreach (Sprite sprite in frame.Sprites)
            {
                if (kind(sprite) && sprite.Present && Belongs(sprite.Position, frame.Rest))
                {
                    best = Math.Min(best, (sprite.Position - frame.Rest).Length);
                }
            }

            if (best < float.MaxValue)
            {
                found.Add((frame.Hour, best));
            }
        }

        return found;
    }

    // Where new embers appear, measured from the resting point: an ember with none of its kind near it in the frame
    // before was born there. An ember rises a few centimetres in a frame at most. Frames are consecutive within a run of one
    // hour, so the first frame of each run only serves as the one before.
    public static List<Vector3> EmberBirths(IReadOnlyList<FireFrame> frames)
    {
        List<Vector3> births = [];
        for (int i = 1; i < frames.Count; i++)
        {
            if (frames[i - 1].Hour != frames[i].Hour)
            {
                continue;
            }

            foreach (Sprite ember in frames[i].Sprites.Where(s => IsEmber(s)))
            {
                if (Belongs(ember.Position, frames[i].Rest)
                    && !frames[i - 1].Sprites.Any(s => IsEmber(s) && (s.Position - ember.Position).Length < 0.06f))
                {
                    births.Add(ember.Position - frames[i].Rest);
                }
            }
        }

        return births;
    }

    // The source of the embers is the middle of where they appear, as each one starts a little to a side of it.
    public static float SourceDistance(IReadOnlyList<Vector3> births) =>
        births.Count == 0 ? float.NaN : (births.Aggregate(Vector3.Zero, (sum, b) => sum + b) / births.Count).Length;

    // A made-up run of one hour: a flame, a halo and a rising ember at `offset` from the resting point.
    public static List<FireFrame> Example(float hour, Vector3 offset)
    {
        Vector3 rest = new(3f, 2f, 3f);
        uint colour = FxInstance.PackColor(1f, 0.6f, 0.2f, 0f);
        List<FireFrame> frames = [];
        for (int i = 0; i < 40; i++)
        {
            List<Sprite> sprites =
            [
                new(rest + offset, 0.2f, (int)FxFrame.Flame0, 0f, colour),
                new(rest + offset, 0.7f, (int)FxFrame.HaloCore, 0f, colour),
            ];
            if (i % 10 != 0)
            {
                sprites.Add(new(rest + offset + (Vector3.UnitY * 0.017f * ((i % 10) - 1)), 0.03f, (int)FxFrame.Ember0, 0f, colour));
            }

            frames.Add(new FireFrame(hour, rest, [.. sprites]));
        }

        return frames;
    }
}
