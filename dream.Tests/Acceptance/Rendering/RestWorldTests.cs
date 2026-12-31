using Dream.Application;
using Dream.Client.Presentation;
using Dream.Client.World;
using Dream.Rendering.Core;
using Dream.Rendering.Sky;
using Dream.Simulation.Players;
using Dream.Simulation.Runtime;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// The start area in the game's view at noon and at midnight.
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class RestWorldTests
{
    private const int StartFloorSize = 30;

    private const float RenderDistance = 60f;

    // A flat ground for the props, so that only they are judged: a change of the terrain is R192's.
    private static readonly Vector3 Grey = new(.35f);

    private static readonly (string Name, float TimeOfDay)[] Times = [("noon", .5f), ("midnight", 0f)];

    [AcceptanceFact("R192")]
    public void TerrainLooksAsToday() => RestStage.Run(stage =>
    {
        using ClientWorldSession session = StartArea();
        var state = Capture(session);
        var measured = new List<(string, byte[])>();
        foreach ((string name, float time) in Times)
        {
            Light(stage.Render, session, time);
            int chunks = 0;
            byte[] picture = stage.Picture(
                Vector3.Zero, () => chunks = stage.Render.World.DrawWorld(state).VisibleStaticChunks);
            Assert.True(chunks > 0, "R192: no terrain was drawn in the start area");
            measured.Add((name, RestTiles.Means(picture, RestStage.Width, RestStage.Height)));
        }

        RestTiles.Check("R192", nameof(RestTerrainValues), RestTerrainValues.Recorded, measured);
    });

    [AcceptanceFact("R193")]
    public void PropsLookAsToday() => RestStage.Run(stage =>
    {
        using ClientWorldSession session = StartArea();
        var state = Capture(session);
        Render render = stage.Render;
        var measured = new List<(string, byte[])>();
        foreach ((string name, float time) in Times)
        {
            Light(render, session, time);
            byte[] picture = stage.Picture(Grey, () =>
            {
                render.UploadFrameLighting(state.Camera);
                render.Props.Update(state.VisibleWorld, render.PlacedLights);
                render.Props.Draw(state.Camera, session.LastViewTarget);
            });
            Assert.True(render.Props.LastDrawnCount > 0, "R193: no prop was drawn in the start area");
            measured.Add((name, RestTiles.Means(picture, RestStage.Width, RestStage.Height)));
        }

        RestTiles.Check("R193", nameof(RestPropsValues), RestPropsValues.Recorded, measured);
    });

    private static ClientWorldSession StartArea() => new(StartFloorSize, new Vector3(5f, 1.5f, 5f), new SceneEventHub());

    private static WorldSessionPresentationState Capture(ClientWorldSession session) =>
        session.CapturePresentationState(RenderDistance, cameraViewMode: CameraViewMode.Isometric);

    private static void Light(Render render, ClientWorldSession session, float timeOfDay)
    {
        render.FogOrigin = session.LastViewTarget;
        render.SetFrameLighting(SkyModel.Evaluate(timeOfDay).Lighting);
    }
}
