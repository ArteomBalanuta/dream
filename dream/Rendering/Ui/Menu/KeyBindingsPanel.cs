using Dream.Client.CameraControl;
using Dream.Client.Skills;

namespace Dream.Rendering.Ui.Menu;

// The controls, in two columns: the fixed play keys on the left, the camera on the right. The three camera
// rotation rows are rebindable (CameraBindingEditor holds the listening state); every other row is static.
//
// BH-INPUT-5: it is the only binding reference the game has, so a row naming a key the game no longer
// resolves to that action is a wrong instruction, not a stale comment. It listed "Q / E" for the
// potions (E has been interact / pick up since the economy pass, and the mana potion is R) and
// "1 / 2" for the modes (the quickbar took the digits; QuickbarInput.RemapModeKeys moved the modes
// onto B and G), and it named none of the quickbar, walk, sprint, chat or online keys. The rows below
// are the keys the resolvers really read; InputKeyBindingsTableTests pins each one against the
// resolver's own constant, so a remap that does not come back here fails the tests.
public static class KeyBindingsPanel
{
    public const int FirstId = 0x5300;
    public const int ResetId = FirstId + 4;
    public const float PanelWidthUnits = 580f;
    public const float ColumnWidthUnits = 264f;
    public const float RowHeightUnits = 17f;
    public const float EffectColumnUnits = 92f;
    public const float CameraColumnXUnits = PanelWidthUnits - 18f - ColumnWidthUnits;
    public const string CameraHeader = "Camera";
    public const string ListeningLabel = "Press a key...";
    public const string ResetLabel = "Reset to defaults";
    public const string IdleHint = "Click a rotate row to change its key.";
    public const string ListeningHint = "Key or mouse 3-5. Esc cancels.";

    public static readonly (string Input, string Effect)[] Entries =
    [
        ("Left click", "Move / attack"),
        ("Right click", "Combat / build"),
        ("Space", "Jump"),
        ("Shift", "Sprint"),
        ("Z", "Walk"),
        ("Q / R", "Health / mana potion"),
        ("E", "Interact / pick up"),
        ("1 - 6", "Quickbar"),
        ("B / G", "Build / combat mode"),
        ("V", "Inventory and character"),
        ("K", SkillsKey.Effect),
        ("Enter", "Chat"),
        ("Tab", "Who is online"),
        ("Esc", "Menu"),
        ("F3", "Admin HUD (when enabled)")
    ];

    // The camera controls that cannot be rebound, listed under the three that can.
    public static readonly (string Input, string Effect)[] CameraEntries =
    [
        ("Arrows / edge", "Pan camera"),
        ("Mouse wheel", "Zoom"),
        ("Home", "Recentre camera"),
        ("Y", "Free / follow camera")
    ];

    // The clickable row of a rebindable action, and its hit id (both follow the action).
    public static int RowId(CameraBindingAction action) => FirstId + 1 + (int)action;

    public static UiRect CameraRow(MenuWidgets w, UiRect panel, int index) =>
        w.Inside(panel, CameraColumnXUnits, 46f + index * RowHeightUnits, ColumnWidthUnits, RowHeightUnits);

    public static MenuAction Build(MenuWidgets w, bool backdrop, CameraBindingEditor bindings)
    {
        if (backdrop)
        {
            w.DrawBackdrop();
            w.Dim(110);
        }
        else
        {
            w.Dim(170);
        }

        float heightUnits = 50f + Entries.Length * RowHeightUnits + 12f + MenuWidgets.ButtonPitchUnits + 8f;
        float top = MathF.Max(6f, (MenuWidgets.DesignHeightUnits - heightUnits) * 0.5f);
        UiRect panel = w.Centered(top, PanelWidthUnits, heightUnits);
        w.DrawPanel(panel);

        UiSizedText titleStyle = w.FitText("KEY BINDINGS", panel.W, MenuWidgets.PanelTitleUnits);
        w.TextCentred("KEY BINDINGS", w.CentreX, panel.Y + 12f * w.Scale, in titleStyle, MenuWidgets.Gold);
        w.DrawDivider(w.Inside(panel, 30f, 34f, PanelWidthUnits - 60f, 6f));

        for (int i = 0; i < Entries.Length; i++)
        {
            UiRect row = w.Inside(panel, 18f, 46f + i * RowHeightUnits, ColumnWidthUnits, RowHeightUnits);
            // A camera control bound to K before the skills window existed keeps it; the window's key moves.
            string input = Entries[i].Effect == SkillsKey.Effect ? SkillsKey.NameFor(bindings) : Entries[i].Input;
            DrawRow(w, row, input, Entries[i].Effect);
        }

        CentredLine(w, CameraRow(w, panel, 0), CameraHeader, MenuWidgets.Gold);

        int line = 1;
        foreach (CameraBindingAction action in Enum.GetValues<CameraBindingAction>())
        {
            UiRect row = CameraRow(w, panel, line++);
            int id = RowId(action);
            bool hovered = w.Input.Hovered(id, row);
            if (w.Input.Button(id, row, true))
            {
                bindings.Begin(action);
            }

            bool listening = bindings.Listening == action;
            byte alpha = listening ? (byte)80 : hovered ? (byte)52 : (byte)24;
            w.Canvas.Solid(new UiRect(row.X, row.Y + w.Scale, row.W, row.H - 2f * w.Scale), new UiColor(0xF0, 0xC4, 0x6C, alpha));
            DrawRow(w, row, listening ? ListeningLabel : bindings.BindingFor(action).DisplayName, CameraBinding.ActionName(action));
        }

        foreach ((string input, string effect) in CameraEntries)
        {
            DrawRow(w, CameraRow(w, panel, line++), input, effect);
        }

        bool refused = bindings.Message is not null;
        CentredLine(
            w,
            CameraRow(w, panel, line),
            bindings.Message ?? (bindings.Listening is null ? IdleHint : ListeningHint),
            refused ? MenuWidgets.Error : MenuWidgets.Muted);

        UiRect reset = w.Inside(
            panel,
            CameraColumnXUnits + (ColumnWidthUnits - MenuWidgets.ButtonWidthUnits) * 0.5f,
            46f + (line + 2) * RowHeightUnits,
            MenuWidgets.ButtonWidthUnits,
            MenuWidgets.ButtonHeightUnits);
        if (w.Button(ResetId, reset, ResetLabel))
        {
            bindings.ResetToDefaults();
        }

        UiRect back = w.Inside(
            panel,
            (PanelWidthUnits - MenuWidgets.ButtonWidthUnits) * 0.5f,
            heightUnits - MenuWidgets.ButtonHeightUnits - 10f,
            MenuWidgets.ButtonWidthUnits,
            MenuWidgets.ButtonHeightUnits);
        if (!w.Button(FirstId, back, OptionsPanel.BackLabel))
        {
            return MenuAction.None;
        }

        bindings.Cancel();
        return MenuAction.Back;
    }

    private static void DrawRow(MenuWidgets w, UiRect row, string inputText, string effectText)
    {
        float effectX = row.X + EffectColumnUnits * w.Scale;
        UiSizedText input = w.FitTextInBox(inputText, (EffectColumnUnits - 4f) * w.Scale, MenuWidgets.OptionRowUnits, RowHeightUnits);
        UiSizedText effect = w.FitTextInBox(effectText, row.Right - effectX, MenuWidgets.OptionRowUnits, RowHeightUnits);
        w.TextLeftCentred(inputText, row, row.X, in input, MenuWidgets.Gold);
        w.TextLeftCentred(effectText, row, effectX, in effect, MenuWidgets.Bone);
    }

    private static void CentredLine(MenuWidgets w, UiRect row, string text, UiColor color)
    {
        UiSizedText style = w.FitTextInBox(text, row.W, MenuWidgets.OptionRowUnits, RowHeightUnits);
        w.TextCentred(text, row.X + row.W * 0.5f, row.Y + (row.H - style.Px) * 0.5f, in style, color);
    }
}
