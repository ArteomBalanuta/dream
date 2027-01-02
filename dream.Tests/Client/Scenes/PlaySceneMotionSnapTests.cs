using Dream.Rendering.Contracts;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Client.Scenes;

// A local body drawn more than 3 units from where it was is not blended from there, whichever way it went.
public sealed class PlaySceneMotionSnapTests(PlaySceneMotionSnapTests.SharedScene shared)
    : IClassFixture<PlaySceneMotionSnapTests.SharedScene>
{
    public sealed class SharedScene : IAsyncLifetime
    {
        internal PlaySceneMotionInputsTests.Fixture Scene { get; private set; } = null!;

        public async Task InitializeAsync() => Scene = await PlaySceneMotionInputsTests.Fixture.StartAsync();

        public async Task DisposeAsync() => await Scene.DisposeAsync();
    }

    [Theory]
    [InlineData(2.5f, 2f, 0f, true)]
    [InlineData(0f, 3.5f, 0f, true)]
    [InlineData(0f, -3.5f, 0f, true)]
    [InlineData(0f, 2f, -2.5f, true)]
    [InlineData(2f, 2f, 0f, false)]
    [InlineData(0f, -2.9f, 0f, false)]
    [InlineData(2.9f, 0f, 0f, false)]
    public void AStepOfMoreThanThreeUnits_HeightIncluded_IsADiscontinuity(float x, float y, float z, bool snap)
    {
        shared.Scene.Collect([]);

        shared.Scene.MoveDrawnBody(new Vector3(x, y, z));
        ActorMotionInputs moved = shared.Scene.Collect([])[0];
        ActorMotionInputs next = shared.Scene.Collect([])[0];

        Assert.Equal((snap, false), (moved.Discontinuity, next.Discontinuity));
    }
}
