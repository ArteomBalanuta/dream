using Dream.Rendering.Effects;

namespace Dream.Rendering.SkillEffects;

// Writes the held quads of the skills within their budget.
public sealed class HeldQuads
{
    public const float MaxArea = 700f;

    public int Count => 0;

    public float Area => 0f;

    public int End => 0;

    public float Strength { get; set; } = 1f;

    public void Begin(FxInstance[] destination, int start)
    {
    }

    // False when the quad was not taken.
    public bool TryAdd(in FxInstance quad) => false;

    internal (int Count, float Area) Save() => default;

    internal void Restore((int Count, float Area) state)
    {
    }
}
