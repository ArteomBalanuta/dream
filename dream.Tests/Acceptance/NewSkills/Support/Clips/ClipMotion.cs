using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.NewSkills.Support.Clips;

// The measures of a clip, as functions of paths over its time, so that a made-up path can try them. Lengths are told
// against the height of the figure. All bars are the author's own lenient reading of the words of the requirement.
internal static class ClipMotion
{
    // One tick of the server.
    public const float Tick = 1f / 64f;

    // A moment of the clip counts as "at the strike" within 8 ticks of it, an eighth of a second.
    public const float Near = 8f * Tick;

    public static IEnumerable<float> Times(float from, float to)
    {
        for (float t = from; t <= to + Tick / 2f; t += Tick)
        {
            yield return MathF.Min(t, to);
        }
    }

    public static Vector3 Velocity(Func<float, Vector3> path, float t, float seconds)
    {
        float from = MathF.Max(t - Tick, 0f);
        float to = MathF.Min(t + Tick, seconds);
        return to > from ? (path(to) - path(from)) / (to - from) : Vector3.Zero;
    }

    // What the movement of one part (a hand or the head, seen from the pelvis) lacks of anticipation, strike and
    // follow-through; null when it has all three. chest and pelvis tell whether the figure gathers itself: the part
    // comes closer to the chest than it began, or the pelvis sinks.
    public static string? StrikeLacks(Func<float, Vector3> part, Func<float, Vector3> chest, Func<float, float> pelvisHeight,
        float seconds, (float From, float To)[] strikes, float height)
    {
        float last = strikes.Max(s => s.To);
        if (seconds < last)
        {
            return $"it ends at {seconds:0.00} s, before its strike at {last:0.00} s";
        }

        float Speed(float t) => Velocity(part, t, seconds).Length;
        float fastest = Times(0f, seconds).Max(Speed);
        // A tenth of the figure's height per second: below that the part stands.
        float still = 0.1f * height;
        if (fastest < still)
        {
            return "it does not move";
        }

        float atStrike = strikes.SelectMany(s => Times(MathF.Max(s.From - Near, 0f), MathF.Min(s.To + Near, seconds)))
            .MaxBy(Speed);
        // "The fastest movement lies at the strike", with a fifth of room so that a steady spin passes.
        if (Speed(atStrike) < 0.8f * fastest)
        {
            return $"its fastest movement ({fastest:0.0}/s) is not at the strike ({Speed(atStrike):0.0}/s there)";
        }

        // A clear strike is quick: one and a half heights a second. The swing of an arm in a walk stays below that.
        if (Speed(atStrike) < 1.5f * height)
        {
            return $"its strike is no quicker than {Speed(atStrike) / height:0.0} heights a second, not 1.5";
        }

        Vector3 blow = Velocity(part, atStrike, seconds);
        float first = strikes.Min(s => s.From);
        float[] before = [.. Times(0f, first)];
        bool against = before.Any(t => Speed(t) >= still && Vector3.Dot(Velocity(part, t, seconds), blow) < 0f);
        // A tenth closer to the chest, or the pelvis 3% of the height down.
        float reach = (part(0f) - chest(0f)).Length;
        bool gathers = before.Any(t => (part(t) - chest(t)).Length < 0.9f * reach
            || pelvisHeight(t) < pelvisHeight(0f) - 0.03f * height);
        if (!against && !gathers)
        {
            return "before the strike it neither moves against it nor gathers";
        }

        float[] after = [.. Times(MathF.Min(last + Near, seconds), seconds)];
        float way = after.Zip(after.Skip(1), (a, b) => (part(b) - part(a)).Length).Sum();
        // A twentieth of the height: more than a tremble.
        return way < 0.05f * height ? $"nothing moves on after the strike (way {way:0.00})" : null;
    }

    // Turns about the vertical from the first to the last moment, with the sign of the direction. forward is where
    // the chest faces; steps of one tick stay far below half a turn.
    public static float Turns(Func<float, Vector3> forward, float seconds)
    {
        float sum = 0f;
        float before = Heading(forward(0f));
        foreach (float t in Times(0f, seconds))
        {
            float now = Heading(forward(t));
            sum += MathF.IEEERemainder(now - before, MathF.Tau);
            before = now;
        }

        return sum / MathF.Tau;
    }

    // The share of the moments in which the hand is at least a quarter of the height away from the vertical through
    // the body. At rest a hand hangs about a fifth of the height beside it.
    public static float ShareHeldOut(Func<float, Vector3> handFromPelvis, float from, float to, float height)
    {
        float[] times = [.. Times(from, to)];
        return times.Count(t => new Vector2(handFromPelvis(t).X, handFromPelvis(t).Z).Length >= 0.25f * height)
            / (float)times.Length;
    }

    // Both hands go from above the head to near the ground by the strike. Near the ground is within two fifths of the
    // head's height above it.
    public static string? OverheadLacks(Func<float, Vector3> left, Func<float, Vector3> right, Func<float, float> headHeight,
        float seconds, float strike, float height)
    {
        float[] times = [.. Times(0f, MathF.Min(strike + Near, seconds))];
        int up = Array.FindIndex(times, t => left(t).Y > headHeight(t) && right(t).Y > headHeight(t));
        if (up < 0)
        {
            return "the hands are never both above the head before the strike";
        }

        float low = times.Skip(up).Min(t => MathF.Max(left(t).Y, right(t).Y));
        return low <= 0.4f * height ? null
            : $"after the raise the hands come down no lower than {low:0.00}, not near the ground ({0.4f * height:0.00})";
    }

    // At one moment of the shout the head is back and the chest is open: the way each faces has risen against the
    // first frame, the head's by 10 degrees and the chest's by 5.
    public static string? ShoutLacks(Func<float, Vector3> headForward, Func<float, Vector3> chestForward, float seconds, float strike)
    {
        float Rise(Func<float, Vector3> forward, float t) => MathHelper.RadiansToDegrees(
            MathF.Asin(Math.Clamp(forward(t).Normalized().Y, -1f, 1f)) - MathF.Asin(Math.Clamp(forward(0f).Normalized().Y, -1f, 1f)));
        float[] times = [.. Times(MathF.Max(strike - Near, 0f), MathF.Min(strike + 2f * Near, seconds))];
        if (times.Any(t => Rise(headForward, t) >= 10f && Rise(chestForward, t) >= 5f))
        {
            return null;
        }

        return $"at the shout the head goes back by {times.Max(t => Rise(headForward, t)):0} degrees and the chest "
            + $"opens by {times.Max(t => Rise(chestForward, t)):0}, not 10 and 5 together";
    }

    // The largest angle, in degrees, by which a joint turns against its parent from where it is in the first frame.
    public static float Bend(Func<float, Vector3[]> parent, Func<float, Vector3[]> child, float seconds)
    {
        Vector3[] Local(float t)
        {
            Vector3[] of = parent(t);
            return [.. child(t).Select(axis => new Vector3(Vector3.Dot(axis, of[0]), Vector3.Dot(axis, of[1]), Vector3.Dot(axis, of[2])))];
        }

        Vector3[] rest = Local(0f);
        return Times(0f, seconds).Max(t => Local(t).Zip(rest, (a, b) =>
            MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1f, 1f)))).Max());
    }

    private static float Heading(Vector3 forward) => MathF.Atan2(forward.X, forward.Z);
}
