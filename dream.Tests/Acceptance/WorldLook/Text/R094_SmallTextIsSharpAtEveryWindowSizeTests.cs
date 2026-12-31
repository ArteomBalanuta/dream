using Dream.Tests.Support;
using OpenTK.Graphics.OpenGL4;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

[Collection(RenderThreadAffinityCollection.Name)]
public sealed class R094_SmallTextIsSharpAtEveryWindowSizeTests
{
    // Bar: a HUD at rest with the bag open writes its bars, keys and titles; fewer letters means nothing was read.
    private const int Enough = 20;

    [WorldLookFact("R094")]
    public void Each_Letter_Is_Drawn_At_Its_Baked_Size_On_Whole_Pixels()
    {
        List<string> faults = [];
        foreach (HudLetters.Frame frame in HudLetters.Frames("R094"))
        {
            string size = $"{frame.Window.X}x{frame.Window.Y}";
            Assert.True(frame.Drawn == frame.Window, $"R094: looked for a picture of {size}, the hidden window gave {frame.Drawn.X}x{frame.Drawn.Y}");
            Assert.True(frame.Letters.Count >= Enough, $"R094: looked for the letters of the HUD at {size}, found {frame.Letters.Count}");
            if (Fault(frame.Letters) is { } fault)
            {
                faults.Add($"at {size} {fault}");
            }
        }

        Assert.True(faults.Count == 0, $"R094: looked for every letter on whole pixels at its baked size; {string.Join("; ", faults)}");
    }

    [WorldLookFact("R094")]
    public void The_Measure_Refuses_A_Stretched_And_A_Shifted_Letter()
    {
        HudLetters.Letter sharp = new('a', new(10f, 20f, 7f, 9f), 7f, 9f, new Ink(7, 9));
        Assert.Null(Fault([sharp]));
        Assert.NotNull(Fault([sharp with { Rect = new(10f, 20f, 10f, 14f) }]));
        Assert.NotNull(Fault([sharp with { Rect = new(10.5f, 20f, 7f, 9f) }]));
    }

    [WorldLookFact("R094")]
    public void The_Ink_Is_Read_From_Red_Without_Alpha_And_From_Alpha_With_It()
    {
        HiddenGlContext.Run(() =>
        {
            float[] known = [0f, 64f / 255f, 128f / 255f, 1f];
            int red = Texture(PixelInternalFormat.R8, PixelFormat.Red, [0, 64, 128, 255]);
            int[] swizzle = [(int)All.One, (int)All.One, (int)All.One, (int)All.Red];
            GL.BindTexture(TextureTarget.Texture2D, red);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleRgba, swizzle);
            int rgba = Texture(PixelInternalFormat.Rgba8, PixelFormat.Rgba, [255, 255, 255, 0, 255, 255, 255, 64, 255, 255, 255, 128, 255, 255, 255, 255]);

            foreach (int texture in new[] { red, rgba })
            {
                Ink ink = HudLetters.ReadInk(texture);
                Assert.Equal((4, 1), (ink.Width, ink.Height));
                Assert.Equal(known, Enumerable.Range(0, 4).Select(x => ink[x, 0]));
                GL.DeleteTexture(texture);
            }
        });
    }

    // One row of four texels.
    private static int Texture(PixelInternalFormat inside, PixelFormat given, byte[] texels)
    {
        int texture = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2D, texture);
        GL.TexImage2D(TextureTarget.Texture2D, 0, inside, 4, 1, 0, given, PixelType.UnsignedByte, texels);
        return texture;
    }

    // Bar: one texel to one pixel, "drawn at the size it was baked, on whole pixels"; the slack is the rounding of
    // texture coordinates held as floats.
    private static string? Fault(IReadOnlyList<HudLetters.Letter> letters)
    {
        static bool Off(float a, float b) => MathF.Abs(a - b) > 0.05f;
        List<HudLetters.Letter> off = [.. letters.Where(l =>
            Off(l.Rect.X, MathF.Round(l.Rect.X)) || Off(l.Rect.Y, MathF.Round(l.Rect.Y)) || Off(l.Rect.W, l.TexelWidth) || Off(l.Rect.H, l.TexelHeight))];
        if (off.Count == 0)
        {
            return null;
        }

        HudLetters.Letter first = off[0];
        return $"{off.Count} of {letters.Count} letters are not, such as '{first.Character}' of {first.TexelWidth:0.##}x{first.TexelHeight:0.##} texels drawn {first.Rect.W:0.##}x{first.Rect.H:0.##} at {first.Rect.X:0.##},{first.Rect.Y:0.##}";
    }
}
