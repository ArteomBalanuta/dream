using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Prediction;

// What the tests of prediction and broken leaps judge, as functions of plain data.
internal static class Measures
{
    // Frames a delayed line may add to the first movement: one for input and scheduling, two of jitter. Own reading.
    public const int Slack = 3;

    // Metres that count as having moved; below it is the settling of a standing body. Own reading.
    public const float Moved = 0.2f;

    // A body stands free of an enemy's circle and a player's box from about their radius, 0.95 m (SkillFigure);
    // 0.9 leaves room for rounding.
    public const float FigureRoom = 0.9f;

    public static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length;

    // The first frame on which the body has left its place; -1 when it never does.
    public static int FirstMove(IReadOnlyList<Vector3> path, Vector3 from)
    {
        for (int i = 0; i < path.Count; i++)
        {
            if (Flat(path[i], from) > Moved)
            {
                return i;
            }
        }

        return -1;
    }

    // A predicted movement starts about as soon on a delayed line as on one without delay.
    public static bool StartsAtOnce(int delayed, int plain) => delayed >= 0 && plain >= 0 && delayed <= plain + Slack;

    // The farthest the body ever lay behind a place it had already reached, seen along the way it went in the end. A
    // correction drained over several frames counts in full.
    public static float PulledBack(IReadOnlyList<Vector3> path, Vector3 from)
    {
        Vector2 way = new(path[^1].X - from.X, path[^1].Z - from.Z);
        if (way.LengthSquared < 0.0001f)
        {
            return 0f;
        }

        way = way.Normalized();
        float reached = 0f;
        float back = 0f;
        foreach (Vector3 at in path)
        {
            float along = Vector2.Dot(new Vector2(at.X - from.X, at.Z - from.Z), way);
            reached = MathF.Max(reached, along);
            back = MathF.Max(back, reached - along);
        }

        return back;
    }

    // A made-up walk along X, one place per number.
    public static Vector3[] Line(params float[] along) => [.. along.Select(x => new Vector3(x, 0f, 0f))];
}
