using Dream.Client.CameraControl;
using Dream.Tests.Support;
using Dream.Rendering.Lighting;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Cost;

// What the scene showed of one cast: how far the picture had moved and which lights there were, frame by frame.
// Start is the frame on which the server's cooldown began, -1 if it never did.
internal sealed record Cast(string Skill, int Start, List<float> Shift, List<PointLight[]> Lights, PointLight[] LightsBefore);

// Casts in a scene whose camera stays where it is, so that whatever moves the picture is a push and not the camera
// following the body.
internal static class PushRecording
{
    // Frames without a cast that the measure learns the picture's own restlessness from.
    private const int IdleFrames = 12;

    // Frames watched after the last mark, so that a push that does not end is seen.
    private const int AfterEnd = 40;

    // A cast that has not started after this many frames is not coming.
    private const int StartFrames = 60;

    public static readonly Vector3 Home = new(44.5f, 1.5f, 44.5f);

    public static void Settle(Stage stage)
    {
        stage.Place(Home);
        stage.Step(40);
        stage.Settings.SetTacticalCamera(stage.Settings.TacticalCamera with { AnchorMode = CameraAnchorMode.Free });
        stage.Step(20);
    }

    // The scene's own player casts by key: the aimed skills at the pointer, the others along it (D-50: a tap casts at once).
    public static Cast ByKey(Stage stage, string id, string skill)
    {
        stage.Place(Home);
        stage.Refresh();
        stage.Bind(0, skill);
        Vector3 aimedAt = new(Home.X, 1f, Home.Z + 4f);
        Vector2 pointer = stage.ToPixel(aimedAt);
        stage.Point(pointer.X, pointer.Y);
        stage.Step(20);
        return Watch(stage, id, skill, stage.Seat.Cooldowns, stage.ToPixel(Home), pointer, () =>
        {
            stage.Keys = TestKeyboard.Down(Keys.D1);
            stage.Step();
            stage.Keys = TestKeyboard.Down();
        });
    }

    // Another player casts in front of this scene. The request is only sent; the scene's steps carry it on.
    public static Cast ByOther(Stage stage, string id, Fighter other, string skill)
    {
        other.Place(Home - new Vector3(0f, 0f, 4f));
        other.Refresh();
        stage.Place(Home);
        stage.Step(20);
        Vector3 target = new(Home.X - 2f, 1f, Home.Z - 2f);
        return Watch(stage, id, skill, other.Seat.Cooldowns, stage.ToPixel(Home), stage.ToPixel(other.Position), () =>
            other.Wire.SendActionAsync(Fighter.Request(id, skill, Vector3.UnitZ, Skills.IsAimed(skill) ? target : null))
                .GetAwaiter().GetResult());
    }

    private static Cast Watch(Stage stage, string id, string skill, object cooldowns, Vector2 caster, Vector2 place, Action begin)
    {
        Shot reference = stage.Picture();
        List<Shot> idle = [];
        for (int i = 0; i < IdleFrames; i++)
        {
            stage.Step();
            idle.Add(stage.Picture());
        }

        PictureShift measure = new(id, reference, idle, caster, place);
        Cast cast = new(skill, -1, [], [], stage.Lights);
        begin();
        int start = -1;
        int frames = StartFrames;
        for (int frame = 0; frame < frames; frame++)
        {
            stage.Step();
            if (start < 0 && !(bool)stage.Late.Call(cooldowns, "IsReady", skill, stage.Arena.Tick)!)
            {
                start = frame;
                frames = frame + Skills.EndTick(id, skill) + AfterEnd;
            }

            cast.Shift.Add(measure.Of(stage.Picture()));
            cast.Lights.Add(stage.Lights);
        }

        return cast with { Start = start };
    }
}
