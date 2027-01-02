using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 3 of a frame: pelvis and legs turned from the gait's own direction to the way of travel, while the spine takes
// it back, so that the chest keeps the aim. Hips that lag behind a new facing are turned alike. The feet follow the whole turn, the pelvis only as far as the spine can.
internal static class StrideTurn
{
    public const float Most = 50f * MathF.PI / 180f;

    // 5 degrees in a frame of 60 Hz. The blend and the lean turn the pelvis too: with 9 a jump of speed and way together
    // turned it by 15 more than any gait does.
    private const float FastestPerSecond = 300f * MathF.PI / 180f;

    // The travel belongs to another sector; the turn goes home.
    private const float Foreign = 100f * MathF.PI / 180f;

    // The share of the turn the lower spine joint keeps.
    private const float LowerSpine = .5f;

    private static readonly int Spine1 = HumanJoints.IndexOf(HumanJoints.Spine1);
    private static readonly int Spine2 = HumanJoints.IndexOf(HumanJoints.Spine2);

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        float travel = Rotations.Wrap(state.TravelYaw - state.Yaw), turn = 0f;
        for (int i = 0; i < state.SourceCount; i++)
        {
            ref PoseSource source = ref state.Sources[i];
            if (source.Move == BodyMove.Gait && state.Moving)
            {
                float wanted = Wanted(travel, Rotations.Radians(state.Clips.Direction(source.Clip)));
                source.Turn += Math.Clamp(wanted - source.Turn, -FastestPerSecond * seconds, FastestPerSecond * seconds);
            }

            turn = i == 0 ? source.Turn : MathHelper.Lerp(turn, source.Turn, PoseBlender.Weight(in source));
        }

        state.StrideTurn = turn;

        // Hips that are still on their way to a new facing turn the same way.
        turn += state.HipLag;
        if (turn == 0f)
        {
            return;
        }

        turn = WithinTheSpine(state, turn);
        Quaternion whole = Rotations.AboutY(turn);
        Trunk.Turn(state,
        [
            whole, Rotations.AboutY(turn * LowerSpine), Quaternion.Identity, Quaternion.Identity, Quaternion.Identity,
        ]);
        state.Pelvis = Rotations.Rotate(whole, state.Pelvis);
    }

    public static float Wanted(float travel, float direction)
    {
        float turn = Rotations.Wrap(travel - direction);
        return MathF.Abs(turn) < Foreign ? Math.Clamp(turn, -Most, Most) : 0f;
    }

    // Each spine joint gives back its share of the turn and has its twist already: what is left of its range.
    private static float WithinTheSpine(HumanMotionState state, float turn)
    {
        JointRange range = HumanClipLibrary.JointRanges[HumanJoints.Spine1];
        float lower = Rotations.SwingTwist(state.Turns[Spine1]).Twist, upper = Rotations.SwingTwist(state.Turns[Spine2]).Twist;
        float most = MathF.Min((lower - range.TwistMin) / (1f - LowerSpine), (upper - range.TwistMin) / LowerSpine);
        float least = MathF.Max((lower - range.TwistMax) / (1f - LowerSpine), (upper - range.TwistMax) / LowerSpine);
        // Together the two give back the whole turn, out of what they may twist together.
        float together = (float)HumanClipLibrary.SpineTwist;
        most = MathF.Min(most, lower + upper + together);
        least = MathF.Max(least, lower + upper - together);
        return Math.Clamp(turn, Rotations.Radians(MathF.Min(least, 0f)), Rotations.Radians(MathF.Max(most, 0f)));
    }
}
