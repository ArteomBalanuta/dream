using Dream.Client.Presentation;
using Dream.Simulation.Players;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.Figure;

/// <summary>
/// The play camera on a figure whose body centre is the origin, at 1440 x 1024. It looks at the player's eye.
/// </summary>
internal static class BodyScreen
{
    public const int Width = 1440;
    public const int Height = 1024;

    /// <summary>The eye above the body centre at 1fbfac0d (PlayerSimulationTuning.EyeHeightOffset).</summary>
    public const float EyeAboveCentre = .35f;

    public static (Matrix4 View, Matrix4 Projection, Vector3 Eye) Camera()
    {
        Camera camera = new(Vector3.Zero);
        IsometricView.ResolveInto(new Vector3(0f, EyeAboveCentre, 0f), camera);
        return (camera.GetViewMatrix(), IsometricView.CreateProjection((float)Width / Height), camera.Position);
    }

    /// <summary>The pixel, from the top left, that a world point lands on.</summary>
    public static Vector2 Pixel(Vector3 world)
    {
        (Matrix4 view, Matrix4 projection, _) = Camera();
        Vector4 clip = new Vector4(world, 1f) * view * projection;
        return new Vector2(((clip.X / clip.W) + 1f) / 2f * Width, (1f - (clip.Y / clip.W)) / 2f * Height);
    }

    /// <summary>"Within 1 px": one pixel is all a player could see move.</summary>
    public const float PixelTolerance = 1f;

    public static bool Lands(Vector2 measured, Vector2 recorded) => (measured - recorded).Length <= PixelTolerance;
}
