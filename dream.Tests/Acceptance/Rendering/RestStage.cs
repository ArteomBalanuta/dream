using System.Diagnostics;
using Dream.Application;
using Dream.Rendering.Core;
using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.Rendering;

// A hidden GL context with the game's Render and a framebuffer of the review size, for one test's pictures.
internal sealed class RestStage : IDisposable
{
    public const int Width = 1440;

    public const int Height = 1024;

    // Terrain tiles, textures and meshes load in the background and go up a few a frame, so a picture counts
    // only after this many frames, and then once it stops changing.
    private const int WarmFrames = 90;

    private const int EqualFrames = 5;

    private static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(30);

    private readonly int _framebuffer;

    private readonly int _colour;

    private readonly int _depth;

    private RestStage(Render render)
    {
        Render = render;
        _colour = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, _colour);
        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba16f, Width, Height, 0, PixelFormat.Rgba, PixelType.Float, IntPtr.Zero);
        _depth = GL.GenRenderbuffer();
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depth);
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.DepthComponent32f, Width, Height);
        _framebuffer = GL.GenFramebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _colour, 0);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _depth);
        Assert.Equal(FramebufferErrorCode.FramebufferComplete, GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer));
        GL.BindTexture(TextureTarget.Texture2D, 0);
    }

    public Render Render { get; }

    public static void Run(Action<RestStage> action) => HiddenGlContext.Run(() =>
    {
        // The clock of the scrolling glow is process-wide; another test may have moved it.
        RenderFrameClock.Advance(0);
        var render = new Render(new GameSettings(new Vector2i(Width, Height)));
        try
        {
            using var stage = new RestStage(render);
            action(stage);
        }
        finally
        {
            ModelAssets.DisposeAll();
            render.Dispose();
        }
    });

    /// <summary>
    /// Draws over the given background until the picture stops changing and returns it as 8-bit RGB, top row first.
    /// </summary>
    public byte[] Picture(Vector3 background, Action draw)
    {
        var clock = Stopwatch.StartNew();
        float[] previous = [];
        float[] pixels = new float[Width * Height * 3];
        int equal = 0;
        for (int frame = 1; equal < EqualFrames; frame++)
        {
            Assert.True(clock.Elapsed < SettleLimit, $"the picture still changes after {frame} frames");
            ModelAssets.PumpUploads(8);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
            GL.Viewport(0, 0, Width, Height);
            GL.DepthMask(true);
            GL.ClearColor(background.X, background.Y, background.Z, 1f);
            GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            draw();
            Thread.Sleep(5);
            if (frame < WarmFrames || ModelAssets.PendingCount > 0)
            {
                continue;
            }

            GL.ReadPixels(0, 0, Width, Height, PixelFormat.Rgb, PixelType.Float, pixels);
            equal = pixels.AsSpan().SequenceEqual(previous) ? equal + 1 : 0;
            (previous, pixels) = (pixels, previous.Length == 0 ? new float[pixels.Length] : previous);
        }

        Assert.Equal(ErrorCode.NoError, GL.GetError());
        return TopRowFirst(previous);
    }

    public void Dispose()
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.DeleteFramebuffer(_framebuffer);
        GL.DeleteRenderbuffer(_depth);
        GL.DeleteTexture(_colour);
    }

    // GL reads the bottom row first; the colours are clipped to what a screen shows.
    private static byte[] TopRowFirst(float[] pixels)
    {
        var rgb = new byte[pixels.Length];
        int stride = Width * 3;
        for (int y = 0; y < Height; y++)
        {
            int from = (Height - 1 - y) * stride;
            for (int x = 0; x < stride; x++)
            {
                rgb[(y * stride) + x] = (byte)((Math.Clamp(pixels[from + x], 0f, 1f) * 255f) + .5f);
            }
        }

        return rgb;
    }
}
