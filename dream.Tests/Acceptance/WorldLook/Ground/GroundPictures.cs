using Dream.Client.CameraControl;
using Dream.Rendering.Props;
using Dream.Simulation.World;
using Dream.Simulation.World.Geometry;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Ground;

// Ground of one floor material only: a point of the world and the colour it has in a picture from above.
internal readonly record struct Sample(float X, float Z, Vector3 Colour);

// The ground between a building's front and the road: Worn[x, z] is a point Step apart that has the road's colour or
// lies on the road.
internal sealed record Way(string Name, bool[,] Worn, (int X, int Z) Door, (int X, int Z) Road);

// Strips across borders between two materials: Pieces[i][v][u] is a colour, u runs across the border, Step apart, and the
// cell edge lies in the middle of u. The first side is grass.
internal sealed record Border(string Name, float Step, Vector3[][][] Pieces)
{
    // How much redder than green: what tells grass from bare ground, with little of the pebbles' light and shade.
    public static float Redness(Vector3 colour) => colour.X / MathF.Max(colour.Y, 1e-4f);

    // The mean redness of a quarter of a piece's width at one end.
    public static float Side(Vector3[][] piece, bool last)
    {
        int width = piece[0].Length, side = width / 6;
        return piece.Average(row => (last ? row.Skip(width - side) : row.Take(side)).Average(Redness));
    }
}

internal sealed record GroundViews(
    IReadOnlyList<Sample> Grass, IReadOnlyList<Way> Ways, IReadOnlyList<Border> Borders, Vector3[][] Plain, float PlainStep);

// Pictures of the shipped map at noon, taken once for R046 and R047. A point of the floor is found in the picture by the
// scene's own camera, which lays the picture flat again.
internal static class GroundPictures
{
    public const float SampleStep = 0.25f;
    private const float Fine = 1f / 32f;

    // The player holds a torch: ground this near is lit by it, also at noon.
    private const float TorchReach = 3.5f;

    // The borders and the plain grass are looked for inside this square: the rim of the map is out of reach.
    private const int Near = 6, Far = 46;

    private static readonly Lazy<GroundViews> Shared = new(Take);

    public static GroundViews Views => Shared.Value;

    private static GroundViews Take()
    {
        GroundViews? views = null;
        Stage.Run("R046", stage =>
        {
            stage.Late.Set(stage.Settings, "WarMistEnabled", false);
            stage.ShowHour(12f);
            stage.Dev("clear 200");
            List<Sample> grass = TakeGrass(stage);
            List<Way> ways = TakeWays(stage, grass.Average(s => s.Colour.X / s.Colour.Y));

            // Borders are the terrain's own: the clutter over them is left out.
            stage.Late.Set(stage.Render.Props.Scatter, "_enabled", false);
            (List<Border> borders, Vector3[][] plain) = TakeBorders(stage);
            views = new GroundViews(grass, ways, borders, plain, Fine);
        }, width: 1280, height: 960);
        return views!;
    }

    // The colour of a floor point, or null where the picture does not show it well inside its edges.
    private static Vector3? ColourAt(Stage stage, Shot shot, float x, float z)
    {
        Vector2 pixel = stage.ToPixel(new Vector3(x, Look.Top, z));
        if (pixel.X < shot.Width * 0.12f || pixel.X > shot.Width * 0.88f || pixel.Y < shot.Height * 0.12f || pixel.Y > shot.Height * 0.82f
            || (stage.Player.Xz - new Vector2(x, z)).Length < TorchReach)
        {
            return null;
        }

        float fx = pixel.X - 0.5f, fy = pixel.Y - 0.5f;
        int ix = (int)fx, iy = (int)fy;
        float tx = fx - ix, ty = fy - iy;
        return Vector3.Lerp(Vector3.Lerp(shot[ix, iy], shot[ix + 1, iy], tx), Vector3.Lerp(shot[ix, iy + 1], shot[ix + 1, iy + 1], tx), ty);
    }

    // The mean colour of a patch a quarter of a metre wide: one pixel is a pebble, not the ground.
    private static Vector3? PatchAt(Stage stage, Shot shot, float x, float z)
    {
        Vector3 sum = Vector3.Zero;
        for (int i = -2; i <= 2; i++)
        {
            for (int j = -2; j <= 2; j++)
            {
                if (ColourAt(stage, shot, x + (i * 0.06f), z + (j * 0.06f)) is not { } colour)
                {
                    return null;
                }

                sum += colour;
            }
        }

        return sum / 25f;
    }

    private static bool Clear(Stage stage, float x, float z, float room) =>
        stage.Render.Props.Index.Placements.All(p => (p.Position.Xz - new Vector2(x, z)).Length > room);

    // Nothing raised within room cells: nothing to stand on the ground or to throw its shadow over it. The client's own
    // ground columns know the sculptures, which are built of parts of cells.
    private static bool Flat(Stage stage, float x, float z, int room)
    {
        StaticGround ground = stage.Render.Props.Index.Ground;
        for (int dx = -room; dx <= room; dx++)
        {
            for (int dz = -room; dz <= room; dz++)
            {
                if (ground.TryGet((int)x + dx, (int)z + dz, out StaticGround.Column column) && (column.TopY > 0 || column.Blocked))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // Grass of the map's open land, clear of buildings and of other materials, from sixteen places.
    private static List<Sample> TakeGrass(Stage stage)
    {
        const float From = 4f, To = 48f;
        Dictionary<(int, int), Sample> samples = [];
        foreach (float px in new[] { 9f, 19f, 29f, 39f })
        {
            foreach (float pz in new[] { 9f, 19f, 29f, 39f })
            {
                Look.At(stage, px, pz);
                Shot shot = stage.WorldPicture();
                for (int i = 0; From + (i * SampleStep) < To; i++)
                {
                    for (int j = 0; From + (j * SampleStep) < To; j++)
                    {
                        float x = From + (i * SampleStep), z = From + (j * SampleStep);
                        bool plain = new[] { -0.6f, 0.6f }.All(d =>
                            Look.Floor(stage, x + d, z) == GeometryMaterialId.Grass && Look.Floor(stage, x, z + d) == GeometryMaterialId.Grass);
                        if (!samples.ContainsKey((i, j)) && plain && Look.Open(stage, x, z) && Clear(stage, x, z, 1.5f) && Flat(stage, x, z, 2)
                            && ColourAt(stage, shot, x, z) is { } colour)
                        {
                            samples[(i, j)] = new Sample(x, z, colour);
                        }
                    }
                }
            }
        }

        return [.. samples.Values];
    }

    private static bool Road(Stage stage, int x, int z) =>
        TerrainLandmarks.IsSpawnPath(x, z, stage.World.Map.Width, stage.World.Map.Depth)
        || TerrainLandmarks.IsCentralPath(x, z, stage.World.Map.Width, stage.World.Map.Depth);

    // For every house: the ground from a step before its front to the nearest road cell.
    private static List<Way> TakeWays(Stage stage, float grassRedness)
    {
        List<Way> ways = [];
        foreach (PropLayout.Site site in PropLayout.AuthoredSites)
        {
            if (site.Kind is not (PropKind.Cottage or PropKind.Inn or PropKind.Hovel))
            {
                continue;
            }

            PropFootprint footprint = (PropFootprint)stage.Late.Call(typeof(PropCatalog), "Footprint", site.Kind)!;
            float yaw = MathHelper.DegreesToRadians(site.YawDegrees);
            Vector2 door = new Vector2(site.X, site.Z) + (new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)) * (footprint.HalfDepth + 0.3f));
            Vector2 road = Enumerable.Range(0, stage.World.Map.Width)
                .SelectMany(x => Enumerable.Range(0, stage.World.Map.Depth).Select(z => (x, z)))
                .Where(c => Road(stage, c.x, c.z))
                .Select(c => new Vector2(c.x + 0.5f, c.z + 0.5f))
                .MinBy(c => (c - door).LengthSquared);

            // A house that stands on the road has nothing to join.
            if ((road - door).Length < 1.5f)
            {
                continue;
            }

            Vector2 middle = (door + road) / 2f;
            // The camera looks at the front, half round the corner, so that the house does not hide its own door.
            float turn = MathF.Atan2(MathF.Cos(yaw), MathF.Sin(yaw)) + MathHelper.DegreesToRadians(30f);
            Look.At(stage, middle.X + (7.5f * MathF.Cos(turn)), middle.Y + (7.5f * MathF.Sin(turn)));
            Turn(stage, MathHelper.RadiansToDegrees(turn), middle);
            Shot shot = stage.WorldPicture();
            Vector2 low = Vector2.ComponentMin(door, road) - new Vector2(1f);
            Vector2 high = Vector2.ComponentMax(door, road) + new Vector2(1f);
            List<float> roadRedness = [];
            for (float x = low.X - 2f; x <= high.X + 2f; x += SampleStep)
            {
                for (float z = low.Y - 2f; z <= high.Y + 2f; z += SampleStep)
                {
                    if (x >= 0f && z >= 0f && Road(stage, (int)x, (int)z) && PatchAt(stage, shot, x, z) is { } onRoad)
                    {
                        roadRedness.Add(onRoad.X / onRoad.Y);
                    }
                }
            }

            Assert.True(roadRedness.Count > 0, $"R046: looked for the road beside the {site.Kind} in the picture, found none of it");
            float halfway = (grassRedness + roadRedness.Average()) / 2f;
            int unseen = 0;
            bool[,] worn = new bool[(int)((high.X - low.X) / SampleStep) + 1, (int)((high.Y - low.Y) / SampleStep) + 1];
            for (int i = 0; i < worn.GetLength(0); i++)
            {
                for (int j = 0; j < worn.GetLength(1); j++)
                {
                    float x = low.X + (i * SampleStep), z = low.Y + (j * SampleStep);

                    // Bare earth is redder than grass: worn ground is nearer to the road than to the grass in that.
                    Vector3? seen = PatchAt(stage, shot, x, z);
                    unseen += seen == null ? 1 : 0;
                    worn[i, j] = Road(stage, (int)x, (int)z) || (seen is { } c && c.X / c.Y > halfway);
                }
            }

            (int, int) Cell(Vector2 p) => ((int)((p.X - low.X) / SampleStep), (int)((p.Y - low.Y) / SampleStep));
            Assert.True(unseen * 10 < worn.Length, $"R046: looked for the ground before the {site.Kind} in the picture, {unseen} of {worn.Length} points are outside it");
            Turn(stage, 45f, null);
            ways.Add(new Way(FormattableString.Invariant($"{site.Kind} at {site.X:0.0},{site.Z:0.0}"), worn, Cell(door), Cell(road)));
        }

        return ways;
    }

    // The camera's default turn is 45 degrees: from +X +Z.
    private static void Turn(Stage stage, float degrees, Vector2? centre)
    {
        TacticalCameraRig rig = stage.Late.Get<TacticalCameraRig>(stage.Scene, "_cameraRig");
        Vector3 focus = stage.Late.Get<Vector3>(stage.Late.Get<object>(stage.Scene, "_runtime"), "LastPlayerFocus");
        rig.SnapTo(focus, degrees, null, centre is { } c ? c - focus.Xz : Vector2.Zero, null);
        stage.Step(3);
    }

    // Up to eight cell edges, a metre each, with grass on one side and one other floor on the other, and a piece of
    // grass. The map's borders run in steps of a cell, so an edge is taken by itself; its true place is the middle of
    // the strip.
    private static (List<Border>, Vector3[][]) TakeBorders(Stage stage)
    {
        const int Edges = 8, Fewest = 4;
        List<Border> borders = [];
        int width = stage.World.Map.Width, depth = stage.World.Map.Depth;
        bool Is(int x, int z, GeometryMaterialId material) =>
            Look.Open(stage, x + 0.5f, z + 0.5f) && Look.Floor(stage, x + 0.5f, z + 0.5f) == material && Clear(stage, x + 0.5f, z + 0.5f, 1.5f)
            && Flat(stage, x, z, 1);

        // The palest ground first: it differs most from grass.
        foreach (GeometryMaterialId other in new[] { GeometryMaterialId.Sand, GeometryMaterialId.Dirt, GeometryMaterialId.Stone })
        {
            List<Vector3[][]> pieces = [];
            List<string> places = [];
            (int X, int Z) last = (-99, -99);
            for (int x = Near; x < Math.Min(Far, width) && places.Count < Edges; x++)
            {
                for (int z = Near; z < Math.Min(Far, depth) && places.Count < Edges; z++)
                {
                    if (Math.Abs(x - last.X) + Math.Abs(z - last.Z) < 4 || Road(stage, x, z)
                        || !Is(x - 1, z, GeometryMaterialId.Grass) || !Is(x, z, other))
                    {
                        continue;
                    }

                    Look.At(stage, x + 4f, z + 5f);

                    // A piece whose two ends do not read as grass and bare ground has something lying over it.
                    if (Strip(stage, stage.WorldPicture(), new Vector2(x - 0.75f, z + 0.1f), 1.5f, 0.8f) is { } strip
                        && Border.Side(strip, last: true) - Border.Side(strip, last: false) > 0.1f)
                    {
                        pieces.Add(strip);
                        places.Add($"{x},{z}");
                        last = (x, z);
                    }
                }
            }

            if (places.Count >= Fewest)
            {
                borders.Add(new Border($"grass to {other} at {string.Join(" ", places)}", Fine, [.. pieces]));
                break;
            }
        }

        for (int x = Near; x < Math.Min(Far, width); x++)
        {
            for (int z = Near; z < Math.Min(Far, depth); z++)
            {
                if (Enumerable.Range(0, 3).All(i => Enumerable.Range(0, 3).All(k => Is(x + i, z + k, GeometryMaterialId.Grass))))
                {
                    Look.At(stage, x + 7f, z + 6f);
                    if (Strip(stage, stage.WorldPicture(), new Vector2(x + 0.25f, z + 0.25f), 2.5f, 2.5f) is { } plain)
                    {
                        return (borders, plain);
                    }
                }
            }
        }

        return (borders, []);
    }

    // Colours of a rectangle of floor, Fine apart: width along x, depth along z; null when a part of it is not in the
    // picture.
    private static Vector3[][]? Strip(Stage stage, Shot shot, Vector2 corner, float width, float depth)
    {
        Vector3[][] rows = new Vector3[(int)(depth / Fine)][];
        for (int v = 0; v < rows.Length; v++)
        {
            rows[v] = new Vector3[(int)(width / Fine) + 1];
            for (int u = 0; u < rows[v].Length; u++)
            {
                Vector2 at = corner + new Vector2(u * Fine, v * Fine);
                if (ColourAt(stage, shot, at.X, at.Y) is not { } colour)
                {
                    return null;
                }

                rows[v][u] = colour;
            }
        }

        return rows;
    }
}
