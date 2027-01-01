using BulletSharp;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Physics;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using OpenTK.Mathematics;
using Xunit;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Simulation.SkillMovement;

// One seat on a flat floor, stepped as the server steps it, at rest before the test begins.
internal sealed class MotionRig : IDisposable
{
    private static readonly PlayerSimulationTuning Tuning = PlayerSimulationTuning.AuthoritativeDefault;
    private static readonly PlayerSessionId Session = new("mover");

    // Hold to 21 or 50, travel in the steps 6 to 21 and 11 to 50.
    public static readonly SkillMotionSpec Dash = new(SkillMotionKind.Dash, 21, 5, 18, 21, 5f);
    public static readonly SkillMotionSpec Leap = new(SkillMotionKind.Leap, 50, 10, 40, 50, 7f);
    public static readonly SkillMotionSpec Stand = new(SkillMotionKind.Stand, 20, 0, 0, 0, 0f);
    public static readonly SkillMotionSpec Free = new(SkillMotionKind.Free, 20, 0, 0, 0, 0f);

    private readonly PhysicsIntegrator _physics = new();
    private ulong _sequence;

    public MotionRig()
    {
        Map map = new(_physics, width: 40, depth: 40);
        Seat = new RemoteSessionPlayerState(2001, Session, new Vector3(10.5f, 1.5f, 20.5f), map, _physics);
        Tick(count: 32, facing: Vector3.UnitX);
    }

    public RemoteSessionPlayerState Seat { get; }

    public Player Player => Seat.PhysicsPlayer;

    public ISkillMotion Motion => Player.SkillMotion;

    public Vector3 Position => Player.GetWorldPosition();

    public Vector3 Velocity => new(
        Player.PhysicsBody.LinearVelocity.X,
        Player.PhysicsBody.LinearVelocity.Y,
        Player.PhysicsBody.LinearVelocity.Z);

    public bool HasContacts => (Player.PhysicsBody.CollisionFlags & CollisionFlags.NoContactResponse) == 0;

    public float CcdThreshold => Player.PhysicsBody.CcdMotionThreshold;

    // The sequence of the next command, which is step 0 of a motion begun now.
    public ulong NextSequence => _sequence + 1;

    public SkillMotionRefusal Begin(SkillMotionSpec spec, Vector3? aim = null, Vector3? leapPlace = null)
    {
        return Motion.Begin(new SkillMotionStart(
            spec,
            NextSequence,
            aim ?? Vector3.UnitX,
            leapPlace ?? Position + new Vector3(7f, 0f, 0f)));
    }

    public void Tick(
        int count = 1,
        float forward = 0f,
        bool jump = false,
        bool sprint = false,
        bool noclip = false,
        bool freeze = false,
        Vector3? facing = null)
    {
        for (int i = 0; i < count; i++)
        {
            Seat.ApplyCommand(new PlayerCommandFrame(
                Session,
                ++_sequence,
                PlayerModeSwitchIntent.None,
                new PlayerMoveIntent(
                    forward,
                    StrafeAxis: 0f,
                    JumpPressed: jump,
                    FreezePressed: freeze,
                    ToggleNoclipPressed: noclip,
                    SprintHeld: sprint),
                new PlayerLookIntent(0f, 0f, facing),
                PrimaryUsePressed: false));
            Seat.Simulate(SimulationClock.FixedDeltaSeconds, Tuning);
            _physics.StepSimulationFixed(SimulationClock.FixedDeltaSeconds);
            Seat.SyncAfterPhysicsStep(Tuning);
        }
    }

    public static void AssertAt(Vector3 expected, Vector3 actual, float tolerance = 0.001f)
    {
        Assert.True((expected - actual).Length <= tolerance, $"expected {expected}, was {actual}");
    }

    public void Dispose()
    {
        Seat.Dispose();
        _physics.Dispose();
    }
}
