using System.Globalization;
using Dream.Client.World;
using Dream.Multiplayer.Sessions;
using Dream.Tests.Support;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Moments;

// One life of a player at midnight, without the torch so that nothing flickers, recorded frame by frame: the join,
// a level gained, an item dropped, the same item taken from three metres away, a second item left lying while the
// player goes away and comes back, and a second join of the same character. R078 to R081 read it.
internal sealed partial class MomentRecording
{
    private const string Id = "R078";
    private const double FrameSeconds = 1d / 30d;
    // Own reading: an effect of a player or an item lies within 1.5 m of the place, from the feet to above the head. The
    // world drifts dust everywhere, so a wider count would only measure that.
    private const float ParticleReach = 1.5f;
    private const float Below = 1f;
    private const float Above = 1.5f;
    private const float LightReach = 4f;
    private const int WaitFrames = 900;

    // The inventory's slot index of the off hand (worn slots are 100 and up).
    private const int OffHandSlot = 101;

    private static readonly PlayerSessionId Session = new("look-stage");
    private static readonly Lazy<MomentRecording> Shared = new(Record);

    public List<Sample> Join { get; } = [];
    public List<Sample> LevelUp { get; } = [];
    public List<Sample> BeforeDrop { get; } = [];
    public List<Sample> Drop { get; } = [];
    public List<Sample> BeforePickup { get; } = [];
    public List<Sample> Pickup { get; } = [];
    public List<Sample> BackInView { get; } = [];
    public List<Sample> RejoinAtPlayer { get; } = [];
    public List<Sample> RejoinAtItem { get; } = [];
    public int LevelBefore { get; private set; }
    public int LevelAfter { get; private set; }
    public float PickupDistance { get; private set; }

    public static MomentRecording For(string id)
    {
        try
        {
            return Shared.Value;
        }
        catch (Exception ex)
        {
            Assert.Fail($"{id}: looked for a recording of join, level, drop and pickup; it failed: {ex.Message}");
            throw;
        }
    }

    private static MomentRecording Record()
    {
        MomentRecording record = new();
        Stage.Run(Id, record.Play);
        return record;
    }

    private void Play(Stage stage)
    {
        PassTheLoadingPrompt(stage);
        PutTheTorchAway(stage);
        stage.ShowHour(0f);
        GoToQuietGround(stage);

        ClientWorldSession client = stage.Late.Get<ClientWorldSession>(stage.Scene, "_runtime");
        Vector3 home = stage.Player;
        Watch(stage, Join, home, 150, picture: true);

        LevelBefore = client.Player.Combatant.Level;
        stage.Late.Call(stage.Late.Get(stage.World, "_combatResolver")!, "AwardEnemyKillExperience", Session, 30);
        Watch(stage, LevelUp, home, 0, picture: true, () => client.Player.Combatant.Level > LevelBefore, "the new level to reach the client");
        Watch(stage, LevelUp, home, 240, picture: true);
        LevelAfter = client.Player.Combatant.Level;

        Watch(stage, BeforeDrop, home, 150);
        stage.Dev("drop gear.iron-helm rare");
        Watch(stage, Drop, home, 0, false, () => GroundItems(stage) == 1, "the dropped item to reach the client");
        Watch(stage, Drop, home, 150);

        Vector3 item = NearestItem(stage, stage.Scene, home);
        StandOff(stage, item, 3f);
        stage.Step(90, FrameSeconds);
        PickupDistance = Vector2.Distance(stage.Player.Xz, item.Xz);
        Watch(stage, BeforePickup, item, 150);
        stage.Keys = TestKeyboard.Down(Keys.E);
        Watch(stage, Pickup, item, 2);
        stage.Keys = TestKeyboard.Down();
        Watch(stage, Pickup, item, 0, false, () => GroundItems(stage) == 0, "the item to be taken with E");
        Watch(stage, Pickup, item, 150);

        stage.Dev("drop gear.iron-helm rare");
        stage.StepUntil("the second item to reach the client", () => GroundItems(stage) == 1);
        Vector3 left = NearestItem(stage, stage.Scene, stage.Player);
        stage.Step(180, FrameSeconds);
        Vector3 here = stage.Player;
        StandOff(stage, here, 30f);
        stage.Step(60, FrameSeconds);
        StandOff(stage, here, 0f);
        Watch(stage, BackInView, left, 150);

        Rejoin(stage, left);
    }

    // Input is held back after a join until a key has gone down and up.
    private static void PassTheLoadingPrompt(Stage stage)
    {
        stage.Keys = TestKeyboard.Down(Keys.LeftShift);
        stage.Step(3);
        stage.Keys = TestKeyboard.Down();
        stage.Step(3);
    }

    private static void PutTheTorchAway(Stage stage)
    {
        Assert.True(stage.Lights.Any(l => l.CarrierActorId != 0), $"{Id}: looked for the torch of the starter kit; no carried light found");
        bool found = (bool)stage.Late.Call(stage.World, "TryGetDevSeat", Session)!;
        object?[] seat = stage.Late.LastArguments;
        Assert.True(found, $"{Id}: looked for the player's seat on the server; {seat[3]}");
        string character = stage.Late.Get(stage.Late.Get(seat[1]!, "CharacterKey")!, "Value") as string ?? "";
        object outcome = stage.Late.Call(stage.Late.Get(stage.World, "_inventory")!, "TryUnequip", character, OffHandSlot)!;
        stage.Late.Call(stage.World, "MarkInventoryPush", Session);
        Assert.True(outcome.ToString() == "Equipped", $"{Id}: looked for the torch to come off; the server answered {outcome}");
        stage.StepUntil("the torch light to go out", () => stage.Lights.All(l => l.CarrierActorId == 0));
    }

    // Away from every fire: a flame that flickers would pass for a small effect.
    private static void GoToQuietGround(Stage stage)
    {
        Vector3 spawn = stage.Player;
        foreach (float distance in new[] { 14f, 20f, 26f, 32f })
        {
            foreach (Vector2 side in new Vector2[] { new(1, 0), new(0, 1), new(-1, 0), new(0, -1), new(1, 1), new(-1, 1) })
            {
                Vector2 to = spawn.Xz + (side * distance);
                try
                {
                    stage.Dev(string.Create(CultureInfo.InvariantCulture, $"tp {to.X:0.00} {to.Y:0.00}"));
                }
                catch (Xunit.Sdk.XunitException)
                {
                    continue;
                }

                stage.Step(90, FrameSeconds);
                if (Vector2.Distance(stage.Player.Xz, to) < 1f
                    && stage.Lights.All(l => Vector2.Distance(l.Position.Xz, to) > 5f))
                {
                    return;
                }
            }
        }

        Assert.Fail($"{Id}: looked for ground without a fire near the spawn; found none");
    }

    // Steps and records: until done says so, or for a number of frames.
    private static void Watch(
        Stage stage, List<Sample> into, Vector3 place, int frames, bool picture = false, Func<bool>? done = null, string what = "")
    {
        for (int i = 0; done == null ? i < frames : !done(); i++)
        {
            Assert.True(done == null || i < WaitFrames, $"{Id}: looked for {what}; not there after {WaitFrames} frames");
            stage.Step(1, FrameSeconds);
            if (done != null)
            {
                Thread.Sleep(1);
            }

            float luma = picture ? Brightness(stage, place) : 0f;
            into.Add(At(stage.Effects, stage.Lights, place, luma));
        }
    }

    private static Sample At(
        Dream.Rendering.Effects.FxInstance[] effects, Dream.Rendering.Lighting.PointLight[] lights, Vector3 place, float luma) =>
        new(
            effects.Count(e => Vector2.Distance(e.Position.Xz, place.Xz) <= ParticleReach
                && e.Position.Y >= place.Y - Below && e.Position.Y <= place.Y + Above),
            lights.Count(l => l.CarrierActorId == 0 && Vector2.Distance(l.Position.Xz, place.Xz) <= LightReach),
            luma);

    // The mean brightness of the picture around the body of somebody standing at the place.
    private static float Brightness(Stage stage, Vector3 place)
    {
        Vector2 at = stage.ToPixel(place + new Vector3(0f, 0.3f, 0f));
        return Shot.Luma(stage.WorldPicture().Mean((int)at.X - 80, (int)at.Y - 80, 160, 160));
    }

    private static int GroundItems(Stage stage) => stage.Late.Get<int>(stage.Late.Get(stage.Scene, "_groundItems")!, "Count");

    private static Vector3 NearestItem(Stage stage, object scene, Vector3 from)
    {
        object cache = stage.Late.Get(scene, "_groundItems")!;
        bool found = (bool)stage.Late.Call(cache, "TryGetNearest", from, 100f, stage.Late.Get<int>(scene, "LocalActorId"), 0UL)!;
        Assert.True(found, $"{Id}: looked for the dropped item on the client; none found");
        return stage.Late.Get<Vector3>(stage.Late.LastArguments[4]!, "Position");
    }

    // Puts the player this far from a place, on whichever side the ground allows.
    private static void StandOff(Stage stage, Vector3 place, float distance)
    {
        foreach (Vector2 side in new Vector2[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
        {
            Vector2 to = place.Xz + (side * distance);
            try
            {
                stage.Dev(string.Create(CultureInfo.InvariantCulture, $"tp {to.X:0.00} {to.Y:0.00}"));
            }
            catch (Xunit.Sdk.XunitException)
            {
                continue;
            }

            for (int i = 0; i < 300; i++)
            {
                stage.Step(1, FrameSeconds);
                float away = Vector2.Distance(stage.Player.Xz, place.Xz);
                if (MathF.Abs(away - distance) < 0.7f)
                {
                    return;
                }

                Thread.Sleep(1);
            }
        }

        Assert.Fail($"{Id}: looked for ground {distance} m from {place} to stand on; the player is at {stage.Player}");
    }
}
