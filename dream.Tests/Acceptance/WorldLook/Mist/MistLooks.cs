using System.Reflection;
using Dream.Client.World;
using Dream.Rendering.Lighting;
using Dream.Rendering.Shadows;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Mist;

// The moments the tests of this folder look at, all taken in one scene the first time a test asks for one. A moment
// that could not be taken fails only the tests that use it, each under its own id.
internal static class MistLooks
{
    private const int Width = 960;
    private const int Height = 640;
    private const string Scene = "MistLooks";

    // A step this short moves nothing that shows. No time at all cannot be used: ImGui asserts on it in a message box.
    private const double Still = 1e-6;

    private static readonly Lazy<Looks> Taken = new(Take);

    public static (Shot With, Shot Without) NoonMist(string id) => Taken.Value.NoonMist.Get(id);

    public static EdgeView[] Edge(string id) => Taken.Value.Edge.Get(id);

    public static BrazierView Brazier(string id) => Taken.Value.Brazier.Get(id);

    public static LastStep Finish(string id) => Taken.Value.Finish.Get(id);

    private static Looks Take()
    {
        Looks looks = new();
        try
        {
            Stage.Run(Scene, stage =>
            {
                stage.ShowHour(12f);
                looks.NoonMist = Moment<(Shot, Shot)>.Of(() => TakeNoonMist(stage));
                looks.Finish = Moment<LastStep>.Of(() => TakeLastStep(stage));
                looks.Brazier = Moment<BrazierView>.Of(() => TakeBrazier(stage));
                looks.Edge = Moment<EdgeView[]>.Of(() => TakeEdge(stage));
            }, Width, Height);
        }
        catch (Exception exception)
        {
            looks.FailRest(exception.Message);
        }

        return looks;
    }

    // Time stands still between the two pictures, so only the switch differs.
    private static (Shot, Shot) TakeNoonMist(Stage stage)
    {
        stage.Step(2, Still);
        Shot with = stage.WorldPicture();
        stage.Late.Call(stage.Settings, "SetWarMistEnabled", false);
        stage.Step(1, Still);
        Shot without = stage.WorldPicture();
        stage.Late.Call(stage.Settings, "SetWarMistEnabled", true);
        stage.Step(1, Still);
        Shot again = stage.WorldPicture();
        Assert.True(Same(with, again), $"{Scene}: two pictures of one still moment differ in more than a few pixels, so nothing can be compared");
        return (with, without);
    }

    // A grey ramp with a colour chart, and a dark ramp, each drawn with the program that made the scene's last step.
    private static LastStep TakeLastStep(Stage stage)
    {
        object chain = stage.Late.Get(stage.Scene, "_postChain")
            ?? throw new Xunit.Sdk.XunitException($"{Scene}: the scene has no post chain");
        int program = stage.Late.Get<IEnumerable<int>>(chain, "ProgramHandles").Last();
        Assert.True(program > 0, $"{Scene}: the last step of the post chain has no program");

        float[] chart = Chart.Pixels();
        float[] dark = DarkRamp.Pixels();
        return new LastStep(
            chart,
            Draw(program, chart, Chart.Width, Chart.Height),
            Draw(program, dark, DarkRamp.Width, DarkRamp.Height));
    }

    // Midnight beside a brazier, three times over: its shadow map read as always lit, as always shadowed, and with no
    // point light at all. Only the map's comparison and the light list are touched, so wherever the game keeps a part
    // of a fire's light in its shadow, the second picture has it.
    private static BrazierView TakeBrazier(Stage stage)
    {
        stage.ShowHour(0f);
        stage.Step(30);
        stage.Step(2, Still);
        Shot normal = stage.WorldPicture();
        object targets = stage.Late.Get(stage.Render, "_shadowTargets")
            ?? throw new Xunit.Sdk.XunitException($"{Scene}: the renderer has no shadow maps");
        int atlas = stage.Late.Get<int>(targets, "AtlasHandle");
        Assert.True(atlas > 0, $"{Scene}: there is no fire shadow atlas");
        int lights = stage.Lights.Length;

        Shot lit, shadowed, none;
        try
        {
            Compare(atlas, All.Always);
            stage.Step(1, Still);
            lit = stage.WorldPicture();
            Compare(atlas, All.Never);
            stage.Step(1, Still);
            shadowed = stage.WorldPicture();
        }
        finally
        {
            Compare(atlas, All.Lequal);
        }

        object buffer = stage.Late.Get(stage.Render, "_lightListBuffer")!;
        GL.GetInteger(GetIndexedPName.UniformBufferBinding, LightList.BindingPoint, out int bound);
        int empty = GL.GenBuffer();
        try
        {
            GL.BindBuffer(BufferTarget.UniformBuffer, empty);
            GL.BufferData(BufferTarget.UniformBuffer, LightList.SizeInBytes, new byte[LightList.SizeInBytes], BufferUsageHint.StaticDraw);
            GL.BindBuffer(BufferTarget.UniformBuffer, 0);
            stage.Late.Set(stage.Render, "_lightListBuffer", null);
            GL.BindBufferBase(BufferRangeTarget.UniformBuffer, LightList.BindingPoint, empty);
            stage.Step(1, Still);
            none = stage.WorldPicture();
        }
        finally
        {
            stage.Late.Set(stage.Render, "_lightListBuffer", buffer);
            GL.BindBufferRange(BufferRangeTarget.UniformBuffer, LightList.BindingPoint, bound, IntPtr.Zero, LightList.SizeInBytes);
            GL.DeleteBuffer(empty);
        }

        return new BrazierView(lights, normal, lit, shadowed, none);
    }

    // Near the west edge of the map at noon and at midnight, each picture cut into blocks of smoke and of lit ground
    // by where the middle of the block meets the floor.
    private static EdgeView[] TakeEdge(Stage stage)
    {
        ClientWorldSession session = stage.Late.Get<ClientWorldSession>(stage.Scene, "_runtime");
        float width = session.Map.Width, depth = session.Map.Depth;
        stage.Dev(FormattableString.Invariant($"tp 4 {depth / 2f}"));
        stage.StepUntil("the player at the edge of the map", () => stage.Player.X < 6f);
        stage.Step(120);

        List<EdgeView> views = [];
        foreach (float hour in new[] { 12f, 0f })
        {
            stage.ShowHour(hour);
            stage.Step(2, Still);
            Shot picture = stage.WorldPicture();
            Matrix4 inverse = Matrix4.Invert(stage.Render.LastWorldCamera!.GetViewMatrix() * stage.Render.ProjectionMatrix);
            List<Vector3> smoke = [], ground = [];
            for (int y = 0; y + 8 <= picture.Height; y += 8)
            {
                for (int x = 0; x + 8 <= picture.Width; x += 8)
                {
                    if (FloorUnder(inverse, x + 4, y + 4, picture.Width, picture.Height) is not { } at)
                    {
                        continue;
                    }

                    float inset = Math.Min(Math.Min(at.X, width - at.X), Math.Min(at.Z, depth - at.Z));
                    if (inset < -1.5f)
                    {
                        smoke.Add(picture.Mean(x, y, 8, 8));
                    }
                    else if (inset > 5f)
                    {
                        ground.Add(picture.Mean(x, y, 8, 8));
                    }
                }
            }

            views.Add(new EdgeView(hour, smoke, ground, picture));
        }

        return [.. views];
    }

    // The point of the floor (y = 1) seen at this pixel, counted from the top left.
    private static Vector3? FloorUnder(Matrix4 inverseViewProjection, int x, int y, int width, int height)
    {
        float ndcX = ((x + 0.5f) / width * 2f) - 1f;
        float ndcY = 1f - ((y + 0.5f) / height * 2f);
        Vector4 near = new Vector4(ndcX, ndcY, -1f, 1f) * inverseViewProjection;
        Vector4 far = new Vector4(ndcX, ndcY, 1f, 1f) * inverseViewProjection;
        Vector3 from = near.Xyz / near.W;
        Vector3 ray = (far.Xyz / far.W) - from;
        float t = (1f - from.Y) / ray.Y;
        return float.IsFinite(t) && t > 0f ? from + (ray * t) : null;
    }

    private static void Compare(int texture, All function)
    {
        GL.BindTexture(TextureTarget.Texture2D, texture);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareFunc, (int)function);
        GL.BindTexture(TextureTarget.Texture2D, 0);
    }

    // All but a few pixels, as a spark may come or go between two frames.
    private static bool Same(Shot a, Shot b)
    {
        int differing = 0;
        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                if ((a[x, y] - b[x, y]).Length > 0.01f)
                {
                    differing++;
                }
            }
        }

        return differing <= 100;
    }

    // One full-screen triangle into an 8 bit target like the window: input on unit 0, black (no bloom) on unit 1.
    // The other uniforms of the program are still those the scene gave it in its last frame.
    private static float[] Draw(int program, float[] input, int width, int height)
    {
        int source = Texture(PixelInternalFormat.Rgb32f, width, height, input);
        int black = Texture(PixelInternalFormat.Rgb32f, 1, 1, [0f, 0f, 0f]);
        int target = Texture(PixelInternalFormat.Rgba8, width, height, null);
        int framebuffer = GL.GenFramebuffer();
        int vertices = GL.GenVertexArray();
        try
        {
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, framebuffer);
            GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, target, 0);
            GL.Viewport(0, 0, width, height);
            GL.Disable(EnableCap.DepthTest);
            GL.Disable(EnableCap.Blend);
            GL.Disable(EnableCap.CullFace);
            GL.ActiveTexture(TextureUnit.Texture1);
            GL.BindTexture(TextureTarget.Texture2D, black);
            GL.ActiveTexture(TextureUnit.Texture0);
            GL.BindTexture(TextureTarget.Texture2D, source);
            GL.UseProgram(program);
            GL.BindVertexArray(vertices);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
            float[] drawn = new float[width * height * 3];
            GL.PixelStore(PixelStoreParameter.PackAlignment, 1);
            GL.ReadPixels(0, 0, width, height, PixelFormat.Rgb, PixelType.Float, drawn);
            GL.PixelStore(PixelStoreParameter.PackAlignment, 4);
            Assert.Equal(ErrorCode.NoError, GL.GetError());
            return drawn;
        }
        finally
        {
            GL.UseProgram(0);
            GL.BindVertexArray(0);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
            GL.DeleteVertexArray(vertices);
            GL.DeleteFramebuffer(framebuffer);
            GL.DeleteTexture(source);
            GL.DeleteTexture(black);
            GL.DeleteTexture(target);
        }
    }

    public static int Texture(PixelInternalFormat format, int width, int height, float[]? rgb)
    {
        int texture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, texture);
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        if (rgb == null)
        {
            GL.TexImage2D(TextureTarget.Texture2D, 0, format, width, height, 0, PixelFormat.Rgb, PixelType.Float, IntPtr.Zero);
        }
        else
        {
            GL.TexImage2D(TextureTarget.Texture2D, 0, format, width, height, 0, PixelFormat.Rgb, PixelType.Float, rgb);
        }

        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        GL.BindTexture(TextureTarget.Texture2D, 0);
        return texture;
    }

    internal readonly record struct EdgeView(float Hour, List<Vector3> Smoke, List<Vector3> Ground, Shot Picture);

    internal readonly record struct BrazierView(int Lights, Shot Normal, Shot Lit, Shot Shadowed, Shot None);

    internal readonly record struct LastStep(float[] Chart, float[] ChartDrawn, float[] DarkDrawn);

    private sealed class Looks
    {
        public Moment<(Shot With, Shot Without)>? NoonMist;
        public Moment<EdgeView[]>? Edge;
        public Moment<BrazierView>? Brazier;
        public Moment<LastStep>? Finish;

        public void FailRest(string error)
        {
            NoonMist ??= new(default, error);
            Edge ??= new(default, error);
            Brazier ??= new(default, error);
            Finish ??= new(default, error);
        }
    }

    private sealed class Moment<T>(T? value, string? error)
    {
        public static Moment<T> Of(Func<T> take)
        {
            try
            {
                return new Moment<T>(take(), null);
            }
            catch (Exception exception)
            {
                return new Moment<T>(default, exception.Message);
            }
        }

        public T Get(string id)
        {
            Assert.True(error == null, $"{id}: looked for a picture of the scene and could not take it: {error}");
            return value!;
        }
    }
}

// Steps of grey and of eight colours, dark to bright, each a flat cell. No channel of a colour lies under the value
// the shoulder's dark end already changes, and nothing lies above its knee.
internal static class Chart
{
    public const int Steps = 24;
    public const int Cell = 16;
    public const int Width = Steps * Cell;

    private static readonly Vector3[] Hues =
    [
        new(1f, 1f, 1f), new(1f, 0.25f, 0.25f), new(0.25f, 1f, 0.25f), new(0.25f, 0.25f, 1f), new(1f, 1f, 0.3f),
        new(0.3f, 1f, 1f), new(1f, 0.3f, 1f), new(1f, 0.72f, 0.55f), new(0.6f, 1f, 0.4f),
    ];

    public static int Rows => Hues.Length;

    public static int Height => Rows * Cell;

    // Row 0 is the grey ramp.
    public static Vector3 Value(int row, int step) => Hues[row] * (0.1f + (0.7f * step / (Steps - 1)));

    public static float[] Pixels()
    {
        float[] rgb = new float[Width * Height * 3];
        for (int i = 0; i < Width * Height; i++)
        {
            Vector3 c = Value(i / Width / Cell, i % Width / Cell);
            (rgb[i * 3], rgb[(i * 3) + 1], rgb[(i * 3) + 2]) = (c.X, c.Y, c.Z);
        }

        return rgb;
    }

    // The mean of the inner part of a cell, which evens out a dither.
    public static Vector3 Read(float[] drawn, int row, int step)
    {
        Vector3 sum = Vector3.Zero;
        for (int y = 2; y < Cell - 2; y++)
        {
            for (int x = 2; x < Cell - 2; x++)
            {
                int i = ((((row * Cell) + y) * Width) + (step * Cell) + x) * 3;
                sum += new Vector3(drawn[i], drawn[i + 1], drawn[i + 2]);
            }
        }

        return sum / ((Cell - 4) * (Cell - 4));
    }
}

// A smooth grey from just above black to a tenth of white, the same in every row.
internal static class DarkRamp
{
    public const int Width = 512;
    public const int Height = 64;

    public static float[] Pixels()
    {
        float[] rgb = new float[Width * Height * 3];
        for (int i = 0; i < rgb.Length; i++)
        {
            rgb[i] = 0.005f + (0.1f * (i / 3 % Width) / (Width - 1));
        }

        return rgb;
    }

    // The mean of each column over all rows.
    public static float[] Columns(float[] drawn)
    {
        float[] columns = new float[Width];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                columns[x] += drawn[((y * Width) + x) * 3 + 1] / Height;
            }
        }

        return columns;
    }
}
