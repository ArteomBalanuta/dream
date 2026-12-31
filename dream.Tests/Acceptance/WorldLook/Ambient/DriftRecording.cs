using Dream.Rendering.Effects;
using Dream.Rendering.Ground;
using Dream.Rendering.Props;
using Dream.Simulation.Combat;
using Dream.Simulation.Runtime;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ambient;

// A day of the real game scene at three places of the shipped map, recorded once for every test of this folder: the
// player stands among trees, on bare ground and beside a brazier, with no enemy, and each hour is shown in turn.
internal static class DriftRecording
{
    // Half a second of each hour to follow what moves, after two seconds for the hour before to be gone.
    private const int FramesPerHour = 5;
    private const int SettleFrames = 20;

    // Noon and midnight are what R089 compares, so they are settled and watched longer.
    private const int LongSettleFrames = 80;
    private const int LongFrames = 30;

    // Braziers stand every 16 m, so no ground is much farther than this from one. Another brazier nearer would make the woods or the bare ground a fire as well.
    private const float AwayFromFire = 8f;

    // A spot keeps this far from the edge of the map, so that what drifts round the player is over its ground.
    private const int Edge = 6;

    private static readonly Lazy<IReadOnlyList<Moment>> Shared = new(Record);

    public static IReadOnlyList<Moment> Day(string id)
    {
        try
        {
            return Shared.Value;
        }
        catch (Exception ex)
        {
            Assert.Fail($"{id}: looked for a day of the game to measure, and the scene could not be recorded: {ex}");
            throw;
        }
    }

    private static List<Moment> Record()
    {
        List<Moment> day = [];
        Stage.Run("R084 to R089", stage =>
        {
            // Nothing may fight here, as the sparks of a hit would pass for drifting embers. Without camps the world still
            // keeps a wolf or two, so they are cleared before every tick, and a blow that got through fails the recording.
            stage.World.EnemyContent = WorldSessionRuntime.DefaultEnemyContent;
            stage.BeforeTick = () => stage.Dev("clear");
            stage.Step(60, Drift.FrameSeconds);
            int blows = 0;
            using IDisposable hits = stage.Events.Subscribe<DamageAppliedEvent>(_ => blows++);
            using IDisposable deaths = stage.Events.Subscribe<ActorDiedEvent>(_ => blows++);
            foreach ((Place place, Vector2 spot) in Spots(stage))
            {
                stage.Dev(FormattableString.Invariant($"tp {spot.X:0.0} {spot.Y:0.0}"));
                stage.Step(60, Drift.FrameSeconds);
                float off = new Vector2(stage.Player.X - spot.X, stage.Player.Z - spot.Y).Length;
                Assert.True(off < 1.5f, $"the player is {off:0.0} m from {place} at {spot}");
                for (int hour = 0; hour < 24; hour++)
                {
                    bool watched = hour is 0 or 12;
                    stage.ShowHour(hour);
                    stage.Step(watched ? LongSettleFrames : SettleFrames, Drift.FrameSeconds);
                    Frame[] frames = new Frame[watched ? LongFrames : FramesPerHour];
                    for (int i = 0; i < frames.Length; i++)
                    {
                        stage.Step(1, Drift.FrameSeconds);
                        frames[i] = Take(stage);
                    }

                    day.Add(new Moment(place, hour, frames));
                }
            }

            Assert.True(blows == 0, $"{blows} blows fell while the day was recorded");
        });
        return day;
    }

    private static Frame Take(Stage stage)
    {
        Speck[] specks = [.. stage.Effects.Select(i => new Speck(i.Position, i.HalfSize, Unpack(i.Color), (int)i.Frame))];
        Vector3[] fires =
        [
            .. stage.Lights.Select(light => light.Position),
            // By day a brazier gives no light, and it stands where it stands.
            .. stage.Render.PlacedLights.Placements.Select(light => light.Position)
        ];
        return new Frame(specks, fires);
    }

    private static Vector4 Unpack(uint colour) =>
        new Vector4(colour & 255, (colour >> 8) & 255, (colour >> 16) & 255, colour >> 24) / 255f;

    // Found in the map as the scene has it, so that a slice which plants or clears moves the spots with it.
    private static (Place, Vector2)[] Spots(Stage stage)
    {
        var scatter = stage.Render.Props.Scatter.Index;
        var props = stage.Render.Props.Index;
        List<Vector2> trees =
        [
            .. scatter.Placements
                .Where(p => scatter.Assets.Assets[p.Asset].Class is GroundAssetClass.Tree or GroundAssetClass.Sapling)
                .Select(p => p.Position.Xz),
            .. props.Placements.Where(p => p.Kind == PropKind.DeadOak).Select(p => p.Position.Xz)
        ];
        List<Vector2> clutter =
        [
            .. scatter.Placements.Where(p => scatter.Assets.Assets[p.Asset].Layer != GroundLayer.Decal).Select(p => p.Position.Xz),
            .. props.Placements.Select(p => p.Position.Xz)
        ];
        List<Vector2> braziers = [.. stage.Render.PlacedLights.Placements.Select(light => light.Position.Xz)];
        Assert.True(trees.Count > 0 && braziers.Count > 0, $"the map has {trees.Count} trees and {braziers.Count} braziers");

        List<Vector2> open = [];
        for (int x = Edge; x <= props.Ground.MaxX - Edge; x++)
        {
            for (int z = Edge; z <= props.Ground.MaxZ - Edge; z++)
            {
                Vector2 spot = new(x + 0.5f, z + 0.5f);
                if (props.Ground.TryGet(x, z, out StaticGround.Column column) && !column.Blocked
                    && braziers.All(b => Vector2.Distance(b, spot) >= AwayFromFire)
                    && props.Placements.All(p => Vector2.Distance(p.Position.Xz, spot) >= 1.5f))
                {
                    open.Add(spot);
                }
            }
        }

        Assert.True(open.Count > 0, "the map has no open ground away from its braziers");
        int Near(List<Vector2> things, Vector2 spot, float reach) => things.Count(t => Vector2.Distance(t, spot) <= reach);
        Vector2 woods = open.MaxBy(spot => Near(trees, spot, 8f));
        Vector2 bare = open.MinBy(spot => (Near(trees, spot, 14f) * 1000) + Near(clutter, spot, 8f));
        // The shipped map is thinly wooded: two trees within 8 m is what may be asked of its woods.
        Assert.True(Near(trees, woods, 8f) >= 2 && Near(trees, bare, 8f) == 0,
            $"the map has no wooded and bare spot: {Near(trees, woods, 8f)} and {Near(trees, bare, 8f)} trees within 8 m");
        Vector2 fire = braziers.MinBy(b => Vector2.Distance(b, new Vector2(24f, 40f))) + new Vector2(2f, 0f);
        return [(Place.Woods, woods), (Place.BareGround, bare), (Place.Brazier, fire)];
    }
}
