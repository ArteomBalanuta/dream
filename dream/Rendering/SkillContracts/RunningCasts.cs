using Dream.Simulation.Content;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillContracts;

public interface IRunningCasts
{
    // Every cast of the eight new skills this client knows of, oldest first, including those that have not begun (AgeSeconds < 0)
    // and those that ended, or reached their last mark, less than LingerSeconds ago.
    int Count { get; }
    ref readonly RunningCast this[int index] { get; }

    // The newest of these casts of that actor, also one that has not begun.
    bool TryGetNewest(int casterActorId, out RunningCast cast);

    int StrengtheningCount { get; }
    ref readonly Strengthening StrengtheningAt(int index);
    bool TryGetStrengthening(int actorId, out Strengthening strengthening);
}

public readonly struct RunningCast
{
    public const float LingerSeconds = 0.5f;
    public const int MaxCasts = 128;                 // the most IRunningCasts ever lists

    public int CasterActorId { get; init; }          // the server's actor id
    public bool IsLocal { get; init; }
    public int Serial { get; init; }                 // 1 and up, never used twice in a session
    public string SkillKey { get; init; }            // the string of the content, never one from the network
    public SkillKind Kind { get; init; }

    public float AgeSeconds { get; init; }           // on the caster's clock; negative: not begun, show nothing
    public float PreviousAgeSeconds { get; init; }   // the age one frame before
    public ReadOnlyMemory<float> Marks { get; init; } // SkillTiming.Of(SkillKey).MarkSeconds itself: ascending, the end last; never empty

    public Vector3 Origin { get; init; }             // the caster's feet at the start; the wire carries the eye, CastWire takes off 0.85 m
    public Vector3 Direction { get; init; }          // horizontal, length 1, or zero: no direction
    public Vector3? Target { get; init; }            // Leap Slam and Falling Star: the checked place

    public float EndedAtSeconds { get; init; }       // age at which it was cut short, else PositiveInfinity; no strike counts after it
    public float BodyStopsAtSeconds { get; init; }   // a leap or dash cut after its take-off: its Arrive mark; else EndedAtSeconds

    public bool Ended => AgeSeconds >= EndedAtSeconds;

    // True in exactly one frame for each mark that this client saw go by.
    public bool Passed(float markSeconds) =>
        PreviousAgeSeconds < markSeconds && markSeconds <= AgeSeconds && markSeconds <= EndedAtSeconds;
}

public readonly struct Strengthening
{
    public int ActorId { get; init; }
    public bool IsLocal { get; init; }
    public float AgeSeconds { get; init; }
    public float RemainingSeconds { get; init; }     // 0 when over
    public float TotalSeconds { get; init; }
    public float EndedForSeconds { get; init; }      // 0 while it runs; it leaves the list after LingerSeconds
}
