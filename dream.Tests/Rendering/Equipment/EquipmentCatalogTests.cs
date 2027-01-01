using System.Text.Json;
using System.Text.Json.Nodes;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Equipment;
using Dream.Simulation.Inventory;
using Dream.Tests.Acceptance.Equipment;
using Dream.Tests.Integration;
using Dream.Tests.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Equipment;

public sealed class EquipmentCatalogTests : EquipmentCatalogContractTests, IDisposable
{
    private const string Sword = "held.weapon.sword";
    private const string Cuirass = "worn.body.plate-cuirass";
    private const string Kite = "held.shield.kite";
    private const string Torch = "held.tool.torch";
    private const string Lantern = "held.tool.lantern";
    private const string NewHelm = "worn.head.new-helm";
    private const string NewShield = "held.shield.new-shield";

    private static readonly string[] Generics =
    [
        "generic.back", "generic.body", "generic.companion", "generic.feet", "generic.hands", "generic.head", "generic.legs",
        "held.generic",
    ];

    private readonly string _folder = Directory.CreateTempSubdirectory("dream-catalog-").FullName;
    private readonly List<string> _log = [];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // The contract runs on a folder with a model of every kind.
    protected override IEquipmentCatalog Create()
    {
        WriteModels();
        return Load();
    }

    [Fact]
    public void GripsAndFormsKeepTheirNamesAndOrder()
    {
        Assert.Equal(["None", "Hand", "Shield", "Hanging"], Enum.GetNames<HeldGrip>());
        Assert.Equal(["Model", "Parts", "Generic"], Enum.GetNames<EquipmentForm>());
    }

    // Holds before and after items ship a model, so it says nothing about the form.
    [Fact]
    public void ShippedListsEveryIdOfTodayAndThePlainForms()
    {
        IEquipmentCatalog shipped = EquipmentCatalog.Shipped;
        Assert.Same(shipped, EquipmentCatalog.Shipped);

        string[] ids = [.. shipped.Items.Select(item => item.VisualId)];
        string[] today = [.. ArmourMeshCatalog.KnownVisualIds.Concat(WeaponMeshCatalog.KnownVisualIds)];
        Assert.Equal(today.Concat(Generics).Order(StringComparer.Ordinal), ids);
        Assert.Equal(27, ids.Count(id => id.StartsWith("worn.", StringComparison.Ordinal)));
        Assert.Equal(23, ids.Count(id => id.StartsWith("held.", StringComparison.Ordinal) && id != "held.generic"));
        Assert.Equal(Generics, ids.Where(id => shipped.Resolve(EquipmentSlot.Body, id).Form == EquipmentForm.Generic));
    }

    [Fact]
    public void EveryDrawnIdOfTheContentResolves()
    {
        string path = Path.Combine(RepoRoot.Find(), "dream", "config", "content", "items.json");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        List<string> ids = [];
        Collect(document.RootElement, ids);
        // Necklaces and rings are worn too, and nothing draws them; consumables are neither held nor worn.
        string[] drawn = [.. ids.Where(id =>
            (id.StartsWith("held.", StringComparison.Ordinal) || id.StartsWith("worn.", StringComparison.Ordinal))
            && !id.StartsWith("worn.neck.", StringComparison.Ordinal) && !id.StartsWith("worn.ring.", StringComparison.Ordinal))];

        Assert.NotEmpty(drawn);
        Assert.All(drawn, id => Assert.True(EquipmentCatalog.Shipped.TryGet(id, out _), id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutManifestsEveryItemIsItsPartModelAndTheLogSaysSoOnce(bool missing)
    {
        IEquipmentCatalog catalog = EquipmentCatalog.Load(missing ? Path.Combine(_folder, "missing") : _folder, _log.Add);

        Assert.Equal(58, catalog.Items.Count);
        Assert.Equal(50, catalog.Items.Count(item => item.Form == EquipmentForm.Parts));
        Assert.Single(_log);
    }

    [Fact]
    public void APartItemCarriesWhatTheOldCataloguesSay()
    {
        IEquipmentCatalog catalog = Load();

        foreach (EquipmentItem item in catalog.Items.Where(item => item.Form == EquipmentForm.Parts))
        {
            string id = item.VisualId;
            Assert.Equal(id, item.PartsId);
            Assert.Equal(EquipmentTintCatalog.TierOf(id), item.Tier);
            Assert.Equal(EquipmentTintCatalog.Resolve(id), item.Tint);
            Assert.Null(item.Kind);
            Assert.Equal(WeaponMeshCatalog.IsRanged(id), item.IsRanged);
            Assert.Equal(WeaponMeshCatalog.IsShield(id), item.Grip == HeldGrip.Shield);
            Assert.True(item.Max.X > item.Min.X && item.Max.Y > item.Min.Y && item.Max.Z > item.Min.Z, id);

            if (WeaponMeshCatalog.IsKnown(id))
            {
                Assert.Equal(HeldItemScale.TargetLengthMetres(id), item.LengthMetres);
                Assert.Equal(HeldItemScale.TargetLengthMetres(id) * HeldItemScale.ModelUnitsPerMetre, item.Max.Y - item.Min.Y, 4);
                Vector3? flame = WeaponMeshCatalog.TryGetFlamePoint(id, out Vector3 point) ? point * HeldItemScale.Resolve(id) : null;
                Assert.Equal(flame, item.FlamePoint);
            }
        }
    }

    // In the rig's space at rest: a helm sits on the head, boots on the ground, and a pair reaches both sides.
    [Fact]
    public void APartItemThatIsWornHasItsBoundsOnTheFigure()
    {
        IEquipmentCatalog catalog = Load();

        EquipmentItem helm = Get(catalog, "worn.head.iron-helm");
        Assert.InRange(helm.Min.Y, 2f, 2.5f);
        Assert.InRange(helm.Max.Y, 2.5f, 3.4f);
        EquipmentItem boots = Get(catalog, "worn.feet.iron-boots");
        Assert.InRange(boots.Min.Y, -0.2f, 0.2f);
        Assert.InRange(boots.Max.Y, 0.2f, 1f);
        foreach (string id in new[] { "worn.feet.iron-boots", "worn.hands.iron-gauntlets", "worn.legs.plate-greaves" })
        {
            EquipmentItem pair = Get(catalog, id);
            Assert.True(pair.Max.X > 0.15f, id);
            Assert.Equal(-pair.Max.X, pair.Min.X, 4);
        }
    }

    [Fact]
    public void TheSetsHoldTheirMembers()
    {
        IEquipmentCatalog catalog = Load();

        Assert.Equal(["leather", "iron", "plate", "sorcerer"], catalog.Sets.Select(set => set.Id));
        Assert.Empty(SetsMembership.Faults(
            [.. catalog.Sets.Select(set => (set.Id, set.Items.ToArray().Select(item => item.VisualId).ToArray()))],
            [.. catalog.Items.Select(item => (item.VisualId, item.SetId))]));
    }

    [Fact]
    public void AGoodManifestMakesAModel()
    {
        JsonObject made = MadeUpManifest.For(Cuirass);
        made["set"] = "plate";
        made["tier"] = "Rare";
        made["hides"] = new JsonArray("chest", "belly");
        made["model"]!["draws"] = 2;
        MadeUpManifest.Write(_folder, made);

        EquipmentItem item = Get(Load(), Cuirass);

        Assert.Equal(EquipmentForm.Model, item.Form);
        Assert.Equal(Path.Combine(_folder, Cuirass + ".glb"), item.ModelPath);
        Assert.Equal(Cuirass, item.PartsId);
        Assert.Equal("plate", item.SetId);
        Assert.Equal(EquipmentTier.Rare, item.Tier);
        Assert.Equal(EquipmentTintCatalog.TintFor(EquipmentTier.Rare), item.Tint);
        Assert.Equal(2, item.Draws);
        Assert.Equal(new Vector3(-0.1f, -0.2f, -0.3f), item.Min);
        Assert.Equal(new Vector3(0.1f, 0.2f, 0.3f), item.Max);
        Assert.Equal(["chest", "belly"], item.HiddenRegions.ToArray());
        Assert.Empty(_log);
    }

    [Fact]
    public void AHeldModelKeepsItsHandWithoutTheModel()
    {
        JsonObject made = MadeUpManifest.For(Sword);
        made["tier"] = "Uncommon";
        made["held"]!["secondHand"] = MadeUpManifest.Point(0f, 0.2f, 0f);
        MadeUpManifest.Write(_folder, made);
        IEquipmentCatalog catalog = Load();

        EquipmentItem item = Get(catalog, Sword);
        EquipmentItem plain = catalog.WithoutModel(item);

        Assert.Equal((HeldGrip.Hand, "grip", "one-hand-blade", 0.95f), (item.Grip, item.Socket, item.Kind, item.LengthMetres));
        Assert.Equal(new Vector3(0f, 0.2f, 0f), item.SecondHand);
        Assert.Equal(EquipmentForm.Parts, plain.Form);
        Assert.Equal(Sword, plain.PartsId);
        Assert.Equal((item.Grip, item.Socket, item.Kind, item.SecondHand), (plain.Grip, plain.Socket, plain.Kind, plain.SecondHand));
        Assert.Equal(item.Tint, plain.Tint);
        Assert.Equal(0.95f * HeldItemScale.ModelUnitsPerMetre, plain.Max.Y - plain.Min.Y, 4);
    }

    [Theory]
    [InlineData(NewHelm, "generic.head", "worn.head.leather-cap")]
    [InlineData(NewShield, "held.generic", "held.generic")]
    public void AnAddedItemFallsBackToThePlainForm(string id, string generic, string partsId)
    {
        MadeUpManifest.Write(_folder, MadeUpManifest.For(id));
        IEquipmentCatalog catalog = Load();

        EquipmentItem item = Get(catalog, id);
        EquipmentItem plain = catalog.WithoutModel(item);

        Assert.Equal(EquipmentForm.Model, item.Form);
        Assert.Equal(partsId, item.PartsId);
        Assert.Equal((EquipmentForm.Generic, id, partsId), (plain.Form, plain.VisualId, plain.PartsId));
        Assert.Equal(item.Grip, plain.Grip);
        Assert.Equal(Get(catalog, generic).Max, plain.Max);
    }

    // Today's distance from the top of the bail to the flame (equipment.md 6).
    [Theory]
    [InlineData(Lantern, -0.31f)]
    [InlineData("held.gear.ward-lantern", -0.33f)]
    public void AHangingLanternWithoutItsModelHangsFromItsBail(string id, float flameY)
    {
        JsonObject made = MadeUpManifest.For(id);
        made["tier"] = EquipmentTintCatalog.TierOf(id).ToString();
        made["held"]!["grip"] = "Hanging";
        made["held"]!["flame"] = MadeUpManifest.Point(0f, -0.3f, 0f);
        MadeUpManifest.Write(_folder, made);
        IEquipmentCatalog catalog = Load();

        EquipmentItem plain = catalog.WithoutModel(Get(catalog, id));

        Assert.Equal(HeldGrip.Hanging, plain.Grip);
        Assert.Equal(flameY, plain.FlamePoint!.Value.Y, 0.01f);
        Assert.True(WeaponMeshCatalog.TryGetFlamePoint(id, out Vector3 point));
        Assert.Equal((point * HeldItemScale.Resolve(id)) + plain.PartsOffset, plain.FlamePoint.Value);
        Assert.True(plain.Min.Y < plain.FlamePoint.Value.Y);
    }

    public static readonly TheoryData<string> Failures = ["not JSON", "too large", "other schema", "no model"];

    [Theory]
    [MemberData(nameof(Failures))]
    public void ABrokenItemStandsAsItsPartModelAndIsLoggedOnce(string failure)
    {
        JsonObject made = MadeUpManifest.For(Cuirass);
        made["tier"] = "Rare";
        switch (failure)
        {
            case "not JSON":
                MadeUpManifest.WriteText(_folder, Cuirass, "{");
                break;
            case "too large":
                made["icon"]!["omit"] = new JsonArray(new string('x', 20_000));
                MadeUpManifest.Write(_folder, made);
                break;
            case "other schema":
                made["schema"] = "dream.equipment/2";
                MadeUpManifest.Write(_folder, made);
                break;
            default:
                MadeUpManifest.Write(_folder, made, model: false);
                break;
        }

        JsonObject good = MadeUpManifest.For(Kite);
        good["tier"] = "Uncommon";
        MadeUpManifest.Write(_folder, good);

        IEquipmentCatalog catalog = Load();

        Assert.Equal(EquipmentForm.Parts, Get(catalog, Cuirass).Form);
        Assert.Equal(EquipmentForm.Model, Get(catalog, Kite).Form);
        Assert.StartsWith($"equipment:{Cuirass}: ", Assert.Single(_log), StringComparison.Ordinal);
    }

    [Fact]
    public void ABrokenManifestOfAnAddedItemLeavesTheIdUnknown()
    {
        MadeUpManifest.WriteText(_folder, NewHelm, "{");

        IEquipmentCatalog catalog = Load();

        Assert.False(catalog.TryGet(NewHelm, out _));
        Assert.Equal("generic.head", catalog.Resolve(EquipmentSlot.Head, NewHelm).VisualId);
        Assert.Contains(NewHelm, Assert.Single(_log), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("worn.head.lone.glb")]
    [InlineData("worn.head.lone.drop.glb")]
    [InlineData("notes.txt")]
    public void AFileWithoutItsManifestIsLoggedOnce(string name)
    {
        JsonObject made = MadeUpManifest.For(Kite);
        made["tier"] = "Uncommon";
        MadeUpManifest.Write(_folder, made);
        File.WriteAllText(Path.Combine(_folder, Kite + ".drop.glb"), "a drop");
        File.WriteAllText(Path.Combine(_folder, name), "stray");

        Load();

        Assert.Contains(name, Assert.Single(_log), StringComparison.Ordinal);
    }

    [Fact]
    public void NoMoreThan512ManifestsAreRead()
    {
        for (int i = 0; i < 512; i++)
        {
            MadeUpManifest.WriteText(_folder, $"held.gear.a{i:000}", "{", model: false);
        }

        MadeUpManifest.Write(_folder, MadeUpManifest.For(NewHelm));

        IEquipmentCatalog catalog = Load();

        Assert.False(catalog.TryGet(NewHelm, out _));
        Assert.Equal(513, _log.Count);
    }

    [Fact]
    public void TenThousandLookupsAllocateNothing()
    {
        IEquipmentCatalog catalog = Create();
        Look(catalog);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            Look(catalog);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static void Look(IEquipmentCatalog catalog)
    {
        catalog.TryGet(Sword, out _);
        catalog.WithoutModel(catalog.Resolve(EquipmentSlot.Body, Cuirass));
        catalog.Resolve(EquipmentSlot.Head, "no.such.item");
    }

    private void WriteModels()
    {
        foreach (string id in new[] { Sword, Cuirass, Kite, Torch, Lantern, NewHelm, NewShield })
        {
            JsonObject made = MadeUpManifest.For(id);
            made["tier"] = EquipmentTintCatalog.TierOf(id).ToString();
            if (id == Cuirass)
            {
                made["set"] = "plate";
                made["hides"] = new JsonArray("chest");
            }

            if (id is Torch or Lantern)
            {
                made["held"]!["kind"] = "light";
                made["held"]!["grip"] = id == Lantern ? "Hanging" : "Hand";
                made["held"]!["flame"] = MadeUpManifest.Point(0f, id == Lantern ? -0.31f : 0.617f, 0f);
            }

            MadeUpManifest.Write(_folder, made);
        }
    }

    private IEquipmentCatalog Load() => EquipmentCatalog.Load(_folder, _log.Add);

    private static EquipmentItem Get(IEquipmentCatalog catalog, string id)
    {
        Assert.True(catalog.TryGet(id, out EquipmentItem? item), id);
        return item;
    }

    private static void Collect(JsonElement element, List<string> ids)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                Collect(child, ids);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name == "visualId" && property.Value.GetString() is string id)
                {
                    ids.Add(id);
                }

                Collect(property.Value, ids);
            }
        }
    }
}
