using Dream.Rendering.Contracts;

namespace Dream.Rendering.Animation;

// Stage 11 of a frame: the cloth chains. Without cloth to wear, or without any clip to stand in, they stay at rest
// and the next frame that has both hangs them anew.
internal static class ClothSolver
{
    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        if (!inputs.WearsCloth || state.ReportedClip < 0)
        {
            state.Cloth.Reset();
            return;
        }

        // The layers turned joints since the chain was solved last.
        state.SolveChain();
        ClothFrame frame = new()
        {
            Yaw = state.Yaw,
            Moved = state.Moved,
            Velocity = inputs.Velocity,
            WorldTurns = state.WorldTurns,
            WorldPlaces = state.WorldPlaces,
        };
        ClothSim.Advance(state.Cloth, in frame, seconds, state.Turns);
    }
}
