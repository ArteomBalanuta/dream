using OpenTK.Mathematics;

namespace Dream.Rendering.LookContracts;

// The shift of the finished picture of the world for this frame. Render thread only.
public sealed class ScreenKick
{
    // Never more than this fraction of the picture's height: 6.5 px at 1080.
    public const float MaxShift = 0.006f;

    // Fractions of the height; +X moves the picture right, +Y up. Already scaled by the shake setting.
    public Vector2 Shift { get; private set; }

    // How much the picture is enlarged about its centre so that no edge shows: 1 / (1 - 2m), m the larger of |X| and |Y|. 1 at rest.
    public float CoverScale => throw new NotImplementedException();

    // Clamps the length to MaxShift; a value that is not finite becomes zero.
    public void Set(Vector2 shift) => throw new NotImplementedException();

    public void Clear() => throw new NotImplementedException();
}
