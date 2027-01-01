using OpenTK.Mathematics;

namespace Dream.Rendering.Outfit;

// The red flash of a hit, as a tint offset for body and gear.
internal static class ActorFlash
{
    private static readonly Vector3 PerUnit = new(.9f, -.55f, -.55f);

    internal static Vector3 Offset(float flash) => flash * PerUnit;
}
