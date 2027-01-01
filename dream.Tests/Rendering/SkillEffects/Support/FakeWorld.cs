using Dream.Rendering.SkillEffects;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.SkillEffects.Support;

// Bodies and ground as a test sets them. It allocates nothing when it is asked.
internal sealed class FakeWorld : ISkillFxWorld
{
    public Dictionary<int, Vector3> Bodies { get; } = [];
    public HashSet<int> Bows { get; } = [];

    // Null: flat ground at height 0. The function answers null where there is no ground.
    public Func<Vector3, float?>? Ground { get; set; }

    public float Free { get; set; } = float.PositiveInfinity;
    public int GroundProbes { get; private set; }
    public int LineProbes { get; private set; }

    public bool TryBody(int actorId, out Vector3 centre) => Bodies.TryGetValue(actorId, out centre);

    public bool TryGround(Vector3 near, out float y)
    {
        GroundProbes++;
        float? ground = Ground is null ? 0f : Ground(near);
        y = ground ?? 0f;
        return ground.HasValue;
    }

    public float FreeLength(Vector3 origin, Vector3 direction, float range)
    {
        LineProbes++;
        return MathF.Min(Free, range);
    }

    public bool HoldsBow(int actorId) => Bows.Contains(actorId);
}
