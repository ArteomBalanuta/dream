using Dream.Rendering.Effects;

namespace Dream.Rendering.SkillEffects;

// Writes the held quads of the skills within their budget.
public sealed class HeldQuads
{
    public const float MaxArea = 700f;                       // m², quad by quad: 4 x HalfSize² x max(1, Stretch)

    private FxInstance[] _destination = [];
    private int _start;
    private int _room;

    public int Count { get; private set; }

    public float Area { get; private set; }

    // The index after the last quad.
    public int End => _start + Count;

    // How many quads the frame can hold.
    internal int Room => _room;

    // How many quads have not fitted since Begin, by their number or their area. Restore keeps it.
    internal int Refused { get; private set; }

    // 0..1, scales all four channels of what is added; 0 writes nothing.
    public float Strength { get; set; } = 1f;

    // At most SkillFxDirector.HeldBudget quads, and what the array holds.
    public void Begin(FxInstance[] destination, int start)
    {
        ArgumentNullException.ThrowIfNull(destination);
        _destination = destination;
        _start = start;
        _room = start >= 0 && start < destination.Length
            ? Math.Min(destination.Length - start, SkillFxDirector.HeldBudget)
            : 0;
        Count = 0;
        Area = 0f;
        Refused = 0;
        Strength = 1f;
    }

    // False: no room, no Begin, a value that is not finite, or nothing to show.
    public bool TryAdd(in FxInstance quad)
    {
        if (!(Strength > 0f) ||
            !float.IsFinite(quad.Position.X) || !float.IsFinite(quad.Position.Y) || !float.IsFinite(quad.Position.Z) ||
            !float.IsFinite(quad.HalfSize) || !float.IsFinite(quad.Rotation) || !float.IsFinite(quad.Frame) ||
            !float.IsFinite(quad.DepthBias) || !float.IsFinite(quad.Stretch))
        {
            return false;
        }

        float area = 4f * quad.HalfSize * quad.HalfSize * MathF.Max(1f, quad.Stretch);
        if (Count >= _room || !(Area + area <= MaxArea))
        {
            Refused++;
            return false;
        }

        ref FxInstance written = ref _destination[_start + Count];
        written = quad;
        if (Strength < 1f)
        {
            written.Color = Scaled(quad.Color, Strength);
        }

        Count++;
        Area += area;
        return true;
    }

    internal (int Count, float Area) Save() => (Count, Area);

    // Forgets what was added since.
    internal void Restore((int Count, float Area) state) => (Count, Area) = state;

    private static uint Scaled(uint color, float strength)
    {
        uint Channel(int shift) => (uint)((((color >> shift) & 255u) * strength) + 0.5f) << shift;
        return Channel(0) | Channel(8) | Channel(16) | Channel(24);
    }
}
