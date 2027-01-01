using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Sky;
using Dream.Rendering.Ui.Gl;
using Dream.Simulation.Players;
using Dream.Tests.Support;
using Dream.Tests.Support.Figure;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Rendering.Outfit;

// Pictures of the local player with cuirass and sword from the game's own renderer, target and post chain, in the
// game's isometric camera at both distances ("-close" at the nearest). DREAM_NEW_FIGURE chooses the figure, so two runs give the old and the new one by the
// same path. Each picture is saved whole and as an enlarged cut around the figure.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigurePicturesGlTests
{
    private const int Width = FigureViews.Width;
    private const int Height = FigureViews.Height;
    private const int Cut = 220;
    private const int Enlarged = 4;

    [FigurePicturesFact]
    public void TheLocalPlayer_StandingAndWalking_FromFrontSideAndBack()
    {
        string folder = FigurePicturesFactAttribute.Folder!;
        string figure = FigureSwitch.UseNew ? "new" : "old";
        HiddenGlContext.Run(() =>
        {
            try
            {
                foreach (float distance in FigureViews.Distances)
                {
                    foreach ((string view, Vector3 facing, bool walking) in FigureViews.All())
                    {
                        Take(Path.Combine(folder, $"{figure}-{view}{FigureViews.Suffix(distance)}"), facing, walking, distance);
                    }
                }
            }
            finally
            {
                ModelAssets.DisposeAll();
            }
        });
    }

    private static void Take(string path, Vector3 facing, bool walking, float distance)
    {
        GameSettings settings = new(new Vector2i(Width, Height));
        using Render render = new(settings);
        using LocalPlayerRenderer player = new(render);
        using FigureViews.Target target = new();

        SkyState sky = FigureViews.Target.Noon;
        render.SetFrameLighting(in sky.Lighting);
        Camera camera = FigureViews.CameraAt(distance);

        player.SetFrameInputs(new LocalPlayerFrameInputs(
            new PlayerEquipmentVisuals(MainHand: "held.weapon.sword", Body: "worn.body.plate-cuirass"),
            IsAlive: true, HorizontalSpeed: walking ? FigureViews.WalkSpeed : 0f, Airborne: false, AttackSerial: 0, HitSerial: 0,
            TravelDirection: walking ? facing : Vector3.Zero));
        LocalPlayerPresentationState shown = new(FigureViews.Place, facing, walking);
        int frames = 0;
        void Step()
        {
            if (FigureSwitch.UseNew)
            {
                render.ActorMotion.Advance(
                    [FigureViews.Motion(new ActorKey(ActorKind.LocalPlayer, 0), facing, walking, frames)], FigureViews.Frame);
                render.Figures.BeginFrame();
            }

            target.BeginNoon();
            render.UploadFrameLighting(camera);
            player.Draw(shown, camera, FigureViews.Frame);
        }

        // Until every file of the figure is there, without moving on; then the frames of the pose.
        Assert.True(SpinWait.SpinUntil(() => render.ActorMotion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
        Step();
        for (int i = 0; ModelAssets.PendingCount > 0; i++)
        {
            Assert.True(i < 20_000, "the files still load");
            ModelAssets.PumpUploads(4);
            Thread.Sleep(1);
        }

        for (frames = 1; frames <= FigureViews.Frames; frames++)
        {
            ModelAssets.PumpUploads(4);
            Step();
        }

        byte[] picture = target.Shown();
        Assert.Equal(ErrorCode.NoError, GL.GetError());
        byte[] rows = FigureViews.TopDown(picture);

        // The corner is background; a figure is more than a few hundred pixels that are not.
        int drawn = Enumerable.Range(0, Width * Height).Count(i => !rows.AsSpan(i * 4, 3).SequenceEqual(rows.AsSpan(0, 3)));
        Assert.True(drawn > 500, $"{path}: {drawn} pixels drawn");
        UiFramebufferCapture.SavePng($"{path}.png", Width, Height, rows);

        Vector4 at = new Vector4(FigureViews.Place, 1f) * camera.GetViewMatrix() * render.ProjectionMatrix;
        int left = Math.Clamp((int)(((at.X / at.W) + 1f) * .5f * Width) - (Cut / 2), 0, Width - Cut);
        int top = Math.Clamp((int)((1f - (at.Y / at.W)) * .5f * Height) - (Cut / 2), 0, Height - Cut);
        int side = Cut * Enlarged;
        byte[] large = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int from = ((((top + (y / Enlarged)) * Width) + left + (x / Enlarged)) * 4);
                rows.AsSpan(from, 4).CopyTo(large.AsSpan(((y * side) + x) * 4));
            }
        }

        UiFramebufferCapture.SavePng($"{path}-enlarged.png", side, side, large);
    }
}
