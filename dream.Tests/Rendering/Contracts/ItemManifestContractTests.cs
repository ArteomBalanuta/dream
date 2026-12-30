using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dream.Rendering.Actors;
using Dream.Simulation.Inventory;
using Dream.Tests.Integration;
using Xunit;

namespace Dream.Tests.Rendering.Contracts;

public class ItemManifestContractTests
{
    private static readonly string[] DrawnSlots =
        ["MainHand", "OffHand", "Head", "Body", "Hands", "Feet", "Legs", "Back", "Companion"];

    private static readonly string[] HeldSlots = ["MainHand", "OffHand"];

    private static readonly JsonElement Root = Load();

    private static JsonElement Load()
    {
        string path = Path.Combine(RepoRoot.Find(), "tools", "ui-assets", "contracts", "item_manifest.json");
        if (!File.Exists(path))
        {
            return default;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    private static JsonElement At(string path)
    {
        Assert.True(Root.ValueKind == JsonValueKind.Object, "tools/ui-assets/contracts/item_manifest.json is missing");
        JsonElement element = Root;
        foreach (string name in path.Split('/'))
        {
            Assert.True(element.TryGetProperty(name, out JsonElement next), $"missing {path}");
            element = next;
        }

        return element;
    }

    private static string[] Strings(string path) => At(path).EnumerateArray().Select(value => value.GetString()!).ToArray();

    private static double[] Numbers(string path) => At(path).EnumerateArray().Select(value => value.GetDouble()).ToArray();

    [Fact]
    public void Header_NamesTheSchemaAndTheSizeLimit()
    {
        Assert.Equal("dream.equipment/1", At("schema").GetString());
        Assert.Equal(16_000, At("maxBytes").GetInt32());
    }

    [Fact]
    public void Fields_AreTheOnesOfTheDesignExample()
    {
        Assert.Equal(
            [
                "schema", "id", "slot", "set", "tier", "design",
                "model.bytes", "model.triangles", "model.vertices", "model.plates", "model.draws", "model.texturePixels",
                "model.min", "model.max",
                "hides",
                "held.grip", "held.kind", "held.ranged", "held.lengthMetres", "held.socket", "held.gripRadius",
                "held.secondHand", "held.flame",
                "drop.bytes", "drop.triangles", "drop.radius", "drop.height", "drop.from",
                "icon.yaw", "icon.pitch", "icon.roll", "icon.omit",
            ],
            At("fields").EnumerateObject().Select(field => field.Name));
    }

    [Fact]
    public void Fields_SayTheirTypeAndTheSlotsThatNeedThem()
    {
        foreach (JsonProperty field in At("fields").EnumerateObject())
        {
            Assert.Contains(field.Value.GetProperty("type").GetString(),
                new[] { "string", "enum", "integer", "number", "boolean", "vec3", "strings" });
            string[] expected = field.Name.StartsWith("held.", StringComparison.Ordinal) ? HeldSlots : DrawnSlots;
            Assert.Equal(expected, field.Value.GetProperty("for").EnumerateArray().Select(slot => slot.GetString()!));
        }
    }

    [Fact]
    public void Names_AreThoseOfTheGameEnums()
    {
        string[] unworn = ["Neck", "RingLeft", "RingRight"];
        Assert.Equal(Enum.GetNames<EquipmentSlot>().Except(unworn), Strings("fields/slot/values"));
        Assert.Equal(DrawnSlots, Strings("fields/slot/values"));
        Assert.Equal(Enum.GetNames<EquipmentTier>(), Strings("fields/tier/values"));
        Assert.Equal(["Hand", "Shield", "Hanging"], Strings("fields/held.grip/values"));
        Assert.Equal(["leather", "iron", "plate", "sorcerer"], Strings("fields/set/values"));
        Assert.True(At("fields/set/nullable").GetBoolean());
        Assert.Equal(["grip", "shield"], Strings("fields/held.socket/values"));
    }

    [Theory]
    [InlineData("held.tool.torch", true)]
    [InlineData("worn.back.travel-cloak", true)]
    [InlineData("worn.neck.amulet", false)]
    [InlineData("held.Weapon.sword", false)]
    public void Id_MatchesTheDesignPattern(string id, bool valid)
    {
        Assert.Equal(64, At("fields/id/maxLength").GetInt32());
        Assert.Equal(valid, Regex.IsMatch(id, At("fields/id/pattern").GetString()!));
    }

    [Fact]
    public void Ranges_AreTheDesignLimits()
    {
        Assert.Equal("^[0-9a-f]{64}$", At("fields/design/pattern").GetString());
        Assert.Equal([1, 2], Numbers("fields/model.draws/range"));
        Assert.Equal([2, 24], Numbers("fields/model.plates/range"));
        Assert.Equal([2, 6], Numbers("fields/model.plates/bySlot/Companion"));
    }

    [Theory]
    [InlineData("Body", 4500, 800_000, 512)]
    [InlineData("Hands", 2400, 500_000, 256)]
    [InlineData("Legs", 2200, 500_000, 256)]
    [InlineData("Head", 2000, 500_000, 256)]
    [InlineData("Feet", 1900, 500_000, 256)]
    [InlineData("Back", 1800, 500_000, 256)]
    [InlineData("Companion", 600, 500_000, 128)]
    [InlineData("OffHand", 1200, 500_000, 256)]
    [InlineData("MainHand", 1500, 500_000, 256)]
    public void ModelBudgets_AreGivenBySlot(string slot, int triangles, int bytes, int pixels)
    {
        // The off hand is the shields', the main hand that of every other held item.
        Assert.Equal([300, triangles], Numbers($"fields/model.triangles/bySlot/{slot}"));
        Assert.Equal([0, bytes], Numbers($"fields/model.bytes/bySlot/{slot}"));
        Assert.Equal([128, pixels], Numbers($"fields/model.texturePixels/bySlot/{slot}"));
    }

    [Fact]
    public void DropAndGripRanges_AreGiven()
    {
        Assert.Equal([0, 90_000], Numbers("fields/drop.bytes/range"));
        Assert.Equal([0, 1200], Numbers("fields/drop.triangles/range"));
        Assert.Equal([0, 0.7], Numbers("fields/drop.radius/range"));
        Assert.Equal([0, 0.45], Numbers("fields/drop.height/range"));
        Assert.Equal([0.022, 0.03], Numbers("fields/held.gripRadius/range"));
    }

    [Fact]
    public void IdPrefixes_SayTheSlot()
    {
        Assert.Equal("Head", At("slotOfPrefix/worn.head").GetString());
        Assert.Equal("Companion", At("slotOfPrefix/worn.companion").GetString());
        Assert.Equal("OffHand", At("slotOfPrefix/held.shield").GetString());
        Assert.Equal("MainHand", At("slotOfPrefix/held.weapon").GetString());
        Assert.Equal(11, At("slotOfPrefix").EnumerateObject().Count());
    }
}
