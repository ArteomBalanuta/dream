using System.Reflection;
using Dream.Rendering.Core;
using Dream.Rendering.Ui;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Dream.Tests.Support;
using Xunit;

namespace Dream.Tests.Acceptance.WorldLook.Text;

// The letters and digits of the HUD at the window sizes of the requirement, with the bag open: where each one was
// drawn, how large its picture is in the font texture, and that picture. One stage for all classes of this folder.
internal static class HudLetters
{
    public static readonly Vector2i[] Sizes = [new(1280, 720), new(1440, 1024), new(1920, 1080), new(2560, 1440), new(3840, 2160)];

    private const string Characters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    private static List<Frame>? s_frames;
    private static int s_letterTexture;

    // id names the requirement that asks first, should the stage fail. The classes of this folder run one at a time.
    public static List<Frame> Frames(string id) => s_frames ??= Take(id);

    private static List<Frame> Take(string id)
    {
        List<Frame> frames = [];
        Stage.Run(id, stage =>
        {
            stage.Keys = TestKeyboard.Down(Keys.V);
            stage.Step();
            stage.Keys = TestKeyboard.Down();
            foreach (Vector2i size in Sizes)
            {
                stage.Resize(size.X, size.Y);
                stage.Step(30);
                frames.Add(Read(stage, size));
            }
        });
        return frames;
    }

    private static Frame Read(Stage stage, Vector2i window)
    {
        List<HudReader.Quad> quads = [.. stage.ReadHud().Quads.Where(q => q.Page == UiPage.Font)];
        // Before Learn, which bakes every size: the texture the HUD's letters are drawn from.
        Ink texture = ReadInk(LetterTexture(stage));
        int width = texture.Width, height = texture.Height;
        Dictionary<Vector4, char> known = Learn(stage);

        List<Letter> letters = [];
        foreach (HudReader.Quad quad in quads)
        {
            if (!known.TryGetValue(quad.Uv, out char letter))
            {
                continue;
            }

            int left = (int)MathF.Round(quad.Uv.X * width), top = (int)MathF.Round(quad.Uv.Y * height);
            int right = (int)MathF.Round(quad.Uv.Z * width), bottom = (int)MathF.Round(quad.Uv.W * height);
            Ink ink = new(Math.Max(1, right - left), Math.Max(1, bottom - top));
            for (int y = 0; y < ink.Height; y++)
            {
                for (int x = 0; x < ink.Width; x++)
                {
                    ink[x, y] = texture[left + x, top + y];
                }
            }

            letters.Add(new Letter(letter, quad.Rect, (quad.Uv.Z - quad.Uv.X) * width, (quad.Uv.W - quad.Uv.Y) * height, ink));
        }

        return new Frame(window, stage.Render.ViewportSize, letters);
    }

    // The coverage a texture holds: from alpha, or from red when it has no alpha bits and only a swizzle makes one.
    public static Ink ReadInk(int texture)
    {
        GL.BindTexture(TextureTarget.Texture2D, texture);
        GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureWidth, out int width);
        GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureHeight, out int height);
        GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureAlphaSize, out int alphaBits);
        byte[] rgba = new byte[width * height * 4];
        GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.UnsignedByte, rgba);
        GL.BindTexture(TextureTarget.Texture2D, 0);

        int channel = alphaBits == 0 ? 0 : 3;
        Ink ink = new(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                ink[x, y] = rgba[(((y * width) + x) * 4) + channel] / 255f;
            }
        }

        return ink;
    }

    // Found by its effect, as a build may draw its letters from a texture of its own: a few letters are drawn alone, and
    // the texture whose blanking makes them vanish is the one. It spoils the batch. The letters lie at the bottom: of a
    // window larger than the screen only the lower left part of the back buffer is sure to keep its pixels.
    private static int LetterTexture(Stage stage)
    {
        UiBatch batch = stage.Hud;
        int width = batch.ViewportWidth, height = batch.ViewportHeight;
        batch.BeginFrame(width, height, batch.UnitScale);
        stage.Late.Call(batch, "Text", "Hamburg0123".ToCharArray(), new Vector2(8f, height - 100f), UiTextStyle.Body, UiColor.White);
        Assert.True(batch.QuadCount > 0, $"{stage.Late.Id}: no letter could be drawn to find the texture of the letters");

        UiVertex[] corners = batch.Vertices.ToArray();
        int left = Math.Max(0, (int)corners.Min(c => c.X)), top = Math.Max(0, (int)corners.Min(c => c.Y));
        int right = Math.Min(width, (int)MathF.Ceiling(corners.Max(c => c.X)));
        int bottom = Math.Min(height, (int)MathF.Ceiling(corners.Max(c => c.Y)));
        byte[] picture = new byte[(right - left) * (bottom - top) * 4];
        bool Seen()
        {
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
            GL.Viewport(0, 0, width, height);
            GL.Disable(EnableCap.ScissorTest);
            GL.ClearColor(0f, 0f, 0f, 1f);
            GL.Clear(ClearBufferMask.ColorBufferBit);
            stage.Late.Call(stage.Render, "SubmitClassicHud");
            GL.ReadPixels(left, height - bottom, right - left, bottom - top, PixelFormat.Rgba, PixelType.UnsignedByte, picture);
            return picture.Where((value, i) => i % 4 != 3).Any(value => value > 8);
        }

        Assert.True(Seen(), $"{stage.Late.Id}: the letters drawn to find their texture left nothing on the screen");
        object? named = typeof(Render).GetField("_fontTexture", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(stage.Render);
        IEnumerable<int> candidates = new[] { s_letterTexture, named as int? ?? 0 }.Concat(Enumerable.Range(1, 4096));
        foreach (int texture in candidates.Where(t => t > 0 && GL.IsTexture(t)))
        {
            while (GL.GetError() != OpenTK.Graphics.OpenGL4.ErrorCode.NoError)
            {
            }

            GL.BindTexture(TextureTarget.Texture2D, texture);
            if (GL.GetError() != OpenTK.Graphics.OpenGL4.ErrorCode.NoError)
            {
                continue; // not a 2D texture
            }

            int[] swizzle = new int[4];
            GL.GetTexParameter(TextureTarget.Texture2D, GetTextureParameter.TextureSwizzleRgba, swizzle);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleRgba, new int[4]);
            bool seen = Seen();
            GL.BindTexture(TextureTarget.Texture2D, texture);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleRgba, swizzle);
            GL.BindTexture(TextureTarget.Texture2D, 0);
            if (!seen)
            {
                return s_letterTexture = texture;
            }
        }

        Assert.Fail($"{stage.Late.Id}: looked for the texture the HUD's letters are drawn from, none makes them vanish");
        return 0;
    }

    // Which place of the font texture holds which letter: the batch is asked to draw them at every size a window
    // can ask for. It spoils the batch, so it comes after the frame was read.
    private static Dictionary<Vector4, char> Learn(Stage stage)
    {
        UiBatch batch = stage.Hud;
        Dictionary<Vector4, char> known = [];
        float before = batch.TextScale;
        int width = batch.ViewportWidth, height = batch.ViewportHeight;
        foreach (UiTextStyle style in Enum.GetValues<UiTextStyle>())
        {
            for (float scale = 0.5f; scale <= 6f; scale += 0.125f)
            {
                batch.BeginFrame(width, height, batch.UnitScale);
                batch.TextScale = scale;
                stage.Late.Call(batch, "Text", Characters.ToCharArray(), Vector2.Zero, style, UiColor.White);
                if (batch.QuadCount != Characters.Length)
                {
                    continue;
                }

                for (int i = 0; i < Characters.Length; i++)
                {
                    UiVertex corner = batch.Vertices[i * 4], opposite = batch.Vertices[(i * 4) + 2];
                    Vector4 uv = new(Math.Min(corner.U, opposite.U), Math.Min(corner.V, opposite.V),
                        Math.Max(corner.U, opposite.U), Math.Max(corner.V, opposite.V));
                    known.TryAdd(uv, Characters[i]);
                }
            }
        }

        batch.TextScale = before;
        return known;
    }

    internal sealed record Frame(Vector2i Window, Vector2i Drawn, List<Letter> Letters);

    internal sealed record Letter(char Character, UiRect Rect, float TexelWidth, float TexelHeight, Ink Ink);
}
