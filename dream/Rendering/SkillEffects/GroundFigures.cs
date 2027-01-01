using Dream.Rendering.Effects;
using Vector3 = OpenTK.Mathematics.Vector3;

namespace Dream.Rendering.SkillEffects;

// Figures on the ground that several looks share. Pure functions.
public static class GroundFigures
{
    // A ring of count flat cuts on a radius. Returns how many quads were written into the span.
    public static int CutRing(Vector3 centre, float radius, int count, float turn, float fill, Span<FxInstance> into) =>
        throw new NotImplementedException();
}
