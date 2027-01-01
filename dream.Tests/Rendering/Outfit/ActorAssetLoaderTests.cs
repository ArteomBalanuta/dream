using System.Diagnostics;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// Loading, failure and stand-ins. A file is logged once per process, so every test uses names of its own.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class ActorAssetLoaderTests
{
    private static Func<ActorMesh> Quad() => static () => ActorGlRig.Mesh([(-1f, 0f)], []);

    private static Func<EquipmentItem?, Func<ActorMesh>> NoStandIn => static _ => throw new InvalidOperationException("no stand-in here");

    private static EquipmentItem Item(string id) => new()
    {
        Index = 0,
        VisualId = id,
        Slot = EquipmentSlot.MainHand,
        Form = EquipmentForm.Parts,
        PartsId = id,
        Tier = default,
        Tint = EquipmentTint.Neutral,
    };

    private static string Unique(string folder, string name) =>
        Path.Combine("animations", folder, $"{name}-{Guid.NewGuid():N}.glb");

    private static AsyncResourceState PumpUntilDone(ActorAssetLoader loader, string path, out ActorMesh? mesh)
    {
        Stopwatch clock = Stopwatch.StartNew();
        AsyncResourceState state;
        while ((state = loader.Request(path, out mesh)) == AsyncResourceState.Pending)
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "still pending");
            loader.Pump(2);
            Thread.Sleep(1);
        }

        return state;
    }

    [GlFact]
    public void A_File_Is_Pending_Then_Ready_And_Decoded_Once() => ActorGlRig.Run(unused =>
    {
        int decodes = 0;
        List<string> log = [];
        using ActorAssetLoader loader = new(
            path =>
            {
                Interlocked.Increment(ref decodes);
                return Quad();
            },
            NoStandIn,
            log.Add);
        string path = Unique("equipment", "held.weapon.sword");

        Assert.Equal(AsyncResourceState.Pending, loader.Request(path, out ActorMesh? early));
        Assert.Null(early);
        Assert.Equal(AsyncResourceState.Ready, PumpUntilDone(loader, path, out ActorMesh? mesh));

        Assert.NotNull(mesh);
        Assert.Equal(AsyncResourceState.Ready, loader.Request(path, out ActorMesh? again));
        Assert.Same(mesh, again);
        Assert.Equal(1, decodes);
        Assert.Equal(0, loader.PendingCount);
        Assert.Empty(log);
    });

    [GlFact]
    public void A_Known_File_Is_Asked_For_Without_Allocating() => ActorGlRig.Run(unused =>
    {
        using ActorAssetLoader loader = new(
            path => path.Contains("broken", StringComparison.Ordinal) ? throw new InvalidDataException("cut short") : Quad(),
            NoStandIn,
            _ => { });
        string good = Unique("equipment", "good");
        string broken = Unique("equipment", "broken");
        PumpUntilDone(loader, good, out _);
        PumpUntilDone(loader, broken, out _);
        loader.Request(good, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            loader.Request(good, out _);
            loader.Request(broken, out _);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    });

    [GlTheory]
    [InlineData("equipment", "equipment")]
    [InlineData("players", "figure")]
    [InlineData("npcs", "figure")]
    public void A_Broken_File_Fails_And_Is_Logged_Once_Per_Process(string folder, string prefix) => ActorGlRig.Run(unused =>
    {
        List<string> log = [];
        int decodes = 0;
        Func<string, Func<ActorMesh>> broken = _ =>
        {
            Interlocked.Increment(ref decodes);
            throw new InvalidDataException("Index: outside the vertices");
        };
        string path = Unique(folder, "broken");
        string name = Path.GetFileNameWithoutExtension(path);

        using (ActorAssetLoader first = new(broken, NoStandIn, log.Add))
        {
            Assert.Equal(AsyncResourceState.Failed, PumpUntilDone(first, path, out ActorMesh? mesh));
            Assert.Null(mesh);
            Assert.Equal(AsyncResourceState.Failed, first.Request(path, out _));
        }

        // A new scene tries the file again and says nothing.
        using (ActorAssetLoader second = new(broken, NoStandIn, log.Add))
        {
            Assert.Equal(AsyncResourceState.Failed, PumpUntilDone(second, path, out _));
        }

        Assert.Equal(2, decodes);
        Assert.Equal([$"{prefix}:{name}: Index: outside the vertices"], log);
    });

    [GlFact]
    public void A_Failed_Upload_Fails_The_File_And_Is_Logged_Once() => ActorGlRig.Run(unused =>
    {
        List<string> log = [];
        using ActorAssetLoader loader = new(
            _ => () => ActorGlRig.Mesh([(-1f, 0f)], [], brokenGlow: true),
            NoStandIn,
            log.Add);
        string path = Unique("equipment", "glow");

        Assert.Equal(AsyncResourceState.Failed, PumpUntilDone(loader, path, out ActorMesh? mesh));
        loader.Pump(2);

        Assert.Null(mesh);
        Assert.StartsWith($"equipment:{Path.GetFileNameWithoutExtension(path)}: ", Assert.Single(log));
    });

    [Fact]
    public void A_Request_Never_Throws()
    {
        ActorAssetLoader loader = new(_ => Quad(), NoStandIn, _ => { });
        Assert.Equal(AsyncResourceState.Failed, loader.Request("", out ActorMesh? none));
        Assert.Null(none);
        Assert.Equal(AsyncResourceState.Failed, loader.Request(null!, out _));

        loader.Dispose();

        Assert.Equal(AsyncResourceState.Disposed, loader.Request("late.glb", out _));
    }

    [Fact]
    public void The_Loader_Is_Counted_With_The_Models_Until_It_Is_Disposed()
    {
        using ManualResetEventSlim release = new();
        int models = ModelAssets.PendingCount;
        ActorAssetLoader loader = new(
            _ =>
            {
                release.Wait(TimeSpan.FromSeconds(30));
                return Quad();
            },
            NoStandIn,
            _ => { });
        try
        {
            loader.Request(Unique("equipment", "slow"), out _);

            Assert.Equal(1, loader.PendingCount);
            Assert.Equal(models + 1, ModelAssets.PendingCount);
        }
        finally
        {
            release.Set();
            loader.Dispose();
            loader.Dispose();
        }

        Assert.Equal(models, ModelAssets.PendingCount);
    }

    [GlFact]
    public void A_Result_That_Comes_After_The_Scene_Is_Dropped() => ActorGlRig.Run(unused =>
    {
        using ManualResetEventSlim release = new();
        using ManualResetEventSlim decoded = new();
        int uploads = 0;
        List<string> log = [];
        ActorAssetLoader loader = new(
            path =>
            {
                release.Wait(TimeSpan.FromSeconds(30));
                decoded.Set();
                if (path.Contains("broken", StringComparison.Ordinal))
                {
                    throw new InvalidDataException("cut short");
                }

                return () =>
                {
                    uploads++;
                    return Quad()();
                };
            },
            NoStandIn,
            log.Add);
        (int, int, int) before = ActorGlRig.LiveObjects();
        loader.Request(Unique("equipment", "late"), out _);
        loader.Request(Unique("equipment", "late-broken"), out _);

        loader.Dispose();
        release.Set();
        Assert.True(decoded.Wait(TimeSpan.FromSeconds(30)));
        Thread.Sleep(20);
        loader.Pump(2);

        Assert.Equal(0, uploads);
        Assert.Empty(log);
        Assert.Equal(before, ActorGlRig.LiveObjects());
    });

    [GlFact]
    public void Dispose_Frees_Loaded_Meshes_And_Stand_Ins_Once() => ActorGlRig.Run(unused =>
    {
        (int, int, int) before = ActorGlRig.LiveObjects();
        ActorAssetLoader loader = new(_ => Quad(), _ => Quad(), _ => { });
        PumpUntilDone(loader, Unique("equipment", "a"), out _);
        loader.StandIn(null);
        loader.StandIn(Item("held.weapon.axe"));

        loader.Dispose();
        loader.Dispose();

        Assert.Equal(before, ActorGlRig.LiveObjects());
    });

    [GlFact]
    public void A_Stand_In_Is_Built_At_The_First_Call_Only() => ActorGlRig.Run(unused =>
    {
        List<EquipmentItem?> built = [];
        using ActorAssetLoader loader = new(
            path => Quad(),
            item =>
            {
                built.Add(item);
                return Quad();
            },
            _ => { });
        EquipmentItem axe = Item("held.weapon.axe");
        EquipmentItem bow = Item("held.weapon.bow");

        ActorMesh mannequin = loader.StandIn(null);
        ActorMesh first = loader.StandIn(axe);
        ActorMesh second = loader.StandIn(bow);

        Assert.Same(mannequin, loader.StandIn(null));
        Assert.Same(first, loader.StandIn(axe));
        Assert.Same(second, loader.StandIn(bow));
        Assert.NotSame(first, second);
        Assert.NotSame(first, mannequin);
        Assert.Equal([null, axe, bow], built);
    });

    [GlFact]
    public void A_Stand_In_That_Cannot_Be_Built_Is_The_Mannequin_And_Is_Logged_Once() => ActorGlRig.Run(unused =>
    {
        List<string> log = [];
        int attempts = 0;
        using ActorAssetLoader loader = new(
            path => Quad(),
            item =>
            {
                if (item is null)
                {
                    return Quad();
                }

                attempts++;
                throw new InvalidOperationException("no shape");
            },
            log.Add);
        EquipmentItem item = Item($"held.weapon.{Guid.NewGuid():N}");

        ActorMesh mesh = loader.StandIn(item);

        Assert.Same(loader.StandIn(null), mesh);
        Assert.Same(mesh, loader.StandIn(item));
        Assert.Equal(1, attempts);
        Assert.Equal([$"equipment:{item.VisualId}: no shape"], log);
    });
}
