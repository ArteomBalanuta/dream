using Dream.Application;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Outfit;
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

// The brightness and blue of the steel in the six views of FigurePicturesGlTests, drawn as it draws them with
// the new figure. steel.txt holds, per view and for all six, the number of steel pixels, the 20th percentile,
// median and 95th percentile of luma and the median b* (CIE Lab, D65); <view>-steel.png shows the pixels
// counted. Nothing is asserted about how the steel looks.
[Collection(RenderThreadAffinityCollection.Name)]
public sealed class FigureEyeSteelGlTests
{
    private const int Width = 1440;
    private const int Height = 1024;
    private const float Frame = 1f / 60f;
    private const float WalkSpeed = .64f;
    private static readonly Vector3 Place = new(5f, 1.5f, 5f);

    [FigurePicturesFact]
    public void TheSteelOfTheSixViews_IsMeasured()
    {
        string folder = FigurePicturesFactAttribute.Folder!;
        Directory.CreateDirectory(folder);
        HiddenGlContext.Run(() =>
        {
            try
            {
                Vector3 toCamera = IsometricView.FocusToCamera;
                Vector3 front = new Vector3(toCamera.X, 0f, toCamera.Z).Normalized();
                (string Name, Vector3 Facing)[] views =
                    [("front", front), ("side", new Vector3(front.Z, 0f, -front.X)), ("back", -front)];
                List<string> lines = [];
                List<double> allLuma = [], allBlue = [];
                foreach ((string name, Vector3 facing) in views)
                {
                    foreach (bool walking in (bool[])[false, true])
                    {
                        string view = $"{(walking ? "walking" : "standing")}-{name}";
                        (List<double> luma, List<double> blue) = Take(Path.Combine(folder, view), facing, walking);
                        Assert.True(luma.Count > 0, $"{view}: no steel");
                        allLuma.AddRange(luma);
                        allBlue.AddRange(blue);
                        lines.Add(Line(view, luma, blue));
                    }
                }

                lines.Add(Line("all", allLuma, allBlue));
                File.WriteAllLines(Path.Combine(folder, "steel.txt"), lines);
            }
            finally
            {
                ModelAssets.DisposeAll();
            }
        });
    }

    private static (List<double> Luma, List<double> Blue) Take(string path, Vector3 facing, bool walking)
    {
        using Render render = new(new GameSettings(new Vector2i(Width, Height)));
        using SceneTarget scene = new(Width, Height, 4);
        using PostChain post = new(
            PostSettings.ResolveBloomStrengthFromEnvironment(),
            PostSettings.ResolveShadowNeutraliseStrengthFromEnvironment());
        using Shader mask = FigureEyeSteelMask.Load();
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

        ActorKey key = new(ActorKind.LocalPlayer, 0);
        FigureRequest request = FigureStage.Request(
            key, new PlayerEquipmentVisuals(MainHand: FigureStage.Sword, Body: FigureStage.Cuirass), identity: "pictures", owner: -1);
        Assert.True(SpinWait.SpinUntil(() => render.ActorMotion.PendingClips == 0, TimeSpan.FromSeconds(30)), "clips still load");
        for (int frame = 0; frame <= 75; frame++)
        {
            float behind = walking ? (75 - frame) * WalkSpeed * Frame : 0f;
            render.ActorMotion.Advance(
                [new ActorMotionInputs(key, "pictures", Place - (facing * behind), facing, walking ? facing * WalkSpeed : Vector3.Zero,
                    MoveIntent: walking, Grounded: true, IsAlive: true, Discontinuity: false)],
                Frame);
        }

        void Draw(Shader shader, Vector3 clear)
        {
            render.Figures.BeginFrame();
            scene.BindForScene();
            GL.ClearColor(clear.X, clear.Y, clear.Z, 1f);
            GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            GL.Disable(EnableCap.Blend);
            GL.Enable(EnableCap.DepthTest);
            render.UploadFrameLighting(camera);
            Assert.True(render.Figures.Draw(shader, camera.GetViewMatrix(), render.ProjectionMatrix, camera.Position, in request));
            scene.Resolve();
        }

        byte[] Read(int texture)
        {
            byte[] pixels = new byte[Width * Height * 4];
            GL.BindTexture(TextureTarget.Texture2D, texture);
            GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
            GL.BindTexture(TextureTarget.Texture2D, 0);
            return pixels;
        }

        Draw(mask, Vector3.Zero);
        for (int i = 0; ModelAssets.PendingCount > 0 || render.Figures.LastDrawCalls != 3; i++)
        {
            Assert.True(i < 20_000, "the files still load");
            ModelAssets.PumpUploads(4);
            Thread.Sleep(1);
            Draw(mask, Vector3.Zero);
        }

        // Only pixels that are steel in every sample.
        byte[] steel = Read(scene.ResolvedTexture);
        Draw(render.GetShader("enemy"), new Vector3(sky.HorizonColor.X, sky.HorizonColor.Y, sky.HorizonColor.Z) * .25f);
        post.Run(scene.ResolvedTexture, Width, Height, output);
        byte[] picture = Read(colour);
        Assert.Equal(ErrorCode.NoError, GL.GetError());
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(output);
        GL.DeleteTexture(colour);

        List<double> luma = [], blue = [];
        byte[] shown = new byte[steel.Length];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int from = ((y * Width) + x) * 4;
                int to = (((Height - 1 - y) * Width) + x) * 4;
                shown[to] = shown[to + 1] = shown[to + 2] = steel[from];
                shown[to + 3] = 255;
                if (steel[from] < 253)
                {
                    continue;
                }

                double r = picture[from] / 255d, g = picture[from + 1] / 255d, b = picture[from + 2] / 255d;
                luma.Add((.2126 * r) + (.7152 * g) + (.0722 * b));
                blue.Add(LabB(r, g, b));
            }
        }

        UiFramebufferCapture.SavePng($"{path}-steel.png", Width, Height, shown);
        return (luma, blue);
    }

    private static string Line(string view, List<double> luma, List<double> blue)
    {
        luma.Sort();
        blue.Sort();
        static double At(List<double> sorted, double share) => sorted[(int)(share * (sorted.Count - 1))];
        return FormattableString.Invariant(
            $"{view}: {luma.Count} pixels, p20 {At(luma, .2):0.000}, median {At(luma, .5):0.000}, p95 {At(luma, .95):0.000}, b* {At(blue, .5):0.0}");
    }

    private static double LabB(double r, double g, double b)
    {
        static double Linear(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        static double F(double t) => t > .008856 ? Math.Cbrt(t) : (7.787 * t) + (16d / 116d);
        (r, g, b) = (Linear(r), Linear(g), Linear(b));
        return 200 * (F((.2126 * r) + (.7152 * g) + (.0722 * b)) - F(((.0193 * r) + (.1192 * g) + (.9505 * b)) / 1.08883));
    }
}
