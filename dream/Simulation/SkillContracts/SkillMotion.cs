using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Simulation.SkillContracts;

// Free: walk, run and turn, no jump (Whirlwind). Stand: hold the place. Leap, Dash: hold, then travel.
public enum SkillMotionKind { Free, Stand, Leap, Dash }

// Ticks from the start of the cast, as in skills.json. HoldUntilTick: the last tick without walking, turning and jumping
// (Free: without jumping). Travel runs in the steps MoveStartTick + 1 .. MoveEndTick. SettleTick: the hold of the clip ends.
// Free and Stand have the three travel ticks and Distance at 0. Distance: the length of a dash, or the range of a leap, in metres.
public readonly record struct SkillMotionSpec(
    SkillMotionKind Kind, int HoldUntilTick, int MoveStartTick, int SettleTick, int MoveEndTick, float Distance)
{
    public const float MaxMetresPerTick = 0.45f;

    // finite; Leap and Dash: 0 <= MoveStart < Settle <= MoveEnd - 3, MoveEnd <= HoldUntil, speed in bounds
    public bool IsValid => float.IsFinite(Distance) && Kind switch
    {
        SkillMotionKind.Free or SkillMotionKind.Stand =>
            HoldUntilTick >= 0 && MoveStartTick == 0 && SettleTick == 0 && MoveEndTick == 0 && Distance == 0f,
        // In long: the ticks come from content, and MoveEndTick - 3 wraps at int.MinValue.
        SkillMotionKind.Leap or SkillMotionKind.Dash =>
            MoveStartTick >= 0 && MoveStartTick < SettleTick && SettleTick <= (long)MoveEndTick - 3 &&
            MoveEndTick <= HoldUntilTick && Distance > 0f &&
            Distance / ((long)MoveEndTick - MoveStartTick) <= MaxMetresPerTick,
        _ => false
    };
}

// StartSequence: the movement command that is step 0. Aim: any finite vector, only its horizontal part counts; zero keeps the facing.
// LeapPlace: LandingResult.Place; ignored by the other kinds.
public readonly record struct SkillMotionStart(
    SkillMotionSpec Spec, ulong StartSequence, Vector3 Aim, Vector3 LeapPlace);

public enum SkillMotionRefusal
{
    None,
    Invalid,   // spec or numbers
    Busy,      // another motion still holds or travels
    Flying     // Leap or Dash in noclip or freeze. Free and Stand answer None there and do nothing
}

public enum SkillMotionEnd
{
    CombatLeft,  // hold ends at once; before take-off nothing travels; a leap or dash under way goes on to its checked end.
                 // Under way: step MoveStartTick is over, even if the first travel step has not run
    Died,        // ends at once, the body falls from where it is
    Refused,     // client only: the server never started it; ends at once and the prediction is taken back
    Cleared      // teleport, respawn, seat given up
}

// The state after the last step.
public readonly record struct SkillMotionState(
    SkillMotionSpec Spec,
    ulong StartSequence,
    int Step,              // -1 before step 0
    bool IsActive,         // begun, and HoldUntilTick not yet passed
    bool IsTravelling,     // from the end of step MoveStartTick, the take-off, to the end of the way
    Vector3 LastStepFrom,  // the body before and after its last step; equal when it did not travel
    Vector3 LastStepTo,
    Vector3 Destination);  // body centre at the end of the way as known now; the body's place when nothing travels

public interface ISkillMotion
{
    SkillMotionState State { get; }

    SkillMotionRefusal Begin(in SkillMotionStart start);

    // Does nothing when no motion is active.
    void End(SkillMotionEnd reason);

    // The place to save for this body: the take-off while it travels, else the given place.
    Vector3 RestPosition(Vector3 current);

    // Whether the command with this sequence moves nobody, so that it is sent and predicted without walking.
    bool HoldsMovementAt(ulong sequence);
    bool HoldsJumpAt(ulong sequence);

    // The other figures, for landing places. The owner of the set refills it; the motion only reads.
    void ObserveFigures(SkillFigureSet figures, int ownActorId);
}

// Implemented by the client's command stream.
public interface ISkillMotionObserver { void ObserveSkillMotion(ISkillMotion motion); }

// Square: a player, 1 m box. Otherwise a circle of 0.95 m, as the separation of enemies.
public readonly record struct SkillFigure(int ActorId, Vector3 Feet, bool Square);

// Grows on demand, then allocates nothing.
public sealed class SkillFigureSet
{
    private SkillFigure[] _items = [];

    public int Count { get; private set; }

    public void Clear() => Count = 0;

    public void Add(in SkillFigure figure)      // ignores non-finite places
    {
        Vector3 feet = figure.Feet;
        if (!float.IsFinite(feet.X) || !float.IsFinite(feet.Y) || !float.IsFinite(feet.Z))
        {
            return;
        }

        if (Count == _items.Length)
        {
            Array.Resize(ref _items, Math.Max(8, _items.Length * 2));
        }

        _items[Count++] = figure;
    }

    public ReadOnlySpan<SkillFigure> Items => _items.AsSpan(0, Count);
}
