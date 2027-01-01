using Dream.Client.CameraControl;
using Dream.Client.Presentation;
using Dream.Rendering.LookContracts;
using Dream.Simulation.Combat;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Pins;

[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class R138_DefaultCameraIsUnchangedTests
{
    // IsometricView at the base 7257adee: pitch 50, yaw 45, distance 18. The camera looks from there at the eye of
    // the standing player.
    private const float Pitch = 50f;
    private const float Yaw = 45f;
    private const float Distance = 18f;

    // Rounding in the angles, and the last of the smoothing of the height in the distance.
    private const float DegreesSlack = 0.05f;
    private const float MetresSlack = 0.05f;

    [WorldLookFact("R138")]
    public void TheDefaultCameraKeepsPitchYawAndDistanceAlsoDuringAKick()
    {
        Stage.Run("R138", stage =>
        {
            // The pointer in the middle, so that no edge of the window pans the camera.
            stage.Point(480, 320);
            stage.Step(90);
            Vector3 Eye() => stage.Late.Get<Dream.Client.World.ClientWorldSession>(stage.Scene, "_runtime").Player.Camera.Position;
            string? Now() => Fault(stage.Render.LastWorldCamera!.Position, stage.Render.LastWorldCamera.Front, Eye());

            string? atRest = Now();
            Assert.True(atRest == null, $"R138: looked for pitch {Pitch}, yaw {Yaw}, distance {Distance} at rest; {atRest}");

            // A kick of the screen as large as it can be, while a wolf bites.
            ScreenKick kick = stage.Late.Get<ScreenKick>(stage.Scene, "_screenKick");
            int hits = 0;
            stage.Events.Subscribe<DamageAppliedEvent>(_ => hits++);
            stage.BeforeTick = () => kick.Set(new Vector2(ScreenKick.MaxShift, -ScreenKick.MaxShift));
            stage.Dev("spawn wolf 1 1.2");
            List<string> faults = [];
            // A kick dies out, so it is looked for in every measured frame and not only after the last.
            bool kicked = false;
            for (int frame = 0; frame < 600 && (frame < 120 || hits == 0); frame++)
            {
                stage.Step();
                Thread.Sleep(1);
                kicked |= kick.Shift != Vector2.Zero;
                if (Now() is { } fault)
                {
                    faults.Add($"frame {frame}: {fault}");
                }
            }

            Assert.True(hits > 0, "R138: looked for a hit on the screen while the camera was measured, saw none");
            Assert.True(kicked, "R138: looked for a kick while the camera was measured, the shift was zero");
            Assert.True(faults.Count == 0, $"R138: looked for the camera of the base during a kick, {faults.Count} frames differ, first {faults.FirstOrDefault()}");
        });
    }

    [WorldLookFact("R138")]
    public void TheCameraNumbersOfTheGameAreThoseOfTheBase()
    {
        TacticalCameraSettings settings = TacticalCameraSettings.Default;
        string measured = FormattableString.Invariant(
            $"pitch {IsometricView.PitchDegrees}, yaw {IsometricView.YawDegrees}, distance {IsometricView.Distance}, field of view {IsometricView.FieldOfViewDegrees}, nearest zoom {settings.MinDistance}");

        Assert.True(
            measured == "pitch 50, yaw 45, distance 18, field of view 35, nearest zoom 10",
            $"R138: looked for pitch 50, yaw 45, distance 18, field of view 35, nearest zoom 10, measured {measured}");
    }

    [WorldLookFact("R138")]
    public void TheMeasureAcceptsTheBaseCameraAndRefusesATurnedATiltedAndAMovedOne()
    {
        static string? Of(float yaw, float pitch, float distance)
        {
            Vector3 eye = new(10f, 1.5f, 12f);
            Vector3 position = eye + IsometricView.FocusToCameraFor(yaw, pitch, distance);
            return Fault(position, Vector3.Normalize(eye - position), eye);
        }

        Assert.Null(Of(45f, 50f, 18f));
        Assert.NotNull(Of(46f, 50f, 18f));
        Assert.NotNull(Of(45f, 49f, 18f));
        Assert.NotNull(Of(45f, 50f, 17.5f));
    }

    private static string? Fault(Vector3 position, Vector3 front, Vector3 eye)
    {
        Vector3 look = Vector3.Normalize(front);
        float pitch = MathHelper.RadiansToDegrees(MathF.Asin(-look.Y));
        float yaw = MathHelper.RadiansToDegrees(MathF.Atan2(-look.Z, -look.X));
        float distance = (position - eye).Length;
        bool same = MathF.Abs(pitch - Pitch) <= DegreesSlack && MathF.Abs(yaw - Yaw) <= DegreesSlack && MathF.Abs(distance - Distance) <= MetresSlack;
        return same ? null : FormattableString.Invariant($"measured pitch {pitch:F2}, yaw {yaw:F2}, distance {distance:F2}");
    }
}
