using Dream.Rendering.Hud;
using Dream.Simulation.Combat;
using OpenTK.Mathematics;

namespace Dream.Rendering.Ui.Panels;

// Floating combat text drawn from the damage atlas (digits, plus and the letters of Miss; two-channel
// mask: R fill, G rim). Reads HudView.CombatText, whose states carry ScreenAnchor and FigurePixels
// already projected by the renderer. Motion per number: it pops and settles within 0.15 s, rises one
// figure height on an ease-out curve and fades over the second half of 1.4 s. Hits spread sideways
// into lanes. The newest number is drawn last (on top), and within one target an older number is held
// far enough above the next newer one that little of it is covered. Allocates nothing: the draw order
// and positions live on the stack.
public static class CombatTextPanel
{
    // More numbers than this in one frame are not drawn (the system pools 150, 12 per target).
    public const int MaxDrawn = 256;

    // The digit sprites (and plus) are 48 x 64 texels with a monospaced advance of 44 texels. The
    // letters are 44 texels high, cut at the same scale, and advance by their own width.
    private const float AdvanceOverHeight = 44f / 64f;
    private const float WidthOverHeight = 48f / 64f;
    private const float LetterOverHeight = 44f / 64f;

    // An older number's baseline stands at least this far above the next newer one's: the first in its
    // own height, or the newer number's height less the second.
    private const float PitchOverHeight = 0.8f;
    private const float CoverOverHeight = 0.2f;

    private static readonly UiColor RegularFill = new(0xFD, 0xB4, 0x42, 255);
    private static readonly UiColor RegularRim = new(0x4A, 0x18, 0x00, 255);
    private static readonly UiColor CriticalFill = new(0x0A, 0x9A, 0xFE, 255);
    private static readonly UiColor CriticalRim = new(0x00, 0x17, 0x50, 255);
    private static readonly UiColor IncomingFill = new(0xFF, 0x00, 0x00, 255);
    private static readonly UiColor IncomingRim = new(0x40, 0x00, 0x00, 255);

    public static void Build(IUiCanvas c, HudView v, in UiLayout l, UiSpriteTable s)
    {
        IReadOnlyList<FloatingCombatTextRenderState> states = v.CombatText;
        int count = Math.Min(states.Count, MaxDrawn);
        if (count == 0 || !s.TryGet(UiSpriteNames.Digit(0), out _))
        {
            return;
        }

        // Indices by spawn order, oldest first (insertion sort: the list is short and nearly sorted).
        Span<int> order = stackalloc int[MaxDrawn];
        for (int i = 0; i < count; i++)
        {
            long spawn = states[i].SpawnOrder;
            int j = i;
            while (j > 0 && states[order[j - 1]].SpawnOrder > spawn)
            {
                order[j] = order[j - 1];
                j--;
            }

            order[j] = i;
        }

        float pixelScale = l.ViewportHeight / FloatingCombatTextMotion.ClassicReferenceHeight;

        // Newest to oldest: where each number's baseline sits after the pitch guard.
        Span<float> baseline = stackalloc float[MaxDrawn];
        Span<float> heights = stackalloc float[MaxDrawn];
        for (int k = count - 1; k >= 0; k--)
        {
            FloatingCombatTextRenderState state = states[order[k]];
            float fill = FloatingCombatTextMotion.ClassicFillPixels(state.AgeSeconds, state.Kind) * pixelScale * state.SizeFactor;
            float figure = state.FigurePixels > 0f
                ? state.FigurePixels
                : FloatingCombatTextMotion.ClassicReferenceFigurePixels * pixelScale;
            float y = state.ScreenAnchor.Y - FloatingCombatTextMotion.ClassicRisePixels(state.AgeSeconds, figure);
            for (int j = k + 1; j < count; j++)
            {
                if (states[order[j]].TargetId == state.TargetId)
                {
                    float limit = baseline[j] - Math.Max(PitchOverHeight * fill, heights[j] - (CoverOverHeight * fill));
                    if (y > limit)
                    {
                        y = limit;
                    }

                    break;
                }
            }

            baseline[k] = y;
            heights[k] = fill;
        }

        // Oldest to newest: the newest is drawn last, on top.
        for (int k = 0; k < count; k++)
        {
            FloatingCombatTextRenderState state = states[order[k]];
            float alpha = FloatingCombatTextMotion.ClassicAlpha(state.AgeSeconds);
            if (alpha <= 0f)
            {
                continue;
            }

            DrawNumber(c, s, state, heights[k], baseline[k], pixelScale, (byte)MathF.Round(alpha * 255f));
        }
    }

    private static void DrawNumber(IUiCanvas c, UiSpriteTable s, in FloatingCombatTextRenderState state, float height, float baseline, float pixelScale, byte alpha)
    {
        string text = state.Text;
        float width = 0f;
        float overhang = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            if (TryGetGlyph(s, text[i], height, out _, out float glyphWidth, out _, out float advance))
            {
                width += advance;
                overhang = glyphWidth - advance;
            }
        }

        if (width <= 0f || height < 1f)
        {
            return;
        }

        GetColors(state, out UiColor fill, out UiColor rim);
        fill = fill.WithAlpha(alpha);
        rim = rim.WithAlpha(alpha);

        float x = state.ScreenAnchor.X + (Lane(state.SpawnOrder) * FloatingCombatTextMotion.ClassicLanePixels * pixelScale)
            - ((width + overhang) * 0.5f);

        for (int i = 0; i < text.Length; i++)
        {
            if (TryGetGlyph(s, text[i], height, out UiSprite sprite, out float glyphWidth, out float glyphHeight, out float advance))
            {
                c.MaskGlyph(sprite, new UiRect(x, baseline - glyphHeight, glyphWidth, glyphHeight), fill, rim);
                x += advance;
            }
        }
    }

    // The sprite of a character and its size beside digits of the given height. False: nothing to draw.
    private static bool TryGetGlyph(UiSpriteTable s, char ch, float height, out UiSprite sprite, out float width, out float glyphHeight, out float advance)
    {
        string? name = ch switch
        {
            >= '0' and <= '9' => UiSpriteNames.Digit(ch - '0'),
            '+' => UiSpriteNames.DamagePlus,
            'M' => UiSpriteNames.DamageMissM,
            'i' => UiSpriteNames.DamageMissI,
            's' => UiSpriteNames.DamageMissS,
            _ => null
        };

        sprite = default;
        width = glyphHeight = advance = 0f;
        if (name is null || !s.TryGet(name, out sprite))
        {
            return false;
        }

        if (ch is 'M' or 'i' or 's')
        {
            glyphHeight = height * LetterOverHeight;
            width = glyphHeight * sprite.W / sprite.H;
            advance = width;
        }
        else
        {
            glyphHeight = height;
            width = height * WidthOverHeight;
            advance = height * AdvanceOverHeight;
        }

        return true;
    }

    // Sideways place of a number in lane widths, so that hits in a row spread around the anchor.
    private static float Lane(long spawnOrder) => ((((spawnOrder - 1) % 5) + 5) % 5) switch
    {
        1 => -1f,
        2 => 1f,
        3 => -0.5f,
        4 => 0.5f,
        _ => 0f
    };

    private static void GetColors(in FloatingCombatTextRenderState state, out UiColor fill, out UiColor rim)
    {
        switch (state.Kind)
        {
            case FloatingCombatTextKind.Regular:
                fill = RegularFill;
                rim = RegularRim;
                break;
            case FloatingCombatTextKind.Critical:
                fill = CriticalFill;
                rim = CriticalRim;
                break;
            case FloatingCombatTextKind.Incoming:
                fill = IncomingFill;
                rim = IncomingRim;
                break;
            default:
                Vector4 color = state.Style.Color;
                fill = new UiColor(ToByte(color.X), ToByte(color.Y), ToByte(color.Z), 255);
                rim = new UiColor((byte)(fill.R / 4), (byte)(fill.G / 4), (byte)(fill.B / 4), 255);
                break;
        }
    }

    private static byte ToByte(float channel) => (byte)MathF.Round(Math.Clamp(channel, 0f, 1f) * 255f);
}
