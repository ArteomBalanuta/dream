using Dream.Application;
using OpenTK.Mathematics;

namespace Dream.Rendering.Hud;

public static class CombatTextProjection
{
    public const float FigureDepthMetres = 0.34f;
    public const float ScreenAnchorRiseFraction = 0.08f;     // of the window height

    public static float FigurePixels(in Matrix4 view, in Matrix4 projection, Vector3 worldAnchor, int viewportHeight) => 0f;

    public static bool TryProject(
        in FloatingCombatTextRenderState state, in Matrix4 view, in Matrix4 projection, Vector2i viewport,
        CameraViewMode viewMode, out FloatingCombatTextRenderState projected)
    {
        projected = state;
        return false;
    }
}
