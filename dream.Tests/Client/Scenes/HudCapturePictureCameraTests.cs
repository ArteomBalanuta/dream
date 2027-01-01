using System.Text.Json.Nodes;
using Dream.Application;
using Dream.Client.CameraControl;
using Dream.Client.Presentation;
using Dream.Client.Scenes;
using Dream.Rendering.Models;
using Dream.Tests.Integration;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// The picture tool draws with the numbers of tools/ui-assets/pictures/camera.json. They are the game's camera, so a
// picture shows a figure at the size and angle a capture would.
public class HudCapturePictureCameraTests
{
    private static JsonNode Camera() => JsonNode.Parse(File.ReadAllText(
        Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "pictures", "camera.json")))!;

    private static float Number(JsonNode camera, string name) => (float)camera[name]!.GetValue<double>();

    [Fact]
    public void TheCameraFileHoldsTheIsometricView()
    {
        JsonNode camera = Camera();

        Assert.Equal(IsometricView.PitchDegrees, Number(camera, "pitch"));
        Assert.Equal(IsometricView.YawDegrees, Number(camera, "yaw"));
        Assert.Equal(IsometricView.FieldOfViewDegrees, Number(camera, "fieldOfView"));
        Assert.Equal(IsometricView.Distance, Number(camera, "distance"));
        JsonArray range = camera["distanceRange"]!.AsArray();
        Assert.Equal(TacticalCameraSettings.Default.MinDistance, (float)range[0]!.GetValue<double>());
        // The contract names whole metres: the game's farthest zoom, a little under 22, rounded up.
        Assert.Equal(MathF.Ceiling(TacticalCameraSettings.Default.MaxDistance), (float)range[1]!.GetValue<double>());
    }

    [Fact]
    public void TheCameraFileHoldsThePlayersHeightAndEye()
    {
        JsonNode camera = Camera();

        Assert.Equal(PlayerModelAssetDefinition.TargetWorldDimensions.Height, Number(camera, "figureHeight"), 5);
        // Above the feet: the body's centre over them, then the eye over the centre.
        float eye = -PlayerModelAssetDefinition.BodyCenterToFootOffset.Y + new GameSettings(new Vector2i(1440, 1024)).EyeHeightOffset;
        Assert.Equal(eye, Number(camera, "eyeHeight"), 5);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(90f)]
    [InlineData(225f)]
    public void AProjectedBoxLiesWhereActorboxPutsIt(float turnDegrees)
    {
        JsonNode camera = Camera();
        Vector2i size = new((int)Number(camera, "width"), (int)Number(camera, "height"));
        float height = Number(camera, "figureHeight"), eyeHeight = Number(camera, "eyeHeight");

        // A box about as large as the player, off centre, turned as the tool turns a figure.
        Matrix4 turn = Matrix4.CreateRotationY(MathHelper.DegreesToRadians(turnDegrees));
        List<Vector3> corners = [];
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new((i & 1) == 0 ? -0.35f : 0.5f, (i & 2) == 0 ? 0f : height, (i & 4) == 0 ? -0.2f : 0.3f);
            corners.Add(Vector3.TransformPosition(corner, turn));
        }

        Vector3 target = new(0f, eyeHeight, 0f);
        Vector3 eye = target + IsometricView.FocusToCamera;
        Matrix4 viewProjection = Matrix4.LookAt(eye, target, Vector3.UnitY) *
            IsometricView.CreateProjection(size.X / (float)size.Y);
        PlayScene.ProjectBounds(corners, viewProjection, size, out float x0, out float y0, out float x1, out float y1, out int behind);
        Assert.Equal(0, behind);

        // As pictures/draw.py projects, from the file's numbers alone.
        float pitch = MathHelper.DegreesToRadians(Number(camera, "pitch"));
        float yaw = MathHelper.DegreesToRadians(Number(camera, "yaw"));
        Vector3 back = new(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Sin(pitch), MathF.Cos(pitch) * MathF.Sin(yaw));
        Vector3 from = new Vector3(0f, eyeHeight, 0f) + (back * Number(camera, "distance"));
        Vector3 right = Vector3.Normalize(Vector3.Cross(-back, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, -back);
        float focal = size.Y / 2f / MathF.Tan(MathHelper.DegreesToRadians(Number(camera, "fieldOfView")) / 2f);
        List<Vector2> pixels = [.. corners.Select(corner =>
        {
            Vector3 seen = corner - from;
            float depth = Vector3.Dot(seen, -back);
            return new Vector2(
                (size.X / 2f) + (focal * Vector3.Dot(seen, right) / depth),
                (size.Y / 2f) - (focal * Vector3.Dot(seen, up) / depth));
        })];

        Assert.InRange(pixels.Min(p => p.X), x0 - 1f, x0 + 1f);
        Assert.InRange(pixels.Min(p => p.Y), y0 - 1f, y0 + 1f);
        Assert.InRange(pixels.Max(p => p.X), x1 - 1f, x1 + 1f);
        Assert.InRange(pixels.Max(p => p.Y), y1 - 1f, y1 + 1f);
    }
}
