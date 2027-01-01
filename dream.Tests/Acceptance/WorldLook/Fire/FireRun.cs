using Dream.Multiplayer.Protocol;
using Dream.Multiplayer.Sessions;
using Dream.Rendering.Effects;
using Dream.Rendering.Lighting;
using Dream.Rendering.LookContracts;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

// The one scene of the fire tests: the player's torch, the same player with the lantern, the braziers, and the terrace
// beside the spawn brazier. Built once for all of them, and for one id alone too.
internal sealed class FireRun
{
    private static readonly Lazy<FireRun> Shared = new(Record);

    public List<FireFrame> Torch { get; } = [];

    public List<FireFrame> Lantern { get; } = [];

    // One run of frames for each brazier looked at.
    public List<List<FireFrame>> Braziers { get; } = [];

    // The brightness of each point of the terrace over the flicker of midnight.
    public List<float[]> Terrace { get; } = [];

    // A failure of the shared scene is told under the id of the test that asked.
    public static FireRun For(string id)
    {
        try
        {
            return Shared.Value;
        }
        catch (Exception ex)
        {
            throw new Xunit.Sdk.XunitException($"{id}: the scene of the fire tests failed: {ex.Message}");
        }
    }

    private static FireRun Record()
    {
        FireRun run = new();
        Stage.Run("R031", stage =>
        {
            // Drifting embers of the world's own life are no embers of a fire.
            LookSettings.Publish(LookSettings.Create(1f, 1f, 0f, LookPass.AmbientLife, still: false));
            stage.Settings.SetWarMistEnabled(false);
            PlacedLight[] placed = [.. stage.Render.PlacedLights.Placements];
            PlacedLight first = placed.OrderBy(p => (p.Position - stage.Player).Length).First();

            run.Braziers.Add(Day(stage, () => FirePoints.Flame(first)));
            run.Torch.AddRange(Day(stage, () => HeldRest(stage)));
            SwapTorchForLantern(stage);
            run.Lantern.AddRange(Day(stage, () => HeldRest(stage)));
            // No held light is left, so the terrace shows the braziers alone.
            Unequip(stage, HeldLightKind.Lantern);
            WatchTerrace(stage, first, run);

            // A second brazier somewhere else: "every brazier" is more than the one at the spawn.
            PlacedLight second = placed.Where(p => p != first).OrderBy(p => (p.Position - first.Position).Length).First();
            stage.Dev(FormattableString.Invariant($"tp {second.Position.X - 3f:0.0} {second.Position.Z - 3f:0.0}"));
            stage.StepUntil("the teleport", () => (stage.Player.Xz - second.Position.Xz).Length < 6f);
            stage.Step(60);
            run.Braziers.Add(Day(stage, () => FirePoints.Flame(second)));
        });
        return run;
    }

    // Every hour of a day for a quarter of a second, then six seconds of midnight: the flicker, its gusts and enough embers.
    private static List<FireFrame> Day(Stage stage, Func<Vector3> rest)
    {
        List<FireFrame> frames = [];
        for (int hour = 0; hour <= 24; hour++)
        {
            stage.ShowHour(hour % 24);
            for (int i = 0; i < (hour == 24 ? 360 : 16); i++)
            {
                stage.Step();
                frames.Add(new FireFrame(hour, rest(), [.. stage.Effects.Select(e => Sprite.Of(e))]));
            }
        }

        return frames;
    }

    // The resting point of the light in the player's hand; far away when there is none, so that nothing counts.
    private static Vector3 HeldRest(Stage stage)
    {
        foreach (PointLight light in stage.Lights)
        {
            if ((light.Position.Xz - stage.Player.Xz).Length < 1.5f)
            {
                return FirePoints.Flame(light);
            }
        }

        return new Vector3(float.MinValue);
    }

    private static PlayerInventorySnapshot Bag(Stage stage) => stage.Late.Get<PlayerInventorySnapshot>(stage.Scene, "_inventory");

    internal static void Send(Stage stage, IPlayerActionPayload intent)
    {
        object client = stage.Late.Get(stage.Scene, "_remoteClient")!;
        object sequence = stage.Late.Call(stage.Late.Get(stage.Scene, "_actionSequences")!, "NextActionSequence")!;
        PlayerSessionId session = new(stage.Late.Get<string>(client, "SessionId"));
        stage.Late.Call(client, "QueuePlayerAction", stage.Late.Make(typeof(PlayerActionMessage), session, sequence, intent));
    }

    // Returns the slot of the hand that is free again.
    private static int Unequip(Stage stage, HeldLightKind light)
    {
        InventorySlotSnapshot held = Bag(stage).Equipment!.First(s => s.Item?.HeldLight == light);
        Send(stage, new InventoryUnequipIntent(held.SlotIndex));
        stage.StepUntil($"putting the {light} away", () => !(Bag(stage).Equipment ?? []).Any(s => s.Item?.HeldLight == light));
        stage.Step(10);
        return held.SlotIndex;
    }

    private static void SwapTorchForLantern(Stage stage)
    {
        int hand = Unequip(stage, HeldLightKind.Torch);
        InventorySlotSnapshot lantern = Bag(stage).Slots.First(s => s.Item?.HeldLight == HeldLightKind.Lantern);
        Send(stage, new InventoryEquipIntent(lantern.SlotIndex, hand));
        stage.StepUntil("taking the lantern", () => (Bag(stage).Equipment ?? []).Any(s => s.Item?.HeldLight == HeldLightKind.Lantern));
        stage.Step(30);
    }

    // The top faces one step above the brazier's column, within three and a half metres of it.
    private static void WatchTerrace(Stage stage, PlacedLight brazier, FireRun run)
    {
        object map = stage.Late.Get(stage.Late.Get(stage.Scene, "_runtime")!, "Map")!;
        float level = brazier.Position.Y;
        List<Vector2i> pixels = [];
        stage.ShowHour(0f);
        stage.Step(30);
        Vector2i size = stage.Render.ViewportSize;
        for (float dx = -3.5f; dx <= 3.5f; dx += 0.5f)
        {
            for (float dz = -3.5f; dz <= 3.5f; dz += 0.5f)
            {
                Vector3 at = new(brazier.Position.X + dx, level, brazier.Position.Z + dz);
                if (!(new Vector2(dx, dz).Length is >= 0.8f and <= 3.5f) || !OnTop(stage, map, at))
                {
                    continue;
                }

                Vector2 pixel = stage.ToPixel(at);
                if (pixel.X >= 2f && pixel.Y >= 2f && pixel.X < size.X - 2 && pixel.Y < size.Y - 2)
                {
                    pixels.Add(new Vector2i((int)pixel.X, (int)pixel.Y));
                }
            }
        }

        List<List<float>> series = [.. pixels.Select(_ => new List<float>())];
        for (int sample = 0; sample < 120; sample++)
        {
            stage.Step(3);
            Shot shot = stage.WorldPicture();
            for (int i = 0; i < pixels.Count; i++)
            {
                series[i].Add(Shot.Luma(shot.Mean(pixels[i].X - 1, pixels[i].Y - 1, 3, 3)));
            }
        }

        run.Terrace.AddRange(series.Select(s => s.ToArray()));
    }

    private static bool OnTop(Stage stage, object map, Vector3 at)
    {
        Type probe = stage.Late.Type("FxGroundProbe");
        object? found = stage.Late.Call(probe, "TryFindGroundY", map, at + (Vector3.UnitY * 1.5f), 0.1f);
        return found is true && MathF.Abs((float)stage.Late.LastArguments[^1]! - at.Y) < 0.1f;
    }
}
