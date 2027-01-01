using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Turns given to the joints of the trunk in the figure's own axes, whatever the joints above them do. Arms and legs
// go along with the joint they hang on.
internal static class Trunk
{
    public const int Count = 5;

    private static readonly int[] Joints =
        [.. ((string[])[HumanJoints.Pelvis, HumanJoints.Spine1, HumanJoints.Spine2, HumanJoints.Neck, HumanJoints.Head]).Select(HumanJoints.IndexOf)];

    // One turn for each of pelvis, both spine joints, neck and head, put in front of its turn in the rig.
    public static void Turn(HumanMotionState state, ReadOnlySpan<Quaternion> more)
    {
        Quaternion above = Quaternion.Identity, aboveNow = Quaternion.Identity;
        for (int i = 0; i < Count; i++)
        {
            int joint = Joints[i];
            above *= state.Turns[joint];
            Quaternion now = more[i] * above;
            state.Turns[joint] = (Rotations.Inverse(aboveNow) * now).Normalized();
            aboveNow = now;
        }
    }

    public static void Clamp(HumanMotionState state)
    {
        foreach (int joint in Joints)
        {
            state.Turns[joint] = JointLimits.Clamp(joint, state.Turns[joint]);
        }

        JointLimits.ClampSpine(state.Turns);
    }
}
