using System.Reflection;
using OpenTK.Mathematics;
using Xunit;
using Dream.Rendering.Actors;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Tests.Integration;
using Dream.Tests.Utilities;

namespace Dream.Tests.Rendering.Contracts;

// The new figure's renderer before it draws: it answers safely, and Render owns it.
public class FigureShellTests
{
    private static readonly ActorKey Actor = new(ActorKind.RemotePlayer, 7);

    [Fact]
    public void NothingIsDrawnAndNothingIsKnownAboutAnActor()
    {
        List<string> log = [];
        using FigureRenderer renderer = new(EquipmentCatalog.Shipped, new ActorMotionSystem(), log.Add);
        List<Vector3> corners = [Vector3.UnitX];

        renderer.BeginFrame();
        Assert.False(Draw(renderer));
        Assert.Equal(0, renderer.LastDrawCalls);

        PlayerEquipmentVisuals shown = default;
        Assert.False(renderer.TryGetFlamePoint(Actor, "session", in shown, out Vector3 point));
        Assert.Equal(Vector3.Zero, point);
        Assert.False(renderer.TryAppendBounds(Actor, corners, out Matrix4 modelMatrix));
        Assert.Equal(Matrix4.Identity, modelMatrix);
        Assert.Equal([Vector3.UnitX], corners);
        Assert.False(renderer.TryGetAnimation(Actor, out ActorAnimationReport report));
        Assert.Equal(default, report);
        Assert.Empty(log);
    }

    [Fact]
    public void AFrameAllocatesNothing()
    {
        using FigureRenderer renderer = new(EquipmentCatalog.Shipped, new ActorMotionSystem(), _ => { });
        List<Vector3> corners = new(16);
        Frame(renderer, corners);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Frame(renderer, corners);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ItCanBeDisposedTwice()
    {
        FigureRenderer renderer = new(EquipmentCatalog.Shipped, new ActorMotionSystem(), _ => { });

        renderer.Dispose();
        renderer.Dispose();
    }

    [Fact]
    public void RenderHandsOutTheMotionSystemAndTheDrawFacts()
    {
        Assert.Equal(typeof(ActorMotionSystem), typeof(Render).GetProperty("ActorMotion")?.PropertyType);
        Assert.Equal(typeof(IActorDrawFacts), typeof(Render).GetProperty("ActorFacts")?.PropertyType);
        Assert.Equal(
            typeof(FigureRenderer),
            typeof(Render).GetField("_figureRenderer", BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType);
    }

    // Render needs a GL context, so the place of the step is read from the source.
    [Fact]
    public void RenderDisposesTheRendererAfterThePlayersAndBeforeTheShaders()
    {
        string source = PartialClassSource.Read(Path.Combine(RepoRoot.Find(), "dream", "Rendering", "Core", "Render.cs"));

        int players = source.IndexOf("RunDisposeStep(_remotePlayerRenderer.Dispose", StringComparison.Ordinal);
        int figure = source.IndexOf("RunDisposeStep(_figureRenderer.Dispose", StringComparison.Ordinal);
        int shaders = source.IndexOf("RunDisposeStep(_shaders.DisposeAll", StringComparison.Ordinal);

        Assert.True(players >= 0 && players < figure && figure < shaders, $"players {players}, figure {figure}, shaders {shaders}");
    }

    private static bool Draw(FigureRenderer renderer)
    {
        FigureRequest request = new(Actor, "session", HumanFigure.PlayerModelPath, default, 7, false, Vector3.Zero, Vector3.Zero);
        Matrix4 view = Matrix4.Identity;

        // The shell draws nothing, so it needs no shader and no GL context.
        return renderer.Draw(null!, in view, in view, Vector3.Zero, in request);
    }

    private static void Frame(FigureRenderer renderer, List<Vector3> corners)
    {
        renderer.BeginFrame();
        Draw(renderer);
        PlayerEquipmentVisuals shown = default;
        renderer.TryGetFlamePoint(Actor, null, in shown, out _);
        renderer.TryAppendBounds(Actor, corners, out _);
        renderer.TryGetAnimation(Actor, out _);
        renderer.ClearCasters();
        renderer.Forget(Actor);
    }
}
