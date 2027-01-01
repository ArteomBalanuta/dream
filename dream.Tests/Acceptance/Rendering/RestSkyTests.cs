using Dream.Rendering.Sky;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// The sky at midnight, sunrise, noon and sunset, each seen toward the body that is up.
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class RestSkyTests
{
    // Wide and tilted up, so one picture holds the horizon and a body 60 degrees above it.
    private const float FieldOfViewDegrees = 100f;

    private const float TiltDegrees = 30f;

    // The compass directions of the noon sun and of sunrise on the ground, as 1fbfac0d has them. Literals, so
    // that a sun that moved shows as a difference and does not take the camera with it.
    private static readonly Vector3 Noon = new(-.3162278f, 0f, -.9486833f);

    private static readonly Vector3 East = new(.9486833f, 0f, -.3162278f);

    [AcceptanceFact("R194")]
    public void SkyLooksAsToday() => RestStage.Run(stage =>
    {
        using var sky = new SkyRenderer();
        (string Name, float TimeOfDay, Vector3 Look)[] pictures =
        [
            ("midnight", 0f, Noon), ("sunrise", .25f, East), ("noon", .5f, Noon), ("sunset", .75f, -East),
        ];
        Matrix4 projection = Matrix4.CreatePerspectiveFieldOfView(
            MathHelper.DegreesToRadians(FieldOfViewDegrees), (float)RestStage.Width / RestStage.Height, .1f, 100f);
        var measured = new List<(string, byte[])>();
        foreach ((string name, float time, Vector3 look) in pictures)
        {
            float tilt = MathHelper.DegreesToRadians(TiltDegrees);
            Vector3 front = (look * MathF.Cos(tilt)) + (Vector3.UnitY * MathF.Sin(tilt));
            Matrix4 view = Matrix4.LookAt(Vector3.Zero, front, Vector3.UnitY);
            SkyState state = SkyModel.Evaluate(time);
            byte[] picture = stage.Picture(Vector3.Zero, () => sky.Draw(in state, view, projection));
            measured.Add((name, RestTiles.Means(picture, RestStage.Width, RestStage.Height)));
        }

        RestTiles.Check("R194", nameof(RestSkyValues), RestSkyValues.Recorded, measured);
    });
}
