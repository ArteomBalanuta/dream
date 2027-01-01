using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// What motion asks of the human clips. A foot is 0 left, 1 right.
internal interface IHumanClips
{
    // Clips still loading.
    int Pending { get; }

    // After the clip's fallbacks; -1 when there is none, or it has not loaded yet.
    int Find(string name);

    string NameOf(int clip);

    // Seconds.
    float Length(int clip);

    // World units per second; 0 for a clip that is no gait.
    float Speed(int clip);

    // Degrees from the facing, positive to the left; 0 for a clip that is no gait.
    float Direction(int clip) => 0f;

    // The phase at which the left foot of a gait lands; the right one lands half a cycle later.
    float Landing(int clip) => 0f;

    // The share of a gait's cycle each foot stands.
    float StanceShare(int clip) => .625f;

    // legs: led. The planted foot stays in the world and the velocity leads the next landing.
    bool LegsLed(int clip) => false;

    bool Loops(int clip);

    // Whether the foot stands at this phase of the clip, a foot the clip does not name included.
    bool InContact(int clip, int foot, float phase);

    // Writes the local turn of every joint of HumanJoints, the identity for a joint without a key, and the
    // pelvis as an offset from its rest position. An additive clip writes what it adds to its first key.
    void Sample(int clip, float seconds, Span<Quaternion> turns, out Vector3 pelvis);
}
