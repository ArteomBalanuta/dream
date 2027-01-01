using System.Buffers.Binary;
using System.Text.Json;
using Dream.Rendering.Contracts;
using Dream.Rendering.Models;
using Dream.Tests.Integration;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Figure;

/// <summary>The shipped body of the player, read from the file and compared with the contracts of the tools.</summary>
public class PlayerFigureAssetTests
{
    private const string Shipped = "dream/animations/players/human.glb";

    private static string PathOf(string relative) => Path.Combine(RepoRoot.Find(), relative);

    private static JsonElement Json(string text)
    {
        using JsonDocument document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static JsonElement Contract(string name) => Json(File.ReadAllText(PathOf($"tools/ui-assets/contracts/{name}.json")));

    /// <summary>The JSON chunk and the binary chunk of the file.</summary>
    private static (JsonElement Document, byte[] Binary) Read()
    {
        Assert.True(File.Exists(PathOf(Shipped)), $"{Shipped} is missing");
        byte[] data = File.ReadAllBytes(PathOf(Shipped));
        int length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        JsonElement document = Json(System.Text.Encoding.UTF8.GetString(data, 20, length));
        return (document, data[(28 + length)..]);
    }

    /// <summary>The numbers of one accessor, all components one after another.</summary>
    private static double[] Numbers((JsonElement Document, byte[] Binary) file, int index)
    {
        JsonElement accessor = file.Document.GetProperty("accessors")[index];
        JsonElement view = file.Document.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
        int width = accessor.GetProperty("type").GetString() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, var other => throw new InvalidDataException(other) };
        int component = accessor.GetProperty("componentType").GetInt32();
        int size = component switch { 5121 => 1, 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException($"component {component}") };
        int start = (view.TryGetProperty("byteOffset", out JsonElement a) ? a.GetInt32() : 0)
            + (accessor.TryGetProperty("byteOffset", out JsonElement b) ? b.GetInt32() : 0);
        int stride = view.TryGetProperty("byteStride", out JsonElement s) ? s.GetInt32() : width * size;
        bool normalized = accessor.TryGetProperty("normalized", out JsonElement n) && n.GetBoolean();
        var result = new double[accessor.GetProperty("count").GetInt32() * width];
        for (int i = 0; i < result.Length; i++)
        {
            ReadOnlySpan<byte> at = file.Binary.AsSpan(start + (i / width * stride) + (i % width * size));
            result[i] = component switch
            {
                5121 => at[0] / (normalized ? 255.0 : 1.0),
                5123 => BinaryPrimitives.ReadUInt16LittleEndian(at) / (normalized ? 65535.0 : 1.0),
                5125 => BinaryPrimitives.ReadUInt32LittleEndian(at),
                _ => BinaryPrimitives.ReadSingleLittleEndian(at),
            };
        }

        return result;
    }

    private static JsonElement Primitive(JsonElement document)
    {
        JsonElement mesh = Assert.Single(document.GetProperty("meshes").EnumerateArray().ToArray());
        return Assert.Single(mesh.GetProperty("primitives").EnumerateArray().ToArray());
    }

    private static double[] Attribute((JsonElement Document, byte[] Binary) file, string name) =>
        Numbers(file, Primitive(file.Document).GetProperty("attributes").GetProperty(name).GetInt32());

    [Fact]
    public void TheFileIsAMarkedBodyWithinItsLimits()
    {
        var file = Read();
        JsonElement marker = file.Document.GetProperty("asset").GetProperty("extras").GetProperty("dreamActor");
        Assert.Equal("body", marker.GetProperty("kind").GetString());
        Assert.Equal(Contract("actor_asset").GetProperty("version").GetInt32(), marker.GetProperty("version").GetInt32());
        Assert.Equal(HumanJoints.RigVersion, marker.GetProperty("rig").GetInt32());
        Assert.False(file.Document.TryGetProperty("animations", out JsonElement clips) && clips.GetArrayLength() > 0);
        Assert.InRange(new FileInfo(PathOf(Shipped)).Length, 1, 1_500_000);
        Assert.InRange(Numbers(file, Primitive(file.Document).GetProperty("indices").GetInt32()).Length / 3, 1, 18_000);
    }

    [Fact]
    public void TheSkinListsTheJointsOfTheRigInOrder()
    {
        var file = Read();
        JsonElement skin = Assert.Single(file.Document.GetProperty("skins").EnumerateArray().ToArray());
        JsonElement nodes = file.Document.GetProperty("nodes");
        string[] names = skin.GetProperty("joints").EnumerateArray().Select(j => nodes[j.GetInt32()].GetProperty("name").GetString()!).ToArray();
        JsonElement[] rig = Contract("human_rig").GetProperty("joints").EnumerateArray().ToArray();
        Assert.Equal(rig.Select(j => j.GetProperty("name").GetString()!), names);

        double[] inverse = Numbers(file, skin.GetProperty("inverseBindMatrices").GetInt32());
        for (int joint = 0; joint < rig.Length; joint++)
        {
            double[] at = rig[joint].GetProperty("at").EnumerateArray().Select(v => v.GetDouble()).ToArray();
            for (int axis = 0; axis < 3; axis++)
            {
                Assert.Equal(-at[axis], inverse[(joint * 16) + 12 + axis], 4);
            }
        }
    }

    [Fact]
    public void TheMeshStandsOnTheGroundAtTheHeightOfTheRig()
    {
        double[] positions = Attribute(Read(), "POSITION");
        var low = new Vector3d(double.MaxValue);
        var high = new Vector3d(double.MinValue);
        for (int i = 0; i < positions.Length; i += 3)
        {
            var point = new Vector3d(positions[i], positions[i + 1], positions[i + 2]);
            low = Vector3d.ComponentMin(low, point);
            high = Vector3d.ComponentMax(high, point);
        }

        double height = Contract("human_rig").GetProperty("height").GetDouble();
        Assert.InRange(low.Y, -0.002, 0.002);
        Assert.InRange(high.Y, height - 0.002, height + 0.002);
        Assert.InRange(high.X - low.X, 0.5, 1.0);
        Assert.InRange(high.Z - low.Z, 0.2, 1.0);
    }

    [Fact]
    public void TheSkinIsClosedAndEveryPointHasUpToFourWeights()
    {
        var file = Read();
        double[] positions = Attribute(file, "POSITION");
        double[] weights = Attribute(file, "WEIGHTS_0");
        double[] indices = Numbers(file, Primitive(file.Document).GetProperty("indices").GetInt32());
        Assert.Equal(positions.Length / 3 * 4, weights.Length);
        for (int i = 0; i < weights.Length; i += 4)
        {
            Assert.InRange(weights[i] + weights[i + 1] + weights[i + 2] + weights[i + 3], 0.999, 1.001);
        }

        // Points doubled at borders count as one.
        var places = new Dictionary<(double, double, double), int>();
        int Place(int vertex)
        {
            var key = (positions[3 * vertex], positions[(3 * vertex) + 1], positions[(3 * vertex) + 2]);
            if (!places.TryGetValue(key, out int place))
            {
                places[key] = place = places.Count;
            }

            return place;
        }

        var edges = new Dictionary<(int, int), int>();
        for (int face = 0; face < indices.Length; face += 3)
        {
            for (int corner = 0; corner < 3; corner++)
            {
                int a = Place((int)indices[face + corner]);
                int b = Place((int)indices[face + ((corner + 1) % 3)]);
                var edge = (Math.Min(a, b), Math.Max(a, b));
                edges[edge] = edges.GetValueOrDefault(edge) + 1;
            }
        }

        Assert.Equal(0, edges.Values.Count(count => count != 2));
    }

    [Fact]
    public void TheRegionsOfTheRigCoverTheMeshInOrder()
    {
        var file = Read();
        JsonElement primitive = Primitive(file.Document);
        JsonElement[] listed = primitive.GetProperty("extras").GetProperty("dreamRegions").EnumerateArray().ToArray();
        Assert.Equal(Contract("human_rig").GetProperty("regions").EnumerateArray().Select(r => r.GetString()), listed.Select(r => r[0].GetString()));

        int end = 0;
        foreach (JsonElement region in listed)
        {
            Assert.Equal(end, region[1].GetInt32());
            Assert.True(region[2].GetInt32() > 0);
            end += region[2].GetInt32();
        }

        Assert.Equal(Numbers(file, primitive.GetProperty("indices").GetInt32()).Length, end);
    }

    [Fact]
    public void TheGameReadsTheSkinAndTheMesh()
    {
        Assert.True(File.Exists(PathOf(Shipped)), $"{Shipped} is missing");
        AnimatedModelData model = AnimatedModelData.Load(PathOf(Shipped));
        Assert.Equal(HumanJoints.Count, model.SkinJoints?.Count);
        Assert.Empty(model.Animations);
        Assert.Single(model.MeshPrimitives.SelectMany(primitives => primitives));
    }
}
