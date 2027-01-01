using System.Text.Json.Nodes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Equipment;

public sealed class EquipmentManifestReaderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("dream-manifest-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void ReadsAWornItem()
    {
        JsonObject made = MadeUpManifest.For("worn.body.made-up");
        made["set"] = "plate";
        made["tier"] = "Rare";
        made["model"]!["draws"] = 2;
        made["hides"] = new JsonArray("chest", "upper-arm-l");

        EquipmentManifest manifest = Read(made);

        Assert.Equal("worn.body.made-up", manifest.Id);
        Assert.Equal(EquipmentSlot.Body, manifest.Slot);
        Assert.Equal("plate", manifest.SetId);
        Assert.Equal(EquipmentTier.Rare, manifest.Tier);
        Assert.Equal(2, manifest.Draws);
        Assert.Equal(new Vector3(-0.1f, -0.2f, -0.3f), manifest.Min);
        Assert.Equal(new Vector3(0.1f, 0.2f, 0.3f), manifest.Max);
        Assert.Equal(["chest", "upper-arm-l"], manifest.Hides);
        Assert.Null(manifest.Held);
    }

    [Fact]
    public void ReadsAHeldItem()
    {
        JsonObject made = MadeUpManifest.For("held.tool.made-up");
        made["held"]!["grip"] = "Hanging";
        made["held"]!["kind"] = "light";
        made["held"]!["ranged"] = true;
        made["held"]!["flame"] = MadeUpManifest.Point(0f, -0.31f, 0f);
        made["held"]!["secondHand"] = MadeUpManifest.Point(0f, 0.4f, 0f);

        HeldManifest held = Assert.IsType<HeldManifest>(Read(made).Held);

        Assert.Equal(HeldGrip.Hanging, held.Grip);
        Assert.Equal("light", held.Kind);
        Assert.True(held.Ranged);
        Assert.Equal(0.95f, held.LengthMetres);
        Assert.Equal("grip", held.Socket);
        Assert.Equal(new Vector3(0f, -0.31f, 0f), held.Flame);
        Assert.Equal(new Vector3(0f, 0.4f, 0f), held.SecondHand);
    }

    [Fact]
    public void AFieldItDoesNotKnowKeepsTheVersion()
    {
        JsonObject made = MadeUpManifest.For("worn.head.made-up");
        made["added"] = 3;
        made["model"]!["added"] = "x";

        Read(made);
    }

    public static readonly TheoryData<string, string, string> Broken = new()
    {
        { "worn.head.made-up", "schema", "\"dream.equipment/2\"" },
        { "worn.head.made-up", "id", "\"worn.head.other\"" },
        { "worn.head.made-up", "slot", "\"Body\"" },
        { "worn.head.made-up", "slot", "\"2\"" },
        { "worn.head.made-up", "set", "\"bronze\"" },
        { "worn.head.made-up", "tier", "\"Mythic\"" },
        { "worn.head.made-up", "design", "\"abc\"" },
        { "worn.head.made-up", "model/min", "[0, 0]" },
        { "worn.head.made-up", "model/min", "[0, \"a\", 0]" },
        { "worn.head.made-up", "model/min", "[1, 0, 0]" },
        { "worn.head.made-up", "model/max", "[1e999, 1, 1]" },
        { "worn.head.made-up", "model/triangles", "300.5" },
        { "worn.head.made-up", "model/draws", "\"1\"" },
        { "worn.head.made-up", "hides", "[\"tail\"]" },
        { "worn.head.made-up", "hides", "\"scalp\"" },
        { "worn.head.made-up", "drop/from", "\"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\"" },
        { "worn.head.made-up", "icon/omit", "[1]" },
        { "worn.head.made-up", "model", "7" },
        { "held.weapon.made-up", "slot", "\"OffHand\"" },
        { "held.weapon.made-up", "hides", "[\"scalp\"]" },
        { "held.weapon.made-up", "held/grip", "\"Shield\"" },
        { "held.weapon.made-up", "held/grip", "\"None\"" },
        { "held.weapon.made-up", "held/socket", "\"shield\"" },
        { "held.weapon.made-up", "held/kind", "\"\"" },
        { "held.weapon.made-up", "held/ranged", "1" },
        { "held.weapon.made-up", "held/flame", "[0, 1]" },
        { "held.shield.made-up", "held/grip", "\"Hand\"" },
        // A tier of its own for an id of today.
        { "held.weapon.sword", "tier", "\"Epic\"" },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void RefusesABrokenField(string id, string field, string value)
    {
        JsonObject made = MadeUpManifest.For(id);
        if (id == "held.weapon.sword")
        {
            made["tier"] = "Uncommon";
            Read(made);
        }

        string[] path = field.Split('/');
        JsonObject parent = path.Length == 1 ? made : made[path[0]]!.AsObject();
        parent[path[^1]] = "@";

        // Written as text: 1e999 is no number a JsonNode holds.
        MadeUpManifest.WriteText(_folder, id, made.ToJsonString().Replace("\"@\"", value, StringComparison.Ordinal));

        Refused(id);
    }

    [Theory]
    [InlineData("worn.neck.charm")]
    [InlineData("generic.head")]
    [InlineData("held.Weapon.sword")]
    public void RefusesAnIdOfTheWrongPattern(string id)
    {
        MadeUpManifest.Write(_folder, MadeUpManifest.For(id));

        Refused(id);
    }

    [Fact]
    public void RefusesAWornItemThatSaysHowItIsHeld()
    {
        JsonObject made = MadeUpManifest.For("worn.head.made-up");
        made["held"] = MadeUpManifest.For("held.weapon.made-up")["held"]!.DeepClone();
        MadeUpManifest.Write(_folder, made);

        Refused("worn.head.made-up");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a manifest")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"schema\":\"dream.equipment/1\"")]
    public void RefusesTextThatIsNoManifest(string text)
    {
        MadeUpManifest.WriteText(_folder, "worn.head.made-up", text);

        Refused("worn.head.made-up");
    }

    [Fact]
    public void RefusesAFileThatCannotBeRead()
    {
        Refused("worn.head.missing");
        Directory.CreateDirectory(Path.Combine(_folder, "worn.head.folder.json"));
        Refused("worn.head.folder");
    }

    private EquipmentManifest Read(JsonObject made)
    {
        MadeUpManifest.Write(_folder, made);
        string path = Path.Combine(_folder, made["id"]!.GetValue<string>() + ".json");

        Assert.True(EquipmentManifestReader.TryRead(path, out EquipmentManifest? manifest, out string why), why);
        return manifest;
    }

    private void Refused(string id)
    {
        Assert.False(EquipmentManifestReader.TryRead(Path.Combine(_folder, id + ".json"), out EquipmentManifest? manifest, out string why));
        Assert.Null(manifest);
        Assert.False(string.IsNullOrWhiteSpace(why));
    }
}
