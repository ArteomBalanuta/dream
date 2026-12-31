using Dream.Client.Presentation;
using Dream.Rendering.Core;
using Dream.Rendering.Effects;
using Dream.Rendering.Sky;
using Dream.Simulation.Players;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// One billboard of every kind of atlas frame in use, over a grey ground, in the game's view at noon.
[Collection(Dream.Tests.RenderThreadAffinityCollection.Name)]
public sealed class RestEffectsTests
{
    private const float HalfSize = 1.4f;

    private static readonly Vector3 Grey = new(.35f);

    [AcceptanceFact("R195")]
    public void EffectsLookAsToday() => RestStage.Run(stage =>
    {
        Render render = stage.Render;
        using var effects = new FxRenderer();
        var camera = new Camera(Vector3.Zero);
        IsometricView.ResolveInto(Vector3.Zero, camera);
        render.FogOrigin = Vector3.Zero;
        render.SetFrameLighting(SkyModel.Evaluate(.5f).Lighting);
        Matrix4 view = camera.GetViewMatrix();
        var basis = FxViewBasis.FromView(in view);
        FxInstance[] instances = Instances(basis);

        byte[] picture = stage.Picture(Grey, () =>
        {
            render.UploadFrameLighting(camera);
            effects.Draw(instances, instances.Length, in basis, view * render.ProjectionMatrix);
        });

        byte[] means = RestTiles.Means(picture, RestStage.Width, RestStage.Height);
        RestTiles.Check("R195", nameof(RestEffectsValues), RestEffectsValues.Recorded, [("noon", means)]);
    });

    // Four across and three down the screen. Every second one hides what is behind it, the others only add light; the
    // dark blob has to be one that hides, or it would not show at all.
    private static FxInstance[] Instances(FxViewBasis basis)
    {
        FxFrame[] frames =
        [
            FxFrame.Spark0, FxFrame.Ember0, FxFrame.Dust0, FxFrame.Ash0,
            FxFrame.Halo, FxFrame.HaloCore, FxFrame.Blob, FxFrame.Flame0,
            FxFrame.Arc, FxFrame.Bolt0, FxFrame.Ring, FxFrame.Trail,
        ];
        Vector3 across = basis.Right;
        Vector3 away = Vector3.Normalize(new Vector3(basis.Up.X, 0f, basis.Up.Z));
        var instances = new FxInstance[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            FxFrame frame = frames[i];
            bool flat = frame is FxFrame.Arc or FxFrame.Ring;
            bool stretched = frame is FxFrame.Bolt0 or FxFrame.Trail;
            instances[i] = new FxInstance
            {
                Position = (across * (((i % 4) - 1.5f) * 3.5f)) + (away * ((1 - (i / 4)) * 3.5f)),
                HalfSize = HalfSize,
                Color = i % 2 == 0 ? FxInstance.PackColor(.8f, .45f, .15f, .8f) : FxInstance.PackColor(.2f, .4f, .8f, 0f),
                Rotation = stretched ? .5f : 0f,
                Frame = (float)frame,
                Stretch = flat ? FxInstance.GroundAligned : stretched ? 2f : 0f,
            };
        }

        return instances;
    }
}
