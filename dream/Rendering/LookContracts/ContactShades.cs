using OpenTK.Mathematics;

namespace Dream.Rendering.LookContracts;

// One soft dark spot on the ground under something that stands still.
// Center: world position ON the top face (the reader adds its own lift).
// Radius: half the side of the square quad. With the blob cell the shade is gone at 0.75 * Radius.
// Strength: alpha of the quad, 0..MaxStrength. Overlapping spots multiply.
public readonly record struct ContactShade(Vector3 Center, float Radius, float Strength);

// The spots of one frame. Render thread only.
public sealed class ContactShades
{
    public const int Capacity = 256;
    public const float MinRadius = 0.05f;
    public const float MaxRadius = 3f;
    public const float MaxStrength = 0.6f;

    private readonly ContactShade[] _shades = new ContactShade[Capacity];

    // 0..Capacity
    public int Count { get; private set; }

    // Refused since Clear because the list was full.
    public int Dropped { get; private set; }

    // ArgumentOutOfRangeException outside 0..Count-1.
    public ref readonly ContactShade this[int index]
    {
        get
        {
            // Against Count, not the array: what lies behind it is left over from before a Clear.
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return ref _shades[index];
        }
    }

    // Count = 0, Dropped = 0
    public void Clear()
    {
        Count = 0;
        Dropped = 0;
    }

    // False, and nothing stored, if a value is not finite, if radius or strength is at or below 0, or if the list is
    // full (only then Dropped rises). Radius is clamped to MinRadius..MaxRadius and strength to MaxStrength.
    public bool Add(Vector3 center, float radius, float strength)
    {
        // Bad values go first, so that they never count as dropped.
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z)
            || !float.IsFinite(radius) || !float.IsFinite(strength)
            || radius <= 0f || strength <= 0f)
        {
            return false;
        }

        if (Count == Capacity)
        {
            Dropped++;
            return false;
        }

        _shades[Count++] = new ContactShade(center, Math.Clamp(radius, MinRadius, MaxRadius), Math.Min(strength, MaxStrength));
        return true;
    }
}
