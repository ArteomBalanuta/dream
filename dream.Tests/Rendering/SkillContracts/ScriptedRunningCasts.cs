using Dream.Rendering.SkillContracts;
using Dream.Simulation.Content;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Tests.Rendering.SkillContracts;

// A cast list whose casts, strengthenings and ages a test sets. It lists them by the rules for readers of
// IRunningCasts: casts in the order of the calls to Cast, until LingerSeconds after their last mark or end or,
// if later, after their body stopped.
public sealed class ScriptedRunningCasts : IRunningCasts
{
    // Fields, so that the indexers can hand out references.
    private sealed class HeldCast
    {
        public RunningCast Value;

        public bool IsListed =>
            Value.AgeSeconds - MathF.Min(Value.Marks.Span[^1],
                MathF.Max(Value.EndedAtSeconds, Value.BodyStopsAtSeconds)) < RunningCast.LingerSeconds;
    }

    private sealed class HeldStrengthening
    {
        public Strengthening Value;

        public bool IsListed => Value.AgeSeconds >= 0f && Value.EndedForSeconds < RunningCast.LingerSeconds;
    }

    private readonly List<HeldCast> _casts = [];
    private readonly List<HeldStrengthening> _strengthenings = [];
    private int _lastSerial;

    public int Count => _casts.Count(held => held.IsListed);

    public ref readonly RunningCast this[int index] =>
        ref _casts.Where(held => held.IsListed).ElementAt(index).Value;   // throws ArgumentOutOfRangeException

    public bool TryGetNewest(int casterActorId, out RunningCast cast)
    {
        HeldCast? newest = _casts.LastOrDefault(held => held.IsListed && held.Value.CasterActorId == casterActorId);
        cast = newest?.Value ?? default;
        return newest is not null;
    }

    public int StrengtheningCount => _strengthenings.Count(held => held.IsListed);

    public ref readonly Strengthening StrengtheningAt(int index) =>
        ref _strengthenings.Where(held => held.IsListed).ElementAt(index).Value;

    public bool TryGetStrengthening(int actorId, out Strengthening strengthening)
    {
        HeldStrengthening? found = _strengthenings.Find(held => held.IsListed && held.Value.ActorId == actorId);
        strengthening = found?.Value ?? default;
        return found is not null;
    }

    // Returns the Serial. A new cast has a PreviousAgeSeconds of -1.
    public int Cast(string skillKey, int casterActorId, float ageSeconds, bool isLocal = false,
        Vector3 origin = default, Vector3 direction = default, Vector3? target = null)
    {
        if (!ContentCatalog.Shipped.TryGetSkill(skillKey, out SkillDefinition skill)
            || skill.Kind is SkillKind.MeleeArc or SkillKind.RangedBolt or SkillKind.SelfHeal)
        {
            throw new ArgumentException($"Only the eight new skills are listed, not '{skillKey}'.", nameof(skillKey));
        }

        // Casts that have left the list stay, so that a test may set their age again, until room is needed.
        if (_casts.Count == RunningCast.MaxCasts)
        {
            _casts.RemoveAll(held => !held.IsListed);
        }

        if (_casts.Count == RunningCast.MaxCasts)
        {
            throw new InvalidOperationException($"At most {RunningCast.MaxCasts} casts are listed.");
        }

        _casts.Add(new HeldCast
        {
            Value = new RunningCast
            {
                CasterActorId = casterActorId,
                IsLocal = isLocal,
                Serial = ++_lastSerial,
                SkillKey = skill.Key,
                Kind = skill.Kind,
                AgeSeconds = ageSeconds,
                PreviousAgeSeconds = -1f,
                Marks = skill.Timing.MarkSeconds,
                Origin = origin,
                Direction = direction,
                Target = target,
                EndedAtSeconds = float.PositiveInfinity,
                BodyStopsAtSeconds = float.PositiveInfinity
            }
        });
        return _lastSerial;
    }

    public void SetAge(int serial, float ageSeconds, float previousAgeSeconds)
    {
        HeldCast held = Held(serial);
        held.Value = held.Value with { AgeSeconds = ageSeconds, PreviousAgeSeconds = previousAgeSeconds };
    }

    // bodyStopsAtSeconds null: the body stops with the cast.
    public void End(int serial, float endedAtSeconds, float? bodyStopsAtSeconds = null)
    {
        HeldCast held = Held(serial);
        held.Value = held.Value with
        {
            EndedAtSeconds = endedAtSeconds,
            BodyStopsAtSeconds = bodyStopsAtSeconds ?? endedAtSeconds
        };
    }

    // Replaces the actor's. One of a negative age is not listed yet.
    public void Strengthen(int actorId, float ageSeconds, float totalSeconds, bool isLocal = false)
    {
        Strengthening value = At(actorId, isLocal, ageSeconds, totalSeconds);
        HeldStrengthening? held = _strengthenings.Find(other => other.Value.ActorId == actorId);
        if (held is null)
        {
            _strengthenings.Add(new HeldStrengthening { Value = value });
        }
        else
        {
            held.Value = value;
        }
    }

    // Every age moves on; for a cast the age before becomes PreviousAgeSeconds.
    public void Advance(float seconds)
    {
        foreach (HeldCast held in _casts)
        {
            float age = held.Value.AgeSeconds;
            held.Value = held.Value with { AgeSeconds = age + seconds, PreviousAgeSeconds = age };
        }

        foreach (HeldStrengthening held in _strengthenings)
        {
            Strengthening old = held.Value;
            held.Value = At(old.ActorId, old.IsLocal, old.AgeSeconds + seconds, old.TotalSeconds);
        }
    }

    // Serials go on.
    public void Clear()
    {
        _casts.Clear();
        _strengthenings.Clear();
    }

    private HeldCast Held(int serial) =>
        _casts.Find(held => held.Value.Serial == serial)
        ?? throw new ArgumentException($"No cast with serial {serial}.", nameof(serial));

    private static Strengthening At(int actorId, bool isLocal, float ageSeconds, float totalSeconds) => new()
    {
        ActorId = actorId,
        IsLocal = isLocal,
        AgeSeconds = ageSeconds,
        RemainingSeconds = Math.Clamp(totalSeconds - ageSeconds, 0f, totalSeconds),
        TotalSeconds = totalSeconds,
        EndedForSeconds = MathF.Max(0f, ageSeconds - totalSeconds)
    };
}
