using Dream.Client.CameraControl;
using Dream.Client.Presentation;
using Dream.Rendering.Actors;
using Dream.Rendering.Contracts;
using Dream.Rendering.Core;
using Dream.Rendering.Post;
using Dream.Rendering.Sky;
using Dream.Simulation.Players;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Dream.Tests.Rendering.Outfit;

// What the picture tests of the figure share: the six views, standing and walking from front, side and back, the
// game's camera at both distances and the game's target and post chain at noon.
internal static class FigureViews
{
    public const int Width = 1440;
    public const int Height = 1024;
    public const float Frame = 1f / 60f;
    public const float WalkSpeed = .64f;

    // A second and a quarter of the pose before the picture.
    public const int Frames = 75;

    public static readonly Vector3 Place = new(5f, 1.5f, 5f);

    // The game's own distance and the nearest its camera allows.
    public static float[] Distances => [IsometricView.Distance, TacticalCameraSettings.Default.MinDistance];

    // Ends the name of a file made at this distance.
    public static string Suffix(float distance) => distance < IsometricView.Distance ? "-close" : string.Empty;

    public static IEnumerable<(string Name, Vector3 Facing, bool Walking)> All()
    {
        Vector3 toCamera = IsometricView.FocusToCamera;
        Vector3 front = new Vector3(toCamera.X, 0f, toCamera.Z).Normalized();
        foreach ((string name, Vector3 facing) in new[]
            { ("front", front), ("side", new Vector3(front.Z, 0f, -front.X)), ("back", -front) })
        {
            yield return ($"standing-{name}", facing, false);
            yield return ($"walking-{name}", facing, true);
        }
    }

    public static Camera CameraAt(float distance)
    {
        Vector3 toCamera = IsometricView.FocusToCameraFor(IsometricView.YawDegrees, IsometricView.PitchDegrees, distance);
        Camera camera = new(Vector3.Zero) { Position = Place + toCamera };
        camera.SetFacing(-toCamera);
        return camera;
    }

    // The facts of one frame, counted from 0 to Frames; a walk ends at Place, where the picture is taken.
    public static ActorMotionInputs Motion(ActorKey actor, Vector3 facing, bool walking, int frame)
    {
        float behind = walking ? (Frames - Math.Min(frame, Frames)) * WalkSpeed * Frame : 0f;
        return new ActorMotionInputs(
            actor, "pictures", Place - (facing * behind), facing, walking ? facing * WalkSpeed : Vector3.Zero,
            MoveIntent: walking, Grounded: true, IsAlive: true, Discontinuity: false);
    }

    // The rows of a picture GL gave, top first and opaque, as a PNG wants them.
    public static byte[] TopDown(byte[] pixels)
    {
        byte[] rows = new byte[pixels.Length];
        for (int y = 0; y < Height; y++)
        {
            Array.Copy(pixels, (Height - 1 - y) * Width * 4, rows, y * Width * 4, Width * 4);
        }

        for (int i = 3; i < rows.Length; i += 4)
        {
            rows[i] = 255;
        }

        return rows;
    }

    public sealed class Target : IDisposable
    {
        private readonly SceneTarget _scene = new(Width, Height, 4);
        private readonly PostChain _post = new(
            PostSettings.ResolveBloomStrengthFromEnvironment(),
            PostSettings.ResolveShadowNeutraliseStrengthFromEnvironment());
        private readonly int _colour = GL.GenTexture();
        private readonly int _output = GL.GenFramebuffer();

        public Target()
        {
            GL.BindTexture(TextureTarget.Texture2D, _colour);
            GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, Width, Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
            GL.BindTexture(TextureTarget.Texture2D, 0);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _output);
            GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _colour, 0);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        }

        public static SkyState Noon => SkyModel.Evaluate(.5f);

        // The scene target, cleared and ready for opaque draws.
        public void Begin(Vector3 clear)
        {
            _scene.BindForScene();
            GL.ClearColor(clear.X, clear.Y, clear.Z, 1f);
            GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            GL.Disable(EnableCap.Blend);
            GL.Enable(EnableCap.DepthTest);
        }

        // Begins on the noon sky behind the figure.
        public void BeginNoon()
        {
            Vector3 horizon = Noon.HorizonColor;
            Begin(horizon * .25f);
        }

        // What was drawn, before exposure and post; bottom row first, as GL gives it.
        public byte[] Drawn()
        {
            _scene.Resolve();
            byte[] pixels = new byte[Width * Height * 4];
            GL.BindTexture(TextureTarget.Texture2D, _scene.ResolvedTexture);
            GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
            GL.BindTexture(TextureTarget.Texture2D, 0);
            return pixels;
        }

        // What the screen would show; bottom row first.
        public byte[] Shown()
        {
            _scene.Resolve();
            _post.Run(_scene.ResolvedTexture, Width, Height, _output);
            byte[] pixels = new byte[Width * Height * 4];
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _output);
            GL.ReadPixels(0, 0, Width, Height, PixelFormat.Rgba, PixelType.UnsignedByte, pixels);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
            return pixels;
        }

        public void Dispose()
        {
            GL.DeleteFramebuffer(_output);
            GL.DeleteTexture(_colour);
            _post.Dispose();
            _scene.Dispose();
        }
    }
}
