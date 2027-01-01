using Dream.Assets;
using Dream.Rendering.Actors;
using Dream.Rendering.Ground;
using Dream.Rendering.Lighting;
using Dream.Rendering.Props;
using Dream.Rendering.World;
using Dream.Simulation.Content;
using Dream.Simulation.Enemies;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Places;

// One stage at noon at the size the game opens with, shared by the tests that look at pictures. It only collects
// numbers; each test judges them. A part that could not be taken leaves its reason, and only its readers fail.
internal static class NoonScene
{
    public const int Width = 1440;
    public const int Height = 1024;

    public static readonly GeometryMaterialId[] Grounds =
        [GeometryMaterialId.Grass, GeometryMaterialId.Dirt, GeometryMaterialId.Sand, GeometryMaterialId.Stone];

    // The shipped sets of armour (dream/config/content/items.json), each with every piece it has.
    public static readonly (string Set, PlayerEquipmentVisuals Worn)[] Armour =
    [
        ("leather", new PlayerEquipmentVisuals(
            Head: "worn.head.leather-cap", Body: "worn.body.leather-vest", Hands: "worn.hands.leather-gloves",
            Legs: "worn.legs.leather-leggings", Feet: "worn.feet.leather-boots")),
        ("iron", new PlayerEquipmentVisuals(
            Head: "worn.head.iron-helm", Body: "worn.body.chain-hauberk", Hands: "worn.hands.iron-gauntlets",
            Legs: "worn.legs.chain-chausses", Feet: "worn.feet.iron-boots")),
        ("plate", new PlayerEquipmentVisuals(
            Head: "worn.head.greathelm", Body: "worn.body.plate-cuirass", Hands: "worn.hands.plate-gauntlets",
            Legs: "worn.legs.plate-greaves", Feet: "worn.feet.plate-sabatons")),
        ("sorcerer", new PlayerEquipmentVisuals(
            Head: "worn.head.sorcerer-crown", Body: "worn.body.sorcerer-regalia", Hands: "worn.hands.sorcerer-gauntlets",
            Legs: "worn.legs.sorcerer-greaves", Feet: "worn.feet.sorcerer-sabatons")),
    ];

    // Outfits of pieces from different sets, with pieces missing or with a cloak.
    public static readonly (string Set, PlayerEquipmentVisuals Worn)[] Mixed = MakeMixed();

    private static readonly Lazy<Data> Shared = new(Take);
    private static readonly Lazy<Data> SharedMixed = new(TakeMixed);

    public static Data Get() => Shared.Value;

    public static Data GetMixed() => SharedMixed.Value;

    // Brightness of a figure's body and of the ground beside it, in one picture.
    internal sealed record Seen(string Who, GeometryMaterialId Ground, float Body, float Beside);

    // Brightness at each of WallDistances from the foot of a terrain wall, as a share of the same texel one metre
    // further out: with the ground tiles drawn plain (every metre alike, so the share holds no paint) and as shipped.
    internal sealed record WallProfile(float[] Plain, float[] Drawn, int Metres);

    // For each ring outward from a prop: how much darker each sample is with the prop there than without it.
    internal sealed record Shade(PropKind Prop, float[][] Rings);

    internal sealed class Data
    {
        public FrameLighting Lighting;
        public Vector3 TowardCamera;
        public List<Seen> Players { get; } = [];
        public List<Seen> Enemies { get; } = [];
        public WallProfile? Walls;
        public List<Shade> Shades { get; } = [];
        public string? FigureError;
        public string? WallError;
        public string? ShadeError;
        public string? StageError;
    }

    public static readonly float[] WallDistances = [0.08f, 0.2f, 0.35f, 0.5f, 0.65f, 0.8f];

    // The distances beyond the outline of a prop.
    public static readonly float[] RingOffsets = [0.04f, 0.1f, 0.16f, 0.24f, 0.34f, 0.46f, 0.6f, 0.8f, 1f];

    private static Data Take()
    {
        Data data = new();
        try
        {
            Stage.Run("R015", stage =>
            {
                stage.ShowHour(12f);
                stage.Step(30);
                data.Lighting = stage.Lighting;
                Matrix4 view = stage.Render.LastWorldCamera!.GetViewMatrix();
                data.TowardCamera = new Vector3(view.M13, view.M23, view.M33).Normalized();
                Vector3 right = new Vector3(view.M11, 0f, view.M31).Normalized();
                object props = stage.Late.Get(stage.Render, "Props")!;
                PropIndex index = stage.Late.Get<PropIndex>(props, "Index");
                Map map = Map.Read(stage.Late, index.Ground);
                data.FigureError = Try(() => Figures(stage, data, map, index, right));
                data.WallError = Try(() => Walls(stage, data, map, props, index, right));
                data.ShadeError = Try(() => Shades(stage, data, map, props, index, right));
            }, Width, Height);
        }
        catch (Exception ex)
        {
            data.StageError = ex.Message;
        }

        return data;
    }

    // The mixed outfits have a stage of their own, so that the readings above keep their frames.
    private static Data TakeMixed()
    {
        Data data = new();
        try
        {
            Stage.Run("R015", stage =>
            {
                stage.ShowHour(12f);
                stage.Step(30);
                object props = stage.Late.Get(stage.Render, "Props")!;
                PropIndex index = stage.Late.Get<PropIndex>(props, "Index");
                Map map = Map.Read(stage.Late, index.Ground);
                data.FigureError = Try(() => MixedFigures(stage, data, map, index));
            }, Width, Height);
        }
        catch (Exception ex)
        {
            data.StageError = ex.Message;
        }

        return data;
    }

    private static void MixedFigures(Stage stage, Data data, Map map, PropIndex index)
    {
        foreach (GeometryMaterialId ground in Grounds)
        {
            (int x, int z) = OpenSpot(stage, map, index, ground);
            MoveTo(stage, x + 0.5f, z + 0.5f);
            Vector3 feet = new(stage.Player.X, map.At(x, z)!.Value.TopY + 1f, stage.Player.Z);
            foreach ((string Set, PlayerEquipmentVisuals Worn) outfit in Mixed)
            {
                // Enemies walk up to a player who stands for long.
                ClearEnemies(stage);

                // Fifteen frames apart, so that the eight pictures span two seconds: that holds a sway of the cloak and a
                // gust of the torch (FireFlicker.GustWindowSeconds), while over 0.4 s one pair could fall on either side of
                // the bar.
                Dressed(stage, data, map, ground, feet, [outfit], 15);
            }
        }
    }

    private static (string, PlayerEquipmentVisuals)[] MakeMixed()
    {
        PlayerEquipmentVisuals leather = Worn("leather"), iron = Worn("iron"), plate = Worn("plate"), sorcerer = Worn("sorcerer");
        const string travelCloak = "worn.back.travel-cloak";
        return
        [
            ("the leather vest alone", new PlayerEquipmentVisuals(Body: leather.Body)),
            ("the leather vest and cap", new PlayerEquipmentVisuals(Head: leather.Head, Body: leather.Body)),
            ("leather without the cap", leather with { Head = null }),
            ("leather with the iron helm", leather with { Head = iron.Head }),
            ("leather with iron gauntlets", leather with { Hands = iron.Hands }),
            ("leather with the travel cloak", leather with { Back = travelCloak }),
            ("the hauberk alone", new PlayerEquipmentVisuals(Body: iron.Body)),
            ("the regalia alone", new PlayerEquipmentVisuals(Body: sorcerer.Body)),
            ("the cuirass alone", new PlayerEquipmentVisuals(Body: plate.Body)),
            ("plate with the travel cloak", plate with { Back = travelCloak }),
            ("plate with the grave mantle", plate with { Back = "worn.back.grave-mantle" }),
        ];

        static PlayerEquipmentVisuals Worn(string set) => Armour.Single(a => a.Set == set).Worn;
    }

    private static string? Try(Action act)
    {
        try
        {
            act();
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private static void Figures(Stage stage, Data data, Map map, PropIndex index, Vector3 right)
    {
        foreach (GeometryMaterialId ground in Grounds)
        {
            (int x, int z) = OpenSpot(stage, map, index, ground);
            MoveTo(stage, x + 0.5f, z + 0.5f);
            ClearEnemies(stage);
            Vector3 feet = new(stage.Player.X, map.At(x, z)!.Value.TopY + 1f, stage.Player.Z);
            // The world without the HUD: a name plate over an enemy is not its body.
            Shot picture = stage.WorldPicture();

            // The player is drawn 1.2 m tall (PlayerModelAssetDefinition); the middle of the body, under the head.
            data.Players.Add(new Seen("player", ground,
                Around(stage, picture, feet + new Vector3(0f, 0.65f, 0f), 0.1f),
                Beside(stage, picture, map, ground, feet)));
            Dressed(stage, data, map, ground, feet, Armour, 3);

            foreach (EnemyTemplate enemy in ContentCatalog.Shipped.Enemies)
            {
                Vector3 spot = EnemySpot(map, index, ground, feet, right);
                stage.Dev($"spawn {enemy.Key} 1 3");
                EnemyActor actor = stage.World.Enemies.ActiveActors[^1];
                // As high over the player's ground as it was spawned over its own.
                float own = map.At((int)MathF.Floor(actor.Position.X), (int)MathF.Floor(actor.Position.Z))!.Value.TopY + 1f;
                Vector3 position = new(spot.X, feet.Y + (actor.Position.Y - own), spot.Z);
                stage.BeforeTick = () => actor.SetAuthoritativeState(position, -Vector3.UnitZ, EnemyBehaviorState.Idle);
                stage.Step(20);

                // Enemies are normalised to 0.6 m (EnemyVisualCatalog), the skeleton to the player's height.
                EnemyVisual visual = EnemyVisualCatalog.Resolve(enemy.VisualKey);
                float height = visual.ModelPath == EnemyVisualCatalog.Resolve(EnemyVisualCatalog.SkeletonKey).ModelPath
                    ? 1.2f
                    : 0.6f * visual.ScaleMultiplier;
                Vector3 foot = new(position.X, feet.Y, position.Z);
                picture = stage.WorldPicture();
                data.Enemies.Add(new Seen(enemy.Key, ground,
                    Around(stage, picture, foot + new Vector3(0f, height * 0.55f, 0f), 0.08f),
                    Beside(stage, picture, map, ground, foot)));
                stage.BeforeTick = null;
                ClearEnemies(stage);

                // Long enough for the body to be gone before the next one stands here.
                stage.Step(75);
            }
        }
    }

    // The same player in each of the outfits, still holding what it held, so the torch stays lit. Each reading is the
    // mean of eight pictures this many frames apart: the flicker moves a single one by up to .06. The stage steps by a
    // fixed frame time, so two runs take the same frames.
    private static void Dressed(Stage stage, Data data, Map map, GeometryMaterialId ground, Vector3 feet,
        (string Set, PlayerEquipmentVisuals Worn)[] outfits, int framesApart)
    {
        const int Pictures = 8;
        PlayerEquipmentVisuals held = stage.Late.Get<PlayerEquipmentVisuals>(stage.Scene, "_localEquipmentVisuals");
        foreach ((string set, PlayerEquipmentVisuals worn) in outfits)
        {
            PlayerEquipmentVisuals dressed = worn with { MainHand = held.MainHand, OffHand = held.OffHand };
            stage.Late.Set(stage.Scene, "_localEquipmentVisuals", dressed);
            float body = 0f, beside = 0f;
            for (int i = 0; i < Pictures; i++)
            {
                stage.Step(framesApart);
                Shot picture = stage.WorldPicture();
                body += Around(stage, picture, feet + new Vector3(0f, 0.65f, 0f), 0.1f);
                beside += Beside(stage, picture, map, ground, feet);
            }

            // An update from the server would undress the player unseen.
            Assert.Equal(dressed, stage.Late.Get<PlayerEquipmentVisuals>(stage.Scene, "_localEquipmentVisuals"));
            data.Players.Add(new Seen("player in " + set, ground, body / Pictures, beside / Pictures));
        }

        stage.Late.Set(stage.Scene, "_localEquipmentVisuals", held);
        stage.Step(3);
    }

    private static void ClearEnemies(Stage stage)
    {
        if (stage.World.Enemies.ActiveActors.Any(a => Vector3.Distance(a.Position, stage.Player) < 25f))
        {
            stage.Dev("clear");
            stage.Step(30);
        }
    }

    // Beside the player on the same ground: screen-right first, then round the circle.
    private static Vector3 EnemySpot(Map map, PropIndex index, GeometryMaterialId ground, Vector3 feet, Vector3 right)
    {
        foreach (float distance in new[] { 3f, 2.5f, 2f })
        {
            for (int i = 0; i < 16; i++)
            {
                float angle = MathF.Atan2(right.Z, right.X) + (i * MathF.Tau / 16f);
                Vector3 spot = feet + new Vector3(distance * MathF.Cos(angle), 0f, distance * MathF.Sin(angle));
                if (map.At((int)MathF.Floor(spot.X), (int)MathF.Floor(spot.Z)) is { Blocked: false } column && column.Material == ground
                    && column.TopY + 1f == feet.Y && index.Placements.All(p => Vector2.Distance(p.Position.Xz, spot.Xz) > 1f))
                {
                    return spot;
                }
            }
        }

        Assert.Fail($"no place for an enemy on {ground} beside the player");
        return default;
    }

    // Takes the player a few metres off the target, beside it first and never into a house, so that it is on the
    // screen and not hidden by the figure. The server refuses some spots, so the next one is tried.
    private static void StandBeside(Stage stage, Map map, PropIndex index, Vector3 target, Vector3 right)
    {
        Vector3 back = new(-right.Z, 0f, right.X);
        foreach (float across in new[] { 0f, 1.5f, -1.5f, 3f, -3f })
        {
            foreach (float along in new[] { -3.5f, 3.5f, -4.5f, 4.5f, -2.5f, 2.5f })
            {
                Vector3 at = target + (right * along) + (back * across);
                if (map.At((int)MathF.Floor(at.X), (int)MathF.Floor(at.Z)) is not { Blocked: false }
                    || index.Placements.Any(p => ScatterMap.Under(p, new Vector3(at.X, p.Position.Y, at.Z))))
                {
                    continue;
                }

                try
                {
                    MoveTo(stage, at.X, at.Z);
                    return;
                }
                catch (Xunit.Sdk.XunitException)
                {
                    // Not a place a player can stand.
                }
            }
        }

        Assert.Fail($"nowhere to stand beside {target.X:0},{target.Z:0}");
    }

    // Neither a higher block nor the player stands between this spot of ground and the camera.
    private static bool InSight(Stage stage, Map map, Vector3 towardCamera, Vector3 point)
    {
        for (float far = 0.05f; far < 3f; far += 0.05f)
        {
            Vector3 on = point + (towardCamera * far);
            if (map.At((int)MathF.Floor(on.X), (int)MathF.Floor(on.Z)) is { } column && column.TopY + 1f > on.Y)
            {
                return false;
            }
        }

        Vector2 pixel = stage.ToPixel(point);
        Vector2 head = stage.ToPixel(stage.Player + new Vector3(0f, 0.8f, 0f));
        Vector2 feet = stage.ToPixel(stage.Player - new Vector3(0f, 0.5f, 0f));
        float half = (feet.Y - head.Y) / 2f;
        return MathF.Abs(pixel.X - feet.X) > half || pixel.Y < head.Y || pixel.Y > feet.Y + 4f;
    }

    // A point no carried or placed light reaches: their flicker would differ between two pictures.
    private static bool Unlit(Stage stage, Vector3 point) => stage.Lights.All(l => Vector3.Distance(l.Position, point) > l.Radius);

    // The ground at the foot of terrain walls, with no props or scatter on it and no cast shadows.
    private static void Walls(Stage stage, Data data, Map map, object props, PropIndex index, Vector3 right)
    {
        using IDisposable bare = Bare(stage, props, index, true);
        List<(int X, int Z, bool AlongX)> walls = [];
        for (int x = 8; x < map.Width - 8; x++)
        {
            for (int z = 8; z < map.Depth - 8; z++)
            {
                foreach (bool alongX in new[] { true, false })
                {
                    if (map.IsWallFoot(x, z, alongX))
                    {
                        walls.Add((x, z, alongX));
                    }
                }
            }
        }

        Assert.True(walls.Count > 0, "no terrain wall with open ground at its foot on the map");
        object surface = stage.Late.Get(stage.Render, "_terrainSurface")!;
        List<float[]> plain = [];
        List<float[]> drawn = [];
        List<(int X, int Z, bool AlongX)> open = [.. walls];
        try
        {
            while (open.Count > 0)
            {
                (int cx, int cz, _) = open.MaxBy(w => open.Count(o => Math.Abs(o.X - w.X) <= 2 && Math.Abs(o.Z - w.Z) <= 2));
                StandBeside(stage, map, index, new Vector3(cx + 0.5f, map.At(cx, cz)!.Value.TopY + 1f, cz + 0.5f), right);
                Shot asShipped = stage.WorldPicture();
                stage.Late.Set(stage.Render, "_terrainSurface", new TerrainSurfaceSettings(false));
                stage.Step();
                Shot flat = stage.WorldPicture();
                stage.Late.Set(stage.Render, "_terrainSurface", surface);
                foreach ((int x, int z, bool alongX) in open.Where(o => Math.Abs(o.X - cx) <= 2 && Math.Abs(o.Z - cz) <= 2))
                {
                    float top = map.At(x, z)!.Value.TopY + 1f;
                    if (Shares(stage, map, data.TowardCamera, flat, x, z, alongX, top) is { } even
                        && Shares(stage, map, data.TowardCamera, asShipped, x, z, alongX, top) is { } shipped)
                    {
                        plain.Add(even);
                        drawn.Add(shipped);
                    }
                }

                open.RemoveAll(o => Math.Abs(o.X - cx) <= 2 && Math.Abs(o.Z - cz) <= 2);
            }
        }
        finally
        {
            stage.Late.Set(stage.Render, "_terrainSurface", surface);
        }

        Assert.True(plain.Count >= 6, $"only {plain.Count} metres of terrain wall could be seen whole");

        // The middle wall of each distance, so that one odd wall does not decide.
        static float[] Middle(List<float[]> walls) =>
            [.. Enumerable.Range(0, WallDistances.Length).Select(d => walls.Select(w => w[d]).Order().ElementAt(walls.Count / 2))];
        data.Walls = new WallProfile(Middle(plain), Middle(drawn), plain.Count);
    }

    // One metre of wall foot: each sample against the one a metre further out; null when too little of it is seen.
    private static float[]? Shares(Stage stage, Map map, Vector3 towardCamera, Shot picture, int x, int z, bool alongX, float top)
    {
        float[] shares = new float[WallDistances.Length];
        for (int d = 0; d < shares.Length; d++)
        {
            float near = 0f, far = 0f;
            int count = 0;
            for (float along = 0.05f; along < 1f; along += 0.025f)
            {
                Vector3 point = alongX
                    ? new Vector3(x + WallDistances[d], top, z + along)
                    : new Vector3(x + along, top, z + WallDistances[d]);
                Vector3 beyond = point + (alongX ? Vector3.UnitX : Vector3.UnitZ);
                if (Unlit(stage, point) && Unlit(stage, beyond) && InSight(stage, map, towardCamera, point) && InSight(stage, map, towardCamera, beyond)
                    && TryLuma(stage, picture, point, out float a) && TryLuma(stage, picture, beyond, out float b))
                {
                    near += a;
                    far += b;
                    count++;
                }
            }

            if (count < 20 || far <= 0.01f * count)
            {
                return null;
            }

            shares[d] = near / far;
        }

        return shares;
    }

    private static void Shades(Stage stage, Data data, Map map, object props, PropIndex index, Vector3 right)
    {
        using IDisposable bare = Bare(stage, props, index, false);
        List<PropPlacement> list = stage.Late.Get<List<PropPlacement>>(index, "_placements");

        // Small round or square things on the open ground of the village.
        (PropKind Kind, string File)[] compact =
        [
            (PropKind.RustBarrel, "rust_barrel"), (PropKind.Crates, "crates"), (PropKind.Sacks, "sacks"),
            (PropKind.Tombstone, "tombstone"), (PropKind.Well, "well"), (PropKind.BonePile, "bone_pile"),
        ];
        foreach ((PropKind kind, string file) in compact)
        {
            // One that stands alone on level ground, so what is around it is its own.
            PropPlacement[] alone =
            [
                .. list.Where(p => p.Kind == kind
                    && list.Count(o => Vector2.Distance(o.Position.Xz, p.Position.Xz) < 2.2f) == 1
                    && IsLevelAround(map, p.Position))
            ];
            if (alone.Length == 0 || data.Shades.Count == 3)
            {
                continue;
            }

            PropPlacement prop = alone[0];
            List<ModelFile.Triangle> model = ModelFile.Load(AssetPaths.Animation(Path.Combine("props", file + ".glb")));

            StandBeside(stage, map, index, prop.Position, right);
            Shot with = stage.WorldPicture();
            int place = list.IndexOf(prop);
            list.RemoveAt(place);
            stage.Step();
            Shot without = stage.WorldPicture();
            list.Insert(place, prop);
            stage.Step();

            float facing = MathF.Atan2(data.TowardCamera.Z, data.TowardCamera.X);
            float yaw = MathHelper.DegreesToRadians(prop.YawDegrees);
            (float sin, float cos) = (MathF.Sin(yaw), MathF.Cos(yaw));

            // The model's own outline; the flat disc under it is not part of the thing.
            Vector2[] outline =
            [
                .. model.SelectMany(t => new[] { t.A, t.B, t.C }).Where(v => v.Y > 0.04f).Select(v => new Vector2(
                    ((v.X * cos) + (v.Z * sin)) * prop.Scale, ((v.Z * cos) - (v.X * sin)) * prop.Scale))
            ];
            float[][] rings = new float[RingOffsets.Length][];
            for (int r = 0; r < rings.Length; r++)
            {
                List<float> ring = [];
                for (int degrees = -50; degrees <= 50; degrees += 5)
                {
                    float angle = facing + MathHelper.DegreesToRadians(degrees);
                    Vector2 way = new(MathF.Cos(angle), MathF.Sin(angle));

                    // How far the model reaches this way, within a narrow lane.
                    float reach = outline.Where(o => MathF.Abs((o.X * way.Y) - (o.Y * way.X)) < 0.08f)
                        .Select(o => Vector2.Dot(o, way)).DefaultIfEmpty(0f).Max();
                    Vector2 at = prop.Position.Xz + (way * (reach + RingOffsets[r]));
                    Vector3 point = new(at.X, prop.Position.Y, at.Y);
                    bool level = map.At((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y)) is { } column && column.TopY + 1f == prop.Position.Y;
                    if (level && Unlit(stage, point) && InSight(stage, map, data.TowardCamera, point) && TryLuma(stage, with, point, out float lit) && TryLuma(stage, without, point, out float open) && open > 0.01f)
                    {
                        ring.Add(1f - (lit / open));
                    }
                }

                Assert.True(ring.Count >= 8, $"only {ring.Count} samples around {kind} lie on the screen and on its level");
                rings[r] = [.. ring];
            }

            data.Shades.Add(new Shade(kind, rings));
        }

        Assert.True(data.Shades.Count >= 2, $"only {data.Shades.Count} props stand alone on level ground");
    }

    private static bool IsLevelAround(Map map, Vector3 at)
    {
        for (float dx = -1.5f; dx <= 1.5f; dx += 0.5f)
        {
            for (float dz = -1.5f; dz <= 1.5f; dz += 0.5f)
            {
                if (map.At((int)MathF.Floor(at.X + dx), (int)MathF.Floor(at.Z + dz)) is not { } column || column.TopY + 1f != at.Y)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // Takes away the scatter, the cast shadows and the carried light, and the props too if asked, until disposed. The
    // carried light would lay its own gradient over the ground, and flickers from picture to picture.
    private static IDisposable Bare(Stage stage, object props, PropIndex index, bool withoutProps)
    {
        object scatter = stage.Late.Get(props, "Scatter")!;
        object? assets = stage.Late.Get(scatter, "_assets");
        object? shadows = stage.Late.Get(stage.Render, "_shadowTargets");
        object held = stage.Late.Get(stage.Scene, "_localHeldLight")!;
        List<PropPlacement> list = stage.Late.Get<List<PropPlacement>>(index, "_placements");
        List<PropPlacement> all = [.. list];
        stage.Late.Set(stage.Scene, "_localHeldLight", Enum.ToObject(held.GetType(), 0));
        stage.Late.Set(scatter, "_assets", GroundAssetSet.Empty);
        stage.Late.Set(stage.Render, "_shadowTargets", null);
        if (withoutProps)
        {
            list.Clear();
        }

        return new Restore(() =>
        {
            stage.Late.Set(stage.Scene, "_localHeldLight", held);
            stage.Late.Set(scatter, "_assets", assets);
            stage.Late.Set(stage.Render, "_shadowTargets", shadows);
            list.Clear();
            list.AddRange(all);
        });
    }

    private sealed class Restore(Action act) : IDisposable
    {
        public void Dispose() => act();
    }

    private static void MoveTo(Stage stage, float x, float z)
    {
        stage.Dev(FormattableString.Invariant($"tp {x:0.00} {z:0.00}"));
        stage.StepUntil($"the player arriving at {x:0},{z:0}", () => Vector2.Distance(stage.Player.Xz, new Vector2(x, z)) < 1.5f);
        stage.Step(60);
    }

    private static (int X, int Z) OpenSpot(Stage stage, Map map, PropIndex index, GeometryMaterialId ground)
    {
        // As large and as far from the smoke at the edge as the map has one: stone lies only in small patches.
        foreach (int margin in new[] { 8, 4, 2 })
        {
            for (int radius = 4; radius >= 0; radius--)
            {
                foreach ((int x, int z) in map.Cells(margin).OrderBy(c => Math.Abs(c.X - (map.Width / 2)) + Math.Abs(c.Z - (map.Depth / 2))))
                {
                    if (map.IsOpen(x, z, radius, ground)
                        && index.Placements.All(p => Vector2.Distance(p.Position.Xz, new Vector2(x, z)) > 1.2f))
                    {
                        return (x, z);
                    }
                }
            }
        }

        Assert.Fail($"no open patch of {ground} on the map");
        return default;
    }

    // The middle brightness of the ground of this material around a figure: level with its feet, far enough not to
    // hold its shadow or mark, and not hidden behind its body.
    private static float Beside(Stage stage, Shot picture, Map map, GeometryMaterialId ground, Vector3 feet)
    {
        Vector2 body = stage.ToPixel(feet + new Vector3(0f, 0.6f, 0f));
        float clear = Math.Abs(stage.ToPixel(feet).Y - body.Y);
        List<float> patches = [];
        foreach (float distance in new[] { 0.9f, 1.2f, 1.5f })
        {
            for (int i = 0; i < 16; i++)
            {
                Vector3 point = feet + new Vector3(distance * MathF.Cos(i * MathF.Tau / 16f), 0f, distance * MathF.Sin(i * MathF.Tau / 16f));
                if (map.At((int)MathF.Floor(point.X), (int)MathF.Floor(point.Z)) is { } column && column.Material == ground
                    && column.TopY + 1f == feet.Y && Vector2.Distance(stage.ToPixel(point), body) > clear)
                {
                    patches.Add(Around(stage, picture, point, 0.08f));
                }
            }
        }

        Assert.True(patches.Count >= 4, $"only {patches.Count} patches of {ground} can be seen beside the figure");
        patches.Sort();
        return patches[patches.Count / 2];
    }

    private static float Around(Stage stage, Shot picture, Vector3 point, float halfMetres)
    {
        Vector2 centre = stage.ToPixel(point);
        int half = Math.Max(1, (int)Math.Abs(stage.ToPixel(point + new Vector3(0f, halfMetres, 0f)).Y - centre.Y));
        return Shot.Luma(picture.Mean((int)centre.X - half, (int)centre.Y - half, (2 * half) + 1, (2 * half) + 1));
    }

    private static bool TryLuma(Stage stage, Shot picture, Vector3 point, out float luma)
    {
        Vector2 pixel = stage.ToPixel(point);
        bool inside = pixel.X >= 1f && pixel.Y >= 1f && pixel.X < picture.Width - 2 && pixel.Y < picture.Height - 2;
        luma = inside ? Shot.Luma(picture.Mean((int)pixel.X - 1, (int)pixel.Y - 1, 3, 3)) : 0f;
        return inside;
    }
}
