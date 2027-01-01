using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Stage 9 of a frame: the pelvis moves up or down until the lowest sole stands on the ground. There is no
// foot lock and no leg IK yet.
internal static class FootSolver
{
    // Heel, inner ball, outer ball and tip of the left boot at rest, rig units; the right one mirrors x.
    private static readonly (int Joint, Vector3 Offset)[] Soles = Sole();

    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        state.SolveChain();
        float lowest = float.PositiveInfinity;
        foreach ((int joint, Vector3 offset) in Soles)
        {
            lowest = MathF.Min(lowest, state.WorldPlaces[joint].Y + Vector3.Transform(offset, state.WorldTurns[joint]).Y);
        }

        state.Pelvis.Y -= lowest;
    }

    private static (int, Vector3)[] Sole()
    {
        List<(int, Vector3)> points = [];
        foreach ((string foot, string toe, float side) in ((string, string, float)[])
            [(HumanJoints.FootL, HumanJoints.ToeL, 1f), (HumanJoints.FootR, HumanJoints.ToeR, -1f)])
        {
            foreach ((string name, float x, float z) in ((string, float, float)[])
                [(foot, .155f, -.08f), (toe, .12f, .13f), (toe, .215f, .13f), (toe, .17f, .18f)])
            {
                int joint = HumanJoints.IndexOf(name);
                points.Add((joint, new Vector3(side * x, 0f, z) - HumanJoints.RestPositions[joint]));
            }
        }

        return [.. points];
    }
}
