using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// How far the sum of a clip and the layers on it may turn a joint: jointRange of clip_format.json.
internal static class JointLimits
{
    private static readonly (JointRange Range, float Side, bool Ranged)[] Ranges =
    [
        .. HumanJoints.Names.Select(name =>
        {
            bool left = name.EndsWith("-l", StringComparison.Ordinal), right = name.EndsWith("-r", StringComparison.Ordinal);
            bool ranged = HumanClipLibrary.JointRanges.TryGetValue(left || right ? name[..^2] : name, out JointRange range);
            return (range, right ? -1f : 1f, ranged);
        }),
    ];

    private static readonly bool[] Forearms =
        [.. HumanJoints.Names.Select(name => name is HumanJoints.ForearmL or HumanJoints.ForearmR)];

    private static readonly int Spine1 = HumanJoints.IndexOf(HumanJoints.Spine1);
    private static readonly int Spine2 = HumanJoints.IndexOf(HumanJoints.Spine2);

    public static bool IsForearm(int joint) => Forearms[joint];

    // The two spine joints together twist and bend no further than a clip may: what is over is taken off both alike.
    public static void ClampSpine(Quaternion[] turns)
    {
        (float lowerFlex, float lowerSide, float lowerTwist) = Rotations.SwingTwist(turns[Spine1]);
        (float upperFlex, float upperSide, float upperTwist) = Rotations.SwingTwist(turns[Spine2]);
        float twist = lowerTwist + upperTwist;
        float over = (twist - Math.Clamp(twist, -(float)HumanClipLibrary.SpineTwist, (float)HumanClipLibrary.SpineTwist)) / 2f;
        float bend = new Vector2(lowerFlex + upperFlex, lowerSide + upperSide).Length;
        float kept = bend > (float)HumanClipLibrary.SpineBend ? (float)HumanClipLibrary.SpineBend / bend : 1f;
        if (over == 0f && kept == 1f)
        {
            return;
        }

        turns[Spine1] = Rotations.FromSwingTwist(lowerFlex * kept, lowerSide * kept, lowerTwist - over);
        turns[Spine2] = Rotations.FromSwingTwist(upperFlex * kept, upperSide * kept, upperTwist - over);
    }

    public static Quaternion Clamp(int joint, Quaternion turn)
    {
        (JointRange range, float sign, bool ranged) = Ranges[joint];
        if (!ranged)
        {
            return turn;
        }

        (float flex, float side, float twist) = Rotations.SwingTwist(turn);
        float keptFlex = Math.Clamp(flex, range.FlexMin, range.FlexMax);
        float keptSide = sign * Math.Clamp(sign * side, range.SideMin, range.SideMax);
        float keptTwist = sign * Math.Clamp(sign * twist, range.TwistMin, range.TwistMax);
        return keptFlex == flex && keptSide == side && keptTwist == twist
            ? turn
            : Rotations.FromSwingTwist(keptFlex, keptSide, keptTwist);
    }
}
