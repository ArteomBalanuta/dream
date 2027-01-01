using System.Collections;
using Dream.Rendering.Lighting;
using Dream.Rendering.LookContracts;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Sun;

// One day on the real scene, looked at once and shared by the tests of this folder: the frame lighting at the four times of
// day and minute by minute, the held torch, the walls the default camera sees, and a midnight picture away from every fire.
internal sealed class SunDay
{
    private const float Noon = 12f;
    private const float Midnight = 0f;

    private static readonly Lazy<SunDay> s_day = new(Look);

    public FrameLighting AtDawn { get; private set; }

    public FrameLighting AtNoon { get; private set; }

    public FrameLighting AtDusk { get; private set; }

    public FrameLighting AtNight { get; private set; }

    // One lighting for every minute of the day, from midnight.
    public FrameLighting[] Minutes { get; } = new FrameLighting[24 * 60];

    // The two wall directions that face the default camera, and the side of an upright figure that faces it.
    public Vector3[] CameraWalls { get; private set; } = [];

    public Vector3 TowardCamera { get; private set; }

    public Vector3 Feet { get; private set; }

    public PointLight[] TorchAtNoon { get; private set; } = [];

    public PointLight[] TorchAtMidnight { get; private set; } = [];

    // The middle half of the finished midnight picture, as luma, with every fire put out.
    public float[] MidnightWithoutFires { get; private set; } = [];

    // Fire lights that were still there when that picture was taken.
    public int FireLightsLeft { get; private set; }

    // Why the fires could not be put out; only R021 needs that, so it fails no other test.
    public string? FiresNotPutOut { get; private set; }

    // A failure of the shared look carries the id of the test that asked.
    public static SunDay For(string id)
    {
        try
        {
            return s_day.Value;
        }
        catch (Exception ex)
        {
            Assert.Fail($"{id}: the day could not be looked at on the scene: {ex.Message}");
            throw;
        }
    }

    private static SunDay Look()
    {
        SunDay day = new();
        Stage.Run("R011", day.Capture);
        return day;
    }

    private void Capture(Stage stage)
    {
        stage.ShowHour(Noon);
        AtNoon = stage.Lighting;
        TorchAtNoon = Held(stage);
        Feet = stage.Player;
        Matrix4 view = stage.Render.LastWorldCamera!.GetViewMatrix();
        Vector3[] sides = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ];
        CameraWalls = [.. sides.Where(side => Vector3.TransformNormal(side, view).Z > 0f)];
        TowardCamera = CameraWalls.Aggregate(Vector3.Zero, (sum, wall) => sum + wall).Normalized();

        stage.ShowHour(Midnight);
        AtNight = stage.Lighting;
        TorchAtMidnight = Held(stage);
        stage.ShowHour(DayLook.DawnPeak);
        AtDawn = stage.Lighting;
        stage.ShowHour(DayLook.DuskPeak);
        AtDusk = stage.Lighting;

        for (int minute = 0; minute < Minutes.Length; minute++)
        {
            stage.Render.TimeOfDayOverride.Hours = minute / 60f;
            stage.Step();
            Minutes[minute] = stage.Lighting;
        }

        try
        {
            LookAwayFromFires(stage);
        }
        catch (Xunit.Sdk.XunitException ex)
        {
            FiresNotPutOut = ex.Message;
        }
    }

    private static PointLight[] Held(Stage stage) => [.. stage.Lights.Where(light => light.CarrierActorId != 0)];

    // The braziers stand too close for any place to be free of them, so the fires are put out instead: the player's torch
    // is put away and the braziers of this scene are forgotten.
    private void LookAwayFromFires(Stage stage)
    {
        stage.ShowHour(Midnight);
        stage.BeforeTick = () => stage.Late.Set(stage.Scene, "_localHeldLight", HeldLightKind.None);
        ((IList)stage.Late.Get(stage.Render.PlacedLights, "_placements")!).Clear();
        stage.Step(5);
        FireLightsLeft = stage.Lights.Length;
        Shot picture = stage.Picture();
        List<float> lumas = [];
        for (int y = picture.Height / 4; y < picture.Height * 3 / 4; y++)
        {
            for (int x = picture.Width / 4; x < picture.Width * 3 / 4; x++)
            {
                lumas.Add(Shot.Luma(picture[x, y]));
            }
        }

        MidnightWithoutFires = [.. lumas];
    }
}
