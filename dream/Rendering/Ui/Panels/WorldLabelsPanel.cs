using Dream.Rendering.Actors;
using OpenTK.Mathematics;

namespace Dream.Rendering.Ui.Panels;

// Labels over the world: actor plates (name, level and health bar), NPC labels and loot labels, placed in one
// pass so that none covers another. Screen is the anchor: a plate stands on it, a clickable label hangs from
// it. Strings come from the server, so they are passed as spans and clipped.
public static class WorldLabelsPanel
{
    public const float MaxWidthUnits = 100f;

    // Labels draw first, under every other panel, so they must never use up the batch: at most this
    // many, and none once less than ReserveQuads is left for the bar, windows, notices and numbers.
    public const int MaxLabels = 24;
    public const int ReserveQuads = 4096;

    // The health bar, dark border included.
    public const float BarWidthUnits = 28f;
    public const float BarHeightUnits = 3f;

    private static readonly UiColor NameColor = new(0xF8, 0xF4, 0xE8, 255);
    private static readonly UiColor EnemyColor = new(0xE8, 0x5C, 0x4C, 255);
    private static readonly UiColor PlayerColor = new(0x74, 0xB0, 0xF4, 255);
    private static readonly UiColor HintColor = new(0xF5, 0xDD, 0xA5, 255);
    private static readonly UiColor BarBorder = new(0x05, 0x03, 0x03, 255);
    private static readonly UiColor BarTrough = new(0x12, 0x0D, 0x0C, 255);
    private static readonly UiColor LootPlate = new(0x08, 0x05, 0x04, 190);

    // Widget ids of the clickable labels (a label is IdLabel + its place in the list).
    internal const int IdLabel = InventoryWindow.IdBase + 0x700;

    private static readonly UiColor HoverFill = new(0xF5, 0xDD, 0xA5, 46);

    // Without input every label is plain text.
    public static void Build(IUiCanvas c, HudView v, in UiLayout l) => Build(c, null, v, l, null);

    // A label with a click (ground item, NPC) is also a button: a click sends its pick to the actions.
    public static void Build(IUiCanvas c, IUiInput? i, HudView v, in UiLayout l, IHudActions? a)
    {
        v.HoveredLabel = default;
        v.ClearLabelledItems();
        bool live = i is not null && a is not null && !InventoryUiState.Current.ModalOpen;
        // Labels are built first, under the bar and the windows, and neither a window frame nor the
        // bar's art registers a widget of its own everywhere it covers, so a click on an opaque but
        // widget-less part of the HUD would reach a label behind it. While the pointer is over the HUD
        // the labels take no hover or click. This is the same rule the click-to-move gate uses, so a
        // point is either world or HUD for both: the status bar counts whether the inventory is open or
        // not (with it closed the satchel and the quickbar tiles register nothing, so a ground item or
        // an NPC projecting into the bottom strip was otherwise clickable through the bar's art).
        if (live && ClassicHudHitTest.Over(in l, v.InventoryOpen, i!.Pointer.Position))
        {
            live = false;
        }

        IReadOnlyList<HudWorldLabel> labels = v.Labels;
        float maxWidth = MaxWidthUnits * l.Scale;
        float lineH = PanelText.Height(c, UiTextStyle.Body);
        // The leading between lines and boxes, the halo and the box padding were a baked 1 or 2 px:
        // at ui_scale 4 the halo under 38 px glyphs read as a scratch and the lines sat on each other.
        float hair = UiText.ShadowPx(in l);
        float barW = MathF.Round(BarWidthUnits * l.Scale);
        float barH = MathF.Round(BarHeightUnits * l.Scale);
        float spaceW = c.MeasureText(" ", UiTextStyle.Body);
        ReadOnlySpan<char> pickUp = WorldEntityRenderer.PickUpHint;
        float pickUpW = c.MeasureText(pickUp[..PanelText.FitLength(c, pickUp, UiTextStyle.Body, maxWidth)], UiTextStyle.Body);
        Span<UiRect> placed = stackalloc UiRect[MaxLabels];
        Span<char> levelled = stackalloc char[128];
        int placedCount = 0;
        // Clickable labels are placed first, then the plates, each group in the list's order. A plate comes, goes
        // and grows with hover, so it moves up past a label and never moves something the player clicks.
        for (int n = 0; n < 2 * labels.Count && placedCount < MaxLabels; n++)
        {
            if (c.QuadHeadroom < ReserveQuads)
            {
                break;
            }

            HudWorldLabel label = labels[n % labels.Count];
            bool clickable = label.Click.Kind != HudLabelClickKind.None;
            if (clickable != (n < labels.Count))
            {
                continue;
            }

            float x = label.Screen.X;
            float y = label.Screen.Y;
            if (!float.IsFinite(x) || !float.IsFinite(y) ||
                x < -maxWidth || x > l.ViewportWidth + maxWidth || y < -lineH * 2f || y > l.ViewportHeight)
            {
                continue;
            }

            HudLabelClickKind kind = label.Click.Kind;
            bool loot = kind == HudLabelClickKind.PickUpGround;
            scoped ReadOnlySpan<char> name = string.IsNullOrEmpty(label.Name) ? default : label.Name.AsSpan();
            if (label.Level > 0 && !name.IsEmpty)
            {
                name = levelled[..WriteWithLevel(c, name, label.Level, maxWidth, levelled)];
            }
            else
            {
                name = name[..PanelText.FitLength(c, name, UiTextStyle.Body, maxWidth)];
            }

            ReadOnlySpan<char> hint = string.IsNullOrEmpty(label.Hint) ? default : label.Hint.AsSpan();
            hint = hint[..PanelText.FitLength(c, hint, UiTextStyle.Body, maxWidth)];
            bool bar = kind == HudLabelClickKind.None && label.BarFill.HasValue;
            if (name.IsEmpty && hint.IsEmpty && !bar)
            {
                continue;
            }

            float nameW = c.MeasureText(name, UiTextStyle.Body);
            float hintW = c.MeasureText(hint, UiTextStyle.Body);
            float gapW = name.IsEmpty || hint.IsEmpty ? 0f : spaceW;
            float width;
            float height;
            if (loot)
            {
                width = nameW + gapW + hintW;
                height = lineH;
            }
            else
            {
                width = MathF.Max(MathF.Max(nameW, hintW), bar ? barW : 0f);
                height = name.IsEmpty ? 0f : lineH;
                height += hint.IsEmpty ? 0f : lineH + (height > 0f ? hair : 0f);
                height += bar ? barH + (height > 0f ? hair : 0f) : 0f;
            }

            // The box covers all that is drawn, halo and plate padding included. A clickable label's text
            // starts at the anchor; an actor's plate ends there.
            float padX = kind == HudLabelClickKind.None ? hair : 2f * hair;
            float top = kind == HudLabelClickKind.None ? y - height - (2f * hair) : y - hair;
            UiRect box = new(x - (width * 0.5f) - padX, top, width + (2f * padX), height + (2f * hair));
            // The hint follows the hovered item, so a free item's label is placed with room for it, shown or not.
            // A label that grew on hover could be moved off the pointer, lose the hint and drop back, over and over.
            // A claimed item never gets the hint.
            UiRect room = box;
            if (loot && !label.Dim)
            {
                float roomW = nameW + (name.IsEmpty ? 0f : spaceW) + pickUpW;
                room = box with { X = x - (roomW * 0.5f) - padX, W = roomW + (2f * padX) };
            }

            room = MoveClear(room, placed[..placedCount], hair);
            placed[placedCount++] = room;
            // Only the text shown is drawn and clickable, centred in that room.
            box = box with { Y = room.Y };

            if (loot && box.Right > 0f && box.X < l.ViewportWidth && box.Bottom > 0f && box.Y < l.ViewportHeight)
            {
                v.MarkItemLabelled(label.Click.Id);
            }

            if (loot && i is not null)
            {
                c.Solid(box, LootPlate);
            }

            if (live && kind != HudLabelClickKind.None)
            {
                // BH-INPUT-1: the label's id is what it picks up or talks to, not its place in the
                // list. The list is rebuilt every projection (players, then enemies, then economy)
                // and holds only the labels that project on screen, so the index of a standing
                // ground item changes whenever an unrelated actor appears or leaves — several
                // times a second in a fight. With a position id that silently dropped the click,
                // and, where the de-overlap pass moves a second label into the first's place
                // under the pointer, picked up the wrong item or talked to the wrong NPC. The id
                // carries the click target, so a renumber now always drops the click.
                int id = HudWidgetId.Of(IdLabel + (int)kind, label.Click.Id);
                if (i!.Hovered(id, box))
                {
                    c.Solid(box, HoverFill);
                    v.HoveredLabel = label.Click;
                }

                if (i.Button(id, box))
                {
                    if (loot)
                    {
                        a!.PickUpGround(label.Click.Id);
                    }
                    else if (label.Click.Id is >= int.MinValue and <= int.MaxValue)
                    {
                        a!.InteractNpc((int)label.Click.Id);
                    }
                }
            }

            UiColor relation = RelationColor(label.Relation);
            UiColor nameColor = label.Dim && kind != HudLabelClickKind.None
                ? ItemTierStyle.Dim
                : loot ? ItemTierStyle.ColorOf(label.Tier) : relation;
            float textY = box.Y + hair;
            if (loot)
            {
                float left = x - (width * 0.5f);
                if (!name.IsEmpty)
                {
                    PanelText.HaloCentred(c, name, left + (nameW * 0.5f), textY, UiTextStyle.Body, nameColor, hair);
                }

                if (!hint.IsEmpty)
                {
                    UiColor hintColor = label.Dim ? ItemTierStyle.Dim : HintColor;
                    PanelText.HaloCentred(c, hint, left + nameW + gapW + (hintW * 0.5f), textY, UiTextStyle.Body, hintColor, hair);
                }

                continue;
            }

            if (!name.IsEmpty)
            {
                PanelText.HaloCentred(c, name, x, textY, UiTextStyle.Body, nameColor, hair);
                textY += lineH + hair;
            }

            if (!hint.IsEmpty)
            {
                PanelText.HaloCentred(c, hint, x, textY, UiTextStyle.Body, HintColor, hair);
                textY += lineH + hair;
            }

            if (bar)
            {
                UiRect r = new(MathF.Round(x - (barW * 0.5f)), MathF.Round(box.Bottom - hair - barH), barW, barH);
                DrawBar(c, r, label.BarFill!.Value, label.BarTrail, relation, MathF.Max(1f, MathF.Round(l.Scale * 0.5f)));
            }
        }
    }

    private static UiColor RelationColor(HoverDisposition relation) => relation switch
    {
        HoverDisposition.Hostile => EnemyColor,
        HoverDisposition.Friendly or HoverDisposition.Party => PlayerColor,
        _ => NameColor
    };

    // Writes the name, cut to what the level leaves of maxWidth, then " Lv n". Returns the length written.
    private static int WriteWithLevel(IUiCanvas c, ReadOnlySpan<char> name, int level, float maxWidth, Span<char> buffer)
    {
        const string Prefix = " Lv ";
        Span<char> suffix = stackalloc char[16];
        Prefix.CopyTo(suffix);
        PanelText.TryWriteInt(suffix[Prefix.Length..], level, out int digits);
        suffix = suffix[..(Prefix.Length + digits)];

        float room = MathF.Max(0f, maxWidth - c.MeasureText(suffix, UiTextStyle.Body));
        name = name[..Math.Min(name.Length, buffer.Length - suffix.Length)];
        name = name[..PanelText.FitLength(c, name, UiTextStyle.Body, room)];
        name.CopyTo(buffer);
        suffix.CopyTo(buffer[name.Length..]);
        return name.Length + suffix.Length;
    }

    // Moves the box up until it is clear of every placed one. It only ever moves up, so it passes each placed
    // box at most once, never ends below where it started, and may end above the top of the window.
    private static UiRect MoveClear(UiRect box, ReadOnlySpan<UiRect> placed, float gap)
    {
        bool moved = true;
        while (moved)
        {
            moved = false;
            foreach (UiRect o in placed)
            {
                if (box.X < o.Right && o.X < box.Right && box.Y < o.Bottom && o.Y < box.Bottom)
                {
                    box = box with { Y = o.Y - box.H - gap };
                    moved = true;
                }
            }
        }

        return box;
    }

    // Dark border, trough, the paler trail of the health just lost, then what is left.
    private static void DrawBar(IUiCanvas c, UiRect r, float fill, float trail, UiColor color, float edge)
    {
        c.Solid(r, BarBorder);
        UiRect well = new(r.X + edge, r.Y + edge, MathF.Max(0f, r.W - (2f * edge)), MathF.Max(0f, r.H - (2f * edge)));
        c.Solid(well, BarTrough);
        float filled = MathF.Round(well.W * Fraction(fill));
        float trailed = MathF.Round(well.W * Fraction(trail));
        if (trailed > filled)
        {
            c.Solid(new UiRect(well.X + filled, well.Y, trailed - filled, well.H), Paler(color));
        }

        if (filled > 0f)
        {
            c.Solid(new UiRect(well.X, well.Y, filled, well.H), color);
        }
    }

    private static float Fraction(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;

    // Halfway to white.
    private static UiColor Paler(UiColor c) => new((byte)((c.R + 255) / 2), (byte)((c.G + 255) / 2), (byte)((c.B + 255) / 2), c.A);
}
