using System.Diagnostics;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Simulation.Inventory;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// Stand-ins built on the thread pool before they are shown, and uploaded a few at a time.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class StandInPreloadGlTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static Func<ActorMesh> Quad() => static () => ActorGlRig.Mesh([(-1f, 0f)], []);

    // A mesh that cannot be loaded from a file is never asked for by these tests.
    private static Func<ActorMesh> NoFile(string path) => throw new InvalidOperationException(path);

    private static EquipmentItem Item(string name) => new()
    {
        Index = 0,
        VisualId = $"{name}-{Guid.NewGuid():N}",
        Slot = EquipmentSlot.MainHand,
        Form = EquipmentForm.Parts,
        PartsId = name,
        Tier = default,
        Tint = EquipmentTint.Neutral,
    };

    private static void Wait(Func<bool> done)
    {
        Stopwatch clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(clock.Elapsed < Patience, "still waiting");
            Thread.Sleep(1);
        }
    }

    private static void PumpAll(ActorAssetLoader loader) => Wait(() =>
    {
        loader.Pump(2);
        return loader.PendingStandIns == 0;
    });

    [GlFact]
    public void AfterThePreload_NoIdBuildsAStandIn() => ActorGlRig.Run(unused =>
    {
        try
        {
            int shapes = 0;
            ActorMeshes meshes = new(_ => { }, shape =>
            {
                Interlocked.Increment(ref shapes);
                return EquipmentShapeLibrary.Build(shape);
            });
            IEquipmentCatalog catalog = EquipmentCatalog.Shipped;
            using FigureRenderer renderer = new(catalog, new Dream.Tests.Support.Figure.StandInActorPoses(), _ => { }, meshes);

            renderer.Preload();
            Wait(() =>
            {
                ModelAssets.PumpUploads(2);
                return renderer.PendingStandIns == 0;
            });
            Interlocked.Exchange(ref shapes, 0);
            (int, int, int) loaded = ActorGlRig.LiveObjects();

            List<EquipmentItem> items = [.. catalog.Items];
            foreach (EquipmentSlot slot in PlayerEquipmentVisuals.KeyFields)
            {
                items.Add(catalog.Resolve(slot, "no.such.item"));
            }

            meshes.StandIn(null);
            foreach (EquipmentItem item in items)
            {
                // As an outfit asks: while its file is not there, an item is drawn as its form without one.
                EquipmentItem form = ActorOutfit.DrawnForm(catalog, meshes, item, out IActorMesh? model, out _);
                if (model is null)
                {
                    meshes.StandIn(form);
                }
            }

            Assert.Equal(0, Volatile.Read(ref shapes));
            Assert.Equal(loaded, ActorGlRig.LiveObjects());
        }
        finally
        {
            ModelAssets.DisposeAll();
        }
    });

    [GlFact]
    public void AStandInAskedForTooEarly_IsBuiltAtOnce() => ActorGlRig.Run(unused =>
    {
        using ManualResetEventSlim release = new();
        using ManualResetEventSlim late = new();
        int renderThread = Environment.CurrentManagedThreadId;
        int uploads = 0;
        Func<ActorMesh> Upload() => () =>
        {
            uploads++;
            return Quad()();
        };
        using ActorAssetLoader loader = new(
            NoFile,
            _ =>
            {
                if (Environment.CurrentManagedThreadId != renderThread)
                {
                    release.Wait(Patience);
                    late.Set();
                }

                return Upload();
            },
            _ => { });
        EquipmentItem axe = Item("held.weapon.axe");
        int models = ModelAssets.PendingCount;

        loader.PreloadStandIns([axe]);
        Assert.Equal(1, loader.PendingStandIns);
        Assert.Equal(0, loader.PendingCount);
        Assert.Equal(models, ModelAssets.PendingCount);

        ActorMesh mesh = loader.StandIn(axe);

        Assert.Equal(0, loader.PendingStandIns);
        release.Set();
        Assert.True(late.Wait(Patience));
        Thread.Sleep(20);
        loader.Pump(2);
        Assert.Equal(1, uploads);
        Assert.Same(mesh, loader.StandIn(axe));
    });

    [GlFact]
    public void ASecondPreload_BuildsNothing() => ActorGlRig.Run(unused =>
    {
        int builds = 0;
        using ActorAssetLoader loader = new(
            NoFile,
            _ =>
            {
                Interlocked.Increment(ref builds);
                return Quad();
            },
            _ => { });
        EquipmentItem?[] items = [null, Item("held.weapon.axe"), Item("held.weapon.bow")];

        loader.PreloadStandIns(items);
        loader.PreloadStandIns(items);
        Assert.Equal(3, loader.PendingStandIns);
        PumpAll(loader);
        loader.PreloadStandIns(items);

        Assert.Equal(0, loader.PendingStandIns);
        foreach (EquipmentItem? item in items)
        {
            loader.StandIn(item);
        }

        Assert.Equal(3, Volatile.Read(ref builds));
    });

    [GlFact]
    public void APump_UploadsNoMoreStandInsThanItsBudget() => ActorGlRig.Run(unused =>
    {
        int built = 0;
        int uploads = 0;
        using ActorAssetLoader loader = new(
            NoFile,
            _ =>
            {
                Interlocked.Increment(ref built);
                return () =>
                {
                    uploads++;
                    return Quad()();
                };
            },
            _ => { });

        loader.PreloadStandIns([.. Enumerable.Range(0, 5).Select(_ => Item("held.weapon.axe"))]);
        Wait(() => Volatile.Read(ref built) == 5);
        Thread.Sleep(20);

        Assert.Equal(2, loader.Pump(2));
        Assert.Equal(2, uploads);
        Assert.Equal(3, loader.PendingStandIns);
        PumpAll(loader);
        Assert.Equal(5, uploads);
    });

    [GlTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosingDuringTheBuild_LeavesNothing(bool builtBeforeTheClose) => ActorGlRig.Run(unused =>
    {
        using ManualResetEventSlim release = new();
        using CountdownEvent started = new(2);
        using CountdownEvent ended = new(2);
        int uploads = 0;
        List<string> log = [];
        ActorAssetLoader loader = new(
            NoFile,
            item =>
            {
                started.Signal();
                release.Wait(Patience);
                ended.Signal();
                if (item is not null)
                {
                    throw new InvalidOperationException("no shape");
                }

                return () =>
                {
                    uploads++;
                    return Quad()();
                };
            },
            log.Add);
        (int, int, int) before = ActorGlRig.LiveObjects();
        loader.PreloadStandIns([null, Item("held.weapon.axe")]);
        Assert.True(started.Wait(Patience));
        if (builtBeforeTheClose)
        {
            release.Set();
            Assert.True(ended.Wait(Patience));
            Thread.Sleep(20);
        }

        loader.Dispose();
        release.Set();
        Assert.True(ended.Wait(Patience));
        Thread.Sleep(20);
        loader.Pump(2);

        Assert.Equal(0, loader.PendingStandIns);
        Assert.Equal(0, uploads);
        Assert.Empty(log);
        Assert.Equal(before, ActorGlRig.LiveObjects());
    });

    [GlTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStandInThatFailsInThePreload_IsTheMannequin_LoggedOnce(bool atTheUpload) => ActorGlRig.Run(unused =>
    {
        List<string> log = [];
        Func<EquipmentItem?, Func<ActorMesh>> failing = item =>
        {
            if (item is null)
            {
                return Quad();
            }

            return atTheUpload
                ? () => throw new InvalidOperationException("no shape")
                : throw new InvalidOperationException("no shape");
        };
        EquipmentItem item = Item("held.weapon.axe");
        using ActorAssetLoader loader = new(NoFile, failing, log.Add);

        loader.PreloadStandIns([item]);
        PumpAll(loader);

        Assert.Equal([$"equipment:{item.VisualId}: no shape"], log);
        Assert.Same(loader.StandIn(null), loader.StandIn(item));
        Assert.Single(log);
    });

    [GlFact]
    public void APartModelThatThrows_GivesTheBox_LoggedOnce() => ActorGlRig.Run(unused =>
    {
        List<string> log = [];
        EquipmentItem preloaded = Item("held.weapon.axe");
        EquipmentItem asked = Item("held.weapon.bow");
        for (int scene = 0; scene < 2; scene++)
        {
            using ActorMeshes meshes = new(log.Add, _ => throw new InvalidOperationException("no part"));
            meshes.PreloadStandIns([preloaded]);
            // The line is written at the upload, on the render thread, not by the build.
            Assert.Equal(scene * 2, log.Count);
            Wait(() =>
            {
                ModelAssets.PumpUploads(2);
                return meshes.PendingStandIns == 0;
            });

            foreach (EquipmentItem item in new[] { preloaded, asked })
            {
                IActorMesh box = meshes.StandIn(item);
                Assert.NotSame(meshes.StandIn(null), box);
                Assert.Equal(0.8f, box.Max.Y - box.Min.Y, 3);
            }
        }

        Assert.Equal(
            [$"equipment:{preloaded.VisualId}: part model: no part", $"equipment:{asked.VisualId}: part model: no part"],
            log);
    });
}
