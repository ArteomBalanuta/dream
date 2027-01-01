using Dream.Rendering.SkillContracts;
using Dream.Simulation.SkillContracts;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.SkillEffects.Support;

// A cast list in fixed arrays: it allocates nothing when it is read or moved on, and takes any key.
// A cast leaves it LingerSeconds after its last mark, or after its end and its body's stop.
internal sealed class HandCasts : IRunningCasts
{
    private readonly RunningCast[] _casts = new RunningCast[RunningCast.MaxCasts];
    private readonly Strengthening[] _strengthenings = new Strengthening[RunningCast.MaxCasts];
    private int _serial;

    public int Count { get; private set; }

    public ref readonly RunningCast this[int index] => ref _casts[index];

    public int StrengtheningCount { get; private set; }

    public ref readonly Strengthening StrengtheningAt(int index) => ref _strengthenings[index];

    public bool TryGetNewest(int casterActorId, out RunningCast cast)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            if (_casts[i].CasterActorId == casterActorId)
            {
                cast = _casts[i];
                return true;
            }
        }

        cast = default;
        return false;
    }

    public bool TryGetStrengthening(int actorId, out Strengthening strengthening)
    {
        for (int i = 0; i < StrengtheningCount; i++)
        {
            if (_strengthenings[i].ActorId == actorId)
            {
                strengthening = _strengthenings[i];
                return true;
            }
        }

        strengthening = default;
        return false;
    }

    // Marks null: those of the shipped skill.
    public int Add(string key, int actor = 1, float age = 0f, bool local = false, Vector3 origin = default,
        Vector3? direction = null, Vector3? target = null, float[]? marks = null)
    {
        _casts[Count++] = new RunningCast
        {
            CasterActorId = actor,
            IsLocal = local,
            Serial = ++_serial,
            SkillKey = key,
            AgeSeconds = age,
            PreviousAgeSeconds = -1f,
            Marks = marks is null ? SkillTiming.Of(key).MarkSeconds : marks,
            Origin = origin,
            Direction = direction ?? Vector3.UnitX,
            Target = target,
            EndedAtSeconds = float.PositiveInfinity,
            BodyStopsAtSeconds = float.PositiveInfinity
        };
        return _serial;
    }

    public void Advance(float seconds)
    {
        int kept = 0;
        for (int i = 0; i < Count; i++)
        {
            RunningCast cast = _casts[i];
            float age = cast.AgeSeconds;
            cast = cast with { AgeSeconds = age + seconds, PreviousAgeSeconds = age };
            float last = cast.Marks.Length > 0 ? cast.Marks.Span[^1] : 0f;
            float stops = MathF.Min(last, MathF.Max(cast.EndedAtSeconds, cast.BodyStopsAtSeconds));
            if (cast.AgeSeconds - stops < RunningCast.LingerSeconds || !float.IsFinite(cast.AgeSeconds))
            {
                _casts[kept++] = cast;
            }
        }

        Count = kept;
    }

    public ref RunningCast Of(int serial)
    {
        for (int i = 0; i < Count; i++)
        {
            if (_casts[i].Serial == serial)
            {
                return ref _casts[i];
            }
        }

        throw new ArgumentException($"No cast with serial {serial}.", nameof(serial));
    }

    public void End(int serial, float at, float? bodyStopsAt = null)
    {
        ref RunningCast cast = ref Of(serial);
        cast = cast with { EndedAtSeconds = at, BodyStopsAtSeconds = bodyStopsAt ?? at };
    }

    public void Remove(int serial)
    {
        int kept = 0;
        for (int i = 0; i < Count; i++)
        {
            if (_casts[i].Serial != serial)
            {
                _casts[kept++] = _casts[i];
            }
        }

        Count = kept;
    }

    // Empties the list; serials go on, so that no cast is taken for an earlier one.
    public void Clear() => (Count, StrengtheningCount) = (0, 0);

    public void Strengthen(int actor, float age, float total, bool local = false) =>
        _strengthenings[StrengtheningCount++] = new Strengthening
        {
            ActorId = actor,
            IsLocal = local,
            AgeSeconds = age,
            RemainingSeconds = MathF.Max(0f, total - age),
            TotalSeconds = total
        };
}
