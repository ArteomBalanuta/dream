using Dream.Rendering.Effects;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// What drifts through the world, told apart by how it looks and moves, as no kind of particle has a name a test may use.
// Everything here is a function of plain data; the recording of the game that feeds it is in DriftRecording.
internal enum Sort { Other, Ember, Leaf, Dust, Puff }

internal enum Place { Woods, BareGround, Brazier }

// One particle of a frame. Colour is premultiplied, as FxInstance packs it: alpha is what it hides of what is behind it.
internal readonly record struct Speck(Vector3 Position, float HalfSize, Vector4 Colour, int Cell);

// The particles of one frame, and where the fires of that frame burn.
internal sealed record Frame(Speck[] Specks, Vector3[] Fires);

// Frames that follow each other by FrameSeconds, at one place and shown hour.
internal sealed record Moment(Place Place, int Hour, Frame[] Frames);

internal static class Drift
{
    public const float FrameSeconds = 0.1f;

    // Fainter than this in every channel changes a pixel by less than 3 %: it does not appear. (A mote that no light
    // reaches is drawn black.)
    public const float Visible = 0.03f;

    // Within this of a fire, on the ground, a particle belongs to that fire (R031 to R033: what sits on a holder), not to
    // what drifts through the world. The plume of a torch stays within half of this while it lives.
    public const float FireReach = 1f;

    // A patch of mist is far larger than a mote or a leaf: 0.7 m across at the least.
    public const float PuffHalfSize = 0.35f;

    // "Sparse" and "a small part of the particle pool": a tenth of it for one kind, a fifth for all four together.
    public const int MostOfOneSort = FxLimits.ParticleCapacity / 10;
    public const int MostOfAll = FxLimits.ParticleCapacity / 5;

    // "Drift": it moves, slower than 4 m/s (a spark of a hit flies at that and more) and by 2 cm a second at least.
    public const float SlowestDrift = 0.02f;
    public const float FastestDrift = 4f;

    // "Fits" and "differs": twice as many, and by two particles at least, so that one stray one decides nothing.
    public const float Ratio = 2f;
    public const float Margin = 2f;

    public static readonly Sort[] Kinds = [Sort.Ember, Sort.Leaf, Sort.Dust, Sort.Puff];

    public static string Name(Sort sort) => sort switch
    {
        Sort.Ember => "embers",
        Sort.Leaf => "leaves",
        Sort.Dust => "dust",
        Sort.Puff => "mist",
        _ => "other particles"
    };

    public static bool Shows(in Speck speck) =>
        MathF.Max(MathF.Max(speck.Colour.X, speck.Colour.Y), MathF.Max(speck.Colour.Z, speck.Colour.W)) >= Visible;

    // What a particle is, by size, cover, colour and atlas cell:
    //   mist  - large, faint and near grey;
    //   leaf  - small and solid (it covers what is behind it, as additive light cannot) and of a clear red, brown,
    //           yellow or green;
    //   dust  - drawn with the dust cells of the atlas, whatever light colours it, or else a small pale faint mote;
    //   ember - small, red or orange and glowing (FxInstance: alpha 0 is pure light).
    // A halo, a flame and whatever else sits on a fire is none of them.
    // The numbers below come from what the words mean, set against the sprites the game draws today: "grey" is channels
    // within half of the brightest of them, "a clear colour" a quarter apart at least; "solid" hides a third of what is
    // behind, and as much as it adds itself; "red or orange" has red well over green and blue, as the ember ramp of the
    // effects does from birth to death; a mote is under a quarter of a metre across, as today's dust and embers are.
    public static Sort Tell(in Speck speck, IReadOnlyList<Vector3> fires)
    {
        foreach (Vector3 fire in fires)
        {
            if (new Vector2(speck.Position.X - fire.X, speck.Position.Z - fire.Z).Length < FireReach)
            {
                return Sort.Other;
            }
        }

        (float r, float g, float b, float a) = (speck.Colour.X, speck.Colour.Y, speck.Colour.Z, speck.Colour.W);
        float high = MathF.Max(r, MathF.Max(g, b));
        float chroma = high > 0f ? (high - MathF.Min(r, MathF.Min(g, b))) / high : 0f;
        if (speck.HalfSize >= PuffHalfSize)
        {
            return high <= 0.6f && a <= 0.6f && chroma <= 0.5f ? Sort.Puff : Sort.Other;
        }

        if (a >= 0.35f && a >= 0.6f * high && chroma >= 0.25f && b < high)
        {
            return Sort.Leaf;
        }

        if (speck.Cell is >= (int)FxFrame.Dust0 and < (int)FxFrame.Dust0 + 4)
        {
            return Sort.Dust;
        }

        if (r >= 0.2f && r >= 1.25f * g && r >= 1.6f * b && a < 0.6f * r)
        {
            return Sort.Ember;
        }

        return speck.HalfSize <= 0.12f && high <= 0.6f && chroma <= 0.5f ? Sort.Dust : Sort.Other;
    }

    public static int CountShown(Frame frame, Sort sort) =>
        frame.Specks.Count(speck => Shows(speck) && Tell(speck, frame.Fires) == sort);

    // The middle speed of the particles of a kind from one frame to the next, each taken as the nearest one of the same
    // cell in the frame before; null when none can be followed.
    public static float? Speed(IEnumerable<Moment> day, Sort sort)
    {
        List<float> speeds = [];
        float reach = FastestDrift * FrameSeconds;
        foreach (Moment moment in day)
        {
            for (int i = 1; i < moment.Frames.Length; i++)
            {
                Speck[] before = moment.Frames[i - 1].Specks;
                foreach (Speck speck in moment.Frames[i].Specks)
                {
                    if (!Shows(speck) || Tell(speck, moment.Frames[i].Fires) != sort)
                    {
                        continue;
                    }

                    float nearest = float.MaxValue;
                    foreach (Speck earlier in before)
                    {
                        if (earlier.Cell == speck.Cell)
                        {
                            nearest = MathF.Min(nearest, Vector3.Distance(earlier.Position, speck.Position));
                        }
                    }

                    if (nearest <= reach)
                    {
                        speeds.Add(nearest / FrameSeconds);
                    }
                }
            }
        }

        speeds.Sort();
        return speeds.Count == 0 ? null : speeds[speeds.Count / 2];
    }

    // Null when this kind appears in the day, drifts and stays sparse; else what was looked for and what was measured.
    public static string? Fault(IReadOnlyList<Moment> day, Sort sort)
    {
        List<Frame> frames = [.. day.SelectMany(moment => moment.Frames)];
        if (frames.Count == 0)
        {
            return $"looked for {Name(sort)} over a day, measured no frame at all";
        }

        int most = frames.Max(frame => CountShown(frame, sort));
        if (most == 0)
        {
            return $"looked for {Name(sort)} drifting at some hour in the woods, on bare ground or near a brazier, measured none " +
                $"in {frames.Count} frames ({Describe(day)})";
        }

        float? speed = Speed(day, sort);
        if (speed is not { } drift || drift < SlowestDrift)
        {
            return $"looked for {Name(sort)} that drift, at {SlowestDrift} m/s or more, measured " +
                (speed is { } still ? $"a middle speed of {still:0.000} m/s" : "none that could be followed from one frame to the next");
        }

        int mostOfAll = frames.Max(frame => Kinds.Sum(kind => CountShown(frame, kind)));
        return most <= MostOfOneSort && mostOfAll <= MostOfAll
            ? null
            : $"looked for sparse {Name(sort)}, at most {MostOfOneSort} of them and {MostOfAll} drifting particles in a frame " +
                $"(the pool holds {FxLimits.ParticleCapacity}), measured {most} and {mostOfAll}";
    }

    // How many of a kind are there in a frame, on the average. Dust is counted whether it shows or not: what light falls
    // on a mote changes with place and hour of itself, and that is not the dust fitting them.
    public static float Mean(IEnumerable<Moment> moments, Sort sort)
    {
        List<Frame> frames = [.. moments.SelectMany(moment => moment.Frames)];
        return frames.Count == 0
            ? 0f
            : (float)frames.Average(frame => frame.Specks.Count(speck => (sort == Sort.Dust || Shows(speck)) && Tell(speck, frame.Fires) == sort));
    }

    public static bool Differ(IEnumerable<Moment> one, IEnumerable<Moment> other) =>
        Kinds.Any(kind => Clearly(Mean(one, kind), Mean(other, kind)) || Clearly(Mean(other, kind), Mean(one, kind)));

    public static bool Clearly(float more, float less) => more >= Ratio * less && more - less >= Margin;

    public static string Describe(IEnumerable<Moment> moments)
    {
        List<Moment> all = [.. moments];
        return string.Join(", ", Kinds.Select(kind => $"{Name(kind)} {Mean(all, kind):0.0}")) + " a frame";
    }

    // The kinds that show in no frame of these.
    public static string[] Missing(IEnumerable<Moment> moments)
    {
        List<Frame> frames = [.. moments.SelectMany(moment => moment.Frames)];
        return [.. Kinds.Where(kind => !frames.Any(frame => CountShown(frame, kind) > 0)).Select(Name)];
    }

    // R088. Leaves come from trees and embers from fire, and what appears differs from each place to each other one.
    public static string? PlaceFault(IReadOnlyList<Moment> day)
    {
        if (Missing(day) is { Length: > 0 } missing)
        {
            return $"looked for embers, leaves, dust and mist that fit the place, measured no {string.Join(" and no ", missing)} " +
                $"anywhere ({Describe(day)})";
        }

        Dictionary<Place, List<Moment>> at = Enum.GetValues<Place>().ToDictionary(p => p, p => day.Where(m => m.Place == p).ToList());
        string measured = string.Join("; ", at.Select(pair => $"{pair.Key}: {Describe(pair.Value)}"));
        float leavesInWoods = Mean(at[Place.Woods], Sort.Leaf);
        float leavesOnBare = Mean(at[Place.BareGround], Sort.Leaf);
        if (!Clearly(leavesInWoods, leavesOnBare))
        {
            return $"looked for more leaves in the woods than on bare ground, measured {measured}";
        }

        if (!Clearly(Mean(at[Place.Brazier], Sort.Ember), Mean(at[Place.BareGround], Sort.Ember)))
        {
            return $"looked for more embers near a brazier than on bare ground, measured {measured}";
        }

        foreach ((Place one, Place other) in new[] { (Place.Woods, Place.BareGround), (Place.Woods, Place.Brazier), (Place.BareGround, Place.Brazier) })
        {
            if (!Differ(at[one], at[other]))
            {
                return $"looked for a different mix at {one} and {other}, measured {measured}";
            }
        }

        return null;
    }

    // R089. At some place, what appears at noon is not what appears at midnight.
    public static string? HourFault(IReadOnlyList<Moment> day)
    {
        List<Moment> both = [.. day.Where(m => m.Hour is 0 or 12)];
        if (Missing(both) is { Length: > 0 } missing)
        {
            return $"looked for embers, leaves, dust and mist that fit the time of day, measured no {string.Join(" and no ", missing)} " +
                $"at noon or midnight ({Describe(both)})";
        }

        bool differs = Enum.GetValues<Place>().Any(place => Differ(
            both.Where(m => m.Place == place && m.Hour == 12), both.Where(m => m.Place == place && m.Hour == 0)));
        return differs
            ? null
            : "looked for a different mix at noon and at midnight, at one place at least, measured " + string.Join("; ",
                both.GroupBy(m => (m.Place, m.Hour)).Select(g => $"{g.Key.Place} at {g.Key.Hour} h: {Describe(g)}"));
    }
}
