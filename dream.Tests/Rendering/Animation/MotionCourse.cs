using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.ActorAnimation;

// One actor on flat ground, moved as the simulation moves a player: ramps of 18 and 24 units per second squared, a jump
// of 5 units per second, and a facing that follows the pointer with a lag of .08 s.
internal sealed class MotionCourse
{
    private const float SpeedUp = 18f, SlowDown = 24f, JumpSpeed = 5f, Gravity = 9.81f, FacingLag = .08f;
    private const float Ground = .5f;

    private float _yaw;
    private float _rise;

    public MotionCourse(IHumanClips? clips = null) => System = new ActorMotionSystem(clips ?? new MadeUpMoves());

    public ActorMotionSystem System { get; }

    public ActorMotionInputs Facts { get; set; } = new(
        new ActorKey(ActorKind.LocalPlayer, 0), "someone", new Vector3(0f, Ground, 0f), Vector3.UnitZ, Vector3.Zero,
        MoveIntent: false, Grounded: true, IsAlive: true, Discontinuity: false);

    public float Seconds { get; set; } = 1f / 60f;

    // What the player asks for, in the world.
    public Vector2 Wanted { get; private set; }

    // The yaw the pointer asks for, in degrees.
    public float Facing { get; set; }

    public ActorPose Pose
    {
        get
        {
            Assert.True(System.TryGet(Facts.Actor, out ActorPose? pose));
            return pose!;
        }
    }

    // Degrees in the world, 0 along +Z and positive towards +X, which is the left of a figure that looks along +Z.
    public void Go(float speed, float degrees = 0f)
    {
        (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(degrees));
        Wanted = new Vector2(sin, cos) * speed;
    }

    public void Jump() => _rise = JumpSpeed;

    public ActorPose Step()
    {
        Vector2 speed = Facts.Velocity.Xz, change = Wanted - speed;
        float most = (Wanted.Length >= speed.Length ? SpeedUp : SlowDown) * Seconds;
        speed = change.Length <= most ? Wanted : speed + (change.Normalized() * most);
        Vector3 place = Facts.Position;
        if (_rise != 0f || place.Y > Ground)
        {
            _rise -= Gravity * Seconds;
            place.Y += _rise * Seconds;
            if (place.Y <= Ground)
            {
                place.Y = Ground;
                _rise = 0f;
            }
        }

        _yaw += MathF.IEEERemainder(MathHelper.DegreesToRadians(Facing) - _yaw, MathF.Tau) * (1f - MathF.Exp(-Seconds / FacingLag));
        Facts = Facts with
        {
            Velocity = new Vector3(speed.X, _rise, speed.Y),
            Position = place + (new Vector3(speed.X, 0f, speed.Y) * Seconds),
            Facing = new Vector3(MathF.Sin(_yaw), 0f, MathF.Cos(_yaw)),
            MoveIntent = Wanted != Vector2.Zero,
            Grounded = place.Y < Ground + .3f,
        };
        System.Advance([Facts], Seconds);
        return Pose;
    }

    public void Run(float duration)
    {
        for (int i = 0; i < (int)MathF.Round(duration / Seconds); i++)
        {
            Step();
        }
    }
}
