using System.Text.Json;
using Dream.Assets;
using Dream.Rendering.Drops;
using Dream.Simulation.Content;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Drops;

// The ground-drop catalog: every shipped item maps, the stems and radii are pinned to the generator's manifest
// (animations/drops/drops.json, made by tools/ui-assets/gen_drops.py), and the tint stays inside the albedo ceiling.
public sealed class GroundDropCatalogTests
{
    private static string ManifestPath => AssetPaths.Animation(Path.Combine("drops", "drops.json"));

    private static JsonElement Meshes(JsonDocument manifest) => manifest.RootElement.GetProperty("meshes");

    [Fact]
    public void EveryShippedItem_IsMappedExplicitly()
    {
        foreach (ItemDefinition item in ContentCatalog.Shipped.Items)
        {
            Assert.True(GroundDropCatalog.IsMapped(item.Key), $"{item.Key} has no explicit ground model");
        }
    }

    [Fact]
    public void TheFileStems_FollowTheEnum_AreSnakeCase_AndUnique()
    {
        Assert.Equal(GroundDropCatalog.ModelCount, GroundDropCatalog.FileStems.Length);
        Assert.Equal(GroundDropCatalog.ModelCount, Enum.GetValues<GroundDropModel>().Length);
        Assert.Equal("blade", GroundDropCatalog.FileStems[(int)GroundDropModel.Blade]);
        Assert.Equal("kite_shield", GroundDropCatalog.FileStems[(int)GroundDropModel.KiteShield]);
        Assert.Equal("wisp_jar", GroundDropCatalog.FileStems[(int)GroundDropModel.WispJar]);
        Assert.Equal("sack", GroundDropCatalog.FileStems[(int)GroundDropModel.Sack]);
        Assert.Equal(GroundDropCatalog.FileStems.Length, GroundDropCatalog.FileStems.Distinct().Count());
        Assert.Equal("rarity_ring", GroundDropCatalog.RingStem);
    }

    [Fact]
    public void TheManifestStems_AreTheFileStemsThenTheRing()
    {
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath));
        string[] stems = Meshes(manifest).EnumerateArray().Select(m => m.GetProperty("stem").GetString()!).ToArray();

        Assert.Equal(GroundDropCatalog.FileStems.Append(GroundDropCatalog.RingStem).ToArray(), stems);
    }

    [Fact]
    public void EveryModelAndTheRing_ExistsOnDisk()
    {
        for (int i = 0; i < GroundDropCatalog.ModelCount; i++)
        {
            string path = GroundDropCatalog.ModelPath((GroundDropModel)i);
            Assert.True(File.Exists(path), path);
        }

        Assert.True(File.Exists(GroundDropCatalog.RingPath), GroundDropCatalog.RingPath);
    }

    [Fact]
    public void TheRadii_MatchTheManifest_WithinTwoCentimetres()
    {
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath));
        foreach (JsonElement mesh in Meshes(manifest).EnumerateArray())
        {
            string stem = mesh.GetProperty("stem").GetString()!;
            int index = Array.IndexOf(GroundDropCatalog.FileStems, stem);
            if (index < 0)
            {
                continue;
            }

            float radius = mesh.GetProperty("radius").GetSingle();
            float catalog = GroundDropCatalog.Radius((GroundDropModel)index);
            Assert.True(MathF.Abs(catalog - radius) <= 0.02f, $"{stem}: catalog {catalog} vs manifest {radius}");
        }
    }

    [Fact]
    public void EveryItem_FitsTheCullBox_AtItsScale()
    {
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath));
        Dictionary<string, (float Radius, float Height)> sizes = Meshes(manifest).EnumerateArray().ToDictionary(
            m => m.GetProperty("stem").GetString()!,
            m => (m.GetProperty("radius").GetSingle(), m.GetProperty("height").GetSingle()));
        foreach (ItemDefinition item in ContentCatalog.Shipped.Items)
        {
            GroundDropVisual visual = GroundDropCatalog.Resolve(item.Key);
            (float radius, float height) = sizes[GroundDropCatalog.FileStems[(int)visual.Model]];
            Assert.True(radius * visual.Scale <= GroundDropCatalog.CullRadius, $"{item.Key} radius");
            Assert.True(height * visual.Scale <= GroundDropCatalog.CullHeight, $"{item.Key} height");
        }
    }

    [Fact]
    public void TheCatalogRadii_FitTheCullRadius_AtEveryItemsScale()
    {
        foreach (ItemDefinition item in ContentCatalog.Shipped.Items)
        {
            GroundDropVisual visual = GroundDropCatalog.Resolve(item.Key);
            Assert.True(GroundDropCatalog.Radius(visual.Model) * visual.Scale <= GroundDropCatalog.CullRadius, item.Key);
        }
    }

    [Fact]
    public void TheRingAlbedo_TimesTheTint_StaysUnderTheCeiling_PerRarity()
    {
        using JsonDocument manifest = JsonDocument.Parse(File.ReadAllText(ManifestPath));
        JsonElement ring = Meshes(manifest).EnumerateArray()
            .Single(m => m.GetProperty("stem").GetString() == GroundDropCatalog.RingStem);
        float[] albedo = ring.GetProperty("albedo_max").EnumerateArray().Select(e => e.GetSingle()).ToArray();
        Assert.True(albedo.Max() <= 0.22f + 1e-4f);

        foreach (ItemRarity rarity in Enum.GetValues<ItemRarity>())
        {
            Vector3 offset = GroundDropCatalog.RingTintOffset(rarity);
            Assert.True(albedo[0] * (1f + offset.X) <= 0.40f + 1e-4f, $"{rarity} r");
            Assert.True(albedo[1] * (1f + offset.Y) <= 0.40f + 1e-4f, $"{rarity} g");
            Assert.True(albedo[2] * (1f + offset.Z) <= 0.40f + 1e-4f, $"{rarity} b");
        }
    }

    [Fact]
    public void TheRingTintBound_HoldsForTheNominalAlbedo_EvenWithoutTheManifest()
    {
        foreach (ItemRarity rarity in Enum.GetValues<ItemRarity>())
        {
            Vector3 offset = GroundDropCatalog.RingTintOffset(rarity);
            Assert.True(0.22f * (1f + MathF.Max(offset.X, MathF.Max(offset.Y, offset.Z))) <= 0.40f, rarity.ToString());
        }
    }

    [Fact]
    public void TheRingTint_IsZeroForCommon_AndDistinctForTheOthers()
    {
        Assert.Equal(Vector3.Zero, GroundDropCatalog.RingTintOffset(ItemRarity.Common));
        Assert.NotEqual(GroundDropCatalog.RingTintOffset(ItemRarity.Uncommon), GroundDropCatalog.RingTintOffset(ItemRarity.Rare));
        Assert.NotEqual(Vector3.Zero, GroundDropCatalog.RingTintOffset(ItemRarity.Uncommon));
        Assert.NotEqual(Vector3.Zero, GroundDropCatalog.RingTintOffset(ItemRarity.Rare));
    }

    [Fact]
    public void TheRingScale_IsClamped()
    {
        Assert.Equal(GroundDropCatalog.RingScaleMin, GroundDropCatalog.RingScale(new GroundDropVisual(GroundDropModel.PotionHeal, 0.5f)));
        Assert.Equal(GroundDropCatalog.RingScaleMax, GroundDropCatalog.RingScale(new GroundDropVisual(GroundDropModel.Blade, 3f)));
    }

    [Theory]
    [InlineData("gear.greatsword", GroundDropModel.Blade, 1.3f)]
    [InlineData("gear.iron-dagger", GroundDropModel.Dagger, 1f)]
    [InlineData("potion.mana", GroundDropModel.PotionMana, 1f)]
    [InlineData("consumable.greater-heal", GroundDropModel.PotionHeal, 1.1f)]
    public void Resolve_ReturnsTheContractRow(string key, GroundDropModel model, float scale)
    {
        GroundDropVisual visual = GroundDropCatalog.Resolve(key);

        Assert.Equal(model, visual.Model);
        Assert.Equal(scale, visual.Scale);
    }

    [Fact]
    public void AnUnknownKind_FallsBackToTheSack()
    {
        Assert.Equal(new GroundDropVisual(GroundDropModel.Sack, 1f), GroundDropCatalog.Resolve("no.such-item"));
        Assert.Equal(new GroundDropVisual(GroundDropModel.Sack, 1f), GroundDropCatalog.Resolve(string.Empty));
    }

    [Theory]
    [InlineData("worn.head.x", GroundDropModel.Helm)]
    [InlineData("worn.body.x", GroundDropModel.Chest)]
    [InlineData("worn.hands.x", GroundDropModel.Gloves)]
    [InlineData("worn.feet.x", GroundDropModel.Boots)]
    [InlineData("worn.legs.x", GroundDropModel.Legs)]
    [InlineData("worn.neck.x", GroundDropModel.Amulet)]
    [InlineData("worn.ring.x", GroundDropModel.Ring)]
    [InlineData("worn.back.x", GroundDropModel.Cloak)]
    [InlineData("held.shield.x", GroundDropModel.KiteShield)]
    [InlineData("held.weapon.x", GroundDropModel.Blade)]
    [InlineData("consumable.potion.mana", GroundDropModel.PotionMana)]
    [InlineData("consumable.potion.heal", GroundDropModel.PotionHeal)]
    [InlineData("held.tool.x", GroundDropModel.Sack)]
    public void TheVisualIdPrefix_PicksTheFallbackModel(string visualId, GroundDropModel expected)
    {
        Assert.Equal(expected, GroundDropCatalog.ModelForVisualId(visualId));
    }
}
