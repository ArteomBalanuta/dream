using OpenTK.Mathematics;

namespace Dream.Client.Presentation;

// One accepted cast that waits for motion, or was handed to it.
internal readonly record struct SkillCast(string Key, Vector3 Direction, ReadOnlyMemory<float> Marks, double ArrivedSeconds);

internal sealed class SkillCastLine
{
    public const int Capacity = 8;

    public SkillCastLine(Action<string>? log = null)
    {
    }

    public int Count => 0;

    public void Add(string key, Vector3 direction, ReadOnlyMemory<float> marks, double arrivedSeconds)
    {
    }

    public bool TryTake(out SkillCast cast)
    {
        cast = default;
        return false;
    }

    public void DropCombatCasts()
    {
    }

    public void Clear()
    {
    }
}
