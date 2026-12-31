using System.Reflection;
using Xunit;
using Dream.Rendering.Animation;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Equipment;
using Dream.Rendering.Outfit;
using Dream.Tests.Integration;
using Dream.Tests.Utilities;

namespace Dream.Tests.Rendering.Contracts;

// Render owns the new figure's renderer. What it draws is tested in Rendering/Outfit.
public class FigureShellTests
{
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
}
