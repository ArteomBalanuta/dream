using System.Linq;
using System.Text.Json;
using Dream.Rendering.Actors;
using Dream.Rendering.Outfit;
using Dream.Tests.Integration;
using Dream.Tests.Rendering.Outfit;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

public class ActorAssetContractTests
{
    private static readonly JsonElement Root = Load();

    private static JsonElement Load()
    {
        string path = Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "contracts", "actor_asset.json");
        if (!File.Exists(path))
        {
            return default;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    private static JsonElement At(string path)
    {
        Assert.True(Root.ValueKind == JsonValueKind.Object, "tools/ui-assets/contracts/actor_asset.json is missing");
        JsonElement element = Root;
        foreach (string name in path.Split('/'))
        {
            Assert.True(element.TryGetProperty(name, out JsonElement next), $"missing {path}");
            element = next;
        }

        return element;
    }

    private static double[] Numbers(string path) => At(path).EnumerateArray().Select(value => value.GetDouble()).ToArray();

    private static string[] Strings(string path) => At(path).EnumerateArray().Select(value => value.GetString()!).ToArray();

    private static string[] Names(string path) => At(path).EnumerateObject().Select(property => property.Name).ToArray();

    [Fact]
    public void Tints_AreTheFiveRowsOfTheGame()
    {
        Assert.Equal(Enum.GetNames<EquipmentTier>(), Names("tints"));
        foreach (EquipmentTier tier in Enum.GetValues<EquipmentTier>())
        {
            EquipmentTint tint = EquipmentTintCatalog.TintFor(tier);
            AssertColour(tint.Primary, $"tints/{tier}/primary");
            AssertColour(tint.Accent, $"tints/{tier}/accent");
        }

        Assert.Equal(EquipmentTint.MaxAlbedoChannel, (float)At("albedoCeiling").GetDouble());
    }

    private static void AssertColour(Vector3 expected, string path)
    {
        double[] actual = Numbers(path);
        Assert.Equal(3, actual.Length);
        Assert.Equal(expected.X, (float)actual[0]);
        Assert.Equal(expected.Y, (float)actual[1]);
        Assert.Equal(expected.Z, (float)actual[2]);
    }

    [Fact]
    public void Header_HasTheVersionMarkerAndTolerances()
    {
        Assert.Equal(1, At("version").GetInt32());
        Assert.Equal("dreamActor", At("marker/key").GetString());
        Assert.Equal(["version", "kind", "rig"], Strings("marker/fields"));
        Assert.Equal("dreamRegions", At("regionsExtra").GetString());
        Assert.Equal(0.0005, At("inverseBindTolerance").GetDouble());
        Assert.Equal(0.01, At("weightSumTolerance").GetDouble());
    }

    [Fact]
    public void Kinds_SayWhichHaveASkinAndHowManyPrimitives()
    {
        Assert.Equal(["body", "worn", "held", "drop"], Names("kinds"));
        foreach (string kind in Names("kinds"))
        {
            Assert.Equal(kind is "body" or "worn", At($"kinds/{kind}/skin").GetBoolean());
            Assert.Equal(1, At($"kinds/{kind}/meshNodes").GetInt32());
            Assert.Equal(kind == "body" ? 1 : 2, At($"kinds/{kind}/maxPrimitives").GetInt32());
            Assert.Equal(kind == "body", At($"kinds/{kind}/regions").GetBoolean());
        }
    }

    [Fact]
    public void Attributes_AreTheOnesTheDesignLists()
    {
        Assert.Equal(["POSITION", "NORMAL", "TEXCOORD_0", "JOINTS_0", "WEIGHTS_0", "indices"], Names("attributes"));
        Assert.True(At("attributes/JOINTS_0/skinnedOnly").GetBoolean());
        Assert.True(At("attributes/WEIGHTS_0/skinnedOnly").GetBoolean());
        Assert.Equal(["TANGENT"], Strings("container/forbiddenAttributes"));
    }

    [Fact]
    public void Maps_HaveTheirSlotsAndChannels()
    {
        Assert.Equal(["base", "surface", "glow"], Names("maps"));
        Assert.Equal(["baseColorTexture"], Strings("maps/base/slots"));
        Assert.Equal(["metallicRoughnessTexture", "occlusionTexture"], Strings("maps/surface/slots"));
        Assert.Equal(["emissiveTexture"], Strings("maps/glow/slots"));
        Assert.Equal(["occlusion", "roughness", "metal", "trim"], Strings("maps/surface/channels"));
        Assert.True(At("maps/base/required").GetBoolean());
        Assert.True(At("maps/surface/required").GetBoolean());
        Assert.False(At("maps/glow/required").GetBoolean());
        Assert.Equal([1, 0.5], Numbers("maps/surface/sizeOfBase"));
    }

    [Fact]
    public void SizesAndLimits_AreTheDesignNumbers()
    {
        AssertNumbers("sizes", ("figure", 512), ("bodySlot", 512), ("drop", 128), ("wisp", 128), ("other", 256));
        AssertNumbers(
            "limits",
            ("fileBytes", 16_000_000),
            ("vertices", 40_000),
            ("triangles", 60_000),
            ("texturePixels", 512),
            ("textures", 2),
            ("glowMaps", 1),
            ("joints", 64),
            ("regions", 32),
            ("albedoPercentile", 99.9),
            ("plateAlbedoMeanTolerance", 0.25));
        Assert.Equal([0.05, 0.25], Numbers("trimShare"));
    }

    private static void AssertNumbers(string path, params (string Name, double Value)[] expected)
    {
        Assert.Equal(expected.Select(entry => entry.Name), Names(path));
        foreach ((string name, double value) in expected)
        {
            Assert.Equal(value, At($"{path}/{name}").GetDouble());
        }
    }

    [Fact]
    public void Rules_AreTheReaderRules()
    {
        Assert.Equal(
            [
                "Unreadable", "Marker", "Version", "Kind", "RigVersion", "Joint", "InverseBind", "Attribute", "Index", "NotFinite",
                "Weights", "Region", "Primitives", "Texture", "Limit",
            ],
            Strings("rules"));
    }

    [Fact]
    public void Reader_HoldsTheNumbersOfTheContract()
    {
        Assert.Equal(At("version").GetInt32(), ActorAssetReader.Version);
        Assert.Equal(At("marker/key").GetString(), ActorAssetReader.MarkerKey);
        Assert.Equal(At("regionsExtra").GetString(), ActorAssetReader.RegionsKey);
        Assert.Equal(At("limits/fileBytes").GetInt32(), ActorAssetReader.MaxFileBytes);
        Assert.Equal(At("limits/vertices").GetInt32(), ActorAssetReader.MaxVertices);
        Assert.Equal(At("limits/triangles").GetInt32(), ActorAssetReader.MaxTriangles);
        Assert.Equal(At("limits/texturePixels").GetInt32(), ActorAssetReader.MaxTexturePixels);
        Assert.Equal(At("limits/textures").GetInt32(), ActorAssetReader.MaxTextures);
        Assert.Equal(At("limits/glowMaps").GetInt32(), ActorAssetReader.MaxGlowMaps);
        Assert.Equal(At("limits/joints").GetInt32(), ActorAssetReader.MaxJoints);
        Assert.Equal(At("limits/regions").GetInt32(), ActorAssetReader.MaxRegions);
        Assert.Equal((float)At("inverseBindTolerance").GetDouble(), ActorAssetReader.InverseBindTolerance);
        Assert.Equal((float)At("weightSumTolerance").GetDouble(), ActorAssetReader.WeightSumTolerance);
        Assert.Equal(
            Names("kinds").Select(kind => (
                kind,
                At($"kinds/{kind}/skin").GetBoolean(),
                At($"kinds/{kind}/maxPrimitives").GetInt32(),
                At($"kinds/{kind}/regions").GetBoolean())),
            ActorAssetReader.Kinds);
    }

    [Fact]
    public void Rules_AreThoseOfTheReaderAndEachHasABadFile()
    {
        Assert.Equal(Strings("rules"), Enum.GetNames<ActorAssetRule>());
        Assert.Equal(Enum.GetValues<ActorAssetRule>(), MadeUpGlb.Bad.Values.Select(bad => bad.Rule).Distinct().Order());
    }

    [Theory]
    [InlineData("steel", new[] { 0.300, 0.315, 0.345 }, 1, 0.30, new[] { 0.22, 0.42 }, 0)]
    [InlineData("iron", new[] { 0.115, 0.115, 0.130 }, 0.85, 0.55, new[] { 0.45, 0.68 }, 0)]
    [InlineData("gold", new[] { 0.360, 0.240, 0.075 }, 1, 0.30, new[] { 0.22, 0.42 }, 0)]
    [InlineData("leather", new[] { 0.125, 0.068, 0.043 }, 0, 0.52, new[] { 0.42, 0.64 }, 0.25)]
    [InlineData("cloth", null, 0, 0.95, new[] { 0.90, 1.0 }, 0)]
    [InlineData("wood", new[] { 0.250, 0.165, 0.085 }, 0, 0.80, new[] { 0.72, 0.84 }, 0.10)]
    [InlineData("bone", new[] { 0.400, 0.365, 0.290 }, 0, 0.46, new[] { 0.38, 0.56 }, 0.20)]
    [InlineData("lacquer", null, 0.55, 0.30, new[] { 0.22, 0.40 }, 0)]
    [InlineData("skin", null, 0, 0.60, null, 0)]
    [InlineData("hair", null, 0, 0.70, null, 0)]
    [InlineData("glow", null, 0, 0.60, null, 0)]
    public void Materials_AreTheTableOfTheDesign(
        string name, double[]? albedo, double metal, double roughness, double[]? range, double trim)
    {
        string path = $"materials/{name}";
        AssertOptional(albedo, $"{path}/albedo");
        Assert.Equal(metal, At($"{path}/metal").GetDouble());
        Assert.Equal(roughness, At($"{path}/roughness").GetDouble());
        AssertOptional(range, $"{path}/roughnessRange");
        Assert.Equal(trim, At($"{path}/trim").GetDouble());
    }

    private static void AssertOptional(double[]? expected, string path)
    {
        if (expected is null)
        {
            Assert.Equal(JsonValueKind.Null, At(path).ValueKind);
            return;
        }

        Assert.Equal(expected, Numbers(path));
    }

    [Fact]
    public void Materials_AreElevenAndNoneExceedsTheCeiling()
    {
        Assert.Equal(11, Names("materials").Length);
        foreach (string name in Names("materials"))
        {
            JsonElement albedo = At($"materials/{name}/albedo");
            if (albedo.ValueKind == JsonValueKind.Array)
            {
                Assert.All(albedo.EnumerateArray(), value => Assert.InRange(value.GetDouble(), 0, 0.42));
            }
        }
    }

    [Fact]
    public void LookLimits_AreTheDesignNumbers()
    {
        Assert.Equal(["day", "neutral", "torch"], Strings("look/setKinds/lights"));
        Assert.Equal(8, At("look/setKinds/minLab").GetDouble());
        Assert.Equal(["day", "neutral"], Strings("look/steelContrast/lights"));
        Assert.Equal([95, 20], Numbers("look/steelContrast/percentiles"));
        Assert.Equal(1.8, At("look/steelContrast/min").GetDouble());
        Assert.Equal(0.9, At("look/glare/above").GetDouble());
        Assert.Equal(0.05, At("look/glare/maxShare").GetDouble());
        Assert.Equal(0.75, At("look/crease/max").GetDouble());
        Assert.Equal(1.25, At("look/outline/ratio").GetDouble());
        Assert.Equal(0.45, At("look/outline/day").GetDouble());
        Assert.Equal(0.90, At("look/outline/night").GetDouble());
    }
}
