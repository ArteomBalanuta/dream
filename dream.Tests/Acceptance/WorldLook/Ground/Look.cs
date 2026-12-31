using Dream.Simulation.World;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

// Bringing a place of the shipped map under the camera, and what the server's map says lies where. The floor is the
// cells of height 0, so its top is at 1.
internal static class Look
{
    public const float Top = 1f;

    public static GeometryMaterialId? Floor(Stage stage, float x, float z) =>
        stage.World.Map.TryGetCubeAtCell((int)MathF.Floor(x), 0, (int)MathF.Floor(z))?.MaterialId;

    public static bool Open(Stage stage, float x, float z) =>
        x >= 0f && z >= 0f && x < stage.World.Map.Width && z < stage.World.Map.Depth
        && Floor(stage, x, z) != null
        && stage.World.Map.TryGetCubeAtCell((int)MathF.Floor(x), 1, (int)MathF.Floor(z)) is not { IsSolid: true };

    // Puts the player on the open cell nearest to the place and waits until the picture is of it.
    public static void At(Stage stage, float x, float z)
    {
        Vector2 wanted = new(x, z);
        Vector2 cell = Enumerable.Range(-4, 9)
            .SelectMany(dx => Enumerable.Range(-4, 9).Select(dz => new Vector2(MathF.Floor(x) + dx + 0.5f, MathF.Floor(z) + dz + 0.5f)))
            .Where(c => Open(stage, c.X, c.Y))
            .OrderBy(c => (c - wanted).LengthSquared)
            .First();
        stage.Dev("clear 200");
        stage.Dev(FormattableString.Invariant($"tp {cell.X:0.0} {cell.Y:0.0}"));
        for (int i = 0; i < 300 && (stage.Player.Xz - cell).Length >= 0.7f; i++)
        {
            stage.Step();
            Thread.Sleep(1);
        }

        Assert.True((stage.Player.Xz - cell).Length < 0.7f, $"{stage.Late.Id}: the player was sent to {cell} and stands at {stage.Player}");
        stage.Step(30, 0.1);
        stage.Step(2);
    }
}
