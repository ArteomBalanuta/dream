using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.ActorAnimation;

// Every clip of movement, made by formula. A planted foot moves back exactly as far as the body goes, so a slide that
// a test measures comes from the motion code.
internal sealed class MadeUpMoves : IHumanClips
{
    public const string Led = "turn-strike";

    // Rig units in one world unit.
    private const float PerWorld = HumanFigure.RestHeight / HumanFigure.TargetWorldHeight;

    private static readonly Made[] Clips = Build();

    [ThreadStatic]
    private static Quaternion[]? s_leg;

    // Names that are not there, as a clip that never shipped.
    public HashSet<string> Missing { get; } = [];

    // What Find gives for a name: another clip, as a refused file's fallback does.
    public Dictionary<string, string> Instead { get; } = [];

    public int Pending { get; set; }

    public int Find(string name)
    {
        if (Pending > 0)
        {
            return -1;
        }

        name = Instead.GetValueOrDefault(name, name);
        return Missing.Contains(name) ? -1 : Array.FindIndex(Clips, clip => clip.Name == name);
    }

    public string NameOf(int clip) => Clips[clip].Name;

    public float Length(int clip) => Clips[clip].Length;

    public float Speed(int clip) => Clips[clip].Speed;

    public float Direction(int clip) => Clips[clip].Direction;

    public float Landing(int clip) => Clips[clip].Landing;

    public float StanceShare(int clip) => Clips[clip].Share;

    public bool LegsLed(int clip) => Clips[clip].Name == Led;

    public bool Loops(int clip) => Clips[clip].Loops;

    public bool InContact(int clip, int foot, float phase)
    {
        Made made = Clips[clip];
        if (made.Speed > 0f)
        {
            return Fraction(phase - made.Landing - (foot * .5f)) <= made.Share;
        }

        if (made.Name == Led)
        {
            // Left stands first; each foot twice.
            float own = Fraction(phase - (foot * .25f));
            return phase >= 1f || (own is <= .35f or >= .5f and <= .85f);
        }

        return made.Name is not ("jump-takeoff" or "jump-rise" or "jump-fall");
    }

    public void Sample(int clip, float seconds, Span<Quaternion> turns, out Vector3 pelvis)
    {
        Made made = Clips[clip];
        turns.Fill(Quaternion.Identity);
        float way = made.Loops ? Fraction(seconds / made.Length) : Math.Clamp(seconds / made.Length, 0f, 1f);
        made.Pose(way, turns, out pelvis);
    }

    // The difference a forearm is given by the additive clips, in degrees: flex and twist.
    public static (float Flex, float Twist) ForearmAdded(string name, float way) =>
        name.StartsWith("hit-", StringComparison.Ordinal)
            ? (-25f * Bump(way), 20f * Bump(way))
            : (0f, 0f);

    private delegate void Poser(float way, Span<Quaternion> turns, out Vector3 pelvis);

    private sealed record Made(
        string Name, float Length, bool Loops, Poser Pose, float Speed = 0f, float Direction = 0f, float Landing = 0f,
        float Share = 1f);

    private static Made[] Build()
    {
        List<Made> clips =
        [
            new("idle", 4f, true, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
                Standing(turns, out pelvis, -.05f, Wave(way) * .03f, .25f)),
        ];
        (string Sector, float Direction, float Landing)[] sectors =
            [("forward", 0f, 0f), ("left", 90f, 0f), ("back", 180f, 0f), ("right", -90f, .5f)];
        (string Pace, float Speed, float Length, float Share, float Drop, float Lift, float Swing)[] paces =
        [
            ("walk", .64f, 1f, .625f, .11f, .09f, .35f),
            ("run", 1.72f, .6f, .375f, .12f, .2f, .6f),
            ("sprint", 4f, .52f, .16f, .2f, .28f, .8f),
        ];
        foreach ((string sector, float direction, float landing) in sectors)
        {
            foreach (var pace in paces)
            {
                // A sideways sprint stands shorter: with a longer stride its ankles would leave their range.
                float share = pace.Speed > 2f && MathF.Abs(direction) == 90f ? .095f : pace.Share;
                float stride = pace.Speed * pace.Length * share * PerWorld;
                clips.Add(new(
                    $"{sector}-{pace.Pace}", pace.Length, true,
                    (float way, Span<Quaternion> turns, out Vector3 pelvis) => Gait(
                        turns, out pelvis, Fraction(way - landing), direction, stride, share, share < pace.Share ? pace.Drop * .3f : pace.Drop, share < pace.Share ? pace.Lift * .6f : pace.Lift,
                        pace.Swing),
                    pace.Speed, direction, landing, share));
            }
        }

        clips.Add(new("jump-takeoff", .14f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            Air(turns, out pelvis, -.1f * (1f - way), .15f * way)));
        clips.Add(new("jump-rise", .36f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            Air(turns, out pelvis, 0f, .15f + (.2f * Smooth(way)))));
        clips.Add(new("jump-fall", 1.2f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            Air(turns, out pelvis, 0f, .35f - (.2f * Smooth(way * 3f)))));
        clips.Add(new("jump-land", .7f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
        {
            float crouch = way < .25f ? Smooth(way / .25f) : 1f - Smooth((way - .25f) / .75f);
            Standing(turns, out pelvis, -.05f - (.15f * crouch), 0f, .25f + (.3f * crouch));
        }));
        clips.Add(new("jump-land-run", .38f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            Added(turns, out pelvis, HumanJoints.Spine1, Vector3.UnitX, .2f * Bump(way), -.06f * Bump(way))));
        clips.Add(new("start", .32f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            Added(turns, out pelvis, HumanJoints.Spine1, Vector3.UnitX, .15f * Bump(way), -.03f * Bump(way))));
        clips.Add(new("stop", .6f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            Added(turns, out pelvis, HumanJoints.Spine1, Vector3.UnitX, -.15f * Bump(way), -.02f * Bump(way))));
        foreach ((string name, float side) in (( string, float)[])[("turn-left", 1f), ("turn-right", -1f)])
        {
            clips.Add(new(name, .58f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
                Added(turns, out pelvis, HumanJoints.Spine2, Vector3.UnitY, side * .2f * Bump(way), 0f)));
        }

        // A lying body: the pelvis tips over and comes down, each third faster than the one before.
        foreach ((string name, float side) in ((string, float)[])[("die-back", -1f), ("die-front", 1f)])
        {
            clips.Add(new(name, 1.4f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            {
                float down = MathF.Pow(way, 1.7f);
                Standing(turns, out pelvis, -.05f, 0f, .25f);
                Set(turns, HumanJoints.Pelvis, Vector3.UnitX, side * MathF.PI / 2f * down);
                pelvis = new Vector3(0f, -.05f - (1.05f * down), 0f);
            }));
        }

        // The chest is thrown away from the blow: backwards by one from ahead.
        (string Name, Vector3 Axis, float Angle)[] hits =
        [
            ("hit-front", Vector3.UnitX, -.25f), ("hit-back", Vector3.UnitX, .25f),
            ("hit-left", Vector3.UnitZ, .25f), ("hit-right", Vector3.UnitZ, -.25f),
        ];
        foreach ((string name, Vector3 axis, float angle) in hits)
        {
            clips.Add(new(name, .32f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            {
                Added(turns, out pelvis, HumanJoints.Spine2, axis, angle * Bump(way), 0f);
                (float flex, float twist) = ForearmAdded(name, way);
                Quaternion forearm = Quaternion.FromAxisAngle(Vector3.UnitX, MathHelper.DegreesToRadians(flex))
                    * Quaternion.FromAxisAngle(Vector3.UnitY, MathHelper.DegreesToRadians(twist));
                turns[HumanJoints.IndexOf(HumanJoints.ForearmL)] = forearm;
            }));
        }

        foreach ((string name, float side) in ((string, float)[])[("idle-shift", .08f), ("idle-look", -.08f), ("idle-roll", .14f)])
        {
            clips.Add(new(name, 3f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            {
                Standing(turns, out pelvis, -.05f, 0f, .25f);
                Set(turns, HumanJoints.Head, Vector3.UnitY, side * Smooth(way * 4f) * Smooth((1f - way) * 4f) * 4f);
            }));
        }

        clips.Add(new(Led, 1f, false, (float way, Span<Quaternion> turns, out Vector3 pelvis) =>
            Standing(turns, out pelvis, -.12f, 0f, .4f)));
        return [.. clips];
    }

    // Both feet under their hips, as at rest.
    private static void Standing(Span<Quaternion> turns, out Vector3 pelvis, float drop, float breath, float elbow)
    {
        pelvis = new Vector3(0f, drop, 0f);
        Set(turns, HumanJoints.Spine1, Vector3.UnitY, breath);
        Arms(turns, 0f, 0f, elbow);
        for (int foot = 0; foot < 2; foot++)
        {
            Foot(turns, pelvis, foot, Vector3.Zero);
        }
    }

    private static void Air(Span<Quaternion> turns, out Vector3 pelvis, float drop, float drawn)
    {
        pelvis = new Vector3(0f, -.05f + drop, 0f);
        Arms(turns, -.3f, -.3f, .6f);
        for (int foot = 0; foot < 2; foot++)
        {
            Foot(turns, pelvis, foot, new Vector3(0f, drawn, 0f));
        }
    }

    private static void Gait(
        Span<Quaternion> turns, out Vector3 pelvis, float phase, float direction, float stride, float share, float drop,
        float lift, float swing)
    {
        pelvis = new Vector3(0f, -drop, 0f);
        float wave = Wave(phase);
        Set(turns, HumanJoints.Spine1, Vector3.UnitY, .06f * wave);
        Arms(turns, swing * wave, -swing * wave, .3f + swing);
        (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(direction));
        Vector3 way = new(sin, 0f, cos);
        for (int foot = 0; foot < 2; foot++)
        {
            float own = Fraction(phase - (foot * .5f));
            float along, up = 0f;
            if (own <= share)
            {
                along = stride * (.5f - (own / share));
            }
            else
            {
                // A curve that leaves and meets the ground at the speed of the stance.
                float t = (own - share) / (1f - share);
                float speed = -stride * (1f - share) / share;
                float t2 = t * t, t3 = t2 * t;
                along = (-stride / 2f * ((2f * t3) - (3f * t2) + 1f)) + (speed * (t3 - (2f * t2) + t))
                    + (stride / 2f * ((3f * t2) - (2f * t3))) + (speed * (t3 - t2));
                up = lift * MathF.Sin(MathF.PI * t);
            }

            Foot(turns, pelvis, foot, (way * along) + new Vector3(0f, up, 0f));
        }
    }

    // The leg that holds the ankle this far from its place at rest, the sole level.
    private static void Foot(Span<Quaternion> turns, Vector3 pelvis, int foot, Vector3 moved)
    {
        // One array for each thread: a sample allocates nothing, as the library's does not.
        Quaternion[] all = s_leg ??= new Quaternion[HumanJoints.Count];
        turns.CopyTo(all);
        Leg leg = Leg.Both[foot];
        Vector3 rest = HumanJoints.RestPositions[HumanJoints.IndexOf(foot == 0 ? HumanJoints.FootL : HumanJoints.FootR)];
        leg.Write(all, pelvis, rest + moved, Quaternion.Identity, 0f, Vector3.UnitX, leg.Reach);
        all.CopyTo(turns);
    }

    private static void Arms(Span<Quaternion> turns, float left, float right, float elbow)
    {
        Set(turns, HumanJoints.UpperarmL, Vector3.UnitX, left);
        Set(turns, HumanJoints.UpperarmR, Vector3.UnitX, right);
        Set(turns, HumanJoints.ForearmL, Vector3.UnitX, -elbow);
        Set(turns, HumanJoints.ForearmR, Vector3.UnitX, -elbow);
    }

    // An additive clip: one joint of the trunk and the pelvis, nothing at its first key.
    private static void Added(
        Span<Quaternion> turns, out Vector3 pelvis, string joint, Vector3 axis, float radians, float drop)
    {
        Set(turns, joint, axis, radians);
        pelvis = new Vector3(0f, drop, 0f);
    }

    private static void Set(Span<Quaternion> turns, string joint, Vector3 axis, float radians) =>
        turns[HumanJoints.IndexOf(joint)] = Quaternion.FromAxisAngle(axis, radians);

    private static float Wave(float phase) => MathF.Sin(MathF.Tau * phase);

    private static float Bump(float way) => MathF.Pow(MathF.Sin(MathF.PI * way), 2f);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static float Fraction(float phase) => phase - MathF.Floor(phase);
}
