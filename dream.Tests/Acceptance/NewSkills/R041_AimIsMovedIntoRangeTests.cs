using Dream.Client.CameraControl;
using Dream.Simulation.Enemies;
using Dream.Tests.Acceptance.NewSkills.Support;
using Dream.Tests.Acceptance.NewSkills.Support.Aiming;
using Dream.Tests.Acceptance.NewSkills.Support.Authority;
using Dream.Tests.Support;
using Dream.Tests.Utilities;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills;

// R041 (D-08): the client moves a point beyond the range to the farthest place in range, and the mark shows that place.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R041_AimIsMovedIntoRangeTests
{
    private const string Id = "R041";

    // How far past the range the pointer is: more than the 0.25 m the server allows, and as far as the camera shows
    // at Falling Star's range.
    private const float Beyond = 0.5f;

    // How far to the side of the farthest place the same patch of ground is looked at, for comparison.
    private const float Beside = 8f;

    [NewSkillsAcceptanceFact(Id)]
    public void APointerBeyondTheRangeCastsAtTheFarthestPlaceAndTheMarkShowsIt()
    {
        MarkMeasure.ProveOnExamples(Id);
        (Mark ring, Mark bare) = ThinRing();

        // Good: cast, the effect at the range, a mark on the ground there.
        Assert.True(Faults(new Seen(true, 6.8f, ring, bare), 7f).Count == 0, $"{Id}: the measure refuses a good cast with a thin ring");
        Assert.True(Faults(new Seen(false, 0f, ring, bare), 7f).Count == 1, $"{Id}: the measure takes a cast that did not happen");
        Assert.True(Faults(new Seen(true, 3f, ring, bare), 7f).Count == 1, $"{Id}: the measure takes an effect short of the range");
        Assert.True(Faults(new Seen(true, 7f, bare, bare), 7f).Count == 1, $"{Id}: the measure takes an unmarked place");

        Fighter? helper = null;
        Stage.Run(Id, stage =>
        {
            Vector3 start = Casting.Start;
            stage.Place(start);
            ZoomOut(stage);

            // By daylight and without the HUD, so that neither the night nor the pointer hides a mark on the ground.
            stage.ShowHour(12f);
            List<string> failed = [];
            string[] skills = [.. Casting.Eight.Where(Casting.NeedsTarget)];
            for (int slot = 0; slot < skills.Length; slot++)
            {
                string skill = skills[slot];
                float range = Casting.Row(skill).Range;
                stage.Bind(slot, skill);
                stage.Place(start);
                stage.Refresh();
                Vector3 feet = stage.Player - new Vector3(0f, 0.5f, 0f);

                // A direction in which the ground well beyond the range is in the picture.
                Vector3? found = Enumerable.Range(0, 8)
                    .Select(i => (Vector3?)new Vector3(MathF.Sin(i * MathF.PI / 4f), 0f, -MathF.Cos(i * MathF.PI / 4f)))
                    .FirstOrDefault(d => InPicture(stage, feet + (d!.Value * (range + Beyond))));
                if (found is not Vector3 way)
                {
                    failed.Add($"{skill}: no ground just beyond its range of {range:0} m is in the picture");
                    continue;
                }

                Vector2 pointer = stage.ToPixel(feet + (way * (range + Beyond)));
                Vector3 farthest = feet + (way * range);
                stage.Point(pointer.X, pointer.Y);
                stage.Step(10);

                // Some pictures without the mark, to tell what moves by itself.
                List<Shot> without = [];
                for (int i = 0; i < 3; i++)
                {
                    without.Add(stage.WorldPicture());
                    stage.Step(7);
                }

                Keys key = Keys.D1 + slot;
                stage.Keys = TestKeyboard.Down(key);
                stage.Step(20);
                Shot aiming = stage.WorldPicture();
                // The mark within the radius of the strike around the farthest place, and the same patch beside it.
                float radius = Casting.Row(skill).Radius + 0.25f;
                Vector3 side = new Vector3(-way.Z, 0f, way.X) * Beside;
                Vector3 control = InPicture(stage, farthest + side) ? farthest + side : farthest - side;
                Mark at = MarkMeasure.Read(without, aiming, MarkMeasure.Disc(farthest, radius).Select(stage.ToPixel));
                Mark beside = MarkMeasure.Read(without, aiming, MarkMeasure.Disc(control, radius).Select(stage.ToPixel));

                // Held, then let go: that casts. A leap is measured by where the body comes down, a star by an enemy
                // at the farthest place.
                EnemyActor? enemy = Casting.Row(skill).Kind == Dream.Simulation.Content.SkillKind.FallingStar
                    ? stage.Arena.Enemy(farthest)
                    : null;
                int hits = enemy == null ? 0 : stage.Arena.HitsOn(enemy).Count();
                stage.Keys = TestKeyboard.Down();
                bool cast = false;
                for (int frame = 0; frame < 200 && !cast; frame++)
                {
                    stage.Step();
                    Thread.Sleep(1);
                    cast = !(bool)stage.Late.Call(stage.Seat.Cooldowns, "IsReady", skill, stage.Arena.Tick)!;
                }

                stage.Step(100);
                float reached = enemy == null
                    ? Vector3.Dot(stage.Body.Position - start, way)
                    : stage.Arena.HitsOn(enemy).Count() > hits ? range : 0f;
                failed.AddRange(Faults(new Seen(cast, reached, at, beside), range).Select(f => $"{skill}: {f}"));
                if (enemy != null)
                {
                    stage.Arena.Hold(enemy, new Vector3(10f, 1f, 50f));
                }
            }

            Assert.True(helper != null && failed.Count == 0, $"{Id}: {string.Join("; ", failed)}");
        }, before: arena => helper = arena.Join("beside", Casting.Start + new Vector3(-8f, 0f, 5f)));
    }

    private sealed record Seen(bool Cast, float Reached, Mark At, Mark Beside);

    // Reached: how far towards the pointer the skill took effect. Within 1 m of the range (own reading: the size of the
    // body and the step of landing). What counts as a mark on the ground is MarkMeasure's.
    private static List<string> Faults(Seen seen, float range)
    {
        List<string> found = [];
        if (!seen.Cast)
        {
            found.Add("letting go with the pointer beyond the range cast nothing");
        }
        else if (MathF.Abs(seen.Reached - range) > 1f)
        {
            found.Add($"took effect {seen.Reached:0.0} m towards the pointer, its range is {range:0} m");
        }

        if (!MarkMeasure.Drawn(seen.At, seen.Beside))
        {
            found.Add($"no mark at the farthest place while the key is held: {seen.At.Share:P0} of the ground there changes, {seen.Beside.Share:P0} beside it");
        }

        return found;
    }

    // The mouse wheel turned all the way back, as a player who aims far does.
    private static void ZoomOut(Stage stage)
    {
        System.Reflection.PropertyInfo scroll = typeof(MouseState).GetProperty(nameof(MouseState.Scroll))!;
        stage.Point(stage.Render.ViewportSize.X / 2f, stage.Render.ViewportSize.Y / 2f);
        // The hidden window never has the focus, and without it the wheel is not read.
        stage.Late.Set(stage.Late.Get<object>(stage.Scene, "_cameraSampler"), "_focused", true);
        scroll.SetValue(stage.Mouse, new Vector2(0f, -10f));
        stage.Step(20);
        scroll.SetValue(stage.Mouse, Vector2.Zero);
        stage.Step(120);
        float distance = stage.Late.Get<float>(stage.Late.Get<object>(stage.Scene, "_cameraRig"), "_currentDistance");
        Assert.True(distance > TacticalCameraLimits.MaxDistance - 0.5f, $"{Id}: the camera could not be zoomed out, it is {distance:0} m away");
    }

    private static bool InPicture(Stage stage, Vector3 ground)
    {
        Vector2 pixel = stage.ToPixel(ground);
        Vector2i size = stage.Render.ViewportSize;
        return pixel.X >= 2f && pixel.Y >= 2f && pixel.X < size.X - 2f && pixel.Y < size.Y - 2f;
    }

    // A made-up ring 10 cm wide at the radius of a strike, seen from above, and the ground beside it.
    private static (Mark At, Mark Beside) ThinRing()
    {
        const int Wide = 600;
        const int High = 200;
        const float PerMetre = 25f;
        const float Radius = 3f;
        Vector2 middle = new(High / 2f, High / 2f);
        Shot Made(bool ring)
        {
            float[] rgb = new float[Wide * High * 3];
            for (int y = 0; y < High; y++)
            {
                for (int x = 0; x < Wide; x++)
                {
                    float away = (new Vector2(x + 0.5f, y + 0.5f) - middle).Length / PerMetre;
                    Vector3 colour = ring && MathF.Abs(away - Radius) <= 0.05f ? new(0.9f, 0.8f, 0.2f) : new(0.3f, 0.4f, 0.2f);
                    int i = (((High - 1 - y) * Wide) + x) * 3;
                    (rgb[i], rgb[i + 1], rgb[i + 2]) = (colour.X, colour.Y, colour.Z);
                }
            }

            return new Shot(Wide, High, rgb);
        }

        Shot[] without = [Made(false), Made(false)];
        Shot with = Made(true);
        Mark Around(Vector3 centre) => MarkMeasure.Read(without, with,
            MarkMeasure.Disc(centre, Radius + 0.25f).Select(p => middle + (p.Xz * PerMetre)));
        return (Around(Vector3.Zero), Around(new Vector3(Beside * 2f, 0f, 0f)));
    }
}
