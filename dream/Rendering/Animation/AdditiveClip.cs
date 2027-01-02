using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Lays what an additive clip adds over the pose. It leaves the legs alone: they follow the pelvis by the foot stage.
internal static class AdditiveClip
{
    private static readonly int[] Trunk =
        [.. ((string[])[HumanJoints.Pelvis, HumanJoints.Spine1, HumanJoints.Spine2, HumanJoints.Neck, HumanJoints.Head]).Select(HumanJoints.IndexOf)];

    private static readonly int[] Arms =
    [
        .. ((string[])
        [
            HumanJoints.ClavicleL, HumanJoints.UpperarmL, HumanJoints.ForearmL, HumanJoints.HandL,
            HumanJoints.ClavicleR, HumanJoints.UpperarmR, HumanJoints.ForearmR, HumanJoints.HandR,
        ]).Select(HumanJoints.IndexOf),
    ];

    // Heading is the way the clip's +Z points, from the facing. The sum stays within the joints' limits.
    public static void Add(HumanMotionState state, int clip, float seconds, float weight, float heading)
    {
        if (clip < 0 || weight <= 0f)
        {
            return;
        }

        Quaternion[] added = state.Scratch;
        state.Clips.Sample(clip, seconds, added, out Vector3 pelvis);
        Quaternion above = Quaternion.Identity;
        foreach (int joint in Trunk)
        {
            // A joint of the trunk is given in the figure's own axes: a strafe turns the hips by half a right angle,
            // and a blow from the front still throws the chest back.
            Quaternion turn = state.Turns[joint];
            Quaternion world = above * turn;
            Quaternion way = Rotations.AboutY(heading - YawOf(world));
            Quaternion more = Rotations.Between(Quaternion.Identity, added[joint], weight);
            state.Turns[joint] = JointLimits.Clamp(joint, turn * way * more * Rotations.Inverse(way));
            above *= state.Turns[joint];
        }

        foreach (int joint in Arms)
        {
            Quaternion turn = state.Turns[joint];
            if (JointLimits.IsForearm(joint))
            {
                (float flex, _, float twist) = Rotations.SwingTwist(turn);
                (float moreFlex, _, float moreTwist) = Rotations.SwingTwist(added[joint]);
                turn = Rotations.FromSwingTwist(flex + (weight * moreFlex), 0f, twist + (weight * moreTwist));
            }
            else
            {
                turn *= Rotations.Between(Quaternion.Identity, added[joint], weight);
            }

            state.Turns[joint] = JointLimits.Clamp(joint, turn);
        }

        JointLimits.ClampSpine(state.Turns);
        state.Pelvis += Rotations.Rotate(Rotations.AboutY(heading), pelvis) * weight;
    }

    private static float YawOf(Quaternion turn)
    {
        Vector3 forward = Rotations.Rotate(turn, Vector3.UnitZ);
        return MathF.Atan2(forward.X, forward.Z);
    }
}
