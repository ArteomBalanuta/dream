using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Everything motion keeps for one human actor. All arrays are made once, with the object, which is pooled.
internal sealed class HumanMotionState
{
    // At most this many poses are mixed in a cross-fade.
    public const int MostSources = 3;

    // The way the actor went since the last frame, and the clip of an action that has the legs. Not yet kept.
    public Vector3 Moved;
    public int LegsClip = -1;
    public float LegsSeconds;

    public HumanMotionState(IHumanClips clips, ActorKey actor)
    {
        Clips = clips;
        Pose = new ActorPose(actor, HumanJoints.Count, HumanJoints.Sockets.Length);
    }

    public IHumanClips Clips { get; }

    public ActorPose Pose { get; }

    // The stages work on these: a local turn for every joint and the pelvis as an offset from its rest.
    public Quaternion[] Turns { get; } = new Quaternion[HumanJoints.Count];

    public Vector3 Pelvis;

    // The blended pose before any layer: what a change during a fade starts from.
    public Quaternion[] Shown { get; } = new Quaternion[HumanJoints.Count];

    public Vector3 ShownPelvis;

    // The other side of a fade: the frozen shown pose, or room to sample the clip that fades out.
    public Quaternion[] From { get; } = new Quaternion[HumanJoints.Count];

    public Vector3 FromPelvis;

    // Joint turns and places in rig space, worked out from Turns.
    public Quaternion[] WorldTurns { get; } = new Quaternion[HumanJoints.Count];

    public Vector3[] WorldPlaces { get; } = new Vector3[HumanJoints.Count];

    // The frame's place in the life of this actor.
    public int Frame;
    public float Away;
    public bool Fresh = true;
    public string? Identity;
    public bool WasAlive;
    public Vector3 LastPosition;

    // Horizontal way the figure was drawn since the last frame, world units.
    public float Step;
    public float Speed;

    // How long the body has been slower than the speed at which the gait ends.
    public float SlowSeconds;

    public float Yaw;

    // The clips; -1 is the rest pose.
    public bool Moving;
    public int Clip = -1;
    public int FromClip = -1;
    public bool FromFrozen;
    public float FadeSeconds;
    public float FadeAge;
    public float GaitPhase;
    public float IdleSeconds;

    public int HitSerial;
    public float HitAge;
    public float HitFlash;

    // Feet, 0 left and 1 right: whether each stands, the time since its last contact, and a bit for each that landed.
    public bool[] Down { get; } = new bool[2];

    public float[] SinceContact { get; } = new float[2];

    public int Landed;

    public bool Fading => FadeAge < FadeSeconds;

    public bool IsGait(int clip) => clip >= 0 && Clips.Speed(clip) > 0f;

    // Where the clip that plays stands, as a fraction of it.
    public float Phase =>
        Clip < 0 ? 0f
        : IsGait(Clip) ? GaitPhase
        : ClipSeconds(Clip) / Clips.Length(Clip);

    public float ClipSeconds(int clip)
    {
        float length = Clips.Length(clip);
        return IsGait(clip) ? GaitPhase * length
            : Clips.Loops(clip) ? IdleSeconds % length
            : MathF.Min(IdleSeconds, length);
    }

    // Nothing of an earlier life of this object or actor stays.
    public void StartFresh()
    {
        Fresh = true;
        Moving = false;
        SlowSeconds = 0f;
        Clip = FromClip = -1;
        FromFrozen = false;
        FadeSeconds = FadeAge = 0f;
        GaitPhase = IdleSeconds = 0f;
        Yaw = 0f;
        HitFlash = 0f;
        SinceContact[0] = SinceContact[1] = float.PositiveInfinity;
    }

    // Each joint's turn and place from the local turns. A place is its rest place plus what the turns above it
    // move it by, so the rest pose comes out exactly.
    public void SolveChain()
    {
        for (int joint = 0; joint < HumanJoints.Count; joint++)
        {
            int parent = HumanJoints.Parents[joint];
            if (parent < 0)
            {
                WorldTurns[joint] = Turns[joint];
                WorldPlaces[joint] = HumanJoints.RestPositions[joint];
                continue;
            }

            Vector3 offset = HumanJoints.RestPositions[joint] - HumanJoints.RestPositions[parent];
            Vector3 moved = WorldPlaces[parent] - HumanJoints.RestPositions[parent];
            moved += Vector3.Transform(offset, WorldTurns[parent]) - offset;
            if (joint == PelvisJoint)
            {
                moved += Vector3.Transform(Pelvis, WorldTurns[parent]);
            }

            WorldTurns[joint] = WorldTurns[parent] * Turns[joint];
            WorldPlaces[joint] = HumanJoints.RestPositions[joint] + moved;
        }
    }

    private static readonly int PelvisJoint = HumanJoints.IndexOf(HumanJoints.Pelvis);
}
