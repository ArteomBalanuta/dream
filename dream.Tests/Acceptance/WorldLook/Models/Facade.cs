using System.Numerics;

namespace Dream.Tests.Acceptance.WorldLook.Models;

// A patch of a facade whose depth differs from the wall's: width and height in metres, its lowest and highest point.
internal readonly record struct Patch(float Width, float Height, float Bottom, float Top);

// A house seen level from one of its four sides: a grid holding, per cell, how far toward the viewer the foremost
// surface lies. The wall plane is the depth that most of the wall's height shows.
internal sealed class Facade
{
    public const float Cell = 0.02f;

    // The requirement's bar, in world units (metres): beams and eaves at least 3 cm proud, doors and windows 3 cm back.
    public const float Step = 0.03f;

    // Deeper or prouder than this is no longer a part of the wall: a see-through hole, a lean-to's post (author's reading).
    private const float Reach = 0.5f;

    // The band of heights that is wall on a house at the player's scale: above the footing, below the eaves.
    private const float BandBottom = 0.3f;
    private const float BandTop = 1.4f;
    private const float GridTop = 2.4f;

    private readonly float[] _depth;
    private readonly int _columns;
    private readonly int _rows;

    private Facade(float[] depth, int columns, int rows, float wall)
    {
        _depth = depth;
        _columns = columns;
        _rows = rows;
        Wall = wall;
    }

    public float Wall { get; }

    public static readonly Vector3[] Sides = [Vector3.UnitZ, -Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitX];

    public static Facade? Look(IReadOnlyList<ModelFace> faces, Vector3 toViewer)
    {
        if (faces.Count == 0)
        {
            return null;
        }

        Vector3 across = Vector3.Cross(Vector3.UnitY, toViewer);
        var points = faces.SelectMany(f => new[] { f.A, f.B, f.C });
        float left = points.Min(p => Vector3.Dot(p, across)) - Cell;
        float right = points.Max(p => Vector3.Dot(p, across)) + Cell;
        int columns = (int)MathF.Ceiling((right - left) / Cell);
        int rows = (int)MathF.Ceiling(GridTop / Cell);
        var depth = new float[columns * rows];
        Array.Fill(depth, float.NegativeInfinity);

        foreach (ModelFace face in faces)
        {
            Vector3 Project(Vector3 p) => new((Vector3.Dot(p, across) - left) / Cell, p.Y / Cell, Vector3.Dot(p, toViewer));
            Vector3 a = Project(face.A), b = Project(face.B), c = Project(face.C);
            float area = ((b.X - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (b.Y - a.Y));
            if (MathF.Abs(area) < 1e-6f)
            {
                continue;
            }

            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))));
            int x1 = Math.Min(columns - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
            int y1 = Math.Min(rows - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float wb = (((px - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (py - a.Y))) / area;
                    float wc = (((b.X - a.X) * (py - a.Y)) - ((px - a.X) * (b.Y - a.Y))) / area;
                    if (wb < -1e-4f || wc < -1e-4f || wb + wc > 1.0001f)
                    {
                        continue;
                    }

                    float z = a.Z + (wb * (b.Z - a.Z)) + (wc * (c.Z - a.Z));
                    int i = (y * columns) + x;
                    depth[i] = MathF.Max(depth[i], z);
                }
            }
        }

        // The wall plane: the fullest 5 mm step of depth within the band, at its mean.
        var steps = new Dictionary<int, (int Count, float Sum)>();
        for (int y = (int)(BandBottom / Cell); y < (int)(BandTop / Cell); y++)
        {
            for (int x = 0; x < columns; x++)
            {
                float z = depth[(y * columns) + x];
                if (float.IsFinite(z))
                {
                    int key = (int)MathF.Round(z / 0.005f);
                    (int count, float sum) = steps.GetValueOrDefault(key);
                    steps[key] = (count + 1, sum + z);
                }
            }
        }

        if (steps.Count == 0)
        {
            return null;
        }

        (int Count, float Sum) fullest = steps.Values.MaxBy(s => s.Count);
        return new Facade(depth, columns, rows, fullest.Sum / fullest.Count);
    }

    // Beams standing proud of the wall: upright ones (at most 0.3 m wide, at least 0.6 m tall) and level ones (the
    // other way round). The bars of shape are the author's reading of "beam"; a shutter or a door is too short or wide.
    public int ProudBeams()
    {
        bool Proud(int i) => _depth[i] >= Wall + Step - 0.0005f && _depth[i] <= Wall + Reach;

        var across = new int[_depth.Length];
        var up = new int[_depth.Length];
        for (int y = 0; y < _rows; y++)
        {
            MarkRuns(y * _columns, 1, _columns, Proud, across);
        }

        for (int x = 0; x < _columns; x++)
        {
            MarkRuns(x, _columns, _rows, Proud, up);
        }

        const int Narrow = (int)(0.3f / Cell);
        const int Long = (int)(0.6f / Cell);
        int upright = Patches(i => Proud(i) && across[i] <= Narrow && up[i] >= Long, enclosed: false).Count(p => p.Height >= 0.6f);
        int level = Patches(i => Proud(i) && up[i] <= Narrow && across[i] >= Long, enclosed: false).Count(p => p.Width >= 0.6f);
        return upright + level;
    }

    // Openings set back behind the wall: patches deeper than the wall plane with something at or before it all round.
    public List<Patch> Recesses() =>
        Patches(i => float.IsFinite(_depth[i]) && _depth[i] <= Wall - Step + 0.0005f && _depth[i] >= Wall - Reach, enclosed: true);

    // Sizes a door or a window can have beside a player of 1.2 m (author's reading, wide on purpose).
    public static bool IsDoor(Patch p) => p.Bottom <= 0.5f && p.Top <= 2.2f && p.Height >= 0.6f && p.Width is >= 0.25f and <= 1.6f;

    public static bool IsWindow(Patch p) => p.Bottom >= 0.4f && p.Top <= 2f && p.Width is >= 0.1f and <= 1.2f && p.Height is >= 0.1f and <= 1.2f;

    private static void MarkRuns(int start, int stride, int length, Func<int, bool> inRun, int[] lengths)
    {
        int run = 0;
        for (int k = 0; k <= length; k++)
        {
            if (k < length && inRun(start + (k * stride)))
            {
                run++;
                continue;
            }

            for (int back = 1; back <= run; back++)
            {
                lengths[start + ((k - back) * stride)] = run;
            }

            run = 0;
        }
    }

    // Connected cells that pass. With enclosed, a patch open to the sky or the edge of the picture does not count.
    private List<Patch> Patches(Func<int, bool> pass, bool enclosed)
    {
        var seen = new bool[_depth.Length];
        var found = new List<Patch>();
        var open = new Stack<int>();
        for (int first = 0; first < _depth.Length; first++)
        {
            if (seen[first] || !pass(first))
            {
                continue;
            }

            seen[first] = true;
            open.Push(first);
            int x0 = _columns, x1 = 0, y0 = _rows, y1 = 0;
            bool closed = true;
            while (open.Count > 0)
            {
                int i = open.Pop();
                int x = i % _columns, y = i / _columns;
                (x0, x1, y0, y1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(y0, y), Math.Max(y1, y));
                foreach ((int nx, int ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    // The ground closes a patch from below: a door may reach it.
                    if (ny < 0)
                    {
                        continue;
                    }

                    if (nx < 0 || nx >= _columns || ny >= _rows)
                    {
                        closed = false;
                        continue;
                    }

                    int n = (ny * _columns) + nx;
                    closed &= float.IsFinite(_depth[n]);
                    if (!seen[n] && pass(n))
                    {
                        seen[n] = true;
                        open.Push(n);
                    }
                }
            }

            if (closed || !enclosed)
            {
                found.Add(new Patch((x1 - x0 + 1) * Cell, (y1 - y0 + 1) * Cell, y0 * Cell, (y1 + 1) * Cell));
            }
        }

        return found;
    }
}
