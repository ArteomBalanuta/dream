using Dream.Rendering.Effects;
using Dream.Rendering.LookContracts;
using Dream.Simulation.Enemies;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;

namespace Dream.Tests.Acceptance.WorldLook.Fire;

// The one scene of the mark tests: the player on open ground, and then a wolf beside them with and without the focus.
internal sealed class MarkRun
{
    private static readonly Lazy<MarkRun> Shared = new(Record);

    // For noon and for midnight: the ground at the player's feet, and the same ground from two places with the player gone.
    public List<(float Hour, Ring With, Ring Without, Ring WithoutLater, int FlatSprites)> Player { get; } = [];

    // The ground at the wolf: with no focus, with the wolf in focus, and with the wolf gone.
    public Ring Unfocused { get; private set; } = new();

    public Ring Focused { get; private set; } = new();

    public Ring Empty { get; private set; } = new();

    public Ring EmptyLater { get; private set; } = new();

    public static MarkRun For(string id)
    {
        try
        {
            return Shared.Value;
        }
        catch (Exception ex)
        {
            throw new Xunit.Sdk.XunitException($"{id}: the scene of the mark tests failed: {ex.Message}");
        }
    }

    private static MarkRun Record()
    {
        MarkRun run = new();
        Stage.Run("R102", stage =>
        {
            // Drifting life and mist would change the ground between two pictures.
            LookSettings.Publish(LookSettings.Create(1f, 1f, 0f, LookPass.AmbientLife, still: false));
            stage.Settings.SetWarMistEnabled(false);
            PutTheTorchAway(stage);
            // Open ground more than ten metres from every brazier.
            Vector2 spot = new(16.5f, 16.5f);
            Vector2 aside = spot + new Vector2(4f, 0f);
            // The second look without the player is from another place, so that what the camera's own place changes on
            // the ground (parallax, haze) counts as noise.
            Vector2 other = spot + new Vector2(0f, 4f);
            foreach (float hour in new[] { 12f, 0f })
            {
                stage.ShowHour(hour);
                Go(stage, spot);
                Vector3 feet = Ground(stage, stage.Player);
                Ring with = Sample(stage, feet);
                // A contact shade is flat too and marks nobody.
                int flat = stage.Effects.Count(e => e.Stretch < 0f && (int)e.Frame != (int)FxFrame.Blob
                    && (e.Position.Xz - feet.Xz).Length < 0.8f);
                Go(stage, aside);
                Ring without = Sample(stage, feet);
                Go(stage, other);
                run.Player.Add((hour, with, without, Sample(stage, feet), flat));
            }

            // At midnight, where added light stands out most; the player's mark is compared from the same hour.
            stage.ShowHour(0f);
            Go(stage, spot);
            // The camps of the shipped content have enemies of their own, so the spawned one is the new one close by.
            HashSet<int> before = [.. Enemies(stage).Select(e => e.Combatant.Actor.Id)];
            EnemyActor? Spawned() => Enemies(stage).FirstOrDefault(e => !before.Contains(e.Combatant.Actor.Id)
                && (new Vector2(e.Position.X, e.Position.Z) - stage.Player.Xz).Length < 5f);
            stage.Dev("spawn wolf 1 3");
            stage.StepUntil("the wolf", () => Spawned() != null);
            stage.Step(20);
            EnemyActor wolf = Spawned()!;
            Vector3 at = Ground(stage, new Vector3(wolf.Position.X, stage.Player.Y, wolf.Position.Z));
            Draw(stage, CombatFocus.None);
            run.Unfocused = Sample(stage, at);
            Draw(stage, CombatFocus.On(CombatFocusKind.Enemy, wolf.Combatant.Actor.Id, CombatRelation.Hostile, 0.6f));
            run.Focused = Sample(stage, at);
            stage.Dev("clear");
            stage.StepUntil("the wolf leaving", () => Enemies(stage).All(e => e.Combatant.Actor.Id != wolf.Combatant.Actor.Id));
            stage.Step(120);
            run.Empty = Sample(stage, at);
            stage.Step(30);
            run.EmptyLater = Sample(stage, at);
        });
        return run;
    }

    // The top of the ground under a pose.
    private static Vector3 Ground(Stage stage, Vector3 pose)
    {
        object map = stage.Late.Get(stage.Late.Get(stage.Scene, "_runtime")!, "Map")!;
        object? found = stage.Late.Call(stage.Late.Type("FxGroundProbe"), "TryFindGroundY", map, pose, 0.1f);
        Xunit.Assert.True(found is true, $"R102: no ground under {pose}");
        return new Vector3(pose.X, (float)stage.Late.LastArguments[^1]!, pose.Z);
    }

    private static IReadOnlyList<EnemyActor> Enemies(Stage stage) =>
        stage.Late.Get<Dream.Client.World.ClientWorldSession>(stage.Scene, "_runtime").Enemies.ActiveActors;

    // Draws the same moment again with this focus: no update runs between, so only the focus differs. The frame time is
    // next to nothing, but not 0: ImGui asserts on that in a native dialog, which hangs the run.
    private static void Draw(Stage stage, CombatFocus focus)
    {
        stage.Late.Set(stage.Scene, "_combatFocus", focus);
        stage.Late.Call(stage.Scene, "Render", new FrameEventArgs(0.0001), true, stage.Mouse, (Action<Vector2i>)(_ => { }));
    }

    private static void Go(Stage stage, Vector2 to)
    {
        stage.Dev(FormattableString.Invariant($"tp {to.X:0.0} {to.Y:0.0}"));
        stage.StepUntil("the teleport", () => (stage.Player.Xz - to).Length < 0.75f);
        // The camera follows.
        stage.Step(60);
    }

    private static void PutTheTorchAway(Stage stage)
    {
        PlayerInventorySnapshot Bag() => stage.Late.Get<PlayerInventorySnapshot>(stage.Scene, "_inventory");
        InventorySlotSnapshot torch = Bag().Equipment!.First(s => s.Item?.HeldLight == HeldLightKind.Torch);
        FireRun.Send(stage, new Dream.Multiplayer.Protocol.InventoryUnequipIntent(torch.SlotIndex));
        stage.StepUntil("putting the torch away", () => !(Bag().Equipment ?? []).Any(s => s.Item?.HeldLight == HeldLightKind.Torch));
    }

    private static Ring Sample(Stage stage, Vector3 feet)
    {
        Shot shot = stage.WorldPicture();
        Vector2 toCamera = (stage.Render.LastWorldCamera!.Position.Xz - feet.Xz).Normalized();
        float first = MathF.Atan2(toCamera.Y, toCamera.X);
        Ring ring = new();
        for (int s = 0; s < Ring.Sectors; s++)
        {
            for (int r = 0; r < Ring.Radii; r++)
            {
                Vector3 sum = Vector3.Zero;
                for (int k = -2; k <= 2; k++)
                {
                    float angle = first + ((s + (k / 5f)) * MathF.Tau / Ring.Sectors);
                    float radius = Ring.FirstRadius + (r * Ring.RadiusStep);
                    Vector2 pixel = stage.ToPixel(feet + new Vector3(MathF.Cos(angle) * radius, 0.02f, MathF.Sin(angle) * radius));
                    sum += shot.Mean((int)pixel.X - 1, (int)pixel.Y - 1, 3, 3);
                }

                ring[s, r] = sum / 5f;
            }
        }

        return ring;
    }
}
