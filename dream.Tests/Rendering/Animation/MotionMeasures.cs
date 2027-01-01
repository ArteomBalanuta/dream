using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.ActorAnimation;

// The measures of motion.md 6, on whatever clips the course runs.
internal static class MotionMeasures
{
    // A sole point this low in two frames stands on the ground, in world units.
    public const float OnGround = .006f;

    // What a joint may turn in a frame beyond what the movements make by themselves (D-17), in degrees.
    public const float Jerk = 12f;

    // How far the carrying foot may slip in a start or a stop, and in a change of direction.
    public const float StartSlip = .30f, TurnSlip = .45f;

    public static bool IsCloth(int joint) => HumanJoints.ClothChains.Any(chain => chain.Joints.Contains(joint));

    // Widens the largest step of each joint by those of a steady movement; gives the seconds of its cycle.
    public static float Steady(IHumanClips? clips, float[] largest, float speed, float way)
    {
        MotionCourse course = new(clips);
        course.Go(speed, way);
        course.Run(1.5f);
        Quaternion[] before = MotionRig.Turns(course.Pose);
        float cycle = 0f;
        for (int frame = 0; frame < 120; frame++)
        {
            float phase = course.Pose.Report.Phase;
            Quaternion[] now = MotionRig.Turns(course.Step());
            cycle += speed > 0f ? (course.Pose.Report.Phase - phase + 1f) % 1f : 0f;
            Widen(largest, before, now);
            before = now;
        }

        return cycle > 0f ? 2f / cycle : 0f;
    }

    // The most any joint turns beyond its own largest step, cloth left out.
    public static (float Degrees, int Joint) Over(float[] own, Quaternion[] before, Quaternion[] now)
    {
        (float worst, int where) = (0f, 0);
        for (int joint = 0; joint < now.Length; joint++)
        {
            float over = MotionRig.Degrees(before[joint], now[joint]) - own[joint];
            if (over > worst && !IsCloth(joint))
            {
                (worst, where) = (over, joint);
            }
        }

        return (worst, where);
    }

    private static void Widen(float[] largest, Quaternion[] before, Quaternion[] now)
    {
        for (int joint = 0; joint < now.Length; joint++)
        {
            largest[joint] = MathF.Max(largest[joint], MotionRig.Degrees(before[joint], now[joint]));
        }
    }

    // Whether a fall gathers speed: each third of the way down takes less time than the one before it. The heights are
    // one for each frame, from the first that falls to the last.
    public static bool Gathers(IReadOnlyList<float> heights)
    {
        float top = heights[0], drop = top - heights[^1];
        int[] reached = new int[3];
        for (int third = 0; third < 3; third++)
        {
            float mark = top - (drop * (third + 1) / 3f) + (drop * .02f);
            while (reached[third] < heights.Count - 1 && heights[reached[third]] > mark)
            {
                reached[third]++;
            }
        }

        return drop > 0f && reached[0] > reached[1] - reached[0] && reached[1] - reached[0] > reached[2] - reached[1];
    }

    // How far the points of the soles that stay on the ground go, each foot by the point that goes the least.
    public sealed class Slide(Vector3[] left, Vector3[] right)
    {
        private readonly Vector3[][] _before = [left, right];
        private readonly float[] _way = new float[2];
        private readonly int[] _frames = new int[2];

        public float Slipped => MathF.Max(_way[0], _way[1]);

        // The lowest point of either sole so far.
        public float Lowest { get; private set; }

        public Slide(ActorPose start)
            : this(MotionRig.Sole(start, true), MotionRig.Sole(start, false))
        {
        }

        public bool Add(ActorPose pose) => Add(MotionRig.Sole(pose, true), MotionRig.Sole(pose, false));

        // Whether any foot stands.
        public bool Add(Vector3[] left, Vector3[] right)
        {
            bool down = false;
            for (int foot = 0; foot < 2; foot++)
            {
                Vector3[] now = foot == 0 ? left : right;
                float least = float.PositiveInfinity;
                for (int point = 0; point < now.Length; point++)
                {
                    Lowest = MathF.Min(Lowest, now[point].Y);
                    if (now[point].Y < OnGround && _before[foot][point].Y < OnGround)
                    {
                        least = MathF.Min(least, (now[point] - _before[foot][point]).Xz.Length);
                    }
                }

                if (float.IsFinite(least))
                {
                    down = true;
                    _way[foot] += least;
                    _frames[foot]++;
                }

                _before[foot] = now;
            }

            return down;
        }

        // The share of the ground speed the worse planted foot slides with.
        public float Share(float speed, float seconds = 1f / 60f) => MathF.Max(
            _way[0] / MathF.Max(_frames[0] * speed * seconds, 1e-6f), _way[1] / MathF.Max(_frames[1] * speed * seconds, 1e-6f));
    }
}
