using OpenTK.Mathematics;

namespace Dream.Rendering.SkillEffects;

// The ground probes left in this frame, shared by all casts.
internal sealed class ProbeBudget
{
    public const int PerFrame = 24;

    public int Left { get; set; } = PerFrame;
}

// What a cast remembers from frame to frame, in fixed arrays.
internal sealed class CastMemory
{
    public const int Heights = 24, Places = 8;

    public CastMemory(ISkillFxWorld world, ProbeBudget budget)
    {
    }

    public int PlaceCount => 0;

    public bool TryHeight(int place, Vector3 near, out float y)
    {
        y = 0f;
        return false;
    }

    // Takes the places 0 to 8.
    public bool TryRingHeight(Vector3 centre, float radius, out float y)
    {
        y = 0f;
        return false;
    }

    // Body centres, newest first, one every 2 ticks.
    public Vector3 PlaceBefore(int index) => default;

    // Keeps where the body is at this age.
    public void Record(Vector3 body, float ageSeconds)
    {
    }

    public float FreeLength(int line, Vector3 from, Vector3 direction, float range) => 0f;

    public void Reset()
    {
    }
}
