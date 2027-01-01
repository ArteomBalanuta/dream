using System.Text;
using Dream.Rendering.Ui;
using OpenTK.Mathematics;
using Xunit;

namespace Dream.Tests.Acceptance.NewSkills.Support.Prediction;

// What a HUD or menu frame shows, read from its draw list: which sprite lies where, and which words. It copies the frame
// when it is made. Reading words draws probe letters into the batch, so step or draw again before looking at the batch itself.
internal sealed class HudReader
{
    // Text sizes are baked per size by some builds, so letters are learnt at every scale a window can ask for.
    private const float SmallestScale = 0.5f;
    private const float LargestScale = 6f;
    private const float ScaleStep = 0.125f;

    // A line drawn again this close to itself is its outline or shadow.
    private const float OutlinePixels = 4f;

    // What the fonts bake: Latin-1 without the blanks and the soft hyphen.
    private static readonly char[] Letters =
        [.. Enumerable.Range(33, 94).Concat(Enumerable.Range(161, 95)).Where(c => c != 173).Select(c => (char)c)];

    private readonly Late _late;
    private readonly UiBatch _batch;
    private readonly UiSpriteTable _table;
    private readonly List<Quad> _quads;
    private readonly int _width;
    private readonly int _height;

    public HudReader(Late late, UiBatch batch, UiSpriteTable table)
    {
        _late = late;
        _batch = batch;
        _table = table;
        _quads = Copy(batch, 0);
        _width = batch.ViewportWidth;
        _height = batch.ViewportHeight;
        Assert.True(_quads.Count > 0, $"{late.Id}: nothing was drawn on the screen layer");
    }

    public IReadOnlyList<Quad> Quads => _quads;

    // Every piece of a sprite in draw order; a frame of nine parts gives nine of the same name.
    public List<Piece> Sprites()
    {
        Dictionary<UiPage, List<(string Name, UiSprite Sprite)>> pages = _table.Names
            .Select(name => (name, _table.Get(name))).GroupBy(s => s.Item2.Page).ToDictionary(g => g.Key, g => g.ToList());
        List<Piece> pieces = [];
        foreach (Quad quad in _quads)
        {
            // The three rarity pages share the places of the common one.
            UiPage page = quad.Page is UiPage.ItemsUncommon or UiPage.ItemsRare && !pages.ContainsKey(quad.Page) ? UiPage.ItemsCommon : quad.Page;
            if (!pages.TryGetValue(page, out List<(string Name, UiSprite Sprite)>? sprites) || !_table.TryGetPageSize(page, out int width, out int height))
            {
                continue;
            }

            float x = (quad.Uv.X + quad.Uv.Z) * 0.5f * width;
            float y = (quad.Uv.Y + quad.Uv.W) * 0.5f * height;
            int found = sprites.FindIndex(s => x >= s.Sprite.X && x <= s.Sprite.X + s.Sprite.W && y >= s.Sprite.Y && y <= s.Sprite.Y + s.Sprite.H);
            if (found >= 0)
            {
                pieces.Add(new Piece(sprites[found].Name, quad.Page, quad.Rect, quad.Tint));
            }
        }

        return pieces;
    }

    // The lines of text in draw order, WITHOUT their spaces: how wide a space is depends on the font. Compare with Squeeze.
    public List<Line> Lines()
    {
        Dictionary<Vector4, char> known = LearnLetters();
        List<Line> lines = [];
        StringBuilder text = new();
        UiRect box = default;
        UiColor tint = default;
        foreach (Quad quad in _quads.Where(q => q.Page == UiPage.Font))
        {
            char letter = known.GetValueOrDefault(quad.Uv, '\uFFFD');
            float size = Math.Max(box.H, quad.Rect.H);
            float gap = quad.Rect.X - box.Right;
            bool sameLine = text.Length > 0 && quad.Tint == tint
                && quad.Rect.Y < box.Bottom + (size * 0.5f) && quad.Rect.Bottom > box.Y - (size * 0.5f)
                && gap > -size * 0.5f && gap < size * 1.5f;
            if (!sameLine)
            {
                Close();
                box = quad.Rect;
                tint = quad.Tint;
            }
            else
            {
                float top = Math.Min(box.Y, quad.Rect.Y);
                box = new UiRect(box.X, top, quad.Rect.Right - box.X, Math.Max(box.Bottom, quad.Rect.Bottom) - top);
            }

            text.Append(letter);
        }

        Close();
        return lines;

        void Close()
        {
            if (text.Length > 0)
            {
                Line line = new(text.ToString(), box, tint);
                lines.RemoveAll(l => l.Text == line.Text
                    && Math.Abs(l.Rect.X - line.Rect.X) <= OutlinePixels && Math.Abs(l.Rect.Y - line.Rect.Y) <= OutlinePixels);
                lines.Add(line);
                text.Clear();
            }
        }
    }

    // A text as Lines gives it.
    public static string Squeeze(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    private Dictionary<Vector4, char> LearnLetters()
    {
        Dictionary<Vector4, char> known = [];
        float before = _batch.TextScale;
        foreach (UiTextStyle style in Enum.GetValues<UiTextStyle>())
        {
            for (float scale = SmallestScale; scale <= LargestScale; scale += ScaleStep)
            {
                _batch.BeginFrame(_width, _height, _batch.UnitScale);
                _batch.TextScale = scale;
                foreach (char[] part in Letters.Chunk(24))
                {
                    int start = _batch.QuadCount;
                    _late.Call(_batch, "Text", part, Vector2.Zero, style, UiColor.White);
                    List<Quad> drawn = Copy(_batch, start);
                    for (int i = 0; i < drawn.Count && drawn.Count == part.Length; i++)
                    {
                        known.TryAdd(drawn[i].Uv, part[i]);
                    }
                }
            }
        }

        _batch.TextScale = before;
        Assert.True(known.Count > 0, $"{_late.Id}: no letter could be read from the screen layer");
        return known;
    }

    private static List<Quad> Copy(UiBatch batch, int first)
    {
        List<Quad> quads = [];
        ReadOnlySpan<UiVertex> vertices = batch.Vertices;
        foreach (UiDrawCommand command in batch.Commands)
        {
            for (int index = command.FirstIndex; index < command.FirstIndex + command.IndexCount; index += 6)
            {
                int quad = index / 6;
                if (quad < first)
                {
                    continue;
                }

                ReadOnlySpan<UiVertex> corners = vertices.Slice(quad * 4, 4);
                float left = corners[0].X, top = corners[0].Y, right = left, bottom = top;
                float u0 = corners[0].U, v0 = corners[0].V, u1 = u0, v1 = v0;
                foreach (UiVertex corner in corners)
                {
                    (left, right) = (Math.Min(left, corner.X), Math.Max(right, corner.X));
                    (top, bottom) = (Math.Min(top, corner.Y), Math.Max(bottom, corner.Y));
                    (u0, u1) = (Math.Min(u0, corner.U), Math.Max(u1, corner.U));
                    (v0, v1) = (Math.Min(v0, corner.V), Math.Max(v1, corner.V));
                }

                uint tint = corners[0].Tint;
                quads.Add(new Quad(command.Page, new UiRect(left, top, right - left, bottom - top), new Vector4(u0, v0, u1, v1),
                    new UiColor((byte)tint, (byte)(tint >> 8), (byte)(tint >> 16), (byte)(tint >> 24)), UiVertexMode.Base(corners[0].Mode)));
            }
        }

        return quads;
    }

    internal readonly record struct Quad(UiPage Page, UiRect Rect, Vector4 Uv, UiColor Tint, uint Mode);

    internal readonly record struct Piece(string Name, UiPage Page, UiRect Rect, UiColor Tint);

    internal readonly record struct Line(string Text, UiRect Rect, UiColor Tint);
}
