using Dream.Rendering.Lighting;
using OpenTK.Mathematics;

namespace Dream.Rendering.LookContracts;

/// <summary>Where a fire's flame rests and where its light stands. They are two points on purpose.</summary>
public static class FirePoints
{
    /// <summary>
    /// Metres a brazier's light stands above its flame. The flame rests 1.0 above its column, level with the top of a
    /// one metre step beside it, so a light there grazes that step and switches it on and off as it flickers.
    /// </summary>
    public const float BrazierLightLift = 0.8f;

    /// <summary>The resting flame of a collected light. For a brazier this is the placement, raised light or not.</summary>
    public static Vector3 Flame(in PointLight light) => light.Position - light.Wander;

    /// <summary>The resting flame of a brazier. Placements hold at any hour, also when no light is collected.</summary>
    public static Vector3 Flame(in PlacedLight brazier) => brazier.Position;

    /// <summary>Where the light of a brazier rests.</summary>
    public static Vector3 Light(in PlacedLight brazier) => brazier.Position + (Vector3.UnitY * BrazierLightLift);

    /// <summary>The same light, standing BrazierLightLift higher. Wander grows with it, so Flame does not move.</summary>
    public static PointLight Raised(in PointLight brazier)
    {
        Vector3 lift = Vector3.UnitY * BrazierLightLift;
        return brazier with { Position = brazier.Position + lift, Wander = brazier.Wander + lift };
    }
}
