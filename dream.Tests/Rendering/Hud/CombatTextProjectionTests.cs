using OpenTK.Mathematics;
using Xunit;
using Dream.Application;
using Dream.Client.CameraControl;
using Dream.Client.Presentation;
using Dream.Rendering.Hud;
using Dream.Simulation.Combat;
using Dream.Simulation.Players;

namespace Dream.Tests.Rendering.Hud;

public class CombatTextProjectionTests
{
    private const float FigureHeight = 1.2f;
    private const float FigureDepth = 0.34f;

    private static readonly Vector3 Anchor = new(3f, FigureHeight * 0.5f, -2f);

    private static (Matrix4 View, Matrix4 Projection) Orbit(Vector3 focus, float distance, Vector2i viewport, float pitch = IsometricView.PitchDegrees)
    {
        Vector3 toCamera = IsometricView.FocusToCameraFor(IsometricView.YawDegrees, pitch, distance);
        Camera camera = new(focus + toCamera);
        camera.SetFacing(-toCamera);
        return (camera.GetViewMatrix(), IsometricView.CreateProjection((float)viewport.X / viewport.Y, distance));
    }

    private static float ScreenY(Vector3 world, in Matrix4 view, in Matrix4 projection, int lines)
    {
        Vector4 clip = Vector4.TransformRow(new Vector4(world, 1f), view * projection);
        return (1f - (clip.Y / clip.W)) * 0.5f * lines;
    }

    // Height on screen of the standing figure's box, centred on the anchor, measured corner by corner.
    private static float ProjectedBoxHeight(in Matrix4 view, in Matrix4 projection, int lines)
    {
        Vector3 forward = -IsometricView.FocusToCameraFor(IsometricView.YawDegrees, 0f, 1f);
        float top = float.MaxValue;
        float bottom = float.MinValue;
        foreach (float up in new[] { -0.5f, 0.5f })
        {
            foreach (float along in new[] { -0.5f, 0.5f })
            {
                Vector3 corner = Anchor + new Vector3(0f, up * FigureHeight, 0f) + (forward * along * FigureDepth);
                float y = ScreenY(corner, view, projection, lines);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        }

        return bottom - top;
    }

    private static FloatingCombatTextRenderState State(Vector3 anchor, FloatingCombatTextKind kind = FloatingCombatTextKind.Regular) =>
        new("12", anchor, 0.3f, 0.5f, 0.1f, 1f, 1f, FloatingCombatTextStyles.Resolve(kind), 0, kind, 0.4f, 1, 1);

    [Theory]
    [InlineData(1920, 1080, 98f)]
    [InlineData(1440, 1024, 93f)]
    public void FigurePixels_MatchesTheMeasuredPlayerAtTheDefaultCamera(int width, int height, float measured)
    {
        (Matrix4 view, Matrix4 projection) = Orbit(Anchor, IsometricView.Distance, new Vector2i(width, height));

        float figure = CombatTextProjection.FigurePixels(view, projection, Anchor, height);

        Assert.InRange(figure, measured - 1.5f, measured + 1.5f);
    }

    public static TheoryData<int, float> WindowsAndZooms()
    {
        TheoryData<int, float> data = new();
        foreach (int lines in new[] { 720, 1080, 1440 })
        {
            foreach (float distance in new[] { TacticalCameraSettings.Default.MinDistance, IsometricView.Distance, TacticalCameraLimits.MaxDistance })
            {
                data.Add(lines, distance);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(WindowsAndZooms))]
    public void ANumberRisesAboutOneProjectedFigure(int lines, float distance)
    {
        Vector2i viewport = new(lines * 16 / 9, lines);
        (Matrix4 view, Matrix4 projection) = Orbit(Anchor, distance, viewport);

        Assert.True(CombatTextProjection.TryProject(State(Anchor), view, projection, viewport, CameraViewMode.Isometric, out FloatingCombatTextRenderState projected));
        float rise = FloatingCombatTextMotion.ClassicRisePixels(FloatingCombatTextMotion.ClassicLifetime, projected.FigurePixels);

        float box = ProjectedBoxHeight(view, projection, lines);
        Assert.InRange(rise / box, 0.8f, 1.2f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(20f)]
    [InlineData(70f)]
    public void FigurePixels_FollowsTheCameraPitch(float pitch)
    {
        Vector2i viewport = new(1920, 1080);
        (Matrix4 view, Matrix4 projection) = Orbit(Anchor, IsometricView.Distance, viewport, pitch);

        float figure = CombatTextProjection.FigurePixels(view, projection, Anchor, viewport.Y);

        Assert.InRange(figure / ProjectedBoxHeight(view, projection, viewport.Y), 0.95f, 1.05f);
    }

    [Fact]
    public void Projected_StandsOnTheAnchorAndKeepsEverythingElse()
    {
        Vector2i viewport = new(1280, 720);
        (Matrix4 view, Matrix4 projection) = Orbit(Vector3.Zero, IsometricView.Distance, viewport);

        Assert.True(CombatTextProjection.TryProject(State(Vector3.Zero), view, projection, viewport, CameraViewMode.ThirdPerson, out FloatingCombatTextRenderState projected));

        // The focus of the camera is the middle of the window.
        Assert.Equal(640f, projected.ScreenAnchor.X, 1);
        Assert.Equal(360f, projected.ScreenAnchor.Y, 1);
        Assert.True(projected.FigurePixels > 0f);
        Assert.Equal(State(Vector3.Zero) with { ScreenAnchor = projected.ScreenAnchor, FigurePixels = projected.FigurePixels }, projected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OwnNumberAtTheFixedSpot_RisesLessThanATenthOfTheWindow(bool anchorBehindCamera)
    {
        Vector2i viewport = new(1920, 1080);
        (Matrix4 view, Matrix4 projection) = Orbit(Vector3.Zero, IsometricView.Distance, viewport);
        Vector3 anchor = anchorBehindCamera ? IsometricView.FocusToCamera * 2f : Vector3.Zero;
        CameraViewMode mode = anchorBehindCamera ? CameraViewMode.ThirdPerson : CameraViewMode.FirstPerson;

        Assert.True(CombatTextProjection.TryProject(State(anchor, FloatingCombatTextKind.Incoming), view, projection, viewport, mode, out FloatingCombatTextRenderState projected));

        Assert.Equal(IncomingNumberAnchor.ScreenAnchor(1920, 1080), projected.ScreenAnchor);
        float rise = FloatingCombatTextMotion.ClassicRisePixels(FloatingCombatTextMotion.ClassicLifetime, projected.FigurePixels);
        Assert.InRange(rise, 1f, 0.1f * viewport.Y);
    }

    [Fact]
    public void AnotherNumberBehindTheCamera_IsNotShown()
    {
        Vector2i viewport = new(1920, 1080);
        (Matrix4 view, Matrix4 projection) = Orbit(Vector3.Zero, IsometricView.Distance, viewport);
        Vector3 behind = IsometricView.FocusToCamera * 2f;

        Assert.False(CombatTextProjection.TryProject(State(behind), view, projection, viewport, CameraViewMode.ThirdPerson, out _));
        Assert.Equal(0f, CombatTextProjection.FigurePixels(view, projection, behind, viewport.Y));
    }

    [Fact]
    public void ANumberBeyondTheFarPlane_IsNotShown()
    {
        Vector2i viewport = new(1920, 1080);
        (Matrix4 view, Matrix4 projection) = Orbit(Vector3.Zero, IsometricView.Distance, viewport);
        Vector3 beyond = -IsometricView.FocusToCamera * 20f;

        Assert.False(CombatTextProjection.TryProject(State(beyond), view, projection, viewport, CameraViewMode.ThirdPerson, out _));
    }
}
