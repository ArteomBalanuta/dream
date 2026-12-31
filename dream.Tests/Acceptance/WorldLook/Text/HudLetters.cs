using Dream.Rendering.Ui;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Dream.Tests.Support;

namespace Dream.Tests.Acceptance.WorldLook.Text;

// The letters and digits of the HUD at the window sizes of the requirement, with the bag open: where each one was
// drawn, how large its picture is in the font texture, and that picture. One stage for all classes of this folder.
internal static class HudLetters
{
    public static readonly Vector2i[] Sizes = [new(1280, 720), new(1440, 1024), new(1920, 1080), new(2560, 1440), new(3840, 2160)];

    private const string Characters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    private static List<Frame>? s_frames;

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
        Dictionary<Vector4, char> known = Learn(stage);

        // The texture the HUD's letters are drawn from.
        GL.BindTexture(TextureTarget.Texture2D, stage.Late.Get<int>(stage.Render, "_fontTexture"));
        GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureWidth, out int width);
        GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureHeight, out int height);
        byte[] rgba = new byte[width * height * 4];
        GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.UnsignedByte, rgba);
        GL.BindTexture(TextureTarget.Texture2D, 0);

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
                    ink[x, y] = rgba[((((top + y) * width) + left + x) * 4) + 3] / 255f;
                }
            }

            letters.Add(new Letter(letter, quad.Rect, (quad.Uv.Z - quad.Uv.X) * width, (quad.Uv.W - quad.Uv.Y) * height, ink));
        }

        return new Frame(window, stage.Render.ViewportSize, letters);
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
