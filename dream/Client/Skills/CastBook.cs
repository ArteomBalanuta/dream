using Dream.Multiplayer.Protocol;
using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Dream.Simulation.Runtime;
using Dream.Simulation.SkillContracts;
using Dream.Simulation.World;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Client.Skills;

// LocalTicks is the command clock of the own casts (the last predicted command minus one, plus the part of
// the next), RenderTick the one others are drawn at, EstimatedTick the server's present.
public readonly record struct CastClocks(double LocalTicks, double RenderTick, double EstimatedTick, int LocalActorId);

// Every running cast of the eight new skills and every strengthening, each with its clock, start and end.
// Own casts come from StartLocal, those of others from the records ClientSnapshotCastApplier publishes.
// A cast ends by its last mark, by the server's message or by a refusal.
// Render thread only. All arrays are made once: Advance and the readers allocate nothing.
public sealed class CastBook : IRunningCasts
{
    public const int MaxStrengthenings = 64;

    private const int MaxJoinEntries = 64;
    private const float TicksPerSecond = SimulationClock.AuthoritativeTicksPerSecond;
    private const float LearntLateSeconds = 0.25f;

    // Oldest first. The first _listed of them have been given an age and are the list readers see; the
    // rest arrived since the last Advance.
    private readonly Entry[] _casts = new Entry[RunningCast.MaxCasts];
    private int _count;
    private int _listed;

    private readonly Strength[] _strengths = new Strength[MaxStrengthenings];
    private int _strengthCount;
    private readonly Strengthening[] _shown = new Strengthening[MaxStrengthenings];
    private int _shownCount;

    private int _serial;
    private int _localActorId;
    private ulong _estimatedTick;
    private bool _subscribed;

    public int Count => _listed;

    public ref readonly RunningCast this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_listed)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return ref _casts[index].View;
        }
    }

    public int StrengtheningCount => _shownCount;

    public ref readonly Strengthening StrengtheningAt(int index)
    {
        if ((uint)index >= (uint)_shownCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return ref _shown[index];
    }

    public bool TryGetNewest(int casterActorId, out RunningCast cast)
    {
        for (int i = _listed - 1; i >= 0; i--)
        {
            if (_casts[i].View.CasterActorId == casterActorId)
            {
                cast = _casts[i].View;
                return true;
            }
        }

        cast = default;
        return false;
    }

    public bool TryGetStrengthening(int actorId, out Strengthening strengthening)
    {
        for (int i = 0; i < _shownCount; i++)
        {
            if (_shown[i].ActorId == actorId)
            {
                strengthening = _shown[i];
                return true;
            }
        }

        strengthening = default;
        return false;
    }

    // Once; a second call does nothing.
    public void Subscribe(SceneEventHub events)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (_subscribed)
        {
            return;
        }

        _subscribed = true;
        events.Subscribe<CastStartReceived>(OnStart);
        events.Subscribe<CastEndReceived>(OnEnd);
        events.Subscribe<StrengthenReceived>(OnStrengthen);
    }

    // The own cast that begins with command startCommand. Returns its Serial, 0 when it is not one to list.
    public int StartLocal(string skillKey, int actorId, ulong startCommand, Vector3 feet, Vector3 direction, Vector3? target)
    {
        if (actorId == 0
            || !CastWire.TryGetListed(skillKey, out SkillDefinition skill)
            || !CastWire.IsFinite(feet)
            || !CastWire.IsFinite(direction)
            || (target is { } place && !CastWire.IsFinite(place)))
        {
            return 0;
        }

        _localActorId = actorId;
        Entry entry = NewEntry(skill, actorId, isLocal: true, feet, CastWire.Flatten(direction), target);
        entry.StartCommand = startCommand;
        return Add(in entry);
    }

    // The server's tick of the own cast, by which its messages name it.
    public void ConfirmLocal(ulong startCommand, ulong startTick)
    {
        int index = IndexOfLocal(startCommand);
        if (index >= 0)
        {
            _casts[index].StartTick = startTick;
            _casts[index].HasStartTick = true;
        }
    }

    // The own cast was refused: it ends at its present age.
    public void EndLocal(ulong startCommand)
    {
        int index = IndexOfLocal(startCommand);
        if (index < 0)
        {
            return;
        }

        ref Entry entry = ref _casts[index];
        float age = MathF.Max(0f, entry.View.AgeSeconds);
        if (!entry.Cut && age < LastMarkSeconds(in entry))
        {
            Cut(ref entry, age, age);
        }
    }

    // The own player left Combat mode with that command.
    public void LeaveCombat(ulong command)
    {
    }

    // Whether the own casts bar attacks and other skills for the command of that number.
    public bool IsLocalLocked(ulong command)
    {
        for (int i = 0; i < _count; i++)
        {
            ref Entry entry = ref _casts[i];
            if (entry.View.IsLocal
                && !entry.Cut
                && command >= entry.StartCommand
                && command - entry.StartCommand <= SkillTiming.MaxTicks
                && entry.Timing.Locks((int)(command - entry.StartCommand)))
            {
                return true;
            }
        }

        return false;
    }

    // Once per frame.
    public void Advance(in CastClocks clocks)
    {
        _localActorId = clocks.LocalActorId;
        _estimatedTick = clocks.EstimatedTick > 0d ? (ulong)clocks.EstimatedTick : 0UL;
        AdvanceCasts(in clocks);
        AdvanceStrengthenings(in clocks);
    }

    // The casts and strengthenings that run as the client joins. Everything from before is gone.
    public void ApplyJoin(JoinAcceptedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Clear();
        _localActorId = message.ActorId;

        if (message.RunningCasts is { } casts)
        {
            int count = Math.Min(casts.Count, MaxJoinEntries);
            for (int i = 0; i < count; i++)
            {
                OnStart(new CastStartReceived(casts[i], message.CurrentServerTick, FromResync: true));
            }
        }

        if (message.Strengthenings is { } strengthenings)
        {
            _estimatedTick = message.CurrentServerTick;
            int count = Math.Min(strengthenings.Count, MaxJoinEntries);
            for (int i = 0; i < count; i++)
            {
                OnStrengthen(new StrengthenReceived(strengthenings[i]));
            }
        }
    }

    // For a new session. Serial counts on.
    public void Clear()
    {
        Array.Clear(_casts, 0, _count);
        _count = 0;
        _listed = 0;
        _strengthCount = 0;
        _shownCount = 0;
        _localActorId = 0;
        _estimatedTick = 0;
    }

    private void OnStart(CastStartReceived received)
    {
        // The own casts start at the key press; what the server says of them starts nothing.
        if (!CastWire.TryReadStart(in received, out CastStart start)
            || (_localActorId != 0 && start.CasterActorId == _localActorId)
            || IndexOf(start.CasterActorId, start.StartTick) >= 0)
        {
            return;
        }

        Entry entry = NewEntry(start.Skill, start.CasterActorId, isLocal: false, start.Feet, start.Direction, start.Target);
        entry.StartTick = start.StartTick;
        entry.HasStartTick = true;
        entry.FromResync = received.FromResync;
        Add(in entry);
    }

    private void OnEnd(CastEndReceived received)
    {
        if (!CastWire.TryReadEnd(in received, out CastEndDelta end))
        {
            return;
        }

        int index = IndexOf(end.ActorId, end.StartTick);
        if (index < 0 || _casts[index].Cut || _casts[index].EndPending)
        {
            return;
        }

        _casts[index].EndPending = true;
        _casts[index].End = end;
    }

    private void OnStrengthen(StrengthenReceived received)
    {
        if (!CastWire.TryReadStrengthening(in received, _estimatedTick, out StrengthenDelta delta))
        {
            return;
        }

        for (int i = 0; i < _strengthCount; i++)
        {
            ref Strength held = ref _strengths[i];
            if (held.ActorId != delta.ActorId)
            {
                continue;
            }

            // One that comes while the other holds renews it: the age runs on.
            if (delta.StartTick >= held.EndTick)
            {
                held.AgeFromTick = delta.StartTick;
            }

            held.StartTick = delta.StartTick;
            held.EndTick = delta.EndTick;
            return;
        }

        if (_strengthCount < MaxStrengthenings && delta.EndTick > delta.StartTick)
        {
            _strengths[_strengthCount++] = new Strength
            {
                ActorId = delta.ActorId,
                AgeFromTick = delta.StartTick,
                StartTick = delta.StartTick,
                EndTick = delta.EndTick
            };
        }
    }

    private Entry NewEntry(
        SkillDefinition skill, int actorId, bool isLocal, Vector3 feet, Vector3 direction, Vector3? target) =>
        new()
        {
            Timing = skill.Timing,
            View = new RunningCast
            {
                CasterActorId = actorId,
                IsLocal = isLocal,
                SkillKey = skill.Key,
                Kind = skill.Kind,
                // Not begun, until the first Advance gives it its age.
                AgeSeconds = -1f,
                PreviousAgeSeconds = -1f,
                Marks = skill.Timing.MarkSeconds,
                Origin = feet,
                Direction = direction,
                Target = target,
                EndedAtSeconds = float.PositiveInfinity,
                BodyStopsAtSeconds = float.PositiveInfinity
            }
        };

    private int Add(in Entry entry)
    {
        // Every cooldown is longer than its skill, so a second cast of one skill replaces the first.
        for (int i = 0; i < _count; i++)
        {
            if (_casts[i].View.CasterActorId == entry.View.CasterActorId
                && ReferenceEquals(_casts[i].View.SkillKey, entry.View.SkillKey))
            {
                RemoveAt(i);
                break;
            }
        }

        if (_count == _casts.Length)
        {
            int victim = Victim();
            if (victim < 0)
            {
                return 0;
            }

            RemoveAt(victim);
        }

        _casts[_count] = entry;
        _casts[_count].View = entry.View with { Serial = ++_serial };
        _count++;
        return _serial;
    }

    // In a full book: one that has ended or passed its last strike, else the one that ends first.
    // Never one of the local player's.
    private int Victim()
    {
        int first = -1;
        ulong firstEnds = ulong.MaxValue;
        for (int i = 0; i < _count; i++)
        {
            ref Entry entry = ref _casts[i];
            if (entry.View.IsLocal)
            {
                continue;
            }

            ReadOnlySpan<float> marks = entry.View.Marks.Span;
            float lastStrike = marks.Length > 1 ? marks[^2] : marks[^1];
            if (entry.View.Ended || entry.View.AgeSeconds >= lastStrike)
            {
                return i;
            }

            ulong ends = entry.StartTick + (ulong)entry.Timing.EndTick;
            if (ends < firstEnds)
            {
                first = i;
                firstEnds = ends;
            }
        }

        return first;
    }

    private void AdvanceCasts(in CastClocks clocks)
    {
        int kept = 0;
        for (int i = 0; i < _count; i++)
        {
            ref Entry entry = ref _casts[i];
            bool fresh = i >= _listed;

            // A start of the own actor that came before the book knew who that is.
            if (!entry.View.IsLocal && entry.View.CasterActorId == clocks.LocalActorId)
            {
                continue;
            }

            double ticks = entry.View.IsLocal
                ? Math.Max(0d, clocks.LocalTicks - entry.StartCommand)
                : clocks.RenderTick - entry.StartTick;
            float age = (float)ticks / TicksPerSecond;
            float previous;
            if (fresh)
            {
                if (age > LastMarkSeconds(in entry))
                {
                    continue;
                }

                // One learnt late plays nothing of what has passed; any other loses nothing of its start.
                previous = entry.FromResync || age > LearntLateSeconds ? age : MathF.Min(-1f, age);
            }
            else
            {
                previous = entry.View.AgeSeconds;
                age = MathF.Max(previous, age);
            }

            entry.View = entry.View with { AgeSeconds = age, PreviousAgeSeconds = previous };

            // The own clock runs ahead of the server's; another's end waits like a start.
            if (entry.EndPending && (entry.View.IsLocal || clocks.RenderTick >= entry.End.Tick))
            {
                ApplyEnd(ref entry);
            }

            float over = entry.Cut
                ? MathF.Max(entry.View.EndedAtSeconds, entry.View.BodyStopsAtSeconds)
                : LastMarkSeconds(in entry);
            if (age >= over + RunningCast.LingerSeconds)
            {
                continue;
            }

            if (kept != i)
            {
                _casts[kept] = entry;
            }

            kept++;
        }

        Array.Clear(_casts, kept, _count - kept);
        _count = kept;
        _listed = kept;
    }

    private static void ApplyEnd(ref Entry entry)
    {
        CastEndDelta end = entry.End;
        entry.EndPending = false;
        if (!entry.HasStartTick)
        {
            return;
        }

        // The end names the first tick whose strikes no longer fell.
        ulong a = end.Tick > end.StartTick ? end.Tick - end.StartTick : 0;
        float endedAt = (a > 0 ? a - 1 : 0) / TicksPerSecond;
        if (endedAt >= LastMarkSeconds(in entry))
        {
            return;
        }

        // Who leaves Combat mode in the air still comes down: the body travels on, the cast is over.
        float bodyStopsAt = endedAt;
        if (end.Reason == CastEndReason.LeftCombat
            && entry.Timing is { MovesBody: true, Motion: { } motion }
            && a > (ulong)motion.MoveStartTick
            && a <= (ulong)motion.MoveEndTick)
        {
            bodyStopsAt = motion.MoveEndTick / TicksPerSecond;
        }

        Cut(ref entry, endedAt, bodyStopsAt);
    }

    private static void Cut(ref Entry entry, float endedAt, float bodyStopsAt)
    {
        entry.Cut = true;
        entry.EndPending = false;
        entry.View = entry.View with { EndedAtSeconds = endedAt, BodyStopsAtSeconds = bodyStopsAt };
    }

    private void AdvanceStrengthenings(in CastClocks clocks)
    {
        int kept = 0;
        _shownCount = 0;
        for (int i = 0; i < _strengthCount; i++)
        {
            Strength held = _strengths[i];
            bool isLocal = held.ActorId == clocks.LocalActorId;
            double now = isLocal ? clocks.EstimatedTick : clocks.RenderTick;
            float endedFor = (float)Math.Max(0d, now - held.EndTick) / TicksPerSecond;
            if (endedFor >= RunningCast.LingerSeconds)
            {
                continue;
            }

            _strengths[kept++] = held;
            if (now < held.AgeFromTick)
            {
                continue;
            }

            float total = (held.EndTick > held.StartTick ? held.EndTick - held.StartTick : 0) / TicksPerSecond;
            float remaining = (float)Math.Max(0d, held.EndTick - now) / TicksPerSecond;
            _shown[_shownCount++] = new Strengthening
            {
                ActorId = held.ActorId,
                IsLocal = isLocal,
                AgeSeconds = (float)(now - held.AgeFromTick) / TicksPerSecond,
                // A renewal that the picture has not reached yet holds longer than it lasts.
                RemainingSeconds = MathF.Min(remaining, total),
                TotalSeconds = total,
                EndedForSeconds = endedFor
            };
        }

        _strengthCount = kept;
    }

    private void RemoveAt(int index)
    {
        Array.Copy(_casts, index + 1, _casts, index, _count - index - 1);
        _casts[--_count] = default;
        if (index < _listed)
        {
            _listed--;
        }
    }

    private int IndexOf(int casterActorId, ulong startTick)
    {
        for (int i = 0; i < _count; i++)
        {
            if (_casts[i].HasStartTick
                && _casts[i].View.CasterActorId == casterActorId
                && _casts[i].StartTick == startTick)
            {
                return i;
            }
        }

        return -1;
    }

    private int IndexOfLocal(ulong startCommand)
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            if (_casts[i].View.IsLocal && _casts[i].StartCommand == startCommand)
            {
                return i;
            }
        }

        return -1;
    }

    private static float LastMarkSeconds(in Entry entry) => entry.View.Marks.Span[^1];

    private struct Entry
    {
        public RunningCast View;
        public SkillTiming Timing;
        public ulong StartCommand;      // of an own cast
        public ulong StartTick;         // the server's; of an own cast once confirmed
        public bool HasStartTick;
        public bool FromResync;
        public bool Cut;
        public bool EndPending;
        public CastEndDelta End;
    }

    private struct Strength
    {
        public int ActorId;
        public ulong AgeFromTick;
        public ulong StartTick;
        public ulong EndTick;
    }
}
