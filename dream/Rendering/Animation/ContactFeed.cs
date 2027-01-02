using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// A foot that landed in the newest frame. Turning or stepping on the spot, its speed is that of the body: none.
internal readonly record struct FootContact(ActorKey Actor, int Foot, Vector3 Position, float Speed);

// The feet that landed in the newest frame, for the footsteps.
internal sealed class ContactFeed
{
    private const float SoonestAgain = .12f;
    private const float LeastWeight = .5f;

    // A foot on its way down is seen to land once its sole is this near the ground, a little before it is planted.
    private const float SeenToLand = .0112f * HumanFigure.RestHeight / HumanFigure.TargetWorldHeight;

    private static readonly int[] Feet = [HumanJoints.IndexOf(HumanJoints.FootL), HumanJoints.IndexOf(HumanJoints.FootR)];

    private FootContact[] _contacts = new FootContact[32];
    private int _count;

    public ReadOnlySpan<FootContact> Contacts => _contacts.AsSpan(0, _count);

    // Marks in the state the feet that are seen to land in this frame, as the foot stage shows them, and can be heard.
    public static void Apply(HumanMotionState state, in ActorMotionInputs inputs, float seconds)
    {
        state.Landed = 0;
        bool quiet = state.Fresh || !inputs.Grounded || !inputs.IsAlive || state.Airborne
            || (state.Now.Move == BodyMove.Gait && PoseBlender.Weight(in state.Now) < LeastWeight && state.SourceCount > 1);
        for (int foot = 0; foot < Feet.Length; foot++)
        {
            state.SinceContact[foot] += seconds;
            bool down = state.Now.Move == BodyMove.Rest || state.Feet[foot].Planted || Lands(state, foot);
            if (down && !state.Down[foot] && !quiet && state.SinceContact[foot] >= SoonestAgain)
            {
                state.Landed |= 1 << foot;
                state.SinceContact[foot] = 0f;
            }

            state.Down[foot] = down;
        }
    }

    private static bool Lands(HumanMotionState state, int foot)
    {
        FootState own = state.Feet[foot];
        return state.Now.Move == BodyMove.Gait && own.Speed.Y < 0f
            && Leg.Both[foot].Lowest(own.Ankle, own.Turn, own.Toe) <= SeenToLand;
    }

    public void Clear() => _count = 0;

    public void Collect(HumanMotionState state)
    {
        for (int foot = 0; foot < Feet.Length; foot++)
        {
            if ((state.Landed & (1 << foot)) == 0)
            {
                continue;
            }

            if (_count == _contacts.Length)
            {
                Array.Resize(ref _contacts, _count * 2);
            }

            Vector3 place = Vector3.TransformPosition(state.Pose.Joints[Feet[foot]].Row3.Xyz, state.Pose.ModelMatrix);
            _contacts[_count++] = new FootContact(state.Pose.Actor, foot, place, state.Speed);
        }
    }
}
