using Dream.Rendering.Contracts;
using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// Everything motion keeps for one human actor. All arrays are made once, with the object, which is pooled.
internal sealed class HumanMotionState
{
    // At most this many poses are mixed in a cross-fade; a further change goes on from the pose that is shown.
    public const int MostSources = 3;

    public HumanMotionState(IHumanClips clips, ActorKey actor, MoveClips? moves = null)
    {
        Clips = clips;
        Moves = moves ?? new MoveClips(clips);
        Pose = new ActorPose(actor, HumanJoints.Count, HumanJoints.Sockets.Length);
    }

    public IHumanClips Clips { get; }

    public MoveClips Moves { get; }

    public ActorPose Pose { get; }

    public ClothState Cloth { get; } = new();

    // The stages work on these: a local turn for every joint and the pelvis as an offset from its rest.
    public Quaternion[] Turns { get; } = new Quaternion[HumanJoints.Count];

    public Vector3 Pelvis;

    // The blended pose before any layer: what a change goes on from when too many fades run.
    public Quaternion[] Shown { get; } = new Quaternion[HumanJoints.Count];

    public Vector3 ShownPelvis;

    public Quaternion[] Held { get; } = new Quaternion[HumanJoints.Count];

    public Vector3 HeldPelvis;

    // The newest clip alone: the feet follow it, never a mixture.
    public Quaternion[] Newest { get; } = new Quaternion[HumanJoints.Count];

    public Vector3 NewestPelvis;

    // Room for a stage to sample a clip into.
    public Quaternion[] Scratch { get; } = new Quaternion[HumanJoints.Count];

    public Quaternion[] Scratch2 { get; } = new Quaternion[HumanJoints.Count];

    // Joint turns and places in rig space, worked out from Turns.
    public Quaternion[] WorldTurns { get; } = new Quaternion[HumanJoints.Count];

    public Vector3[] WorldPlaces { get; } = new Vector3[HumanJoints.Count];

    // The frame's place in the life of this actor.
    public int Frame;
    public float Away;
    public float Seconds;
    public bool Fresh = true;
    public string? Identity;
    public bool WasAlive;
    public Vector3 LastPosition;

    // Horizontal way the figure was drawn since the last frame, world units.
    public float Step;

    // The same with the height, in rig units: what feet and cloth stay behind by. A correction faster than 6 units/s
    // is left out, so that they go along with it. Zero after a fresh start.
    public Vector3 Moved;

    // Way of the drawn body that the stride has not covered yet: a body that moves once a tick is drawn in jumps.
    public float OwedStride;

    // -1, or the clip of an action that has the legs, and its time. The action sets and clears it.
    public int LegsClip = -1;
    public float LegsSeconds;
    public float Speed;

    // The speed as legs and arms follow it, and the highest of late.
    public float LegSpeed;
    public float ArmSpeed;
    public float RecentSpeed;

    // How long the body has been slower than the speed at which the gait ends.
    public float SlowSeconds;

    // The yaw as drawn, and what it turned in this frame.
    public float Yaw;
    public float YawStep;

    // How far the hips still face behind the figure, radians.
    public float HipLag;

    // The poses of the cross-fade, oldest first; whether the newest one began in this frame.
    public PoseSource[] Sources { get; } = new PoseSource[MostSources];

    public int SourceCount;
    public bool Changed;

    public bool Moving;
    public bool Airborne;
    public float AirSeconds;

    // The way the body travels, as a yaw in the world, and whether it has one.
    public float TravelYaw;
    public float StrideTurn;

    // Of the idle that stands: since the last movement or action, and when the next variation comes.
    public float CalmSeconds;
    public float VariationAfter;
    public uint Random;
    public int ActionSerials;

    // Lean.
    public Vector3 LastVelocity;
    public Vector2 Acceleration;

    public OverlayRun[] Overlays { get; } = new OverlayRun[6];

    public int HitSerial;
    public float HitAge;
    public float HitFlash;
    public int HitClip = -1;
    public float HitClipAge;
    public int LastHitClip = -1;
    public float LastHitClipAge;
    public Vector3 HitFrom;

    // Feet, 0 left and 1 right.
    public FootState[] Feet { get; } = new FootState[2];

    public float PelvisLag;
    public Vector2 PelvisShift;
    public float PelvisDrop;

    // The height of the pelvis as the last frame had it: a fall never raises it.
    public float PelvisHeight = float.PositiveInfinity;

    // How high above the ground the newest clip has the foot it stands on.
    public float Hang;
    public Settle PushOff;
    public float PushOffAge;

    // Whether each foot stood, the time since its last contact, and a bit for each that landed.
    public bool[] Down { get; } = new bool[2];

    public float[] SinceContact { get; } = new float[2];

    public int Landed;

    public ref PoseSource Now => ref Sources[SourceCount - 1];

    public bool IsGait(int clip) => clip >= 0 && Clips.Speed(clip) > 0f;

    // The clip that is shown most by the newest source, its phase and its rate, for the report.
    public int ReportedClip => Now.Move == BodyMove.Gait && Now.Share >= .5f ? Now.Faster : Now.Clip;

    public float ReportedPhase
    {
        get
        {
            ref PoseSource now = ref Now;
            int clip = ReportedClip;
            return clip < 0 ? 0f
                : now.Move == BodyMove.Gait ? (now.Phase + Clips.Landing(clip)) % 1f
                : Clips.Length(clip) is var length and > 0f ? now.Seconds / length : 0f;
        }
    }

    public float ReportedRate
    {
        get
        {
            ref PoseSource now = ref Now;
            return now.Move == BodyMove.Gait ? Speed / GaitSpeed(in now) : now.Clip < 0 ? 0f : 1f;
        }
    }

    // World units per second of a mixed gait, and the seconds of its cycle at that speed.
    public float GaitSpeed(in PoseSource gait) =>
        MathHelper.Lerp(Clips.Speed(gait.Clip), Clips.Speed(gait.Faster), gait.Share);

    // World units of one cycle.
    public float Stride(in PoseSource gait) => MathHelper.Lerp(
        Clips.Speed(gait.Clip) * Clips.Length(gait.Clip), Clips.Speed(gait.Faster) * Clips.Length(gait.Faster), gait.Share);

    public float StanceShare(in PoseSource gait) =>
        MathHelper.Lerp(Clips.StanceShare(gait.Clip), Clips.StanceShare(gait.Faster), gait.Share);

    // Adds a source and the fade to it. Without one before it, it is there at once.
    public void Start(in PoseSource source, float fade)
    {
        if (SourceCount == MostSources)
        {
            Shown.CopyTo(Held, 0);
            HeldPelvis = ShownPelvis;
            Sources[0] = new PoseSource { Move = BodyMove.Held, Clip = -1, Faster = -1 };
            SourceCount = 1;
        }

        Sources[SourceCount] = source;
        Sources[SourceCount].Age = 0f;
        Sources[SourceCount].Fade = SourceCount == 0 ? 0f : fade;
        SourceCount++;
        Changed = true;
    }

    // Plays an additive clip once. Heading is the yaw in the world its +Z points to; without one it goes with the
    // figure. A run of the same clip, or of the one it answers, makes way for it.
    public void Play(int clip, float weight, float? heading = null, int instead = -1, bool followsSpeed = false)
    {
        int free = -1;
        for (int i = 0; i < Overlays.Length; i++)
        {
            ref OverlayRun run = ref Overlays[i];
            if (!run.Active)
            {
                free = i;
            }
            else if (run.Clip == clip || run.Clip == instead)
            {
                run.Leaving = true;
            }
        }

        if (clip >= 0 && free >= 0)
        {
            Overlays[free] = new OverlayRun
            {
                Active = true, Clip = clip, Weight = weight, FollowsSpeed = followsSpeed, Presence = 1f,
                InTheWorld = heading is not null, Heading = heading ?? 0f,
            };
        }
    }

    // Nothing of an earlier life of this object or actor stays.
    public void StartFresh()
    {
        Fresh = true;
        Moving = Airborne = Changed = false;
        SourceCount = 0;
        OwedStride = LegsSeconds = 0f;
        LegsClip = -1;
        ActionSerials = 0;
        HitAge = HitClipAge = LastHitClipAge = float.PositiveInfinity;
        Down[0] = Down[1] = false;
        Landed = 0;
        SlowSeconds = AirSeconds = CalmSeconds = 0f;
        LegSpeed = ArmSpeed = RecentSpeed = 0f;
        Yaw = YawStep = HipLag = TravelYaw = StrideTurn = 0f;
        LastVelocity = Moved = Vector3.Zero;
        Acceleration = PelvisShift = Vector2.Zero;
        PelvisLag = PelvisDrop = Hang = 0f;
        PelvisHeight = float.PositiveInfinity;
        PushOff = default;
        HitFlash = 0f;
        HitClip = LastHitClip = -1;
        HitFrom = Vector3.Zero;
        Cloth.Reset();
        Array.Clear(Overlays);
        Array.Clear(Feet);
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

// One additive clip on its way through.
internal struct OverlayRun
{
    public bool Active;
    public int Clip;
    public float Age;
    public float Weight;

    // A yaw in the world, or from the facing.
    public float Heading;
    public bool InTheWorld;

    // The weight grows with the speed the figure reaches.
    public bool FollowsSpeed;

    // Another run took its place: it fades out.
    public bool Leaving;
    public float Presence;
}
