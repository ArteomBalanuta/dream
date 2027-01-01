using Dream.Rendering.Actors;
using OpenTK.Mathematics;

namespace Dream.Rendering.Look;

// The mean paint of what is seen of a dressed figure.
public static class DressedPaint
{
    public static Vector3 Of(Vector3 bodyPaint, in PlayerEquipmentVisuals equipment) => bodyPaint;
}
