using OpenTK.Mathematics;

namespace Dream.Rendering.Animation;

// What the foot stage keeps of one foot between frames. Places are in rig units from the actor's place on the ground
// along the axes of the world: they do not turn with the figure, and its steps are taken off them.
internal struct FootState
{
    public bool Known;
    public bool Planted;

    // On its way to the place of a landing, still in the air; and come down from there in this frame.
    public bool Landing;
    public bool Landed;

    // The foot as it was shown last: ankle, turn, angle of the toes, and the speed of the ankle.
    public Vector3 Ankle;
    public Quaternion Turn;
    public float Toe;
    public Vector3 Speed;

    // As the newest clip had it last.
    public Vector3 ClipAnkle;
    public Quaternion ClipTurn;
    public float ClipToe;

    // Where a planted foot stands: the point it rolls on, heel or ball, and its yaw.
    public Vector3 Lock;
    public float LockYaw;
    public bool OnHeel;

    // Differences from the clip on their way to zero, and the time since they set out.
    public Settle Place;
    public Settle Spin;
    public Settle ToeTurn;
    public float SettleAge;

    // A foot that the velocity leads (legs: led). In the air: where it left the ground and where it will land, the yaw
    // it left with, how long it has flown and the time in the clip at which it lands.
    public bool Led;
    public Vector3 LedFrom;
    public Vector3 LedTo;
    public float LedYaw;
    public float LedFlown;
    public float LedLandsAt;

    // How much longer than the way to its contact the foot was given at the start.
    public float Slack;

    // Since the foot was planted or lifted.
    public float Age;

    // Height of a step on the spot; whether the foot in the air was sent to another place than the clip's, and the
    // clearance and speed that go with that.
    public float Arch;
    public bool Sent;
    public float Clearance;
    public float Pace;

    // The heel raised because the leg does not reach, and what the leg is still short of.
    public float HeelRise;
    public float Short;

    // The knee's turn about the vertical away from the clip's, what is left from the clip before with its age, and the
    // axis it bends on as shown last.
    public float KneeTurn;
    public Settle KneeSpin;
    public float KneeAge;
    public Vector3 KneeAxis;

    // The knee's bend as shown last and as the clip had it; whether there was a frame before.
    public float Bend;
    public float ClipBend;
    public bool Bent;

    // The leg's joints as shown last, and whether they could not follow.
    public LegTurns Shown;
    public bool Held;

    // Since the last change of movement or speed.
    public float ChangeAge;

    // The movement and the speed of the last frame, and those before the last change with the time since.
    public PoseSource Last;
    public float LastSpeed;
    public PoseSource Former;
    public float FormerSpeed;
    public float FormerAge;
}
