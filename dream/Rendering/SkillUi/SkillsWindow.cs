using Dream.Multiplayer.Protocol;
using Dream.Rendering.Ui;
using Dream.Rendering.Ui.Panels;
using Dream.Simulation.Inventory;
using OpenTK.Mathematics;

namespace Dream.Rendering.SkillUi;

// The window of skills and consumables, at the left edge so that the bag and the character window fit beside it.
// The HUD calls it: TakeDrop before the bag's window, which takes any drop; Build after the chat; BuildGhost
// after the bar. Allocates nothing per frame.
public static class SkillsWindow
{
    // In window units. Rows instead of cells for the consumables, so that each has room for its name.
    private const float RowLeft = 15f;
    private const float RowWidth = 160f;
    private const float SkillTop = 44f;
    private const float SkillPitch = 15f;
    private const float HeadingTop = 211f;
    private const float HeadingHeight = 10f;
    private const float BagTop = 222f;
    private const float BagPitch = 9.75f;
    private const float DetailsTop = 304f;
    private const float DetailsLine = 13f;
    private const float DetailsIcon = 24f;
    private const int DescriptionLines = 4;
    private const float GhostUnits = 18f;

    private const float NameUnits = 9.5f;
    private const float SmallUnits = 8f;

    // Widget ids, and drag payloads clear of the bag's cells and wells.
    private const int IdBase = 0x00C0_0000;
    private const int IdSkill = IdBase + 0x100;
    private const int IdItem = IdBase + 0x200;
    private const int IdClose = IdBase + 0x300;
    private const int SkillPayload = 1000;
    private const int ItemPayload = 1100;

    private static readonly UiColor Lit = new(0x7A, 0x5C, 0x32, 90);
    private static readonly UiColor Rim = new(0xD8, 0xB4, 0x5A, 255);
    private static readonly UiColor ManaColor = new(0x8F, 0xB4, 0xF0, 255);

    [ThreadStatic]
    private static SkillsWindowState? _current;

    // Set by the scene each frame. With none, or a closed one, nothing is drawn and no drop binds.
    public static SkillsWindowState? Current
    {
        get => _current;
        set => _current = value;
    }

    // Whether a drag with this payload came out of this window.
    internal static bool Owns(int payload) => payload is >= SkillPayload and < ItemPayload + 100;

    // A drag out of this window released over a quickbar tile asks for that binding.
    public static void TakeDrop(IUiInput i, in UiLayout l)
    {
        if (_current is not { } state)
        {
            return;
        }

        state.Hosted = true;
        int payload = i.ActiveDragPayload;
        if (!Owns(payload) || !i.TryEndDrag(out _, out Vector2 drop))
        {
            return;
        }

        SkillsEntry? dragged = state.Dragged;
        state.Dragged = null;
        int slot = TileAt(in l, drop);
        if (state.IsOpen && dragged is not null && state.DragPayload == payload && slot >= 0)
        {
            ClassicHud.Intents?.Enqueue(new QuickbarBindIntent(slot, dragged.Kind, dragged.Key));
        }
    }

    public static void Build(IUiCanvas c, IUiInput i, HudView v, in UiLayout l, UiSpriteTable s)
    {
        if (_current is not { IsOpen: true } state)
        {
            return;
        }

        SkillRows rows = state.Rows;
        rows.Refresh(v.Inventory);
        UiRect win = new(0f, 0f, UiLayout.WindowWidthUnits * l.Scale, UiLayout.WindowHeightUnits * l.Scale);
        i.Hovered(IdBase, win);

        InventoryWindow.DrawFrame(c, s, in l, win, inventoryKind: true);
        for (int n = 0; n < rows.Skills.Count; n++)
        {
            Take(c, i, state, rows.Skills[n], SkillRect(in l, win, n), IdSkill + n, SkillPayload + n);
        }

        for (int n = 0; n < rows.Consumables.Count; n++)
        {
            Take(c, i, state, rows.Consumables[n], BagRect(in l, win, n), IdItem + n, ItemPayload + n);
        }

        UiText.PutCentered(
            c, l.FromUnits(win, 34f, 12f, 120f, InventoryWindow.TitleStripUnits), "Skills",
            UiText.For(in l, SmallUnits, InventoryWindow.TitleStripUnits, UiTextFace.Title), ItemTierStyle.Title,
            UiText.ShadowPx(in l));

        for (int n = 0; n < rows.Skills.Count; n++)
        {
            DrawSkill(c, in l, s, rows.Skills[n], SkillRect(in l, win, n));
        }

        UiRect heading = l.FromUnits(win, RowLeft, HeadingTop, RowWidth, HeadingHeight);
        UiText.PutCentered(c, heading, "Consumables", TextFor(in l, SmallUnits, HeadingHeight), ItemTierStyle.Dim, UiText.ShadowPx(in l));
        if (rows.Consumables.Count == 0)
        {
            Line(c, in l, l.FromUnits(win, RowLeft, BagTop, RowWidth, DetailsLine), "No consumables in your bag.", SmallUnits, ItemTierStyle.Dim);
        }

        for (int n = 0; n < rows.Consumables.Count; n++)
        {
            DrawConsumable(c, in l, s, rows.Consumables[n], BagRect(in l, win, n));
        }

        // The one under the pointer is the last pointed at by now.
        SkillsEntry? shown = rows.Find(state.Pointed.Kind, state.Pointed.Key)
            ?? (rows.Skills.Count > 0 ? rows.Skills[0] : null);
        if (shown is not null)
        {
            DrawDetails(c, in l, win, s, shown);
        }

        DrawClose(c, i, in l, win, s, state);
    }

    // The dragged icon at the pointer, and a rim on the tile it would land on.
    public static void BuildGhost(IUiCanvas c, IUiInput i, in UiLayout l, UiSpriteTable s)
    {
        if (_current is not { IsOpen: true, Dragged: { } dragged } state || i.ActiveDragPayload != state.DragPayload)
        {
            return;
        }

        Vector2 p = i.Pointer.Position;
        if (!float.IsFinite(p.X) || !float.IsFinite(p.Y))
        {
            return;
        }

        int slot = TileAt(in l, p);
        if (slot >= 0)
        {
            UiRect r = QuickbarPanel.TileRect(in l, slot);
            float t = MathF.Max(1f, MathF.Round(l.Scale * 0.5f));
            c.Solid(new UiRect(r.X, r.Y, r.W, t), Rim);
            c.Solid(new UiRect(r.X, r.Bottom - t, r.W, t), Rim);
            c.Solid(new UiRect(r.X, r.Y + t, t, r.H - (2f * t)), Rim);
            c.Solid(new UiRect(r.Right - t, r.Y + t, t, r.H - (2f * t)), Rim);
        }

        float edge = GhostUnits * l.Scale;
        DrawIcon(c, in l, s, dragged, new UiRect(p.X - (edge * 0.5f), p.Y - (edge * 0.5f), edge, edge), GhostUnits);
    }

    private static UiRect SkillRect(in UiLayout l, UiRect win, int n) =>
        l.FromUnits(win, RowLeft, SkillTop + (n * SkillPitch), RowWidth, SkillPitch);

    private static UiRect BagRect(in UiLayout l, UiRect win, int n) =>
        l.FromUnits(win, RowLeft, BagTop + (n * BagPitch), RowWidth, BagPitch);

    private static int TileAt(in UiLayout l, Vector2 p)
    {
        for (int slot = 0; slot < InventoryConstants.QuickbarSlots; slot++)
        {
            if (QuickbarPanel.TileRect(in l, slot).Contains(p))
            {
                return slot;
            }
        }

        return -1;
    }

    // The input of one row: it is lit and remembered under the pointer, and starts a drag.
    private static void Take(IUiCanvas c, IUiInput i, SkillsWindowState state, SkillsEntry entry, UiRect row, int id, int payload)
    {
        if (i.Hovered(id, row))
        {
            state.Pointed = (entry.Kind, entry.Key);
            c.Solid(row, Lit);
        }

        if (i.BeginDrag(id, row, payload))
        {
            state.Dragged = entry;
            state.DragPayload = payload;
        }
    }

    // icon | name | mana | cooldown
    private static void DrawSkill(IUiCanvas c, in UiLayout l, UiSpriteTable s, SkillsEntry entry, UiRect row)
    {
        float u = l.Scale;
        DrawIcon(c, in l, s, entry, new UiRect(row.X, row.Y + (0.5f * u), 14f * u, 14f * u), SkillPitch);
        Line(c, in l, new UiRect(row.X + (17f * u), row.Y, 89f * u, row.H), entry.Name, NameUnits, ItemTierStyle.Body);
        Right(c, in l, new UiRect(row.X + (107f * u), row.Y, 19f * u, row.H), entry.Number, ManaColor);
        Right(c, in l, new UiRect(row.X + (127f * u), row.Y, 33f * u, row.H), entry.Cooldown, ItemTierStyle.Dim);
    }

    // icon | name | number
    private static void DrawConsumable(IUiCanvas c, in UiLayout l, UiSpriteTable s, SkillsEntry entry, UiRect row)
    {
        float u = l.Scale;
        DrawIcon(c, in l, s, entry, new UiRect(row.X, row.Y, row.H, row.H), BagPitch);
        Line(c, in l, new UiRect(row.X + (12f * u), row.Y, 130f * u, row.H), entry.Name, SmallUnits, ItemTierStyle.Body);
        Right(c, in l, new UiRect(row.X + (143f * u), row.Y, 17f * u, row.H), entry.Number, ItemTierStyle.Title);
    }

    private static void DrawDetails(IUiCanvas c, in UiLayout l, UiRect win, UiSpriteTable s, SkillsEntry entry)
    {
        float beside = DetailsIcon + 4f;
        DrawIcon(c, in l, s, entry, l.FromUnits(win, RowLeft, DetailsTop + 1f, DetailsIcon, DetailsIcon), DetailsIcon);
        Line(c, in l, DetailRect(in l, win, beside, 0), entry.Name, NameUnits, ItemTierStyle.Title);
        Line(c, in l, DetailRect(in l, win, beside, 1), entry.Summary, SmallUnits, ItemTierStyle.Bonus);
        int line = 2;
        if (entry.Range.Length > 0)
        {
            Line(c, in l, DetailRect(in l, win, 0f, line++), entry.Range, SmallUnits, ItemTierStyle.Bonus);
        }

        // Broken at spaces as the width asks, without making strings.
        UiSizedText t = TextFor(in l, SmallUnits, DetailsLine);
        ReadOnlySpan<char> rest = entry.Description;
        for (int n = 0; n < DescriptionLines && rest.Length > 0; n++)
        {
            UiRect r = DetailRect(in l, win, 0f, line++);
            int length = UiText.FitLength(c, rest, in t, r.W);
            if (length < rest.Length)
            {
                int space = rest[..(length + 1)].LastIndexOf(' ');
                length = space > 0 ? space : Math.Max(1, length);
            }

            UiText.Put(c, rest[..length], new Vector2(r.X, UiText.TextY(r, in t)), in t, ItemTierStyle.Body, UiText.ShadowPx(in l));
            rest = rest[length..].TrimStart();
        }
    }

    private static UiRect DetailRect(in UiLayout l, UiRect win, float indent, int line) =>
        l.FromUnits(win, RowLeft + indent, DetailsTop + (line * DetailsLine), RowWidth - indent, DetailsLine);

    private static void DrawClose(IUiCanvas c, IUiInput i, in UiLayout l, UiRect win, UiSpriteTable s, SkillsWindowState state)
    {
        UiRect r = l.FromUnits(win, 19f, 395f, 24f, 24f);
        bool hovered = i.Hovered(IdClose, r);
        if (s.TryGet(hovered ? UiSpriteNames.ButtonHover : UiSpriteNames.ButtonNormal, out UiSprite plate))
        {
            c.Sprite(plate, r, UiColor.White);
        }

        if (s.TryGet(hovered ? UiSpriteNames.GlyphCloseHover : UiSpriteNames.GlyphCloseNormal, out UiSprite glyph))
        {
            c.Sprite(glyph, l.FromUnits(win, 22f, 398f, 18f, 18f), UiColor.White);
        }

        if (i.Button(IdClose, r))
        {
            state.IsOpen = false;
        }
    }

    // The sprite as large as the box allows, aspect kept; two letters without one.
    private static void DrawIcon(IUiCanvas c, in UiLayout l, UiSpriteTable s, SkillsEntry entry, UiRect box, float boxUnits)
    {
        if (s.TryGet(entry.Icon, out UiSprite icon) && icon.W > 0 && icon.H > 0)
        {
            float scale = MathF.Min(box.W / icon.W, box.H / icon.H);
            float w = icon.W * scale;
            float h = icon.H * scale;
            c.Sprite(icon, new UiRect(box.X + ((box.W - w) * 0.5f), box.Y + ((box.H - h) * 0.5f), w, h), UiColor.White);
            return;
        }

        UiSizedText t = TextFor(in l, SmallUnits, boxUnits);
        // Two letters may be wider than a small box: they reach into the gap beside it rather than being cut.
        float wide = MathF.Max(box.W, UiText.Measure(c, entry.Initials, in t));
        UiText.PutCentered(
            c, new UiRect(box.X + ((box.W - wide) * 0.5f), box.Y, wide, box.H), entry.Initials, in t,
            ItemTierStyle.Title, UiText.ShadowPx(in l));
    }

    // About units tall, never taller than the line it stands in. Rows here are lower than the 13 px bake at small
    // scales, so unlike UiText.For this goes under it.
    private static UiSizedText TextFor(in UiLayout l, float units, float lineUnits) =>
        Sized(MathF.Min(MathF.Max(UiFontSetup.BodyPixels, MathF.Round(units * l.Scale)), MathF.Floor(lineUnits * l.Scale)));

    private static UiSizedText Sized(float px)
    {
        UiTextStyle style = px < UiText.PixelLargeFromPx ? UiTextStyle.Body : UiTextStyle.BodyLarge;
        return new UiSizedText(style, px / UiText.BakePixels(style), px);
    }

    // TextFor, shrunk to the width down to 8 u, and cut only past that.
    private static UiSizedText Fitting(IUiCanvas c, in UiLayout l, UiRect r, ReadOnlySpan<char> text, float units)
    {
        UiSizedText t = TextFor(in l, units, r.H / l.Scale);
        float width = UiText.Measure(c, text, in t);
        float floor = MathF.Max(UiText.MinPx, MathF.Ceiling(SmallUnits * l.Scale));
        return width <= r.W ? t : Sized(MathF.Max(floor, MathF.Floor(t.Px * r.W / width)));
    }

    private static void Line(IUiCanvas c, in UiLayout l, UiRect r, string text, float units, UiColor color) =>
        UiText.PutLeft(c, r, 0f, text, Fitting(c, in l, r, text, units), color, UiText.ShadowPx(in l));

    private static void Right(IUiCanvas c, in UiLayout l, UiRect r, string text, UiColor color) =>
        UiText.PutRight(c, r, 0f, text, Fitting(c, in l, r, text, SmallUnits), color, UiText.ShadowPx(in l));
}
