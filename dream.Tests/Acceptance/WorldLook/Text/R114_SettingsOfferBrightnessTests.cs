using Dream.Rendering.LookContracts;
using Dream.Rendering.Post;
using OpenTK.Graphics.OpenGL4;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

[Collection(nameof(RenderThreadAffinityCollection))]
public sealed class R114_SettingsOfferBrightnessTests
{
    private const int Steps = 256;

    // Bar: two levels of an 8 bit screen, the least a change of a dark tone can be told by.
    private const float Seen = 2f / 255f;

    [WorldLookFact("R114")]
    public void Options_Hold_Brightness_Across_Save_And_Load()
    {
        string? fault = SettingRows.FaultInTheGame("R114", "bright", (min, max) => max > min, "that can be moved");
        Assert.True(fault == null, $"R114: {fault}");
    }

    [WorldLookFact("R114")]
    public void Game_Hands_The_Setting_To_The_Next_Frame() => SettingRows.AssertGamePublishes("R114");

    // The ramp goes through the last step of the picture as the scene left it, with what the scene gave it for
    // the brightness published before the frame.
    [WorldLookFact("R114")]
    public void Full_Brightness_Lightens_A_Dark_Ramp_And_Keeps_Its_Light_End()
    {
        float[] designed = [];
        float[] lighter = [];
        Stage.Run("R114", stage =>
        {
            designed = RampAt(stage, 0f);
            lighter = RampAt(stage, 1f);
        });

        Assert.True(Math.Abs(designed[Steps / 2] - 0.5f) < 0.15f && designed[Steps - 1] > designed[Steps / 4],
            $"R114: the last picture step did not give the ramp back: {designed[Steps / 4]}, {designed[Steps / 2]}, {designed[Steps - 1]}");
        string? fault = Fault(designed, lighter);
        Assert.True(fault == null, $"R114: {fault}");
    }

    [WorldLookFact("R114")]
    public void The_Measure_Refuses_A_Clipped_And_An_Unchanged_Ramp()
    {
        float[] designed = Curve(x => PostSettings.Rolloff(x));
        Assert.Null(Fault(designed, Curve(x => PostSettings.Rolloff(MathF.Pow(x, 0.8f)))));
        Assert.Contains("lighter", Fault(designed, designed));
        Assert.Contains("light end", Fault(designed, Curve(x => MathF.Min(1f, x + 0.3f))));
        Assert.Null(SettingRows.Fault(SettingRows.MadeUp("Brightness", -1f, 1f, 0f), "bright", (min, max) => max > min, "that can be moved"));
        Assert.NotNull(SettingRows.Fault(SettingRows.MadeUp("Brightness", -1f, 1f, 0f, saves: false), "bright", (min, max) => max > min, "that can be moved"));
    }

    // Null when the dark quarter of the ramp is lighter and the light quarter still has its shape.
    private static string? Fault(float[] designed, float[] lighter)
    {
        float before = designed.Take(Steps / 4).Average();
        float after = lighter.Take(Steps / 4).Average();
        if (after - before < Seen)
        {
            return $"looked for a lighter dark ramp at full brightness, its mean went from {before:0.0000} to {after:0.0000}";
        }

        // Clipped is white: more steps at 255 than the picture had, or a light quarter that became flat.
        static int White(float[] ramp) => ramp.Count(v => v >= 254.5f / 255f);
        float rise = lighter[Steps - 1] - lighter[Steps * 3 / 4];
        return White(lighter) > White(designed) + 1 || rise < Seen
            ? $"looked for a light end that is not clipped, {White(lighter)} steps are white ({White(designed)} before) and the last quarter rises by {rise:0.0000}"
            : null;
    }

    private static float[] Curve(Func<float, float> map) => [.. Enumerable.Range(0, Steps).Select(i => map(i / (Steps - 1f)))];

    private static float[] RampAt(Stage stage, float brightness)
    {
        LookSettings.Publish(LookSettings.Create(1f, 1f, brightness, LookPass.None, false));
        stage.Step(3);
        object chain = stage.Late.Get(stage.Scene, "_postChain")!;
        int program = ((IEnumerable<int>)stage.Late.Get(chain, "ProgramHandles")!).Last();

        float[] ramp = [.. Enumerable.Range(0, Steps).SelectMany(i => Enumerable.Repeat(i / (Steps - 1f), 3))];
        int source = Texture(ramp);
        int black = Texture(new float[Steps * 3]);
        int target = Texture(null);
        int framebuffer = GL.GenFramebuffer();
        int vertexArray = GL.GenVertexArray();
        try
        {
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, framebuffer);
            GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, target, 0);
            GL.Viewport(0, 0, Steps, 1);
            GL.Disable(EnableCap.DepthTest);
            GL.Disable(EnableCap.Blend);
            GL.Disable(EnableCap.ScissorTest);
            GL.Disable(EnableCap.CullFace);
            GL.BindVertexArray(vertexArray);
            GL.UseProgram(program);
            GL.ActiveTexture(TextureUnit.Texture1);
            GL.BindTexture(TextureTarget.Texture2D, black);
            GL.ActiveTexture(TextureUnit.Texture0);
            GL.BindTexture(TextureTarget.Texture2D, source);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
            float[] rgb = new float[Steps * 3];
            GL.ReadPixels(0, 0, Steps, 1, PixelFormat.Rgb, PixelType.Float, rgb);
            return [.. Enumerable.Range(0, Steps).Select(i => Shot.Luma(new OpenTK.Mathematics.Vector3(rgb[i * 3], rgb[(i * 3) + 1], rgb[(i * 3) + 2])))];
        }
        finally
        {
            GL.BindVertexArray(0);
            GL.UseProgram(0);
            GL.BindTexture(TextureTarget.Texture2D, 0);
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
            GL.DeleteVertexArray(vertexArray);
            GL.DeleteFramebuffer(framebuffer);
            GL.DeleteTexture(source);
            GL.DeleteTexture(black);
            GL.DeleteTexture(target);
        }
    }

    // A row of Steps pixels, one per step of the ramp.
    private static int Texture(float[]? rgb)
    {
        int texture = GL.GenTexture();
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.Texture2D, texture);
        if (rgb == null)
        {
            GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba32f, Steps, 1, 0, PixelFormat.Rgb, PixelType.Float, IntPtr.Zero);
        }
        else
        {
            GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgb32f, Steps, 1, 0, PixelFormat.Rgb, PixelType.Float, rgb);
        }

        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        return texture;
    }
}
