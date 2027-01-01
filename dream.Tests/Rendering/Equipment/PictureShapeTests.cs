using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Drops;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Rendering.World;
using Dream.Tests.Integration;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Equipment;

// The picture tool draws stand-ins without the game, from copies of the game's unit shapes and its own reading of
// the part catalogues. Both are held to the code here: the shape files to EquipmentShapeLibrary, and placement.json
// (which the Python check compares its stand-ins with) to StandInBuilder, the catalogue and GroundDropCatalog.
//
// With DREAM_PICTURE_DUMP set to a folder, the shape files and placement.json are written there from the code.
public class PictureShapeTests
{
    private const double ShapeTolerance = 2e-6;
    private const double PlacementTolerance = 1e-4;

    private sealed record Shape(List<Vector3> Points, List<Vector3> Normals, List<int> Indices);

    private static string Folder => Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "pictures", "shapes");

    public static IEnumerable<object[]> EveryShape() =>
        Enum.GetValues<EquipmentShape>().Select(shape => new object[] { shape });

    [Theory]
    [MemberData(nameof(EveryShape))]
    public void TheShapeFileIsTheGamesUnitShape(EquipmentShape shape)
    {
        string path = Path.Combine(Folder, shape + ".txt");
        Assert.True(File.Exists(path), $"{shape}: no file {path}");

        Assert.Null(Difference(Read(File.ReadAllText(path)), EquipmentShapeLibrary.Build(shape)));
    }

    [Fact]
    public void AMovedPointANormalAndATriangleAreEachFound()
    {
        StaticWorldChunkMesh mesh = EquipmentShapeLibrary.Build(EquipmentShape.Blade);
        string text = Obj(mesh);
        Assert.Null(Difference(Read(text), mesh));

        Shape moved = Read(text);
        moved.Points[7] += new Vector3(0f, 1e-3f, 0f);
        Assert.Contains("point 7", Difference(moved, mesh));

        Shape turned = Read(text);
        turned.Normals[3] = -turned.Normals[3];
        Assert.Contains("normal 3", Difference(turned, mesh));

        Shape wound = Read(text);
        (wound.Indices[1], wound.Indices[2]) = (wound.Indices[2], wound.Indices[1]);
        Assert.Contains("triangle", Difference(wound, mesh));
    }

    [Fact]
    public void ThereIsOneFileForEveryShapeAndNoOther()
    {
        string[] found = Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.txt") : [];

        Assert.Equal(
            Enum.GetNames<EquipmentShape>().Order(StringComparer.Ordinal),
            found.Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void PlacementFileSaysWhatTheGameBuilds()
    {
        JsonObject game = Placement();
        Dump(game);
        string path = Path.Combine(Folder, "placement.json");
        Assert.True(File.Exists(path), $"no file {path}");

        Assert.Null(Difference(JsonNode.Parse(File.ReadAllText(path)), game, "placement"));
    }

    [Fact]
    public void AMovedBoundInThePlacementIsFound()
    {
        JsonObject game = Placement();
        JsonNode moved = JsonNode.Parse(game.ToJsonString())!;
        JsonNode value = moved["items"]!["held.tool.lantern"]!["max"]![1]!;
        value.ReplaceWith(value.GetValue<double>() + 0.01);

        Assert.Contains("held.tool.lantern.max[1]", Difference(moved, game, "placement"));
    }

    // Every id with a part model, as the game would draw its stand-in.
    private static JsonObject Placement()
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Shipped;
        JsonObject items = [];
        foreach (string id in PartEquipment.Ids.Order(StringComparer.Ordinal))
        {
            Assert.True(catalog.TryGet(id, out EquipmentItem? found), id);
            EquipmentItem item = catalog.WithoutModel(found);
            Assert.Equal(EquipmentForm.Parts, item.Form);
            var built = StandInBuilder.Build(item);

            Vector3 min = new(float.MaxValue);
            Vector3 max = new(float.MinValue);
            SortedDictionary<string, int> joints = new(StringComparer.Ordinal);
            foreach (var vertex in built.Vertices)
            {
                min = Vector3.ComponentMin(min, vertex.Position);
                max = Vector3.ComponentMax(max, vertex.Position);
                if (vertex.Weights.X > 0f)
                {
                    string joint = JointName((int)vertex.Joints.X);
                    joints[joint] = joints.GetValueOrDefault(joint) + 1;
                }
            }

            JsonObject bound = [];
            foreach ((string joint, int count) in joints)
            {
                bound[joint] = count;
            }

            GroundDropVisual drop = DropOf(id);
            items[id] = new JsonObject
            {
                ["slot"] = item.Slot.ToString(),
                ["tier"] = item.Tier.ToString(),
                ["set"] = item.SetId,
                ["grip"] = item.Grip.ToString(),
                ["points"] = built.Vertices.Length,
                ["triangles"] = built.Indices.Length / 3,
                ["min"] = Numbers(min),
                ["max"] = Numbers(max),
                ["joints"] = bound,
                ["drop"] = new JsonObject
                {
                    ["stem"] = GroundDropCatalog.FileStems[(int)drop.Model],
                    ["scale"] = Math.Round((double)drop.Scale, 4),
                },
            };
        }

        return new JsonObject { ["items"] = items };
    }

    private static string JointName(int index)
    {
        foreach (System.Reflection.FieldInfo field in typeof(HumanJoints).GetFields())
        {
            if (field.IsLiteral && field.GetRawConstantValue() is string name && HumanJoints.IndexOf(name) == index)
            {
                return name;
            }
        }

        throw new InvalidOperationException($"no joint {index}");
    }

    // A drop is chosen by the item's key: the first item of the content that shows this id.
    private static GroundDropVisual DropOf(string id)
    {
        string path = Path.Combine(RepoRoot.Find(), "dream", "config", "content", "items.json");
        JsonDocumentOptions options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        JsonNode content = JsonNode.Parse(File.ReadAllText(path), documentOptions: options)!;
        foreach (JsonNode? item in content["items"]!.AsArray())
        {
            if ((string?)item!["visualId"] == id)
            {
                return GroundDropCatalog.Resolve((string)item["key"]!);
            }
        }

        return new GroundDropVisual(GroundDropCatalog.ModelForVisualId(id), 1f);
    }

    private static JsonArray Numbers(Vector3 value) =>
        new(Math.Round((double)value.X, 5), Math.Round((double)value.Y, 5), Math.Round((double)value.Z, 5));

    // Null when the two say the same; else the first place that differs.
    private static string? Difference(JsonNode? file, JsonNode? game, string at)
    {
        switch (game)
        {
            case null:
                return file is null ? null : $"{at}: a value where none belongs";
            case JsonObject expected:
                if (file is not JsonObject found ||
                    !found.Select(pair => pair.Key).Order(StringComparer.Ordinal)
                        .SequenceEqual(expected.Select(pair => pair.Key).Order(StringComparer.Ordinal)))
                {
                    return $"{at}: other names";
                }

                return expected.Select(pair => Difference(found[pair.Key], pair.Value, $"{at}.{pair.Key}"))
                    .FirstOrDefault(difference => difference is not null);
            case JsonArray expected:
                if (file is not JsonArray list || list.Count != expected.Count)
                {
                    return $"{at}: another length";
                }

                return Enumerable.Range(0, expected.Count).Select(i => Difference(list[i], expected[i], $"{at}[{i}]"))
                    .FirstOrDefault(difference => difference is not null);
            default:
                if (game.GetValueKind() == JsonValueKind.Number)
                {
                    return file?.GetValueKind() == JsonValueKind.Number &&
                        Math.Abs(Number(file) - Number(game)) <= PlacementTolerance
                            ? null
                            : $"{at}: {file?.ToJsonString()} where the game has {game.ToJsonString()}";
                }

                return file?.ToJsonString() == game.ToJsonString()
                    ? null
                    : $"{at}: {file?.ToJsonString()} where the game has {game.ToJsonString()}";
        }

        static double Number(JsonNode node) => double.Parse(node.ToJsonString(), CultureInfo.InvariantCulture);
    }

    private static string? Difference(Shape file, StaticWorldChunkMesh game)
    {
        if (file.Points.Count != game.Vertices.Count || file.Normals.Count != game.Vertices.Count ||
            file.Indices.Count != game.Indices.Count)
        {
            return $"{file.Points.Count} points, {file.Normals.Count} normals, {file.Indices.Count} indices where the " +
                $"game has {game.Vertices.Count} vertices and {game.Indices.Count} indices";
        }

        for (int i = 0; i < file.Points.Count; i++)
        {
            if (!Near(file.Points[i], game.Vertices[i].Position))
            {
                return $"point {i}: {file.Points[i]} where the game has {game.Vertices[i].Position}";
            }

            if (!Near(file.Normals[i], game.Vertices[i].Normal))
            {
                return $"normal {i}: {file.Normals[i]} where the game has {game.Vertices[i].Normal}";
            }
        }

        for (int i = 0; i < file.Indices.Count; i++)
        {
            if (file.Indices[i] != (int)game.Indices[i])
            {
                return $"triangle {i / 3}: corner {i % 3} differs";
            }
        }

        return null;

        static bool Near(Vector3 a, Vector3 b) =>
            Math.Abs(a.X - b.X) <= ShapeTolerance && Math.Abs(a.Y - b.Y) <= ShapeTolerance && Math.Abs(a.Z - b.Z) <= ShapeTolerance;
    }

    // The Wavefront lines "v", "vn" and "f a//a b//b c//c"; a line ending of either kind.
    private static Shape Read(string text)
    {
        Shape shape = new([], [], []);
        foreach (string line in text.Split('\n'))
        {
            string[] words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length != 4)
            {
                continue;
            }

            if (words[0] == "f")
            {
                shape.Indices.AddRange(words[1..].Select(w => int.Parse(w.Split('/')[0], CultureInfo.InvariantCulture) - 1));
                continue;
            }

            float[] n = [.. words[1..].Select(w => float.Parse(w, CultureInfo.InvariantCulture))];
            (words[0] == "v" ? shape.Points : shape.Normals).Add(new Vector3(n[0], n[1], n[2]));
        }

        return shape;
    }

    private static string Obj(StaticWorldChunkMesh mesh)
    {
        StringBuilder text = new();
        foreach (StaticWorldVertex v in mesh.Vertices)
        {
            text.Append(CultureInfo.InvariantCulture, $"v {v.Position.X:F6} {v.Position.Y:F6} {v.Position.Z:F6}\n");
        }

        foreach (StaticWorldVertex v in mesh.Vertices)
        {
            text.Append(CultureInfo.InvariantCulture, $"vn {v.Normal.X:F6} {v.Normal.Y:F6} {v.Normal.Z:F6}\n");
        }

        for (int i = 0; i < mesh.Indices.Count; i += 3)
        {
            int a = (int)mesh.Indices[i] + 1, b = (int)mesh.Indices[i + 1] + 1, c = (int)mesh.Indices[i + 2] + 1;
            text.Append(CultureInfo.InvariantCulture, $"f {a}//{a} {b}//{b} {c}//{c}\n");
        }

        return text.ToString();
    }

    private static void Dump(JsonObject placement)
    {
        string folder = Environment.GetEnvironmentVariable("DREAM_PICTURE_DUMP") ?? string.Empty;
        if (folder.Length == 0)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        foreach (EquipmentShape shape in Enum.GetValues<EquipmentShape>())
        {
            File.WriteAllText(Path.Combine(folder, shape + ".txt"), Obj(EquipmentShapeLibrary.Build(shape)));
        }

        // One line per item, so that a change shows which one moved.
        string lines = string.Join(
            ",\n", placement["items"]!.AsObject().Select(pair => $" \"{pair.Key}\": {pair.Value!.ToJsonString()}"));
        File.WriteAllText(Path.Combine(folder, "placement.json"), $"{{\"items\": {{\n{lines}\n}}}}\n");
    }
}
