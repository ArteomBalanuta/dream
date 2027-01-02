using Dream.Rendering.Contracts;

namespace Dream.Rendering.Animation;

// Stage 5 of a frame: the additive clips of starting, stopping, landing on the run and turning on the spot.
internal static class OverlayLayer
{
    // In which a clip makes way for the next one.
    private const float LeaveSeconds = .12f;

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        foreach (ref OverlayRun run in state.Overlays.AsSpan())
        {
            if (!run.Active)
            {
                continue;
            }

            run.Age += seconds;
            run.Presence -= run.Leaving || state.Airborne || !inputs.IsAlive ? seconds / LeaveSeconds : 0f;
            if (run.Presence <= 0f || run.Age >= state.Clips.Length(run.Clip))
            {
                run = default;
                continue;
            }

            if (run.FollowsSpeed)
            {
                run.Weight = MathF.Max(run.Weight, LocomotionSelector.PushOf(state.LegSpeed));
            }

            AdditiveClip.Add(
                state, run.Clip, run.Age, run.Weight * Rotations.Smoothstep(run.Presence),
                run.InTheWorld ? Rotations.Wrap(run.Heading - state.Yaw) : run.Heading);
        }
    }
}
