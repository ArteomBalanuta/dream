using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Fades;

// How opaque an overlay is in a frame, read from the finished picture and the world behind it in the same frame, so it
// does not matter how a fade is drawn (vertex tint, a layer, a kept copy) and the world may move meanwhile.
internal static class FadeMeasure
{
    // REQ-010: opening and closing end within 0.5 s, which is 30 frames of 1/60 s after the frame of the cause.
    public const int Frames = 31;

    // Own reading, lenient: a value this far from both ends is "part opacity", one this near an end has arrived.
    private const float Part = 0.05f;

    // Own reading: what the measure may waver by while the world moves behind a half transparent piece.
    private const float Waver = 0.05f;

    // Null when the series is a fade; else what is wrong with it.
    public static string? Problem(IReadOnlyList<float> opacity, bool opening)
    {
        float[] rising = [.. opacity.Select(a => opening ? a : 1f - a)];
        string seen = $"opacity per frame: {string.Join(' ', opacity.Select(a => a.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))}";
        if (rising.Length < Frames)
        {
            return $"fewer than {Frames} frames were measured; {seen}";
        }

        if (!rising.Any(a => a > Part && a < 1f - Part))
        {
            return $"looked for a frame of part opacity and found none; {seen}";
        }

        for (int i = 1; i < rising.Length; i++)
        {
            if (rising[i] < rising[i - 1] - Waver)
            {
                return $"looked for a change in one direction, but frame {i} goes back; {seen}";
            }
        }

        return rising[Frames - 1] >= 1f - Part ? null : $"looked for the end within 0.5 s and it was not reached; {seen}";
    }

    // Made-up pictures: a dark plate at these opacities over a world that is brighter in every next frame. True when the
    // pixel measure reads each opacity back.
    public static bool ReadsMadeUpPictures(params float[] opacities)
    {
        const int Side = 10;
        Vector3 plate = new(0.1f, 0.05f, 0.05f);

        Take Made(float opacity, float ground)
        {
            Vector3[] world = [.. Enumerable.Repeat(new Vector3(ground), Side * Side)];
            return new Take([.. world.Select(w => Vector3.Lerp(w, plate, opacity))], world, Side, Side);
        }

        float[] read = Take.Opacity(
            Made(0f, 0.6f), Made(1f, 0.6f), [.. opacities.Select((a, i) => Made(a, 0.6f + (0.05f * i)))], new Box2(0f, 0f, 1f, 1f));
        return read.Length == opacities.Length && read.Zip(opacities).All(pair => Math.Abs(pair.First - pair.Second) < Waver);
    }

    // A made-up fade that the measure has to accept.
    public static float[] Ramp(bool opening) =>
        [.. Enumerable.Range(0, Frames).Select(i => Math.Min(1f, (i + 1) / 12f)).Select(a => opening ? a : 1f - a)];
}

// Every third pixel of the finished picture and of the world behind it.
internal sealed class Take
{
    private const int Step = 3;

    private readonly Vector3[] _shown;
    private readonly Vector3[] _world;
    private readonly int _columns;
    private readonly int _rows;

    public Take(Vector3[] shown, Vector3[] world, int columns, int rows) =>
        (_shown, _world, _columns, _rows) = (shown, world, columns, rows);

    public Take(Stage stage)
    {
        Shot shown = stage.Picture();
        Shot world = stage.WorldPicture();
        _columns = shown.Width / Step;
        _rows = shown.Height / Step;
        _shown = new Vector3[_columns * _rows];
        _world = new Vector3[_columns * _rows];
        for (int y = 0; y < _rows; y++)
        {
            for (int x = 0; x < _columns; x++)
            {
                _shown[(y * _columns) + x] = shown[x * Step, y * Step];
                _world[(y * _columns) + x] = Vector3.Clamp(world[x * Step, y * Step], Vector3.Zero, Vector3.One);
            }
        }
    }

    // The opacity of what `full` shows and `none` does not, in each of the frames: 0 as in `none`, 1 as in `full`. Only
    // pixels inside `area` (fractions of the picture) count, where the overlay stands out from the world by a quarter.
    public static float[] Opacity(Take none, Take full, IReadOnlyList<Take> frames, Box2 area)
    {
        List<int> mask = [];
        for (int i = 0; i < full._shown.Length; i++)
        {
            Vector2 at = new((i % full._columns) / (float)full._columns, (i / full._columns) / (float)full._rows);
            if (area.ContainsInclusive(at)
                && (full._shown[i] - full._world[i]).Length > 0.25f
                && (full._shown[i] - none._shown[i]).Length > 0.15f)
            {
                mask.Add(i);
            }
        }

        // Fewer pixels than a short word cannot be told from noise.
        if (mask.Count < 40)
        {
            return [];
        }

        float zero = Share(none);
        return [.. frames.Select(frame => Math.Clamp((Share(frame) - zero) / (1f - zero), -1f, 2f))];

        float Share(Take take)
        {
            float along = 0f;
            float length = 0f;
            foreach (int i in mask)
            {
                Vector3 overlay = full._shown[i] - take._world[i];
                along += Vector3.Dot(take._shown[i] - take._world[i], overlay);
                length += overlay.LengthSquared;
            }

            return along / length;
        }
    }
}
