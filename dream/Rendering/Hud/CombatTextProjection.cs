using Dream.Application;
using Dream.Rendering.Models;
using OpenTK.Mathematics;

namespace Dream.Rendering.Hud;

// Where a combat number stands on screen this frame and how far it rises: the height of the player's
// standing figure as this camera draws it at the number's distance. GL-free.
public static class CombatTextProjection
{
    // The camera sees the figure's depth as well as its height: a box this deep matches the drawn player.
    public const float FigureDepthMetres = 0.34f;
    public const float ScreenAnchorRiseFraction = 0.08f;     // of the window height

    private static readonly float FigureHeightMetres = PlayerModelAssetDefinition.TargetWorldDimensions.Height;

    // Zero for an anchor at or behind the camera.
    public static float FigurePixels(in Matrix4 view, in Matrix4 projection, Vector3 worldAnchor, int viewportHeight)
    {
        float depth = Vector4.TransformRow(new Vector4(worldAnchor, 1f), view * projection).W;
        if (depth <= 0f)
        {
            return 0f;
        }

        // World up in view space is the view matrix's second row: Y runs up the screen, Z along the view.
        float metres = (FigureHeightMetres * MathF.Abs(view.M22)) + (FigureDepthMetres * MathF.Abs(view.M23));
        return metres * projection.M22 * viewportHeight * 0.5f / depth;
    }

    // Fills ScreenAnchor and FigurePixels. False: the number cannot be shown this frame.
    public static bool TryProject(
        in FloatingCombatTextRenderState state, in Matrix4 view, in Matrix4 projection, Vector2i viewport,
        CameraViewMode viewMode, out FloatingCombatTextRenderState projected)
    {
        Vector4 clip = Vector4.TransformRow(new Vector4(state.WorldAnchor, 1f), view * projection);
        bool visible = clip.W > 0f && clip.Z >= -clip.W && clip.Z <= clip.W;
        if (IncomingNumberAnchor.UsesScreenAnchor(state.Kind, viewMode, visible))
        {
            projected = state with
            {
                ScreenAnchor = IncomingNumberAnchor.ScreenAnchor(viewport.X, viewport.Y),
                FigurePixels = ScreenAnchorRiseFraction * viewport.Y
            };
            return true;
        }

        if (!visible)
        {
            projected = state;
            return false;
        }

        Vector2 screen = new(
            ((clip.X / clip.W) + 1f) * 0.5f * viewport.X,
            (1f - (clip.Y / clip.W)) * 0.5f * viewport.Y);
        projected = state with
        {
            ScreenAnchor = screen,
            FigurePixels = FigurePixels(view, projection, state.WorldAnchor, viewport.Y)
        };
        return true;
    }
}
