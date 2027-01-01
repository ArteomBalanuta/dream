using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.States;

/// <summary>
/// The measures of jump, hit, idle and death. Each gives null when the figure does what is asked, else the measured
/// value, the limit and what was looked at. "Visible" is two pixels at the game's size, "a pixel" one.
/// </summary>
internal static class StateMeasures
{
    /// <summary>Joints a flinch may move.</summary>
    public static readonly string[] Upper =
        [HumanJoints.Spine2, HumanJoints.Neck, HumanJoints.Head, HumanJoints.UpperarmL, HumanJoints.UpperarmR];

    /// <summary>Joints that tell one pose of the whole figure from another.</summary>
    public static readonly string[] Body =
    [
        HumanJoints.Pelvis, HumanJoints.Head, HumanJoints.HandL, HumanJoints.HandR,
        HumanJoints.ShinL, HumanJoints.ShinR, HumanJoints.FootL, HumanJoints.FootR,
    ];

    // A lying pelvis rests about its collider's radius (.18 model units) above ground; twice that is still lying.
    private const float Lying = .36f * Figure.Scale;

    /// <summary>Hip to ankle of the straighter leg: it shortens only when both knees bend.</summary>
    public static float Leg(Figure f) => MathF.Max(
        (f.At(HumanJoints.ThighL) - f.At(HumanJoints.FootL)).Length,
        (f.At(HumanJoints.ThighR) - f.At(HumanJoints.FootR)).Length);

    /// <summary>How far the lower foot hangs under the pelvis: it shortens only when both legs are drawn up.</summary>
    public static float Hang(Figure f) => f.At(HumanJoints.Pelvis).Y
        - MathF.Min(f.At(HumanJoints.FootL).Y, f.At(HumanJoints.FootR).Y);

    public static float Height(Figure f) => f.At(HumanJoints.Pelvis).Y;

    /// <summary>The first frames in the air: the knees bend under the standing length, then push out again.</summary>
    public static string? TakeOff(Figure standing, IReadOnlyList<Figure> frames)
    {
        float[] legs = [.. frames.Select(Leg)];
        float stood = Leg(standing), lowest = float.PositiveInfinity, push = 0f;
        foreach (float leg in legs)
        {
            // From any crouched frame before this one: a later, deeper tuck takes nothing from the push.
            push = MathF.Max(push, leg - lowest);
            if (stood - leg >= Figure.Visible) lowest = MathF.Min(lowest, leg);
        }

        if (float.IsPositiveInfinity(lowest))
            return $"take-off: no crouch, the knees give {stood - legs.Min():0.####} of {Figure.Visible:0.####}";
        return push < Figure.Visible ? $"take-off: no push, the legs stretch {push:0.####} of {Figure.Visible:0.####}" : null;
    }

    /// <summary>The pose on the way up and on the way down, each seen from its own body position.</summary>
    public static string? RiseAndFall(Figure rise, Vector3 riseBody, Figure fall, Vector3 fallBody)
    {
        float most = Body.Max(j => ((rise.At(j) - riseBody) - (fall.At(j) - fallBody)).Length);
        return most < Figure.Visible ? $"rise and fall look alike: {most:0.####} of {Figure.Visible:0.####}" : null;
    }

    /// <summary>The frames from touchdown on: pelvis and knees give, and come up again.</summary>
    public static string? Landing(Figure standing, IReadOnlyList<Figure> frames)
    {
        float sink = Height(standing) - frames.Min(Height), bend = Leg(standing) - frames.Min(Leg);
        if (sink < Figure.Visible) return $"landing: the pelvis sinks {sink:0.####} of {Figure.Visible:0.####}";
        if (bend < Figure.Visible) return $"landing: the knees give {bend:0.####} of {Figure.Visible:0.####}";
        float left = MathF.Max(Height(standing) - Height(frames[^1]), Leg(standing) - Leg(frames[^1]));
        return left > Figure.Visible ? $"landing: the figure stays {left:0.####} down, over {Figure.Visible:0.####}" : null;
    }

    /// <summary>Both legs drawn up in one frame of the air.</summary>
    public static string? Tuck(Figure standing, IReadOnlyList<Figure> air)
    {
        float most = air.Max(f => Hang(standing) - Hang(f));
        return most < Figure.Visible ? $"no tuck: the legs come up {most:0.####} of {Figure.Visible:0.####}" : null;
    }

    /// <summary>Per frame and upper joint, where the hit figure is against the same figure that was not hit.</summary>
    public static Vector3[][] Shift(IReadOnlyList<Figure> calm, IReadOnlyList<Figure> hit) =>
        [.. calm.Zip(hit, (a, b) => Upper.Select(j => b.At(j) - a.At(j)).ToArray())];

    /// <summary>
    /// A flinch shows within half a second and is over after a second and a half: a flinch is a brief thing. The
    /// frames start with the hit, at 60 a second.
    /// </summary>
    public static string? Flinch(Vector3[][] shift)
    {
        float[] far = [.. shift.Select(f => f.Max(v => v.Length))];
        float shown = far.Take(30).Max(), left = far.Skip(90).DefaultIfEmpty(0f).Max();
        if (shown < Figure.Visible) return $"no flinch: the hit moves the body {shown:0.####} of {Figure.Visible:0.####}";
        return left >= Figure.Visible ? $"the flinch does not end: {left:0.####} after 1.5 s, limit {Figure.Visible:0.####}" : null;
    }

    public static string? ByDirection(Vector3[][] one, Vector3[][] other, string pair)
    {
        float most = one.Zip(other, (a, b) => a.Zip(b, (p, q) => (p - q).Length).Max()).Max();
        return most < Figure.Visible ? $"hits from {pair} look alike: {most:0.####} of {Figure.Visible:0.####}" : null;
    }

    /// <summary>
    /// The clips reported run on as without the hit. Two hundredths of a cycle and one frame of the upper clip are
    /// about one drawn frame: less than that nobody was held up.
    /// </summary>
    public static string? SameTimeline(IReadOnlyList<ActorAnimationReport> calm, IReadOnlyList<ActorAnimationReport> hit)
    {
        for (int i = 0; i < calm.Count; i++)
        {
            ActorAnimationReport a = calm[i], b = hit[i];
            float phase = MathF.Abs(a.Phase - b.Phase);
            phase = MathF.Min(phase, 1f - phase);
            if (a.Clip != b.Clip || phase > .02f)
                return $"frame {i}: the gait is {b.Clip} at {b.Phase:0.###} when hit, {a.Clip} at {a.Phase:0.###} when not";
            if (a.UpperClip != b.UpperClip || MathF.Abs(a.UpperSeconds - b.UpperSeconds) > MotionStage.Frame)
                return $"frame {i}: the action is {b.UpperClip} at {b.UpperSeconds:0.###} s when hit, "
                    + $"{a.UpperClip} at {a.UpperSeconds:0.###} s when not";
        }

        return null;
    }

    /// <summary>The feet stride fore and aft as without the hit. Facing is +Z.</summary>
    public static string? SameStride(IReadOnlyList<Figure> calm, IReadOnlyList<Figure> hit)
    {
        foreach (string foot in new[] { HumanJoints.FootL, HumanJoints.FootR })
        {
            float[] stride = [.. calm.Select(f => f.At(foot).Z - f.Model.Row3.Z)];
            float range = stride.Max() - stride.Min();
            if (range < Figure.Visible) return $"{foot} does not stride: {range:0.####} of {Figure.Visible:0.####}";
            float off = stride.Zip(hit, (z, f) => MathF.Abs(z - (f.At(foot).Z - f.Model.Row3.Z))).Max();
            if (off >= Figure.Visible) return $"{foot} leaves its stride by {off:0.####}, limit {Figure.Visible:0.####}";
        }

        return null;
    }

    /// <summary>The way both hands go as seen from the chest, in model units.</summary>
    public static float HandWay(IReadOnlyList<Figure> frames)
    {
        Vector3[] Hands(Figure f)
        {
            Matrix4 chest = (f.Joints[Figure.Index(HumanJoints.Spine2)] * f.Model).Inverted();
            return [Vector3.TransformPosition(f.At(HumanJoints.HandL), chest),
                Vector3.TransformPosition(f.At(HumanJoints.HandR), chest)];
        }

        Vector3[][] at = [.. frames.Select(Hands)];
        return Enumerable.Range(1, at.Length - 1)
            .Sum(i => MathF.Max((at[i][0] - at[i - 1][0]).Length, (at[i][1] - at[i - 1][1]).Length));
    }

    /// <summary>The action moves the hands, and a hit leaves at least half of that: a halted one loses far more.</summary>
    public static string? ActionMoves(float calm, float hit)
    {
        // Two pixels, in the model units of HandWay.
        const float visible = Figure.Visible / Figure.Scale;
        if (calm < visible) return $"the action moves the hands {calm:0.####} model units of {visible:0.####}";
        return hit < calm / 2f ? $"hit, the hands go {hit:0.####} model units; not hit, {calm:0.####}" : null;
    }

    /// <summary>
    /// Points of chest and shoulders in an idle, per frame at 60 a second. A resting breath takes under five seconds, so
    /// every five seconds show a visible movement; "without a pause": no second in which nothing moves a tenth of a pixel.
    /// </summary>
    public static string? Breathing(IReadOnlyList<Vector3[]> chest)
    {
        foreach ((int length, float least) in new[] { (300, Figure.Visible), (60, .1f * Figure.Pixel) })
        {
            for (int from = 0; from + length <= chest.Count; from += 15)
            {
                float most = chest.Skip(from).Take(length).Max(f => f.Zip(chest[from], (p, q) => (p - q).Length).Max());
                if (most < least)
                    return $"no breath: from {from / 60f:0.##} s, {length / 60f:0.#} s move the chest {most:0.#####} of {least:0.#####}";
            }
        }

        return null;
    }

    /// <summary>
    /// One drawn frame of a long rest: the clips reported and how far the body is from the plain idle. A variation is a
    /// run of frames under other clips that visibly differs and gives way to the idle again.
    /// </summary>
    public static string? Variations(string idle, IReadOnlyList<(string Clips, float Away)> frames)
    {
        HashSet<string> shown = [];
        SortedSet<string> run = [];
        float away = 0f;
        foreach ((string clips, float off) in frames)
        {
            if (clips != idle)
            {
                run.Add(clips);
                away = MathF.Max(away, off);
                continue;
            }

            if (away >= Figure.Visible) shown.Add(string.Join(" then ", run));
            run.Clear();
            away = 0f;
        }

        return shown.Count >= 2
            ? null
            : $"{shown.Count} variations seen and left again in {frames.Count / 60} s of {idle}, 2 are asked: {string.Join(", ", shown)}";
    }

    /// <summary>
    /// The frames from the last living one on, at 60 a second, four seconds of them. The pelvis falls ever faster until
    /// it reaches the ground, is down within three seconds, then neither slides nor rises; after three seconds no
    /// joint moves a pixel.
    /// </summary>
    public static string? Death(IReadOnlyList<Figure> frames)
    {
        float[] height = [.. frames.Select(Height)];
        float end = height[^1];
        if (end > Lying) return $"death: the pelvis ends {end:0.####} up, lying is at most {Lying:0.####}";

        int contact = Array.FindIndex(height, h => h <= end + Figure.Pixel);
        if (contact > 180) return $"death: the pelvis is down only after {contact / 60f:0.##} s, limit 3 s";
        int start = Array.FindLastIndex(height, contact, h => h >= height[0] - Figure.Pixel);
        int third = (contact - start) / 3;
        if (third < 2) return $"death: the pelvis drops in {contact - start} frames, that is a jump and no fall";

        float Speed(int from, int to) => (height[from] - height[to]) / (to - from);
        float first = Speed(start, start + third), middle = Speed(start + third, start + (2 * third)),
            last = Speed(start + (2 * third), contact);
        // Each third faster than the one before by more than a twentieth, so that rounding is no gain.
        if (!(middle > 1.05f * first && last > 1.05f * middle))
            return $"death: the fall does not gain speed: {first * 60f:0.###}, {middle * 60f:0.###}, {last * 60f:0.###} units/s";
        for (int i = start + 1; i <= contact; i++)
        {
            if (height[i] > height[i - 1] + Figure.Pixel) return $"death: the pelvis rises while falling, frame {i}";
        }

        Vector2 at = frames[contact].At(HumanJoints.Pelvis).Xz;
        for (int i = contact; i < frames.Count; i++)
        {
            float slid = (frames[i].At(HumanJoints.Pelvis).Xz - at).Length, rose = height[i] - height[contact];
            if (slid > Figure.Visible) return $"death: the body slides {slid:0.####} after contact, limit {Figure.Visible:0.####}";
            if (rose > Figure.Visible) return $"death: the body rises {rose:0.####} after contact, limit {Figure.Visible:0.####}";
        }

        for (int i = 181; i < frames.Count; i++)
        {
            float moved = Enumerable.Range(0, frames[i].Joints.Length)
                .Max(j => ((frames[i].Joints[j] * frames[i].Model).Row3.Xyz - (frames[180].Joints[j] * frames[180].Model).Row3.Xyz).Length);
            if (moved >= Figure.Pixel) return $"death: the body does not rest, a joint moves {moved:0.####} at {i / 60f:0.##} s";
        }

        return null;
    }
}
