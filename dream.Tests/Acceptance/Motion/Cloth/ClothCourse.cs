using Dream.Rendering.Contracts;
using Dream.Simulation.Players;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Motion.Cloth;

/// <summary>A cloaked player that is moved through a course; every drawn frame is kept by the caller.</summary>
internal sealed class ClothCourse
{
    public const int FramesPerSecond = 60;

    // The jump of the authoritative simulation: PlayerSimulationTuning.AuthoritativeDefault and PlayerMotor's gravity.
    private const float JumpVelocity = 5f;
    private const float Gravity = 9.81f;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    private readonly MotionStage _stage;

    private ClothCourse(MotionStage stage) => _stage = stage;

    public Walker Walker { get; } = Cloaked();

    /// <summary>A player who wears something that hangs, with a sword in the hand.</summary>
    public static Walker Cloaked()
    {
        Walker walker = new();
        walker.Facts = walker.Facts with { WearsCloth = true, MainHand = "held.weapon.sword" };
        return walker;
    }

    /// <summary>Opens a motion system and runs the course, red when it does not end in a minute.</summary>
    public static void Run(Action<ClothCourse> course)
    {
        Task run = Task.Run(() => course(new ClothCourse(MotionStage.Open())));
        Assert.True(Task.WhenAny(run, Task.Delay(Limit)).GetAwaiter().GetResult() == run,
            $"the course did not end within {Limit.TotalSeconds:0} s");
        run.GetAwaiter().GetResult();
    }

    public List<Figure> Go(float seconds) => Walker.Run(_stage, seconds);

    public Figure Frame(float seconds = MotionStage.Frame) => Walker.Step(_stage, seconds);

    /// <summary>Stands for three seconds, so that the cloth hangs, and gives the last half second.</summary>
    public List<Figure> Stand()
    {
        Walker.Move(0f);
        return [.. Go(3f).TakeLast(FramesPerSecond / 2)];
    }

    /// <summary>Lets go of the keys: the speed falls at the simulation's deceleration.</summary>
    public List<Figure> Stop(float seconds)
    {
        List<Figure> frames = [];
        for (int i = 0; i < (int)MathF.Round(seconds * FramesPerSecond); i++)
        {
            Vector3 velocity = Walker.Facts.Velocity;
            float speed = velocity.Length;
            float left = MathF.Max(speed - (PlayerSimulationTuning.DefaultGroundDeceleration * MotionStage.Frame), 0f);
            Walker.Facts = Walker.Facts with { Velocity = speed > 0f ? velocity * (left / speed) : Vector3.Zero, MoveIntent = false };
            frames.Add(Frame());
        }

        return frames;
    }

    /// <summary>Turns the facing about the upright axis in a fifth of a second; positive degrees turn to the figure's left.</summary>
    public List<Figure> Turn(float degrees)
    {
        const int turning = FramesPerSecond / 5;
        Quaternion step = Quaternion.FromAxisAngle(Vector3.UnitY, MathHelper.DegreesToRadians(degrees) / turning);
        List<Figure> frames = [];
        for (int i = 0; i < turning; i++)
        {
            Walker.Facts = Walker.Facts with { Facing = Vector3.Transform(Walker.Facts.Facing, step) };
            frames.Add(Frame());
        }

        return frames;
    }

    /// <summary>One jump from flat ground at the current speed over it, and half a second after the landing.</summary>
    public List<Figure> Jump()
    {
        float ground = Walker.Facts.Position.Y, time = 0f;
        float duration = 2f * JumpVelocity / Gravity;
        Vector3 level = ClothMeasures.Level(Walker.Facts.Velocity);
        List<Figure> frames = [];
        while (time < duration)
        {
            float seconds = MathF.Min(MotionStage.Frame, duration - time);
            // The mean speed over the frame puts the body on the parabola.
            float rise = JumpVelocity - (Gravity * (time + (seconds / 2f)));
            Walker.Facts = Walker.Facts with { Velocity = level + (Vector3.UnitY * rise), Grounded = false };
            frames.Add(Frame(seconds));
            time += seconds;
        }

        Walker.Facts = Walker.Facts with
        {
            Position = new Vector3(Walker.Facts.Position.X, ground, Walker.Facts.Position.Z),
            Velocity = level,
            Grounded = true,
        };
        frames.AddRange(Go(.5f));
        return frames;
    }

    /// <summary>Starts an attack with the sword, or the cast of a skill, and plays 1.2 s of it.</summary>
    public List<Figure> Act(string action)
    {
        Walker.Facts = action == "attack"
            ? Walker.Facts with { AttackSerial = Walker.Facts.AttackSerial + 1, AttackIntervalSeconds = .74f }
            : Walker.Facts with
            {
                SkillSerial = Walker.Facts.SkillSerial + 1,
                SkillKey = action,
                SkillAgeSeconds = 0f,
                SkillDirection = Walker.Facts.Facing,
            };
        return Go(1.2f);
    }
}
