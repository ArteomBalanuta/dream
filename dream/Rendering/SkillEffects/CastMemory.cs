using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects;

// The ground probes left in this frame, shared by all casts.
internal sealed class ProbeBudget
{
    public const int PerFrame = 24;

    public int Left { get; set; } = PerFrame;
}

// What a cast remembers from frame to frame, in fixed arrays.
internal sealed class CastMemory(ISkillFxWorld world, ProbeBudget budget)
{
    public const int Heights = 24, Places = 8;

    private const int Lines = 8;
    private const int RingPoints = 8;
    private const float HighestStep = 0.35f;
    private const float SecondsBetweenPlaces = 2f / 64f;

    private enum Probe : byte { Unasked, Found, Nothing }

    private readonly Probe[] _probes = new Probe[Heights];
    private readonly float[] _heights = new float[Heights];
    private readonly Vector3[] _places = new Vector3[Places];
    private readonly float[] _lines = new float[Lines];
    private int _measured;          // a bit a line
    private int _newest;
    private float _recordedAt;

    public int PlaceCount { get; private set; }

    // The top of the ground at a place of this cast. Asked of the world once; false also while it waits its turn.
    public bool TryHeight(int place, Vector3 near, out float y)
    {
        y = 0f;
        if ((uint)place >= Heights)
        {
            return false;
        }

        if (_probes[place] == Probe.Unasked)
        {
            if (budget.Left <= 0 || !float.IsFinite(near.X) || !float.IsFinite(near.Y) || !float.IsFinite(near.Z))
            {
                return false;
            }

            budget.Left--;
            bool found = world.TryGround(near, out float ground) && float.IsFinite(ground);
            _probes[place] = found ? Probe.Found : Probe.Nothing;
            _heights[place] = found ? ground : 0f;
        }

        y = _heights[place];
        return _probes[place] == Probe.Found;
    }

    // The height of a flat ring: the highest ground among its middle and 8 points on its edge, counting only
    // points up to a step above the middle. Takes the places 0 to 8, and answers once all of them are probed.
    public bool TryRingHeight(Vector3 centre, float radius, out float y)
    {
        bool hasMiddle = TryHeight(0, centre, out float middle);
        bool waiting = _probes[0] == Probe.Unasked;
        y = middle;
        for (int i = 0; i < RingPoints; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.Tau / RingPoints);
            bool found = TryHeight(i + 1, centre + new Vector3(cos * radius, 0f, sin * radius), out float edge);
            waiting |= _probes[i + 1] == Probe.Unasked;
            if (found && edge <= middle + HighestStep)
            {
                y = MathF.Max(y, edge);
            }
        }

        return hasMiddle && !waiting;
    }

    // Body centres, newest first, one every 2 ticks. Past the last one: the oldest.
    public Vector3 PlaceBefore(int index) =>
        PlaceCount == 0
            ? default
            : _places[(_newest - Math.Clamp(index, 0, PlaceCount - 1) + Places) % Places];

    // Keeps where the body is at this age, when 2 ticks have passed since the last one kept.
    public void Record(Vector3 body, float ageSeconds)
    {
        if (PlaceCount > 0 && ageSeconds - _recordedAt < SecondsBetweenPlaces)
        {
            return;
        }

        _newest = PlaceCount == 0 ? 0 : (_newest + 1) % Places;
        _places[_newest] = body;
        _recordedAt = ageSeconds;
        PlaceCount = Math.Min(PlaceCount + 1, Places);
    }

    // How far the line 0..7 is free. Measured once.
    public float FreeLength(int line, Vector3 from, Vector3 direction, float range)
    {
        if ((uint)line >= Lines || !float.IsFinite(range))
        {
            return 0f;
        }

        if ((_measured & (1 << line)) == 0)
        {
            float free = world.FreeLength(from, direction, range);
            _lines[line] = float.IsFinite(free) ? Math.Clamp(free, 0f, MathF.Max(range, 0f)) : 0f;
            _measured |= 1 << line;
        }

        return _lines[line];
    }

    public void Reset()
    {
        Array.Clear(_probes);
        _measured = 0;
        PlaceCount = 0;
        _newest = 0;
    }
}
