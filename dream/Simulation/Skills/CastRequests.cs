using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;

namespace Dream.Simulation.Skills;

// The requests that wait for the movement command they start with, per session in the order they were taken.
internal sealed class CastRequests
{
    public const int MaxWaiting = 4;

    // Ordinal by session id, so that two casters of one tick are served the same way in every run.
    private readonly List<Seat> _seats = [];

    // What was taken out of this tick's queued actions, the refused ones too.
    private readonly List<PlayerActionMessage> _taken = [];

    public int SeatCount => _seats.Count;

    public PlayerSessionId SeatAt(int index) => _seats[index].SessionId;

    public void BeginTick() => _taken.Clear();

    // False: four wait already. The message counts as taken either way.
    public bool TryAdd(PlayerActionMessage message, SkillDefinition skill, ulong takenTick)
    {
        Seat? seat = Find(message.SessionId);
        if (seat == null)
        {
            seat = new Seat(message.SessionId);
            int index = 0;
            while (index < _seats.Count
                && string.CompareOrdinal(_seats[index].SessionId.Value, message.SessionId.Value) < 0)
            {
                index++;
            }

            _seats.Insert(index, seat);
        }

        _taken.Add(message);
        seat.LastTaken = message.ActionSequence;
        if (seat.Waiting.Count >= MaxWaiting)
        {
            return false;
        }

        seat.Waiting.Add(new Request(message, skill, takenTick));
        return true;
    }

    // Whether the number is above that of the last one taken.
    public bool IsNewer(PlayerSessionId sessionId, ulong actionSequence) =>
        Find(sessionId) is not { } seat || actionSequence > seat.LastTaken;

    // Whether this very message was taken in this tick.
    public bool WasTaken(PlayerActionMessage message)
    {
        foreach (PlayerActionMessage taken in _taken)
        {
            if (ReferenceEquals(taken, message))
            {
                return true;
            }
        }

        return false;
    }

    // The oldest that is due or too late; it leaves the list. Due is looked at first: a command that arrives
    // in the last tick of the wait still starts its cast.
    public bool TryTakeOne(
        PlayerSessionId sessionId,
        ulong? lastCommand,
        ulong tick,
        out PlayerActionMessage message,
        out SkillDefinition skill,
        out bool tooLate)
    {
        if (Find(sessionId) is { } seat)
        {
            for (int i = 0; i < seat.Waiting.Count; i++)
            {
                Request request = seat.Waiting[i];
                ulong? start = ((SkillUseIntent)request.Message.Payload).StartCommand;
                bool due = start == null || lastCommand >= start;
                if (due || tick >= request.TakenTick + WorldSessionRuntime.MaxCommandRepeatTicks)
                {
                    seat.Waiting.RemoveAt(i);
                    message = request.Message;
                    skill = request.Skill;
                    tooLate = !due;
                    return true;
                }
            }
        }

        message = null!;
        skill = null!;
        tooLate = false;
        return false;
    }

    // The session gave its seat up or starts its numbers anew.
    public void Remove(PlayerSessionId sessionId)
    {
        if (Find(sessionId) is { } seat)
        {
            _seats.Remove(seat);
        }
    }

    private Seat? Find(PlayerSessionId sessionId)
    {
        foreach (Seat seat in _seats)
        {
            if (seat.SessionId == sessionId)
            {
                return seat;
            }
        }

        return null;
    }

    private readonly record struct Request(PlayerActionMessage Message, SkillDefinition Skill, ulong TakenTick);

    private sealed class Seat(PlayerSessionId sessionId)
    {
        public PlayerSessionId SessionId { get; } = sessionId;

        public List<Request> Waiting { get; } = new(MaxWaiting);

        public ulong LastTaken { get; set; }
    }
}
