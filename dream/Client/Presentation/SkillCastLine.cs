using OpenTK.Mathematics;

namespace Dream.Client.Presentation;

// One accepted cast that waits for motion, or was handed to it.
internal readonly record struct SkillCast(string Key, Vector3 Direction, ReadOnlyMemory<float> Marks, double ArrivedSeconds);

// The casts of one player that motion has not taken yet. Motion takes one a frame, so casts that
// arrive together wait here in the order they came. A fixed ring: nothing allocates.
internal sealed class SkillCastLine
{
    public const int Capacity = 8;

    private readonly SkillCast[] _casts = new SkillCast[Capacity];
    private readonly Action<string> _log;
    private int _first;
    private bool _overflowLogged;

    public SkillCastLine(Action<string>? log = null)
    {
        _log = log ?? Console.WriteLine;
    }

    public int Count { get; private set; }

    // A ninth cast pushes out the oldest, which is logged once.
    public void Add(string key, Vector3 direction, ReadOnlyMemory<float> marks, double arrivedSeconds)
    {
        if (Count == Capacity)
        {
            TryTake(out _);
            if (!_overflowLogged)
            {
                _overflowLogged = true;
                _log($"[motion] more than {Capacity} casts wait; the oldest is not shown");
            }
        }

        _casts[(_first + Count) % Capacity] = new SkillCast(key, direction, marks, arrivedSeconds);
        Count++;
    }

    public bool TryTake(out SkillCast cast)
    {
        if (Count == 0)
        {
            cast = default;
            return false;
        }

        cast = _casts[_first];
        _casts[_first] = default;
        _first = (_first + 1) % Capacity;
        Count--;
        return true;
    }

    // The actor left Combat: the casts that need it are gone, the others keep their order.
    public void DropCombatCasts()
    {
        for (int left = Count; left > 0; left--)
        {
            TryTake(out SkillCast cast);
            if (!SkillCastFacts.NeedsCombat(cast.Key))
            {
                Add(cast.Key, cast.Direction, cast.Marks, cast.ArrivedSeconds);
            }
        }
    }

    public void Clear()
    {
        while (TryTake(out _))
        {
        }
    }
}
