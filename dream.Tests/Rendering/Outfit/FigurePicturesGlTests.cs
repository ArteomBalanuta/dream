using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Post;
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
// game's isometric camera. DREAM_NEW_FIGURE chooses the figure, so two runs give the old and the new one by the
// same path. Each picture is saved whole and as an enlarged cut around the figure.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigurePicturesGlTests
{
    private const int Width = 1440;
    private const int Height = 1024;
    private const int Cut = 220;
    private const int Enlarged = 4;
    private const float Frame = 1f / 60f;
    private const float WalkSpeed = .64f;
    private static readonly Vector3 Place = new(5f, 1.5f, 5f);

    [FigurePicturesFact]
    public void TheLocalPlayer_StandingAndWalking_FromFrontSideAndBack()
    {
        string folder = FigurePicturesFactAttribute.Folder!;
        string figure = FigureSwitch.UseNew ? "new" : "old";
        HiddenGlContext.Run(() =>
        {
            try
            {
                Vector3 toCamera = IsometricView.FocusToCamera;
                Vector3 front = new Vector3(toCamera.X, 0f, toCamera.Z).Normalized();
                (string Name, Vector3 Facing)[] views =
                    [("front", front), ("side", new Vector3(front.Z, 0f, -front.X)), ("back", -front)];
                foreach ((string name, Vector3 facing) in views)
                {
                    foreach (bool walking in (bool[])[false, true])
                    {
                        Take(Path.Combine(folder, $"{figure}-{(walking ? "walking" : "standing")}-{name}"), facing, walking);
                    }
                }
            }
            finally
            {
                ModelAssets.DisposeAll();
            }
        });
    }

    private static void Take(string path, Vector3 facing, bool walking)
    {
        GameSettings settings = new(new Vector2i(Width, Height));
        using Render render = new(settings);
        using LocalPlayerRenderer player = new(render);
        using SceneTarget scene = new(Width, Height, 4);
        using PostChain post = new(
            PostSettings.ResolveBloomStrengthFromEnvironment(),
            PostSettings.ResolveShadowNeutraliseStrengthFromEnvironment());
        int colour = GL.GenTexture(), output = GL.GenFramebuffer();
        GL.BindTexture(TextureTarget.Texture2D, colour);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, Width, Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, output);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, colour, 0);

        SkyState sky = SkyModel.Evaluate(.5f);
        render.SetFrameLighting(in sky.Lighting);
        Camera camera = new(Vector3.Zero);
        IsometricView.ResolveInto(Place, camera);

        player.SetFrameInputs(new LocalPlayerFrameInputs(
            new PlayerEquipmentVisuals(MainHand: "held.weapon.sword", Body: "worn.body.plate-cuirass"),
            IsAlive: true, HorizontalSpeed: walking ? WalkSpeed : 0f, Airborne: false, AttackSerial: 0, HitSerial: 0,
            TravelDirection: walking ? facing : Vector3.Zero));
        LocalPlayerPresentationState shown = new(Place, facing, walking);
        int frames = 0;
        void Step()
        {
            if (FigureSwitch.UseNew)
            {
                // The walk ends where the picture is taken.
                float behind = walking ? (75 - Math.Min(frames, 75)) * WalkSpeed * Frame : 0f;
                render.ActorMotion.Advance(
                    [new ActorMotionInputs(new ActorKey(ActorKind.LocalPlayer, 0), "pictures", Place - (facing * behind),
                        facing, walking ? facing * WalkSpeed : Vector3.Zero, MoveIntent: walking, Grounded: true,
                        IsAlive: true, Discontinuity: false)],
                    Frame);
                render.Figures.BeginFrame();
            }

            scene.BindForScene();
            GL.ClearColor(sky.HorizonColor.X * .25f, sky.HorizonColor.Y * .25f, sky.HorizonColor.Z * .25f, 1f);
            GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            GL.Disable(EnableCap.Blend);
            GL.Enable(EnableCap.DepthTest);
            render.UploadFrameLighting(camera);
            player.Draw(shown, camera, Frame);
        }

        // Until every file of the figure is there, without moving on; then a second and a quarter of the pose.
        Assert.True(SpinWait.SpinUntil(() => render.ActorMotion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
        Step();
        for (int i = 0; ModelAssets.PendingCount > 0; i++)
        {
            Assert.True(i < 20_000, "the files still load");
            ModelAssets.PumpUploads(4);
            Thread.Sleep(1);
        }

        for (frames = 1; frames <= 75; frames++)
        {
            ModelAssets.PumpUploads(4);
            Step();
        }

        scene.Resolve();
        post.Run(scene.ResolvedTexture, Width, Height, output);
        byte[] picture = new byte[Width * Height * 4];
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, output);
        GL.ReadPixels(0, 0, Width, Height, PixelFormat.Rgba, PixelType.UnsignedByte, picture);
        Assert.Equal(ErrorCode.NoError, GL.GetError());
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(output);
        GL.DeleteTexture(colour);

        byte[] rows = new byte[picture.Length];
        for (int y = 0; y < Height; y++)
        {
            Array.Copy(picture, (Height - 1 - y) * Width * 4, rows, y * Width * 4, Width * 4);
        }

        for (int i = 3; i < rows.Length; i += 4)
        {
            rows[i] = 255;
        }

        // The corner is background; a figure is more than a few hundred pixels that are not.
        int drawn = Enumerable.Range(0, Width * Height).Count(i => !rows.AsSpan(i * 4, 3).SequenceEqual(rows.AsSpan(0, 3)));
        Assert.True(drawn > 500, $"{path}: {drawn} pixels drawn");
        UiFramebufferCapture.SavePng($"{path}.png", Width, Height, rows);

        Vector4 at = new Vector4(Place, 1f) * camera.GetViewMatrix() * render.ProjectionMatrix;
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
