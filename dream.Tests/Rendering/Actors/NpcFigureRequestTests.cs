using System.Text.RegularExpressions;
using OpenTK.Mathematics;
using Xunit;
using Dream.Client.Replication;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Outfit;
using Dream.Simulation.Combat;
using Dream.Simulation.Players;
using Dream.Simulation.World;
using Dream.Tests.Integration;
using Dream.Tests.Utilities;

namespace Dream.Tests.Rendering.Actors;

// A villager whose new model ships is handed to the figure renderer. HandOverFigures runs here with a
// recorder in that renderer's place, so it needs no GL context.
public class NpcFigureRequestTests
{
    private static readonly Vector3 Eye = new(0f, 2f, 0f);

    [Fact]
    public void AVillagerWithItsNewModel_IsHandedOver()
    {
        Villagers villagers = new();
        villagers.Renderer.HighlightActorId = 7;

        int handed = villagers.HandOver(Npc(7, NpcVisualCatalog.SmithKey, 5f), Npc(8, NpcVisualCatalog.WardenKey, 8f));

        Assert.Equal(2, handed);
        Assert.Equal(2, villagers.Renderer.DrawnCount);
        Assert.Equal(
            [
                Expected(7, NpcVisualCatalog.SmithKey, "npcs/human-smith.glb", ActorHighlight.Rim),
                Expected(8, NpcVisualCatalog.WardenKey, "npcs/human-warden.glb", Vector3.Zero)
            ],
            villagers.Figures.Requests);
        Assert.Empty(villagers.Figures.Forgotten);
    }

    [Theory]
    [InlineData("npc.unknown")]
    [InlineData(null)]
    public void AnUnknownKey_FollowsTheVendor(string? key)
    {
        Villagers villagers = new();

        villagers.HandOver(Npc(3, key, 5f));

        Assert.Equal([key], villagers.Asked);
        Assert.Equal([Expected(3, key, "npcs/human-vendor.glb", Vector3.Zero)], villagers.Figures.Requests);
    }

    [Fact]
    public void AVillagerWithoutItsNewModel_IsLeftToTheOldDraw()
    {
        Villagers villagers = new() { UsesNewFigure = _ => false };

        int handed = villagers.HandOver(Npc(7, NpcVisualCatalog.SmithKey, 5f));
        villagers.HandOver();

        Assert.Equal(0, handed);
        Assert.Equal(0, villagers.Renderer.DrawnCount);
        Assert.Empty(villagers.Figures.Requests);
        Assert.Empty(villagers.Figures.Forgotten);
    }

    [Fact]
    public void AVillagerBeyondTheDrawDistance_IsNotHandedOver()
    {
        Villagers villagers = new();

        int handed = villagers.HandOver(
            Npc(1, NpcVisualCatalog.SmithKey, NpcModelRenderer.DrawDistance),
            Npc(2, NpcVisualCatalog.SmithKey, NpcModelRenderer.DrawDistance + 1f));

        Assert.Equal(1, handed);
        Assert.Equal(new ActorKey(ActorKind.Villager, 1), Assert.Single(villagers.Figures.Requests).Actor);
    }

    [Fact]
    public void AVillagerTheFigureRendererDeclines_IsNotCountedAsDrawn()
    {
        Villagers villagers = new();
        villagers.Figures.Draws = false;

        int handed = villagers.HandOver(Npc(7, NpcVisualCatalog.SmithKey, 5f));

        Assert.Equal(1, handed);
        Assert.Equal(0, villagers.Renderer.DrawnCount);
        Assert.Single(villagers.Figures.Requests);
    }

    [Theory]
    [InlineData("left")]
    [InlineData("out of range")]
    [InlineData("file not used")]
    public void AVillagerThatIsGone_IsForgottenOnce(string how)
    {
        Villagers villagers = new();
        ClientNpc staying = Npc(1, NpcVisualCatalog.VendorKey, 4f);
        villagers.HandOver(staying, Npc(2, NpcVisualCatalog.SmithKey, 5f));

        if (how == "file not used")
        {
            villagers.UsesNewFigure = key => key != NpcVisualCatalog.SmithKey;
        }

        ClientNpc[] after = how switch
        {
            "left" => [staying],
            "out of range" => [staying, Npc(2, NpcVisualCatalog.SmithKey, NpcModelRenderer.DrawDistance + 1f)],
            _ => [staying, Npc(2, NpcVisualCatalog.SmithKey, 5f)]
        };
        villagers.HandOver(after);
        villagers.HandOver(after);

        Assert.Equal([new ActorKey(ActorKind.Villager, 2)], villagers.Figures.Forgotten);
    }

    [Fact]
    public void AWarmFrameOfVillagers_AllocatesNothing()
    {
        Villagers villagers = new();
        villagers.Renderer.HighlightActorId = 2;
        Camera camera = new(Eye);
        ClientNpcCache all = Cache(
            Npc(1, NpcVisualCatalog.VendorKey, 4f),
            Npc(2, NpcVisualCatalog.SmithKey, 5f),
            Npc(3, NpcVisualCatalog.WardenKey, 6f));
        ClientNpcCache one = Cache(Npc(1, NpcVisualCatalog.VendorKey, 4f));

        // Two frames, so that villagers leave and come back inside the measured action.
        void Frames()
        {
            villagers.Asked.Clear();
            villagers.Figures.Requests.Clear();
            villagers.Figures.Forgotten.Clear();
            villagers.Renderer.HandOverFigures(camera, all);
            villagers.Renderer.HandOverFigures(camera, one);
        }

        Frames();
        long bytes = AllocationAssert.AtMost(0, Frames);

        Assert.Equal(0, bytes);
        Assert.Equal(4, villagers.Figures.Requests.Count);
        Assert.Equal(2, villagers.Figures.Forgotten.Count);
    }

    // Draw needs GL, so where it hands over and what the old loop leaves out is read from the source.
    [Fact]
    public void Draw_HandsOverBeforeTheOldDraw_WhichLeavesThoseVillagersOut()
    {
        string source = Regex.Replace(
            File.ReadAllText(Path.Combine(RepoRoot.Find(), "dream", "Rendering", "Actors", "NpcModelRenderer.cs")),
            @"//[^\r\n]*", string.Empty);

        int handOver = source.IndexOf("HandOverFigures(camera, npcs);", StringComparison.Ordinal);
        Assert.True(handOver >= 0, "Draw hands no villager over.");
        Assert.True(handOver < source.IndexOf("_render.GetShader(", StringComparison.Ordinal));
        Assert.Matches(@"if \(_figureIds\.Contains\(npc\.ActorId\)\)\s*\{\s*continue;\s*\}", source);
    }

    private static FigureRequest Expected(int actorId, string? key, string model, Vector3 rim) => new(
        new ActorKey(ActorKind.Villager, actorId), key, model, default, 0, false, rim, Eye);

    private static ClientNpc Npc(int actorId, string? key, float distance) => new(
        actorId, "Mara", key, Eye + new Vector3(0f, 0f, -distance), -Vector3.UnitZ);

    private static ClientNpcCache Cache(params ClientNpc[] npcs)
    {
        ClientNpcCache cache = new();
        cache.ApplyActors(
        [
            .. npcs.Select(n => new ActorSnapshot(
                n.ActorId, CreatureKind.Npc, null, n.Position, n.Facing, 1, 1, true,
                DisplayName: n.DisplayName, VisualKey: n.VisualKey))
        ]);
        return cache;
    }

    private sealed class Villagers
    {
        public Villagers()
        {
            Renderer = new NpcModelRenderer(
                null!,
                key =>
                {
                    Asked.Add(key);
                    return UsesNewFigure(key);
                },
                Figures.HandOver,
                Figures.Forgotten.Add);
        }

        public Recorder Figures { get; } = new();

        public NpcModelRenderer Renderer { get; }

        public List<string?> Asked { get; } = new(32);

        public Func<string?, bool> UsesNewFigure { get; set; } = static _ => true;

        public int HandOver(params ClientNpc[] npcs) => Renderer.HandOverFigures(new Camera(Eye), Cache(npcs));
    }

    // Stands where the figure renderer is.
    private sealed class Recorder
    {
        public List<FigureRequest> Requests { get; } = new(32);

        public List<ActorKey> Forgotten { get; } = new(32);

        public bool Draws { get; set; } = true;

        public bool HandOver(Camera camera, in FigureRequest request)
        {
            Requests.Add(request);
            return Draws;
        }
    }
}
