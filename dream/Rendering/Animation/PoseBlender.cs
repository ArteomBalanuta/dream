using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 2 of a frame: cross-fades of whole poses. The arms come after the body, which gives overlap and keeps an
// elbow from snapping.
internal static class PoseBlender
{
    // The rows of "blends" in contracts/clip_format.json; a test compares them.
    public const float GaitSeconds = .25f;
    public const float IdleToGaitSeconds = .2f;
    public const float GaitToIdleSeconds = .2f;
    public const float IdleToGaitPhase = .67f;
    public const float IdleToGaitRightPhase = .17f;
    public const float ReversalSeconds = .25f;
    public const float ReversalDegrees = 100f;
    public const float LandingRunSeconds = .16f;
    public const float LandingRunPhase = .02f;
    public const float TakeOffSeconds = .18f;
    public const float FallSeconds = .2f;
    public const float LandingSeconds = .12f;
    public const float LandingOutSeconds = .2f;
    public const float DeathSeconds = .18f;

    // How much longer a fade takes for the arms.
    public const float ArmFade = 1.7f;

    // Arms take the gait of their own speed from this difference on, world units per second.
    private const float ArmsApart = .02f;

    // An arm turns at most this fast, which no clip of a movement does: a speed that jumps would whip it. Out of it comes
    // what a reaction to a hit turns the arm by on top; the least is left to the movement.
    private const float FastestArm = 11f * 60f * MathF.PI / 180f, LeastArm = 2f * 60f * MathF.PI / 180f;

    private static readonly int ForearmL = HumanJoints.IndexOf(HumanJoints.ForearmL);
    private static readonly int ForearmR = HumanJoints.IndexOf(HumanJoints.ForearmR);

    private static readonly bool[] Arms =
    [
        .. HumanJoints.Names.Select(name => ((string[])["clavicle-", "upperarm-", "forearm-", "hand-", "fingers-"])
            .Any(arm => name.StartsWith(arm, StringComparison.Ordinal))),
    ];

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        DropFaded(state);
        for (int i = 0; i < state.SourceCount; i++)
        {
            ref PoseSource source = ref state.Sources[i];
            bool newest = i == state.SourceCount - 1;
            Quaternion[] turns = newest ? state.Newest : state.Scratch;
            Sample(state, in source, turns, out Vector3 pelvis);
            if (newest)
            {
                state.NewestPelvis = pelvis;
            }

            if (i == 0)
            {
                turns.CopyTo(state.Turns, 0);
                state.Pelvis = pelvis;
                continue;
            }

            float body = Weight(in source), arms = ArmWeight(in source);
            for (int joint = 0; joint < turns.Length; joint++)
            {
                state.Turns[joint] = Rotations.Between(state.Turns[joint], turns[joint], Arms[joint] ? arms : body);
            }

            state.Pelvis = Vector3.Lerp(state.Pelvis, pelvis, body);
        }

        // Two bent and twisted elbows mix to one with a little bend to the side, which an elbow has none of.
        state.Turns[ForearmL] = JointLimits.Clamp(ForearmL, state.Turns[ForearmL]);
        state.Turns[ForearmR] = JointLimits.Clamp(ForearmR, state.Turns[ForearmR]);
        HoldTheArms(state, seconds);
        state.Turns.CopyTo(state.Shown, 0);
        state.ShownPelvis = state.Pelvis;
    }

    private static void HoldTheArms(HumanMotionState state, float seconds)
    {
        bool struck = state.HitClip >= 0;
        if (struck)
        {
            // The hit layer comes later and plays this step of its clip.
            state.Clips.Sample(state.HitClip, state.HitClipAge, state.Scratch, out _);
            state.Clips.Sample(state.HitClip, state.HitClipAge + seconds, state.Scratch2, out _);
        }

        for (int joint = 0; joint < Arms.Length && !state.Fresh; joint++)
        {
            if (!Arms[joint])
            {
                continue;
            }

            float most = FastestArm * seconds;
            most = struck ? MathF.Max(most - Angle(state.Scratch[joint], state.Scratch2[joint]), LeastArm * seconds) : most;
            float asked = Angle(state.Shown[joint], state.Turns[joint]);
            if (asked > most)
            {
                state.Turns[joint] = Rotations.Between(state.Shown[joint], state.Turns[joint], most / asked);
            }
        }
    }

    private static float Angle(Quaternion from, Quaternion to) => Rotations.ToVector(to * Rotations.Inverse(from)).Length;

    // How much of a source is shown over those before it, smoothstep over the fade.
    public static float Weight(in PoseSource source) =>
        source.Fade <= 0f ? 1f : Rotations.Smoothstep(source.Age / source.Fade);

    private static float ArmWeight(in PoseSource source) =>
        source.Fade <= 0f ? 1f : Rotations.Smoothstep(source.Age / (source.Fade * ArmFade));

    // The pose of one source. It changes nothing else, so a stage may also ask for another moment of it.
    public static void Sample(HumanMotionState state, in PoseSource source, Quaternion[] turns, out Vector3 pelvis)
    {
        switch (source.Move)
        {
            case BodyMove.Held:
                state.Held.CopyTo(turns, 0);
                pelvis = state.HeldPelvis;
                return;
            case BodyMove.Gait:
                SampleGait(state, in source, turns, out pelvis);
                return;
            case BodyMove.Rest:
                Array.Fill(turns, Quaternion.Identity);
                pelvis = Vector3.Zero;
                return;
            default:
                state.Clips.Sample(source.Clip, source.Seconds, turns, out pelvis);
                return;
        }
    }

    private static void SampleGait(HumanMotionState state, in PoseSource gait, Quaternion[] turns, out Vector3 pelvis)
    {
        SampleAt(state, gait.Clip, gait.Phase, turns, out pelvis);
        Mix(state, in gait, turns, ref pelvis, arms: false);
        if (MathF.Abs(state.ArmSpeed - state.LegSpeed) <= ArmsApart)
        {
            return;
        }

        // The same stride once more, as the arms' own speed has it.
        PoseSource armed = gait;
        (armed.Clip, armed.Faster, armed.Share) = state.Moves.Pair(gait.Sector, state.ArmSpeed);
        SampleAt(state, armed.Clip, armed.Phase, state.Scratch2, out _);
        for (int joint = 0; joint < turns.Length; joint++)
        {
            turns[joint] = Arms[joint] ? state.Scratch2[joint] : turns[joint];
        }

        Mix(state, in armed, turns, ref pelvis, arms: true);
    }

    // Blends the faster neighbour in, into the arms alone or into everything.
    private static void Mix(HumanMotionState state, in PoseSource gait, Quaternion[] turns, ref Vector3 pelvis, bool arms)
    {
        if (gait.Share <= 0f)
        {
            return;
        }

        SampleAt(state, gait.Faster, gait.Phase, state.Scratch2, out Vector3 faster);
        for (int joint = 0; joint < turns.Length; joint++)
        {
            if (!arms || Arms[joint])
            {
                turns[joint] = Rotations.Between(turns[joint], state.Scratch2[joint], gait.Share);
            }
        }

        if (!arms)
        {
            pelvis = Vector3.Lerp(pelvis, faster, gait.Share);
        }
    }

    private static void SampleAt(HumanMotionState state, int clip, float phase, Quaternion[] turns, out Vector3 pelvis) =>
        state.Clips.Sample(clip, (phase + state.Clips.Landing(clip)) % 1f * state.Clips.Length(clip), turns, out pelvis);

    // What lies under a finished fade is no longer seen.
    private static void DropFaded(HumanMotionState state)
    {
        int first = 0;
        for (int i = 1; i < state.SourceCount; i++)
        {
            if (ArmWeight(in state.Sources[i]) >= 1f)
            {
                first = i;
            }
        }

        if (first > 0)
        {
            Array.Copy(state.Sources, first, state.Sources, 0, state.SourceCount - first);
            state.SourceCount -= first;
        }
    }
}
