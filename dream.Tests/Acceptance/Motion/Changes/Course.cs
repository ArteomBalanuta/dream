using Dream.Rendering.Contracts;
using Dream.Simulation.Players;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Motion.Changes;

/// <summary>
/// A movement state as the facts of the frames give it. <see cref="Seconds"/> is how long it takes once; a loop has
/// none and goes on for ever.
/// </summary>
internal sealed record MoveState(string Name, float Seconds, Action<Walker> Enter, Action<Walker, float>? During = null)
{
    public bool Loops => Seconds == 0f;

    public override string ToString() => Name;
}

internal static class MoveStates
{
    private const float JumpVelocity = 5f, Gravity = 9.81f;      // PlayerSimulationTuning and PlayerMotor
    private const float Flight = 2f * JumpVelocity / Gravity;
    private const float AttackInterval = .74f;                   // the longest interval REQ-8 names

    public static readonly float WalkSpeed = PlayerSimulationTuning.DefaultWalkSpeed;
    public static readonly float RunSpeed = PlayerSimulationTuning.DefaultRunSpeed;
    public static readonly float SprintSpeed = PlayerSimulationTuning.DefaultSprintSpeed;

    public static readonly MoveState Idle = new("idle", 0f, _ => { });

    public static readonly MoveState[] All =
    [
        Idle,
        Gait("walk", WalkSpeed, 0f),
        Gait("run", RunSpeed, 0f),
        Gait("sprint", SprintSpeed, 0f),
        Gait("strafe-left", RunSpeed, 90f),
        Gait("strafe-right", RunSpeed, -90f),
        Gait("backpedal", RunSpeed, 180f),
        new("jump", Flight + .4f, _ => { }, Jump),
        new("hit", .5f, w => w.Facts = w.Facts with { HitSerial = w.Facts.HitSerial + 1, HitFrom = w.Facts.Facing }),
        new("attack", AttackInterval, w => w.Facts = w.Facts with
        {
            AttackSerial = w.Facts.AttackSerial + 1, AttackIntervalSeconds = AttackInterval,
        }),
        Cast("cleave", "skill.cleave"),
        Cast("bolt", "skill.bolt"),
        Cast("mend", "skill.mend"),
        new("death", 1.5f, w => w.Facts = w.Facts with { IsAlive = false }),
    ];

    public static MoveState Named(string name) => All.Single(s => s.Name == name);

    public static MoveState Gait(string name, float speed, float degrees) => new(name, 0f, w => w.Move(speed, degrees));

    private static MoveState Cast(string name, string key) => new(name, .75f, w => w.Facts = w.Facts with
    {
        SkillSerial = w.Facts.SkillSerial + 1, SkillKey = key, SkillAgeSeconds = 0f, SkillDirection = w.Facts.Facing,
    });

    // The simulation's own height curve, and the landing after it.
    private static void Jump(Walker walker, float time)
    {
        bool air = time < Flight;
        float height = air ? (JumpVelocity * time) - (.5f * Gravity * time * time) : 0f;
        walker.Facts = walker.Facts with
        {
            Position = new Vector3(walker.Facts.Position.X, Walker.BodyCentre + height, walker.Facts.Position.Z),
            Velocity = new Vector3(0f, air ? JumpVelocity - (Gravity * time) : 0f, 0f),
            Grounded = !air,
        };
    }
}

/// <summary>
/// One actor taken through states, frame by frame. Two courses with the same history draw the same frames, so what one
/// does after a switch can be held against what the other does without it.
/// </summary>
internal sealed class Course
{
    private readonly MotionStage _stage;
    private MoveState _state = MoveStates.Idle;
    private float _time;

    public Walker Walker { get; } = new();

    private static int _actors;

    /// <summary>A new actor, standing with a sword in the main hand.</summary>
    public Course(MotionStage stage)
    {
        _stage = stage;
        Walker.Facts = Walker.Facts with
        {
            Actor = new ActorKey(ActorKind.LocalPlayer, Interlocked.Increment(ref _actors)),
            MainHand = "held.weapon.sword",
        };
    }

    /// <summary>From the next frame on the actor is in this state. Serials only grow.</summary>
    public void Enter(MoveState state)
    {
        ActorMotionInputs facts = Walker.Facts;
        Walker.Facts = facts with
        {
            Position = new Vector3(facts.Position.X, Walker.BodyCentre, facts.Position.Z),
            Velocity = Vector3.Zero, MoveIntent = false, Grounded = true, IsAlive = true,
        };
        _state = state;
        _time = 0f;
        state.Enter(Walker);
    }

    /// <summary>One frame that nobody reads.</summary>
    public void Tick()
    {
        ActorMotionInputs facts = Walker.Facts;
        Walker.Facts = facts with
        {
            Position = facts.Position + (new Vector3(facts.Velocity.X, 0f, facts.Velocity.Z) * MotionStage.Frame),
        };
        _state.During?.Invoke(Walker, _time);
        _stage.Advance([Walker.Facts], MotionStage.Frame);
        Walker.Facts = Walker.Facts with
        {
            SkillAgeSeconds = Walker.Facts.SkillAgeSeconds + MotionStage.Frame, Discontinuity = false,
        };
        _time += MotionStage.Frame;
    }

    public void Tick(int frames)
    {
        for (int i = 0; i < frames; i++) Tick();
    }

    public Figure Step()
    {
        Tick();
        return _stage.Read(Walker.Facts.Actor);
    }

    public Figure[] Steps(int frames)
    {
        Figure[] drawn = new Figure[frames];
        for (int i = 0; i < frames; i++) drawn[i] = Step();
        return drawn;
    }
}
